#!/usr/bin/env python3
"""Drive a nopverify instance with Playwright and capture evidence.

usage: nopdrive.py <instance> <journey> [--headed] [--slowmo MS]

Runs scripts/journeys/<journey>.py (a module exposing run(r: Run)) against the instance
and writes evidence to $NOPVERIFY_EVIDENCE/<instance>/<UTC timestamp>-<journey>/.
Exit code 0 = every check passed.
"""
import argparse
import datetime as dt
import importlib.util
import json
import os
import shlex
import shutil
import subprocess
import sys
import time
import traceback
from pathlib import Path

from playwright.sync_api import sync_playwright

SCRIPT_DIR = Path(__file__).resolve().parent
HOME = Path(os.environ.get("NOPVERIFY_HOME", Path.home() / ".cache" / "nopverify"))
VIEWPORT = {"width": 1280, "height": 800}

CURSOR_JS = """
(() => {
  const KEY = '__pw_cursor_pos';
  const install = () => {
    if (document.getElementById('__pw_cursor')) return;
    const c = document.createElement('div');
    c.id = '__pw_cursor';
    Object.assign(c.style, {position: 'fixed', width: '20px', height: '20px', margin: '-10px 0 0 -10px',
      borderRadius: '50%', background: 'rgba(230,30,30,.55)', border: '2px solid #fff',
      boxShadow: '0 0 0 1px rgba(0,0,0,.45)', zIndex: 2147483647, pointerEvents: 'none',
      transition: 'transform .08s'});
    const last = JSON.parse(sessionStorage.getItem(KEY) || '[40,40]');
    c.style.left = last[0] + 'px'; c.style.top = last[1] + 'px';
    document.documentElement.appendChild(c);
    window.addEventListener('mousemove', e => {
      c.style.left = e.clientX + 'px'; c.style.top = e.clientY + 'px';
      sessionStorage.setItem(KEY, JSON.stringify([e.clientX, e.clientY]));
    }, true);
    window.addEventListener('mousedown', () => { c.style.transform = 'scale(.6)'; }, true);
    window.addEventListener('mouseup', () => { c.style.transform = ''; }, true);
  };
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', install); else install();
})();
"""


def load_instance(name):
    env_file = HOME / "instances" / name / "instance.env"
    if not env_file.exists():
        sys.exit(f"no instance '{name}' ({env_file} missing); run nopverify.sh up {name}")
    env = {}
    for line in env_file.read_text().splitlines():
        if "=" in line:
            k, v = line.split("=", 1)
            env[k] = shlex.split(v)[0] if v else ""
    return env


def evidence_root():
    if os.environ.get("NOPVERIFY_EVIDENCE"):
        return Path(os.environ["NOPVERIFY_EVIDENCE"])
    art = Path("/opt/cursor/artifacts")
    if art.is_dir() and os.access(art, os.W_OK):
        return art / "verify-nopcommerce"
    return HOME / "evidence"


class CheckFailed(AssertionError):
    pass


class Run:
    """What a journey gets: the page, the instance, and evidence helpers."""

    def __init__(self, inst, out_dir, context, page):
        self.inst = inst
        self.base_url = inst["BASE_URL"]
        self.out = out_dir
        self.context = context
        self.page = page
        self.steps = []
        self.facts = {}
        self.checks = []
        self._shot_no = 0

    def url(self, path="/"):
        return self.base_url.rstrip("/") + path

    def step(self, text):
        print(f"  -> {text}", flush=True)
        self.steps.append(f"- {text}")

    def shot(self, name, full_page=False):
        self._shot_no += 1
        fname = f"{self._shot_no:02d}-{name}.png"
        self.page.screenshot(path=str(self.out / fname), full_page=full_page)
        self.steps.append(f"  - screenshot `{fname}` at `{self.page.url}`")
        return fname

    def check(self, cond, what):
        self.checks.append({"check": what, "ok": bool(cond)})
        self.steps.append(f"  - {'PASS' if cond else 'FAIL'}: {what}")
        print(f"     {'PASS' if cond else 'FAIL'}: {what}", flush=True)
        if not cond:
            raise CheckFailed(what)

    def fact(self, key, value):
        self.facts[key] = value
        self.steps.append(f"  - fact `{key}` = `{value}`")

    def click(self, locator):
        locator.scroll_into_view_if_needed()
        locator.hover()
        self.page.wait_for_timeout(150)
        locator.click()

    def fill(self, locator, text):
        locator.scroll_into_view_if_needed()
        locator.hover()
        locator.click()
        locator.fill(text)

    def db(self, sql):
        """Run SQL against the instance database; returns rows as lists of strings. Logged to db.txt."""
        env = dict(os.environ, PGPASSWORD=self.inst["DB_PASSWORD"])
        res = subprocess.run(
            [f"{self.inst['PG_BIN']}/psql", "-h", "127.0.0.1", "-p", self.inst["PG_PORT"], "-U", self.inst["DB_USER"],
             "-d", self.inst["DB_NAME"], "-qtAX", "-F", "|", "-c", sql],
            capture_output=True, text=True, env=env, timeout=60)
        with open(self.out / "db.txt", "a") as f:
            f.write(f"-- {dt.datetime.now(dt.timezone.utc).isoformat()}\n{sql}\n{res.stdout}{res.stderr}\n")
        if res.returncode != 0:
            raise RuntimeError(f"psql failed: {res.stderr.strip()}")
        return [line.split("|") for line in res.stdout.splitlines() if line]

    def admin_login(self):
        p = self.page
        p.goto(self.url("/login?ReturnUrl=%2Fadmin"))
        self.fill(p.locator("#Email"), self.inst["ADMIN_EMAIL"])
        self.fill(p.locator("#Password"), self.inst["ADMIN_PASSWORD"])
        self.click(p.locator("button.login-button"))
        p.wait_for_url("**/admin**")


