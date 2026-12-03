// Playwright helpers for driving a nopverify.sh instance and recording evidence.
// Run journeys through `nopverify.sh drive <journey.mjs>`, which sets the NOPVERIFY_* variables.
import { createRequire } from 'node:module';
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';

const env = (name) => {
  const value = process.env[name];
  if (!value) throw new Error(`${name} is not set; run journeys with: nopverify.sh drive <journey.mjs>`);
  return value;
};

const require = createRequire(path.join(env('NOPVERIFY_HARNESS'), 'package.json'));
const { chromium } = require('playwright');

export const URL = env('NOPVERIFY_URL');
export const DB = env('NOPVERIFY_DB');
export const ADMIN_EMAIL = env('NOPVERIFY_ADMIN_EMAIL');
export const ADMIN_PASSWORD = env('NOPVERIFY_ADMIN_PASSWORD');

const CURSOR_SCRIPT = () => {
  window.addEventListener('DOMContentLoaded', () => {
    const dot = document.createElement('div');
    dot.style.cssText = 'position:fixed;z-index:2147483647;pointer-events:none;width:18px;height:18px;border-radius:50%;' +
      'background:rgba(230,30,30,.75);border:2px solid #fff;box-shadow:0 0 4px #000;transform:translate(-50%,-50%);left:-40px;top:-40px';
    document.body.appendChild(dot);
    document.addEventListener('mousemove', (e) => { dot.style.left = e.clientX + 'px'; dot.style.top = e.clientY + 'px'; }, true);
  });
};

export class Run {
  constructor(name) {
    const stamp = new Date().toISOString().replace(/[-:]/g, '').replace(/\..+/, 'Z');
    this.name = name;
    this.dir = path.join(env('NOPVERIFY_EVIDENCE'), `${stamp}-${name}`);
    fs.mkdirSync(this.dir, { recursive: true });
    this.started = Date.now();
    this.shots = 0;
    this.checks = [];
    this.serverErrors = [];
    this.consoleErrors = [];
    this.stepsFile = path.join(this.dir, 'steps.md');
    fs.writeFileSync(this.stepsFile, `# ${name}\n\nInstance: ${URL} (database ${DB})\n\n`);
  }

  log(message) {
    const line = `- [+${((Date.now() - this.started) / 1000).toFixed(1)}s] ${message}`;
    fs.appendFileSync(this.stepsFile, line + '\n');
    console.log(line);
  }

  async open() {
    const size = { width: 1280, height: 800 };
    const channel = process.env.NOPDRIVE_CHANNEL ?? 'chrome';
    this.browser = await chromium.launch({ channel: channel === 'chromium' ? undefined : channel, headless: true });
    this.context = await this.browser.newContext({
      baseURL: URL,
      viewport: size,
      recordVideo: { dir: path.join(this.dir, 'video'), size },
    });
    await this.context.addInitScript(CURSOR_SCRIPT);
    await this.context.tracing.start({ screenshots: true, snapshots: true });
    this.page = await this.context.newPage();
    this.page.on('response', (r) => { if (r.status() >= 500) this.serverErrors.push(`${r.status()} ${r.request().method()} ${r.url()}`); });
    this.page.on('console', (m) => { if (m.type() === 'error') this.consoleErrors.push(m.text()); });
    this.log(`opened ${channel} (headless), evidence in ${this.dir}`);
    return this;
  }

  async goto(route) {
    const response = await this.page.goto(route);
    this.log(`GET ${route} -> ${response?.status()} ${this.page.url()}`);
    return response;
  }

  // Hover first so the recorded cursor shows what is being acted on.
  async click(selector) {
    const target = this.page.locator(selector).first();
    await target.scrollIntoViewIfNeeded();
    await target.hover();
    await target.click();
    this.log(`click ${selector}`);
  }

  async fill(selector, value) {
    const target = this.page.locator(selector).first();
    await target.scrollIntoViewIfNeeded();
    await target.hover();
    await target.fill(value);
    this.log(`fill ${selector} = ${JSON.stringify(value)}`);
  }

  async shot(label) {
    this.shots += 1;
    const file = path.join(this.dir, `${String(this.shots).padStart(2, '0')}-${label}.png`);
    await this.page.screenshot({ path: file, fullPage: false });
    this.log(`screenshot ${path.basename(file)}`);
    return file;
  }

  check(condition, claim, detail = '') {
    this.checks.push({ passed: !!condition, claim, detail });
    this.log(`${condition ? 'PASS' : 'FAIL'} ${claim}${detail ? ` (${detail})` : ''}`);
    if (!condition) throw new Error(`check failed: ${claim} ${detail}`);
  }

  // Read-only side-effect queries against the instance database. Returns rows of tab-separated columns.
  db(sql) {
    const out = execFileSync('psql', ['-h', '127.0.0.1', '-U', env('NOPVERIFY_DB_USER'), '-d', DB, '-At', '-F', '\t', '-c', sql],
      { env: { ...process.env, PGPASSWORD: env('NOPVERIFY_DB_PASSWORD') }, encoding: 'utf8' });
    const rows = out.split('\n').filter(Boolean).map((line) => line.split('\t'));
    this.log(`db: ${sql.replace(/\s+/g, ' ')} -> ${JSON.stringify(rows)}`);
    return rows;
  }

  // Wait for jQuery AJAX (add to cart, one-page checkout steps, admin grids) to settle.
  async waitAjax(timeout = 30000) {
    await this.page.waitForFunction(() => !window.jQuery || window.jQuery.active === 0, null, { timeout });
  }

  async login(email, password) {
    await this.goto('/login');
    await this.fill('#Email', email);
    await this.fill('#Password', password);
    await this.click('button.login-button');
    await this.page.waitForLoadState('load');
  }

  async close(error) {
    const passed = !error && this.serverErrors.length === 0;
    if (this.context) {
      await this.context.tracing.stop({ path: path.join(this.dir, 'trace.zip') }).catch(() => {});
      await this.context.close().catch(() => {});
    }
    if (this.browser) await this.browser.close().catch(() => {});
    const result = {
      journey: this.name, passed, url: URL, database: DB,
      durationSeconds: (Date.now() - this.started) / 1000,
      error: error ? String(error.stack ?? error) : null,
      checks: this.checks, serverErrors: this.serverErrors, consoleErrors: this.consoleErrors,
    };
    fs.writeFileSync(path.join(this.dir, 'result.json'), JSON.stringify(result, null, 2));
    if (this.serverErrors.length) this.log(`FAIL HTTP 5xx seen: ${this.serverErrors.join(', ')}`);
    if (error) this.log(`FAIL ${error.message}`);
    this.log(`${passed ? 'JOURNEY PASSED' : 'JOURNEY FAILED'}: ${this.dir}`);
    return passed;
  }
}

// Wraps a journey: opens the browser, runs it, always writes result.json/trace/video, sets the exit code.
export async function journey(name, body) {
  const run = new Run(name);
  let error = null;
  try {
    await run.open();
    await body(run, run.page);
  } catch (e) {
    error = e;
    await run.shot('failure').catch(() => {});
  }
  const passed = await run.close(error);
  process.exitCode = passed ? 0 : 1;
}
