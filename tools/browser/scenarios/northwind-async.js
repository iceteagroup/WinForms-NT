// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// The asynchronous calls of the Northwind Dashboard in the page (samples/NorthwindDashboard.Browser), run in both
// modes of docs/WASM.md ("Two modes"): with JavaScript Promise Integration (WFNT_EXPECT_BLOCKING=jspi, the default) and
// without it (run.js --no-jspi, WFNT_EXPECT_BLOCKING=none), where the page's events drive the WinForms loop and nothing
// may block. The page starts (await Application.RunAsync), the views are switched through the sidebar (a Timer of the
// application ticks after each), the order dialog is opened from the Orders grid (await ShowDialogAsync) and closed, a message box
// is shown with F8 (await MessageBox.ShowAsync) and answered twice (Enter: Yes, a click on No), and the dialog is
// opened again from the keyboard. Positions come from the page's WFNT-LAYOUT and WFNT-ACTIVE lines. Prints CHECK lines;
// with WFNT_SHOTS set, saves screenshots there as northwind-<mode>-*.png.
const path = require('path');

module.exports = async (page, { lines }) => {
  const expected = process.env.WFNT_EXPECT_BLOCKING ?? 'jspi';
  const dir = process.env.WFNT_SHOTS;
  const shot = async (name) => {
    if (dir) {
      await page.screenshot({ path: path.join(dir, `northwind-${expected}-${name}.png`) });
    }
  };
  const check = (ok, text) => {
    lines.push(`CHECK ${ok ? 'ok' : 'FAILED'} ${text}`);
    if (!ok) {
      throw new Error(text);
    }
  };
  const after = async (from, marker, ms = 20000) => {
    const end = Date.now() + ms;
    while (Date.now() < end) {
      for (let i = from; i < lines.length; i++) {
        if (lines[i].includes(marker)) {
          return lines[i];
        }
      }

      await page.waitForTimeout(25);
    }

    throw new Error(`timeout waiting for ${marker}`);
  };
  const lastLine = (marker) => {
    for (let i = lines.length - 1; i >= 0; i--) {
      if (lines[i].startsWith(marker)) {
        return lines[i];
      }
    }

    return null;
  };
  const layout = () => {
    const map = {};
    for (const item of (lastLine('WFNT-LAYOUT') ?? '').split(' ').slice(1)) {
      const [name, at] = item.split('=');
      const [x, y] = at.split(',').map(Number);
      map[name] = { x, y };
    }

    return map;
  };
  const settle = async (ms = 600) => page.waitForTimeout(ms);

  // ---- The mode: what the backend reports, and what the page has.
  const start = lastLine('WFNT-START') ?? '';
  check(start.includes(`blocking=${expected}`), `the backend reports blocking=${expected} (${start})`);
  const jspi = await page.evaluate(() => typeof WebAssembly.Suspending === 'function' && typeof WebAssembly.promising === 'function' && !globalThis.__wfntNoJspi);
  check(jspi === (expected === 'jspi'), `JSPI in the page: ${jspi}`);
  const driven = await page.evaluate(() => globalThis.__wfntState.eventDriven);
  check(driven === (expected === 'none'), `the events of the page drive the loop: ${driven}`);
  await settle();
  await shot('1-overview');

  // ---- Views through the sidebar.
  for (const view of ['Sales', 'Customers', 'Orders']) {
    const from = lines.length;
    const at = layout()[view];
    check(at !== undefined, `sidebar button of ${view} in the layout`);
    await page.mouse.click(at.x, at.y);
    await after(from, `WFNT-VIEW ${view}`);

    // A Timer of the application (the scroll tracker, 250 ms) reports the view without any input.
    await after(from, `WFNT-SCROLL view=${view}`);
    await settle();
    check(true, `view ${view} shown, and a Timer of the application ticked`);
  }

  // ---- The order dialog: await ShowDialogAsync from the double click on the first order.
  let close;
  {
    const row = layout().row;
    check(row !== undefined, 'the first row of the orders grid in the layout');
    let from = lines.length;
    await page.mouse.dblclick(row.x, row.y);
    const active = await after(from, 'WFNT-ACTIVE OrderDialog');
    await settle(900);
    await shot('2-order-dialog');

    // The page under the dialog does not take input: a click on the sidebar changes no view.
    from = lines.length;
    await page.mouse.click(layout().Sales.x, layout().Sales.y);
    await settle(500);
    check(!lines.slice(from).some((l) => l.includes('WFNT-VIEW')), 'the page is disabled while the dialog is open');

    close = active.match(/close=(\d+),(\d+)/);
    check(close !== null, `the dialog's close button (${active})`);
    from = lines.length;
    await page.mouse.click(Number(close[1]), Number(close[2]));
    await after(from, 'WFNT-ACTIVE MainPage');
    check(true, 'the order dialog closed (ShowDialogAsync completed)');

    // The page takes input again.
    from = lines.length;
    await page.mouse.click(layout().Sales.x, layout().Sales.y);
    await after(from, 'WFNT-VIEW Sales');
    check(true, 'the page is enabled again after the dialog');
  }

  // ---- A message box: await MessageBox.ShowAsync (F8), answered with Enter (the default button: Yes).
  {
    let from = lines.length;
    await page.keyboard.press('F8');
    await after(from, 'WFNT-MSGBOX shown');
    await after(from, 'WFNT-ACTIVE NTMessageBoxForm');
    await settle(500);
    await shot('3-message-box');
    await page.keyboard.press('Enter');
    const answer = await after(from, 'WFNT-MSGBOX Yes');
    check(answer.includes(`canBlock=${expected === 'jspi' ? 'True' : 'False'}`), `MessageBox.ShowAsync returned Yes (${answer})`);
    await after(from, 'WFNT-ACTIVE MainPage');

    // Again, answered with Escape? There is no Cancel button: the N key presses No.
    from = lines.length;
    await page.keyboard.press('F8');
    await after(from, 'WFNT-ACTIVE NTMessageBoxForm');
    await settle(300);
    await page.keyboard.press('n');
    await after(from, 'WFNT-MSGBOX No');
    check(true, 'MessageBox.ShowAsync returned No');
  }

  // ---- The dialog again after the message boxes, closed with Escape.
  {
    let from = lines.length;
    await page.mouse.click(layout().Orders.x, layout().Orders.y);
    await after(from, 'WFNT-VIEW Orders');
    await settle();
    from = lines.length;
    await page.mouse.dblclick(layout().row.x, layout().row.y);
    await after(from, 'WFNT-ACTIVE OrderDialog');
    await settle(500);
    from = lines.length;
    await page.keyboard.press('Escape');
    await after(from, 'WFNT-ACTIVE MainPage');
    check(true, 'the order dialog opened again and closed with Escape');
  }

  check(!lines.some((l) => l.includes('PlatformNotSupportedException') || l.includes('unhandled exception') || l.includes('loop failed')), 'no blocking call was made and nothing failed');
  await shot('4-end');
};
