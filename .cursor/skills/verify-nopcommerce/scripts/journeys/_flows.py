"""Storefront steps shared by journeys. Selectors come from Nop.Web views (paths noted per helper)."""
import re

# Sample-data product with no required attributes, minimum quantity 1, stock 10000, $500.
PRODUCT = {"name": "Lenovo IdeaCentre", "sename": "lenovo-ideacentre", "price": "$500.00", "category": "Desktops"}


def header_search(r, term):
    """Views/Shared/Components/SearchBox/Default.cshtml"""
    p = r.page
    r.fill(p.locator("#small-searchterms"), term)
    r.click(p.locator("#small-search-box-form button.search-box-button"))
    p.wait_for_url(re.compile(r"/search\?q="))
    p.wait_for_load_state("domcontentloaded")


def result_titles(r):
    """Views/Catalog/_ProductsInGridOrLines.cshtml + Views/Shared/_ProductBox.cshtml"""
    return [t.strip() for t in r.page.locator(".search-results .product-item .product-title a").all_inner_texts()]


def open_product_from_results(r, name):
    p = r.page
    r.click(p.locator(".search-results .product-item .product-title a", has_text=name).first)
    p.wait_for_selector("#product-details-form")


def product_id(r):
    """Views/Product/ProductTemplate.Simple.cshtml: <article data-productid=...> inside #product-details-form"""
    return r.page.locator("#product-details-form article[data-productid]").first.get_attribute("data-productid")


def add_to_cart_on_product_page(r):
    """Views/Product/_AddToCart.cshtml; success shows #bar-notification (Views/Shared/_Notifications.cshtml)."""
    p = r.page
    pid = product_id(r)
    with p.expect_response(lambda resp: "/addproducttocart/details/" in resp.url.lower()) as info:
        r.click(p.locator(f"#add-to-cart-button-{pid}"))
    r.check(info.value.ok, f"add-to-cart AJAX returned {info.value.status}")
    bar = p.locator("#bar-notification .content")
    bar.wait_for(state="visible")
    return pid, bar.inner_text().strip()


def header_cart_qty(r):
    """Views/Shared/Components/HeaderLinks/Default.cshtml: #topcartlink .cart-qty -> "(N)" """
    txt = r.page.locator("#topcartlink .cart-qty").inner_text()
    m = re.search(r"\d+", txt)
    return int(m.group()) if m else 0


def open_cart(r):
    p = r.page
    r.click(p.locator("#topcartlink a.ico-cart"))
    p.wait_for_url(re.compile(r"/cart$"))


def cart_rows(r):
    """Views/Shared/Components/OrderSummary/Default.cshtml: table.cart rows."""
    rows = []
    for row in r.page.locator("table.cart tbody tr").all():
        rows.append({
            "name": row.locator("a.product-name").inner_text().strip(),
            "unit_price": row.locator(".product-unit-price").inner_text().strip(),
            "qty": row.locator("input.qty-input").input_value(),
            "subtotal": row.locator("td.subtotal .product-subtotal").inner_text().strip(),
        })
    return rows
