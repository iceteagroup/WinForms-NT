// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// The end-to-end test of the remote backend (docs/REMOTE.md), run by tests/remote/run.sh: samples/AllControls served by
// winforms-nt serve, used in Chromium (Playwright) like a person would, and checked from the inside through the MCP of the
// application (winforms-nt mcp), which runs on the server.
//
//   node e2e.js <url> <results dir> <winforms-nt command...>

const { chromium } = require('playwright');
const { execFileSync } = require('child_process');
const fs = require('fs');

const [url, results, ...runner] = process.argv.slice(2);
let failures = 0;
let passed = 0;

function ok(text) {
  console.log(`ok: ${text}`);
  passed++;
}

function fail(text) {
  console.log(`FAILED: ${text}`);
  failures++;
}

function check(condition, text) {
  if (condition) {
    ok(text);
  } else {
    fail(text);
  }
}

/** winforms-nt mcp <args> --raw: the JSON result (null when it failed). */
function mcp(...args) {
  try {
    const out = execFileSync(runner[0], [...runner.slice(1), 'mcp', ...args, '--raw'], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] });
    return JSON.parse(out);
  } catch (e) {
    console.log(`  (mcp ${args.join(' ')}: ${(e.stderr || e.message || '').toString().trim()})`);
    return null;
  }
}

function text(target) {
  return mcp('get', target, 'Text')?.values?.Text?.value ?? null;
}

async function waitFor(predicate, timeout = 8000) {
  const end = Date.now() + timeout;
  while (Date.now() < end) {
    if (await predicate()) {
      return true;
    }

    await new Promise((r) => setTimeout(r, 150));
  }

  return false;
}

/**
 * Compares the page's window canvas with the application's own picture of the form (MCP screenshot, the surface it
 * drew): the pixels of the page must be the server's, exactly. Returns the number of differing pixels.
 */
async function differingPixels(page, png) {
  const data = fs.readFileSync(png).toString('base64');
  return page.evaluate(async (base64) => {
    const canvas = document.querySelector('[data-wfnt-window] canvas');
    const image = new Image();
    image.src = `data:image/png;base64,${base64}`;
    await image.decode();
    if (image.width !== canvas.width || image.height !== canvas.height) {
      return -1;
    }

    const reference = new OffscreenCanvas(image.width, image.height).getContext('2d');
    reference.drawImage(image, 0, 0);
    const a = reference.getImageData(0, 0, image.width, image.height).data;
    const b = canvas.getContext('2d').getImageData(0, 0, canvas.width, canvas.height).data;
    let differing = 0;
    for (let i = 0; i < a.length; i += 4) {
      if (a[i] !== b[i] || a[i + 1] !== b[i + 1] || a[i + 2] !== b[i + 2]) {
        differing++;
      }
    }

    return differing;
  }, data);
}

(async () => {
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
  // The page asks before it goes while the application runs (a reload too): the user says yes.
  const unloadDialogs = [];
  page.on('dialog', (dialog) => {
    unloadDialogs.push(dialog.type());
    dialog.accept();
  });
  page.on('pageerror', (e) => fail(`page error: ${e.message}`));
  let bytes = 0;
  await page.addInitScript(() => {
    const Native = WebSocket;
    window.__received = 0;
    window.WebSocket = class extends Native {
      constructor(...a) {
        super(...a);
        this.addEventListener('message', (e) => { window.__received += typeof e.data === 'string' ? e.data.length : e.data.byteLength; });
      }
    };
  });

  // 1. The page: the application's main form fills it.
  await page.goto(url);
  check(await waitFor(() => page.evaluate(() => !!document.querySelector('[data-wfnt-window][data-page="true"]'))), 'the main form is the page');
  check(await waitFor(async () => text('CounterButton') === 'Click me'), 'the application runs on the server (MCP answers)');
  await page.waitForTimeout(1500);
  bytes = await page.evaluate(() => window.__received);
  console.log(`  the first page: ${Math.round(bytes / 1024)} KB`);
  check(bytes > 10_000 && bytes < 1_000_000, `the first page is sent in a reasonable size (${Math.round(bytes / 1024)} KB)`);

  // 2. The pixels are the application's.
  mcp('wait', 'idle');
  await page.waitForTimeout(500);
  mcp('screenshot', '--target', 'type:MainForm', '-o', `${results}/surface.png`);
  if (fs.existsSync(`${results}/surface.png`)) {
    // The marquee progress bar animates: a few pixels may differ between the two pictures.
    const differing = await differingPixels(page, `${results}/surface.png`);
    check(differing >= 0 && differing < 2000, `the page shows the application's pixels (${differing} differ, of ${1280 * 800})`);
  } else {
    fail('MCP screenshot of the main form');
  }

  // 3. Mouse and keyboard.
  const before = await page.evaluate(() => window.__received);
  await page.mouse.click(351, 170);
  await page.mouse.click(351, 170);
  check(await waitFor(async () => text('CounterButton') === 'Clicked 2 times'), 'clicks in the page click the button');
  const after = await page.evaluate(() => window.__received);
  check(after - before < 60_000, `two clicks cost little (${Math.round((after - before) / 1024)} KB)`);
  await page.mouse.click(270, 593);
  await page.keyboard.press('Control+A');
  await page.keyboard.type('Grüße aus dem Browser');
  check(await waitFor(async () => text('Grüße aus dem Browser') === 'Grüße aus dem Browser'), 'typing in the page types in the text box (umlauts included)');
  await page.screenshot({ path: `${results}/typed.png` });

  // 4. A blocking modal dialog: MessageBox.Show waits on the server, the page shows it and answers it.
  await page.mouse.click(284, 61);
  await page.waitForTimeout(800);
  await page.mouse.click(686, 171);
  check(await waitFor(() => page.evaluate(() => [...document.querySelectorAll('[data-wfnt-window]')].some((e) => e.dataset.kind === 'owned' && e.style.display !== 'none'))), 'MessageBox.Show opens a dialog in the page');
  await page.waitForTimeout(500);
  await page.screenshot({ path: `${results}/messagebox.png` });
  await page.keyboard.press('n');
  check(await waitFor(async () => text('MessageBox: No') === 'MessageBox: No'), 'the answer in the page is what MessageBox.Show returns');

  // 5. The connection is lost (a reload): the same instance continues.
  const pid = mcp('app-info')?.pid;
  await page.reload();
  check(await waitFor(() => page.evaluate(() => !!document.querySelector('[data-wfnt-window][data-page="true"]'))), 'the page comes back after a reload');
  check(mcp('app-info')?.pid === pid && text('CounterButton') === 'Clicked 2 times', 'a reload returns to the same instance, with its state');
  check(unloadDialogs.includes('beforeunload'), 'the browser asked before the page was reloaded');
  await page.waitForTimeout(1500);
  await page.screenshot({ path: `${results}/reloaded.png` });

  // 6. The application ends: the page says so.
  await page.mouse.click(23, 12);
  await page.waitForTimeout(500);
  await page.keyboard.press('x');
  check(await waitFor(() => page.evaluate(() => !!document.getElementById('winforms-nt-ended'))), 'File > Exit ends the application, and the page says so');

  await browser.close();
  console.log(`${passed} passed, ${failures} failed`);
  process.exit(failures === 0 ? 0 : 1);
})().catch((e) => {
  console.log(`FAILED: ${e.stack || e}`);
  process.exit(1);
});
