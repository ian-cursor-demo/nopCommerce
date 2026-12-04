# Product search

A shopper types a term into the header search box and gets a results page of matching products. The header box also
offers autocomplete suggestions. Code: `Views/Shared/Components/SearchBox/Default.cshtml`, `Views/Catalog/Search.cshtml`,
`CatalogController.Search` / `SearchTermAutoComplete`, `CatalogModelFactory` (records search terms).

## Sub-features

- Header search box: submit goes to `/search?q=<term>`.
- Autocomplete dropdown under the header box (jQuery UI, 500 ms delay, `ul.ui-autocomplete` inside `.search-box`).
- Search page form: `#q`, advanced search toggle `#advs` (category `#cid`, subcategories `#isc`, manufacturer `#mid`,
  vendor `#vid`, search in descriptions `#sid`, search in tags `#sit`). The `search` journey does not cover advanced search.
- No-result message (`.search-results .no-result`) and the too-short-term warning (`.search-results .warning`).
- Search term statistics: every search inserts a `SearchTerm` row (admin: Reports > Popular search keywords).

## How to get to it (user POV)

1. Any storefront page: type in the "Search store" box at the top right, press SEARCH (or Enter).
2. Footer "Search" link opens `/search` with the full form.
3. Typing 3+ characters in the header box shows suggestions; clicking one opens that product.

## Driving it with Playwright (`nopverify.sh drive <name> search`)

- Header box: `#small-searchterms`; submit: `#small-search-box-form button.search-box-button`.
- Autocomplete: `.search-box .ui-autocomplete li` (the journey types with `press_sequentially` so the widget sees real keystrokes).
- Results: `.search-results .product-item .product-title a` (helper `_flows.result_titles`).
- Search page term field: `#q`.
- DB: `select count(*) from "SearchTerm" where lower("Keyword") = 'lenovo'`.

End state that proves it: for `lenovo`, results include "Lenovo IdeaCentre" and "Lenovo Thinkpad Carbon Laptop" and
every title contains the term; the `SearchTerm` count for the keyword went up; a random nonsense term renders no
product boxes and a non-empty `.no-result` message.

## Gotchas

- Minimum term length is 3 (`CatalogSettings.ProductSearchTermMinimumLength`); shorter terms show `.warning`, not `.no-result`.
- Search is not read-only: each search writes a `SearchTerm` row. Do not search from `doctor`.
- The header form's submit is intercepted by JavaScript that builds the `/search?q=` URL itself; wait for that URL, not for a form post.
- Descriptions are only searched with advanced search (`#advs`) plus "search in descriptions" (`#sid`).
- Sample-data search terms seeded by the installer: computer, camera, jewelry, shoes, jeans (useful for popular-keyword checks).
