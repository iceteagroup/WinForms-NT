// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// Scrolling with a finger and the wheel, scroll chaining, and dialogs kept in the page (docs/WASM.md, "Touch and
// scrolling", "Dialogs and other windows"), on samples/Gallery.Browser ?scrolltest (ScrollTest.cs): an AutoScroll panel
// (the page's content) with a list box, a multiline text box, a grid, a nested panel, a horizontal strip, a tree, a list
// view, a checked list, a rich text box and a list too short to scroll. The page prints the scroll positions
// (WFNT-SCROLLS) and the open forms (WFNT-FORMS). Checks, with CHECK lines:
// - on a phone (run.js --device "Pixel 7": touch, coarse pointer, overlay scroll bars): a pan between the controls
//   scrolls the page; a pan on the list scrolls it by about the distance (whole items), not the page; pans on the list,
//   the text box, the grid, the nested panel, the tree, the list view, the checked list and the rich text box scroll
//   them and, once they are at their end, the page (the page moves only when the control is at its end); a fling on
//   the text box carries on into the page; a vertical pan on the horizontal strip and on the short list scrolls the
//   page, a horizontal one scrolls the strip;
// - on a desktop viewport (no device): the wheel on the list, the text box and the grid scrolls them and then the page;
//   a horizontal wheel scrolls the strip, a vertical one over it the page;
// - both: a custom dialog larger than the page (900x700, CenterParent), a message box, a task dialog and an owned form
//   open centered inside the page with their caption (the message box and task dialog of a phone are cards over the
//   whole page, by design), are fitted again after a rotation (the viewport's width and height swapped) and grow back
//   when it is rotated back.
// Run with JSPI and without it (run.js --no-jspi). Screenshots in $WFNT_SHOTS.
const path = require('path');

