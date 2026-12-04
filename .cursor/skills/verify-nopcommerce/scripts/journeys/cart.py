"""Cart: add from product page, header count, cart page row, change quantity, remove; ShoppingCartItem rows follow."""
import _flows as f


def cart_db(r, customer_id):
    return r.db(f"""select sci."Quantity", p."Name" from "ShoppingCartItem" sci join "Product" p on p."Id" = sci."ProductId"
                    where sci."CustomerId" = {customer_id} and sci."ShoppingCartTypeId" = 1""")


def run(r):
    p = r.page
    prod = f.PRODUCT

    r.step("open the product and add it to the cart")
    p.goto(r.url("/"))
    f.header_search(r, "lenovo")
    f.open_product_from_results(r, prod["name"])
    pid, message = f.add_to_cart_on_product_page(r)
    r.fact("bar_notification", message)
    r.check("added to your shopping cart" in message, "bar notification confirms the add")
    r.check(f.header_cart_qty(r) == 1, "header cart count shows (1)")
    r.shot("added-to-cart")

    rows = r.db(f"""select sci."CustomerId" from "ShoppingCartItem" sci where sci."ProductId" = {int(pid)}
                    and sci."ShoppingCartTypeId" = 1 order by sci."Id" desc limit 1""")
    r.check(len(rows) == 1, "a ShoppingCartItem row exists for the product")
    customer_id = int(rows[0][0])
    r.fact("guest_customer_id", customer_id)
    r.check(cart_db(r, customer_id) == [["1", prod["name"]]], "DB cart for this guest = 1 x product")

    r.step("open the cart page from the header")
    f.open_cart(r)
    rows = f.cart_rows(r)
    r.fact("cart_rows", rows)
    r.check(len(rows) == 1 and rows[0]["name"] == prod["name"], "cart lists exactly the product")
    r.check(rows[0]["unit_price"] == prod["price"] and rows[0]["qty"] == "1", "unit price and quantity 1")
    r.shot("cart")

    r.step("change quantity to 2 (qty input onchange submits #updatecart)")
    qty = p.locator("table.cart input.qty-input").first
    r.click(qty)
    qty.fill("2")
    with p.expect_navigation():
        qty.dispatch_event("change")
    rows = f.cart_rows(r)
    r.check(rows[0]["qty"] == "2" and rows[0]["subtotal"] == "$1,000.00", "quantity 2, line total $1,000.00")
    r.check(f.header_cart_qty(r) == 2, "header cart count shows (2)")
    r.check(cart_db(r, customer_id) == [["2", prod["name"]]], "DB cart quantity updated to 2")
    r.shot("cart-qty-2")

    r.step("remove the line")
    with p.expect_navigation():
        r.click(p.locator("table.cart td.remove-from-cart button.remove-btn").first)
    empty = p.locator(".order-summary-content .no-data")
    r.check(empty.is_visible(), f"empty-cart message shown: '{empty.inner_text().strip()}'")
    r.check(f.header_cart_qty(r) == 0, "header cart count shows (0)")
    r.check(cart_db(r, customer_id) == [], "DB cart for this guest is empty")
    r.shot("cart-empty")
