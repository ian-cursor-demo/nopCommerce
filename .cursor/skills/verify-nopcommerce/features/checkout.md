# Checkout

Checkout turns the cart into an order. With the sample settings it is a one-page checkout at `/onepagecheckout`, with these steps in order: billing address, shipping address, shipping method, payment method, payment info, and confirm. Guests may check out. The flow ends on an order-completed page showing the order number.

## Sub-features

- `checkout-guest` continues as a guest from the login prompt (`.checkout-as-guest-button`).
- `checkout-registered` checks out as a logged-in customer with saved addresses (`.select-billing-address-button`).
- `checkout-billing` enters a new billing address; "Ship to the same address" is on by default.
- `checkout-shipping-method` picks a shipping option (`input[name="shippingoption"]`).
- `checkout-payment` picks Check / Money Order (`input[value="Payments.CheckMoneyOrder"]`) and continues past its info step.
- `checkout-confirm` places the order (`.confirm-order-next-step-button`).
- `checkout-completed` shows `.order-completed .order-number`, with a link to the order details.

## How to get to it (user POV)

- From `/cart`, accept the terms of service (`#termsofservice`) and click Checkout (`#checkout`).
- As a guest, choose "Checkout as Guest" on the login prompt that follows.

## Driving it with nopdrive

Preconditions:

- Baseline state, plus a guest cart with Asus Laptop (id 5), added through the product page.

Steps:

- **Enter checkout.** `run.goto('/cart')`, check `#termsofservice`, click `#checkout`, then click `.checkout-as-guest-button`. The URL becomes `/onepagecheckout` and `#opc-billing` is the active step.
- **Billing address.** Fill these fields:
  - `#BillingNewAddress_FirstName`, `#BillingNewAddress_LastName`;
  - `#BillingNewAddress_Email`, using a demo-only address such as `shopper@example.com`;
  - select `#BillingNewAddress_CountryId` = `237` (United States of America), then wait for AJAX to fill the states;
  - `#BillingNewAddress_StateProvinceId` = `1828` (New York);
  - `#BillingNewAddress_City`, `#BillingNewAddress_Address1`, `#BillingNewAddress_ZipPostalCode`, `#BillingNewAddress_PhoneNumber`.

  Click `#billing-buttons-container .new-address-next-step-button`, then `run.waitAjax()`. `#opc-shipping_method` becomes active, because "Ship to the same address" skips the shipping address step.
- **Shipping method.** Check `input[name="shippingoption"]` for "Ground" (the first option), click `.shipping-method-next-step-button`, then `run.waitAjax()`.
- **Payment method.** Check `input[name="paymentmethod"][value="Payments.CheckMoneyOrder"]`, click `.payment-method-next-step-button`, then `run.waitAjax()`. The payment info step shows the mailing instructions; click `.payment-info-next-step-button`, then `run.waitAjax()`.
- **Confirm.** `#opc-confirm_order` lists the cart and totals. Click `.confirm-order-next-step-button`. The URL becomes `/checkout/completed/<orderId>` and `.order-completed .order-number strong` shows the order number.
- **Side effects.** Run `select o."Id", o."OrderTotal", o."PaymentMethodSystemName", a."Email" from "Order" o join "Address" a on a."Id" = o."BillingAddressId" order by o."Id" desc limit 1`. It must show `Payments.CheckMoneyOrder`, the email you entered, and a total equal to the confirm step's `.order-total`. `"OrderItem"` must have product 5 with quantity 1, and `"ShoppingCartItem"` must be empty for that customer.
- **Proof.** Screenshot the cart with terms checked, each completed step, the confirm step, and the completed page. Pair them with the queries above.

## Gotchas

- Every step is AJAX inside one page, and the active step's container changes. Wait for the next step's buttons container (`#shipping-method-buttons-container`, `#payment-method-buttons-container`, and so on) to be visible after `run.waitAjax()`.
- Choosing the country reloads the state list over AJAX. Select the state only after it arrives, or the state silently stays empty and validation fails.
- City, street address, ZIP and phone are required in the sample address settings.
- PayPal Commerce is listed among the payment methods but needs live credentials. Don't use it, and report it as unproven.
- Placing an order sends emails through the queued email table only; no SMTP account is configured. Check `"QueuedEmail"` rows if email is part of the claim, not an inbox.
- Order numbers come from database ids. After earlier journeys they aren't 1, so read the number from the page.
