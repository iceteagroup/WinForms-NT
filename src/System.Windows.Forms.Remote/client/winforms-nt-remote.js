// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// The display client of the remote backend (System.Windows.Forms.Remote, docs/REMOTE.md): the application runs on the
// server; this page shows it, with winforms-nt.js (the windows, the input), over a WebSocket.
//
// - Calls: the server sends {"c": function, "a": arguments}, a call of winforms-nt.js (createWindow, setBounds,
//   setCursor, setTextInput...).
// - Pixels: binary frames of 64x64 tiles (a color, the tile XOR-ed with what the window shows, or the tile) and of
//   rows that moved (a scroll: a copy of rows the window shows), deflated; applied to a copy of each window's pixels,
//   then to its canvas. Every frame is acknowledged: the server sends the next ones only then, so a slow link gets
//   fewer frames instead of a queue.
// - Local scrolling: the wheel and a finger move the pixels of a panel, a list or a grid here at once
//   (remote-scroll.js).
// - Input: the events winforms-nt.js queues (the numbers RemotePlatform reads) are sent as they come.
// - The connection: the session survives a lost connection; this page connects again and gets everything back.
// - The key: every message to the server is signed with this tab's key (remote-key.js), which the session is bound
//   to; a page without it cannot use the session.

import * as wf from './winforms-nt.js';
import { ClientKey, policy } from './remote-key.js';
import { createLocalScrolling } from './remote-scroll.js';

const OP_SOLID = 1;
const OP_XOR = 2;
const OP_COPY = 3;
const OP_RAW = 4;
// Set on OP_RAW and OP_XOR: the tile's pixels are a palette (a count less one, then that many RGBA colors) and an index
// per pixel, instead of the RGBA pixels.
const OP_INDEXED = 0x80;
// The scroll regions of the window as of the frame's pixels (RemoteFrames.OpRegions): local scrolling.
const OP_REGIONS = 5;
const LONG_PRESS_MS = 450;     // a finger held still this long, then moved, is a mouse drag (NTTouchInput)
const STOPPED_AFTER = 40;      // no move this long before the lift: no fling (NTVelocityTracker)
// Uploads larger than this show their progress in the status line.
const PROGRESS_BYTES = 1 << 20;
// The broker's routing id of this tab's session (not a credential: the key is), and the id of this tab's key.
const SESSION_KEY = 'winforms-nt-session';
const KEY_ID = 'winforms-nt-key';
const CLOSE_REFUSED = 4401;
const CLOSE_REPLACED = 4403;
const CLOSE_ENDED = 4404;

const params = new URLSearchParams(location.search);
const token = params.get('token');
const images = new Map();   // window id -> { width, height, data: Uint8ClampedArray, image: ImageData }
const clientKey = new ClientKey(KEY_ID);
let socket = null;
let ended = false;
let opened = false;
let leaving = false;
let retries = 0;
let brokered = false;   // served by winforms-nt serve (it sent __session)
let keyAccepted = false;   // the server took this key (it sent the page's state)
let leaveText = null;   // the leave, signed ahead of time for this connection
let sentFiles = 0;
let flushScheduled = false;
let frames = Promise.resolve();
let statusBox = null;
let statusKind = '';   // what the status line shows: connection, upload, notice
let noticeTimer = 0;

