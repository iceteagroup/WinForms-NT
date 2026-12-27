// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// The page of the remote backend (System.Windows.Forms.Remote, docs/REMOTE.md): the application runs on a server, this
// script shows it. Started from the browser backend's winforms-nt.js and kept separate from it.
//
// - Windows: every top-level surface (form, menu, tooltip) is a <canvas> absolutely positioned in a desktop <div> that
//   fills the page; the browser composes them (z-order, moves and opacity cost no repaint).
// - Pixels: the server's frames are drawn into the canvases by winforms-nt-remote.js (surface()).
// - Input: DOM events are queued here as numbers (eight per event) and sent to the server by winforms-nt-remote.js
//   (setListener, takeEvents, takeTexts).
// - Calls: the server calls the exported functions below (createWindow, setBounds, setCursor, setTextInput...).

import { showDocument, isWorkerDocument } from './remote-webview.js';

const EV = {
  MOVE: 1, DOWN: 2, UP: 3, WHEEL: 4, LEAVE: 5, KEYDOWN: 6, KEYUP: 7, TEXT: 8, COMPOSITION: 9, FRAME: 10,
  RESIZE: 11, SCALE: 12, CLIPBOARD: 13, PAGEFOCUS: 14, FILES: 15, COLORSCHEME: 16, DESKTOPDOWN: 17, CLOSE: 18, WEBVIEW: 19, FILESPICKED: 20, MEDIA: 21, DRAG: 22,
  CLIPBOARDREAD: 23, FLING: 24, FINGER: 26, TEXTEDIT: 27, TEXTSELECT: 28,
  TEXTSCROLL: 29,
};
const SLOT = 8;
const LOG = 'WinForms-NT';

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
  touchUps: 0,         // fingers lifted (the server counts the same: setTextInput)
  keyboardTap: 0,      // the finger lifted that opened the keyboard
  keyboardAskedAt: 0,  // when the keyboard was asked for (touchend asks again within the same tap)
  tapFocused: false,   // the text field got its focus in a tap (Safari: a keyboard can open by inputmode)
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
  dropEffect: 'copy',  // the server's answer to the last drag event (setDropEffect)
  dragging: false,     // files or text from outside are being dragged over the page
  uploadLimit: 40 * 1024 * 1024, // the most the page uploads at once (setUploadLimit)
  status: null,        // shows a text in the page's status line (winforms-nt-remote.js)
  stats: { presents: 0, presentPixels: 0, presentMs: 0, waits: 0 },
  // The last sequence number given to a move, wheel or frame event. It starts from the clock, so a reloaded page
  // counts on from the old one: the server's session remembers the highest number it applied.
  seq: Date.now() >>> 0,
  keyListener: null,   // the page's local scrolling under the keys
  barListener: null,   // and under a dragged scroll bar thumb
};

globalThis.__wfntState = state;

// The events queued are sent by winforms-nt-remote.js, told by the listener.
function wake() {
  if (state.listener) {
    state.listener();
  }
}

function push(type, a = 0, b = 0, c = 0, d = 0, e = 0, f = 0, g = 0) {
  if (state.ended) {
    return;
  }

  state.events.push(type, a, b, c, d, e, f, g);
  wake();
}

/**
 * The remote backend (docs/REMOTE.md, winforms-nt-remote.js): called after each queued event, so that the events are
 * sent to the server, where the application runs.
 */
export function setListener(listener) {
  state.listener = listener;
}

/** What the browser says about itself and the page (Browser.Info): {ua, url, ref, os, langs, tz, mobile}. */
export function browserInfo() {
  const data = navigator.userAgentData;
  let tz = '';
  try {
    tz = Intl.DateTimeFormat().resolvedOptions().timeZone ?? '';
  } catch {
    // no Intl time zone
  }

  return {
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
  };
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
    throw new Error(`The value of the script cannot be sent (${typeof value}).`);
  }

  return json;
}

/** The page's local scrolling under a key (keys, seq) and a dragged scroll bar thumb (kind, window, x, y, seq). */
export function setScrollBarListeners(key, bar) {
  state.keyListener = key;
  state.barListener = bar;
}

