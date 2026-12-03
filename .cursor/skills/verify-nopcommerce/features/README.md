# nopCommerce verification map

This folder is the maintained source for verifying the user-facing behavior of the nopCommerce storefront. Read this index before driving the app, then use the matching feature file as the recipe.

## Baseline preconditions

- An instance launched by `nopverify.sh launch` (default `http://127.0.0.1:8090`, database `nopverify_default`) printed `READY`, and `nopverify.sh doctor` prints `HEALTHY`.
- The store was installed with **sample data**, country `US-en-US`, and the demo admin `admin@example.com` / `Verify-Admin1!`.
- Sample data includes:
  - "Build your own computer" (id 1, slug `build-your-own-computer`, required attributes);
  - "Apple MacBook Pro" (id 4, slug `apple-macbook-pro`, $1,800, **minimum quantity 2**);
  - "Asus Laptop" (id 5, `asus-laptop`, $1,500);
  - "Lenovo Thinkpad Carbon Laptop" (id 9, `lenovo-thinkpad-carbon-laptop`, $1,360).
- Store settings at install time:
  - one-page checkout is on, guest checkout is allowed, and the terms-of-service checkbox is on the cart page;
  - shipping is "Shipping.FixedByWeightByTotal" (Ground, Next Day Air, 2nd Day Air);
  - payment methods are Check / Money Order, Manual (credit card), and PayPal Commerce;
  - search minimum length is 3, with 6 results per page.
- Never drive an instance this run didn't start, and never drive port 8080.

## Driving conventions

- Start each recipe from a fresh browser context, so the shopper is a new guest with an empty cart, unless its preconditions say otherwise. `nopdrive.mjs` gives each journey its own context.
- Prefer ids from `asp-for` and the semantic button classes listed in each file over visible text, which is localized.
- Many storefront actions are jQuery AJAX (add to cart, cart updates, one-page checkout steps, autocomplete). Call `run.waitAjax()` or wait for the resulting element, not a fixed sleep.
- Journeys that mutate state (cart, orders) leave rows behind. Use `launch --fresh` when a recipe needs pristine sample data.

## Proof and skip reporting

- Capture the user action and the resulting state with `run.shot`, not only the final page.
- Pair what's visible with a read-only `run.db` query of the stored state: `"Product"`, `"ShoppingCartItem"`, `"Order"`, `"OrderItem"`, `"Customer"`.
- Record the feature and the entry point you used. If you drove only the header search, don't report the search-page form as verified.
- When a path is unreachable, report the attempted step and the unmet precondition. Never weaken the journey to make it pass.

## Feature entry contract

Each feature file has an H1 and a paragraph describing the user-visible behavior, then four H2s in this order: `Sub-features`, `How to get to it (user POV)`, `Driving it with nopdrive`, and `Gotchas`.

## Features

| Feature | File | Scripted journey | Status |
| --- | --- | --- | --- |
| Product search | [search.md](./search.md) | `scripts/journeys/search.mjs` | Proven end to end |
| Product page | [product-page.md](./product-page.md) | none yet | Recipe from the repo's views and sample data; not yet executed |
| Shopping cart | [cart.md](./cart.md) | none yet | Recipe from the repo's views and sample data; not yet executed |
| Checkout | [checkout.md](./checkout.md) | none yet | Recipe from the repo's views and sample data; not yet executed |

When you drive a recipe that hasn't been executed, turn it into a journey under `scripts/journeys/`, fix any handle that turns out wrong, and update the status here.
