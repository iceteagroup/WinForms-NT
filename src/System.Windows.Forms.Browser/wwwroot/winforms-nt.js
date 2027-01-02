// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// The browser side of the WinForms-NT browser backend (System.Windows.Forms.Browser, docs/WASM.md).
//
// - Windows: every top-level surface (form, menu, tooltip) is a <canvas> absolutely positioned in a desktop <div> that
//   fills the page; the browser composes them (z-order, moves and opacity cost no repaint).
// - Pixels: BrowserWindow.Present converts the dirty rectangle of the back buffer, in bands of at most 1 MB, into an
//   RGBA buffer in WebAssembly memory that all windows share; present() wraps it in an ImageData (no copy) and
//   putImageData copies it to the canvas. No window keeps a copy of its pixels besides its back buffer and canvas.
// - Input: DOM events are queued here as numbers and read by BrowserPlatform.ProcessEvents (takeEvents); nothing calls
//   into .NET from an event handler.
// - The loop: the WinForms message loop runs inside one call made through WebAssembly.promising; when it has nothing
//   to do it calls the import wrapped with WebAssembly.Suspending (wfnt_browser.c), which returns a promise resolved by
//   the next event, a wakeup or the timeout. The WebAssembly stack is suspended meanwhile and the browser stays live.

const EV = {
  MOVE: 1, DOWN: 2, UP: 3, WHEEL: 4, LEAVE: 5, KEYDOWN: 6, KEYUP: 7, TEXT: 8, COMPOSITION: 9, FRAME: 10,
  RESIZE: 11, SCALE: 12, CLIPBOARD: 13, PAGEFOCUS: 14, FILES: 15, COLORSCHEME: 16, DESKTOPDOWN: 17, CLOSE: 18, WEBVIEW: 19, FILESPICKED: 20, MEDIA: 21,
  FINGER: 26, TEXTEDIT: 27, TEXTSELECT: 28, TEXTSCROLL: 29, A11Y: 30,
};
const SLOT = 8;

const state = {
  runtime: null,
  heap: null,          // () => Uint8Array over the WebAssembly memory
  table: null,         // the indirect function table (function pointers of [UnmanagedCallersOnly] methods)
  events: [],
  texts: [],
  files: [],
  wake: null,          // resolves the pending wait
  wakePending: false,
  waitTimer: 0,
  inLoop: false,
  suspended: false,
  editing: false,      // a text editor has the focus (setTextInput)
  keyboard: false,     // the on-screen keyboard was opened for it (showKeyboard)
  keyboardMode: '',    // the inputmode it was opened with
  keyboardArmed: false, // a text editor is under the finger that is down (armKeyboard)
  keyboardPending: false, // an editor took the focus while the finger was down: open the keyboard when it lifts
  inputMode: 'text',   // the inputmode of the focused editor's keyboard (setTextInputOptions)
  tap: null,           // the finger that is down: { x, y, time }
  lastPointerType: '',
  pump: null,          // without JSPI: the entry point that runs one pass of the WinForms loop
  eventDriven: false,  // without JSPI, once Main has returned: events, wakeups and timers call the pump
  pumpScheduled: false,
  pumpTimer: 0,
  pumping: false,
  pumpChannel: null,
  queryUnload: null,   // asks the application whether the page may be left (BrowserApplication.QueryUnload)
  ended: false,        // the application has ended (endApplication): no more events
  favicon: undefined,  // the page's own icon, before the main form's replaced it
  windows: new Map(),
  desktop: null,
  input: null,
  focusWindow: 0,
  capture: 0,
  frameRequested: false,
  heldPaste: null,
  lastDown: { time: 0, x: 0, y: 0, button: -1, clicks: 0, id: 0 },
  modifiers: { shift: false, ctrl: false, alt: false, meta: false },
  buttons: 0,
  cursor: { x: 0, y: 0 },
  composing: false,
  clipboardText: null,
  stats: { presents: 0, presentPixels: 0, presentMs: 0, waits: 0 },
};

globalThis.__wfntState = state;

// ---------------------------------------------------------------------------------------------------------------------
// JavaScript Promise Integration
// ---------------------------------------------------------------------------------------------------------------------

/**
 * Whether the browser supports JSPI (WebAssembly.Suspending and WebAssembly.promising). globalThis.__wfntNoJspi = true
 * (set before installHooks; the samples set it for ?nojspi) makes the backend behave as in a browser without it.
 */
export function jspiSupported() {
  return !globalThis.__wfntNoJspi && typeof WebAssembly.Suspending === 'function' && typeof WebAssembly.promising === 'function';
}

/**
 * Installs the hooks on WebAssembly.instantiate(Streaming) that wrap the marked import (wfnt_js_wait) with
 * WebAssembly.Suspending and keep the instance (its function table). Call before dotnet.create().
 */
export function installHooks() {
  if (globalThis.__wfntHooked) {
    return;
  }

  globalThis.__wfntHooked = true;
  const wrapImports = (imports) => {
    if (!imports || !jspiSupported()) {
      return imports;
    }

    for (const module of Object.values(imports)) {
      if (!module || typeof module !== 'object') {
        continue;
      }

      for (const [name, value] of Object.entries(module)) {
        if (typeof value === 'function' && value.__wfntSuspending) {
          module[name] = new WebAssembly.Suspending(value);
          state.jspiImport = name;
        }
      }
    }

    return imports;
  };
  const keep = (result) => {
    const instance = result.instance ?? result;
    if (instance && instance.exports) {
      for (const value of Object.values(instance.exports)) {
        if (value instanceof WebAssembly.Table) {
          state.table = value;
        }
      }
    }

    return result;
  };
  const instantiate = WebAssembly.instantiate;
  WebAssembly.instantiate = (source, imports) => instantiate.call(WebAssembly, source, wrapImports(imports)).then(keep);
  const streaming = WebAssembly.instantiateStreaming;
  if (streaming) {
    WebAssembly.instantiateStreaming = (source, imports) => streaming.call(WebAssembly, source, wrapImports(imports)).then(keep);
  }
}

// The import behind wfnt_wait: a promise (suspends the stack) inside the loop, 0 elsewhere (no suspension possible).
globalThis.__wfntWait = (milliseconds) => {
  // -2: yield to the browser (a DoEvents loop that runs long): timers, network, iframes and rendering get a turn.
  if (milliseconds === -2) {
    if (!state.inLoop || state.suspended || !state.jspiImport) {
      return 0;
    }

    state.suspended = true;
    return new Promise((resolve) => setTimeout(() => {
      state.suspended = false;
      resolve(0);
    }, 0));
  }

  if (state.events.length > 0 || state.wakePending) {
    state.wakePending = false;
    return 1;
  }

  if (!state.inLoop || state.suspended || !state.jspiImport) {
    return 0;
  }

  state.stats.waits++;
  state.suspended = true;
  return new Promise((resolve) => {
    const done = (value) => {
      if (state.waitTimer) {
        clearTimeout(state.waitTimer);
        state.waitTimer = 0;
      }

      state.wake = null;
      state.suspended = false;
      resolve(value);
    };
    state.wake = () => done(1);
    if (milliseconds >= 0) {
      state.waitTimer = setTimeout(() => done(0), milliseconds);
    }
  });
};

function wake() {
  if (state.wake) {
    state.wake();
  } else {
    state.wakePending = true;
    if (state.eventDriven) {
      schedulePump(0);
    }
  }
}

// Without JSPI the WinForms loop cannot wait inside WebAssembly: the browser's event loop drives it. Every event,
// wakeup and due timer runs one pass of the dispatcher (the pump entry point, BrowserApplication.Pump), which
// returns when the next pass is needed: 0 at once (work is pending), n > 0 in n milliseconds (a timer), -1 on the
// next event only. Passes are queued through a MessageChannel (no 4 ms clamp of nested timeouts), so the browser
// renders and handles input between them.
function schedulePump(milliseconds) {
  if (milliseconds > 0) {
    if (state.pumpTimer) {
      clearTimeout(state.pumpTimer);
    }

    state.pumpTimer = setTimeout(() => {
      state.pumpTimer = 0;
      schedulePump(0);
    }, milliseconds);
    return;
  }

  if (state.pumpScheduled) {
    return;
  }

  state.pumpScheduled = true;
  if (!state.pumpChannel) {
    state.pumpChannel = new MessageChannel();
    state.pumpChannel.port1.onmessage = runPump;
  }

  state.pumpChannel.port2.postMessage(0);
}

function runPump() {
  state.pumpScheduled = false;
  if (state.pumping || !state.pump) {
    return;
  }

  let next = -1;
  state.pumping = true;
  try {
    next = state.pump();
  } catch (e) {
    console.error('WinForms-NT loop failed', e);
  } finally {
    state.pumping = false;
  }

  if (next >= 0) {
    schedulePump(next);
  }
}

/** Makes a pending or the next wait return. */
export function wakeup() {
  wake();
}

/**
 * Runs the WinForms loop: calls the [UnmanagedCallersOnly] entry point (a function pointer, i.e. an index in the
 * function table) through WebAssembly.promising, so that it can suspend. Returns once the loop has ended.
 */
export function startLoop(entry, pumpEntry, queryUnloadEntry) {
  if (queryUnloadEntry) {
    state.queryUnload = state.table.get(queryUnloadEntry);
  }

  const fn = state.table.get(entry);
  const blocking = jspiSupported() && state.jspiImport;
  const run = blocking ? WebAssembly.promising(fn) : fn;
  setTimeout(async () => {
    state.inLoop = true;
    try {
      await run();
    } catch (e) {
      console.error('WinForms-NT loop failed', e);
    } finally {
      state.inLoop = false;
    }

    if (!blocking && pumpEntry) {
      // Without JSPI Main has returned (await Application.RunAsync leaves the application running): from here the
      // events of the page drive the loop.
      state.pump = state.table.get(pumpEntry);
      state.eventDriven = true;
      schedulePump(0);
    }
  }, 0);
}

/**
 * Shows the text of a failure that ends the application on the page (and in the console): an application written
 * with blocking calls started in a browser without JSPI would otherwise leave an empty page.
 */
export function fatal(text) {
  console.error(text);
  const box = document.createElement('pre');
  box.className = 'wfnt-fatal';
  box.textContent = text;
  box.style.cssText = 'position:absolute;left:16px;top:16px;right:16px;margin:0;padding:12px 16px;white-space:pre-wrap;'
    + 'font:14px/1.4 system-ui,sans-serif;color:#7f1d1d;background:#fef2f2;border:1px solid #fecaca;border-radius:6px;z-index:2147483647';
  document.body.appendChild(box);
}

