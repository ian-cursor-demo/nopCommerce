#!/usr/bin/env bash
# Isolated nopCommerce instance for verification: copy src/, Release build,
# PostgreSQL database, first-run install, Playwright driving, cleanup.
# Usage: nopverify.sh {launch|doctor|url|harness|drive|psql|logs|stop|cleanup|help}
set -uo pipefail

NAME="${NOPVERIFY_NAME:-default}"
PORT="${NOPVERIFY_PORT:-8090}"
TFM="${NOPVERIFY_TFM:-net11.0}"
[[ "$NAME" =~ ^[a-z0-9_]+$ ]] || { echo "NOPVERIFY_NAME must match [a-z0-9_]+" >&2; exit 2; }
[[ "$PORT" == 8080 ]] && { echo "Port 8080 belongs to the environment's shared instance; pick another NOPVERIFY_PORT." >&2; exit 2; }

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO="$(git -C "$SCRIPT_DIR" rev-parse --show-toplevel)"
BASE=/tmp/nop-verify
ROOT="$BASE/$NAME"
SRC="$ROOT/src"
WEB="$SRC/Presentation/Nop.Web"
APPSETTINGS="$WEB/App_Data/appsettings.json"
LOGS="$ROOT/logs"
PIDFILE="$ROOT/dotnet.pid"
SESSION="nopverify-$NAME"
DB="nopverify_$NAME"
URL="http://127.0.0.1:$PORT"
HARNESS="$BASE/.harness"
PLAYWRIGHT_VERSION=1.57.0

DB_USER=nopcommerce
DB_PASSWORD=nopCommerce_db_password
ADMIN_EMAIL="${NOPVERIFY_ADMIN_EMAIL:-admin@example.com}"
ADMIN_PASSWORD="${NOPVERIFY_ADMIN_PASSWORD:-Verify-Admin1!}"
READY_MARKER="Build your own computer"

if [[ -z "${NOPVERIFY_EVIDENCE:-}" ]]; then
  if [[ -d /opt/cursor/artifacts && -w /opt/cursor/artifacts ]]; then
    NOPVERIFY_EVIDENCE=/opt/cursor/artifacts/verify-nopcommerce
  else
    NOPVERIFY_EVIDENCE=/tmp/nop-verify-evidence
  fi
fi

export PATH="/usr/local/share/dotnet:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

TMUX_CMD=(tmux)
[[ -f /exec-daemon/tmux.portal.conf ]] && TMUX_CMD=(tmux -f /exec-daemon/tmux.portal.conf)

log() { printf '[nopverify %s] %s\n' "$(date -u +%H:%M:%S)" "$*"; }
die() { log "ERROR: $*"; exit 1; }

port_owner() { lsof -nP -iTCP:"$PORT" -sTCP:LISTEN -t 2>/dev/null | head -1; }
our_pid() { [[ -f "$PIDFILE" ]] && cat "$PIDFILE"; }
pid_alive() { [[ -n "${1:-}" ]] && kill -0 "$1" 2>/dev/null; }

fingerprint() {
  {
    git -C "$REPO" rev-parse HEAD
    git -C "$REPO" diff HEAD -- src global.json
    git -C "$REPO" ls-files -o --exclude-standard -- src | while read -r f; do
      printf '%s ' "$f"; sha256sum < "$REPO/$f"
    done
  } | sha256sum | cut -c1-16
}

pg_ensure() {
  if ! pg_isready -q -h 127.0.0.1; then
    log "starting PostgreSQL"
    sudo service postgresql start >/dev/null || die "could not start PostgreSQL"
    for _ in $(seq 1 30); do pg_isready -q -h 127.0.0.1 && break; sleep 1; done
    pg_isready -q -h 127.0.0.1 || die "PostgreSQL did not become ready"
  fi
  sudo -u postgres psql -q -v ON_ERROR_STOP=1 >/dev/null <<SQL || die "could not ensure role $DB_USER"
DO \$\$
BEGIN
  IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = '$DB_USER') THEN
    CREATE ROLE $DB_USER LOGIN PASSWORD '$DB_PASSWORD' CREATEDB;
  END IF;
