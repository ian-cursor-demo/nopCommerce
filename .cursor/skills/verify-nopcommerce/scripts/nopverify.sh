#!/usr/bin/env bash
# Lifecycle for isolated nopCommerce verification instances.
# Each instance = its own copy of the published app + its own PostgreSQL cluster + its own ports.
# Run `nopverify.sh help` for usage.
set -euo pipefail

SCRIPT_DIR=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
REPO=$(git -C "$SCRIPT_DIR" rev-parse --show-toplevel)
NOPVERIFY_HOME=${NOPVERIFY_HOME:-$HOME/.cache/nopverify}
VENV="$NOPVERIFY_HOME/venv"
export PATH="$HOME/.dotnet:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 PYTHONDONTWRITEBYTECODE=1

if [[ -z "${NOPVERIFY_EVIDENCE:-}" ]]; then
  if [[ -d /opt/cursor/artifacts && -w /opt/cursor/artifacts ]]; then
    NOPVERIFY_EVIDENCE=/opt/cursor/artifacts/verify-nopcommerce
  else
    NOPVERIFY_EVIDENCE="$NOPVERIFY_HOME/evidence"
  fi
fi
export NOPVERIFY_HOME NOPVERIFY_EVIDENCE

ADMIN_EMAIL=${NOPVERIFY_ADMIN_EMAIL:-admin@verify.local}
ADMIN_PASSWORD=${NOPVERIFY_ADMIN_PASSWORD:-Verify-Admin-123}
DB_NAME=nopcommerce
DB_USER=nop
DB_PASSWORD=nop-verify-pw

log() { printf '[nopverify] %s\n' "$*" >&2; }
die() { printf '[nopverify] ERROR: %s\n' "$*" >&2; exit 1; }

