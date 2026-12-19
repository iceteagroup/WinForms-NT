// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// The main form is the page (docs/WASM.md, "The main form is the page"), on samples/Gallery.Browser, whose main form
// is a sizable form in the normal state with a caption on the desktop. Checks, with CHECK lines:
// - it covers the viewport exactly with no caption (client size = viewport), follows a resize of the page, keeps its
//   own properties (FormBorderStyle Sizable) and reports WindowState Maximized; code cannot restore, minimize, hide or
//   move it (in window mode minimizing and hiding work);
// - the tab's title is the form's text, and its icon the form's icon (?icon);
// - a dialog (Help > About) is a window above the page; Alt+F4, a drag and a double click at the top do nothing;
// - closing by code (F6: Close, F7: Application.Exit) ends the application: a tab opened by a script
//   (window.open) is closed; a tab that the browser does not let a script close (one with history) shows the end page,
//   or goes to ?exiturl=; a tab with a single history entry is reported (Chromium closes it);
// - the user leaving the page raises FormClosing: ?guard cancels it and the browser asks (a beforeunload dialog);
// - ?window (BrowserMainFormMode.Window): the main form is a framed window, Alt+F4 closes it, the tab stays.
// Run with JSPI and without it (run.js --no-jspi). Screenshots in $WFNT_SHOTS (suffix -nojspi without JSPI).
const path = require('path');

