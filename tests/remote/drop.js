// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// Files and text dragged from the user's computer onto the page (docs/REMOTE.md, "Platform services"), run by
// tests/remote/run.sh on tests/remote/apps/WinFormsDropProbe. The application prints "AT DropTarget <x> <y>" (CSS pixels of the page) and a
// "DROP ... text=<text> ... files=<paths>" line per drop.
//
// The drags are HTML5 drag events with a DataTransfer holding real File objects, dispatched in the page: what the
// browser fires when files come from the desktop.
//
//   node drop.js <url> <serve log> <results dir>

const { chromium } = require('playwright');
const fs = require('fs');
const path = require('path');

const [url, serveLog, results] = process.argv.slice(2);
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

const log = () => fs.readFileSync(serveLog, 'utf8');

async function waitLog(pattern, timeout = 10000) {
  const end = Date.now() + timeout;
  while (Date.now() < end) {
    const match = log().match(pattern);
    if (match) {
      return match;
    }

    await new Promise((r) => setTimeout(r, 100));
  }

  return null;
}

/**
 * Drags files (name -> content) or text onto the page: dragenter, a dragover at each point (waiting for the server's
 * answer, then reading the drop cursor the page sets: a synthetic DataTransfer keeps no dropEffect), then a drop.
 */
async function drag(page, points, { files = {}, text = '', drop = true } = {}) {
  return page.evaluate(async ({ points, files, text, drop }) => {
    const transfer = new DataTransfer();
    for (const [name, content] of Object.entries(files)) {
      transfer.items.add(new File([content], name, { type: 'text/plain' }));
    }

    if (text) {
      transfer.setData('text/plain', text);
    }

    const fire = (type, [x, y]) => {
      const target = document.elementFromPoint(x, y) || document.body;
      const event = new DragEvent(type, { bubbles: true, cancelable: true, clientX: x, clientY: y, dataTransfer: transfer });
      target.dispatchEvent(event);
      return event;
    };
    const effects = [];
    fire('dragenter', points[0]);
    for (const point of points) {
      fire('dragover', point);
      await new Promise((r) => setTimeout(r, 600));
      fire('dragover', point);
      effects.push(globalThis.__wfntState.dropEffect);
    }

    let prevented = false;
    if (drop) {
      prevented = fire('drop', points[points.length - 1]).defaultPrevented;
    }

    return { effects, prevented };
  }, { points, files, text, drop });
}

(async () => {
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1000, height: 700 } });
  page.on('dialog', (dialog) => dialog.accept());
  page.on('pageerror', (e) => check(false, `no error in the page: ${e.message}`));
  try {
    await page.goto(url);
    const at = await waitLog(/^AT DropTarget (\d+) (\d+)$/m, 20000);
    check(at, 'the application shows its drop target');
    const target = [Number(at[1]), Number(at[2])];
    const outside = [target[0], 380];
    const content = 'dropped from the browser: äöü';
    const result = await drag(page, [outside, target], { files: { 'dropped.txt': content, 'second.txt': 'two' } });
    check(result.prevented, 'the page takes the drop (the browser does not open the file)');
    check(result.effects[0] === 'none' && result.effects[1] === 'copy', `the drop cursor follows what the element under the pointer accepts (${result.effects})`);

    const files = await waitLog(/^DROP .*files=(\S*)/m);
    check(files && /\/dropped\.txt\|.*\/second\.txt$/.test(files[1]), `the drop target gets the files, uploaded to the server (${files && files[1]})`);
    const sizes = log().match(/^DROP .*sizes=(\S*)/m);
    if (sizes) {
      check(sizes[1] === `${Buffer.byteLength(content)}|3`, `the uploaded files are whole (${sizes[1]} bytes)`);
    }

    await page.screenshot({ path: path.join(results, 'drop.png') });
    await drag(page, [target], { text: 'Text from the browser' });
    check(await waitLog(/^DROP .*text=Text from the browser /m), 'the drop target gets text dragged from the browser');
    check(/^DROP text=Text from the browser plain=1 /m.test(log()), 'the dropped text is UnicodeText and Text');

    // The upload limit (run.sh starts the application with 3 MB): a larger file is not read, the page says why; a
    // smaller one shows its progress in the status line.
    await page.evaluate(() => {
      globalThis.__statusTexts = [];
      new MutationObserver(() => {
        const box = document.querySelector('[role=status]');
        if (box && box.style.display !== 'none') {
          globalThis.__statusTexts.push(box.textContent);
        }
      }).observe(document.body, { subtree: true, childList: true, characterData: true, attributes: true });
    });
    let drops = (log().match(/^DROP /gm) || []).length;
    await drag(page, [target], { files: { 'large.bin': 'x'.repeat(4 << 20) } });
    await page.waitForTimeout(800);
    const refused = await page.evaluate(() => globalThis.__statusTexts.join(' / '));
    check(/too large to upload/.test(refused) && (log().match(/^DROP /gm) || []).length === drops, `files over the upload limit are refused in the page (${refused})`);
    await drag(page, [target], { files: { 'big.bin': 'y'.repeat(2 << 20) } });
    const big = await waitLog(/^DROP .*files=(\S*\/big\.bin)/m);
    check(big && fs.existsSync(big[1]) && fs.statSync(big[1]).size === 2 << 20, `a file under the limit is uploaded whole (${big && big[1]})`);
    const progress = await page.evaluate(() => globalThis.__statusTexts.join(' / '));
    check(/Reading big\.bin… \d+%/.test(progress), `the status line shows the progress of a large upload (${progress.slice(-120)})`);

    drops = (log().match(/^DROP /gm) || []).length;
    await drag(page, [target, outside], { files: { 'nope.txt': 'x' }, drop: false });
    await page.evaluate(() => document.dispatchEvent(new DragEvent('dragleave', { bubbles: true, clientX: 0, clientY: 0, dataTransfer: new DataTransfer() })));
    await page.waitForTimeout(800);
    check((log().match(/^DROP /gm) || []).length === drops, 'a drag that leaves drops nothing');
  } catch (e) {
    check(false, `${e.stack || e}`);
  } finally {
    await browser.close();
  }

  console.log(`drop: ${passed} passed, ${failures} failed`);
  process.exit(failures === 0 ? 0 : 1);
})();
