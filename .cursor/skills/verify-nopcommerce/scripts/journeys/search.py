"""Search: header search box -> /search results, autocomplete, no-result message, SearchTerm row."""
import uuid

import _flows as f


def run(r):
    p = r.page
    term = "lenovo"
    before = int(r.db(f"""select count(*) from "SearchTerm" where lower("Keyword") = '{term}'""")[0][0])

    r.step("home page")
    p.goto(r.url("/"))
    r.shot("home")

    r.step("type a partial term in the header box and wait for autocomplete")
    box = p.locator("#small-searchterms")
    r.click(box)
    box.press_sequentially("leno", delay=80)
    suggestion = p.locator(".search-box .ui-autocomplete li", has_text=f.PRODUCT["name"]).first
    suggestion.wait_for(state="visible", timeout=15_000)
    r.check(suggestion.is_visible(), f"autocomplete suggests '{f.PRODUCT['name']}'")
    r.shot("autocomplete")

    r.step(f"submit header search for '{term}'")
    box.fill("")
    f.header_search(r, term)
    titles = f.result_titles(r)
    r.fact("results", titles)
    r.check(p.locator("#q").input_value() == term, "search page echoes the term in its own #q field")
    r.check(f.PRODUCT["name"] in titles and "Lenovo Thinkpad Carbon Laptop" in titles,
            "results include both sample Lenovo products")
    r.check(all("lenovo" in t.lower() for t in titles), "every result title matches the term")
    r.shot("results")

    after = int(r.db(f"""select count(*) from "SearchTerm" where lower("Keyword") = '{term}'""")[0][0])
    r.fact("searchterm_rows_before_after", f"{before} -> {after}")
    r.check(after > before, "the search was recorded in the SearchTerm table")

    nonsense = f"zz-{uuid.uuid4().hex[:8]}"
    r.step(f"search for a term with no matches ('{nonsense}')")
    f.header_search(r, nonsense)
    r.check(not f.result_titles(r), "no product boxes rendered")
    no_result = p.locator(".search-results .no-result")
    r.check(no_result.is_visible() and no_result.inner_text().strip() != "", "no-result message is shown")
    r.fact("no_result_message", no_result.inner_text().strip())
    r.shot("no-results")
