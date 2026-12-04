# nopCommerce feature map

User-facing features of the storefront and admin, from a shopper's or store owner's point of view. Each file says
how to reach the feature, which journey in `../scripts/journeys/` drives it, what end state proves it, and the gotchas
found while driving it. All journeys assume an instance installed with sample data (`nopverify.sh up <name>`).

| Feature | File | Journey | Proven end state |
| --- | --- | --- | --- |
| Product search | [search.md](search.md) | `search` | results page lists matching products; `SearchTerm` row recorded; no-result message for nonsense |
| Product page | [product-page.md](product-page.md) | `product_page` | name, price, breadcrumb, picture and add-to-cart match the `Product` row |
| Shopping cart | [cart.md](cart.md) | `cart` | add, change quantity and remove reflected in header, cart page and `ShoppingCartItem` |
| Checkout | [checkout.md](checkout.md) | `guest_checkout` | guest order placed with Check/Money Order; `Order` row matches; admin order page shows it |

The install wizard is driven by `nopverify.sh up` (journey `install_wizard`) and is not mapped as a feature yet.

Not mapped yet (add a file and a journey when a change touches them): customer registration/login/account pages,
registered-customer checkout and the multi-step (non one-page) checkout, wishlist, compare, product reviews,
category/manufacturer browsing and filters, discounts and gift cards, admin catalog/order/customer management,
multi-store and multi-language, plugins (PayPal, UPS, Avalara, ...).
