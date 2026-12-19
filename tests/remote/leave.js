// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// Closing the tab and reloading it (docs/REMOTE.md, "Sessions"), run by tests/remote/run.sh with winforms-nt serve
// started with --leave <seconds>:
//
// - a reload: the browser asks first; the same instance goes on, also after the leave time has passed;
// - closing the tab: the browser asks first; the application ends within the leave time.
//
//   node leave.js <url> <serve log> <leave seconds> <x> <y>    (x, y: somewhere to click in the page, harmlessly)

const { chromium } = require('playwright');
const fs = require('fs');

const [url, serveLog, leaveText, xText, yText] = process.argv.slice(2);
const leave = Number(leaveText);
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
const count = (pattern) => (log().match(new RegExp(pattern, 'gm')) || []).length;

async function until(condition, timeout) {
  const end = Date.now() + timeout;
  while (Date.now() < end) {
    if (condition()) {
      return true;
    }

    await new Promise((r) => setTimeout(r, 200));
  }

  return condition();
}

(async () => {
  const browser = await chromium.launch();
  const context = await browser.newContext({ viewport: { width: 1000, height: 700 } });
  const page = await context.newPage();
  const dialogs = [];
  page.on('dialog', (dialog) => {
    dialogs.push(dialog.type());
    dialog.accept();
  });
  try {
    await page.goto(url);
    check(await until(() => count('session \\d+ started') === 1, 20000), 'the application starts');
    await page.waitForTimeout(4000);

    // Browsers ask only on a page the user has interacted with.
    await page.mouse.click(Number(xText), Number(yText));
    await page.waitForTimeout(500);

    await page.reload();
    check(dialogs.filter((d) => d === 'beforeunload').length === 1, 'a reload: the browser asks first');
    await page.waitForTimeout((leave + 3) * 1000);
    check(count('session \\d+ started') === 1 && count('session \\d+ ended') === 0, `a reload: the same instance goes on, also after ${leave} s`);
    const windows = await page.evaluate(() => document.querySelectorAll('canvas').length);
    check(windows > 0, 'a reload: the page shows the application again');

    await page.mouse.click(Number(xText), Number(yText));
    await page.waitForTimeout(500);
    await page.close({ runBeforeUnload: true });
    check(await until(() => dialogs.filter((d) => d === 'beforeunload').length === 2, 5000), 'closing the tab: the browser asks first');
    check(await until(() => /session \d+ ended \(exit code 0/.test(log()), (leave + 15) * 1000), 'closing the tab: the application ends (exit code 0)');
  } catch (e) {
    check(false, `${e.stack || e}`);
  } finally {
    await browser.close();
  }

  console.log(`leave: ${passed} passed, ${failures} failed`);
  process.exit(failures === 0 ? 0 : 1);
})();
