"""Product page: reach it from search results, check name/price/breadcrumb/picture/add-to-cart, and the direct SEO URL."""
import _flows as f


def run(r):
    p = r.page
    prod = f.PRODUCT

    r.step("reach the product from search results")
    p.goto(r.url("/"))
    f.header_search(r, "lenovo")
    f.open_product_from_results(r, prod["name"])
    r.check(p.url.rstrip("/").endswith("/" + prod["sename"]), f"URL is the product SEO slug /{prod['sename']}")
    pid = f.product_id(r)
    r.fact("product_id", pid)

    r.step("check what the shopper sees")
    name = p.locator(".product-essential .product-name h1").inner_text().strip()
    price = p.locator(f"#price-value-{pid}").inner_text().strip()
    crumbs = [c.strip() for c in p.locator(".breadcrumb li").all_inner_texts()]
    r.fact("name", name)
    r.fact("price", price)
    r.fact("breadcrumb", crumbs)
    r.check(name == prod["name"], f"h1 shows '{prod['name']}'")
    r.check(price == prod["price"], f"price shows {prod['price']}")
    r.check(any(prod["category"] in c for c in crumbs), f"breadcrumb includes category '{prod['category']}'")
    r.check(p.locator(".product-essential .picture-gallery .picture img").first.is_visible(), "main product picture is visible")
    r.check(p.locator(f"#product_enteredQuantity_{pid}").input_value() == "1", "quantity defaults to 1")
    r.check(p.locator(f"#add-to-cart-button-{pid}").is_visible(), "Add to cart button is visible")
    r.shot("product-page", full_page=True)

    db_price = r.db(f"""select "Name", "Price" from "Product" where "Id" = {int(pid)}""")[0]
    r.fact("db_product", db_price)
    r.check(db_price[0] == prod["name"] and float(db_price[1]) == float(prod["price"].strip("$").replace(",", "")),
            "page name and price match the Product row")

    r.step("open the same product directly by its SEO URL")
    p.goto(r.url("/" + prod["sename"]))
    r.check(p.locator(".product-essential .product-name h1").inner_text().strip() == prod["name"], "direct URL renders the same product")
