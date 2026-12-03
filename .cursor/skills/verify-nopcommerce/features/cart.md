# Shopping cart

The cart at `/cart` lists what the shopper added, with unit price, quantity and subtotal per line, plus order totals. Shoppers can change quantities, remove lines, and must accept the terms of service before continuing to checkout.

## Sub-features

- `cart-view` lists each line (`.cart .product-name`, `.qty-input`, `.product-subtotal`) and the totals (`.cart-total`, `.order-total`).
- `cart-update-qty` changes a line's quantity and recalculates its subtotal and the totals.
- `cart-remove` removes a line with its `.remove-btn` button.
- `cart-empty` shows the empty-cart message (`.order-summary-content .no-data`).
- `cart-terms` requires `#termsofservice` before `#checkout` proceeds.
- `cart-header-count` keeps the header `.ico-cart .cart-qty` in sync.
- `cart-flyout` shows the mini cart (`#flyout-cart`) when hovering the header cart link.

## How to get to it (user POV)

- Click "Shopping cart" in the header (`.ico-cart`).
- Click the link in the success bar after adding a product.
- Open `/cart` directly.

## Driving it with nopdrive

Preconditions:

- Baseline state, with a guest cart that holds one Asus Laptop (id 5). Add it through the product page as in `product-page.md`, not with SQL.

Steps:

- **View.** `run.goto('/cart')`. One `.cart tbody tr` row has `.product-name` "Asus Laptop", `.qty-input` `1`, and `.product-subtotal` "$1,500.00".
- **Update quantity.** `run.fill('.cart .qty-input', '3')`, then press Tab; the field's `change` handler clicks the hidden `#updatecart`, and the form posts `/cart` and reloads. `.product-subtotal` shows "$4,500.00", and the header `.cart-qty` reads "(3)". DB check: `select "Quantity" from "ShoppingCartItem" where "ProductId" = 5` returns `3`.
- **Terms required.** Click `#checkout` with `#termsofservice` unchecked. `#terms-of-service-warning-box` appears and the URL stays `/cart`.
- **Continue.** Close the warning dialog (`.ui-dialog-titlebar-close`), check `#termsofservice` and click `#checkout`. A guest lands on `/login/checkoutasguest?returnUrl=%2Fcart` (see `checkout.md`).
- **Remove.** Back on `/cart`, click the line's `.remove-btn`; it submits `updatecart` with that line's `removefromcart` value. `.order-summary-content .no-data` shows the empty-cart message. DB check: no `"ShoppingCartItem"` rows remain for that customer.
- **Proof.** Screenshot before and after each change, and pair each with the `"ShoppingCartItem"` query for the guest's `"CustomerId"`. You can find that id from the newest row: `select "CustomerId" from "ShoppingCartItem" order by "Id" desc limit 1`.

## Gotchas

- `#updatecart` is `display: none`, so it can't be clicked. Change the quantity box and blur it instead.
- The cart form posts and reloads the whole page. Wait for the `POST /cart` response and the load after a quantity change or `.remove-btn`.
- `/cart` fires its own AJAX on load (`cart/selectshippingoption`, `shoppingcart/checkoutattributechange`). Call `run.waitAjax()` before editing a quantity, or the change can be lost.
- `#terms-of-service-warning-box` opens as a modal jQuery UI dialog that blocks `#termsofservice` until it's closed.
- Products with a minimum quantity, such as Apple MacBook Pro (2), show a warning in the line's `.message-error` when the quantity drops below it.
- Totals include shipping and tax only once they're estimable. Before an address is known, shipping shows as "Calculated during checkout". Use `.order-total` for assertions only after checkout.
- Guest carts are tied to a guest customer cookie. A new browser context means a new, empty cart.
