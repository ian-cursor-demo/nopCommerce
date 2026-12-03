# Product search

Shoppers type a term in the header search box or on the search page and get the published, individually visible products whose name contains the term (case-insensitive). They can open a result, and they see a clear message when nothing matches or the term is too short.

## Sub-features

- `search-header` submits the header box (`#small-search-box-form`) and navigates to `/search?q=<term>`.
- `search-autocomplete` shows product suggestions under the header box while typing.
- `search-match` lists matching products in the results grid, 6 per page by default.
- `search-open-result` opens a result's product page.
- `search-empty` shows "No products were found that matched your criteria." for a term with no matches, with the hint "Try fewer or different words." (`.no-result-hint`, locale string `Search.NoResultHint`) under it. Category and manufacturer empty states show the message without the hint.
- `search-too-short` shows "Search term minimum length is 3 characters" for shorter terms.
- `search-advanced` adds category, manufacturer, price and description filters on the search page (checkbox `#advs`). Not scripted yet.

## How to get to it (user POV)

- Type in the header box labeled "Search store" on any storefront page, then press Search or Enter.
- Pick a suggestion from the autocomplete list under the header box.
- Open `/search` (the "Search" link in the footer) and use its own form.

## Driving it with nopdrive

Preconditions:

- Baseline state from `features/README.md`. With sample data, "laptop" matches exactly "Asus Laptop" and "Lenovo Thinkpad Carbon Laptop".

Steps:

- **Header search.** `run.fill('#small-searchterms', 'laptop')`, then `run.click('.search-box-button')`. The URL becomes `/search?q=laptop` and `#q` holds `laptop`.
- **Autocomplete.** After filling `#small-searchterms`, wait for `.search-box .ui-autocomplete li`. Product suggestions appear, plus a last item linking to `/search?q=<term>`.
- **Results match the database.** Read the names from `.search-results .product-grid .item-box .product-title a`. They must equal `select "Name" from "Product" where "Name" ilike '%laptop%' and "Published" and not "Deleted" and "VisibleIndividually"`.
- **Open a result.** `run.click('.search-results .product-title a:text-is("Asus Laptop")')`. `.product-essential .product-name h1` reads "Asus Laptop", and the path equals the product's active `"UrlRecord"."Slug"`, here `/asus-laptop`.
- **Empty state.** On `/search`, `run.fill('#q', 'volcano')` and `run.click('.search-button')`. `.search-results .no-result` shows "No products were found that matched your criteria." and there are no `.item-box` elements.
- **Too short.** `run.fill('#q', 'ab')` and `run.click('.search-button')`. `.search-results .warning` reads "Search term minimum length is 3 characters". The minimum is the `catalogsettings.productsearchtermminimumlength` setting.
- **Empty-state hint.** `nopverify.sh drive $V/journeys/search-no-result-hint.mjs [before|after]` searches "volcano" from the header box and checks `.no-result-hint` under `.no-result`, the `LocaleStringResource` row, a re-search from the page form, and that `/notebooks?ms=<manufacturer with no notebooks>` shows the empty state without the hint. Use `before` on a build without the change.
- **Proof.** `nopverify.sh drive $V/journeys/search.mjs [term]` does all of the above. It saves screenshots of the home page, the autocomplete, the results, the opened result, the empty state and the warning, and records the DB cross-check in `steps.md`.

## Gotchas

- Submitting the header box with an empty term opens a native `alert()` ("Please enter some search keyword") instead of navigating. Handle it with `page.on('dialog')` if you test it.
- Autocomplete is AJAX and starts after a short delay. Wait for `.ui-autocomplete li`, not a fixed sleep. Its list is appended inside `.search-box`.
- Search matches product **names** only by default. It matches descriptions only through advanced search with "Search in product descriptions" (`#sid`), and SKUs only on an exact SKU match. Category and manufacturer name matching are off in the sample settings.
- The search page's results grid reloads over AJAX when its own form is used. Wait for `.no-result`, `.warning` or `.item-box` after clicking `.search-button`.
- The page size is 6. Terms that match more products, such as "apple", paginate under `.pager`.
