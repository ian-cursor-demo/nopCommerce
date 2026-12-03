// Search journey: header search box -> results that match the database -> open a result,
// plus the search page's empty state and minimum-length warning. See features/search.md.
import { journey } from '../nopdrive.mjs';

const QUERY = process.argv[2] ?? 'laptop';

await journey('search', async (run, page) => {
  await run.goto('/');
  await run.shot('home-before-search');

  // Autocomplete: typing in the header box shows matching products under the box.
  await run.fill('#small-searchterms', QUERY);
  await page.locator('#small-searchterms').press('End');
  const suggestions = page.locator('.search-box .ui-autocomplete li');
  await suggestions.first().waitFor({ state: 'visible', timeout: 15000 });
  const suggestionTexts = (await suggestions.allInnerTexts()).map((t) => t.trim()).filter(Boolean);
  await run.shot('header-autocomplete');
  run.check(suggestionTexts.some((t) => t.toLowerCase().includes(QUERY.toLowerCase())),
    `autocomplete suggests a product containing "${QUERY}"`, suggestionTexts.join(' | '));

  // Submit through the header search button, as a shopper would.
  await run.click('.search-box-button');
  await page.waitForURL(/\/search\?/);
  run.check(new URLSearchParams(new URL(page.url()).search).get('q') === QUERY, `header search navigates to /search?q=${QUERY}`, page.url());
  const shown = (await page.locator('.search-results .product-grid .item-box .product-title a').allInnerTexts()).map((t) => t.trim()).sort();
  await page.locator('.search-results .product-grid .item-box .product-title').last().scrollIntoViewIfNeeded();
  await run.shot('search-results');

  const expected = run.db(`select "Name" from "Product"
    where "Name" ilike '%${QUERY.replace(/'/g, "''")}%' and "Published" and not "Deleted" and "VisibleIndividually"
    order by "Name"`).map((r) => r[0]).sort();
  run.check(expected.length > 0, `sample data has published products whose name contains "${QUERY}"`, expected.join(' | '));
  run.check(JSON.stringify(shown) === JSON.stringify(expected), 'results are exactly the published, visible products whose name matches',
    `shown=[${shown.join(' | ')}] db=[${expected.join(' | ')}]`);
  run.check((await page.locator('#q').inputValue()) === QUERY, 'search page keeps the term in its own search box');

  // Open the first result.
  const first = shown[0];
  await run.click(`.search-results .product-title a:text-is("${first}")`);
  await page.waitForLoadState('load');
  const heading = (await page.locator('.product-essential .product-name h1').innerText()).trim();
  const slug = run.db(`select u."Slug" from "UrlRecord" u join "Product" p on p."Id" = u."EntityId"
    where u."EntityName" = 'Product' and u."IsActive" and u."LanguageId" = 0 and p."Name" = '${first.replace(/'/g, "''")}'`)[0]?.[0];
  await run.shot('opened-result');
  run.check(heading === first, `opening a result shows its product page`, `h1="${heading}"`);
  run.check(new URL(page.url()).pathname === `/${slug}`, 'product page is served at its SEO slug', page.url());

  // Search page: a term with no matches shows the empty state, not an error.
  await run.goto('/search');
  await run.fill('#q', 'volcano');
  await run.click('.search-button');
  await page.locator('.search-results .no-result').waitFor({ timeout: 15000 });
  const noResult = (await page.locator('.search-results .no-result').innerText()).trim();
  await run.shot('no-results');
  run.check(/No products were found/i.test(noResult), 'a term with no matches shows the empty-state message', noResult);
  run.check(await page.locator('.search-results .item-box').count() === 0, 'empty state lists no products');

  // Search page: terms shorter than the configured minimum are rejected with a warning.
  const minLength = Number(run.db(`select "Value" from "Setting" where "Name" = 'catalogsettings.productsearchtermminimumlength'`)[0]?.[0] ?? 3);
  await run.fill('#q', 'ab'.slice(0, Math.max(1, minLength - 1)));
  await run.click('.search-button');
  await page.locator('.search-results .warning').waitFor({ timeout: 15000 });
  const warning = (await page.locator('.search-results .warning').innerText()).trim();
  await run.shot('too-short-warning');
  run.check(warning.includes(`minimum length is ${minLength}`), `a term under ${minLength} characters shows the minimum-length warning`, warning);
});
