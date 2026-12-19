// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// The Northwind Dashboard in the page (samples/NorthwindDashboard.Browser): every view through the sidebar, the
// Overview scrolled with the mouse wheel and with a finger (a drag, then a fling), the order dialog opened from the
// Orders grid (modal through JSPI) and closed, the dark theme and back, the search palette, and the page resized to the
// Tablet and Phone profiles. Positions come from the page's WFNT-LAYOUT lines; scroll positions and the statistics of
// the pre-painted scroll margin from its WFNT-SCROLL lines. Prints CHECK and MEASURE lines; with WFNT_SHOTS set, saves a
// screenshot of each step there as northwind-*.png.
const path = require('path');

const VIEWS = ['Overview', 'Sales', 'Orders', 'Fulfillment', 'Products', 'Customers', 'Team'];

module.exports = async (page, { lines }) => {
  const dir = process.env.WFNT_SHOTS;
  const prefix = process.env.WFNT_SHOT_PREFIX ?? 'northwind';
  const shot = async (name) => {
    if (dir) {
      await page.screenshot({ path: path.join(dir, `${prefix}-${name}.png`) });
    }
  };
  const check = (ok, text) => {
    lines.push(`CHECK ${ok ? 'ok' : 'FAILED'} ${text}`);
    if (!ok) {
      throw new Error(text);
    }
  };
  const measure = (text) => lines.push(`MEASURE ${text}`);

  // Waits for a console line containing `marker` printed after line index `from`.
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
  const scroll = () => {
    const text = lastLine('WFNT-SCROLL') ?? '';
    const value = (name) => Number((text.match(new RegExp(`${name}=(\\d+)`)) ?? [0, 0])[1]);
    return { y: value('y'), composed: value('composed'), missed: value('missed'), bands: value('bands'), fling: value('fling'), text };
  };
  const settle = async (ms = 700) => page.waitForTimeout(ms);
  const viewport = page.viewportSize();

  // ---- Every view through the sidebar.
  let index = 1;
  for (const view of VIEWS) {
    if (view !== 'Overview') {
      const from = lines.length;
      const at = layout()[view];
      check(at !== undefined, `sidebar button of ${view} in the layout`);
      const t = Date.now();
      await page.mouse.click(at.x, at.y);
      await after(from, `WFNT-VIEW ${view}`);
      measure(`view ${view}: click to shown ${Date.now() - t} ms (first visit: created and laid out)`);
    }

    await settle(900);
    await shot(`${String(index++).padStart(2, '0')}-${view.toLowerCase()}`);

    // The fonts (the bundled Inter: Regular, SemiBold, Bold) of the shell and of the Orders grid.
    if (view === 'Orders') {
      const fonts = lastLine('WFNT-FONTS') ?? '';
      const item = (name) => (fonts.match(new RegExp(`(?:^WFNT-FONTS |; )${name.replace('.', '\\.')}=([^;]*)`)) ?? [0, ''])[1];
      check(item('family') === 'Inter', `the shell font family is Inter (${fonts})`);
      check(item('body').startsWith('Inter/Regular/'), `body text in Inter Regular (${item('body')})`);
      check(item('bodyStrong').startsWith('Inter SemiBold/Regular/'), `600 weight in Inter SemiBold (${item('bodyStrong')})`);
      check(item('brand').startsWith('Inter/Bold/'), `700 weight in Inter Bold (${item('brand')})`);
      check(item('grid.cells').startsWith('Inter/'), `Orders grid cells in Inter (${item('grid.cells')})`);
      check(item('grid.headers').startsWith('Inter SemiBold/'), `Orders grid headers in Inter SemiBold (${item('grid.headers')})`);
    }
  }

  // ---- The Overview scrolled with the mouse wheel: each notch uncovers 100 px, copied from the pre-painted scroll
  // margin when the layer holds them. Time from the wheel event to the frame presented (presents counted by winforms-nt.js).
  {
    let from = lines.length;
    await page.mouse.click(layout().Overview.x, layout().Overview.y);
    await after(from, 'WFNT-VIEW Overview');
    await settle(1000);
    const before = scroll();
    // The padding of the content panel left of the cards: wheel and finger reach the view itself, not a grid or chart.
    const x = layout().Overview.x + 136;
    const y = Math.round(viewport.height * 0.6);
    await page.mouse.move(x, y);
    const result = await page.evaluate(async ({ x, y }) => {
      const target = document.elementFromPoint(x, y);
      const frame = () => new Promise((r) => requestAnimationFrame(r));
      const presents = () => globalThis.__wfnt.stats()[0];
      const times = [];
      for (let i = 0; i < 24; i++) {
        // 4 notches down, 4 up (480 px: the Overview at 1440x900 scrolls by about 520).
        const down = Math.floor(i / 4) % 2 === 0;
        const count = presents();
        const t = performance.now();
        target.dispatchEvent(new WheelEvent('wheel', { deltaY: down ? 100 : -100, deltaMode: 0, clientX: x, clientY: y, bubbles: true, cancelable: true }));
        while (presents() === count && performance.now() - t < 1000) {
          await new Promise((r) => setTimeout(r, 0));
        }

        if (presents() !== count) {
          times.push(performance.now() - t);
        }

        // Idle time between notches (a person turns the wheel a notch every 50 to 100 ms): the layer paints its bands.
        await frame();
        await frame();
        await frame();
      }

      return times;
    }, { x, y });
    const sorted = [...result].sort((a, b) => a - b);
    check(result.length >= 20, `wheel notches presented a frame: ${result.length} of 24`);
    measure(`wheel: notch to frame presented median ${sorted[sorted.length >> 1].toFixed(1)} ms, max ${sorted[sorted.length - 1].toFixed(1)} ms (${result.length} notches of 100 px)`);
    await settle(400);
    const wheeled = scroll();
    check(wheeled.composed > before.composed, `wheel scrolling copied strips from the pre-painted scroll margin (${before.text} -> ${wheeled.text})`);

    // Down 6 notches and a screenshot of the scrolled view.
    for (let i = 0; i < 6; i++) {
      await page.mouse.wheel(0, 100);
      await page.waitForTimeout(60);
    }

    await settle(600);
    check(scroll().y > 300, `the Overview scrolled down with the wheel (${scroll().text})`);
    await shot('08-overview-scrolled');
    for (let i = 0; i < 12; i++) {
      await page.mouse.wheel(0, -100);
      await page.waitForTimeout(40);
    }

    await settle(600);
    check(scroll().y === 0, `back to the top with the wheel (${scroll().text})`);

    // ---- A finger: a drag up of 300 px, then a fling (the finger lifted while moving fast).
    const cdp = await page.context().newCDPSession(page);
    await cdp.send('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 });
    const touch = async (type, px, py) => cdp.send('Input.dispatchTouchEvent', {
      type, touchPoints: type === 'touchEnd' ? [] : [{ x: px, y: py, id: 1 }],
    });
    const drag = async (x0, y0, dy, steps, stepMs) => {
      await touch('touchStart', x0, y0);
      for (let i = 1; i <= steps; i++) {
        await page.waitForTimeout(stepMs);
        await touch('touchMove', x0, y0 + (dy * i) / steps);
      }

      await touch('touchEnd');
    };
    const dragStart = scroll();
    await drag(x, y + 150, -300, 15, 30);
    await settle(500);
    const dragged = scroll();
    check(dragged.y >= 250, `a slow finger drag of 300 px scrolled the Overview by ${dragged.y - dragStart.y} px (${dragged.text})`);

    // The fling, from the top: frames presented while the content decelerates, the gaps between them.
    for (let i = 0; i < 6; i++) {
      await page.mouse.wheel(0, -100);
      await page.waitForTimeout(40);
    }

    await settle(800);
    from = lines.length;
    const flingStart = scroll().y;
    const framesPromise = page.evaluate(async () => {
      const presents = () => globalThis.__wfnt.stats()[0];
      const start = performance.now();
      let last = presents();
      let lastTime = start;
      const gaps = [];
      while (performance.now() - start < 1500) {
        await new Promise((r) => requestAnimationFrame(r));
        const now = performance.now();
        const count = presents();
        if (count !== last) {
          gaps.push(now - lastTime);
          last = count;
          lastTime = now;
        }
      }

      return gaps;
    });
    await drag(x, y + 100, -120, 6, 16);
    const gaps = (await framesPromise).slice(1);
    await settle(1200);
    const flung = scroll();
    check(flung.y - flingStart > 120 + 60, `a fling carried the Overview past the finger: ${flung.y - flingStart} px for a 120 px swipe (${flung.text})`);
    if (gaps.length > 2) {
      const s = [...gaps].sort((a, b) => a - b);
      measure(`fling: ${gaps.length} frames presented, interval median ${s[s.length >> 1].toFixed(1)} ms, longest ${s[s.length - 1].toFixed(1)} ms`);
    }

    measure(`scroll layer after the wheel, the drag and the fling: ${flung.text}`);
    await shot('09-overview-flung');
    // Back to the top with a fling down.
    await drag(x, y - 200, 400, 6, 16);
    await settle(1500);
    await cdp.send('Emulation.setTouchEmulationEnabled', { enabled: false });
  }

  // ---- The order dialog: a double click on the first order of the Orders grid; ShowDialog blocks .NET through JSPI.
  {
    let from = lines.length;
    await page.mouse.click(layout().Orders.x, layout().Orders.y);
    await after(from, 'WFNT-VIEW Orders');
    await settle(600);
    const row = layout().row;
    check(row !== undefined, 'the first row of the orders grid in the layout');
    from = lines.length;
    const t = Date.now();
    await page.mouse.dblclick(row.x, row.y);
    const active = await after(from, 'WFNT-ACTIVE OrderDialog');
    measure(`order dialog: double click to dialog active ${Date.now() - t} ms`);
    await settle(900);
    await shot('10-order-dialog');
    const close = active.match(/close=(\d+),(\d+)/);
    check(close !== null, `the dialog's close button (${active})`);
    from = lines.length;
    await page.mouse.click(Number(close[1]), Number(close[2]));
    await after(from, 'WFNT-ACTIVE MainPage');
    check(true, 'the order dialog closed (ShowDialog returned)');
  }

  // ---- The search palette (Ctrl+K), a query, then Escape.
  {
    await settle(400);
    await page.keyboard.press('Control+k');
    await settle(500);
    await page.keyboard.type('chai', { delay: 40 });
    await settle(800);
    await shot('11-search');
    await page.keyboard.press('Escape');
    await settle(400);
  }

  // ---- The dark theme (the theme button of the top bar), the Overview and the Customers map in it, then light again.
  {
    let from = lines.length;
    await page.mouse.click(layout().theme.x, layout().theme.y);
    await after(from, 'WFNT-THEME northwind-dark');
    await settle(900);
    await shot('12-dark-orders');
    from = lines.length;
    await page.mouse.click(layout().Overview.x, layout().Overview.y);
    await after(from, 'WFNT-VIEW Overview');
    await settle(900);
    await shot('13-dark-overview');
    from = lines.length;
    await page.mouse.click(layout().Customers.x, layout().Customers.y);
    await after(from, 'WFNT-VIEW Customers');
    await settle(900);
    await shot('14-dark-customers');
    from = lines.length;
    await page.mouse.click(layout().theme.x, layout().theme.y);
    await after(from, 'WFNT-THEME northwind');
    check(true, 'switched to the dark theme and back');
  }

  // ---- The page resized: the maximized page follows, and the width chooses the Tablet, then the Phone profile.
  {
    for (const [w, h, name] of [[1000, 760, 'tablet'], [400, 820, 'phone']]) {
      const from = lines.length;
      await page.setViewportSize({ width: w, height: h });
      await after(from, 'WFNT-LAYOUT');
      await settle(1200);
      const width = await page.evaluate(() => Math.max(...Array.from(document.querySelectorAll('canvas')).map((c) => c.getBoundingClientRect().width)));
      check(Math.abs(width - w) <= 1, `page ${w}x${h}: the main page is ${width} CSS pixels wide`);
      await shot(`15-${name}`);
    }

    await page.setViewportSize(viewport);
    await settle(800);
  }
};