// The calls the server may make (the functions of winforms-nt.js that the browser backend calls without a result),
// some adapted: bytes arrive as base64, and a few need the remote client's own state.
const calls = {
  // Browser.EvalAsync: the script's value as JSON, or why it failed, in a signed "eval" message.
  evalScript: (id, script) => {
    wf.evalScript(script).then(
      (value) => send(socket, { t: 'eval', id, ok: true, v: value }),
      (error) => send(socket, { t: 'eval', id, ok: false, e: String(error?.message ?? error) }));
  },
  storageSet: wf.storageSet,
  createWindow: wf.createWindow,
  destroyWindow: (id) => {
    images.delete(id);
    scrolling.forget(id);
    wf.destroyWindow(id);
  },
  setBounds: (id, x, y, width, height, surfaceWidth, surfaceHeight) => {
    wf.setBounds(id, x, y, width, height, surfaceWidth, surfaceHeight);
    const image = images.get(id);
    if (!image || image.width !== surfaceWidth || image.height !== surfaceHeight) {
      // A new size: the server clears its copy of the window and sends it again whole, as differences from a blank
      // picture, so the page's copy starts blank too (the canvas keeps showing what it had: winforms-nt.js, setBounds).
      const data = new Uint8ClampedArray(surfaceWidth * surfaceHeight * 4);

      images.set(id, { width: surfaceWidth, height: surfaceHeight, data, image: new ImageData(data, surfaceWidth, surfaceHeight) });
    }
  },
  setVisible: wf.setVisible,
  setOpacity: wf.setOpacity,
  setZOrder: wf.setZOrder,
  setTextAreas: wf.setTextAreas,
  setTitle: wf.setTitle,
  setPage: wf.setPage,
  setFavicon: wf.setFavicon,
  setCursor: wf.setCursor,
  requestFrame: wf.requestFrame,
  setTextInput: wf.setTextInput,
  armKeyboard: wf.armKeyboard,
  setTextInputOptions: wf.setTextInputOptions,
  setTextMirror: wf.setTextMirror,
  clipboardWriteText: wf.clipboardWriteText,
  clipboardWritePng: (png) => wf.clipboardWritePng(fromBase64(png)),
  clipboardRefresh: wf.clipboardRefresh,
  setDropEffect: wf.setDropEffect,
  openUri: (uri) => {
    // Only web pages and mail: the server never opens anything else in this browser.
    if (/^(https?:|mailto:)/i.test(uri)) {
      wf.openUri(uri);
    }
  },
  beep: wf.beep,
  pickFiles: (request, accept, multiple) => {
    if (navigator.userActivation && !navigator.userActivation.isActive) {
      // The click that opened the dialog reached the server too late for the browser to count it: ask for one more.
      askForClick('Choose a file to upload', () => wf.pickFiles(request, accept, multiple), () => wf.pickFiles(request, accept, multiple));
      return;
    }

    wf.pickFiles(request, accept, multiple);
  },
  setUploadLimit: wf.setUploadLimit,
  notice: (text) => pageStatus(text, true),
  download: (name, data, type) => wf.download(name, fromBase64(data), type),
  filesDone: () => {
    wf.filesDone();
    if (wf.fileCount() === 0) {
      sentFiles = 0;
    }
  },
  endApplication: (text, exitUrl) => {
    ended = true;
    sessionStorage.removeItem(SESSION_KEY);
    clientKey.forget();
    hideStatus();
    wf.endApplication(text || 'The application has ended. You can close this tab.', exitUrl);
    socket?.close();
  },
  webviewCreate: wf.webviewCreate,
  webviewDestroy: wf.webviewDestroy,
  webviewBounds: wf.webviewBounds,
  webviewClip: wf.webviewClip,
  webviewVisible: wf.webviewVisible,
  webviewFocus: wf.webviewFocus,
  webviewReleaseFocus: wf.webviewReleaseFocus,
  webviewNavigate: wf.webviewNavigate,
  webviewHtml: wf.webviewHtml,
  webviewReload: wf.webviewReload,
  webviewStop: wf.webviewStop,
  webviewEval: wf.webviewEval,
  webviewScripts: wf.webviewScripts,
  webviewPost: wf.webviewPost,
  // The broker (winforms-nt serve): the key that resumes this session after a lost connection or a reload.
  __session: (key) => {
    brokered = true;
    sessionStorage.setItem(SESSION_KEY, key);
  },
};

function fromBase64(text) {
  const binary = atob(text || '');
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) {
    bytes[i] = binary.charCodeAt(i);
  }

  return bytes;
}

