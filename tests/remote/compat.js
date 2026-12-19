// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// An unmodified Windows build served to a browser (docs/REMOTE.md, "Windows builds"), run by tests/remote/run.sh:
// tests/binary-compat/apps/CustomerDesk (net8.0-windows, compiled against Microsoft's reference assemblies, its
// CustomerDesk.exe named), served by winforms-nt serve, which starts it through winforms-nt run with the compat
// directory and its remote backend. Used in Chromium like a person would, and checked from the inside through the
// application's MCP (winforms-nt mcp; the MCP agent is in the compat directory too):
//
// - the main form is the page and shows the application's pixels (its own picture, MCP screenshot);
// - a click on a row of the grid selects that customer, a click on a tab switches it;
// - typing (umlauts included) edits the bound text box, and the grid follows; typing in the tool strip's filter box
//   filters the grid;
// - a reload returns to the same instance, with its state;
// - File > Exit ends the application (exit code 0) and the page says so.
//
//   node compat.js <url> <results dir> <winforms-nt command...>

const { chromium } = require('playwright');
const { execFileSync } = require('child_process');
const fs = require('fs');

const [url, results, ...runner] = process.argv.slice(2);
let failures = 0;
let passed = 0;

function check(condition, text) {
  console.log(`${condition ? 'ok' : 'FAILED'}: ${text}`);
  if (condition) {
    passed++;
  } else {
    failures++;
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

function get(target, path) {
  const value = mcp('get', target, path)?.values?.[path]?.value;
  return value === undefined ? null : value;
}

/** The bounds of a control in the page (the main form is the page, at 0, 0, scale 1): MCP's screen coordinates. */
function bounds(name) {
  return mcp('find', name)?.matches?.[0]?.bounds ?? null;
}

async function waitFor(predicate, timeout = 10000) {
  const end = Date.now() + timeout;
  while (Date.now() < end) {
    if (await predicate()) {
      return true;
    }

    await new Promise((r) => setTimeout(r, 200));
  }

  return false;
}

/** The pixels of the page's window canvas that differ from the application's own picture of the form (-1: other size). */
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
  page.on('dialog', (dialog) => dialog.accept());
  page.on('pageerror', (e) => check(false, `no error in the page: ${e.message}`));
  try {
    // 1. The page: the Windows build runs on the server, its main form fills the page.
    await page.goto(url);
    check(await waitFor(() => page.evaluate(() => !!document.querySelector('[data-wfnt-window][data-page="true"]')), 20000), 'the main form is the page');
    check(await waitFor(() => get('countLabel', 'Text') === '12 customers', 20000), 'the Windows build runs on the server (MCP answers: 12 customers)');
    const info = mcp('app-info');
    check(info && info.platform === 'Remote' && /CustomerDesk\.dll$/.test(info.entry_assembly || ''), `it runs on the remote backend, through winforms-nt run (${info && info.platform}, ${info && info.entry_assembly})`);

    // 2. The pixels are the application's.
    mcp('wait', 'idle');
    await page.waitForTimeout(800);
    mcp('screenshot', '--target', 'MainForm', '-o', `${results}/compat-surface.png`);
    await page.screenshot({ path: `${results}/compat-page.png` });
    if (fs.existsSync(`${results}/compat-surface.png`)) {
      const differing = await differingPixels(page, `${results}/compat-surface.png`);
      check(differing >= 0 && differing < 2000, `the page shows the application's pixels (${differing} differ, of ${1280 * 800})`);
    } else {
      check(false, 'MCP screenshot of the main form');
    }

    // 3. Clicks: a row of the grid, then the Details tab.
    const grid = bounds('customerGrid');
    const header = Number(get('customerGrid', 'ColumnHeadersHeight'));
    const row = Number(get('customerGrid', 'Rows.2.Height'));
    const nameColumn = Number(get('customerGrid', 'RowHeadersWidth')) + Number(get('customerGrid', 'Columns.0.Width')) + 40;
    await page.mouse.click(grid.x + nameColumn, grid.y + header + 2 * row + row / 2);
    check(await waitFor(() => String(get('customerGrid', 'CurrentCell.RowIndex')) === '2' && get('MainForm', 'Text') === 'CustomerDesk - Around the Horn'),
      `a click on a row of the grid selects that customer (${get('MainForm', 'Text')})`);
    const tabs = bounds('tabControl');
    await page.mouse.click(tabs.x + 95, tabs.y + 12);
    check(await waitFor(() => String(get('tabControl', 'SelectedIndex')) === '1'), 'a click on the Details tab selects it');
    check(await waitFor(() => get('nameBox', 'Text') === 'Around the Horn'), 'the details show the customer clicked');

    // 4. Typing: the bound text box (the grid follows), the filter box of the tool strip.
    const name = bounds('nameBox');
    await page.mouse.click(name.x + name.width / 2, name.y + name.height / 2);
    await page.keyboard.press('Control+A');
    await page.keyboard.type('Around the Horn – Grüße');
    check(await waitFor(() => get('nameBox', 'Text') === 'Around the Horn – Grüße'), 'typing in the page types in the text box (umlauts included)');
    await page.mouse.click(tabs.x + 35, tabs.y + 12);
    check(await waitFor(() => String(get('tabControl', 'SelectedIndex')) === '0' && get('customerGrid', 'Rows.2.Cells.1.Value') === 'Around the Horn – Grüße'),
      'the grid shows what was typed (data binding)');
    const filter = bounds('filterBox');
    await page.mouse.click(filter.x + filter.width / 2, filter.y + filter.height / 2);
    await page.keyboard.type('ber');
    check(await waitFor(() => String(get('customerGrid', 'Rows.Count')) === '3'), 'typing in the filter box filters the grid (3 customers)');
    await page.waitForTimeout(500);
    await page.screenshot({ path: `${results}/compat-typed.png` });

    // 5. A reload returns to the same instance, with its state.
    const pid = info && info.pid;
    await page.reload();
    check(await waitFor(() => page.evaluate(() => !!document.querySelector('[data-wfnt-window][data-page="true"]')), 15000), 'the page comes back after a reload');
    check(mcp('app-info')?.pid === pid && String(get('customerGrid', 'Rows.Count')) === '3' && get('filterBox', 'Text') === 'ber',
      'a reload returns to the same instance, with its state');
    mcp('wait', 'idle');
    await page.waitForTimeout(1500);
    await page.screenshot({ path: `${results}/compat-reloaded.png` });
    const blank = await page.evaluate(() => {
      const canvas = document.querySelector('[data-wfnt-window] canvas');
      const data = canvas.getContext('2d').getImageData(0, 0, canvas.width, canvas.height).data;
      const colors = new Set();
      for (let i = 0; i < data.length && colors.size < 50; i += 4 * 97) {
        colors.add((data[i] << 16) | (data[i + 1] << 8) | data[i + 2]);
      }

      return colors.size < 5;
    });
    check(!blank, 'the reloaded page shows the application again');

    // 6. File > Exit: the application ends, and the page says so.
    const file = bounds('fileMenu') || { x: 8, y: 2, width: 30, height: 20 };
    await page.mouse.click(file.x + file.width / 2, file.y + file.height / 2);
    await page.waitForTimeout(500);
    await page.keyboard.press('x');
    check(await waitFor(() => page.evaluate(() => !!document.getElementById('winforms-nt-ended')), 15000), 'File > Exit ends the application, and the page says so');
  } catch (e) {
    check(false, `${e.stack || e}`);
  } finally {
    await browser.close();
  }

  console.log(`compat: ${passed} passed, ${failures} failed`);
  process.exit(failures === 0 ? 0 : 1);
})();