module.exports = async (page, { lines }) => {
  const noJspi = process.argv.includes('--no-jspi');
  const phone = page.viewportSize().width < 600;
  const tag = `${phone ? 'phone' : 'desktop'}${noJspi ? '-nojspi' : ''}`;
  const out = (name) => path.join(process.env.WFNT_SHOTS ?? '.', `scroll-${tag}-${name}.png`);
  const base = new URL(page.url());
  const url = (query) => `${base.origin}${base.pathname}?scrolltest${query}`;
  const failures = [];
  const check = (ok, text) => {
    lines.push(`CHECK ${ok ? 'ok' : 'FAILED'} ${text}`);
    if (!ok) {
      failures.push(text);
    }
  };

  const settle = (ms) => page.waitForTimeout(ms);
  let from = 0;
  const after = (prefix) => lines.slice(from).filter((l) => l.startsWith(prefix));
  const waitLine = async (prefix, test = () => true, ms = 30000) => {
    for (let t = 0; t < ms; t += 50) {
      const found = after(prefix).reverse().find(test);
      if (found) {
        return found;
      }

      await settle(50);
    }

    throw new Error(`timeout waiting for ${prefix}`);
  };

  // A fresh page: the scroll positions at 0, the rectangles of the scrollers (page pixels, the page at the top).
  let rects = {};
  const load = async (query = '') => {
    from = lines.length;
    await page.goto(url(query));
    await waitLine('WFNT-READY', () => true, 120000);
    await waitLine('WFNT-SCROLLS');
    rects = {};
    for (const l of after('WFNT-RECT')) {
      const m = /WFNT-RECT (\S+) (-?\d+),(-?\d+),(\d+),(\d+)/.exec(l);
      rects[m[1]] = { x: +m[2], y: +m[3], w: +m[4], h: +m[5] };
    }

    await settle(300);
  };
  const scrolls = () => {
    const l = after('WFNT-SCROLLS').pop() ?? '';
    return Object.fromEntries([...l.matchAll(/(\w+)=(-?\d+)/g)].map((m) => [m[1], +m[2]]));
  };
  // Where a scroller is now (the page scrolled by outer).
  const at = (name) => {
    const r = rects[name];
    const outer = scrolls().outer ?? 0;
    return { x: r.x, y: r.y - outer, w: r.w, h: r.h, cx: r.x + r.w / 2, cy: r.y - outer + r.h / 2 };
  };

  // A finger (CDP touch events, as Chromium's emulation of a phone delivers them).
  const cdp = phone ? await page.context().newCDPSession(page) : null;
  const touch = (type, x, y) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints: type === 'touchEnd' ? [] : [{ x, y, id: 1 }] });
  // A pan by (dx, dy) in steps; hold: the finger stops before it lifts (no fling).
  const pan = async (x, y, dx, dy, { steps = 10, ms = 16, hold = true } = {}) => {
    await touch('touchStart', x, y);
    for (let i = 1; i <= steps; i++) {
      await settle(ms);
      await touch('touchMove', x + (dx * i) / steps, y + (dy * i) / steps);
    }

    if (hold) {
      await settle(150);
      await touch('touchMove', x + dx, y + dy);
      await settle(50);
    }

    await touch('touchEnd');
    await settle(hold ? 300 : 1500);
  };
  const wheel = async (x, y, dx, dy) => {
    await page.mouse.move(x, y);
    await page.mouse.wheel(dx, dy);
    await settle(250);
  };

  // Moves the control `name` towards its end with `step` (a pan or a wheel turn) until the page has moved, and checks
  // that the page moved only once the control was at its end.
  const chain = async (name, kind, step, max = 30) => {
    const history = [];
    let previous = scrolls();
    for (let i = 0; i < max; i++) {
      const r = at(name);
      if (r.y + 10 > page.viewportSize().height || r.y + r.h < 10) {
        break;
      }

      await step(r);
      const now = scrolls();
      history.push({ inner: now[name], outer: now.outer, pageMoved: now.outer > previous.outer, innerMoved: now[name] !== previous[name] });
      previous = now;
      if (now.outer > 0 && history.length > 1 && !history[history.length - 1].innerMoved) {
        break;
      }
    }

    const final = previous[name];
    const firstInner = history.length > 0 && history[0].innerMoved;
    const early = history.filter((h) => h.pageMoved && h.inner !== final);
    check(firstInner, `${kind} on ${name}: the ${name} scrolled first (${history.map((h) => `${h.inner}/${h.outer}`).join(' ')})`);
    check(previous.outer > 0 && early.length === 0, `${kind} on ${name}: the page scrolled once the ${name} was at its end (${final}), not before (page at ${previous.outer})`);
  };

  if (phone) {
    // ---- A finger on a phone.
    await load();
    let s = scrolls();
    await pan(phone ? 370 : 1200, 300, 0, -200);
    let n = scrolls();
    check(n.outer >= 170 && n.outer <= 230 && n.list === 0, `a 200 px pan between the controls scrolled the page by ${n.outer} px`);
    await pan(370, 200, 0, 400);
    check(scrolls().outer === 0, `a pan down brought the page back to the top (${scrolls().outer})`);
    await page.screenshot({ path: out('start') });

    s = scrolls();
    const list = at('list');
    await pan(list.cx, list.y + list.h - 20, 0, -100);
    n = scrolls();
    check(n.list >= 4 && n.list <= 8 && n.outer === 0, `a 100 px pan on the list scrolled it by ${n.list} items (about 100 px of items), the page stayed (${n.outer})`);

    for (const name of ['list', 'text', 'grid']) {
      await load();
      await chain(name, 'pan', (r) => pan(r.cx, Math.min(r.y + r.h - 15, page.viewportSize().height - 20), 0, -140));
    }

    await page.screenshot({ path: out('chained-grid') });

    // A fling on the text box: past its end, the page goes on moving.
    await load();
    let chainedFling = false;
    for (let i = 0; i < 6 && !chainedFling; i++) {
      const r = at('text');
      const before = scrolls();
      await pan(r.cx, r.y + r.h - 10, 0, -130, { steps: 5, ms: 12, hold: false });
      const now = scrolls();
      lines.push(`FLING text ${before.text}/${before.outer} -> ${now.text}/${now.outer}`);
      chainedFling = now.outer > before.outer && now.text > before.text;
      if (now.outer > before.outer && !chainedFling && now.text === before.text) {
        // At its end already: the fling went to the page.
        chainedFling = true;
      }
    }

    check(chainedFling, 'a fling on the text box carried on into the page past its end');
    await page.screenshot({ path: out('fling') });

    // A horizontal strip: a vertical pan scrolls the page, a horizontal one the strip.
    await load();
    await pan(370, 300, 0, -450);
    s = scrolls();
    let h = at('hstrip');
    await pan(h.cx, h.cy, 0, -120);
    n = scrolls();
    check(n.hstrip === 0 && n.outer > s.outer + 80, `a vertical pan on the horizontal strip scrolled the page (${s.outer} -> ${n.outer}), not the strip (${n.hstrip})`);
    h = at('hstrip');
    s = n;
    await pan(h.cx + 80, h.cy, -150, 0);
    n = scrolls();
    check(n.hstrip >= 100 && n.outer === s.outer, `a horizontal pan on the strip scrolled it (${n.hstrip}), not the page`);

    for (const name of ['inner', 'tree', 'view', 'checks', 'rich']) {
      await load();
      // The page scrolled so that the control is in view.
      while (at(name).y + at(name).h > page.viewportSize().height - 40) {
        const before = scrolls().outer;
        await pan(370, 500, 0, -250);
        if (scrolls().outer === before) {
          break;
        }
      }

      const r0 = scrolls();
      await chain(name, 'pan', (r) => pan(r.cx, Math.max(r.y + 20, Math.min(r.y + r.h - 15, page.viewportSize().height - 20)), 0, -120), 40);
      lines.push(`(${name} from page ${r0.outer})`);
    }

    // The short list cannot scroll: the page does.
    await load();
    while (at('short').y + at('short').h > page.viewportSize().height - 150) {
      const before = scrolls().outer;
      await pan(370, 500, 0, -250);
      if (scrolls().outer === before) {
        break;
      }
    }

    s = scrolls();
    const short = at('short');
    await pan(short.cx, short.cy, 0, 120);
    n = scrolls();
    check(n.outer < s.outer - 60, `a pan on the list too short to scroll scrolled the page (${s.outer} -> ${n.outer})`);
    await page.screenshot({ path: out('short') });
  } else {
    // ---- The wheel on a desktop viewport.
    for (const name of ['list', 'text', 'grid']) {
      await load();
      await chain(name, 'wheel', (r) => wheel(r.cx, r.cy, 0, 100), 40);
    }

    await load();
    // The page scrolled by the wheel between the controls, so that the strip is in view.
    await wheel(1000, 400, 0, 300);
    const s = scrolls();
    check(s.outer >= 250, `the wheel between the controls scrolled the page (${s.outer})`);
    let h = at('hstrip');
    await wheel(h.cx, h.cy, 150, 0);
    let n = scrolls();
    check(n.hstrip > 0 && n.outer === s.outer, `a horizontal wheel on the strip scrolled it (${n.hstrip}), not the page`);
    h = at('hstrip');
    await wheel(h.cx, h.cy, 0, 100);
    const m = scrolls();
    check(m.outer > n.outer && m.hstrip === n.hstrip, `a vertical wheel on the strip scrolled the page (${n.outer} -> ${m.outer}), not the strip (${m.hstrip})`);
    await page.screenshot({ path: out('wheel') });
  }

  // ---- Dialogs: centered inside the page, with their caption, fitted again after a rotation.
  const parseForms = (l) => {
    const pageSize = /page=(\d+)x(\d+)/.exec(l);
    const forms = [...l.matchAll(/(\w+):(\w*) bounds=(-?\d+),(-?\d+),(\d+)x(\d+) client=(-?\d+),(-?\d+),(\d+)x(\d+)/g)].map((f) => ({
      type: f[1], name: f[2], x: +f[3], y: +f[4], w: +f[5], h: +f[6], cx: +f[7], cy: +f[8], cw: +f[9], ch: +f[10],
    }));
    return { W: +pageSize[1], H: +pageSize[2], forms };
  };
  const checkDialog = (label, kind, state) => {
    const f = state.forms[0];
    if (!f) {
      check(false, `${label}: the ${kind} dialog is shown`);
      return null;
    }

    const inside = f.x >= 0 && f.y >= 0 && f.x + f.w <= state.W && f.y + f.h <= state.H;
    const centered = Math.abs(f.x + f.w / 2 - state.W / 2) <= 2 && Math.abs(f.y + f.h / 2 - state.H / 2) <= 2;
    const card = f.cy === f.y && f.w === state.W && f.h === state.H && (kind === 'message' || kind === 'task');
    const caption = f.cy - f.y >= 20 || card;
    check(inside && centered && caption, `${label}: the ${kind} dialog ${f.x},${f.y} ${f.w}x${f.h} (client at ${f.cx},${f.cy}) is inside the ${state.W}x${state.H} page, centered, ${card ? 'a card over the page' : 'with its caption'}`);
    return f;
  };

  for (const kind of ['custom', 'message', 'task', 'owned']) {
    const size = page.viewportSize();
    await load(`&dialog=${kind}`);
    const opened = parseForms(await waitLine('WFNT-FORMS', (l) => /bounds=/.test(l)));
    await settle(300);
    await page.screenshot({ path: out(`dialog-${kind}`) });
    const first = checkDialog('opened', kind, opened);
    from = lines.length;
    await page.setViewportSize({ width: size.height, height: size.width });
    const rotated = parseForms(await waitLine('WFNT-FORMS', (l) => l.includes(`page=${size.height}x${size.width}`) && /bounds=/.test(l)));
    await settle(500);
    await page.screenshot({ path: out(`dialog-${kind}-rotated`) });
    checkDialog('rotated', kind, rotated);
    from = lines.length;
    await page.setViewportSize(size);
    const back = parseForms(await waitLine('WFNT-FORMS', (l) => l.includes(`page=${size.width}x${size.height}`) && /bounds=/.test(l)));
    const f = checkDialog('rotated back', kind, back);
    if (first && f) {
      check(f.w === first.w && f.h === first.h, `rotated back: the ${kind} dialog has its first size again (${f.w}x${f.h}, was ${first.w}x${first.h})`);
    }
  }

  if (failures.length > 0) {
    throw new Error(`${failures.length} check(s) failed: ${failures.join('; ')}`);
  }
};