function toBase64(bytes) {
  let binary = '';
  for (let i = 0; i < bytes.length; i += 0x8000) {
    binary += String.fromCharCode.apply(null, bytes.subarray(i, i + 0x8000));
  }

  return btoa(binary);
}

// ---------------------------------------------------------------------------------------------------------------------
// The connection
// ---------------------------------------------------------------------------------------------------------------------

function address() {
  const query = new URLSearchParams();
  if (token) {
    query.set('token', token);
  }

  const session = sessionStorage.getItem(SESSION_KEY);
  if (session) {
    query.set('session', session);
  }

  const text = query.toString();
  return `${location.protocol === 'https:' ? 'wss:' : 'ws:'}//${location.host}${location.pathname.replace(/[^/]*$/, '')}ws${text ? `?${text}` : ''}`;
}

// The browser's languages, time zone and hour cycle: the application's culture and time zone when it starts.
function locale() {
  const result = { languages: Array.from(navigator.languages || [navigator.language]).filter(Boolean) };
  try {
    result.timeZone = Intl.DateTimeFormat().resolvedOptions().timeZone;
    result.hourCycle = new Intl.DateTimeFormat(undefined, { hour: 'numeric' }).resolvedOptions().hourCycle;
  } catch {
    // No Intl: the languages only.
  }

  return result;
}

// Opens this tab's key, or makes one (a new key: a new session), then connects. Without Web Crypto (not HTTPS) the
// page connects only when its server does not require keys.
async function start() {
  let created = false;
  try {
    created = await clientKey.open();
  } catch (error) {
    console.error('WinForms-NT: no key', error);
  }

  if (!clientKey.active && policy() === 'required') {
    endPage('This application needs a secure connection (HTTPS).');
    return;
  }

  if (created) {
    sessionStorage.removeItem(SESSION_KEY);
  }

  connect();
}

function connect() {
  showStatus(opened ? 'Reconnecting…' : 'Connecting…');
  const ws = new WebSocket(address());
  const started = performance.now();
  ws.binaryType = 'arraybuffer';
  socket = ws;
  ws.onopen = () => {
    retries = 0;
    opened = true;
    // Connecting took two round trips: on a slow connection, local scrolls wait that long for their frames.
    scrolling.roundTripMs = performance.now() - started;
    hideStatus();
    // The server sends its whole state again: the windows and web views of the previous connection go (some may be
    // gone since), or they would be there twice.
    for (const id of wf.webviewIds()) {
      wf.webviewDestroy(id);
    }

    for (const id of wf.windowIds()) {
      calls.destroyWindow(id);
    }

    // The application's localStorage goes with the hello (Browser.Storage: the server keeps a copy).
    const hello = { t: 'hello', v: 1, screen: wf.screenInfo(), locale: locale(), browser: wf.browserInfo(), storage: wf.storageSnapshot(48 * 1024) };
    if (clientKey.active) {
      hello.key = clientKey.jwk;
      hello.sid = clientKey.sid;
    }

    send(ws, hello);
    // The page that unloads cannot wait for a signature: its leave is signed now.
    leaveText = null;
    const leave = JSON.stringify({ t: 'leave' });
    if (clientKey.active) {
      clientKey.presign(leave).then((text) => {
        if (socket === ws) {
          leaveText = text;
        }
      }, (error) => console.error('WinForms-NT: the leave could not be signed', error));
    } else {
      leaveText = leave;
    }

    flush();
  };
  ws.onmessage = (e) => {
    if (typeof e.data === 'string') {
      const message = JSON.parse(e.data);
      if (message.c !== '__session') {
        keyAccepted = true;
      }

      run(message);
    } else {
      const data = e.data;
      frames = frames.then(() => applyFrame(data)).catch((error) => console.error('WinForms-NT: a frame failed', error));
    }
  };
  ws.onclose = (e) => {
    if (socket !== ws || ended || leaving) {
      return;
    }

    socket = null;
    if (e.code === CLOSE_REFUSED) {
      // The application refused this page's key (another browser has the session, or the key is not the session's):
      // under winforms-nt serve this tab starts a session of its own; an application that serves itself has only the one.
      const again = brokered && keyAccepted;
      sessionStorage.removeItem(SESSION_KEY);
      keyAccepted = false;
      clientKey.forget().then(() => {
        if (again) {
          start();
        } else {
          endPage(e.reason || 'This application is open in another browser.');
        }
      });
      return;
    }

    if (e.code === CLOSE_REPLACED || e.code === CLOSE_ENDED) {
      // Another window took the session over (it has the key: a duplicated tab), or the session is unknown or ended.
      sessionStorage.removeItem(SESSION_KEY);
      if (e.code === CLOSE_ENDED) {
        clientKey.forget();
      } else {
        sessionStorage.removeItem(KEY_ID);
      }

      endPage(e.reason || 'The session has ended.');
      return;
    }

    const delay = Math.min(10000, 500 * 2 ** retries++);
    showStatus(e.reason ? `${e.reason} Reconnecting…` : 'The connection was lost. Reconnecting…');
    setTimeout(connect, delay);
  };
}

