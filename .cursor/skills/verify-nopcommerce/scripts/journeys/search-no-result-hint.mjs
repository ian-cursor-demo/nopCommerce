// Search empty-state hint: a header search with no matches shows "Try fewer or different words."
// under the empty-state message; a filtered category with no matches does not. See features/search.md.
// Arg: "after" (default) expects the hint, "before" expects it absent (baseline build).
import { journey } from '../nopdrive.mjs';

const MODE = process.argv[2] ?? 'after';
const QUERY = 'volcano';
const HINT = 'Try fewer or different words.';

await journey(`search-no-result-hint-${MODE}`, async (run, page) => {
  const matches = run.db(`select count(*) from "Product"
    where "Name" ilike '%${QUERY}%' and "Published" and not "Deleted" and "VisibleIndividually"`)[0][0];
  run.check(matches === '0', `sample data has no published product whose name contains "${QUERY}"`, `count=${matches}`);

  await run.goto('/');
  await run.fill('#small-searchterms', QUERY);
  await run.shot('header-search-filled');
  await run.click('.search-box-button');
  await page.waitForURL(/\/search\?/);
  await page.locator('.search-results .no-result').waitFor({ timeout: 15000 });
  await page.locator('.search-results').scrollIntoViewIfNeeded();
  await run.shot(`search-no-results-${MODE}`);

  const noResult = (await page.locator('.search-results .no-result').innerText()).trim();
  run.check(/No products were found/i.test(noResult), 'empty-state message is shown', noResult);
  run.check(await page.locator('.search-results .item-box').count() === 0, 'empty state lists no products');

  const hint = page.locator('.search-results .no-result-hint');
  if (MODE === 'before') {
    run.check(await hint.count() === 0, 'baseline: no hint under the empty state');
    return;
  }

  run.check(await hint.count() === 1, 'one hint element is rendered under the empty state');
  const hintText = (await hint.innerText()).trim();
  run.check(hintText === HINT, `hint reads "${HINT}"`, hintText);
  const below = await page.evaluate(() => {
    const m = document.querySelector('.search-results .no-result').getBoundingClientRect();
    const h = document.querySelector('.search-results .no-result-hint').getBoundingClientRect();
    return h.top >= m.bottom;
  });
  run.check(below, 'hint is placed below the empty-state message');

  const resource = run.db(`select r."ResourceValue" from "LocaleStringResource" r join "Language" l on l."Id" = r."LanguageId"
    where lower(r."ResourceName") = 'search.noresulthint' and l."LanguageCulture" = 'en-US'`);
  run.check(resource.length === 1 && resource[0][0] === HINT, 'Search.NoResultHint is installed for en-US', JSON.stringify(resource));

  // The search page's own form reloads results through the same partial. Clearing the old empty state
  // first means the wait below can only be satisfied by the new response.
  await page.evaluate(() => document.querySelectorAll('.search-results .no-result, .search-results .no-result-hint').forEach((e) => e.remove()));
  run.log('removed the rendered empty state from the DOM so the re-search must render it again');
  await run.fill('#q', `${QUERY}s`);
  await run.click('.search-button');
  await page.locator('.search-results .no-result-hint').waitFor({ timeout: 15000 });
  run.check((await page.locator('.search-results .no-result-hint').innerText()).trim() === HINT,
    'hint also shows after re-searching from the search page form');

  // Category empty state: Notebooks (it has filterable spec options) filtered by a manufacturer with no
  // notebooks gives the shared no-result message, which must not carry the search hint.
  const manufacturerId = run.db(`select m."Id" from "Manufacturer" m where not m."Deleted" and m."Id" not in (
    select pm."ManufacturerId" from "Product_Manufacturer_Mapping" pm
    join "Product_Category_Mapping" pc on pc."ProductId" = pm."ProductId"
    join "Category" c on c."Id" = pc."CategoryId" where c."Name" = 'Notebooks') order by m."Id" limit 1`)[0]?.[0];
  run.check(Boolean(manufacturerId), 'sample data has a manufacturer with no notebooks', manufacturerId);
  await run.goto(`/notebooks?ms=${manufacturerId}`);
  const categoryEmpty = page.locator('.no-result');
  await categoryEmpty.waitFor({ timeout: 15000 });
  await categoryEmpty.scrollIntoViewIfNeeded();
  await run.shot('category-no-results');
  run.check(await page.locator('.no-result-hint').count() === 0, 'category empty state shows no search hint',
    (await categoryEmpty.innerText()).trim());
});