END
\$\$;
SQL
}

db_exists() { [[ "$(sudo -u postgres psql -Atc "select 1 from pg_database where datname='$DB'")" == 1 ]]; }
db_query() { PGPASSWORD="$DB_PASSWORD" psql -h 127.0.0.1 -U "$DB_USER" -d "$DB" -At "$@"; }

sync_source() {
  mkdir -p "$ROOT" "$LOGS"
  local new="$ROOT/manifest.new"
  (cd "$REPO" && git ls-files -co --exclude-standard -- src global.json) | sort > "$new"
  if [[ -f "$ROOT/manifest" ]]; then
    comm -23 "$ROOT/manifest" "$new" | while read -r f; do rm -f "$ROOT/$f"; done
  fi
  (cd "$REPO" && tr '\n' '\0' < "$new" | tar --null -T - -cf -) | tar -xf - -C "$ROOT" \
    || die "copying the working tree failed"
  mv "$new" "$ROOT/manifest"
}

build() {
  log "building $SRC/NopCommerce.sln (Release); log: $LOGS/build.log"
  local start=$SECONDS
  if ! (cd "$ROOT" && dotnet build src/NopCommerce.sln -c Release > "$LOGS/build.log" 2>&1); then
    rg -n ' error ' "$LOGS/build.log" | head -20
    die "build failed, see $LOGS/build.log"
  fi
  fingerprint > "$ROOT/build.fingerprint"
  log "build ok in $((SECONDS - start))s ($(rg -o '[0-9]+ Warning\(s\)' "$LOGS/build.log" | tail -1))"
}

start_app() {
  local owner; owner="$(port_owner)"
  [[ -n "$owner" ]] && die "port $PORT is already held by pid $owner; set NOPVERIFY_PORT"
  rm -f "$ROOT/stop"
  cat > "$ROOT/run.sh" <<RUN
#!/usr/bin/env bash
# nopCommerce stops its own process after install and plugin changes; this loop brings it back.
export PATH="/usr/local/share/dotnet:\$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export ASPNETCORE_ENVIRONMENT="${NOPVERIFY_ASPNETCORE_ENVIRONMENT:-Development}"
cd "$WEB"
while [ ! -f "$ROOT/stop" ]; do
  dotnet bin/Release/$TFM/Nop.Web.dll --urls "$URL" >> "$LOGS/app.log" 2>&1 &
  echo \$! > "$PIDFILE"
  wait \$!
  echo "[run.sh \$(date -u +%H:%M:%S)] dotnet exited with \$?" >> "$LOGS/app.log"
  [ -f "$ROOT/stop" ] && break
  sleep 1
done
RUN
  chmod +x "$ROOT/run.sh"
  "${TMUX_CMD[@]}" kill-session -t "=$SESSION" 2>/dev/null
  "${TMUX_CMD[@]}" new-session -d -s "$SESSION" "$ROOT/run.sh" || die "could not start tmux session $SESSION"
  log "app starting in tmux session $SESSION; log: $LOGS/app.log"
  for _ in $(seq 1 120); do
    [[ "$(curl -s -o /dev/null -w '%{http_code}' --max-time 2 "$URL/")" != 000 ]] && return 0
    sleep 0.5
  done
  die "Kestrel did not answer on $URL within 60s; see $LOGS/app.log"
}

stop_app() {
  local pid; pid="$(our_pid)"
  touch "$ROOT/stop" 2>/dev/null
  "${TMUX_CMD[@]}" kill-session -t "=$SESSION" 2>/dev/null
  if pid_alive "$pid"; then
    kill "$pid" 2>/dev/null
    for _ in $(seq 1 20); do pid_alive "$pid" || break; sleep 0.5; done
    pid_alive "$pid" && kill -9 "$pid" 2>/dev/null
  fi
  rm -f "$PIDFILE"
}

