# Product page

The product details page a shopper lands on from search, a category or the home page: name, price, pictures,
breadcrumb, stock, quantity box and Add to cart. Code: `Views/Product/ProductTemplate.Simple.cshtml` (and
`ProductTemplate.Grouped.cshtml`), partials `_ProductPrice`, `_AddToCart`, `_ProductBreadcrumb`, `_ProductDetailsPictures`;
`ProductController.ProductDetails`.

## Sub-features

- Simple product template vs grouped product template (grouped products show one block per variant).
- Price block (`#price-value-<productId>`; old price, discounted price, tier prices, "call for price").
- Picture gallery (`.picture-gallery .picture img`, thumbnails), videos.
- Breadcrumb (`.breadcrumb li`), manufacturer, SKU/GTIN, availability/stock.
- Product attributes (required attributes block Add to cart until chosen), customer-entered price, rental dates.
- Quantity box `#product_enteredQuantity_<productId>`, Add to cart `#add-to-cart-button-<productId>`,
  Add to wishlist, Compare, Email a friend, reviews, related and also-purchased products.

## How to get to it (user POV)

1. Search for "lenovo" and click "Lenovo IdeaCentre" in the results.
2. Menu Computers > Desktops > Lenovo IdeaCentre.
3. Directly by SEO URL: `/lenovo-ideacentre` (slug = product `UrlRecord`).

## Driving it with Playwright (`nopverify.sh drive <name> product_page`)

- Product form: `#product-details-form`; product id: `#product-details-form article[data-productid]` (helper `_flows.product_id`).
- Name: `.product-essential .product-name h1`; price: `#price-value-<id>`; breadcrumb: `.breadcrumb li`.
- Picture: `.product-essential .picture-gallery .picture img`.
- Quantity: `#product_enteredQuantity_<id>`; Add to cart: `#add-to-cart-button-<id>`.
- DB: `select "Name","Price" from "Product" where "Id" = <id>`.

End state that proves it: reached from search, the URL is `/lenovo-ideacentre`, the page shows "Lenovo IdeaCentre",
`$500.00`, breadcrumb with "Desktops", a visible picture, quantity 1 and a visible Add to cart button, and name and price
equal the `Product` row; the direct SEO URL renders the same product.

## Gotchas

- Pick sample products carefully: "Apple MacBook Pro" has minimum quantity 2; "Build your own computer",
  "Nike Floral Roshe...", "adidas Consortium...", "Custom T-Shirt", "Obey Propaganda Hat" and "Nike Tailwind..." have
  required attributes; "Reversible Horseferry Check Belt" has stock 0; "Nikon D5500 DSLR" is a grouped product.
  "Lenovo IdeaCentre" ($500, Desktops) has none of these, which is why `_flows.PRODUCT` uses it.
- `#price-value-<id>` only exists when there is no discount price; with a discount, read `.discounted-price`.
- The sample catalog has 47 product rows (45 named products, plus grouped variants).
