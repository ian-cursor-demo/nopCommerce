// Cart journey: add Asus Laptop from its product page -> view /cart -> update quantity -> terms
// required -> continue to checkout -> remove the line. See features/cart.md.
import { journey } from '../nopdrive.mjs';

const PRODUCT_ID = 5;
const QTY = 3;

await journey('cart', async (run, page) => {
  const cartRows = (customerId) => run.db(`select "Quantity" from "ShoppingCartItem"
    where "CustomerId" = ${customerId} and "ProductId" = ${PRODUCT_ID} and "ShoppingCartTypeId" = 1`);

  await run.goto('/asus-laptop');
  await run.shot('product-page');
  await run.click(`#add-to-cart-button-${PRODUCT_ID}`);
  await run.waitAjax();
  await page.locator('#bar-notification .bar-notification.success').waitFor({ timeout: 15000 });
  await run.shot('added-to-cart');
  const customerId = run.db(`select "CustomerId" from "ShoppingCartItem" where "ProductId" = ${PRODUCT_ID} order by "Id" desc limit 1`)[0]?.[0];
  run.check(customerId, 'add to cart stored a ShoppingCartItem row for the guest', `CustomerId=${customerId}`);

  // cart-view
  await run.goto('/cart');
  await run.waitAjax();
  const rows = page.locator('.cart tbody tr');
  await run.shot('cart-view');
  run.check(await rows.count() === 1, 'cart lists one line');
  run.check((await page.locator('.cart .product-name').first().innerText()).trim() === 'Asus Laptop', 'the line is Asus Laptop');
  run.check(await page.locator('.cart .qty-input').first().inputValue() === '1', 'quantity shows 1');
  run.check((await page.locator('.cart .product-subtotal').first().innerText()).trim() === '$1,500.00', 'line subtotal is $1,500.00');

  // cart-update-qty
  await run.fill('.cart .qty-input', String(QTY));
  await run.shot('qty-edited');
  // #updatecart is hidden; the quantity box submits the cart form on change.
  const posted = page.waitForResponse((r) => r.request().method() === 'POST' && new URL(r.url()).pathname === '/cart');
  await page.locator('.cart .qty-input').first().press('Tab');
  await posted;
  await page.waitForLoadState('load');
  await run.waitAjax();
  run.log('press Tab in .cart .qty-input (change submits updatecart)');
  const qtyShown = await page.locator('.cart .qty-input').first().inputValue();
  const subtotal = (await page.locator('.cart .product-subtotal').first().innerText()).trim();
  const headerQty = (await page.locator('.ico-cart .cart-qty').first().innerText()).trim();
  await run.shot('qty-updated');
  const stored = cartRows(customerId);
  run.check(stored.length === 1 && stored[0][0] === String(QTY), `ShoppingCartItem.Quantity is ${QTY} after update`, JSON.stringify(stored));
  run.check(qtyShown === String(QTY), `cart shows quantity ${QTY} after reload`, qtyShown);
  run.check(subtotal === '$4,500.00', 'line subtotal recalculates to $4,500.00', subtotal);
  run.check(headerQty === `(${QTY})`, `header cart count reads (${QTY})`, headerQty);

  // cart-terms
  await run.click('#checkout');
  await page.locator('#terms-of-service-warning-box').waitFor({ state: 'visible', timeout: 10000 });
  await run.shot('terms-required');
  run.check(new URL(page.url()).pathname === '/cart', 'checkout without terms stays on /cart', page.url());

  // continue: the warning is a modal dialog; close it first.
  await run.click('.ui-dialog-titlebar-close');
  await run.click('#termsofservice');
  await Promise.all([page.waitForNavigation({ waitUntil: 'load' }), run.click('#checkout')]);
  await run.shot('checkout-as-guest');
  run.check(/\/login\/checkoutasguest/i.test(page.url()), 'a guest continues to /login/checkoutasguest', page.url());

  // cart-remove
  await run.goto('/cart');
  await run.waitAjax();
  await Promise.all([page.waitForNavigation({ waitUntil: 'load' }), run.click('.cart .remove-btn')]);
  await page.locator('.order-summary-content .no-data').waitFor({ timeout: 10000 });
  await run.shot('cart-empty');
  run.check(cartRows(customerId).length === 0, 'no ShoppingCartItem rows remain after remove');
});