def load_journey(name):
    path = SCRIPT_DIR / "journeys" / f"{name}.py"
    if not path.exists():
        avail = sorted(p.stem for p in (SCRIPT_DIR / "journeys").glob("*.py") if not p.stem.startswith("_"))
        sys.exit(f"unknown journey '{name}'. available: {', '.join(avail)}")
    sys.path.insert(0, str(SCRIPT_DIR / "journeys"))
    spec = importlib.util.spec_from_file_location(name, path)
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("instance")
    ap.add_argument("journey")
    ap.add_argument("--headed", action="store_true")
    ap.add_argument("--slowmo", type=int, default=0)
    args = ap.parse_args()

    inst = load_instance(args.instance)
    journey = load_journey(args.journey)
    stamp = dt.datetime.now(dt.timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    out = evidence_root() / args.instance / f"{stamp}-{args.journey}"
    out.mkdir(parents=True, exist_ok=True)
    scratch = HOME / "scratch" / f"video-{stamp}-{args.journey}"
    scratch.mkdir(parents=True, exist_ok=True)
    print(f"[nopdrive] {args.journey} on {inst['BASE_URL']} -> {out}", flush=True)

    console, server_errors, client_errors = [], [], []
    status, error = "passed", None
    started = time.time()
    with sync_playwright() as pw:
        browser = pw.chromium.launch(headless=not args.headed, slow_mo=args.slowmo)
        context = browser.new_context(viewport=VIEWPORT, record_video_dir=str(scratch), record_video_size=VIEWPORT)
        context.add_init_script(CURSOR_JS)
        context.set_default_timeout(30_000)
        context.set_default_navigation_timeout(120_000)
        context.tracing.start(screenshots=True, snapshots=True, sources=False)
        page = context.new_page()
        page.on("console", lambda m: console.append(f"[{m.type}] {m.text} ({page.url})"))
        page.on("pageerror", lambda e: console.append(f"[pageerror] {e} ({page.url})"))
        page.on("response", lambda r: server_errors.append(f"{r.status} {r.request.method} {r.url}") if r.status >= 500 else None)
        page.on("response", lambda r: client_errors.append(f"{r.status} {r.request.method} {r.url}") if 400 <= r.status < 500 else None)
        run = Run(inst, out, context, page)
        try:
            journey.run(run)
            run.checks.append({"check": "no HTTP 5xx responses during the journey", "ok": not server_errors})
            if server_errors:
                raise CheckFailed("HTTP 5xx during journey: " + "; ".join(server_errors[:5]))
        except Exception as e:  # noqa: BLE001 - every failure is reported as evidence
            status, error = "failed", f"{type(e).__name__}: {e}"
            run.steps.append(f"- ERROR: {error}")
            (out / "error.txt").write_text(traceback.format_exc())
            try:
                run.shot("FAILED-final-state", full_page=True)
            except Exception:  # noqa: BLE001
                pass
        context.tracing.stop(path=str(out / "trace.zip"))
        videos = [p.video for p in context.pages if p.video]
        context.close()
        prefix = "" if status == "passed" else "FAILED-"
        video_files = []
        for i, v in enumerate(videos):
            dst = out / f"{prefix}{args.journey}{'' if i == 0 else f'-page{i + 1}'}.webm"
            shutil.copy(v.path(), dst)
            video_files.append(dst.name)
        browser.close()
    shutil.rmtree(scratch, ignore_errors=True)

    (out / "console.log").write_text("\n".join(console) + ("\n" if console else ""))
    if status != "passed":
        app_log = Path(inst["DIR"]) / "logs" / "app.log"
        if app_log.exists():
            (out / "app-log-tail.txt").write_text("\n".join(app_log.read_text(errors="replace").splitlines()[-300:]))
    summary = {
        "journey": args.journey, "instance": args.instance, "base_url": inst["BASE_URL"], "build": inst["BUILD_KEY"],
        "status": status, "error": error, "duration_s": round(time.time() - started, 1),
        "facts": run.facts, "checks": run.checks, "server_errors": server_errors,
        "client_errors_4xx": sorted(set(client_errors)), "videos": video_files,
        "finished_at": dt.datetime.now(dt.timezone.utc).isoformat(),
    }
    (out / "summary.json").write_text(json.dumps(summary, indent=2))
    (out / "steps.md").write_text(
        f"# {args.journey}: {status.upper()}\n\ninstance `{args.instance}` at {inst['BASE_URL']}, build `{inst['BUILD_KEY']}`\n\n"
        + "\n".join(run.steps) + "\n")
    print(f"[nopdrive] {status.upper()} in {summary['duration_s']}s; evidence: {out}", flush=True)
    if error:
        print(f"[nopdrive] {error}", flush=True)
    sys.exit(0 if status == "passed" else 1)


if __name__ == "__main__":
    main()