installed() { [[ -f "$APPSETTINGS" ]] && jq -e '.ConnectionStrings.ConnectionString // "" | length > 0' "$APPSETTINGS" >/dev/null 2>&1; }

install_store() {
  log "running the first-run install (PostgreSQL $DB, sample data, admin $ADMIN_EMAIL)"
  local jar="$ROOT/install.cookies" page token
  page="$(curl -s -c "$jar" -b "$jar" "$URL/install")"
  token="$(printf '%s' "$page" | rg -o 'name="__RequestVerificationToken" type="hidden" value="[^"]+"' | head -1 | sed 's/.*value="//; s/"$//')"
  [[ -n "$token" ]] || die "no antiforgery token on $URL/install (is the store already installed?)"
  curl -s -c "$jar" -b "$jar" -o "$LOGS/install-post.html" -w '%{http_code}\n' --max-time 600 "$URL/install" \
    --data-urlencode "__RequestVerificationToken=$token" \
    --data-urlencode "AdminEmail=$ADMIN_EMAIL" \
    --data-urlencode "AdminPassword=$ADMIN_PASSWORD" \
    --data-urlencode "ConfirmPassword=$ADMIN_PASSWORD" \
    --data-urlencode "Country=US-en-US" \
    --data-urlencode "InstallSampleData=true" \
    --data-urlencode "SubscribeNewsletters=false" \
    --data-urlencode "DataProvider=PostgreSQL" \
    --data-urlencode "CreateDatabaseIfNotExists=true" \
    --data-urlencode "ConnectionStringRaw=false" \
    --data-urlencode "IntegratedSecurity=false" \
    --data-urlencode "UseCustomCollation=false" \
    --data-urlencode "ServerName=127.0.0.1" \
    --data-urlencode "DatabaseName=$DB" \
    --data-urlencode "Username=$DB_USER" \
    --data-urlencode "Password=$DB_PASSWORD" > "$LOGS/install-post.status"
  if rg -q 'validation-summary-errors' "$LOGS/install-post.html" || ! installed; then
    rg -o 'validation-summary-errors[\s\S]{0,600}' -U "$LOGS/install-post.html" | sed 's/<[^>]*>//g' | tr -s ' \n' ' ' | head -c 600; echo
    die "install failed (HTTP $(cat "$LOGS/install-post.status")); page saved to $LOGS/install-post.html"
  fi
  log "install POST ok; restarting the app so it installs plugins"
  curl -s -o /dev/null --max-time 30 "$URL/install/restartapplication" || true
}

wait_ready() {
  local deadline=$((SECONDS + ${1:-300}))
  while (( SECONDS < deadline )); do
    if curl -s --max-time 10 "$URL/" 2>/dev/null | rg -q "$READY_MARKER"; then
      return 0
    fi
    sleep 2
  done
  return 1
}

cmd_launch() {
  local fresh=0 no_install=0 skip_build=0 t0=$SECONDS
  for a in "$@"; do
    case "$a" in
      --fresh) fresh=1 ;;
      --no-install) no_install=1 ;;
      --skip-build) skip_build=1 ;;
      *) die "unknown launch flag $a" ;;
    esac
  done
  pg_ensure
  stop_app
  if (( fresh )); then
    log "--fresh: dropping $DB and the instance's install state"
    sudo -u postgres psql -q -c "DROP DATABASE IF EXISTS \"$DB\" WITH (FORCE)" >/dev/null
    rm -f "$APPSETTINGS" "$WEB/App_Data/plugins.json"
  fi
  if (( ! skip_build )); then
    sync_source
    build
  fi
  [[ -f "$WEB/bin/Release/$TFM/Nop.Web.dll" ]] || die "no build at $WEB/bin/Release; run launch without --skip-build"
  if installed && ! db_exists; then
    log "install state points at $DB, which no longer exists; resetting install state"
    rm -f "$APPSETTINGS" "$WEB/App_Data/plugins.json"
  fi
  start_app
  if ! installed; then
    if (( no_install )); then
      log "READY-UNINSTALLED: $URL/install (left for the wizard) after $((SECONDS - t0))s"
      return 0
    fi
    install_store
  fi
  wait_ready 300 || die "store did not serve '$READY_MARKER' on $URL/ within 300s; see $LOGS/app.log"
  log "READY: $URL (storefront serves sample data) after $((SECONDS - t0))s"
}

