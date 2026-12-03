# Product page

A product's own page at `/<seo-slug>` shows its name, pictures, price, availability and description. For configurable products it also shows the attribute choices, and it lets the shopper pick a quantity and add the product to the cart or wishlist.

## Sub-features

- `product-details` shows the name (`h1`), price, SKU, stock, and short and full descriptions.
- `product-attributes` offers the required and optional attribute controls, and the price updates as choices change.
- `product-add-to-cart` adds the configured product and quantity to the cart with a success bar notification.
- `product-validation` blocks add-to-cart with error notifications when required attributes are missing or the quantity breaks the product's rules.
- `product-wishlist-compare` adds the product to the wishlist (`.add-to-wishlist-button`) or the compare list (`.add-to-compare-list-button`).

## How to get to it (user POV)

- Click a product title or picture on the home page, in a category, or in search results.
- Open its SEO URL directly, for example `/apple-macbook-pro` or `/build-your-own-computer`.

## Driving it with nopdrive

Preconditions:

- Baseline state from `features/README.md`, and a fresh browser context, so the guest has an empty cart.

Steps:

- **Details.** `run.goto('/asus-laptop')`. `.product-essential .product-name h1` reads "Asus Laptop", and `#price-value-5` shows "$1,500.00".
- **Simple add to cart.** Click `#add-to-cart-button-5`, then `run.waitAjax()`. `#bar-notification .bar-notification.success .content` says the product was added, and the header `.ico-cart .cart-qty` reads "(1)". DB check: `select "Quantity" from "ShoppingCartItem" where "ProductId" = 5 and "ShoppingCartTypeId" = 1` returns `1`.
- **Minimum quantity.** `run.goto('/apple-macbook-pro')`. `#product_enteredQuantity_4` is prefilled with `2`, because the product's minimum quantity is 2. Set it to `1`, click `#add-to-cart-button-4`, then `run.waitAjax()`. `.bar-notification.error .content` mentions the minimum quantity, and no `"ShoppingCartItem"` row exists for product 4.
- **Required attributes.** `run.goto('/build-your-own-computer')` and click `#add-to-cart-button-1` without choosing RAM or HDD. `.bar-notification.error` lists the missing attributes. Then:
  - choose RAM in `#product_attribute_2` (select, for example value `5`, "8GB");
  - pick an HDD radio `#product_attribute_3_7` ("400 GB");
  - click `#add-to-cart-button-1` again.

  It now succeeds, and `#price-value-1` reflects the chosen options. DB check: the cart row's `"AttributesXml"` contains the chosen value ids.
- **Proof.** Screenshot the page before clicking, the bar notification after clicking, and the header cart count. Pair them with the `"ShoppingCartItem"` query.

## Gotchas

- Add to cart is AJAX (`AjaxCart.addproducttocart_details`), so the page doesn't navigate. Wait for the bar notification or for `jQuery.active === 0`. The bar notification auto-hides after about 3.5 s on success, so screenshot it promptly.
- Apple MacBook Pro's minimum quantity of 2 means adding a quantity of 1 fails by design. Don't change the quantity to make another journey pass.
- Attribute control ids are `product_attribute_<mappingId>`, not the attribute id. Build your own computer uses mapping ids 1 to 5 in fresh sample data: Processor, RAM, HDD, OS and Software. Reselect by label if the data changes.
- Gift cards (ids 42 to 44) ask for recipient and sender fields before add to cart.
- Shipping-related prices and stock messages depend on settings. Read them from the page rather than hardcoding them, except where this file states sample values.