/** Whether the loop can block (JSPI active): "jspi" or "none". */
export function blockingMode() {
  return jspiSupported() && state.jspiImport ? 'jspi' : 'none';
}

function push(type, a = 0, b = 0, c = 0, d = 0, e = 0, f = 0, g = 0) {
  if (state.ended) {
    return;
  }

  state.events.push(type, a, b, c, d, e, f, g);
  wake();
}

function pushText(type, text, a = 0, b = 0) {
  state.texts.push(text);
  push(type, state.texts.length - 1, a, b);
}

/** The queued events (8 numbers each) and clears the queue. */
export function takeEvents() {
  const events = state.events;
  state.events = [];
  return events;
}

/** The strings referenced by the events taken last (text input, composition, clipboard). */
export function takeTexts() {
  const texts = state.texts;
  state.texts = [];
  return texts;
}

// ---------------------------------------------------------------------------------------------------------------------
// Desktop and windows
// ---------------------------------------------------------------------------------------------------------------------

/** Creates the desktop (the element that holds the windows) and the input element; hooks the DOM events. */
export function init(runtime) {
  state.runtime = runtime;
  const module = runtime.Module;
  state.heap = () => module.HEAPU8;
  let desktop = document.getElementById('winforms-nt-desktop');
  if (!desktop) {
    desktop = document.createElement('div');
    desktop.id = 'winforms-nt-desktop';
    document.body.appendChild(desktop);
  }

  Object.assign(desktop.style, { position: 'fixed', inset: '0', overflow: 'hidden', touchAction: 'none', userSelect: 'none', webkitUserSelect: 'none', outline: 'none' });
  // Safari on iPhone and iPad starts its own pinch with a second finger, whatever touch-action says, and cancels the
  // pointers: the application would never see the pinch. Its gesture events and a two-finger touchmove are cancelled
  // here (while the windows own the page: the end screen zooms as a page does).
  const ownsTouch = () => desktop.style.touchAction === 'none';
  for (const type of ['gesturestart', 'gesturechange', 'gestureend']) {
    document.addEventListener(type, (e) => {
      if (ownsTouch()) {
        e.preventDefault();
      }
    }, { passive: false });
  }

  desktop.addEventListener('touchmove', (e) => {
    if (e.touches.length > 1 && ownsTouch()) {
      e.preventDefault();
    }
  }, { passive: false });
  state.desktop = desktop;

  // The text input: a hidden textarea that keeps the keyboard focus (keys, text, IME compositions, paste).
  const input = document.createElement('textarea');
  input.id = 'winforms-nt-input';
  input.setAttribute('autocomplete', 'off');
  input.setAttribute('autocorrect', 'off');
  input.setAttribute('autocapitalize', 'off');
  input.setAttribute('spellcheck', 'false');
  input.setAttribute('aria-hidden', 'true');
  input.setAttribute('inputmode', 'none');
  Object.assign(input.style, {
    position: 'absolute', left: '0px', top: '0px', width: '1px', height: '1px', opacity: '0', padding: '0', border: '0',
    margin: '0', resize: 'none', overflow: 'hidden', zIndex: '-1', caretColor: 'transparent', fontSize: '16px',
  });
  desktop.appendChild(input);
  state.input = input;
  hookInput(input);
  hookMirror(input);

  desktop.addEventListener('pointerdown', (e) => {
    if (e.target === desktop) {
      e.preventDefault();
      push(EV.DESKTOPDOWN);
      focusInput();
    }
  });
  desktop.addEventListener('contextmenu', (e) => {
    // The browser's edit menu over a text box (setTextMirror); none elsewhere.
    if (!(state.mirror && e.target === state.input)) {
      e.preventDefault();
    }
  });
  desktop.addEventListener('dragover', onDragOver);
  desktop.addEventListener('drop', onDrop);

  window.addEventListener('resize', () => push(EV.RESIZE, window.innerWidth, window.innerHeight));
  window.addEventListener('beforeunload', onBeforeUnload);
  window.addEventListener('focus', () => push(EV.PAGEFOCUS, 1));
  window.addEventListener('blur', () => push(EV.PAGEFOCUS, 0));
  watchScale();
  const dark = window.matchMedia('(prefers-color-scheme: dark)');
  dark.addEventListener('change', () => push(EV.COLORSCHEME, dark.matches ? 1 : 0));
  focusInput();
}

/** Hooks the keys, the text, the IME compositions and the paste of a hidden text field. */
function hookInput(input) {
  input.addEventListener('keydown', onKeyDown);
  input.addEventListener('keyup', onKeyUp);
  input.addEventListener('input', onInput);
  input.addEventListener('compositionstart', () => { state.composing = true; });
  input.addEventListener('compositionupdate', (e) => {
    if (!state.mirror) {
      pushText(EV.COMPOSITION, e.data ?? '', (e.data ?? '').length);
    }
  });
  input.addEventListener('compositionend', (e) => {
    state.composing = false;
    if (state.mirror) {
      // The composed text is in the textarea already (TEXTEDIT as it was typed).
      mirrorInput();
      return;
    }

    pushText(EV.COMPOSITION, '', 0);
    if (e.data) {
      pushText(EV.TEXT, e.data);
    }

    input.value = '';
  });
  input.addEventListener('paste', onPaste);
  input.addEventListener('copy', onCopy);
  input.addEventListener('cut', onCopy);
  input.addEventListener('blur', () => setTimeout(() => {
    a11yHideInput(input);
    if (document.hasFocus() && document.activeElement === document.body) {
      focusInput();
    }
  }, 0));
}

// devicePixelRatio changes (browser zoom, another monitor): the resolution media query, the window's resize event and,
// because neither is raised in every case (an emulated ratio), a check every half second.
let lastRatio = 0;

function checkScale() {
  if (window.devicePixelRatio !== lastRatio) {
    const first = lastRatio === 0;
    lastRatio = window.devicePixelRatio;
    if (!first) {
      push(EV.SCALE, lastRatio);
    }

    window.matchMedia(`(resolution: ${lastRatio}dppx)`).addEventListener('change', checkScale, { once: true });
  }
}

function watchScale() {
  checkScale();
  window.addEventListener('resize', checkScale);
  setInterval(checkScale, 500);
}

/** [width, height, devicePixelRatio, prefers dark (0/1), reduced motion (0/1), touch (0/1), less transparency (0/1)]. */
export function screenInfo() {
  return [
    window.innerWidth, window.innerHeight, window.devicePixelRatio,
    window.matchMedia('(prefers-color-scheme: dark)').matches ? 1 : 0,
    window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 1 : 0,
    window.matchMedia('(pointer: coarse)').matches ? 1 : 0,
    window.matchMedia('(prefers-reduced-transparency: reduce)').matches ? 1 : 0,
  ];
}

export function createWindow(id, kind, transparent) {
  // The window's element: the canvas and the web views (iframes) of the window move and stack with it.
  const el = document.createElement('div');
  el.dataset.wfntWindow = String(id);
  el.dataset.kind = ['normal', 'owned', 'popup', 'tooltip'][kind] ?? 'normal';
  Object.assign(el.style, { position: 'absolute', left: '0px', top: '0px', display: 'none', touchAction: 'none' });
  const canvas = document.createElement('canvas');
  Object.assign(canvas.style, { position: 'absolute', left: '0px', top: '0px', width: '100%', height: '100%', touchAction: 'none' });
  // The canvas and, above it, the elements of the assistive technologies: the pointer is the same on both.
  const layer = document.createElement('div');
  Object.assign(layer.style, { position: 'absolute', inset: '0', touchAction: 'none' });
  layer.appendChild(canvas);
  el.appendChild(layer);
  const w = { id, kind, el, layer, canvas, context: canvas.getContext('2d', { alpha: !!transparent }), transparent: !!transparent };
  state.windows.set(id, w);
  if (kind !== 3) {
    hookPointer(w);
  } else {
    el.style.pointerEvents = 'none';
  }

  state.desktop.appendChild(el);
}

export function destroyWindow(id) {
  const w = state.windows.get(id);
  if (w) {
    w.el.remove();
    state.windows.delete(id);
    a11yRemove(id);
    if (state.capture === id) {
      state.capture = 0;
    }
  }
}

/** Sets the position and size (CSS pixels = logical units) and the size of the surface (device pixels). */
export function setBounds(id, x, y, width, height, surfaceWidth, surfaceHeight) {
  const w = state.windows.get(id);
  if (!w) {
    return;
  }

  const s = w.el.style;
  s.left = `${x}px`;
  s.top = `${y}px`;
  s.width = `${width}px`;
  s.height = `${height}px`;
  if (state.mirror?.id === id) {
    placeMirror();
  }
  if (w.canvas.width !== surfaceWidth || w.canvas.height !== surfaceHeight) {
    w.canvas.width = surfaceWidth;
    w.canvas.height = surfaceHeight;
    blank(w);
  }
}

/**
 * What an opaque window shows before the application has drawn it (a new window, the new part of a larger window): the
 * window color of the light or dark mode, not the black of a blank opaque canvas.
 */
function blank(w) {
  if (w.transparent || w.canvas.width === 0 || w.canvas.height === 0) {
    return;
  }

  const ctx = w.context;
  ctx.save();
  ctx.setTransform(1, 0, 0, 1, 0, 0);
  ctx.fillStyle = window.matchMedia('(prefers-color-scheme: dark)').matches ? '#202020' : '#f3f3f3';
  ctx.fillRect(0, 0, w.canvas.width, w.canvas.height);
  ctx.restore();
}

export function setVisible(id, visible) {
  const w = state.windows.get(id);
  if (w) {
    w.el.style.display = visible ? 'block' : 'none';
  }
}

export function setOpacity(id, opacity) {
  const w = state.windows.get(id);
  if (w) {
    w.el.style.opacity = String(opacity);
  }
}

/** The z-order, bottom to top. */
export function setZOrder(ids) {
  ids.forEach((id, i) => {
    const w = state.windows.get(id);
    if (w) {
      // Two apart: the textarea over a text box lies just above its window (setTextMirror).
      w.el.style.zIndex = String(10 + 2 * i);
    }
  });
  placeMirror();
}

export function setTitle(title) {
  document.title = title;
}

/**
 * Marks the window that is the page (the main form in page mode, docs/WASM.md): data-page="true" on its element, for
 * the page's CSS and for tests.
 */