cmd_doctor() {
  local bad=0 warn=0 pid code
  ok()   { printf '  OK    %s\n' "$*"; }
  fail() { printf '  FAIL  %s\n' "$*"; bad=1; }
  wrn()  { printf '  WARN  %s\n' "$*"; warn=1; }
  echo "doctor: instance '$NAME' at $URL (db $DB, dir $ROOT)"
  if "${TMUX_CMD[@]}" has-session -t "=$SESSION" 2>/dev/null; then ok "tmux session $SESSION"; else fail "tmux session $SESSION missing"; fi
  pid="$(our_pid)"
  if pid_alive "$pid"; then ok "dotnet pid $pid alive"; else fail "dotnet pid '${pid:-none}' not alive"; fi
  if [[ -n "$pid" && "$(port_owner)" == "$pid" ]]; then ok "pid $pid owns port $PORT"; else fail "port $PORT owner is '$(port_owner)', expected '$pid'"; fi
  if installed; then
    if jq -r '.ConnectionStrings.ConnectionString' "$APPSETTINGS" | rg -q "Database=$DB(;|$)"; then ok "installed against $DB"; else fail "connection string does not point at $DB"; fi
  else
    fail "not installed (no connection string in $APPSETTINGS)"
  fi
  code="$(curl -s -o "$ROOT/doctor-home.html" -w '%{http_code}' --max-time 15 "$URL/")"
  if [[ "$code" == 200 ]] && rg -q "$READY_MARKER" "$ROOT/doctor-home.html"; then ok "GET / 200 with sample data"; else fail "GET / returned $code without '$READY_MARKER'"; fi
  local products admins
  products="$(db_query -c 'select count(*) from "Product" where not "Deleted"' 2>/dev/null)"
  if [[ "${products:-0}" -gt 0 ]]; then ok "$products products in $DB"; else fail "no products in $DB"; fi
  admins="$(db_query -c "select count(*) from \"Customer\" c join \"Customer_CustomerRole_Mapping\" m on m.\"Customer_Id\"=c.\"Id\" join \"CustomerRole\" r on r.\"Id\"=m.\"CustomerRole_Id\" where r.\"SystemName\"='Administrators' and c.\"Email\"='$ADMIN_EMAIL'" 2>/dev/null)"
  if [[ "${admins:-0}" -ge 1 ]]; then ok "admin $ADMIN_EMAIL is an Administrator"; else fail "admin $ADMIN_EMAIL not found in Administrators"; fi
  if [[ -f "$ROOT/build.fingerprint" && "$(cat "$ROOT/build.fingerprint")" == "$(fingerprint)" ]]; then
    ok "build matches the working tree ($(git -C "$REPO" rev-parse --short HEAD))"
  else
    wrn "build is stale: the working tree changed since the last launch; run launch again"
  fi
  if (( bad )); then echo "UNHEALTHY"; return 1; fi
  if (( warn )); then echo "HEALTHY (with warnings)"; else echo "HEALTHY"; fi
}

