# Shopping cart

Adding products, the header cart count and flyout, and the `/cart` page where a shopper changes quantities, removes
lines and starts checkout. Code: `Views/Product/_AddToCart.cshtml` (AJAX `addproducttocart/details/{productId}/{type}`),
`Views/ShoppingCart/Cart.cshtml` → `Views/Shared/Components/OrderSummary/Default.cshtml`,
`Views/Shared/Components/OrderTotals/Default.cshtml`, `ShoppingCartController`.

## Sub-features

- Add to cart from the product page (bar notification `#bar-notification`) and from product boxes in lists.
- Header link `#topcartlink` with count `.cart-qty` ("(N)") and the flyout cart.
- Cart page table `table.cart`: product link, unit price, quantity input, line subtotal, remove button.
- Update quantity (quantity input `onchange` clicks hidden `#updatecart`), remove line, Continue shopping.
- Discount code and gift card boxes, estimate shipping, checkout attributes, order totals table `table.cart-total`.
- Terms of service checkbox `#termsofservice` and Checkout button `#checkout` (start of checkout, see checkout.md).

## How to get to it (user POV)

1. On a product page press "Add to cart"; the green bar says "The product has been added to your shopping cart".
2. Click "Shopping cart (N)" at the top right (or the link in the green bar) to open `/cart`.
3. Change the quantity box and leave the field, or press the remove (x) button on a line.

## Driving it with Playwright (`nopverify.sh drive <name> cart`)

- Add: `_flows.add_to_cart_on_product_page` (clicks `#add-to-cart-button-<id>`, waits for the AJAX response and `#bar-notification .content`).
- Header count: `#topcartlink .cart-qty` (helper `_flows.header_cart_qty`); open cart: `#topcartlink a.ico-cart`.
- Rows: `table.cart tbody tr` with `a.product-name`, `.product-unit-price`, `input.qty-input`, `td.subtotal .product-subtotal`.
- Quantity change: fill `table.cart input.qty-input`, then `dispatch_event("change")` inside `expect_navigation()`.
- Remove: `table.cart td.remove-from-cart button.remove-btn`; empty cart: `.order-summary-content .no-data`.
- DB: `"ShoppingCartItem"` where `"ShoppingCartTypeId" = 1` (cart; 2 = wishlist) and `"CustomerId"` = the guest.

End state that proves it: after add, the header shows (1) and one `ShoppingCartItem` row (quantity 1) exists for a guest
customer; the cart page lists the product at $500.00 x 1; setting quantity 2 shows $1,000.00, header (2), DB quantity 2;
removing the line shows "Your Shopping Cart is empty!", header (0) and no rows for that customer.

## Gotchas

- The guest cart is tied to the browser cookie: each journey run is a new browser context, so a new guest `Customer`
  row. Find that guest via the newest `ShoppingCartItem` for the product (instances are private, so nothing else writes there).
- Filling the quantity input does not submit; the `change` event does. `fill` alone leaves the old quantity.
- The removal button sets a hidden checkbox and clicks the hidden `#updatecart`; it is a full form post, not AJAX.
- The checkout button refuses to proceed (jQuery dialog `#terms-of-service-warning-box`) unless `#termsofservice` is checked.
- Pages with the order summary (cart, checkout) log two 404s: `Themes/DefaultClean/Content/images/vote-up.png` and
  `vote-down.png`. `Themes/DefaultClean/Content/css/styles.css` (lines ~539/547) still references them, but the images
  left the theme when forums moved to a plugin (commit d7628c0973, #7336). Pre-existing; 4xx never fails a journey, and
  `summary.json` lists every 4xx URL under `client_errors_4xx` so new ones stand out.
