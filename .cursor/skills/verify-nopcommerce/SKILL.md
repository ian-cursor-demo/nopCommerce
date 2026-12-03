---
name: verify-nopcommerce
description: Launch an isolated nopCommerce storefront and admin (ASP.NET Core, .NET 10) built from the current working tree, on PostgreSQL with sample data, and drive it with a Playwright browser harness to prove user-facing behavior with screenshots, video, trace and database checks. Use when verifying any storefront or admin change (search, product page, cart, checkout, customer account, admin) end to end; not for unit tests.
---

# Verify nopCommerce

nopCommerce is one ASP.NET Core process (`src/Presentation/Nop.Web`) serving two web surfaces:

- the **public storefront**: `/`, catalog, `/search`, product pages at `/<seo-slug>`, `/cart`, `/onepagecheckout`, customer account;
- the **admin area**: `/Admin`, same login as the storefront, for customers in the Administrators role.

A fresh store first shows the **install wizard** at `/install`. This skill gets past it for you and leaves a store with sample data.

All helpers are in `scripts/` next to this file. Run them from the repo root:

```bash
V=.cursor/skills/verify-nopcommerce/scripts
$V/nopverify.sh help
```

## Isolation: never drive the shared instance

The environment's start script (`/tmp/cursor/start-user/start-user.sh`) runs `dotnet run` straight from the repo checkout on **port 8080**. It keeps its install state in the checkout's ignored `src/Presentation/Nop.Web/App_Data/appsettings.json` and `plugins.json`. Plugins build into the shared `src/Presentation/Nop.Web/Plugins/` folder whatever the configuration. **Do not drive port 8080. Do not run `dotnet build` on the solution inside the checkout for verification.** `nopverify.sh` refuses port 8080.

Each instance gets its own copy of everything:

| What | Where |
| --- | --- |
| Source copy (`git ls-files -co --exclude-standard -- src global.json`, so uncommitted and untracked files are included) | `/tmp/nop-verify/<name>/src` |
| Release build | `/tmp/nop-verify/<name>/src/Presentation/Nop.Web/bin/Release/net10.0` |
| Data dir (install state) | `/tmp/nop-verify/<name>/src/Presentation/Nop.Web/App_Data/appsettings.json`, `plugins.json` |
| Database | PostgreSQL 16 database `nopverify_<name>`, role `nopcommerce` / `nopCommerce_db_password` |
| Process | tmux session `nopverify-<name>` running a restart loop; dotnet pid in `/tmp/nop-verify/<name>/dotnet.pid` |
| URL | `http://127.0.0.1:<port>`, default port **8090** |
| Logs | `/tmp/nop-verify/<name>/logs/{build,app}.log`, `install-post.html` |

Set `NOPVERIFY_NAME` (`[a-z0-9_]+`, default `default`) and `NOPVERIFY_PORT` (default `8090`) to run several instances side by side. Launch refuses a port held by another process. Every command reads the same two variables, so pass them to all commands for a given instance.

## Launch

```bash
$V/nopverify.sh launch                                       # instance "default" on :8090
NOPVERIFY_NAME=pr42 NOPVERIFY_PORT=8092 $V/nopverify.sh launch   # a second, independent instance
```

Steps, in order:

1. Starts PostgreSQL (`sudo service postgresql start`) if it isn't running, and creates the `nopcommerce` role if it's missing.
2. Stops this instance if it's already running.
3. Syncs the working tree's `src/` and `global.json` into `/tmp/nop-verify/<name>/`, deleting files that were removed from the tree.
4. Runs `dotnet build src/NopCommerce.sln -c Release`. A cold build takes about 50 s; later launches are incremental.
5. Starts `dotnet bin/Release/net10.0/Nop.Web.dll --urls http://127.0.0.1:<port>` inside the tmux restart loop.
6. If the store isn't installed, it GETs `/install` for the antiforgery token and cookie, then POSTs the real install form with:
   - PostgreSQL, creating `nopverify_<name>`;
   - **sample data**;
   - the demo-only admin `admin@example.com` / `Verify-Admin1!` (override with `NOPVERIFY_ADMIN_EMAIL` / `NOPVERIFY_ADMIN_PASSWORD`);
   - country `US-en-US` and newsletter off, so the install makes no calls to nopcommerce.com.
7. Calls `/install/restartapplication`. nopCommerce **kills its own process** at this point so it can install plugins on the next start; the restart loop brings it back.
8. Polls `GET /` until the HTML contains the sample product "Build your own computer".