// The end: the page says why, and does not connect again.
function endPage(text) {
  ended = true;
  hideStatus();
  wf.endApplication(text, '');
}

/**
 * Sends a message (signed, when the page has a key) on a socket, if it is still this page's open socket by then.
 * Resolves when it is handed to the socket. The messages go out in the order of the calls.
 */
function send(ws, message) {
  const json = JSON.stringify(message);
  const deliver = (text) => {
    if (socket === ws && ws.readyState === WebSocket.OPEN && !leaving) {
      ws.send(text);
      return true;
    }

    return false;
  };
  if (!clientKey.active) {
    return Promise.resolve(deliver(json));
  }

  return clientKey.sign(json).then(deliver, (error) => {
    console.error('WinForms-NT: a message could not be signed', error);
    return false;
  });
}

function run(message) {
  const fn = calls[message.c];
  if (!fn) {
    console.warn(`WinForms-NT: unknown call ${message.c}`);
    return;
  }

  try {
    fn(...(message.a ?? []));
  } catch (error) {
    console.error(`WinForms-NT: ${message.c} failed`, error);
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Frames
// ---------------------------------------------------------------------------------------------------------------------

async function inflate(bytes) {
  const stream = new Blob([bytes]).stream().pipeThrough(new DecompressionStream('deflate-raw'));
  return new Uint8Array(await new Response(stream).arrayBuffer());
}

async function applyFrame(buffer) {
  const view = new DataView(buffer);
  const sequence = view.getUint32(0, true);
  const id = view.getUint32(4, true);
  const width = view.getUint16(8, true);
  const height = view.getUint16(10, true);
  const ops = await inflate(new Uint8Array(buffer, 12));
  const image = images.get(id);
  const target = wf.surface(id);

  // A frame for a size the window no longer has (it was resized meanwhile) is dropped: the server sends it again.
  if (image && target && image.width === width && image.height === height) {
    const data = image.data;
    const ov = new DataView(ops.buffer, ops.byteOffset, ops.byteLength);
    let p = 0;
    while (p < ops.length) {
      const op = ops[p];
      if (op === OP_REGIONS) {
        p = scrolling.readRegions(id, ops, ov, p);
        continue;
      }

      const x = ov.getUint16(p + 1, true);
      const y = ov.getUint16(p + 3, true);
      const w = ov.getUint16(p + 5, true);
      const h = ov.getUint16(p + 7, true);
      p += 9;
      if (op === OP_COPY) {
        // Rows that moved (a scroll): copied within the picture the client has, as the server did to its copy of it.
        const from = ov.getUint16(p, true);
        p += 2;
        const stride = width * 4;
        for (let i = 0; i < h; i++) {
          const row = from > y ? i : h - 1 - i;
          const source = (from + row) * stride + x * 4;
          data.copyWithin((y + row) * stride + x * 4, source, source + w * 4);
        }
      } else if (op === OP_SOLID) {
        const r = ops[p];
        const g = ops[p + 1];
        const b = ops[p + 2];
        const a = ops[p + 3];
        for (let row = 0; row < h; row++) {
          let o = ((y + row) * width + x) * 4;
          for (let i = 0; i < w; i++, o += 4) {
            data[o] = r;
            data[o + 1] = g;
            data[o + 2] = b;
            data[o + 3] = a;
          }
        }

        p += 4;
      } else if ((op & 0x7f) === OP_RAW || (op & 0x7f) === OP_XOR) {
        // The tile's RGBA pixels: as they come, or expanded from the palette.
        let pixels = ops;
        let q = p;
        if (op & OP_INDEXED) {
          const count = ops[p] + 1;
          const palette = new Uint32Array(ops.slice(p + 1, p + 1 + count * 4).buffer);
          const indices = ops.subarray(p + 1 + count * 4, p + 1 + count * 4 + w * h);
          const expanded = new Uint32Array(w * h);
          for (let i = 0; i < expanded.length; i++) {
            expanded[i] = palette[indices[i]];
          }

          pixels = new Uint8Array(expanded.buffer);
          q = 0;
          p += 1 + count * 4 + w * h;
        } else {
          p += w * h * 4;
        }

        for (let row = 0; row < h; row++) {
          let o = ((y + row) * width + x) * 4;
          if ((op & 0x7f) === OP_RAW) {
            data.set(pixels.subarray(q, q + w * 4), o);
            q += w * 4;
          } else {
            const end = o + w * 4;
            for (; o < end; o++, q++) {
              data[o] ^= pixels[q];
            }
          }
        }
      } else {
        break;
      }

      target.context.putImageData(image.image, 0, 0, x, y, w, h);
    }

    // The regions scrolled ahead of the server are drawn as the page shows them, over what the frame put there.
    scrolling.drawRegions(id);
  }

  if (socket && socket.readyState === WebSocket.OPEN) {
    send(socket, { t: 'ack', s: sequence });
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Local scrolling (remote-scroll.js; docs/REMOTE.md, "Local scrolling"): the server's rules for a finger
// ---------------------------------------------------------------------------------------------------------------------

const FLING_TIME_CONSTANT = 325, FLING_END_VELOCITY = 0.08, FLING_STOP_VELOCITY = 0.04, FLING_MINIMUM = 0.1;   // NTFling

const scrolling = createLocalScrolling({ images, surface: wf.surface, pushFling: wf.pushFling }, {
  // Scroll chaining (NTTopLevelWindow.ScrollChain): each movement goes to the innermost control that can still scroll.
  wheelTransaction: false,
  latches: false,
  cssSteps: true,
  scrollsWithinSlop: true,
  velocityWindow: 80,   // NTVelocityTracker
  heldStill: (g) => g.firstMove - g.down >= LONG_PRESS_MS || g.lastStill - g.down >= LONG_PRESS_MS,
  panAxes: (dx, dy) => (dx > dy * 2 ? 1 : dy > dx * 2 ? 2 : 3),
  // NTFling, from the velocity of NTVelocityTracker.
  fling: (g, time) => {
    const [vx, vy] = velocity(g.samples, time);
    const x = flingAxis(g.axes & 1 ? vx : 0);
    const y = flingAxis(g.axes & 2 ? vy : 0);
    if (Math.abs(g.axes & 1 ? vx : 0) + Math.abs(g.axes & 2 ? vy : 0) < FLING_MINIMUM) {
      return null;
    }

    return { duration: Math.max(x.duration, y.duration), offset: (t) => [Math.round(x.offset(t)), Math.round(y.offset(t))] };
  },
});

/** NTVelocityTracker.Compute: the least-squares velocity (CSS pixels per ms) of the samples kept (velocityWindow). */
function velocity(samples, upTime) {
  if (samples.length < 2 || upTime - samples[samples.length - 1][0] > STOPPED_AFTER) {
    return [0, 0];
  }

  const last = samples[samples.length - 1][0];
  const n = samples.length;
  let mt = 0, mx = 0, my = 0;
  for (let i = 0; i < samples.length; i++) {
    mt += samples[i][0] - last;
    mx += samples[i][1];
    my += samples[i][2];
  }

  mt /= n;
  mx /= n;
  my /= n;
  let stt = 0, stx = 0, sty = 0;
  for (let i = 0; i < samples.length; i++) {
    const t = samples[i][0] - last - mt;
    stt += t * t;
    stx += t * (samples[i][1] - mx);
    sty += t * (samples[i][2] - my);
  }

  return stt <= 0 ? [0, 0] : [stx / stt, sty / stt];
}

/** One axis of NTFling: exponential decay plus a constant deceleration, ending at FLING_STOP_VELOCITY. */
function flingAxis(v) {
  const sign = Math.sign(v);
  const v0 = Math.abs(v);
  const tau = FLING_TIME_CONSTANT;
  const k = FLING_END_VELOCITY;
  const duration = v0 > FLING_STOP_VELOCITY ? tau * Math.log((v0 + k) / (FLING_STOP_VELOCITY + k)) : 0;
  return {
    duration,
    offset: (t) => {
      t = Math.min(Math.max(t, 0), duration);
      return sign * ((tau * (v0 + k) * (1 - Math.exp(-t / tau))) - (k * t));
    },
  };
}

wf.setScrollBarListeners(
  (keys, seq) => scrolling.onKey(keys, seq),
  (kind, id, x, y, seq) => (kind === 'down' ? scrolling.onBarDown(id, x, y) : kind === 'move' ? scrolling.onBarMove(x, y, seq) : scrolling.onBarUp()));
wf.setWheelListener((id, x, y, dx, dy, seq, time) => scrolling.onWheel(id, x, y, dx, -dy, seq, time));
wf.setTextScrollListener((id, x, y, top, seq) => scrolling.onTextScroll(id, x, y, top, seq));
wf.setTouchListener((kind, id, x, y, scale, time, seq) =>
  // The server's times are whole milliseconds.
  scrolling.onTouch(kind, id, x, y, Math.trunc(time), seq, true, { id, x: x * scale, y: y * scale, scale }));

// What the tests read (tests/remote/scroll.js): the regions and the gesture's state.
globalThis.__winformsntScroll = scrolling;

// ---------------------------------------------------------------------------------------------------------------------
// Input
// ---------------------------------------------------------------------------------------------------------------------

function scheduleFlush() {
  if (!flushScheduled) {
    flushScheduled = true;
    setTimeout(flush, 0);
  }
}

function flush() {
  flushScheduled = false;
  const events = wf.takeEvents();
  const texts = wf.takeTexts();
  if (!socket || socket.readyState !== WebSocket.OPEN || ended) {
    return;
  }

  const message = { t: 'input', e: events, x: texts };
  let bytes = 0;
  const count = wf.fileCount();
  if (count > sentFiles) {
    message.f = [];
    for (let i = sentFiles; i < count; i++) {
      const data = wf.fileData(i) ?? new Uint8Array(0);
      bytes += data.length;
      message.f.push({ i, n: wf.fileName(i), d: toBase64(data) });
    }

    sentFiles = count;
  }

  if (events.length > 0 || message.f) {
    const ws = socket;
    send(ws, message).then((sent) => {
      if (sent && bytes > PROGRESS_BYTES) {
        watchUpload(ws, bytes, ws.bufferedAmount);
      }
    });
  }
}

// Large files: the status line shows how much is sent, until the socket has sent it all.
function watchUpload(ws, bytes, total) {
  const step = () => {
    if (socket !== ws || ws.readyState !== WebSocket.OPEN || ws.bufferedAmount === 0 || total <= 0) {
      hideStatus('upload');
      return;
    }

    showStatus(`Uploading ${wf.megabytes(bytes)}… ${Math.floor(100 - (ws.bufferedAmount * 100) / total)}%`, 'upload');
    setTimeout(step, 200);
  };
  step();
}

// ---------------------------------------------------------------------------------------------------------------------
// The status line and the click a file chooser needs
// ---------------------------------------------------------------------------------------------------------------------

function showStatus(text, kind = 'connection') {
  if (!statusBox) {
    statusBox = document.createElement('div');
    statusBox.id = 'winforms-nt-status';
    statusBox.setAttribute('role', 'status');
    statusBox.style.cssText = 'position:fixed;left:50%;top:12px;transform:translateX(-50%);z-index:2147483647;padding:6px 14px;'
      + 'border-radius:6px;background:rgba(32,32,32,.88);color:#fff;font:13px/1.4 system-ui,-apple-system,"Segoe UI",sans-serif;pointer-events:none';
    document.body.appendChild(statusBox);
  }

  statusBox.textContent = text;
  statusBox.style.display = 'block';
  statusKind = kind;
}

// Hides the status line (only if it shows that kind of text, when one is given).
function hideStatus(kind) {
  if (statusBox && (!kind || kind === statusKind)) {
    statusBox.style.display = 'none';
    statusKind = '';
  }
}

// The page script's status: files being read (null: done), or a notice (a refused upload) for a few seconds.
function pageStatus(text, notice = false) {
  if (text === null || text === undefined) {
    hideStatus('upload');
  } else if (notice) {
    showStatus(text, 'notice');
    clearTimeout(noticeTimer);
    noticeTimer = setTimeout(() => hideStatus('notice'), 6000);
  } else if (statusKind !== 'connection') {
    showStatus(text, 'upload');
  }
}

function askForClick(text, onClick, onCancel) {
  const box = document.createElement('div');
  box.style.cssText = 'position:fixed;inset:0;z-index:2147483647;display:flex;align-items:center;justify-content:center;background:rgba(0,0,0,.25)';
  const panel = document.createElement('div');
  panel.style.cssText = 'display:flex;gap:8px;padding:16px;border-radius:8px;background:Canvas;color:CanvasText;'
    + 'box-shadow:0 8px 32px rgba(0,0,0,.3);font:14px system-ui,-apple-system,"Segoe UI",sans-serif';
  const choose = document.createElement('button');
  choose.textContent = text;
  const cancel = document.createElement('button');
  cancel.textContent = 'Cancel';
  panel.append(choose, cancel);
  box.append(panel);
  document.body.append(box);
  choose.focus();
  choose.onclick = () => {
    box.remove();
    onClick();
  };
  cancel.onclick = () => {
    box.remove();
    // The chooser's own cancel: the dialog gets "no file".
    onCancel();
    queueMicrotask(() => document.querySelector('input[type=file]')?.dispatchEvent(new Event('cancel')));
  };
}


// ---------------------------------------------------------------------------------------------------------------------
// Leaving the page
// ---------------------------------------------------------------------------------------------------------------------

// While the application runs, the browser asks before the page goes (closing the tab, reloading, navigating away).
// Browsers do not tell a closed tab from a reload: when the page does go, the server is told, and the application ends
// unless this session comes back at once, as a reload does (the session's key is in sessionStorage).
window.addEventListener('beforeunload', (e) => {
  if (!ended && opened) {
    e.preventDefault();
    e.returnValue = '';
  }
});

window.addEventListener('pagehide', () => {
  if (!ended && socket && socket.readyState === WebSocket.OPEN && leaveText) {
    socket.send(leaveText);
  }

  leaving = true;
});

// A page restored from the back/forward cache: the session is still there unless it ended meanwhile.
window.addEventListener('pageshow', (e) => {
  if (e.persisted && leaving && !ended) {
    leaving = false;
    clientKey.renew().then(connect);
  }
});

wf.init();
wf.setListener(scheduleFlush);
wf.setStatusListener(pageStatus);
start();
