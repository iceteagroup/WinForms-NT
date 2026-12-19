// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// OxyPlot's example browser (samples/OxyPlot.Browser, OxyPlot's code compiled unchanged from its submodule): opened
// with ?layout (WFNT-NODES lines: the page coordinates of the visible tree nodes). Selects examples in the tree as a
// user does: scrolls the tree with the wheel until the category shows, clicks it, expands it with the Right key, clicks
// the example and waits for its plot to be painted (WFNT-PLOT), then saves a screenshot. Fails on an unhandled
// exception of the application or a page error. Run with JSPI and without it (run.js --no-jspi) and on a phone
// (run.js --device "Pixel 7": taps instead of clicks). Screenshots in $WFNT_SHOTS: oxyplot-<n>-<name>[-nojspi|-phone].png.
const path = require('path');

// In the tree's order (categories sorted by name).
const EXAMPLES = [
  ['BarSeries', 'With labels', 'bar'],
  ['ContourSeries', 'Peaks', 'contour'],
  ['DateTimeAxis', 'DateTime axis', 'datetime'],
  ['HeatMapSeries', 'Peaks', 'heatmap'],
  ['LineSeries', 'Two LineSeries', 'line'],
  ['PieSeries', 'PieSeries', 'pie'],
];

module.exports = async (page, { lines, waitFor }) => {
  const noJspi = process.argv.includes('--no-jspi');
  const phone = process.argv.includes('--device');
  const suffix = noJspi ? '-nojspi' : phone ? '-phone' : '';
  const out = (name) => path.join(process.env.WFNT_SHOTS ?? '.', `oxyplot-${name}${suffix}.png`);
  const check = (ok, text) => {
    lines.push(`CHECK ${ok ? 'ok' : 'FAILED'} ${text}`);
    if (!ok) {
      throw new Error(text);
    }
  };
  const errors = () => lines.filter((l) => l.startsWith('PAGEERROR') || l.includes('unhandled exception'));
  const nodes = () => {
    const line = lines.filter((l) => l.startsWith('WFNT-NODES ')).pop();
    return line ? JSON.parse(line.slice('WFNT-NODES '.length)) : {};
  };
  const press = async (x, y) => {
    if (phone) {
      await page.touchscreen.tap(x, y);
    } else {
      await page.mouse.click(x, y);
    }
  };
  // A finger on a phone (CDP touch events, as Chromium's emulation of a phone delivers them): a pan that stops before
  // it lifts (no fling).
  const cdp = phone ? await page.context().newCDPSession(page) : null;
  const touch = (type, x, y) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints: type === 'touchEnd' ? [] : [{ x, y, id: 1 }] });
  const pan = async (x, y, dy) => {
    await touch('touchStart', x, y);
    for (let i = 1; i <= 10; i++) {
      await page.waitForTimeout(16);
      await touch('touchMove', x, y + (dy * i) / 10);
    }

    await page.waitForTimeout(150);
    await touch('touchMove', x, y + dy);
    await page.waitForTimeout(50);
    await touch('touchEnd');
    await page.waitForTimeout(300);
  };
  // The coordinates of a node, scrolling the tree towards its end until it shows (the examples are visited in the
  // tree's order): the wheel on a desktop viewport (from the top), a finger on a phone.
  const reveal = async (key) => {
    let shown = Object.values(nodes());
    check(shown.length > 0, 'the tree reports its nodes (WFNT-NODES)');
    if (!phone) {
      await page.mouse.move(shown[0][0], shown[0][1]);
      for (let i = 0; i < 12 && !(key in nodes()); i++) {
        await page.mouse.wheel(0, -2000);
        await page.waitForTimeout(150);
      }
    }

    for (let i = 0; i < 80 && !(key in nodes()); i++) {
      if (phone) {
        shown = Object.values(nodes());
        const top = Math.min(...shown.map((p) => p[1]));
        const bottom = Math.max(...shown.map((p) => p[1]));
        await pan(shown[0][0] + 40, bottom - 5, -Math.max(40, (bottom - top) * 0.7));
      } else {
        await page.mouse.wheel(0, 120);
        await page.waitForTimeout(150);
      }
    }

    // Smooth scrolling may still move the tree: wait until the positions stay the same.
    for (let i = 0, last = ''; i < 20; i++) {
      const now = JSON.stringify(nodes());
      if (now === last) {
        break;
      }

      last = now;
      await page.waitForTimeout(250);
    }

    const at = nodes()[key];
    check(!!at, `${key} visible in the tree`);
    return at;
  };

  await waitFor('WFNT-PLOT');
  check(errors().length === 0, 'no error at startup');
  let n = 0;
  for (const [category, title, name] of EXAMPLES) {
    const key = `${category}/${title}`;
    if (!(key in nodes())) {
      // Select the category (WFNT-SELECT), then expand it with the Right key.
      let selected = false;
      for (let attempt = 0; attempt < 3 && !selected; attempt++) {
        const [cx, cy] = await reveal(category);
        const mark = lines.length;
        await press(cx, cy);
        for (let i = 0; i < 20 && !selected; i++) {
          await page.waitForTimeout(100);
          selected = lines.slice(mark).some((l) => l === `WFNT-SELECT ${category}`);
        }
      }

      check(selected, `${category} selected`);
      await page.keyboard.press('ArrowRight');
      await page.waitForTimeout(300);
    }

    const [x, y] = await reveal(key);
    const before = lines.length;
    await press(x, y);
    const deadline = Date.now() + 60000;
    while (!lines.slice(before).some((l) => l.startsWith(`WFNT-PLOT ${key} `)) && Date.now() < deadline) {
      await page.waitForTimeout(100);
    }

    check(lines.slice(before).some((l) => l.startsWith(`WFNT-PLOT ${key} `)), `${key} selected and plotted`);
    await page.waitForTimeout(300);
    await page.screenshot({ path: out(`${++n}-${name}`) });
    check(errors().length === 0, `no error after ${key}`);
  }
};
