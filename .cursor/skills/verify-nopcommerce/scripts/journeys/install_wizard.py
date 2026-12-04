"""First-run install through the real /install form (Views/Install/Index.cshtml). Run by `nopverify.sh up`."""
import os
import time


def run(r):
    p = r.page
    inst = r.inst
    sample = os.environ.get("NOPVERIFY_SAMPLE_DATA", inst.get("SAMPLE_DATA", "1")) == "1"

    r.step("open the installer")
    p.goto(r.url("/install"))
    r.check(p.locator("#installation-form").is_visible(), "install form is shown (database not installed yet)")
    r.shot("installer")

    r.step("fill store information")
    r.fill(p.locator("#AdminEmail"), inst["ADMIN_EMAIL"])
    r.fill(p.locator("#AdminPassword"), inst["ADMIN_PASSWORD"])
    r.fill(p.locator("#ConfirmPassword"), inst["ADMIN_PASSWORD"])
    if p.locator("#Country").count():
        # en-US is the default culture, so no regional language pack is downloaded from nopcommerce.com.
        p.locator("#Country").select_option("US-en-US")
    if p.locator("#InstallSampleData").count():
        p.locator("#InstallSampleData").set_checked(sample)
    # Checked by default; it would post the admin email to nopcommerce.com.
    p.locator("#SubscribeNewsletters").set_checked(False)

    r.step("fill database information: PostgreSQL, create database, raw connection string")
    p.locator("#DataProvider").select_option("PostgreSQL")
    p.locator("#CreateDatabaseIfNotExists").set_checked(True)
    r.click(p.locator("#ConnectionStringRaw"))
    r.check(p.locator("#ConnectionStringRaw").is_checked(), "raw connection string mode enabled")
    r.fill(p.locator("#ConnectionString"), inst["CONNECTION_STRING"])
    r.shot("installer-filled", full_page=True)

    r.step("submit; the POST runs the whole install synchronously (sample data takes minutes)")
    t0 = time.time()
    with p.expect_response(lambda resp: resp.url.rstrip("/").endswith("/install") and resp.request.method == "POST",
                           timeout=15 * 60_000) as resp_info:
        r.click(p.locator("button.btn-install"))
    resp = resp_info.value
    r.fact("install_post_seconds", round(time.time() - t0, 1))
    r.check(resp.status == 200, f"install POST returned 200 (got {resp.status})")
    errors = [t for t in p.locator(".message-error li").all_inner_texts() if t.strip()]
    r.check(not errors, f"installer shows no validation/setup errors {errors}")
    r.shot("install-finished-restarting")

    r.step("app stops itself to restart; wait for the supervisor to bring it back on the storefront")
    deadline = time.time() + 600
    while True:
        try:
            res = p.request.get(r.url("/"), max_redirects=0, timeout=30_000)
            if res.status == 200 and 'class="header-logo"' in res.text():
                break
        except Exception:  # noqa: BLE001 - connection refused while restarting
            pass
        if time.time() > deadline:
            r.check(False, "storefront came back within 10 minutes of install")
        time.sleep(3)
    r.fact("restart_seconds", round(time.time() - t0 - r.facts["install_post_seconds"], 1))
    p.goto(r.url("/"))
    r.check(p.locator(".header-logo").is_visible(), "storefront home page renders after restart")
    if sample:
        r.check(p.locator(".product-item").count() > 0, "home page shows sample products")
    r.shot("storefront-home")

    rows = r.db(f"""select c."Email", (select count(*) from "Product") from "Customer" c where c."Email" = '{inst["ADMIN_EMAIL"]}'""")
    r.check(len(rows) == 1, "admin customer row exists in the new database")
    r.fact("products_in_db", rows[0][1])
