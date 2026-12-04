---
name: verify-nopcommerce
description: Launch an isolated nopCommerce storefront + admin built from the current working tree (own PostgreSQL cluster, real install wizard, sample data), check it with a doctor, and drive it with a Playwright harness that captures screenshots, video, trace and database side effects. Use when proving any user-facing nopCommerce change (search, product page, cart, checkout, customer account, admin) end to end; not for unit tests.
---

# Verify nopCommerce

Everything lives in `scripts/` next to this file. Run commands from the repo root:

```bash
S=.cursor/skills/verify-nopcommerce/scripts/nopverify.sh
```

An **instance** is a private copy of the published app, its own empty PostgreSQL cluster, and two free
ports, all under `~/.cache/nopverify/instances/<name>/` (override with `NOPVERIFY_HOME`). Instances never
share data, so several can run side by side. Nothing here touches Docker, port 80/8080, or the
`start-local-nopcommerce` container.

## Launch

```bash
$S setup          # once per machine: .NET 10 SDK, PostgreSQL 16 binaries, python3-venv, Playwright + Chromium
$S up proof       # build -> empty DB -> app -> install wizard in a browser -> wait for USABLE
```

What `up <name>` does, in order (it fails loudly at the first broken step):

1. `build`: `dotnet build src/NopCommerce.sln -c Release` then `dotnet publish Nop.Web` into
   `~/.cache/nopverify/builds/<key>`. `<key>` is the git tree hash of `src/` plus a hash of uncommitted/untracked changes under `src/`,
   so unchanged source reuses the build (even across commits outside `src/`) and an edited tree rebuilds. The whole solution is built because plugins are
   separate projects that write into `Nop.Web/Plugins`. First build takes ~1-2 min.
2. `initdb` a fresh cluster in `<instance>/pgdata`, listening on `127.0.0.1:<pg port>` only; create role `nop`.
3. Copy the app: hardlinks for the 3 GB of binaries, real copies of `App_Data/` and `wwwroot/` (the app writes there).
4. Start `Nop.Web.dll` under `<instance>/supervise.sh`, a restart loop. It is required: after install (and after admin
   "Restart application") nopCommerce calls `StopApplication()` and exits with code 0.
5. Wait for `GET /install` = 200, then run the `install_wizard` journey: it fills the real form in
   `Views/Install/Index.cshtml` (PostgreSQL, "create database", raw connection string, sample data on, newsletter off,
   country `US-en-US` so no language pack is downloaded) and waits through the restart back to the storefront.
6. Loop `doctor` until it says `verdict: USABLE` (up to 5 min), then print it.

Typical `up` on a warm build: about 1 minute (install POST about 15 s, restart and plugin install about 15 s).
`up <name> --no-sample-data` installs an empty catalog; the mapped journeys need sample data.

Ready = doctor exit 0. A 200 from `/` alone is not ready: plugins finish installing on the restart after install.

## Doctor

```bash
$S doctor proof            # read-only; exit 0 only when every check passes
$S doctor proof --allow-stale
```

Checks: supervisor PID alive and ours; postgres `pg_isready`; the app port is held by a process whose cwd is this
instance's `app/` (not someone else's server); built from the current working tree (**STALE fails**, because driving an
old build proves nothing about your change, so run `down` + `up`); `App_Data/appsettings.json` has a connection string;
`App_Data/plugins.json` has installed plugins and nothing pending; admin row exists in `Customer`; sample `Product` rows
exist; `/` is 200 with `.header-logo` and `.product-item`; `/admin` redirects anonymous users to `/login?returnUrl=%2Fadmin`;
`/login` renders. Run it first whenever anything looks off. It prints the URL and admin credentials.

## Drive

```bash
$S drive proof guest_checkout          # or: search | product_page | cart | install_wizard
$S drive proof cart --headed           # needs a display; default is headless
```

`scripts/nopdrive.py` (Python Playwright 1.49, Chromium, 1280x800) loads `scripts/journeys/<journey>.py` and calls
`run(r)`. The `r` object gives you:

| Helper | Use |
| --- | --- |
| `r.page`, `r.url("/path")` | Playwright page, absolute URL for the instance |
| `r.step(text)` | log a user-level step |
| `r.click(loc)`, `r.fill(loc, text)` | scroll, hover (visible cursor in the video), then act |
| `r.shot(name, full_page=False)` | numbered screenshot into the evidence dir |
| `r.check(cond, what)` | assertion; the first failure stops the journey and marks it FAILED |
| `r.fact(key, value)` | record an observed value into `summary.json` |
| `r.db(sql)` | query the instance's PostgreSQL; rows as lists of strings; logged to `db.txt` |
| `r.admin_login()` | log in at `/login` as the instance admin |

