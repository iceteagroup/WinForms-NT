// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// Features of the remote backend (docs/REMOTE.md, "Features"), run by tests/remote/run.sh on
// tests/remote/apps/WinFormsFeatureProbe, an application without the backend served by winforms-nt serve:
//
// - A paste without the paste key: the application reads the clipboard in a click handler and gets the browser's.
// - A WebView2 is an iframe of the page over its control: the results of scripts (the page answers), messages from
//   the document and back, a click in the document, and a navigation to a file of the user's computer refused.
// - The settings of the run (run.sh): WINFORMS_NT_REMOTE_PAGE_MODE=0 (the main form floats) and
//   WINFORMS_NT_REMOTE_TRACE=1 (the events on the standard error).
//
// The application prints "AT <name> <x> <y>" (CSS pixels of the page) and a line per result.
//
//   node features.js <url> <serve log> <results dir>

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

async function waitLog(pattern, timeout = 15000) {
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

async function at(name, timeout = 20000) {
  const match = await waitLog(new RegExp(`^AT ${name} (\\d+) (\\d+)$`, 'm'), timeout);
  return match ? [Number(match[1]), Number(match[2])] : null;
}

(async () => {
  const browser = await chromium.launch();
  const context = await browser.newContext({ viewport: { width: 1000, height: 700 }, geolocation: { latitude: 45.43, longitude: 12.33 } });
  await context.grantPermissions(['clipboard-read', 'clipboard-write', 'geolocation'], { origin: new URL(url).origin });
  const page = await context.newPage();
  page.on('dialog', (dialog) => dialog.accept());
  page.on('pageerror', (e) => check(false, `no error in the page: ${e.message}`));
  try {
    await page.goto(`${url}?q=probe%20page`);
    const pasteButton = await at('PasteButton');
    const web = await at('Web');
    check(pasteButton && web, 'the application shows its controls');

    // A paste without the paste key: the browser's clipboard, read when the application reads its clipboard.
    const copied = `from the browser ${Date.now()}`;
    await page.evaluate((text) => navigator.clipboard.writeText(text), copied);
    await page.mouse.click(pasteButton[0], pasteButton[1]);
    const pasted = await waitLog(/^PASTE text=(.*)$/m);
    check(pasted && pasted[1] === copied, `a paste without the paste key gets the browser's clipboard (${pasted && pasted[1]})`);

    // The page (Browser): what the browser said in its hello, and scripts run in it.
    const info = await waitLog(/^BROWSER (.*)$/m);
    check(info && /available=True ua=True /.test(info[1]) && /url=http:\/\/127\.0\.0\.1:\d+\/\?q=probe%20page /.test(info[1]) && / q=probe page /.test(info[1]),
      `Browser tells the page's address, its query and the user agent (${info && info[1]})`);
    await waitLog(/^EVAL throws.*$/m, 20000);
    const evals = Object.fromEntries([...log().matchAll(/^EVAL (\w+)(=| threw: )(.*)$/gm)].map((m) => [m[1], m[2] === '=' ? m[3] : `threw ${m[3]}`]));
    check(evals.number === '3' && evals.page === '"object"', `Browser.EvalAsync runs a script in the page (${evals.number}, ${evals.page})`);
    check(evals.promise === '{"ok":[1,"two"]}', `a promise is awaited, its value comes back as JSON (${evals.promise})`);
    check(evals.undefined === '(null)', `undefined is null (${evals.undefined})`);
    check(evals.throws === 'threw boom', `a script that throws faults the task with its message (${evals.throws})`);

    // Device in a browser: the application's localStorage, the browser's location and features.
    const storage = await waitLog(/^STORAGE (.*)$/m);
    check(storage && storage[1] === 'probe=stored color=blue keys=preferences/color,probe', `Browser.Storage and Device.Preferences keep values (${storage && storage[1]})`);
    const stored = await page.evaluate(() => [localStorage.getItem('winforms-nt:/:probe'), localStorage.getItem('winforms-nt:/:preferences/color')]);
    check(stored[0] === 'stored' && stored[1] === 'blue', `they are in the page's localStorage, under the application's prefix (${stored})`);
    const geo = await waitLog(/^GEO (.*)$/m);
    check(geo && geo[1] === '45.43 12.33', `Device.Geolocation gets the browser's location (${geo && geo[1]})`);
    const device = await waitLog(/^DEVICE (.*)$/m);
    check(device && /vibrate=True launcher=True/.test(device[1]), `Device.Vibration follows the browser, Device.Launcher opens links in it (${device && device[1]})`);

    // The web view: an iframe of the page over the control.
    const scripts = await waitLog(/^SCRIPT throws.*$/m, 20000);
    check(scripts, 'the scripts in the web view answered');
    const answers = Object.fromEntries([...log().matchAll(/^SCRIPT (\w+)=(.*)$/gm)].map((m) => [m[1], m[2]]));
    check(answers.number === '3', `a script's number result comes back from the page (${answers.number})`);
    check(answers.text === '"Hello from the probe"', `a script's string result (${answers.text})`);
    check(answers.object === '{"a":[1,2],"b":"x"}', `a script's object result as JSON (${answers.object})`);
    check(answers.undefined === 'null' && answers.throws === 'null', `undefined and a script that throws are null (${answers.undefined}, ${answers.throws})`);
    check(await waitLog(/^MESSAGE \{"kind":"ready"\}$/m), 'the document posts a message to the application (chrome.webview.postMessage)');
    check(await waitLog(/^MESSAGE \{"kind":"echo","got":"pong"\}$/m), 'the application posts a message to the document, which answers');
    const blocked = await waitLog(/^BLOCKED success=(\w+)$/m);
    check(blocked && blocked[1] === 'False', `a navigation to a file of the user's computer is refused (${blocked && blocked[1]})`);
    const frame = await page.evaluate(() => {
      const iframe = document.querySelector('iframe');
      if (!iframe) {
        return null;
      }

      const r = iframe.getBoundingClientRect();
      return { x: r.left, y: r.top, width: r.width, height: r.height, inWindow: !!iframe.closest('[data-wfnt-window]'), src: iframe.getAttribute('src') };
    });
    check(frame && frame.inWindow && web[0] > frame.x && web[0] < frame.x + frame.width && web[1] > frame.y && web[1] < frame.y + frame.height,
      `the web view is an iframe in its window's element, over the control (${JSON.stringify(frame)})`);
    check(frame && !/^file:/i.test(frame.src || ''), `the refused navigation did not reach the iframe (${frame && frame.src})`);
    await page.frameLocator('iframe').locator('#b').click();
    check(await waitLog(/^MESSAGE \{"kind":"clicked"\}$/m), 'a click in the document reaches its script, which tells the application');
    await page.screenshot({ path: path.join(results, 'features.png') });

    // WINFORMS_NT_REMOTE_PAGE_MODE=0: the main form is a window on the page, not the page.
    const box = await page.evaluate(() => {
      const el = document.querySelector('[data-wfnt-window]');
      const r = el.getBoundingClientRect();
      return { width: r.width, height: r.height };
    });
    check(box.width < 1000 && box.height < 700, `with WINFORMS_NT_REMOTE_PAGE_MODE=0 the main form floats (${box.width}x${box.height})`);
    check(/^WINFORMS-NT-REMOTE event /m.test(log()) && /^WINFORMS-NT-REMOTE Present /m.test(log()), 'WINFORMS_NT_REMOTE_TRACE=1 prints the events and the frames');
  } catch (e) {
    check(false, `${e.stack || e}`);
  } finally {
    await browser.close();
  }

  console.log(`features: ${passed} passed, ${failures} failed`);
  process.exit(failures === 0 ? 0 : 1);
})();
