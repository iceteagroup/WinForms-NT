// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// Opens a WinForms-NT page in headless Chromium (Playwright), waits for a console marker, optionally runs a scenario,
// saves a screenshot and prints the console log and the timings (docs/WASM.md).
//
//   node tools/browser/run.js <url> [--wait WFNT-READY] [--shot out.png] [--timeout 120] [--size 1280x800]
//        [--scale 1] [--scenario tools/browser/scenarios/gallery.js] [--log out.log] [--settle 300] [--no-jspi]
//        [--device "Pixel 7"]
//
// --no-jspi: the page runs as in a browser without JavaScript Promise Integration (Safari, Firefox): WebAssembly.Suspending
// and WebAssembly.promising are removed before any script of the page runs, so the backend reports blocking=none and the
// events of the page drive the WinForms loop (docs/WASM.md, "Two modes"). Chromium has no switch that removes them.
//
// --device: a Playwright device descriptor (a phone: its viewport, scale, touch, mobile user agent and coarse pointer)
// instead of --size and --scale.
//
// --settle: milliseconds between the marker (and the scenario) and the screenshot.
//
// Needs Playwright with its Chromium (NODE_PATH pointing at the global modules when Playwright is installed globally).
const { chromium, devices } = require('playwright');
const fs = require('fs');
const path = require('path');

function option(name, fallback) {
  const i = process.argv.indexOf(name);
  return i > 0 && i + 1 < process.argv.length ? process.argv[i + 1] : fallback;
}

(async () => {
  const url = process.argv[2];
  const marker = option('--wait', 'WFNT-READY');
  const shot = option('--shot');
  const timeout = Number(option('--timeout', '180')) * 1000;
  const [width, height] = option('--size', '1280x800').split('x').map(Number);
  const scale = Number(option('--scale', '1'));
  const scenario = option('--scenario');
  const logFile = option('--log');
  const settle = Number(option('--settle', '300'));
  const noJspi = process.argv.includes('--no-jspi');
  const device = option('--device');

  const browser = await chromium.launch({ args: ['--enable-features=WebAssemblyJSPromiseIntegration'] });
  const context = await browser.newContext(device ? { ...devices[device] } : { viewport: { width, height }, deviceScaleFactor: scale });
  await context.grantPermissions(['clipboard-read', 'clipboard-write']).catch(() => { });
  if (noJspi) {
    await context.addInitScript(() => {
      delete WebAssembly.Suspending;
      delete WebAssembly.promising;
    });
  }

  const page = await context.newPage();
  const lines = [];
  const waiters = [];
  page.on('console', (m) => {
    const text = m.text();
    lines.push(text);
    for (const w of waiters.slice()) {
      if (text.includes(w.marker)) {
        waiters.splice(waiters.indexOf(w), 1);
        w.resolve(text);
      }
    }
  });
  page.on('pageerror', (e) => lines.push('PAGEERROR ' + e.message));
  const waitFor = (m, ms = timeout) => {
    const seen = lines.find((l) => l.includes(m));
    if (seen) {
      return Promise.resolve(seen);
    }

    return new Promise((resolve, reject) => {
      const w = { marker: m, resolve };
      waiters.push(w);
      setTimeout(() => reject(new Error(`timeout waiting for ${m}`)), ms);
    });
  };

  const t0 = Date.now();
  let failed = false;
  try {
    await page.goto(url);
    await waitFor(marker);
    lines.push(`WALL ${marker} ${(Date.now() - t0)} ms after navigation`);
    const times = await page.evaluate(() => globalThis.__wfntTimes ?? null);
    if (times) {
      lines.push(`TIMES runtime ready ${Math.round(times.runtimeReady)} ms after navigation start`);
    }

    if (scenario) {
      const run = require(path.resolve(scenario));
      await run(page, { waitFor, lines, shot: (p) => page.screenshot({ path: p }) });
    }

    await page.waitForTimeout(settle);
  } catch (e) {
    failed = true;
    lines.push('FAILED ' + e.message);
  }

  if (shot) {
    await page.screenshot({ path: shot });
  }

  const out = lines.join('\n');
  if (logFile) {
    fs.writeFileSync(logFile, out);
  }

  console.log(out);
  await browser.close();
  process.exit(failed || lines.some((l) => l.startsWith('PAGEERROR')) ? 1 : 0);
})();
