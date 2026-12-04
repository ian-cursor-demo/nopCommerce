"""Guest checkout: search -> product -> cart -> one-page checkout (Check/Money order) -> order row -> admin order page."""
import re
import time

import _flows as f


def run(r):
    p = r.page
    prod = f.PRODUCT
    email = f"guest-{int(time.time())}@verify.local"
    r.fact("guest_email", email)

    r.step("search, open product, add to cart")
    p.goto(r.url("/"))
    f.header_search(r, "lenovo")
    f.open_product_from_results(r, prod["name"])
    f.add_to_cart_on_product_page(r)
    f.open_cart(r)
    r.check([row["name"] for row in f.cart_rows(r)] == [prod["name"]], "cart holds the product")

    r.step("accept terms of service and press Checkout")
    p.locator("#termsofservice").check()
    r.click(p.locator("#checkout"))
    p.wait_for_url(re.compile(r"/login/checkoutasguest", re.I))
    r.shot("checkout-as-guest-choice")

    r.step("Checkout as Guest -> one page checkout")
    r.click(p.locator("button.checkout-as-guest-button"))
    p.wait_for_url(re.compile(r"/onepagecheckout", re.I))
    p.locator("#checkout-step-billing").wait_for(state="visible")

    r.step("billing address (Views/Shared/_CreateOrUpdateAddress.cshtml, prefix BillingNewAddress)")
    a = "#BillingNewAddress_"
    r.fill(p.locator(a + "FirstName"), "Vera")
    r.fill(p.locator(a + "LastName"), "Fication")
    r.fill(p.locator(a + "Email"), email)
    # The US is preselected, so its states are already listed; the country change still reloads the list over AJAX
    # and a state chosen before that response lands is wiped.
    with p.expect_response(lambda resp: "/country/getstatesbycountryid" in resp.url.lower()):
        p.locator(a + "CountryId").select_option(label="United States of America")
    p.wait_for_function(f"[...document.querySelectorAll('{a}StateProvinceId option')].some(o => o.text === 'New York')")
    p.locator(a + "StateProvinceId").select_option(label="New York")
    p.wait_for_timeout(300)
    r.check(p.locator(a + "StateProvinceId").input_value() not in ("", "0"), "state New York stays selected")
    r.fill(p.locator(a + "City"), "New York")
    r.fill(p.locator(a + "Address1"), "1 Verification Way")
    r.fill(p.locator(a + "ZipPostalCode"), "10001")
    r.fill(p.locator(a + "PhoneNumber"), "2125550100")
    ship_same = p.locator("#ShipToSameAddress")
    if ship_same.count():
        ship_same.check()
    r.shot("billing-filled")
    r.click(p.locator("#billing-buttons-container .new-address-next-step-button"))

    r.step("shipping method")
    p.locator("#checkout-step-shipping-method").wait_for(state="visible")
    options = p.locator("#shipping-methods-form input[name='shippingoption']")
    r.check(options.count() > 0, f"{options.count()} shipping options offered")
    options.first.check()
    r.fact("shipping_option", p.locator("#shipping-methods-form .method-name label").first.inner_text().strip())
    r.shot("shipping-method")
    r.click(p.locator("#shipping-method-buttons-container .shipping-method-next-step-button"))

    r.step("payment method: Check / Money Order")
    p.locator("#checkout-step-payment-method").wait_for(state="visible")
    p.locator("#payment-method-block input[value='Payments.CheckMoneyOrder']").check()
    r.shot("payment-method")
    r.click(p.locator("#payment-method-buttons-container .payment-method-next-step-button"))

    r.step("payment info")
    p.locator("#checkout-step-payment-info").wait_for(state="visible")
    r.click(p.locator("#payment-info-buttons-container .payment-info-next-step-button"))

    r.step("confirm order")
    p.locator("#checkout-step-confirm-order").wait_for(state="visible")
    total = p.locator("#checkout-step-confirm-order tr.order-total .value-summary").first.inner_text().strip()
    r.fact("confirm_page_total", total)
    r.shot("confirm-order", full_page=True)
    r.click(p.locator("#confirm-order-buttons-container .confirm-order-next-step-button"))
    p.wait_for_url(re.compile(r"/checkout/completed", re.I))

    title = p.locator(".order-completed .title").inner_text().strip()
    number = re.search(r"\d+", p.locator(".order-completed .order-number").inner_text()).group()
    r.fact("completed_title", title)
    r.fact("order_number", number)
    r.check("successfully processed" in title, "completion page says the order was processed")
    r.shot("order-completed")

    r.step("side effect: Order row in PostgreSQL")
    rows = r.db(f"""select o."Id", o."OrderTotal", o."OrderStatusId", o."PaymentStatusId", o."PaymentMethodSystemName",
                           a."Email", oi."Quantity", p."Name"
                    from "Order" o
                    join "Address" a on a."Id" = o."BillingAddressId"
                    join "OrderItem" oi on oi."OrderId" = o."Id"
                    join "Product" p on p."Id" = oi."ProductId"
                    where o."CustomOrderNumber" = '{number}'""")
    r.check(len(rows) == 1, "exactly one order line for that order number")
    oid, order_total, status_id, pay_status_id, pay_method, db_email, qty, pname = rows[0]
    r.fact("db_order", rows[0])
    r.check(db_email == email and pname == prod["name"] and qty == "1", "order billing email, product and quantity match")
    r.check(pay_method == "Payments.CheckMoneyOrder", "payment method stored as Check/Money order")
    r.check(status_id == "10" and pay_status_id == "10", "order is Pending with payment Pending (10/10)")
    r.check(f"${float(order_total):,.2f}" == total, f"stored total {order_total} matches confirm page {total}")

    r.step("admin sees the order")
    r.admin_login()
    p.goto(r.url(f"/Admin/Order/Edit/{oid}"))
    body = p.locator("body").inner_text()
    r.check(email in body and prod["name"] in body, "admin order page shows the guest email and product")
    r.shot("admin-order")