Shared storefront steps with their source views are in `scripts/journeys/_flows.py` (`header_search`,
`open_product_from_results`, `add_to_cart_on_product_page`, `open_cart`, `cart_rows`, ...). Use stable handles from the
Razor views: ids like `#small-searchterms`, `#add-to-cart-button-<productId>`, `#termsofservice`, `#checkout`,
`#BillingNewAddress_*`, `#checkout-step-*`; classes like `.product-item .product-title a`, `.ico-cart`, `.cart-qty`.
Selectors are listed per feature in `features/`. PostgreSQL tables and columns are quoted PascalCase (`"Order"."CustomOrderNumber"`).

Ad-hoc SQL: `$S psql proof -c 'select "Id","CustomOrderNumber","OrderTotal" from "Order" order by "Id" desc limit 5'`.

To write a new journey, copy the closest one in `scripts/journeys/`, keep to the user path, and add or update its
feature file in `features/`.

## Evidence

Each drive writes `<evidence root>/<instance>/<UTC stamp>-<journey>/`. The evidence root is
`/opt/cursor/artifacts/verify-nopcommerce` when that directory is writable (Cursor cloud agents), otherwise
`~/.cache/nopverify/evidence`; set `NOPVERIFY_EVIDENCE` to override.

| File | Content |
| --- | --- |
| `NN-<name>.png` | screenshots in step order |
| `<journey>.webm` | video with a red cursor dot; named `FAILED-<journey>.webm` when the run failed |
| `trace.zip` | Playwright trace (`$HOME/.cache/nopverify/venv/bin/playwright show-trace trace.zip`) |
| `steps.md` | readable step / PASS / FAIL log; paste into the PR's Verification section |
| `summary.json` | status, facts, every check, 5xx and 4xx responses, build key |
| `db.txt` | every SQL query the journey ran, with results |
| `console.log`, `error.txt`, `app-log-tail.txt` | browser console; traceback and server log tail on failure |

Proof standards:

- Drive the real user path: header search box, product links, buttons. Never call internal endpoints, set cookies,
  or insert rows to skip a step.
- Capture the action and the resulting state, not only the final screen.
- Verify side effects in the database (`r.db`) alongside the UI: `SearchTerm`, `ShoppingCartItem`, `Order`/`OrderItem`/`Address`.
- Any HTTP 5xx during a journey fails it automatically.
- Mocks: none. Payment uses the bundled Check/Money Order plugin, which never leaves the process. Outbound calls the
  installer could make (newsletter subscription, language pack download) are switched off by the install journey.
  The running app may still make its own outbound calls (for example the admin dashboard news feed); this skill does not block egress.
- If a journey cannot pass because the seed data lacks something, report the failure and write the reason in that
  feature's Gotchas. Never weaken the check to make it pass.

## Cleanup

```bash
$S down proof     # stops the supervisor's process group and the instance's postgres, then deletes the instance dir
$S list           # what is still running
```

`down` kills only the PIDs this instance recorded (its supervisor process group via `supervisor.pid`, and its own
`pg_ctl -D <instance>/pgdata`). Never `pkill dotnet` or `pkill postgres`: other instances or the user's own server may be running.
Evidence lives outside the instance dir and survives `down`. Build caches in `~/.cache/nopverify/builds/` are kept
for reuse; delete old ones by hand when disk is tight (about 3 GB each).

## Helpers

| Script | Invocation |
| --- | --- |
| `scripts/nopverify.sh` | `setup`, `build [--force]`, `up <name> [--no-sample-data]`, `doctor <name> [--allow-stale]`, `drive <name> <journey> [--headed]`, `psql <name> [args]`, `list`, `down <name>`; `help` prints usage |
| `scripts/nopdrive.py` | called by `drive`; directly: `~/.cache/nopverify/venv/bin/python scripts/nopdrive.py <name> <journey> [--headed] [--slowmo MS]` |
| `scripts/journeys/*.py` | one module per journey, each exposing `run(r)` |

## Feature map

[`features/README.md`](features/README.md) indexes the mapped user-facing features (search, product page, cart,
checkout), each with how to reach it, the journey that drives it, the end state that proves it, and gotchas.
When a change touches a mapped feature, drive every entry point listed there, not just the convenient one.