/**
 * The remote backend's local scrolling (winforms-nt-remote.js): called with each wheel event before it is queued, with
 * the point in device pixels of the window's surface, the wheel units the server applies (rounded as it rounds them)
 * and the event's sequence number and time (not with Ctrl: a zoom). Moves, wheel and frame events carry a sequence number in their last slot; the server
 * tells which it applied with its scroll regions (RemotePlatform.AppliedInput).
 */
export function setWheelListener(listener) {
  state.wheelListener = listener;
}

/**
 * The remote backend's local scrolling under a finger: called with each event of the primary touch pointer ('down',
 * 'move', 'up', 'cancel'), the point in CSS pixels of the window, the device pixels per CSS pixel and the event's
 * timeStamp (what the server gets for its pans and flings).
 */
export function setTouchListener(listener) {
  state.touchListener = listener;
}

/**
 * The remote backend's local scrolling of a text box under the browser's own text field (setTextMirror): called when the
 * field was scrolled, with the window, a point of the box in its surface and how far the text is scrolled down (device
 * pixels), and the event's sequence number.
 */
export function setTextScrollListener(listener) {
  state.textScrollListener = listener;
}

const touchEvent = (kind, w, e, seq = 0) => {
  if (kind === 'move' && state.otherFingers > 0) {
    return;
  }

  if (e.pointerType === 'touch' && state.touchListener) {
    const [x, y] = local(w, e);
    state.touchListener(kind, w.id, x, y, w.canvas.width / (w.canvas.clientWidth || w.canvas.width), e.timeStamp, seq);
  }
};

/**
 * A step of the fling after a finger (the remote backend): the page runs the fling and the server applies its steps,
 * (dx, dy) CSS pixels of the finger's direction, as it applies the finger's moves. Returns the step's sequence number.
 */
export function pushFling(id, dx, dy) {
  const seq = ++state.seq;
  push(EV.FLING, id, dx, dy, 0, 0, 0, seq);
  return seq;
}

/** The canvas and its 2D context of a window (the remote backend draws its frames there). */
export function surface(id) {
  const w = state.windows.get(id);
  return w ? { canvas: w.canvas, context: w.context } : null;
}