export function setPage(id, page) {
  const w = state.windows.get(id);
  if (w) {
    if (page) {
      w.el.dataset.page = 'true';
    } else {
      delete w.el.dataset.page;
    }
  }
}

/** The icon of the tab: a data URL (the icon of the main form), or '' for the icon the page came with. */
export function setFavicon(url) {
  let link = document.querySelector('link[rel~="icon"]');
  if (state.favicon === undefined) {
    state.favicon = link ? link.getAttribute('href') : null;
  }

  if (!url) {
    if (link && link.dataset.wfnt) {
      if (state.favicon === null) {
        link.remove();
      } else {
        link.setAttribute('href', state.favicon);
        delete link.dataset.wfnt;
      }
    }

    return;
  }

  if (!link) {
    link = document.createElement('link');
    link.rel = 'icon';
    document.head.appendChild(link);
  }

  link.dataset.wfnt = 'true';
  link.setAttribute('href', url);
}

// ---------------------------------------------------------------------------------------------------------------------
// The end of the application, and leaving the page
// ---------------------------------------------------------------------------------------------------------------------

// The user closes the tab, reloads or navigates away: the application is asked (FormClosing of the main form). A page
// can only make the browser show its own "Leave site?" prompt, and browsers show it only after the user has
// interacted with the page.
function onBeforeUnload(e) {
  if (state.ended || !state.queryUnload) {
    return;
  }

  let cancel = false;
  try {
    cancel = state.queryUnload() !== 0;
  } catch (error) {
    console.error('WinForms-NT: the leave query failed', error);
  }

  wake();
  if (cancel) {
    e.preventDefault();
    e.returnValue = '';
  }
}

/**
 * The application has ended (the main form was closed by code, or Application.Exit): closes the tab. A browser lets
 * a script close only a tab that a script opened (window.open; some also a tab with no history): where the tab is
 * still there a moment later, the page goes to exitUrl, or shows text in place of the application (the element
 * #winforms-nt-ended, class wfnt-ended, which the page's CSS can style).
 */
export function endApplication(text, exitUrl) {
  if (state.ended) {
    return;
  }

  state.ended = true;
  state.events = [];
  try {
    window.close();
  } catch {
    // Not allowed here: the fallback follows.
  }

  setTimeout(() => {
    if (window.closed) {
      return;
    }

    if (exitUrl) {
      location.replace(exitUrl);
      return;
    }

    showEnded(text);
  }, 200);
}

function showEnded(text) {
  for (const w of state.windows.values()) {
    w.el.remove();
  }

  state.windows.clear();
  a11yRemove();
  state.input?.remove();
  const desktop = state.desktop;
  if (desktop) {
    desktop.style.touchAction = '';
    desktop.style.userSelect = '';
    desktop.style.webkitUserSelect = '';
  }

  if (!document.getElementById('winforms-nt-ended-style')) {
    // :where() has no specificity: any rule of the page for #winforms-nt-ended or .wfnt-ended wins.
    const style = document.createElement('style');
    style.id = 'winforms-nt-ended-style';
    style.textContent = ':where(#winforms-nt-ended){position:fixed;inset:0;z-index:2147483646;display:flex;align-items:center;'
      + 'justify-content:center;padding:24px;box-sizing:border-box;text-align:center;white-space:pre-line;color-scheme:light dark;'
      + 'background:Canvas;color:CanvasText;font:16px/1.5 system-ui,-apple-system,"Segoe UI",sans-serif}';
    document.head.prepend(style);
  }

  const box = document.createElement('div');
  box.id = 'winforms-nt-ended';
  box.className = 'wfnt-ended';
  box.setAttribute('role', 'status');
  box.textContent = text;
  document.body.appendChild(box);
  console.log('WFNT-ENDED');
}

export function setCursor(id, css) {
  const w = state.windows.get(id);
  if (w) {
    w.layer.style.cursor = css;
  }
}

/**
 * Puts a rectangle of a window's pixels on its canvas: x, y, w, h of the surface (width × height), the RGBA pixels of
 * the rectangle at ptr in WebAssembly memory (w × h, nothing else), wrapped in an ImageData without a copy.
 */
export function present(id, ptr, width, height, x, y, w, h) {
  const win = state.windows.get(id);
  if (!win) {
    return;
  }

  const t0 = performance.now();
  if (win.canvas.width !== width || win.canvas.height !== height) {
    win.canvas.width = width;
    win.canvas.height = height;
  }

  const image = new ImageData(new Uint8ClampedArray(state.heap().buffer, ptr, w * h * 4), w, h);
  win.context.putImageData(image, x, y);
  state.stats.presents++;
  state.stats.presentPixels += w * h;
  state.stats.presentMs += performance.now() - t0;
}

/** Statistics for the measurements: [presents, pixels, milliseconds in putImageData, waits]. */
export function stats() {
  const s = state.stats;
  return [s.presents, s.presentPixels, s.presentMs, s.waits];
}