module.exports = async (page, { lines, waitFor, shot }) => {
  const noJspi = process.argv.includes('--no-jspi');
  const out = (name) => path.join(process.env.WFNT_SHOTS ?? '.', `${name}${noJspi ? '-nojspi' : ''}.png`);
  const base = new URL(page.url());
  const url = (query = '') => `${base.origin}${base.pathname}${query}`;
  const plain = `${base.origin}${base.pathname}fonts/DejaVu-LICENSE.txt`; // a static page of the same server
  const context = page.context();
  const check = (ok, text) => {
    lines.push(`CHECK ${ok ? 'ok' : 'FAILED'} ${text}`);
    if (!ok) {
      throw new Error(text);
    }
  };

  // Console lines of another tab, with a wait for a marker.
  const watch = (p, name) => {
    const seen = [];
    const waiters = [];
    p.on('console', (m) => {
      const text = m.text();
      seen.push(text);
      lines.push(`[${name}] ${text}`);
      for (const w of waiters.slice()) {
        if (text.includes(w.marker)) {
          waiters.splice(waiters.indexOf(w), 1);
          w.resolve(text);
        }
      }
    });
    p.on('pageerror', (e) => lines.push(`PAGEERROR [${name}] ${e.message}`));
    return {
      seen,
      waitFor: (marker, ms = 60000) => seen.find((l) => l.includes(marker)) ? Promise.resolve() : new Promise((resolve, reject) => {
        waiters.push({ marker, resolve });
        setTimeout(() => reject(new Error(`[${name}] timeout waiting for ${marker}`)), ms);
      }),
    };
  };
  const closed = (p, ms) => new Promise((resolve) => {
    if (p.isClosed()) {
      resolve(true);
      return;
    }

    p.once('close', () => resolve(true));
    setTimeout(() => resolve(p.isClosed()), ms);
  });
  const last = (list, marker) => list.filter((l) => l.includes(marker)).pop() ?? '';
  const pageWindow = (p) => p.evaluate(() => {
    const windows = Array.from(document.querySelectorAll('[data-wfnt-window]')).filter((e) => e.style.display !== 'none');
    const rect = (e) => {
      const r = e.getBoundingClientRect();
      return { x: r.x, y: r.y, w: r.width, h: r.height, z: Number(e.style.zIndex), page: e.dataset.page === 'true', kind: e.dataset.kind };
    };
    return { viewport: { w: innerWidth, h: innerHeight }, windows: windows.map(rect), title: document.title, icon: document.querySelector('link[rel~="icon"]')?.getAttribute('href') ?? '' };
  });
  const isViewport = (s) => {
    const main = s.windows.find((w) => w.page);
    return !!main && main.x === 0 && main.y === 0 && main.w === s.viewport.w && main.h === s.viewport.h;
  };

  // ---- The page: the sizable, normal main form covers the viewport without a frame. ----
  let info = last(lines, 'WFNT-PAGE');
  check(/mode=Page bounds=0,0,1280x800 client=1280x800 state=Maximized visible=True border=Sizable controlBox=True/.test(info), `page mode at start: ${info}`);
  let state = await pageWindow(page);
  check(isViewport(state) && state.windows.length === 1, `the main form's element covers the viewport: ${JSON.stringify(state.windows)}`);
  check(state.title === 'WinForms-NT Gallery — Browser', `the tab's title is the form's text: "${state.title}"`);
  await shot(out('gallery-page'));

  // The page is resized: the form follows.
  await page.setViewportSize({ width: 1000, height: 640 });
  await waitFor('client=1000x640', 10000);
  state = await pageWindow(page);
  check(isViewport(state), `after a resize to 1000x640 the form covers the viewport: ${JSON.stringify(state.windows)}`);
  await page.waitForTimeout(300);
  await shot(out('gallery-page-resized'));
  await page.setViewportSize({ width: 1280, height: 800 });
  await waitFor('WFNT-PAGE mode=Page bounds=0,0,1280x800 client=1280x800 state=Maximized visible=True border=Sizable controlBox=True text=WinForms-NT Gallery — Browser\nX'.split('\n')[0], 10000);
  await page.waitForTimeout(300);

  // Code sets WindowState Normal then Minimized, hides the form, sets new bounds and a new text (F11): only the title
  // follows; the form stays visible.
  await page.mouse.click(640, 600);
  const before = lines.length;
  await page.keyboard.press('F11');
  await waitFor('text=Gallery (page)', 10000);
  info = lines.slice(before).filter((l) => l.includes('WFNT-PAGE')).pop();
  check(/bounds=0,0,1280x800 client=1280x800 state=Maximized visible=True border=Sizable/.test(info), `WindowState and Bounds set by code do not change the page: ${info}`);
  state = await pageWindow(page);
  check(isViewport(state) && state.title === 'Gallery (page)', `still shown on the viewport after Hide(), the title follows Form.Text: "${state.title}"`);

  // The form that code tried to hide and minimize still takes input: a click on a tile is reported in the status bar.
  await page.mouse.click(88, 202);
  await page.waitForTimeout(400);
  await shot(out('gallery-page-after-hide'));

  // A dialog is a window above the page (Help > About: a message box).
  await page.mouse.click(117, 13);
  await page.waitForTimeout(400);
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  await page.waitForTimeout(900);
  state = await pageWindow(page);
  const dialog = state.windows.find((w) => !w.page);
  const main = state.windows.find((w) => w.page);
  check(!!dialog && dialog.kind === 'owned' && dialog.w < 800 && dialog.h < 500 && dialog.x > 100 && dialog.y > 100 && dialog.z > main.z && isViewport(state),
    `a dialog is a window above the page: ${JSON.stringify(dialog)}`);
  await shot(out('gallery-page-dialog'));

  // Alt+F4 closes the dialog (a window), not the page.
  await page.keyboard.press('Alt+F4');
  await page.waitForTimeout(500);
  state = await pageWindow(page);
  check(state.windows.length === 1 && isViewport(state), 'Alt+F4 closed the dialog');
  await page.keyboard.press('Alt+F4');
  await page.waitForTimeout(500);
  state = await pageWindow(page);
  check(state.windows.length === 1 && isViewport(state) && !lines.some((l) => l.includes('WFNT-CLOSING')), 'Alt+F4 does not close the main form (no FormClosing)');

  // A drag and a double click at the top (where the caption would be) do not move or restore the page.
  await page.mouse.move(700, 8);
  await page.mouse.down();
  await page.mouse.move(760, 90, { steps: 5 });
  await page.mouse.up();
  await page.mouse.dblclick(700, 8);
  await page.waitForTimeout(400);
  state = await pageWindow(page);
  check(isViewport(state) && state.windows.length === 1, 'a drag and a double click at the top leave the page where it is');
  await page.keyboard.press('Escape');
  await page.keyboard.press('Escape');

  // ---- Leaving the page: FormClosing is raised; nothing cancels here, so the tab closes without a prompt. ----
  {
    const p = await context.newPage();
    const log = watch(p, 'leave');
    await p.goto(url());
    await log.waitFor('WFNT-READY');
    await p.mouse.click(640, 600);
    let dialogs = 0;
    p.on('dialog', (d) => {
      dialogs++;
      d.accept();
    });
    await p.close({ runBeforeUnload: true });
    const gone = await closed(p, 5000);
    check(gone && dialogs === 0 && log.seen.some((l) => l.includes('WFNT-CLOSING UserClosing cancel=False')),
      `leaving the page raised FormClosing (UserClosing), nothing canceled, no prompt: ${last(log.seen, 'WFNT-CLOSING')}`);
  }

  // ?guard: FormClosing cancels: the browser shows its prompt (a beforeunload dialog); staying leaves the page running.
  {
    const p = await context.newPage();
    const log = watch(p, 'guard');
    await p.goto(url('?guard'));
    await log.waitFor('WFNT-READY');
    await p.mouse.click(640, 600); // the browser prompts only after a user gesture on the page
    const asked = new Promise((resolve) => p.once('dialog', async (d) => {
      const type = d.type();
      await d.dismiss(); // stay
      resolve(type);
    }));
    await p.close({ runBeforeUnload: true });
    const type = await Promise.race([asked, new Promise((resolve) => setTimeout(() => resolve('none'), 8000))]);
    await p.waitForTimeout(500);
    check(type === 'beforeunload' && !p.isClosed() && log.seen.some((l) => l.includes('WFNT-CLOSING UserClosing cancel=True')),
      `FormClosing canceled: the browser asked (${type}), the tab stays open: ${last(log.seen, 'WFNT-CLOSING')}`);
    const s = await pageWindow(p);
    check(isViewport(s), 'the application still runs after staying');

    // By code the form closes whatever the guard says for the user: this tab has one history entry.
    await p.keyboard.press('F6');
    await log.waitFor('WFNT-EXITED');
    const gone = await closed(p, 3000);
    lines.push(`NOTE a directly opened tab with a single history entry after Close(): ${gone ? 'closed by window.close()' : 'still open (the end page is shown)'}`);
    if (!gone) {
      await p.close();
    }
  }

  // ---- Closing by code in a tab opened by a script: the tab closes. ----
  {
    const opener = await context.newPage();
    await opener.goto(plain);
    const [p] = await Promise.all([context.waitForEvent('page'), opener.evaluate((u) => { window.open(u); }, url())]);
    const log = watch(p, 'opened');
    await log.waitFor('WFNT-READY');
    await p.setViewportSize({ width: 1280, height: 800 });
    await p.mouse.click(640, 600);
    await p.keyboard.press('F6');
    const gone = await closed(p, 8000);
    check(gone && log.seen.some((l) => l.includes('WFNT-CLOSED UserClosing')) && log.seen.some((l) => l.includes('WFNT-EXITED')),
      `Close() in a tab opened with window.open: FormClosed, the application exited, the tab closed (${gone})`);
    await opener.close();
  }

  // ---- A tab with history: the browser refuses window.close(); the end page replaces the application. ----
  {
    const p = await context.newPage();
    const log = watch(p, 'ended');
    await p.goto(plain);
    await p.goto(url());
    await log.waitFor('WFNT-READY');
    await p.mouse.click(640, 600);
    await p.keyboard.press('F6');
    await log.waitFor('WFNT-ENDED', 10000);
    const gone = await closed(p, 800);
    const s = await p.evaluate(() => ({
      text: document.getElementById('winforms-nt-ended')?.textContent ?? null,
      canvases: document.querySelectorAll('canvas').length,
      windows: document.querySelectorAll('[data-wfnt-window]').length,
      history: history.length,
    }));
    check(!gone && s.text === 'The application has ended. You can close this tab.' && s.canvases === 0 && s.windows === 0,
      `a tab with history (${s.history} entries) stays open and shows the end page: ${JSON.stringify(s)}`);
    await p.screenshot({ path: out('gallery-page-ended') });
    await p.close();
  }

  // ExitUrl: the page goes there instead; Application.Exit (F7) ends the application as Close does.
  {
    const p = await context.newPage();
    const log = watch(p, 'exiturl');
    await p.goto(plain);
    await p.goto(url('?exiturl=fonts/DejaVu-LICENSE.txt&exitmessage=Bye'));
    await log.waitFor('WFNT-READY');
    await p.mouse.click(640, 600);
    await p.keyboard.press('F7');
    await p.waitForURL(/DejaVu-LICENSE\.txt$/, { timeout: 10000 });
    check(log.seen.some((l) => l.includes('WFNT-CLOSING ApplicationExitCall')) && log.seen.some((l) => l.includes('WFNT-EXITED')),
      `Application.Exit with ExitUrl: the page went to ${p.url()}`);
    await p.close();
  }

  // ExitMessage, and the icon of the form as the icon of the tab.
  {
    const p = await context.newPage();
    const log = watch(p, 'message');
    await p.goto(plain);
    await p.goto(url('?icon&exitmessage=Signed%20out.'));
    await log.waitFor('WFNT-READY');
    const s = await pageWindow(p);
    check(s.icon.startsWith('data:image/png;base64,'), `the form's icon is the tab's icon (${s.icon.slice(0, 30)}..., ${s.icon.length} characters)`);
    await p.mouse.click(640, 600);
    await p.keyboard.press('F6');
    await log.waitFor('WFNT-ENDED', 10000);
    const text = await p.evaluate(() => document.getElementById('winforms-nt-ended')?.textContent);
    check(text === 'Signed out.', `ExitMessage is the text of the end page: "${text}"`);
    await p.close();
  }

  // ---- The opt-out: ?window sets BrowserMainFormMode.Window. ----
  {
    const p = await context.newPage();
    const log = watch(p, 'window');
    await p.goto(plain);
    await p.goto(url('?window'));
    await log.waitFor('WFNT-READY');
    const line = last(log.seen, 'WFNT-PAGE');
    let s = await pageWindow(p);
    const w = s.windows[0];
    check(/mode=Window bounds=\d+,\d+,976x519 client=960x480 state=Normal visible=True border=Sizable/.test(line) && !w.page && w.w === 976 && w.x > 100 && w.y > 100,
      `window mode: a framed window on the page: ${line}`);
    await p.screenshot({ path: out('gallery-window') });

    // Its caption moves it.
    await p.mouse.move(w.x + 300, w.y + 16);
    await p.mouse.down();
    await p.mouse.move(w.x + 360, w.y + 66, { steps: 5 });
    await p.mouse.up();
    await p.waitForTimeout(300);
    s = await pageWindow(p);
    check(s.windows[0].x === w.x + 60 && s.windows[0].y === w.y + 50, `the caption moves the window: ${w.x},${w.y} -> ${s.windows[0].x},${s.windows[0].y}`);

    // Minimizing and hiding work in window mode (F11; the sample shows the form again after a second).
    await p.mouse.click(s.windows[0].x + 300, s.windows[0].y + 300);
    await p.keyboard.press('F11');
    await log.waitFor('visible=False', 10000);
    s = await pageWindow(p);
    check(s.windows.length === 0 && /state=Minimized visible=False/.test(last(log.seen, 'visible=False')), `window mode: minimized and hidden by code: ${last(log.seen, 'visible=False')}`);
    await log.waitFor('state=Normal visible=True border=Sizable controlBox=True text=Gallery (page)', 10000);
    await p.waitForTimeout(300);
    s = await pageWindow(p);
    check(s.windows.length === 1, 'window mode: shown again');

    // Alt+F4 closes it, the application ends, and the tab is left alone (no end page).
    await p.mouse.click(s.windows[0].x + 250, s.windows[0].y + 150);
    await p.keyboard.press('Alt+F4');
    await log.waitFor('WFNT-EXITED', 10000);
    const gone = await closed(p, 1000);
    const ended = gone ? null : await p.evaluate(() => !!document.getElementById('winforms-nt-ended'));
    check(!gone && ended === false && log.seen.some((l) => l.includes('WFNT-CLOSING UserClosing cancel=False')),
      'window mode: Alt+F4 closes the main form, the application ends, the tab stays as it is');
    await p.close();
  }
};