**Ready means usable.** Launch is done only when it prints `READY: http://127.0.0.1:<port> ... after Ns`. Kestrel answers within about 4 s, but the store isn't usable until the install, restart and plugin install have finished. From an empty data dir with a warm build that takes about 35 s.

Flags:

- `--fresh` drops the database and the instance's install state before launching. Use it when a journey needs pristine sample data.
- `--no-install` stops at the wizard and prints `READY-UNINSTALLED: <url>/install`, for driving the installer UI itself.
- `--skip-build` restarts the existing build without syncing or building.

**After every code change, run `launch` again.** It stops the app, resyncs, rebuilds incrementally, and restarts while keeping the database. Views are precompiled in Release, so a `.cshtml` change needs a relaunch too. `doctor` warns when the build is stale.

`NOPVERIFY_ASPNETCORE_ENVIRONMENT=Production` shows production error pages. The default, `Development`, shows the developer exception page.

Teardown is in [Cleanup](#cleanup).

## Doctor

Run this read-only check before driving, and whenever anything looks off:

```bash
$V/nopverify.sh doctor     # exit 0 only when it prints HEALTHY
```

It checks:

- the tmux session exists and the recorded dotnet pid is alive;
- that pid, and not some other process, owns the port;
- `appsettings.json` has a connection string pointing at `nopverify_<name>`;
- `GET /` returns 200 and the page contains "Build your own computer";
- the database has products, and the admin email is in the Administrators role;
- the build fingerprint (HEAD, diff and untracked files under `src/`) matches the working tree. A mismatch prints `WARN build is stale`; relaunch before trusting results.

Other tools:

- `$V/nopverify.sh logs [N]` tails the app log. Unhandled exceptions also land in the `"Log"` table, which you can read with `$V/nopverify.sh psql -c 'select "ShortMessage" from "Log" order by "Id" desc limit 5'`.
- On a `--no-install` instance, doctor reports FAIL for the install, `GET /` (a 302 to `/install`) and the database. That's expected until the wizard has run.

## Drive

The harness is Playwright for Node, pinned to 1.57.0. It drives the system Google Chrome (`channel: 'chrome'`, headless), records video with Playwright's ffmpeg, and adds a red dot cursor overlay to the video. `nopverify.sh harness` installs it into `/tmp/nop-verify/.harness`, and `drive` runs that install on first use.

```bash
$V/nopverify.sh drive $V/journeys/search.mjs              # proven journey; optional arg: the query (default "laptop")
$V/nopverify.sh drive /tmp/my-journey.mjs                 # your own journey
```

`drive` sets `NOPVERIFY_URL`, `NOPVERIFY_DB`, the database credentials, the admin credentials, `NOPVERIFY_EVIDENCE`, and `NOPDRIVE` (the absolute path of `scripts/nopdrive.mjs`). Write a journey like this:

```js
const { journey } = await import(process.env.NOPDRIVE);

await journey('add-to-cart', async (run, page) => {   // opens Chrome with video + trace, creates the evidence folder
  await run.goto('/asus-laptop');                     // relative to the instance; logs status and final URL
  await run.shot('product-page');                     // numbered screenshot NN-<label>.png
  await run.click('#add-to-cart-button-5');           // hover, then click, so the video shows the cursor
  await run.waitAjax();                               // wait for jQuery AJAX (add to cart, checkout steps, admin grids)
  const rows = run.db('select "Quantity" from "ShoppingCartItem" where "ProductId" = 5');   // read-only, logged
  run.check(rows.length === 1 && rows[0][0] === '1', 'one Asus Laptop is in a cart');      // recorded in result.json; throws on failure
});
```

Other helpers:

- `run.fill(selector, value)` fills a field.
- `run.login(email, password)` logs in through `/login`. The admin credentials are exported by `nopdrive.mjs` as `ADMIN_EMAIL` and `ADMIN_PASSWORD`.
- `run.log(message)` adds a line to `steps.md`.

A journey fails, and `drive` exits 1, on:

- any exception;
- any failed `check`;
- **any HTTP 5xx** response the page sees.

Browser console errors are recorded but don't fail the run.

Stable handles in this repo, taken from the Razor views:

- Element ids from `asp-for`, such as `#q`, `#Email`, `#BillingNewAddress_FirstName`, `#termsofservice`.
- Semantic button classes: `.search-box-button`, `.search-button`, `.add-to-cart-button`, `.new-address-next-step-button`, `.confirm-order-next-step-button`.
- Header links: `.ico-login`, `.ico-logout`, `.ico-cart` with its `.cart-qty`, `.ico-account`.
- Product-scoped ids: `#add-to-cart-button-<productId>`, `#product_enteredQuantity_<productId>`, `#price-value-<productId>`.

Prefer these over visible text, which is localized, and over coordinates. The exact handles for each feature are in `features/`.

For a quick manual look, open the instance URL in a browser. Scripted journeys are the proof.

## Evidence

Each journey writes `$NOPVERIFY_EVIDENCE/<UTC stamp>-<journey>/`:

- `NN-<label>.png`, the screenshots, in order;
- `steps.md`, a timestamped action log including every DB query and its result;
- `result.json` with passed/failed, every check, any 5xx responses, and console errors;
- `trace.zip`, a Playwright trace. Open it with `cd /tmp/nop-verify/.harness && npx playwright show-trace <zip>`;
- `video/*.webm`.

`NOPVERIFY_EVIDENCE` defaults to `/opt/cursor/artifacts/verify-nopcommerce` when `/opt/cursor/artifacts` is writable, and to `/tmp/nop-verify-evidence` otherwise. It sits outside `/tmp/nop-verify/<name>` on purpose, so `cleanup` never deletes it.

Proof standards:

- **Drive the real user path:** header search, buttons, forms. Don't call internal endpoints or set state in SQL to reach a step. `run.db` is for **reading** side effects. Write to the database only to set up a precondition the UI can't reach, and say so with `run.log`.
- **Capture the action and the result:** take a screenshot before the submit and after it, not just the final page.
- **Check side effects next to what's visible:** for example, the results equal the matching rows in `"Product"`, an `"Order"` row has the right email, item and total, or a `"ShoppingCartItem"` row exists. A page that says "success" is not enough.
- **No mocks:** the install inputs switch off the only outbound calls during install (the nopcommerce.com newsletter and language packs). Checkout uses the offline Check / Money Order method. PayPal Commerce is listed at checkout but needs live credentials, so say it is unproven rather than faking it.
- **Don't weaken a journey:** when it fails because sample data lacks a precondition, report the failure and record the reason in that feature's Gotchas.

## Cleanup

```bash
$V/nopverify.sh stop       # stop the app; keep the build, database and install state for a fast relaunch
$V/nopverify.sh cleanup    # stop, DROP DATABASE nopverify_<name>, rm -rf /tmp/nop-verify/<name>
NOPVERIFY_NAME=pr42 NOPVERIFY_PORT=8092 $V/nopverify.sh cleanup
```

`stop` and `cleanup` kill only the pid recorded in `dotnet.pid` and the instance's own tmux session. **Never kill by process name:** the shared port-8080 `dotnet run` and its MSBuild nodes run on this machine too. Neither command touches the evidence folder or the Playwright install in `/tmp/nop-verify/.harness`. After a failed launch or journey, run `cleanup` (or `stop`) before trying again so you don't strand a process holding the port.

## Helpers

| File | Invocation |
| --- | --- |
| `scripts/nopverify.sh` | `nopverify.sh {launch [--fresh\|--no-install\|--skip-build], doctor, url, harness, drive <journey.mjs>, psql [args], logs [N], stop, cleanup, help}`, configured by `NOPVERIFY_NAME`, `NOPVERIFY_PORT`, `NOPVERIFY_EVIDENCE` |
| `scripts/nopdrive.mjs` | Imported by journeys: `const { journey } = await import(process.env.NOPDRIVE)`, or `import { journey } from '../nopdrive.mjs'` from `scripts/journeys/` |
| `scripts/journeys/search.mjs` | `nopverify.sh drive $V/journeys/search.mjs [query]` |
| `scripts/journeys/cart.mjs` | `nopverify.sh drive $V/journeys/cart.mjs` (add Asus Laptop, view, update quantity, terms, continue, remove) |

`nopverify.sh psql -c '<sql>'` opens psql on the instance database. PostgreSQL identifiers are quoted PascalCase, for example `"Product"."Name"`, `"Order"."CustomOrderNumber"`, `"Customer"."Email"`.

Unit and integration tests are separate: `dotnet test src/Tests/Nop.Tests/Nop.Tests.csproj -c Release`. They complement a driven journey but don't replace it.

## Feature map

`features/README.md` indexes the user-facing features. Each feature file says how to reach it, which handles drive it, and what end state proves it. When you verify something the map doesn't cover, extend the map.