export function requestFrame() {
  if (!state.frameRequested) {
    state.frameRequested = true;
    requestAnimationFrame((time) => {
      state.frameRequested = false;
      push(EV.FRAME, time);
    });
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Pointer
// ---------------------------------------------------------------------------------------------------------------------

/** A finger other than the primary one (.NET's recognizer pinches with it, NTTouchInput): kind 0 down, 1 move, 2 up or cancel. */
function otherFinger(w, kind, e) {
  const [x, y] = local(w, e);
  push(EV.FINGER, kind, w.id, x, y, e.pointerId, e.timeStamp, 0);
}

function local(w, e) {
  const r = w.canvas.getBoundingClientRect();
  return [e.clientX - r.left, e.clientY - r.top];
}

function trackModifiers(e) {
  state.modifiers.shift = e.shiftKey;
  state.modifiers.ctrl = e.ctrlKey;
  state.modifiers.alt = e.altKey;
  state.modifiers.meta = e.metaKey;
}

// A tap, for the keyboard: the finger moved at most TOUCH_SLOP CSS pixels and lifted before a long press
// (BrowserPlatform.Touch.cs: TouchSlop, LongPressMs).
const TOUCH_SLOP = 8;
const LONG_PRESS_MS = 450;

// A second finger is ignored (no pinch yet): only the primary touch pointer drives the backend's touch handling
// (BrowserPlatform.Touch.cs: pans, flings, taps, long presses). Touch events carry their timeStamp for the velocity.
/** The pointer slot of a mouse event: 0 a mouse, 1 a finger, 2 a pen (the server's PointerSource). */
function pointerKind(e) {
  return e.pointerType === 'touch' ? 1 : e.pointerType === 'pen' ? 2 : 0;
}

function ignored(e) {
  return e.pointerType === 'touch' && !e.isPrimary;
}

function hookPointer(w) {
  const c = w.layer;
  c.addEventListener('pointerdown', (e) => {
    e.preventDefault();
    if (ignored(e)) {
      otherFinger(w, 0, e);
      c.setPointerCapture(e.pointerId);
      return;
    }

    trackModifiers(e);
    state.lastPointerType = e.pointerType;
    if (e.pointerType === 'touch') {
      state.tap = { x: e.clientX, y: e.clientY, time: e.timeStamp };
      state.keyboardArmed = false;
      state.keyboardPending = false;
    }

    focusInput();
    c.setPointerCapture(e.pointerId);
    state.capture = w.id;
    const [x, y] = local(w, e);
    const now = performance.now();
    const last = state.lastDown;
    const twice = last.id === w.id && last.button === e.button && now - last.time < 500 && Math.abs(last.x - e.clientX) <= 4 && Math.abs(last.y - e.clientY) <= 4 && last.clicks === 1;
    const clicks = twice ? 2 : 1;
    Object.assign(last, { time: now, x: e.clientX, y: e.clientY, button: e.button, clicks, id: w.id });
    state.buttons = e.buttons;
    state.cursor = { x: e.clientX, y: e.clientY };
    push(EV.DOWN, w.id, x, y, e.button, clicks, pointerKind(e), e.timeStamp);
  });
  c.addEventListener('pointermove', (e) => {
    if (ignored(e)) {
      otherFinger(w, 1, e);
      return;
    }

    trackModifiers(e);
    state.buttons = e.buttons;
    state.cursor = { x: e.clientX, y: e.clientY };
    const [x, y] = local(w, e);
    push(EV.MOVE, w.id, x, y, e.buttons, pointerKind(e), e.timeStamp);
  });
  c.addEventListener('pointerup', (e) => {
    if (ignored(e)) {
      otherFinger(w, 2, e);
      return;
    }

    trackModifiers(e);
    state.buttons = e.buttons;
    const [x, y] = local(w, e);
    if (c.hasPointerCapture(e.pointerId)) {
      c.releasePointerCapture(e.pointerId);
    }

    state.capture = 0;
    if (e.pointerType === 'touch') {
      keyboardOnTouchUp(e, false);
    }

    push(EV.UP, w.id, x, y, e.button, pointerKind(e), e.timeStamp, 0);
  });
  c.addEventListener('pointercancel', (e) => {
    if (ignored(e)) {
      otherFinger(w, 2, e);
      return;
    }

    const [x, y] = local(w, e);
    state.capture = 0;
    if (e.pointerType === 'touch') {
      keyboardOnTouchUp(e, true);
    }

    push(EV.UP, w.id, x, y, e.button, pointerKind(e), e.timeStamp, 1);
  });
  c.addEventListener('pointerleave', () => push(EV.LEAVE, w.id));
  c.addEventListener('wheel', (e) => {
    e.preventDefault();
    trackModifiers(e);
    const [x, y] = local(w, e);
    // WHEEL_DELTA units: 120 per notch (a notch scrolls 100 CSS pixels in Chromium, 3 lines elsewhere).
    const unit = e.deltaMode === 1 ? 40 : e.deltaMode === 2 ? 120 * 10 : 1.2;
    push(EV.WHEEL, w.id, x, y, e.deltaX * unit, -e.deltaY * unit);
  }, { passive: false });
  c.addEventListener('contextmenu', (e) => e.preventDefault());
  c.addEventListener('dblclick', (e) => e.preventDefault());
}

// ---------------------------------------------------------------------------------------------------------------------
// Keyboard and text input
// ---------------------------------------------------------------------------------------------------------------------

const CODES = {
  Backspace: 8, Tab: 9, Enter: 13, NumpadEnter: 13, ShiftLeft: 16, ShiftRight: 16, ControlLeft: 17, ControlRight: 17,
  AltLeft: 18, AltRight: 18, Pause: 19, CapsLock: 20, Escape: 27, Space: 32, PageUp: 33, PageDown: 34, End: 35,
  Home: 36, ArrowLeft: 37, ArrowUp: 38, ArrowRight: 39, ArrowDown: 40, PrintScreen: 44, Insert: 45, Delete: 46,
  MetaLeft: 91, MetaRight: 92, OSLeft: 91, OSRight: 92, ContextMenu: 93,
  Numpad0: 96, Numpad1: 97, Numpad2: 98, Numpad3: 99, Numpad4: 100, Numpad5: 101, Numpad6: 102, Numpad7: 103,
  Numpad8: 104, Numpad9: 105, NumpadMultiply: 106, NumpadAdd: 107, NumpadSubtract: 109, NumpadDecimal: 110,
  NumpadDivide: 111, NumLock: 144, ScrollLock: 145,
  Semicolon: 186, Equal: 187, Comma: 188, Minus: 189, Period: 190, Slash: 191, Backquote: 192, BracketLeft: 219,
  Backslash: 220, BracketRight: 221, Quote: 222, IntlBackslash: 226,
};

/** The Windows virtual key (Keys) of a DOM keyboard event. */
function virtualKey(e) {
  if (e.key && e.key.length === 1) {
    const k = e.key.toUpperCase();
    if (k >= 'A' && k <= 'Z') {
      return k.charCodeAt(0);
    }
  }

  const code = e.code || '';
  if (code.startsWith('Key') && code.length === 4) {
    return code.charCodeAt(3);
  }

  if (code.startsWith('Digit') && code.length === 6) {
    return code.charCodeAt(5);
  }

  if (/^F\d{1,2}$/.test(code)) {
    return 111 + Number(code.substring(1));
  }

  if (code in CODES) {
    return CODES[code];
  }

  // Keys without a code (some virtual keyboards): from the key value.
  const byKey = { Backspace: 8, Tab: 9, Enter: 13, Escape: 27, ArrowLeft: 37, ArrowUp: 38, ArrowRight: 39, ArrowDown: 40, Delete: 46, Home: 36, End: 35 };
  return byKey[e.key] ?? 0;
}

function modifierBits(e) {
  return (e.shiftKey ? 0x10000 : 0) | (e.ctrlKey || e.metaKey ? 0x20000 : 0) | (e.altKey ? 0x40000 : 0);
}

function onKeyDown(e) {
  trackModifiers(e);
  if (e.isComposing || e.keyCode === 229 || state.composing) {
    return;
  }

  const vk = virtualKey(e);
  if (vk === 0) {
    return;
  }

  const keys = vk | modifierBits(e);
  const ctrl = e.ctrlKey || e.metaKey;
  const altGr = e.getModifierState && e.getModifierState('AltGraph');
  // Paste: the key goes to WinForms after the paste event has updated the clipboard (Ctrl+V, Shift+Insert).
  if ((ctrl && vk === 86) || (e.shiftKey && vk === 45)) {
    state.heldPaste = { keys, repeat: e.repeat };
    setTimeout(() => releasePaste(), 80);
    return;
  }

  push(EV.KEYDOWN, keys, e.repeat ? 1 : 0);
  const printable = e.key && e.key.length === 1 && (!ctrl || altGr) && !(e.altKey && !altGr);
  // Copy and cut: the browser's copy event is raised; the text comes later through the asynchronous Clipboard API.
  const clipboardKey = ctrl && (vk === 67 || vk === 88);
  if (!printable && !clipboardKey) {
    e.preventDefault();
  }
}

function releasePaste() {
  const held = state.heldPaste;
  if (held) {
    state.heldPaste = null;
    push(EV.KEYDOWN, held.keys, held.repeat ? 1 : 0);
  }
}

function onKeyUp(e) {
  trackModifiers(e);
  const vk = virtualKey(e);
  if (vk !== 0) {
    push(EV.KEYUP, vk | modifierBits(e));
  }
}

function onInput(e) {
  if (state.mirror) {
    mirrorInput();
    return;
  }

  if (state.composing || e.isComposing) {
    return;
  }

  const input = state.input;
  const text = input.value;
  input.value = '';
  if (text) {
    pushText(EV.TEXT, text);
  }
}

function onPaste(e) {
  const data = e.clipboardData;
  const text = data ? data.getData('text/plain') : '';
  state.clipboardText = text;
  pushText(EV.CLIPBOARD, text ?? '');
  if (state.mirror && !state.heldPaste) {
    // Paste of the browser's edit menu over a text box: the textarea takes it (TEXTEDIT).
    return;
  }

  e.preventDefault();
  releasePaste();
}

function onCopy(e) {
  // WinForms puts the text on the clipboard when it handles the key (clipboardWrite); nothing to give here.
}

// The on-screen keyboard. The hidden textarea always has the focus (keys, IME); its inputmode is "none" while no text
// editor has the focus, so that no keyboard shows. Browsers open the keyboard when the field gets the focus, not when
// its inputmode changes, so showing it is a new focus with inputmode "text". Safari (iPhone, iPad) also opens it only for
// a focus made while the page handles the user's tap, and WinForms decides a moment later: so the decision is made when
// the finger goes down (armKeyboard: a text editor is under it, or one took the focus) and the focus when it lifts.

/** Whether the last pointer was a finger (the keyboard is shown for touch input only). */
function touchInput() {
  return state.lastPointerType === 'touch';
}

function showKeyboard() {
  const input = state.input;
  if (!input) {
    return;
  }

  input.setAttribute('inputmode', state.inputMode);
  state.keyboard = true;
  state.keyboardMode = state.inputMode;
  if (document.activeElement === input) {
    input.blur();
  }

  input.focus({ preventScroll: true });
}

function hideKeyboard() {
  const input = state.input;
  state.keyboard = false;
  if (!input) {
    return;
  }

  input.setAttribute('inputmode', 'none');
  if (document.activeElement === input) {
    // Blurring closes the keyboard; the field takes the focus back for the keys of a hardware keyboard.
    input.blur();
    input.focus({ preventScroll: true });
  }
}

/** Shows the soft keyboard and IME candidates at the caret (CSS pixels in the page) while text is edited. */
export function setTextInput(active, editing, x, y, w, h) {
  const input = state.input;
  if (!input) {
    return;
  }

  if (!state.mirror) {
    input.style.left = `${x}px`;
    input.style.top = `${y}px`;
    input.style.height = `${Math.max(1, h)}px`;
  }

  const was = state.editing;
  state.editing = editing;
  if (!touchInput()) {
    input.setAttribute('inputmode', editing ? state.inputMode : 'none');
    if (active) {
      focusInput();
    }

    return;
  }

  if (state.tap) {
    // A finger is down: decided when it lifts (inside the user's gesture, as Safari requires). Moving from one field to
    // another stops and starts editing; the keyboard stays open in between.
    if (editing && !was) {
      state.keyboardPending = true;
    }

    if (active) {
      focusInput();
    }
  } else if (editing && !was) {
    if (!state.keyboard) {
      // Focus given by code: Chrome opens the keyboard while the user's activation lasts; Safari may not. (After a tap
      // that WinForms handled once the finger lifted, the keyboard is already open: keyboardOnTouchUp.)
      showKeyboard();
    }
  } else if (!editing && (was || state.keyboard)) {
    hideKeyboard();
  } else if (active) {
    focusInput();
  }
}

/** Set when a finger goes down on a text editor: if the touch is a tap, the keyboard opens when it lifts. */
export function armKeyboard(armed) {
  state.keyboardArmed = armed;
}

/** The kind of keyboard the focused editor wants: inputmode, enterkeyhint and autocapitalize values (or ''). */
export function setTextInputOptions(mode, enter, capitalize, autoCorrect) {
  const input = state.input;
  state.inputMode = mode || 'text';
  if (!input) {
    return;
  }

  if (enter) {
    input.setAttribute('enterkeyhint', enter);
  } else {
    input.removeAttribute('enterkeyhint');
  }

  input.setAttribute('autocapitalize', capitalize || 'off');
  input.setAttribute('autocorrect', autoCorrect ? 'on' : 'off');
  input.setAttribute('spellcheck', autoCorrect ? 'true' : 'false');
  if (state.keyboard) {
    input.setAttribute('inputmode', state.inputMode);
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Text selection on a phone or tablet (NativeUI.TextSelection): while a text box has the focus, the hidden textarea
// lies over it with the same text, selection, font and scroll position, its text and selection invisible. The browser's
// own long press, selection handles and edit menu (Cut, Copy, Paste, Select all) work on it; its edits (TEXTEDIT),
// selection (TEXTSELECT) and scroll (TEXTSCROLL) go to WinForms, which draws the box and sends its state back
// (setTextMirror). The page keeps its own text while edits it sent are on their way: the state applies once WinForms
// has seen them all (ack).
// ---------------------------------------------------------------------------------------------------------------------

/** The style the textarea has away from a text box (restored when the mirror ends). */
let inputStyle = '';

function mirrorStyleSheet() {
  if (!document.getElementById('winforms-nt-mirror-style')) {
    const style = document.createElement('style');
    style.id = 'winforms-nt-mirror-style';
    style.textContent = '#winforms-nt-input.wfnt-mirror::selection{background:transparent;color:transparent}'
      + '#winforms-nt-input.wfnt-mirror::-webkit-scrollbar{display:none}';
    document.head.appendChild(style);
  }
}

/** Places the textarea over the box: the window's position plus the box's area, just above the window. */
function placeMirror() {
  const m = state.mirror;
  const input = state.input;
  const w = m && state.windows.get(m.id);
  if (!m || !input) {
    return;
  }

  if (!w) {
    input.style.display = 'none';
    return;
  }

  input.style.display = '';
  input.style.left = `${(parseFloat(w.el.style.left) || 0) + m.x}px`;
  input.style.top = `${(parseFloat(w.el.style.top) || 0) + m.y}px`;
  input.style.zIndex = String((Number(w.el.style.zIndex) || 10) + 1);
}

/**
 * The focused text box of window id, or none (values[0] 0): values are active, x, y, width, height (window CSS pixels),
 * selection start and end, backward, multiline, word wrap, read-only, right to left, font size (CSS pixels), line height,
 * scroll x and y, ack (the edits and selections of the page that WinForms has applied).
 */
export function setTextMirror(id, values, text, font) {
  if (values[0] && a11y.password && state.input === a11y.password) {
    a11yReleaseField();
  }

  const input = state.input;
  if (!input) {
    return;
  }

  if (!values[0]) {
    if (state.mirror) {
      state.mirror = null;
      input.classList.remove('wfnt-mirror');
      input.style.cssText = inputStyle;
      input.value = '';
      input.removeAttribute('readonly');
      a11yMirrorHidden();
    }

    return;
  }

  const [, x, y, width, height, start, end, backward, multiline, wrap, readOnly, rtl, size, lineHeight, scrollX, scrollY, ack] = values;
  if (!state.mirror || state.mirror.id !== id) {
    if (!state.mirror) {
      mirrorStyleSheet();
      inputStyle = input.style.cssText;
    }

    // The window's count of the page's edits and selections it has applied: the page's own count starts from it.
    state.mirrorSent = ack;
    state.mirrorText = input.value = '';
    input.classList.add('wfnt-mirror');
  }

  state.mirror = { id, x, y };
  Object.assign(input.style, {
    width: `${Math.max(1, width)}px`, height: `${Math.max(1, height)}px`, opacity: '1', color: 'transparent',
    webkitTextFillColor: 'transparent', caretColor: 'transparent', background: 'transparent', textShadow: 'none',
    font: `${size}px "${font}"`, lineHeight: `${lineHeight}px`, letterSpacing: 'normal', textAlign: 'start',
    whiteSpace: multiline ? (wrap ? 'pre-wrap' : 'pre') : 'pre', overflowWrap: multiline && wrap ? 'break-word' : 'normal',
    overflow: multiline ? 'auto' : 'hidden', scrollbarWidth: 'none', userSelect: 'text', webkitUserSelect: 'text',
    webkitTouchCallout: 'default', touchAction: 'pan-x pan-y', direction: rtl ? 'rtl' : 'ltr', outline: 'none',
    // There for a screen reader only (accessibility, with a mouse): the pointer works on the drawn box.
    pointerEvents: window.matchMedia('(pointer: coarse)').matches ? 'auto' : 'none', forcedColorAdjust: 'none',
  });
  placeMirror();
  input.toggleAttribute('readonly', !!readOnly);
  if (ack < state.mirrorSent) {
    // Edits or selections of the page are still on their way: its own text and selection stand.
    return;
  }

  state.mirrorText = text;
  if (input.value !== text) {
    input.value = text;
  }

  const direction = backward ? 'backward' : 'forward';
  if (input.selectionStart !== start || input.selectionEnd !== end || (start !== end && input.selectionDirection !== direction)) {
    input.setSelectionRange(start, end, direction);
  }

  state.mirrorSelection = [input.selectionStart, input.selectionEnd, input.selectionDirection];
  if (input.scrollLeft !== scrollX || input.scrollTop !== scrollY) {
    input.scrollLeft = scrollX;
    input.scrollTop = scrollY;
  }

  state.mirrorScroll = [input.scrollLeft, input.scrollTop];
}

/** An edit of the textarea (typed, deleted, pasted, a keyboard's suggestion): the changed range, as TEXTEDIT. */
function mirrorInput() {
  const before = state.mirrorText;
  const after = state.input.value;
  if (before === after) {
    return;
  }

  let start = 0;
  while (start < before.length && start < after.length && before[start] === after[start]) {
    start++;
  }

  let tail = 0;
  while (tail < before.length - start && tail < after.length - start && before[before.length - 1 - tail] === after[after.length - 1 - tail]) {
    tail++;
  }

  state.mirrorText = after;
  state.mirrorSent++;
  pushText(EV.TEXTEDIT, after.substring(start, after.length - tail), start, before.length - tail);
  mirrorSelection();
}

/** The selection of the textarea changed (a tap, a long press, the handles): TEXTSELECT with the anchor and the caret. */
function mirrorSelection() {
  const input = state.input;
  if (!state.mirror || document.activeElement !== input) {
    return;
  }

  const selection = [input.selectionStart, input.selectionEnd, input.selectionDirection];
  const last = state.mirrorSelection;
  if (last && last[0] === selection[0] && last[1] === selection[1] && (selection[0] === selection[1] || last[2] === selection[2])) {
    return;
  }

  state.mirrorSelection = selection;
  state.mirrorSent++;
  const backward = selection[2] === 'backward';
  push(EV.TEXTSELECT, backward ? selection[1] : selection[0], backward ? selection[0] : selection[1]);
}

/** The textarea was scrolled (a drag in a multiline box, the handles): TEXTSCROLL. */
function mirrorScroll() {
  const input = state.input;
  const last = state.mirrorScroll;
  if (!state.mirror || (last && last[0] === input.scrollLeft && last[1] === input.scrollTop)) {
    return;
  }

  state.mirrorScroll = [input.scrollLeft, input.scrollTop];
  push(EV.TEXTSCROLL, Math.round(input.scrollLeft), Math.round(input.scrollTop));
}

function hookMirror(input) {
  document.addEventListener('selectionchange', mirrorSelection);
  input.addEventListener('scroll', mirrorScroll);
  input.addEventListener('pointerup', (e) => {
    // A tap on the box after the user closed the keyboard: it opens again.
    if (state.mirror && e.pointerType === 'touch' && !state.keyboard && state.editing) {
      showKeyboard();
    }
  });
}

/** The finger lifted: open the keyboard if the touch was a tap on a text editor, or one took the focus meanwhile. */
function keyboardOnTouchUp(e, cancelled) {
  const tap = state.tap;
  state.tap = null;
  const armed = state.keyboardArmed;
  const pending = state.keyboardPending;
  state.keyboardArmed = false;
  state.keyboardPending = false;
  if (cancelled || !tap) {
    return;
  }

  const still = Math.abs(e.clientX - tap.x) + Math.abs(e.clientY - tap.y) <= TOUCH_SLOP && e.timeStamp - tap.time < LONG_PRESS_MS;
  if (state.editing && pending) {
    // An editor took the focus during the tap: open the keyboard, unless it is open already with the same layout.
    if (!state.keyboard || state.keyboardMode !== state.inputMode) {
      showKeyboard();
    }
  } else if (armed && still) {
    // A tap on a text editor: the one that has the focus (the keyboard may have been closed by the user), or one that
    // WinForms focuses after the finger lifted (a tap on something that scrolls is handled then).
    showKeyboard();
    if (!state.editing) {
      // Closed again if no editor takes the focus (Validating refused it).
      setTimeout(() => {
        if (!state.editing && state.keyboard) {
          hideKeyboard();
        }
      }, 1000);
    }
  } else if (!state.editing && state.keyboard) {
    hideKeyboard();
  }
}

/** What the accessibility block below needs of this script. */
const A11Y_HOST = {
  prefix: 'winforms-nt',
  /** The element of a window that gets the pointer: the accessible elements go above its canvas. */
  layer: (id) => state.windows.get(id)?.layer,
  /** An assistive technology is about to activate an element: on a phone the on-screen keyboard opens for a text box. */
  beforeActivate: () => {
    if (window.matchMedia('(pointer: coarse)').matches) {
      state.lastPointerType = 'touch';
    }
  },
};

// ---------------------------------------------------------------------------------------------------------------------
// Accessibility (ARIA). The windows are drawings: assistive technologies read a tree of transparent elements laid over
// each canvas, one for each control, with its role, name, value, states and place. .NET keeps the tree and sends the
// differences (accessibilityUpdate). The element of the control that has the focus has the focus of the page, so that a
// screen reader follows it; the keys it gets go to .NET as those of the hidden text field do. A focused text box is
// represented by that text field itself, which lies over the box with the same text, caret and selection. What an
// assistive technology does with an element (a click, a focus) is queued as an A11Y event: kind, window id, node id.
//
// The elements are made only while accessibility is on. A page cannot know whether a screen reader runs, so by default
// a button that only assistive technologies find, the first element of the page, turns it on (the choice is kept in
// localStorage); accessibilityStart has the mode the application chose.
//
// This block is the same in WinForms-NT, WPF-NT and MAUI-NT, except for A11Y_HOST above it: change them together.
// ---------------------------------------------------------------------------------------------------------------------

const A11Y_MODE = { ONREQUEST: 0, ALWAYS: 1, NEVER: 2 };
const A11Y_KIND = { ENABLED: 0, ACTIVATE: 1, FOCUS: 2 };
const A11Y_FLAG = { FOCUSABLE: 1, TEXTFIELD: 2, PASSWORD: 4, CLICKABLE: 8 };

const a11y = {
  on: false,
  mode: A11Y_MODE.NEVER,
  windows: new Map(),  // window id -> { root, nodes: Map(node id -> { id, el, text, data, attributes }) }
  focus: { window: 0, node: 0 },
  field: null,         // the node the hidden text field stands for
  fieldAttributes: [],
  textarea: null,      // the hidden text field (state.input is the password field while one has the focus)
  password: null,
  focusing: false,     // the focus is being moved by this script
  pointer: -10000,     // when a pointer was last pressed or lifted: clicks that follow are the application's already
  button: null,
  live: null,
  pending: [[], []],
};

/** Starts accessibility in the mode the application chose (A11Y_MODE); returns whether it is on. */
export function accessibilityStart(mode) {
  a11y.mode = mode;
  if (mode === A11Y_MODE.NEVER) {
    return false;
  }

  a11y.textarea = state.input;
  for (const type of ['pointerdown', 'pointerup']) {
    document.addEventListener(type, () => { a11y.pointer = performance.now(); }, true);
  }

  if (mode === A11Y_MODE.ONREQUEST) {
    const button = document.createElement('button');
    button.id = `${A11Y_HOST.prefix}-a11y-button`;
    button.type = 'button';
    // One transparent pixel, rather than hidden: what is not rendered is not read either.
    Object.assign(button.style, {
      position: 'fixed', left: '0', top: '0', width: '1px', height: '1px', padding: '0', border: '0', margin: '0',
      overflow: 'hidden', opacity: '0', whiteSpace: 'nowrap', zIndex: '2147483647',
    });
    button.addEventListener('click', () => {
      accessibilitySet(!a11y.on);
      try {
        localStorage.setItem(`${A11Y_HOST.prefix}-accessibility`, a11y.on ? '1' : '0');
      } catch {
        // No storage: asked again the next time.
      }
    });
    document.body.prepend(button);
    a11y.button = button;
  }

  let on = mode === A11Y_MODE.ALWAYS;
  try {
    on ||= localStorage.getItem(`${A11Y_HOST.prefix}-accessibility`) === '1';
  } catch {
    // No storage.
  }

  accessibilitySet(on);
  return on;
}

function accessibilitySet(on) {
  a11y.on = on;
  if (a11y.button) {
    a11y.button.textContent = on ? 'Turn off accessibility' : 'Turn on accessibility';
  }

  if (on) {
    a11yLabelInput(null);
    if (!a11y.live) {
      a11y.live = ['polite', 'assertive'].map((politeness) => {
        const region = document.createElement('div');
        region.setAttribute('aria-live', politeness);
        region.dataset.a11yLive = politeness;
        Object.assign(region.style, { position: 'fixed', left: '0', top: '0', width: '1px', height: '1px', overflow: 'hidden', clipPath: 'inset(50%)' });
        document.body.appendChild(region);
        return region;
      });
    }
  } else {
    a11yReleaseField();
    for (const a of a11y.windows.values()) {
      a.root.remove();
    }

    a11y.windows.clear();
    a11y.focus = { window: 0, node: 0 };
    a11yLabelInput('This application is drawn as a picture. To use it with a screen reader, press the button Turn on accessibility at the start of the page.');
  }

  push(EV.A11Y, A11Y_KIND.ENABLED, on ? 1 : 0);
  if (on) {
    focusInput();
  }
}

/** The hidden text field when it stands for no text box: what it says (accessibility is off), or nothing at all. */
function a11yLabelInput(label) {
  const input = a11y.textarea;
  if (label) {
    input.removeAttribute('aria-hidden');
    input.setAttribute('aria-label', label);
  } else {
    input.removeAttribute('aria-label');
    a11yHideInput(input);
  }
}

/** Hides a text field that stands for no text box from assistive technologies: not while it has the focus of the page. */
function a11yHideInput(input) {
  if (a11y.on && document.activeElement !== input && !(a11y.field && state.input === input)) {
    input.setAttribute('aria-hidden', 'true');
  }
}

/** The element that has the focus of the page while accessibility is on; null: the hidden text field. */
function a11yFocusTarget() {
  if (!a11y.on) {
    return null;
  }

  const a = a11y.windows.get(a11y.focus.window);
  const node = a && (a.nodes.get(a11y.focus.node) ?? a.nodes.get(a.id));
  return node && node !== a11y.field ? node.el : null;
}

/** Gives the focus of the page to the element of the focused control, or to the hidden text field. */
function focusInput() {
  const target = a11yFocusTarget() ?? state.input;
  if (target && document.activeElement !== target) {
    a11y.focusing = true;
    target.focus({ preventScroll: true });
    a11y.focusing = false;
  }
}

function a11yWindow(id) {
  let a = a11y.windows.get(id);
  const layer = A11Y_HOST.layer(id);
  if (a || !layer) {
    return a;
  }

  const root = document.createElement('div');
  root.dataset.a11y = String(id);
  // Transparent, but rendered; overflow "clip": an assistive technology that scrolls to an element must not move it.
  Object.assign(root.style, {
    position: 'absolute', inset: '0', overflow: 'clip', filter: 'opacity(0%)', color: 'transparent', forcedColorAdjust: 'none',
    font: '12px sans-serif', whiteSpace: 'pre-wrap',
  });
  a = { id: 0, root, nodes: new Map() };
  a11y.windows.set(id, a);
  const nodeOf = (e, flags) => {
    for (let el = e.target; el && el !== root; el = el.parentElement) {
      const node = a.nodes.get(Number(el.dataset.a11yNode));
      if (node && (!flags || (node.data.f & flags))) {
        return node;
      }
    }

    return null;
  };

  root.addEventListener('click', (e) => {
    // A click made by a pointer went to the window under it already.
    if (performance.now() - a11y.pointer < 1000) {
      return;
    }

    const node = nodeOf(e, A11Y_FLAG.CLICKABLE | A11Y_FLAG.FOCUSABLE);
    if (node) {
      A11Y_HOST.beforeActivate();
      push(EV.A11Y, A11Y_KIND.ACTIVATE, id, node.id);
    }
  });
  // The browser must not focus the element under the mouse: the application decides what a press focuses.
  root.addEventListener('mousedown', (e) => e.preventDefault());
  root.addEventListener('focusin', (e) => {
    if (a11y.focusing) {
      return;
    }

    const node = nodeOf(e, A11Y_FLAG.FOCUSABLE);
    if (node && (a11y.focus.window !== id || a11y.focus.node !== node.id)) {
      push(EV.A11Y, A11Y_KIND.FOCUS, id, node.id);
    }
  });
  root.addEventListener('focusout', a11yKeepFocus);
  root.addEventListener('keydown', (e) => {
    onKeyDown(e);
    const altGr = e.getModifierState && e.getModifierState('AltGraph');
    if (e.key && e.key.length === 1 && !e.isComposing && ((!e.ctrlKey && !e.metaKey && !e.altKey) || altGr)) {
      // The element is not a text field: the character of the key.
      e.preventDefault();
      pushText(EV.TEXT, e.key);
    }
  });
  root.addEventListener('keyup', onKeyUp);
  root.addEventListener('paste', onPaste);
  layer.appendChild(root);
  return a;
}

/** The focused element went away: the focus goes to the one the application has it on. */
function a11yKeepFocus() {
  setTimeout(() => {
    if (a11y.on && document.hasFocus() && document.activeElement === document.body) {
      focusInput();
    }
  }, 0);
}

/**
 * Changes the elements of a window (JSON): r the id of the root node, g the ids that are gone, n the new and changed
 * nodes: i id, r role, t text, b bounds in the parent, f flags (A11Y_FLAG), a attributes, c the ids of the children.
 */
export function accessibilityUpdate(windowId, json) {
  const a = a11y.on ? a11yWindow(windowId) : null;
  if (!a) {
    return;
  }

  const update = JSON.parse(json);
  a.id = update.r;
  for (const data of update.n) {
    let node = a.nodes.get(data.i);
    if (!node) {
      const el = document.createElement('div');
      el.id = `${A11Y_HOST.prefix}-a11y-${windowId}-${data.i}`;
      el.dataset.a11yNode = String(data.i);
      Object.assign(el.style, { position: 'absolute', overflow: 'clip', outline: 'none' });
      node = { id: data.i, window: windowId, el, text: null, attributes: [] };
      a.nodes.set(data.i, node);
    }

    node.data = data;
    a11yApply(node);
  }

  for (const id of update.g) {
    const node = a.nodes.get(id);
    if (node) {
      if (a11y.field === node) {
        a11yReleaseField();
      }

      node.el.remove();
      a.nodes.delete(id);
    }
  }

  const root = a.nodes.get(update.r);
  if (root && root.el.parentElement !== a.root) {
    a.root.replaceChildren(root.el);
  }

  for (const data of update.n) {
    const node = a.nodes.get(data.i);
    let next = node?.text ? node.text.nextSibling : node?.el.firstChild;
    for (const id of data.c ?? []) {
      const child = a.nodes.get(id);
      if (!child) {
        continue;
      }

      if (child.el === next) {
        next = next.nextSibling;
      } else {
        node.el.insertBefore(child.el, next ?? null);
      }
    }
  }

  if (document.activeElement === document.body) {
    a11yKeepFocus();
  }
}

function a11yApply(node) {
  const { el, data } = node;
  const [x, y, width, height] = data.b;
  Object.assign(el.style, { left: `${x}px`, top: `${y}px`, width: `${width}px`, height: `${height}px` });
  const field = a11y.field === node;
  const attributes = field ? { role: 'none', 'aria-owns': state.input.id } : { ...data.a };
  if (!field && data.r) {
    attributes.role = data.r;
  }

  const focused = a11y.focus.window === node.window && a11y.focus.node === node.id;
  if (!field && focused) {
    attributes.tabindex = '0';
  } else if (!field && ((data.f & A11Y_FLAG.FOCUSABLE) || a11y.windows.get(node.window)?.id === node.id)) {
    attributes.tabindex = '-1';
  }

  node.attributes = a11yAttributes(el, attributes, node.attributes);
  const text = field ? '' : data.t ?? '';
  if (text && !node.text) {
    node.text = document.createElement('span');
    el.prepend(node.text);
  }

  if (node.text && node.text.textContent !== text) {
    node.text.textContent = text;
  }

  if (field) {
    a11yDescribeField();
  }
}

/** Sets the attributes and removes those set before that are not among them; returns the names set. */
function a11yAttributes(el, attributes, before) {
  for (const name of before) {
    if (!(name in attributes)) {
      el.removeAttribute(name);
    }
  }

  for (const [name, value] of Object.entries(attributes)) {
    if (el.getAttribute(name) !== value) {
      el.setAttribute(name, value);
    }
  }

  return Object.keys(attributes);
}

/** The control that has the focus: a node of a window (0: the window itself). */
export function accessibilityFocus(windowId, nodeId) {
  if (!a11y.on) {
    return;
  }

  const before = a11y.windows.get(a11y.focus.window)?.nodes.get(a11y.focus.node);
  a11y.focus = { window: windowId, node: nodeId };
  const node = a11y.windows.get(windowId)?.nodes.get(nodeId);
  if (a11y.field && a11y.field !== node) {
    a11yReleaseField();
  }

  if (before && before !== node) {
    a11yApply(before);
  }

  if (node && (node.data.f & A11Y_FLAG.TEXTFIELD)) {
    a11yUseField(node);
  } else if (node) {
    a11yApply(node);
  }

  // Not while the focus is in a web view, or in something of the page that is not the application's.
  const active = document.activeElement;
  if (active === document.body || active === a11y.textarea || active === a11y.password || active?.closest('[data-a11y]')) {
    focusInput();
  }
}

/** The hidden text field stands for the text box: a password field for one whose characters are not spoken. */
function a11yUseField(node) {
  const input = (node.data.f & A11Y_FLAG.PASSWORD) && !state.mirror ? a11yPassword() : a11y.textarea;
  if (a11y.field === node && state.input === input) {
    a11yApply(node);
    return;
  }

  a11yReleaseField();
  if (state.input !== input) {
    input.style.cssText = state.input.style.cssText;
    input.style.display = '';
    input.value = '';
    state.input = input;
  }

  a11y.field = node;
  a11yApply(node);
}

/** The mirror of the last text box has gone: only now can a password field stand for the next one. */
function a11yMirrorHidden() {
  if (a11y.field) {
    a11yUseField(a11y.field);
    if (document.activeElement === a11y.textarea) {
      focusInput();
    }
  }
}

/** What the text field says: the role, the name and the states of the text box, and its text where it has not got it. */
function a11yDescribeField() {
  const { data } = a11y.field;
  const attributes = { ...data.a };
  if (data.r && data.r !== 'textbox') {
    attributes.role = data.r;
  }

  if (data.t && !state.mirror) {
    attributes['aria-description'] = [data.t, attributes['aria-description']].filter((t) => t).join(', ');
  }

  state.input.removeAttribute('aria-hidden');
  a11y.fieldAttributes = a11yAttributes(state.input, attributes, a11y.fieldAttributes);
}

function a11yReleaseField() {
  const node = a11y.field;
  if (!node) {
    return;
  }

  a11y.field = null;
  a11yAttributes(state.input, {}, a11y.fieldAttributes);
  a11y.fieldAttributes = [];
  a11yHideInput(state.input);
  if (state.input === a11y.password) {
    a11y.textarea.style.cssText = a11y.password.style.cssText;
    a11y.password.style.display = 'none';
    a11y.password.value = '';
    state.input = a11y.textarea;
  }

  a11yApply(node);
}

function a11yPassword() {
  if (!a11y.password) {
    const input = document.createElement('input');
    input.type = 'password';
    input.id = `${a11y.textarea.id}-password`;
    input.setAttribute('autocomplete', 'off');
    input.setAttribute('aria-hidden', 'true');
    a11y.textarea.after(input);
    hookInput(input);
    a11y.password = input;
  }

  return a11y.password;
}

/** The elements of a window that .NET shows no longer (its next update makes them again). */
export function accessibilityRemove(windowId) {
  const a = a11y.windows.get(windowId);
  a11yRemove(windowId);
  a?.root.remove();
}

/** Whether a window takes no input: a modal dialog is open above it. */
export function accessibilityBlocked(windowId, blocked) {
  const a = a11y.windows.get(windowId);
  if (a) {
    a.root.inert = blocked;
  }
}

/** Has the assistive technology speak a text: when it has finished (polite), or at once. */
export function accessibilityAnnounce(text, assertive) {
  if (!a11y.on || !text) {
    return;
  }

  const i = assertive ? 1 : 0;
  const region = a11y.live[i];
  a11y.pending[i].push(text);
  if (a11y.pending[i].length > 1) {
    return;
  }

  // Emptied first: the same text twice is a change too.
  region.textContent = '';
  setTimeout(() => {
    region.textContent = a11y.pending[i].join('\n');
    a11y.pending[i] = [];
  }, 50);
}

/** The window is gone (or, without an id, the application). */
function a11yRemove(id) {
  if (a11y.field && (id === undefined || a11y.field.window === id)) {
    a11yReleaseField();
  }

  if (id === undefined) {
    a11y.on = false;
    a11y.windows.clear();
    a11y.button?.remove();
    a11y.password?.remove();
    a11y.live?.forEach((region) => region.remove());
    return;
  }

  a11y.windows.delete(id);
  if (a11y.on) {
    a11yKeepFocus();
  }
}

// (end of the accessibility block)

// ---------------------------------------------------------------------------------------------------------------------
// Clipboard (asynchronous Clipboard API, written from the key that copied: the user activation is still valid)
// ---------------------------------------------------------------------------------------------------------------------

export function clipboardWriteText(text) {
  state.clipboardText = text;
  if (navigator.clipboard && navigator.clipboard.writeText) {
    navigator.clipboard.writeText(text).catch(() => { });
  }
}

export function clipboardWritePng(png) {
  if (navigator.clipboard && navigator.clipboard.write && typeof ClipboardItem !== 'undefined') {
    const blob = new Blob([png.slice()], { type: 'image/png' });
    navigator.clipboard.write([new ClipboardItem({ 'image/png': blob })]).catch(() => { });
  }
}

/**
 * Reads the system clipboard (asks for permission), then queues a CLIPBOARD event with its text: an empty text when
 * the read is refused or not possible, so that a paste waiting for it (BrowserClipboard.RefreshThen) still runs.
 */
export function clipboardRefresh() {
  if (navigator.clipboard && navigator.clipboard.readText) {
    navigator.clipboard.readText().then((text) => pushText(EV.CLIPBOARD, text ?? '')).catch(() => pushText(EV.CLIPBOARD, ''));
  } else {
    pushText(EV.CLIPBOARD, '');
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Files dropped on a window (HTML5 drag and drop, File API)
// ---------------------------------------------------------------------------------------------------------------------

function windowAt(e) {
  for (const el of document.elementsFromPoint(e.clientX, e.clientY)) {
    const id = el.closest('[data-wfnt-window]')?.dataset.wfntWindow;
    if (id) {
      return state.windows.get(Number(id));
    }
  }

  return null;
}

function onDragOver(e) {
  if (e.dataTransfer && Array.from(e.dataTransfer.types).includes('Files')) {
    e.preventDefault();
    e.dataTransfer.dropEffect = windowAt(e) ? 'copy' : 'none';
  }
}

async function onDrop(e) {
  e.preventDefault();
  const w = windowAt(e);
  if (!w || !e.dataTransfer) {
    return;
  }

  const [x, y] = local(w, e);
  const list = Array.from(e.dataTransfer.files);
  const first = state.files.length;
  for (const file of list) {
    state.files.push({ name: file.name, data: new Uint8Array(await file.arrayBuffer()) });
  }

  push(EV.FILES, w.id, x, y, first, list.length);
}

/** Downloads files (fonts) into the queue of files; resolves with the index of the first one (-1 for a failure). */
export async function fetchFiles(urls) {
  const first = state.files.length;
  const results = await Promise.all(urls.map(async (url) => {
    try {
      const response = await fetch(url);
      return response.ok ? new Uint8Array(await response.arrayBuffer()) : new Uint8Array(0);
    } catch {
      return new Uint8Array(0);
    }
  }));
  results.forEach((data, i) => state.files.push({ name: urls[i], data }));
  return first;
}

/** The name of a dropped file. */
export function fileName(index) {
  return state.files[index]?.name ?? '';
}

/** The bytes of a dropped file (forgotten once read). */
export function fileData(index) {
  const f = state.files[index];
  const data = f ? f.data : new Uint8Array(0);
  if (f) {
    f.data = null;
  }

  return data;
}

/** Whether the page has a transient user activation (a recent click or key): file choosers need one. */
export function hasUserActivation() {
  return !navigator.userActivation || navigator.userActivation.isActive;
}

/**
 * The browser's file chooser (OpenFileDialog). Queues FILESPICKED with the files (read into memory) or a count of -1
 * when the chooser was cancelled. Needs the user activation of the click that opened the dialog (a few seconds).
 */
export function pickFiles(request, accept, multiple) {
  const input = document.createElement('input');
  input.type = 'file';
  input.multiple = !!multiple;
  if (accept) {
    input.accept = accept;
  }

  input.style.display = 'none';
  document.body.appendChild(input);
  let answered = false;
  const answer = async (files) => {
    if (answered) {
      return;
    }

    answered = true;
    input.remove();
    if (!files) {
      push(EV.FILESPICKED, request, 0, -1);
      return;
    }

    const first = state.files.length;
    for (const file of files) {
      state.files.push({ name: file.name, data: new Uint8Array(await file.arrayBuffer()) });
    }

    push(EV.FILESPICKED, request, first, files.length);
    focusInput();
  };
  input.addEventListener('change', () => answer(input.files && input.files.length ? Array.from(input.files) : null));
  input.addEventListener('cancel', () => answer(null));
  input.click();
}

/** Saves bytes as a download (SaveFileDialog). */
/** What the browser says about itself and the page (Browser.Info), as JSON: {ua, url, ref, os, langs, tz, mobile}. */
export function browserInfo() {
  const data = navigator.userAgentData;
  let tz = '';
  try {
    tz = Intl.DateTimeFormat().resolvedOptions().timeZone ?? '';
  } catch {
    // no Intl time zone
  }

  return JSON.stringify({
    ua: navigator.userAgent,
    url: location.href,
    ref: document.referrer,
    os: data?.platform || navigator.platform || '',
    langs: [...(navigator.languages ?? [navigator.language])],
    tz,
    mobile: data ? !!data.mobile : /Mobi|Android|iPhone|iPad/.test(navigator.userAgent),
    caps: [
      ...(typeof navigator.vibrate === 'function' ? ['vibrate'] : []),
      ...(typeof navigator.share === 'function' ? ['share'] : []),
      ...('geolocation' in navigator ? ['geolocation'] : []),
    ],
  });
}

// The application's part of localStorage (Browser.Storage): its keys are prefixed with the application's path, so the
// applications of one site do not share them.
const STORAGE_PREFIX = `winforms-nt:${location.pathname}:`;

function storageOk() {
  try {
    return typeof localStorage !== 'undefined' && localStorage !== null;
  } catch {
    return false;   // blocked (third-party frames, some private modes)
  }
}

export function storageGet(key) {
  return storageOk() ? localStorage.getItem(STORAGE_PREFIX + key) : null;
}

export function storageSet(key, value) {
  if (!storageOk()) {
    return;
  }

  try {
    if (value === null || value === undefined) {
      localStorage.removeItem(STORAGE_PREFIX + key);
    } else {
      localStorage.setItem(STORAGE_PREFIX + key, value);
    }
  } catch (error) {
    console.warn('WinForms-NT: localStorage is full or blocked', error);
  }
}

export function storageKeys() {
  const keys = [];
  if (storageOk()) {
    for (let i = 0; i < localStorage.length; i++) {
      const key = localStorage.key(i);
      if (key?.startsWith(STORAGE_PREFIX)) {
        keys.push(key.slice(STORAGE_PREFIX.length));
      }
    }
  }

  return keys;
}

/** The application's entries, for the remote backend's hello (at most `limit` characters of keys and values). */
export function storageSnapshot(limit) {
  const entries = {};
  let size = 0;
  for (const key of storageKeys()) {
    const value = storageGet(key);
    size += key.length + (value?.length ?? 0);
    if (size > limit) {
      break;
    }

    entries[key] = value;
  }

  return entries;
}

/**
 * Browser.EvalAsync: runs a script in the page's global scope (an indirect eval) and resolves with the value of its last
 * statement (awaited when it is a promise) as JSON, or null for undefined.
 */
export async function evalScript(script) {
  const value = await (0, eval)(script);
  if (value === undefined) {
    return null;
  }

  const json = JSON.stringify(value);
  if (json === undefined) {
    throw new Error(`The value of the script cannot be returned (${typeof value}).`);
  }

  return json;
}

export function download(name, data, type) {
  const url = URL.createObjectURL(new Blob([data.slice()], { type: type || 'application/octet-stream' }));
  const a = document.createElement('a');
  a.href = url;
  a.download = name;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 30000);
}

export function filesDone() {
  if (state.files.every((f) => f.data === null)) {
    state.files = [];
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Web views: iframes in the window's element (BrowserWebView)
// ---------------------------------------------------------------------------------------------------------------------

const views = new Map();

function sameOrigin(frame) {
  try {
    return !!frame.contentWindow.document;
  } catch {
    return false;
  }
}

function bridge(view) {
  const frame = view.frame;
  if (!sameOrigin(frame)) {
    return;
  }

  const win = frame.contentWindow;
  win.__wfntPostMessage = (message) => pushView(view.id, 2, String(message));
  for (const script of view.scripts) {
    try {
      win.eval(script);
    } catch (e) {
      console.warn('WinForms-NT web view script', e);
    }
  }

  win.document.addEventListener('focusin', () => pushView(view.id, 4, ''));
  const title = win.document.querySelector('title') ?? win.document.head;
  if (title) {
    new MutationObserver(() => pushView(view.id, 3, win.document.title)).observe(title, { childList: true, subtree: true, characterData: true });
  }
}

function pushView(id, kind, text, extra = '', ok = 1) {
  state.texts.push(text);
  state.texts.push(extra);
  push(EV.WEBVIEW, id, kind, state.texts.length - 2, state.texts.length - 1, ok);
}

export function webviewCreate(windowId, id) {
  const w = state.windows.get(windowId);
  const frame = document.createElement('iframe');
  Object.assign(frame.style, { position: 'absolute', border: '0', left: '0px', top: '0px', width: '0px', height: '0px', background: 'white' });
  frame.setAttribute('allow', 'fullscreen; clipboard-read; clipboard-write; autoplay');
  const view = { id, frame, scripts: [] };
  frame.addEventListener('load', () => {
    bridge(view);
    let url = '';
    let title = '';
    if (sameOrigin(frame)) {
      url = frame.contentWindow.location.href;
      title = frame.contentWindow.document.title;
    }

    pushView(id, 1, url, title, 1);
  });
  views.set(id, view);
  (w ? w.el : state.desktop).appendChild(frame);
}

export function webviewDestroy(id) {
  views.get(id)?.frame.remove();
  views.delete(id);
}

export function webviewBounds(id, x, y, width, height) {
  const v = views.get(id);
  if (v) {
    Object.assign(v.frame.style, { left: `${x}px`, top: `${y}px`, width: `${width}px`, height: `${height}px` });
    v.box = { x, y, width, height };
  }
}

/** Clips the view to a rectangle of the window (CSS pixels), or not at all. */
export function webviewClip(id, clip, x, y, width, height) {
  const v = views.get(id);
  if (v) {
    const b = v.box ?? { x: 0, y: 0, width: 0, height: 0 };
    v.frame.style.clipPath = clip
      ? `inset(${Math.max(0, y - b.y)}px ${Math.max(0, b.x + b.width - (x + width))}px ${Math.max(0, b.y + b.height - (y + height))}px ${Math.max(0, x - b.x)}px)`
      : '';
  }
}

export function webviewVisible(id, visible) {
  const v = views.get(id);
  if (v) {
    v.frame.style.display = visible ? 'block' : 'none';
  }
}

export function webviewFocus(id) {
  views.get(id)?.frame.focus();
}

export function webviewReleaseFocus() {
  focusInput();
}

export function webviewNavigate(id, url) {
  const v = views.get(id);
  if (v) {
    v.frame.removeAttribute('srcdoc');
    v.frame.src = url;
  }
}

export function webviewHtml(id, html) {
  const v = views.get(id);
  if (v) {
    v.frame.srcdoc = html;
  }
}

export function webviewReload(id) {
  const v = views.get(id);
  if (v) {
    if (sameOrigin(v.frame)) {
      v.frame.contentWindow.location.reload();
    } else {
      v.frame.src = v.frame.src;
    }
  }
}

export function webviewStop(id) {
  const v = views.get(id);
  if (v && sameOrigin(v.frame)) {
    v.frame.contentWindow.stop();
  }
}

/** Runs a script in a document of the application's origin; the result as JSON ("null" for undefined). Throws otherwise. */
export function webviewEval(id, script) {
  const v = views.get(id);
  const result = v.frame.contentWindow.eval(script);
  return result === undefined ? 'null' : JSON.stringify(result);
}

export function webviewScripts(id, scripts) {
  const v = views.get(id);
  if (v) {
    v.scripts = scripts;
  }
}

export function webviewPost(id, message) {
  const v = views.get(id);
  if (!v) {
    return;
  }

  if (sameOrigin(v.frame) && typeof v.frame.contentWindow.__wfntReceiveMessage === 'function') {
    v.frame.contentWindow.__wfntReceiveMessage(message);
  } else {
    v.frame.contentWindow.postMessage(message, '*');
  }
}

// Pages of another origin can still talk to the application: parent.postMessage({ wfnt: message }, '*').
window.addEventListener('message', (e) => {
  for (const v of views.values()) {
    if (e.source === v.frame.contentWindow && e.data && typeof e.data === 'object' && 'wfnt' in e.data) {
      pushView(v.id, 2, String(e.data.wfnt));
    }
  }
});


// ---------------------------------------------------------------------------------------------------------------------
// Media: hidden <video> elements whose frames are copied for MediaPlayerView (BrowserMediaPlayer)
// ---------------------------------------------------------------------------------------------------------------------

const media = new Map();

function pushMedia(id, kind, text = '', width = 0, height = 0) {
  state.texts.push(text);
  push(EV.MEDIA, id, kind, state.texts.length - 1, width, height);
}

export function mediaCreate(id) {
  const video = document.createElement('video');
  video.playsInline = true;
  video.preload = 'auto';
  video.crossOrigin = 'anonymous';
  Object.assign(video.style, { position: 'fixed', width: '1px', height: '1px', opacity: '0', pointerEvents: 'none', left: '-10px', top: '-10px' });
  document.body.appendChild(video);
  const m = { id, video, canvas: null, context: null, pixels: null, url: null, rate: 0, frameRequested: false };
  video.addEventListener('loadeddata', () => {
    pushMedia(id, 1);
    grab(m);
  });
  video.addEventListener('ended', () => pushMedia(id, 2));
  video.addEventListener('error', () => pushMedia(id, 3, video.error ? `${video.error.code} ${video.error.message}` : 'error'));
  video.addEventListener('waiting', () => pushMedia(id, 4));
  video.addEventListener('playing', () => pushMedia(id, 5));
  video.addEventListener('seeked', () => grab(m));
  media.set(id, m);
}

function watchFrames(m) {
  if (m.frameRequested || !m.video.requestVideoFrameCallback) {
    return;
  }

  m.frameRequested = true;
  m.video.requestVideoFrameCallback(() => {
    m.frameRequested = false;
    grab(m);
    if (!m.video.paused) {
      watchFrames(m);
    }
  });
}

// Copies the current frame into the RGBA buffer read by mediaFramePixels and queues a frame event.
function grab(m) {
  const v = m.video;
  const w = v.videoWidth;
  const h = v.videoHeight;
  if (!w || !h) {
    return;
  }

  if (!m.canvas || m.canvas.width !== w || m.canvas.height !== h) {
    m.canvas = new OffscreenCanvas(w, h);
    m.context = m.canvas.getContext('2d', { willReadFrequently: true });
  }

  m.context.drawImage(v, 0, 0, w, h);
  m.pixels = m.context.getImageData(0, 0, w, h).data;
  pushMedia(m.id, 6, '', w, h);
}

export function mediaDestroy(id) {
  const m = media.get(id);
  if (m) {
    m.video.pause();
    m.video.removeAttribute('src');
    m.video.load();
    m.video.remove();
    if (m.url) {
      URL.revokeObjectURL(m.url);
    }

    media.delete(id);
  }
}

export function mediaOpen(id, url) {
  const m = media.get(id);
  if (m) {
    m.video.src = url;
    m.video.load();
  }
}

export function mediaOpenBytes(id, data, type) {
  const m = media.get(id);
  if (m) {
    if (m.url) {
      URL.revokeObjectURL(m.url);
    }

    m.url = URL.createObjectURL(new Blob([data.slice()], type ? { type } : {}));
    m.video.src = m.url;
    m.video.load();
  }
}

export function mediaClose(id) {
  const m = media.get(id);
  if (m) {
    m.video.pause();
    m.video.removeAttribute('src');
    m.video.load();
  }
}

export function mediaRate(id, rate) {
  const m = media.get(id);
  if (!m) {
    return;
  }

  m.rate = rate;
  if (rate <= 0) {
    m.video.pause();
    return;
  }

  m.video.playbackRate = rate;
  m.video.play().then(() => watchFrames(m)).catch(() => {
    // No user activation for sound: play muted rather than not at all.
    m.video.muted = true;
    m.video.play().then(() => watchFrames(m)).catch((e) => pushMedia(id, 3, e.message));
  });
}

export function mediaSeek(id, seconds) {
  const m = media.get(id);
  if (m) {
    m.video.currentTime = seconds;
  }
}

export function mediaVolume(id, volume) {
  const m = media.get(id);
  if (m) {
    m.video.volume = volume;
  }
}

export function mediaInfo(id) {
  const m = media.get(id);
  if (!m) {
    return [0, 0, 0, 0, 0, 0];
  }

  const v = m.video;
  const buffered = v.buffered.length ? v.buffered.end(v.buffered.length - 1) : 0;
  return [v.currentTime || 0, v.duration || 0, v.videoWidth || 0, v.videoHeight || 0, v.readyState < 3 && !v.paused ? 1 : 0, v.duration ? Math.min(1, buffered / v.duration) : 0];
}

export function mediaFramePixels(id) {
  const m = media.get(id);
  return m && m.pixels ? new Uint8Array(m.pixels.buffer, m.pixels.byteOffset, m.pixels.byteLength) : new Uint8Array(0);
}

// ---------------------------------------------------------------------------------------------------------------------
// Misc
// ---------------------------------------------------------------------------------------------------------------------

export function openUri(uri) {
  window.open(uri, '_blank', 'noopener');
}

export function beep() {
  try {
    const ctx = new (window.AudioContext || window.webkitAudioContext)();
    const o = ctx.createOscillator();
    o.frequency.value = 880;
    o.connect(ctx.destination);
    o.start();
    o.stop(ctx.currentTime + 0.08);
  } catch {
  }
}

export function now() {
  return performance.now();
}

export function log(text) {
  console.log(text);
}