cmd_harness() {
  if [[ -f "$HARNESS/node_modules/playwright/package.json" ]] && [[ "$(jq -r .version "$HARNESS/node_modules/playwright/package.json")" == "$PLAYWRIGHT_VERSION" ]]; then
    log "Playwright $PLAYWRIGHT_VERSION already installed in $HARNESS"
  else
    log "installing Playwright $PLAYWRIGHT_VERSION into $HARNESS"
    mkdir -p "$HARNESS"
    [[ -f "$HARNESS/package.json" ]] || echo '{ "name": "nopverify-harness", "private": true }' > "$HARNESS/package.json"
    (cd "$HARNESS" && npm i --no-audit --no-fund "playwright@$PLAYWRIGHT_VERSION" > "$HARNESS/npm.log" 2>&1) \
      || die "npm install failed, see $HARNESS/npm.log"
  fi
  (cd "$HARNESS" && npx playwright install ffmpeg > "$HARNESS/ffmpeg.log" 2>&1) || die "ffmpeg download failed, see $HARNESS/ffmpeg.log"
  if ! command -v google-chrome >/dev/null; then
    log "no system Chrome; installing Playwright's Chromium"
    (cd "$HARNESS" && npx playwright install chromium > "$HARNESS/chromium.log" 2>&1) || die "chromium download failed"
  fi
  log "harness ready"
}

cmd_drive() {
  local journey="${1:-}"
  [[ -n "$journey" && -f "$journey" ]] || die "usage: nopverify.sh drive <journey.mjs> (see $SCRIPT_DIR/journeys)"
  shift
  [[ -f "$HARNESS/node_modules/playwright/package.json" ]] || cmd_harness
  mkdir -p "$NOPVERIFY_EVIDENCE"
  NOPVERIFY_URL="$URL" NOPVERIFY_DB="$DB" NOPVERIFY_DB_USER="$DB_USER" NOPVERIFY_DB_PASSWORD="$DB_PASSWORD" \
  NOPVERIFY_ADMIN_EMAIL="$ADMIN_EMAIL" NOPVERIFY_ADMIN_PASSWORD="$ADMIN_PASSWORD" \
  NOPVERIFY_EVIDENCE="$NOPVERIFY_EVIDENCE" NOPVERIFY_HARNESS="$HARNESS" NOPDRIVE="$SCRIPT_DIR/nopdrive.mjs" \
    node "$journey" "$@"
}

cmd_cleanup() {
  stop_app
  pg_isready -q -h 127.0.0.1 && sudo -u postgres psql -q -c "DROP DATABASE IF EXISTS \"$DB\" WITH (FORCE)" >/dev/null
  rm -rf "$ROOT"
  log "removed instance '$NAME' (tmux session, dotnet pid, database $DB, $ROOT); evidence kept in $NOPVERIFY_EVIDENCE"
}

cmd_help() {
  cat <<HELP
nopverify.sh - isolated nopCommerce instance for verification
  launch [--fresh] [--no-install] [--skip-build]   copy src/, build Release, start, install, wait for READY
  doctor                                         read-only health check; exit 0 only when HEALTHY
  url                                            print the instance URL
  harness                                        install Playwright $PLAYWRIGHT_VERSION into $HARNESS
  drive <journey.mjs> [args]                     run a Playwright journey against this instance
  psql [psql args]                               psql on the instance database (e.g. psql -c 'select 1')
  logs [N]                                       tail the app log
  stop                                           stop the app; keep build, database and install state
  cleanup                                        stop, drop the database, remove $ROOT (evidence is kept)
Instance: NOPVERIFY_NAME=$NAME NOPVERIFY_PORT=$PORT  dir=$ROOT  db=$DB  evidence=$NOPVERIFY_EVIDENCE
HELP
}

case "${1:-help}" in
  launch) shift; cmd_launch "$@" ;;
  doctor) cmd_doctor ;;
  url) echo "$URL" ;;
  harness) cmd_harness ;;
  drive) shift; cmd_drive "$@" ;;
  psql) shift; PGPASSWORD="$DB_PASSWORD" psql -h 127.0.0.1 -U "$DB_USER" -d "$DB" "$@" ;;
  logs) tail -n "${2:-80}" "$LOGS/app.log" ;;
  stop) stop_app; log "stopped instance '$NAME' (build, database and install state kept)" ;;
  cleanup) cmd_cleanup ;;
  help|-h|--help) cmd_help ;;
  *) cmd_help; exit 2 ;;
esac
