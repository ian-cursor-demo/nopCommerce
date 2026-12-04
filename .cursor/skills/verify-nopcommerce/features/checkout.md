# Checkout

From the cart to a placed order: terms of service, guest-or-login choice, one-page checkout (billing address, shipping
method, payment method, payment info, confirm) and the "Thank you" page; the order then appears in admin. Code:
`Views/Customer/Login.cshtml` (checkout-as-guest block), `Views/Checkout/OnePageCheckout.cshtml` and `Opc*.cshtml`,
`Views/Checkout/Completed.cshtml`, `CheckoutController`, `OrderProcessingService`; admin `Areas/Admin/Views/Order/Edit.cshtml`.

## Sub-features

- Guest checkout (`AnonymousCheckoutAllowed` = true after install) vs registered-customer checkout.
- One-page checkout (`OnePageCheckoutEnabled` = true after install) vs the multi-step pages (`BillingAddress.cshtml`, ...).
- Billing address form (prefix `BillingNewAddress_`), "ship to the same address" `#ShipToSameAddress`, shipping address step.
- Shipping methods from `Shipping.FixedByWeightByTotal` (Ground / Next Day Air / 2nd Day Air); pickup in store.
- Payment methods: Check / Money Order (`Payments.CheckMoneyOrder`, no external calls), Manual credit card (`Payments.Manual`),
  PayPal Commerce (external; not driven).
- Confirm step totals `tr.order-total .value-summary`; completion page order number; order notes and queued emails.

## How to get to it (user POV)

1. Put a product in the cart, open "Shopping cart", tick "I agree with the terms of service", press CHECKOUT.
2. On "Welcome, Please Sign In!" press "CHECKOUT AS GUEST".
3. Fill the billing address, press CONTINUE; pick a shipping method, CONTINUE; pick "Check / Money Order", CONTINUE;
   CONTINUE on payment information; press CONFIRM.
4. Store owner: Admin > Sales > Orders > the new order.

## Driving it with Playwright (`nopverify.sh drive <name> guest_checkout`)

- Cart: `#termsofservice`, `#checkout`; guest choice page URL `/login/checkoutasguest`, button `button.checkout-as-guest-button`.
- Billing: `#BillingNewAddress_FirstName`, `_LastName`, `_Email`, `_CountryId` (label "United States of America"),
  `_StateProvinceId` (label "New York"), `_City`, `_Address1`, `_ZipPostalCode`, `_PhoneNumber`;
  continue `#billing-buttons-container .new-address-next-step-button`.
- Steps: `#checkout-step-shipping-method` → `#shipping-methods-form input[name='shippingoption']` →
  `.shipping-method-next-step-button`; `#checkout-step-payment-method` →
  `#payment-method-block input[value='Payments.CheckMoneyOrder']` → `.payment-method-next-step-button`;
  `#checkout-step-payment-info` → `.payment-info-next-step-button`; `#checkout-step-confirm-order` →
  `.confirm-order-next-step-button`.
- Completed: URL `/checkout/completed/<id>`, `.order-completed .title`, `.order-completed .order-number`.
- DB: `"Order"` by `"CustomOrderNumber"` joined to `"Address"` (billing email), `"OrderItem"`, `"Product"`.
- Admin: `r.admin_login()`, then `/Admin/Order/Edit/<order id>`.

End state that proves it: "Your order has been successfully processed!" with an order number; exactly one order line in
PostgreSQL for that number with the run's unique guest email, "Lenovo IdeaCentre" x 1, `Payments.CheckMoneyOrder`,
order and payment status 10 (Pending), and `OrderTotal` equal to the confirm-page total; the admin order page shows the
guest email and product.

## Gotchas

- The country is preselected as the United States, so "New York" is already in the state list on load. Selecting
  the country still reloads the list over AJAX (`/country/getstatesbycountryid/`), and a state chosen before that
  response lands is silently wiped; Continue then stays on the billing step. Wrap the country `select_option` in
  `expect_response` for that URL, then select the state and assert it stuck. Waiting for the option to exist is not
  enough: it passed in one run and failed on a fresh instance.
- Use a unique email per run (the journey uses `guest-<epoch>@verify.local`) so DB lookups are unambiguous.
- Sample data already contains 5 orders, so the first new order number is 6. Never hardcode it; read `.order-number`.
- With sample data, Ground costs $0.00 and there is no tax for New York, so the order total equals the product price.
- The "ship to the same address" checkbox label renders as the raw text `ShipToSameAddress` instead of the resource
  "Ship to the same address" (resource `Checkout.ShipToSameAddress` exists in the DB). Observed on `demo/base`; not
  investigated. Do not select it by its label text.
- Order emails are queued in `"QueuedEmail"` (order notes say so), not sent; there is no SMTP in an instance.