/** How many files are queued (dropped, picked) and not forgotten yet. */
export function fileCount() {
  return state.files.length;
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
export function init() {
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

  // A focus lost (the keyboard closed by the user, another element) is given again in the next tap.
  input.addEventListener('blur', () => {
    state.tapFocused = false;
  });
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
  hookMirror(input);
  input.addEventListener('copy', onCopy);
  input.addEventListener('cut', onCopy);
  input.addEventListener('blur', () => setTimeout(() => {
    if (document.hasFocus() && document.activeElement === document.body) {
      focusInput();
    }
  }, 0));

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
  hookDrops();

  window.addEventListener('resize', () => push(EV.RESIZE, window.innerWidth, window.innerHeight));
  window.addEventListener('beforeunload', onBeforeUnload);
  window.addEventListener('focus', () => push(EV.PAGEFOCUS, 1));
  window.addEventListener('blur', () => push(EV.PAGEFOCUS, 0));
  watchScale();
  const dark = window.matchMedia('(prefers-color-scheme: dark)');
  dark.addEventListener('change', () => push(EV.COLORSCHEME, dark.matches ? 1 : 0));
  focusInput();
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

function focusInput() {
  if (state.input && document.activeElement !== state.input) {
    state.input.focus({ preventScroll: true });
  }
}

/** [width, height, devicePixelRatio, prefers dark (0/1), reduced motion (0/1), touch (0/1)]. */
export function screenInfo() {
  return [
    window.innerWidth, window.innerHeight, window.devicePixelRatio,
    window.matchMedia('(prefers-color-scheme: dark)').matches ? 1 : 0,
    window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 1 : 0,
    window.matchMedia('(pointer: coarse)').matches ? 1 : 0,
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
  el.appendChild(canvas);
  const w = { id, kind, el, canvas, context: canvas.getContext('2d', { alpha: !!transparent }), transparent: !!transparent, image: null, imageBuffer: null, imagePtr: 0, imageW: 0, imageH: 0 };
  state.windows.set(id, w);
  if (kind !== 3) {
    hookPointer(w);
  } else {
    el.style.pointerEvents = 'none';
  }

  state.desktop.appendChild(el);
}

/** The ids of the windows of the page (a client that connects again replaces them with the server's). */
export function windowIds() {
  return [...state.windows.keys()];
}

/** The ids of the web views of the page (as windowIds). */
export function webviewIds() {
  return [...views.keys()];
}

export function destroyWindow(id) {
  const w = state.windows.get(id);
  if (w) {
    w.el.remove();
    state.windows.delete(id);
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
    // A new size clears the canvas: what it showed stays (at its top left) until the window is drawn at the new size, a
    // round trip later for the remote backend (a popup that follows the visible part of the page, which the on-screen
    // keyboard and its suggestions change, went blank at every change).
    let old = null;
    if (w.canvas.width > 0 && w.canvas.height > 0) {
      old = document.createElement('canvas');
      old.width = w.canvas.width;
      old.height = w.canvas.height;
      old.getContext('2d').drawImage(w.canvas, 0, 0);
    }

    w.canvas.width = surfaceWidth;
    w.canvas.height = surfaceHeight;
    blank(w);
    w.image = null;
    if (old) {
      w.context.drawImage(old, 0, 0);
      old.width = 0;
      old.height = 0;
    }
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
 * Marks the window that is the page (the main form in page mode, docs/REMOTE.md): data-page="true" on its element, for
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
    w.canvas.style.cursor = css;
  }
}

export function requestFrame() {
  if (!state.frameRequested) {
    state.frameRequested = true;
    requestAnimationFrame((time) => {
      state.frameRequested = false;
      push(EV.FRAME, time, 0, 0, 0, 0, 0, ++state.seq);
    });
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Pointer
// ---------------------------------------------------------------------------------------------------------------------

// From a press to its release, a window's points are measured from where it was at the press (w.pressed): the server
// moves the window meanwhile (a dragged caption or border, a form that follows the pointer) and the page shows the move
// only a round trip later, so a point measured from where the page shows it would be off by the move not yet shown.
// The server measures the same way (RemotePlatform: PressOrigin).
function local(w, e) {
  const r = w.pressed ?? w.canvas.getBoundingClientRect();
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

/**
 * A finger other than the primary one (the server's recognizer pinches with it, NTTouchInput): kind 0 down, 1 move, 2 up
 * or cancel, with its pointer id.
 */
function otherFinger(w, kind, e) {
  // While two fingers pinch, the page does not scroll under the first one (touchEvent).
  state.otherFingers = Math.max(0, (state.otherFingers ?? 0) + (kind === 0 ? 1 : kind === 2 ? -1 : 0));
  const [x, y] = local(w, e);
  push(EV.FINGER, kind, w.id, x, y, e.pointerId, e.timeStamp, 0);
}

function hookPointer(w) {
  const c = w.canvas;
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
      state.tap = { x: e.clientX, y: e.clientY, time: e.timeStamp, w };
      state.keyboardArmed = false;
      state.keyboardPending = false;
    }

    focusInput();
    c.setPointerCapture(e.pointerId);
    state.capture = w.id;
    const r = w.canvas.getBoundingClientRect();
    w.pressed = { left: r.left, top: r.top };
    const [x, y] = local(w, e);
    const now = performance.now();
    const last = state.lastDown;
    const twice = last.id === w.id && last.button === e.button && now - last.time < 500 && Math.abs(last.x - e.clientX) <= 4 && Math.abs(last.y - e.clientY) <= 4 && last.clicks === 1;
    const clicks = twice ? 2 : 1;
    Object.assign(last, { time: now, x: e.clientX, y: e.clientY, button: e.button, clicks, id: w.id });
    state.buttons = e.buttons;
    state.cursor = { x: e.clientX, y: e.clientY };
    push(EV.DOWN, w.id, x, y, e.button, clicks, pointerKind(e), e.timeStamp);
    if (e.button === 0) {
      const scale = w.canvas.width / (w.canvas.clientWidth || w.canvas.width);
      state.barListener?.('down', w.id, x * scale, y * scale, 0);
    }

    touchEvent('down', w, e);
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
    const seq = ++state.seq;
    push(EV.MOVE, w.id, x, y, e.buttons, pointerKind(e), e.timeStamp, seq);
    if (e.buttons & 1) {
      const scale = w.canvas.width / (w.canvas.clientWidth || w.canvas.width);
      state.barListener?.('move', w.id, x * scale, y * scale, seq);
    }

    touchEvent('move', w, e, seq);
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
    w.pressed = null;
    if (e.pointerType === 'touch') {
      state.touchUps++;
      keyboardOnTouchUp(e, false);
    }

    push(EV.UP, w.id, x, y, e.button, pointerKind(e), e.timeStamp, 0);
    state.barListener?.('up');
    touchEvent('up', w, e);
  });
  // iPhone Safari lets a focus open the keyboard during touchend, not during pointerup in every version: a keyboard asked
  // for by the tap (keyboardOnTouchUp, in pointerup) is asked for again here, in the same gesture.
  c.addEventListener('touchend', () => {
    const input = state.input;
    if (state.keyboardAskedAt && performance.now() - state.keyboardAskedAt < 600 && state.keyboard) {
      state.keyboardAskedAt = 0;
      input.setAttribute('inputmode', state.inputMode);
      input.blur();
      input.focus({ preventScroll: true });
      state.tapFocused = true;
    } else if (appleTouch && input && !state.tapFocused) {
      // The field has the focus by code (the page's start) until a tap gives it: then Safari counts it as the user's, and
      // a keyboard asked for later by an editor focused by code (showKeyboard: by inputmode) opens. Given once, with no
      // keyboard (inputmode as it is: "none" unless one is open).
      input.blur();
      input.focus({ preventScroll: true });
      state.tapFocused = true;
    }
  }, { passive: true });
  c.addEventListener('pointercancel', (e) => {
    if (ignored(e)) {
      otherFinger(w, 2, e);
      return;
    }

    const [x, y] = local(w, e);
    state.capture = 0;
    w.pressed = null;
    if (e.pointerType === 'touch') {
      state.touchUps++;
      keyboardOnTouchUp(e, true);
    }

    push(EV.UP, w.id, x, y, e.button, pointerKind(e), e.timeStamp, 1);
    state.barListener?.('up');
    touchEvent('cancel', w, e);
  });
  c.addEventListener('pointerleave', () => push(EV.LEAVE, w.id));
  c.addEventListener('wheel', (e) => {
    e.preventDefault();
    trackModifiers(e);
    const [x, y] = local(w, e);
    // WHEEL_DELTA units: 120 per notch (a notch scrolls 100 CSS pixels in Chromium, 3 lines elsewhere).
    const unit = e.deltaMode === 1 ? 40 : e.deltaMode === 2 ? 120 * 10 : 1.2;
    const seq = ++state.seq;
    if (state.wheelListener && !e.ctrlKey) {
      const scale = w.canvas.width / (w.canvas.clientWidth || w.canvas.width);
      state.wheelListener(w.id, x * scale, y * scale, Math.round(e.deltaX * unit), Math.round(-e.deltaY * unit), seq, e.timeStamp);
    }

    push(EV.WHEEL, w.id, x, y, e.deltaX * unit, -e.deltaY * unit, 0, seq);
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

  const seq = ++state.seq;
  push(EV.KEYDOWN, keys, e.repeat ? 1 : 0, 0, 0, 0, 0, seq);
  state.keyListener?.(keys, seq);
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

// iPhone and iPad (iPadOS reports a Mac with touch).
const appleTouch = /iP(hone|ad|od)/.test(navigator.userAgent) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);

function showKeyboard(inGesture = true) {
  const input = state.input;
  if (!input) {
    return;
  }

  if (!inGesture && appleTouch && document.activeElement === input) {
    // Outside the user's tap (an editor focused by code: a search that opens): Safari ignores a new focus, but the field
    // keeps the focus from the tap with inputmode "none", and changing its inputmode on the focused field brings the
    // keyboard up.
    input.setAttribute('inputmode', state.inputMode);
    state.keyboard = true;
    state.keyboardMode = state.inputMode;
    return;
  }

  // The tap it opened for (the server's earlier answers do not close it: setTextInput).
  state.keyboardTap = state.touchUps;

  input.setAttribute('inputmode', state.inputMode);
  state.keyboard = true;
  state.keyboardMode = state.inputMode;
  state.keyboardAskedAt = performance.now();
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
export function setTextInput(active, editing, x, y, w, h, touchUps = Infinity) {
  const input = state.input;
  if (!input) {
    return;
  }

  // Decided before the server saw the tap that opened the keyboard here: the tap decides (a quick tap on a far link
  // lifts before the server's answers to what came before it arrive).
  if (touchUps < state.keyboardTap && state.keyboard && !editing) {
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
      // Focus given by code: Chrome opens the keyboard while the user's activation lasts; Safari by the inputmode of the
      // focused field (showKeyboard). (After a tap that WinForms handled once the finger lifted, the keyboard is already
      // open: keyboardOnTouchUp.)
      showKeyboard(false);
    }
  } else if (!editing && (was || state.keyboard)) {
    hideKeyboard();
  } else if (active) {
    focusInput();
  }
}

/**
 * Where a tap opens the keyboard in window `id` (x, y, width, height in CSS pixels of its canvas, each): the page decides
 * when the finger lifts without the server's answer (armKeyboard), which a quick tap on a far link outlasts.
 */
export function setTextAreas(id, rects) {
  const w = state.windows.get(id);
  if (w) {
    w.textAreas = rects ?? [];
  }
}

/** Whether the point (CSS pixels of the page) is on a text area of window w. */
function onTextArea(w, clientX, clientY) {
  const areas = w?.textAreas;
  if (!areas?.length) {
    return false;
  }

  const r = w.canvas.getBoundingClientRect();
  const x = clientX - r.left;
  const y = clientY - r.top;
  for (let i = 0; i + 3 < areas.length; i += 4) {
    if (x >= areas[i] && y >= areas[i + 1] && x < areas[i] + areas[i + 2] && y < areas[i + 1] + areas[i + 3]) {
      return true;
    }
  }

  return false;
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

// How long the textarea rests after the user scrolled it before the box's own position applies to it: longer than a round
// trip.
const MIRROR_REST_MS = 1000;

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

  state.mirror = { id, x, y, width, height, scroll: [scrollX, scrollY] };
  Object.assign(input.style, {
    width: `${Math.max(1, width)}px`, height: `${Math.max(1, height)}px`, opacity: '1', color: 'transparent',
    webkitTextFillColor: 'transparent', caretColor: 'transparent', background: 'transparent', textShadow: 'none',
    font: `${size}px "${font}"`, lineHeight: `${lineHeight}px`, letterSpacing: 'normal', textAlign: 'start',
    whiteSpace: multiline ? (wrap ? 'pre-wrap' : 'pre') : 'pre', overflowWrap: multiline && wrap ? 'break-word' : 'normal',
    overflow: multiline ? 'auto' : 'hidden', scrollbarWidth: 'none', userSelect: 'text', webkitUserSelect: 'text',
    webkitTouchCallout: 'default', touchAction: 'pan-x pan-y', direction: rtl ? 'rtl' : 'ltr', outline: 'none',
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
  applyMirrorScroll();
}

/**
 * Scrolls the textarea to where the box is. While the user scrolls the textarea, the box follows it a round trip later:
 * its position waits until the textarea has rested.
 */
function applyMirrorScroll() {
  const input = state.input;
  clearTimeout(state.mirrorScrollTimer);
  if (!state.mirror) {
    return;
  }

  const rest = MIRROR_REST_MS - (performance.now() - (state.mirrorScrolled ?? -MIRROR_REST_MS));
  if (rest > 0) {
    state.mirrorScrollTimer = setTimeout(applyMirrorScroll, rest);
    return;
  }

  const [x, y] = state.mirror.scroll;
  if (input.scrollLeft !== x || input.scrollTop !== y) {
    input.scrollLeft = x;
    input.scrollTop = y;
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
  state.mirrorScrolled = performance.now();
  const seq = ++state.seq;
  push(EV.TEXTSCROLL, Math.round(input.scrollLeft), Math.round(input.scrollTop), 0, 0, 0, 0, seq);
  const m = state.mirror;
  const canvas = state.windows.get(m.id)?.canvas;
  if (state.textScrollListener && canvas && (!last || last[1] !== input.scrollTop)) {
    const scale = canvas.width / (canvas.clientWidth || canvas.width);
    state.textScrollListener(m.id, (m.x + m.width / 2) * scale, (m.y + m.height / 2) * scale, input.scrollTop * scale, seq);
  }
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
  // The server's answer to the touch (armKeyboard), or, when it has not come yet, where the page knows text is taken.
  const armed = state.keyboardArmed || onTextArea(tap?.w, e.clientX, e.clientY);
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
 * Reads the system clipboard for a paste without the paste key (Edit > Paste, a context menu): the browser asks the user
 * for the permission once (and needs the page to have the focus). The answer is CLIPBOARDREAD: the text, the server's
 * request, and whether it could be read (0: no permission, no focus, no Clipboard API; the server keeps what it has).
 */
export function clipboardRefresh(request) {
  const answer = (text, ok) => pushText(EV.CLIPBOARDREAD, text, request, ok ? 1 : 0);
  try {
    if (!navigator.clipboard || !navigator.clipboard.readText || !document.hasFocus()) {
      answer('', false);
      return;
    }

    navigator.clipboard.readText().then((text) => {
      state.clipboardText = text ?? '';
      answer(text ?? '', true);
    }, () => answer('', false));
  } catch {
    answer('', false);
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Files and text dragged onto the page from the user's computer (HTML5 drag and drop, File API): RemotePlatform gives
// the drag to the window under the pointer (its control's DragEnter, DragOver, DragLeave) and answers with the effect
// the control chose, the drop cursor (setDropEffect). While dragging, a page cannot read what is dragged (only that it
// is files or text): the server announces the formats with no data yet. At the drop the files are read and sent like
// picked ones (fileName, fileData), then FILES tells where and which (and the dropped text).
// ---------------------------------------------------------------------------------------------------------------------

function windowAt(e) {
  for (const el of document.elementsFromPoint(e.clientX, e.clientY)) {
    const id = (el.dataset && el.dataset.wfntWindow) || (el.parentElement && el.parentElement.dataset.wfntWindow);
    if (id) {
      return state.windows.get(Number(id));
    }
  }

  return null;
}

// What is dragged: 1 files, 2 text (0: nothing the application takes).
function dragKinds(e) {
  const types = e.dataTransfer ? Array.from(e.dataTransfer.types) : [];
  return (types.includes('Files') ? 1 : 0) | (types.includes('text/plain') ? 2 : 0);
}

// The effects the source allows, as DragDropEffects (1 copy, 2 move, 4 link).
const ALLOWED = { none: 0, copy: 1, move: 2, link: 4, copyMove: 3, copyLink: 5, linkMove: 6, all: 7, uninitialized: 7 };

function dragAllowed(e) {
  const allowed = e.dataTransfer ? ALLOWED[e.dataTransfer.effectAllowed] : undefined;
  return allowed === undefined ? 7 : allowed;
}

// DragEventArgs.KeyState: the left button (it holds the drag) and the modifier keys.
function dragKeys(e) {
  return 1 | (e.shiftKey ? 4 : 0) | (e.ctrlKey ? 8 : 0) | (e.altKey ? 32 : 0);
}

function hookDrops() {
  // Over the page (and anywhere else in it): a drop never navigates the browser to the dropped file.
  document.addEventListener('dragover', (e) => {
    const kinds = dragKinds(e);
    if (!kinds || state.ended) {
      return;
    }

    e.preventDefault();
    if (!state.dragging) {
      // A new drag: copy until the server answers otherwise.
      state.dragging = true;
      state.dropEffect = 'copy';
    }

    // The answer of the server to an earlier drag event: what the control under the pointer accepts.
    e.dataTransfer.dropEffect = state.dropEffect;
    const w = windowAt(e);
    const id = w ? w.id : 0;
    const [x, y] = w ? local(w, e) : [e.clientX, e.clientY];
    const n = state.events.length;
    if (n >= SLOT && state.events[n - SLOT] === EV.DRAG && state.events[n - SLOT + 1] === 0 && state.events[n - SLOT + 2] === id) {
      // Moves over the same window wait together: only the last one is sent.
      state.events[n - SLOT + 3] = x;
      state.events[n - SLOT + 4] = y;
      state.events[n - SLOT + 5] = dragKeys(e);
      wake();
    } else {
      push(EV.DRAG, 0, id, x, y, dragKeys(e), kinds, dragAllowed(e));
    }
  });
  document.addEventListener('dragleave', (e) => {
    // Only when the drag leaves the page (not when it moves from one element to another).
    if (state.dragging && (e.relatedTarget === null || e.clientX <= 0 || e.clientY <= 0 || e.clientX >= window.innerWidth || e.clientY >= window.innerHeight)) {
      state.dragging = false;
      push(EV.DRAG, 2);
    }
  });
  document.addEventListener('drop', onDrop);
}

async function onDrop(e) {
  e.preventDefault();
  state.dragging = false;
  const w = windowAt(e);
  const transfer = e.dataTransfer;
  if (!w || !transfer || state.dropEffect === 'none') {
    // Nothing takes it: nothing is read or sent.
    push(EV.DRAG, 2);
    return;
  }

  const [x, y] = local(w, e);
  const keys = dragKeys(e);
  const list = Array.from(transfer.files || []);
  const text = list.length === 0 ? transfer.getData('text/plain') : '';
  if (tooLarge(list)) {
    push(EV.DRAG, 2);
    return;
  }

  const first = state.files.length;
  await readFiles(list);

  let textIndex = -1;
  if (text) {
    state.texts.push(text);
    textIndex = state.texts.length - 1;
  }

  push(EV.FILES, w.id, x, y, first, state.files.length - first, textIndex, keys);
}

/** The server's answer to the last drag event: copy, move, link or none. */
export function setDropEffect(effect) {
  state.dropEffect = effect || 'none';
}

// ---------------------------------------------------------------------------------------------------------------------
// Uploads: the limit, reading the files, the status line
// ---------------------------------------------------------------------------------------------------------------------

// Files larger together than this show their progress in the status line while they are read.
const PROGRESS_BYTES = 1 << 20;

/** The most the page uploads at once, files picked or dropped together (bytes; the server's limit). */
export function setUploadLimit(bytes) {
  state.uploadLimit = bytes > 0 ? bytes : Infinity;
}

/** Sets the function that shows a text in the page's status line (null hides it; notice: for a few seconds). */
export function setStatusListener(listener) {
  state.status = listener;
}

function status(text, notice = false) {
  if (state.status) {
    state.status(text, notice);
  }
}

export function megabytes(bytes) {
  return `${Math.round(bytes / 104857.6) / 10} MB`;
}

// Files larger together than the limit are not read: the page says so (the dialog is cancelled, nothing is dropped).
function tooLarge(files) {
  const total = files.reduce((sum, file) => sum + file.size, 0);
  if (total <= state.uploadLimit) {
    return false;
  }

  status(`The files are too large to upload: ${megabytes(total)} (at most ${megabytes(state.uploadLimit)}).`, true);
  return true;
}

// Reads files for the server (state.files: fileName, fileData), showing the progress of large ones.
async function readFiles(files) {
  const total = files.reduce((sum, file) => sum + file.size, 0);
  let done = 0;
  const progress = (bytes) => {
    done += bytes;
    if (total > PROGRESS_BYTES) {
      status(`Reading ${files.length === 1 ? files[0].name : `${files.length} files`}… ${Math.min(100, Math.floor((done * 100) / total))}%`);
    }
  };
  progress(0);
  for (const file of files) {
    try {
      state.files.push({ name: file.name, data: await readFile(file, progress) });
    } catch (error) {
      console.error(`${LOG}: ${file.name} could not be read`, error);
    }
  }
}

async function readFile(file, progress) {
  if (!file.stream) {
    const data = new Uint8Array(await file.arrayBuffer());
    progress(data.length);
    return data;
  }

  const chunks = [];
  let length = 0;
  const reader = file.stream().getReader();
  for (;;) {
    const { done, value } = await reader.read();
    if (done) {
      break;
    }

    chunks.push(value);
    length += value.length;
    progress(value.length);
  }

  const data = new Uint8Array(length);
  let offset = 0;
  for (const chunk of chunks) {
    data.set(chunk, offset);
    offset += chunk.length;
  }

  return data;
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

    if (tooLarge(files)) {
      push(EV.FILESPICKED, request, 0, -1);
      return;
    }

    const first = state.files.length;
    await readFiles(files);
    push(EV.FILESPICKED, request, first, state.files.length - first);
    focusInput();
  };
  input.addEventListener('change', () => answer(input.files && input.files.length ? Array.from(input.files) : null));
  input.addEventListener('cancel', () => answer(null));
  input.click();
}

/** Saves bytes as a download (SaveFileDialog). */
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
  if (!win.__wfntInjected) {
    // A document of the page's origin that the server did not write: the bridge and the scripts now (after its own).
    win.__wfntPostMessage = (message) => pushView(view.id, 2, String(message));
    for (const script of view.scripts) {
      try {
        win.eval(script);
      } catch (e) {
        console.warn('WinForms-NT web view script', e);
      }
    }
  }

  win.document.addEventListener('focusin', () => pushView(view.id, 4, ''));
  const title = win.document.querySelector('title') ?? win.document.head;
  if (title) {
    new MutationObserver(() => pushView(view.id, 3, win.document.title)).observe(title, { childList: true, subtree: true, characterData: true });
  }
}

function pushView(id, kind, text, extra = '', ok = 1) {
  state.texts.push(String(text));
  state.texts.push(String(extra));
  push(EV.WEBVIEW, id, kind, state.texts.length - 2, state.texts.length - 1, ok);
}

export function webviewCreate(windowId, id) {
  const w = state.windows.get(windowId);
  const frame = document.createElement('iframe');
  Object.assign(frame.style, { position: 'absolute', border: '0', left: '0px', top: '0px', width: '0px', height: '0px', background: 'white' });
  frame.setAttribute('allow', 'fullscreen; clipboard-read; clipboard-write; autoplay');
  const view = { id, frame, scripts: [] };
  frame.addEventListener('load', () => {
    if (!frame.hasAttribute('src') && !frame.hasAttribute('srcdoc')) {
      return; // the empty document of a new frame
    }

    bridge(view);
    let url = '';
    let title = '';
    if (sameOrigin(frame)) {
      // A document of the application is about:srcdoc to the server, wherever the page shows it from.
      url = frame.contentWindow.location.href;
      url = isWorkerDocument(url) ? 'about:srcdoc' : url;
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

/** A web page (http and https only: the server never shows anything else of this browser). */
export function webviewNavigate(id, url) {
  const v = views.get(id);
  if (v && /^https?:/i.test(url)) {
    v.frame.removeAttribute('srcdoc');
    v.frame.src = url;
  }
}

// The bridge of a document the server wrote (window.__wfntPostMessage) posts here, with the frame element of its view.
window.__wfntWebViewPost = (frame, text) => {
  for (const v of views.values()) {
    if (v.frame === frame) {
      pushView(v.id, 2, text);
    }
  }
};

/**
 * An HTML document of the application, with the bridge and the scripts first in it, so that they run before its own
 * (after its doctype: a script before it would put the document in quirks mode).
 */
export function webviewHtml(id, html) {
  const v = views.get(id);
  if (v) {
    const escape = (script) => script.replace(/<\/script/gi, '<\\/script');
    let prefix = '<script>window.__wfntInjected=true;window.__wfntPostMessage=function(m){try{parent.__wfntWebViewPost(window.frameElement,String(m));}catch(e){}};</script>';
    for (const script of v.scripts) {
      prefix += `<script>${escape(script)}</script>`;
    }

    const doctype = /^\s*<!doctype[^>]*>/i.exec(html);
    showDocument(v.frame, doctype ? html.slice(0, doctype[0].length) + prefix + html.slice(doctype[0].length) : prefix + html);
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

/**
 * Runs a script in a document of the application's origin and answers (event 5: the result as JSON, "null" for
 * undefined, and the request; ok 1, 0 when the script threw: its message, 2 for a document of another origin).
 */
export function webviewEval(id, request, script) {
  const v = views.get(id);
  if (!v || !sameOrigin(v.frame)) {
    pushView(id, 5, '', String(request), 2);
    return;
  }

  let json = 'null';
  let ok = 1;
  try {
    const result = v.frame.contentWindow.eval(script);
    try {
      json = result === undefined ? 'null' : (JSON.stringify(result) ?? 'null');
    } catch {
      json = 'null';
    }
  } catch (e) {
    json = String(e && e.message ? e.message : e);
    ok = 0;
  }

  pushView(id, 5, json, String(request), ok);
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