pg_bin() {
  local d
  d=$(ls -d /usr/lib/postgresql/*/bin 2>/dev/null | sort -V | tail -n1 || true)
  [[ -n "$d" ]] || die "PostgreSQL server binaries not found under /usr/lib/postgresql. Run: $0 setup"
  echo "$d"
}

inst_dir() { echo "$NOPVERIFY_HOME/instances/$1"; }

load_inst() {
  local dir; dir=$(inst_dir "$1")
  [[ -f "$dir/instance.env" ]] || die "no instance '$1' (expected $dir/instance.env). Start one with: $0 up $1"
  # shellcheck disable=SC1091
  source "$dir/instance.env"
}

free_port() { python3 -c 'import socket;s=socket.socket();s.bind(("127.0.0.1",0));print(s.getsockname()[1]);s.close()'; }

# PID listening on a TCP port, from /proc (no ss/lsof dependency; only sees our own user's processes).
listener_pid() {
  python3 - "$1" <<'PY'
import os, sys
port, inodes = int(sys.argv[1]), set()
for f in ("/proc/net/tcp", "/proc/net/tcp6"):
    try:
        lines = open(f).read().splitlines()[1:]
    except OSError:
        continue
    for line in lines:
        parts = line.split()
        if parts[3] == "0A" and int(parts[1].rsplit(":", 1)[1], 16) == port:
            inodes.add(parts[9])
for pid in filter(str.isdigit, os.listdir("/proc")):
    try:
        for fd in os.listdir(f"/proc/{pid}/fd"):
            link = os.readlink(f"/proc/{pid}/fd/{fd}")
            if link.startswith("socket:[") and link[8:-1] in inodes:
                print(pid)
                sys.exit(0)
    except OSError:
        pass
PY
}

# Identifies the source the build came from: the committed src/ tree + uncommitted and untracked changes under src/.
# Commits that only touch files outside src/ (docs, skills, CI) keep the same key and reuse the build.
tree_key() {
  local head dirty
  head="src-$(git -C "$REPO" rev-parse --short=12 HEAD:src)"
  dirty=$( {
      git -C "$REPO" diff HEAD -- src
      git -C "$REPO" ls-files --others --exclude-standard -z -- src | (cd "$REPO" && xargs -0 -r sha1sum)
    } | sha1sum | cut -c1-10)
  if [[ -z "$(git -C "$REPO" status --porcelain -- src)" ]]; then echo "$head"; else echo "$head-dirty-$dirty"; fi
}

cmd_setup() {
  if ! dotnet --list-sdks 2>/dev/null | grep -q '^10\.'; then
    log "installing .NET 10 SDK into ~/.dotnet"
    curl -sSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
    bash /tmp/dotnet-install.sh --channel 10.0 --install-dir "$HOME/.dotnet" >/dev/null
  fi
  if ! ls -d /usr/lib/postgresql/*/bin >/dev/null 2>&1; then
    log "installing PostgreSQL server binaries (apt)"
    sudo apt-get update -qq
    sudo DEBIAN_FRONTEND=noninteractive apt-get install -y -qq postgresql >/dev/null
  fi
  if ! ldconfig -p | grep -q libgdiplus; then
    log "installing libgdiplus (apt) for image processing"
    sudo DEBIAN_FRONTEND=noninteractive apt-get install -y -qq libgdiplus >/dev/null || log "libgdiplus install failed; continuing"
  fi
  if ! python3 -c 'import ensurepip' 2>/dev/null; then
    log "installing python3-venv (apt)"
    sudo DEBIAN_FRONTEND=noninteractive apt-get install -y -qq "python3.$(python3 -c 'import sys;print(sys.version_info.minor)')-venv" >/dev/null
  fi
  if [[ ! -x "$VENV/bin/pip" ]]; then
    log "creating Playwright venv at $VENV"
    rm -rf "$VENV"
    python3 -m venv "$VENV"
  fi
  if ! "$VENV/bin/python" -c 'import playwright' 2>/dev/null; then
    "$VENV/bin/pip" install -q 'playwright==1.49.1'
  fi
  "$VENV/bin/python" -m playwright install --with-deps chromium >/dev/null
  log "setup OK: dotnet $(dotnet --version), postgres $("$(pg_bin)"/postgres --version | awk '{print $3}'), playwright $("$VENV/bin/python" -c 'import importlib.metadata as m;print(m.version("playwright"))')"
}

cmd_build() {
  local key out
  key=$(tree_key)
  out="$NOPVERIFY_HOME/builds/$key"
  if [[ -f "$out/Nop.Web.dll" && "${1:-}" != "--force" ]]; then
    log "reusing build $key"
    echo "$out"; return
  fi
  command -v dotnet >/dev/null || die "dotnet not found. Run: $0 setup"
  log "building working tree ($key); this takes ~1-3 min"
  mkdir -p "$NOPVERIFY_HOME/builds"
  rm -rf "$out.tmp"
  # Plugins are separate projects that write into Nop.Web/Plugins, so build the solution before publishing (same as Dockerfile).
  (cd "$REPO/src" && dotnet build NopCommerce.sln -c Release -v q -clp:ErrorsOnly) >&2 || die "dotnet build failed"
  (cd "$REPO/src/Presentation/Nop.Web" && dotnet publish Nop.Web.csproj -c Release -v q -clp:ErrorsOnly -o "$out.tmp") >&2 || die "dotnet publish failed"
  mkdir -p "$out.tmp/logs" "$out.tmp/bin"
  echo "$key" > "$out.tmp/.nopverify-build"
  # Running instances hardlink their binaries, so deleting the old build does not affect them.
  rm -rf "$out"
  mv "$out.tmp" "$out"
  log "build ready: $out"
  echo "$out"
}

wait_http() { # url expected_code timeout_s
  local url=$1 want=$2 deadline=$((SECONDS + $3)) code
  while (( SECONDS < deadline )); do
    code=$(curl -s -o /dev/null -w '%{http_code}' --max-time 20 "$url" || true)
    [[ "$code" == "$want" ]] && return 0
    sleep 2
  done
  return 1
}

cmd_up() {
  local name=${1:-}; shift || true
  [[ -n "$name" ]] || die "usage: $0 up <name> [--no-sample-data]"
  [[ "$name" =~ ^[a-z0-9-]+$ ]] || die "instance name must match [a-z0-9-]+"
  local sample=1
  [[ "${1:-}" == "--no-sample-data" ]] && sample=0
  local dir; dir=$(inst_dir "$name")
  [[ -e "$dir" ]] && die "instance '$name' already exists at $dir. Use '$0 doctor $name', or '$0 down $name' first."

  local build; build=$(cmd_build)
  local PG; PG=$(pg_bin)
  local app_port pg_port
  app_port=$(free_port); pg_port=$(free_port)
  mkdir -p "$dir"/{logs,run}

  log "initializing empty PostgreSQL cluster on 127.0.0.1:$pg_port"
  "$PG/initdb" -D "$dir/pgdata" -U postgres --auth-local=trust --auth-host=scram-sha-256 -E UTF8 --locale=C.UTF-8 >"$dir/logs/initdb.log" 2>&1 \
    || die "initdb failed; see $dir/logs/initdb.log"
  "$PG/pg_ctl" -D "$dir/pgdata" -l "$dir/logs/postgres.log" -w -t 60 \
    -o "-p $pg_port -k $dir/run -c listen_addresses=127.0.0.1" start >/dev/null || die "postgres failed to start; see $dir/logs/postgres.log"
  "$PG/psql" -h "$dir/run" -p "$pg_port" -U postgres -d postgres -qtAc \
    "CREATE ROLE $DB_USER LOGIN SUPERUSER PASSWORD '$DB_PASSWORD';" >/dev/null

  log "copying app from $build"
  # Hardlink the 3 GB of read-only binaries; real copies for the folders the app writes into.
  cp -al "$build" "$dir/app"
  rm -rf "$dir/app/App_Data" "$dir/app/wwwroot"
  cp -a "$build/App_Data" "$build/wwwroot" "$dir/app/"

  cat >"$dir/instance.env" <<EOF
NAME=$name
DIR=$dir
APP_DIR=$dir/app
APP_PORT=$app_port
BASE_URL=http://127.0.0.1:$app_port
PG_PORT=$pg_port
PG_SOCKET_DIR=$dir/run
PG_BIN=$PG
DB_NAME=$DB_NAME
DB_USER=$DB_USER
DB_PASSWORD=$DB_PASSWORD
CONNECTION_STRING='Host=127.0.0.1;Port=$pg_port;Database=$DB_NAME;Username=$DB_USER;Password=$DB_PASSWORD'
ADMIN_EMAIL=$ADMIN_EMAIL
ADMIN_PASSWORD=$ADMIN_PASSWORD
SAMPLE_DATA=$sample
BUILD_KEY=$(cat "$build/.nopverify-build")
BUILD_DIR=$build
CREATED_AT=$(date -u +%Y-%m-%dT%H:%M:%SZ)
EOF

  # Whichever dotnet built the app (~/.dotnet or a system SDK) also runs it.
  local dotnet_bin; dotnet_bin=$(command -v dotnet) || die "dotnet not found. Run: $0 setup"
  # The app stops itself after install and on admin "Restart application" (IHostApplicationLifetime.StopApplication),
  # so it runs under a restart loop. setsid makes the loop a process-group leader that `down` can kill as a unit.
  cat >"$dir/supervise.sh" <<EOF
#!/usr/bin/env bash
cd "$dir/app"
export ASPNETCORE_URLS=http://127.0.0.1:$app_port ASPNETCORE_ENVIRONMENT=Production DOTNET_CLI_TELEMETRY_OPTOUT=1
while [[ ! -e "$dir/stop" ]]; do
  echo "[supervise] \$(date -u +%FT%TZ) starting Nop.Web" >>"$dir/logs/app.log"
  "$dotnet_bin" Nop.Web.dll >>"$dir/logs/app.log" 2>&1 && rc=0 || rc=\$?
  echo "[supervise] \$(date -u +%FT%TZ) Nop.Web exited rc=\$rc" >>"$dir/logs/app.log"
  sleep 1
done
EOF
  chmod +x "$dir/supervise.sh"
  setsid nohup "$dir/supervise.sh" >/dev/null 2>&1 < /dev/null &
  echo $! >"$dir/supervisor.pid"
  log "app supervisor pid $(cat "$dir/supervisor.pid"), waiting for http://127.0.0.1:$app_port/install"

  wait_http "http://127.0.0.1:$app_port/install" 200 240 || die "installer never answered 200; see $dir/logs/app.log"

  log "driving the install wizard in the browser (sample data: $sample)"
  [[ -x "$VENV/bin/python" ]] || die "Playwright venv missing. Run: $0 setup"
  NOPVERIFY_SAMPLE_DATA=$sample "$VENV/bin/python" "$SCRIPT_DIR/nopdrive.py" "$name" install_wizard \
    || die "install wizard journey failed; evidence under $NOPVERIFY_EVIDENCE/$name, app log $dir/logs/app.log"

  log "waiting for doctor to report USABLE"
  local deadline=$((SECONDS + 300))
  until cmd_doctor "$name" >/dev/null 2>&1; do
    (( SECONDS < deadline )) || { cmd_doctor "$name" || true; die "instance never became usable"; }
    sleep 5
  done
  cmd_doctor "$name"
}

# Read-only. Exit 0 only when the instance is worth driving.
cmd_doctor() {
  local name=${1:-}; [[ -n "$name" ]] || die "usage: $0 doctor <name> [--allow-stale]"
  local allow_stale=0; [[ "${2:-}" == "--allow-stale" ]] && allow_stale=1
  local dir; dir=$(inst_dir "$name")
  local fails=0 warns=0
  ok()   { printf '  PASS  %s\n' "$*"; }
  bad()  { printf '  FAIL  %s\n' "$*"; fails=$((fails + 1)); }
  warn() { printf '  WARN  %s\n' "$*"; warns=$((warns + 1)); }

  echo "doctor: $name"
  if [[ ! -f "$dir/instance.env" ]]; then bad "instance not created ($dir/instance.env missing)"; echo "verdict: NOT USABLE"; return 1; fi
  load_inst "$name"

  local spid; spid=$(cat "$dir/supervisor.pid" 2>/dev/null || echo 0)
  if [[ -r /proc/$spid/cmdline ]] && tr '\0' ' ' </proc/"$spid"/cmdline | grep -q "$dir/supervise.sh"; then
    ok "supervisor running (pid $spid)"
  else
    bad "supervisor not running (pid file says $spid)"
  fi

  if "$PG_BIN/pg_isready" -q -h 127.0.0.1 -p "$PG_PORT"; then ok "postgres accepting connections on 127.0.0.1:$PG_PORT"; else bad "postgres not accepting connections on $PG_PORT"; fi

  local lpid owner_cwd
  lpid=$(listener_pid "$APP_PORT" || true)
  if [[ -n "$lpid" ]]; then
    owner_cwd=$(readlink "/proc/$lpid/cwd" 2>/dev/null || true)
    if [[ "$owner_cwd" == "$APP_DIR" ]]; then ok "port $APP_PORT owned by this instance's Nop.Web (pid $lpid)"
    else bad "port $APP_PORT owned by pid $lpid with cwd '$owner_cwd', not $APP_DIR"; fi
  else
    bad "nothing listening on 127.0.0.1:$APP_PORT"
  fi

  local cur; cur=$(tree_key)
  if [[ "$cur" == "$BUILD_KEY" ]]; then ok "built from current working tree ($BUILD_KEY)"
  elif (( allow_stale )); then warn "built from $BUILD_KEY but working tree is now $cur (allowed by --allow-stale)"
  else bad "STALE: built from $BUILD_KEY but working tree is now $cur. Run '$0 down $name && $0 up $name' to test your change."; fi

  if grep -q '"ConnectionString": *"[^"]' "$APP_DIR/App_Data/appsettings.json" 2>/dev/null; then ok "installed (App_Data/appsettings.json has a connection string)"
  else bad "not installed yet (no connection string in App_Data/appsettings.json)"; fi

  if [[ -f "$APP_DIR/App_Data/plugins.json" ]] && python3 - "$APP_DIR/App_Data/plugins.json" <<'PY'
import json, sys
d = json.load(open(sys.argv[1], encoding="utf-8-sig"))
pending = d.get("PluginNamesToInstall") or []
installed = d.get("InstalledPlugins") or []
sys.exit(0 if not pending and installed else 1)
PY
  then ok "plugins installed, none pending restart"
  else bad "plugins still pending install (post-install restart not finished) or plugins.json missing"; fi

  local q
  if q=$(PGPASSWORD=$DB_PASSWORD "$PG_BIN/psql" -h 127.0.0.1 -p "$PG_PORT" -U "$DB_USER" -d "$DB_NAME" -qtAX -c \
      "select (select count(*) from \"Product\" where not \"Deleted\"), (select count(*) from \"Customer\" c where c.\"Email\" = '$ADMIN_EMAIL')" 2>/dev/null); then
    local products=${q%%|*} admins=${q##*|}
    if [[ "$admins" == 1 ]]; then ok "admin account $ADMIN_EMAIL exists in DB"; else bad "admin account $ADMIN_EMAIL not found in DB"; fi
    if [[ "$SAMPLE_DATA" == 1 ]]; then
      if (( products > 0 )); then ok "sample catalog present ($products products)"; else bad "sample data requested but Product table is empty"; fi
    else ok "catalog has $products products (no sample data requested)"; fi
  else
    bad "cannot query database $DB_NAME"
  fi

  local code body
  body=$(mktemp)
  code=$(curl -s -o "$body" -w '%{http_code}' --max-time 60 "$BASE_URL/" || true)
  if [[ "$code" == 200 ]] && grep -q 'class="header-logo"' "$body"; then
    ok "storefront / returns 200 with the theme header"
    if [[ "$SAMPLE_DATA" == 1 ]]; then
      if grep -q 'class="product-item"' "$body"; then ok "homepage renders product boxes"; else bad "homepage has no product boxes"; fi
    fi
  else
    bad "storefront / returned $code (302 to /install means not installed; 000 means not answering)"
  fi
  code=$(curl -s -o /dev/null -w '%{http_code} %{redirect_url}' --max-time 30 "$BASE_URL/admin" || true)
  if [[ "${code,,}" == 302*"/login?returnurl=%2fadmin"* ]]; then ok "admin area redirects anonymous users to /login"
  else bad "admin /admin returned '$code' (expected 302 to /login?returnUrl=%2Fadmin)"; fi
  code=$(curl -s -o "$body" -w '%{http_code}' --max-time 30 "$BASE_URL/login" || true)
  if [[ "$code" == 200 ]] && grep -q 'class="button-1 login-button"' "$body"; then ok "login page renders"; else bad "login page returned $code"; fi
  rm -f "$body"

  if [[ -f "$dir/logs/app.log" ]] && grep -q 'Unhandled exception' "$dir/logs/app.log"; then
    warn "app.log contains 'Unhandled exception' lines; check $dir/logs/app.log"
  fi

  echo "  url:   $BASE_URL   (admin: $BASE_URL/admin as $ADMIN_EMAIL / $ADMIN_PASSWORD)"
  if (( fails == 0 )); then
    if (( warns )); then echo "verdict: USABLE ($warns warnings)"; else echo "verdict: USABLE"; fi
    return 0
  fi
  echo "verdict: NOT USABLE ($fails failed checks)"; return 1
}

cmd_down() {
  local name=${1:-}; [[ -n "$name" ]] || die "usage: $0 down <name>"
  local dir; dir=$(inst_dir "$name")
  [[ -d "$dir" ]] || { log "no instance '$name'"; return 0; }
  touch "$dir/stop"
  local spid; spid=$(cat "$dir/supervisor.pid" 2>/dev/null || echo 0)
  if [[ "$spid" != 0 && -r /proc/$spid/cmdline ]] && tr '\0' ' ' </proc/"$spid"/cmdline | grep -q "$dir/supervise.sh"; then
    kill -TERM -- "-$spid" 2>/dev/null || true
    for _ in $(seq 1 20); do kill -0 -- "-$spid" 2>/dev/null || break; sleep 0.5; done
    kill -KILL -- "-$spid" 2>/dev/null || true
  fi
  if [[ -f "$dir/pgdata/postmaster.pid" ]]; then
    "$(pg_bin)/pg_ctl" -D "$dir/pgdata" -m fast -w stop >/dev/null 2>&1 || true
  fi
  rm -rf "$dir"
  log "instance '$name' removed (evidence kept under $NOPVERIFY_EVIDENCE/$name)"
}

cmd_list() {
  local d
  for d in "$NOPVERIFY_HOME"/instances/*/; do
    [[ -f "$d/instance.env" ]] || continue
    ( source "$d/instance.env"; printf '%-20s %-28s build=%s created=%s\n' "$NAME" "$BASE_URL" "$BUILD_KEY" "$CREATED_AT" )
  done
}

cmd_psql() {
  local name=${1:-}; shift || true; [[ -n "$name" ]] || die "usage: $0 psql <name> [psql args]"
  load_inst "$name"
  PGPASSWORD=$DB_PASSWORD exec "$PG_BIN/psql" -h 127.0.0.1 -p "$PG_PORT" -U "$DB_USER" -d "$DB_NAME" "$@"
}

cmd_drive() {
  local name=${1:-} journey=${2:-}; shift 2 || die "usage: $0 drive <name> <journey> [--headed]"
  exec "$VENV/bin/python" "$SCRIPT_DIR/nopdrive.py" "$name" "$journey" "$@"
}

usage() {
  cat <<EOF
usage: $(basename "$0") <command> [args]
  setup                       install .NET 10 SDK, PostgreSQL binaries, Playwright+Chromium (idempotent)
  build [--force]             build+publish the current working tree (cached per tree state); prints build dir
  up <name> [--no-sample-data] empty DB + app copy + install wizard in browser; ends with doctor
  doctor <name> [--allow-stale] read-only readiness check; exit 0 = USABLE
  drive <name> <journey> [--headed]  run scripts/journeys/<journey>.py with evidence capture
  psql <name> [args]          psql into the instance database
  list                        list instances
  down <name>                 stop and delete the instance (evidence is kept)
env: NOPVERIFY_HOME=$NOPVERIFY_HOME
     NOPVERIFY_EVIDENCE=$NOPVERIFY_EVIDENCE
EOF
}

case "${1:-help}" in
  setup) shift; cmd_setup "$@" ;;
  build) shift; cmd_build "$@" ;;
  up) shift; cmd_up "$@" ;;
  doctor) shift; cmd_doctor "$@" ;;
  drive) shift; cmd_drive "$@" ;;
  psql) shift; cmd_psql "$@" ;;
  list) shift; cmd_list ;;
  down) shift; cmd_down "$@" ;;
  help|-h|--help) usage ;;
  *) usage; exit 2 ;;
esac
