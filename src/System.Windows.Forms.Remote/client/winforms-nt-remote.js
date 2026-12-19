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
// - Input: the events winforms-nt.js queues (the numbers RemotePlatform reads) are sent as they come.
// - The connection: the session survives a lost connection; this page connects again and gets everything back.
// - The key: every message to the server is signed with this tab's key (remote-key.js), which the session is bound
//   to; a page without it cannot use the session.

import * as wf from './winforms-nt.js';
import { ClientKey, policy } from './remote-key.js';

const OP_SOLID = 1;
const OP_XOR = 2;
const OP_COPY = 3;
const OP_RAW = 4;
// Set on OP_RAW and OP_XOR: the tile's pixels are a palette (a count less one, then that many RGBA colors) and an index
// per pixel, instead of the RGBA pixels.
const OP_INDEXED = 0x80;
// The scroll regions of the window as of the frame's pixels (RemoteFrames.OpRegions): local scrolling.
const OP_REGIONS = 5;
// A local scroll the server's frames never acknowledged (it did not repaint) is forgotten after four times the time the
// server takes to acknowledge one (measured), within these bounds.
const STALE_MIN_MS = 500;
const STALE_MAX_MS = 4000;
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
  ws.binaryType = 'arraybuffer';
  socket = ws;
  ws.onopen = () => {
    retries = 0;
    opened = true;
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
        p = readRegions(id, ops, ov, p);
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
    drawRegions(id);
  }

  if (socket && socket.readyState === WebSocket.OPEN) {
    send(socket, { t: 'ack', s: sequence });
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Local scrolling (docs/REMOTE.md, "Local scrolling")
// ---------------------------------------------------------------------------------------------------------------------
//
// The wheel or a finger over a scrollable panel moves its pixels here at once, before the server answers; the server's
// frames then bring the rows that came in. The window's own pixels (images) stay what the server sent, so its frames
// apply as before: the region is only drawn shifted on the canvas, by the distance between the position shown and the
// one in the frame.
//
// Reconciliation, as in networked games: each local scroll is kept with the sequence number of the input event it
// predicts (moves, wheel and frame events carry one); a frame says which input the server has applied as of its pixels
// (RemotePlatform.AppliedInput), and the target is the frame's position plus the local scrolls it does not show yet.
// So the target is never more than the input in flight away from the server, whatever the server did with it (scrolled
// another control, nothing, more than predicted): a wrong guess lasts one round trip.

const regions = new Map();   // window id -> Map(region id -> region)
let regionAnimation = 0;
let ackMs = 300;   // the time from an input event to the frame that applied it (a moving average)

const staleMs = () => Math.min(STALE_MAX_MS, Math.max(STALE_MIN_MS, 4 * ackMs));

/** Reads an OP_REGIONS operation of a frame for window id at p: the window's regions now. Returns the next operation. */
function readRegions(id, ops, ov, p) {
  const count = ov.getUint16(p + 1, true);
  const applied = ov.getUint32(p + 3, true);
  let q = p + 7;
  const previous = regions.get(id) ?? new Map();
  const next = new Map();
  const now = performance.now();
  for (let i = 0; i < count; i++) {
    const r = {
      id: ov.getUint32(q, true),
      x: ov.getUint16(q + 4, true), y: ov.getUint16(q + 6, true), w: ov.getUint16(q + 8, true), h: ov.getUint16(q + 10, true),
      posX: ov.getInt32(q + 12, true), posY: ov.getInt32(q + 16, true),
      maxX: ov.getInt32(q + 20, true), maxY: ov.getInt32(q + 24, true),
      axes: ops[q + 28], perUnit: ov.getUint16(q + 29, true) / 1000, opaque: [],
    };
    const n = ov.getUint16(q + 31, true);
    q += 33;
    for (let k = 0; k < n; k++, q += 8) {
      r.opaque.push([ov.getUint16(q, true), ov.getUint16(q + 2, true), ov.getUint16(q + 4, true), ov.getUint16(q + 6, true)]);
    }

    const old = previous.get(r.id);
    r.pending = [];
    for (const step of old?.pending ?? []) {
      if (step.seq > applied) {
        r.pending.push(step);
      } else if (!step.measured) {
        ackMs = ackMs * 0.8 + (now - step.time) * 0.2;
      }
    }

    r.showX = old ? old.showX : r.posX;
    r.showY = old ? old.showY : r.posY;
    r.drawn = old ? old.drawn : false;
    reconcile(r);
    next.set(r.id, r);
  }

  regions.set(id, next);
  animateRegions();
  return q;
}

/** The target: the server's position plus the local scrolls it does not show yet, within the region. */
function reconcile(r) {
  let x = r.posX;
  let y = r.posY;
  for (const step of r.pending) {
    x += step.x;
    y += step.y;
  }

  r.targetX = Math.min(Math.max(x, 0), r.maxX);
  r.targetY = Math.min(Math.max(y, 0), r.maxY);
}

const inside = (x, y, rx, ry, rw, rh) => x >= rx && y >= ry && x < rx + rw && y < ry + rh;

/** A wheel event (see scrollUnits): the position shown follows the target smoothly. */
function onWheel(id, x, y, dx, dy, seq) {
  if (scrollUnits(id, x, y, dx, dy, seq, false)) {
    animateRegions();
  }
}

/**
 * Moves the target of the region the server will scroll for wheel units dx, dy at (x, y) (device pixels of window
 * id's surface), as input event seq: the innermost region that contains the point and can still scroll that way
 * (scroll chaining), unless a control there takes the wheel itself. One unit is one logical pixel; a positive dy
 * scrolls up, a positive dx to the right (ScrollableControl). With direct (a finger), the position shown is the target
 * at once. Returns true when a region took it, false when every region there is at its end that way (the server
 * bounces the content), null when the server alone knows (no region there, or a control that takes the wheel itself:
 * a list, a grid, a timeline...).
 */
function scrollUnits(id, x, y, dx, dy, seq, direct) {
  const map = regions.get(id);
  if (!map || (dx === 0 && dy === 0)) {
    return null;
  }

  const candidates = [...map.values()].filter((r) => inside(x, y, r.x, r.y, r.w, r.h)).sort((a, b) => a.w * a.h - b.w * b.h);
  const now = performance.now();
  let taken = false;
  let unknown = false;
  for (const [vertical, units] of [[true, dy], [false, dx]]) {
    if (units === 0) {
      continue;
    }

    let atEnd = false;
    for (const r of candidates) {
      if (r.opaque.some(([ox, oy, ow, oh]) => inside(x, y, ox, oy, ow, oh))) {
        // A control there takes the wheel (a list, a grid, a text box...): the server's answer is awaited.
        unknown = true;
        break;
      }

      if (!(r.axes & (vertical ? 2 : 1))) {
        continue;
      }

      const axis = vertical ? 'Y' : 'X';
      const current = r['target' + axis];
      const target = Math.min(Math.max(current + (vertical ? -units : units) * r.perUnit, 0), r['max' + axis]);
      if (target === current) {
        atEnd = true;
        continue;   // at its end: the server passes the movement to the panel around it
      }

      r.pending.push({ seq, time: now, x: vertical ? 0 : target - current, y: vertical ? target - current : 0 });
      reconcile(r);
      if (direct) {
        r['show' + axis] = r['target' + axis];
      }

      taken = true;
      atEnd = false;
      break;
    }

    unknown ||= !taken && !atEnd;
  }

  if (taken && direct) {
    drawRegions(id);
  }

  return taken ? true : unknown ? null : false;
}

// ---------------------------------------------------------------------------------------------------------------------
// Under a finger: the server's rules (RemotePlatform.Touch.cs), so the page pans and flings as the server will.
// ---------------------------------------------------------------------------------------------------------------------

const TOUCH_SLOP = 8;        // CSS pixels a finger moves before a press becomes a pan
const LONG_PRESS_MS = 450;   // a finger held still this long, then moved, is a mouse drag (no pan)
const VELOCITY_WINDOW = 80;  // NTVelocityTracker: the movement the velocity is estimated from (ms)
const STOPPED_AFTER = 40;    // no move this long before the lift: no fling
const FLING_TIME_CONSTANT = 325, FLING_END_VELOCITY = 0.08, FLING_STOP_VELOCITY = 0.04, FLING_MINIMUM = 0.1;   // NTFling

let gesture = null;   // the primary finger's gesture
let fling = null;     // the fling after it

function onTouch(kind, id, x, y, scale, time, seq) {
  time = Math.trunc(time);   // the server's times are whole milliseconds
  if (kind === 'down') {
    // The server stops its fling when the finger goes down; the page's fling stops too (the steps it predicted
    // that the server did not make are dropped when the frames say what it applied).
    fling = null;
    gesture = { id, x0: x, y0: y, down: time, lastStill: time, firstMove: 0, mode: 'pending', axes: 0, lastX: x, lastY: y, restX: 0, restY: 0, scale, taken: true, samples: [] };
    addSample(gesture, time, x, y);
    return;
  }

  const g = gesture;
  if (!g || g.id !== id) {
    return;
  }

  if (kind === 'move') {
    addSample(g, time, x, y);
    const moved = Math.abs(x - g.x0) + Math.abs(y - g.y0) > TOUCH_SLOP;
    if (!g.firstMove) {
      g.firstMove = time;
    }

    if (!moved) {
      g.lastStill = time;
    }

    if (g.mode === 'pending' && moved) {
      if ((g.firstMove || time) - g.down >= LONG_PRESS_MS || g.lastStill - g.down >= LONG_PRESS_MS) {
        g.mode = 'none';   // press and hold, then move: a mouse drag
      } else {
        g.mode = 'pan';
        const dx = Math.abs(x - g.x0);
        const dy = Math.abs(y - g.y0);
        g.axes = dx > dy * 2 ? 1 : dy > dx * 2 ? 2 : 3;
      }
    }

    if (g.mode === 'pan') {
      g.taken = pan(g, x - g.lastX, y - g.lastY, seq);
    }

    g.lastX = x;
    g.lastY = y;
    return;
  }

  gesture = null;
  if (g.mode === 'pan' && kind === 'up' && g.taken !== false) {
    // Content pulled past its end springs back on the server (no fling); else the fling, from the same velocity. The
    // page runs it, and the server applies its steps (FLING events), as it would the finger's: one curve, not two.
    // Where the server alone knows (no region, a list or a grid that scrolls itself) the page still runs it, showing
    // nothing itself; the server ignores the steps once one is not taken.
    let [vx, vy] = velocity(g.samples, time);
    vx = g.axes & 1 ? vx : 0;
    vy = g.axes & 2 ? vy : 0;
    if (Math.abs(vx) + Math.abs(vy) >= FLING_MINIMUM) {
      fling = { g, x: flingAxis(vx), y: flingAxis(vy), start: time, deliveredX: 0, deliveredY: 0 };
      requestAnimationFrame(stepFling);
    }
  }
}

/** The finger (or a fling) moved by (dx, dy) CSS pixels: whole wheel units, the rest kept, as the server's Pan. */
function pan(g, dx, dy, seq) {
  if (g.axes & 1) {
    g.restX -= dx;
  }

  if (g.axes & 2) {
    g.restY += dy;
  }

  const ux = Math.trunc(g.restX);
  const uy = Math.trunc(g.restY);
  g.restX -= ux;
  g.restY -= uy;
  if (ux === 0 && uy === 0) {
    return true;
  }

  // The server scrolls from the control under the point where the finger went down.
  return scrollUnits(g.id, g.x0 * g.scale, g.y0 * g.scale, ux, uy, seq, true);
}

function addSample(g, time, x, y) {
  const samples = g.samples;
  if (samples.length && time < samples[samples.length - 1][0]) {
    samples.length = 0;
  }

  samples.push([time, x, y]);
  let keep = 0;
  while (keep < samples.length - 2 && time - samples[keep][0] > VELOCITY_WINDOW) {
    keep++;
  }

  samples.splice(0, keep);
}

/** NTVelocityTracker.Compute: the least-squares velocity (CSS pixels per ms) of the last VELOCITY_WINDOW ms. */
function velocity(samples, upTime) {
  if (samples.length < 2 || upTime - samples[samples.length - 1][0] > STOPPED_AFTER) {
    return [0, 0];
  }

  const last = samples[samples.length - 1][0];
  let first = 0;
  while (first < samples.length - 2 && last - samples[first][0] > VELOCITY_WINDOW) {
    first++;
  }

  const n = samples.length - first;
  let mt = 0, mx = 0, my = 0;
  for (let i = first; i < samples.length; i++) {
    mt += samples[i][0] - last;
    mx += samples[i][1];
    my += samples[i][2];
  }

  mt /= n;
  mx /= n;
  my /= n;
  let stt = 0, stx = 0, sty = 0;
  for (let i = first; i < samples.length; i++) {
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

/** A frame of the fling: the whole pixels of the curve since the last frame, sent to the server and predicted. */
function stepFling(now) {
  const f = fling;
  if (!f) {
    return;
  }

  const elapsed = now - f.start;
  const duration = Math.max(f.x.duration, f.y.duration);
  const tx = Math.round(f.x.offset(Math.min(elapsed, duration)));
  const ty = Math.round(f.y.offset(Math.min(elapsed, duration)));
  const dx = tx - f.deliveredX;
  const dy = ty - f.deliveredY;
  f.deliveredX = tx;
  f.deliveredY = ty;
  if (dx !== 0 || dy !== 0) {
    // The server applies this very step (it runs no fling of its own), so its frames show what the page predicted.
    const seq = wf.pushFling(f.g.id, dx, dy);
    f.g.restX = 0;
    f.g.restY = 0;
    if (pan(f.g, dx, dy, seq) === false) {
      fling = null;   // the end: the server bounces the content (NTOverscroll)
      return;
    }
  }

  if (elapsed < duration) {
    requestAnimationFrame(stepFling);
  } else {
    fling = null;
  }
}

/**
 * Moves the positions shown towards the targets, one step per animation frame, while one is not there; forgets the
 * local scrolls no frame acknowledged in time (the server did not repaint: nothing scrolled).
 */
function animateRegions() {
  if (regionAnimation) {
    return;
  }

  regionAnimation = requestAnimationFrame(function step() {
    regionAnimation = 0;
    const now = performance.now();
    let moving = false;
    for (const [id, map] of regions) {
      let changed = false;
      for (const r of map.values()) {
        if (r.pending.length && now - r.pending[0].time > staleMs()) {
          r.pending = r.pending.filter((s) => now - s.time <= staleMs());
          reconcile(r);
        }

        for (const axis of ['X', 'Y']) {
          const target = r['target' + axis];
          const show = r['show' + axis];
          if (show !== target) {
            // Most of the way each frame: a notch is shown in about 100 ms, as a browser scrolls.
            const next = show + (target - show) * 0.35;
            r['show' + axis] = Math.abs(target - next) < 0.5 ? target : next;
            changed = true;
          }
        }

        moving ||= r.pending.length > 0 || r.showX !== r.targetX || r.showY !== r.targetY;
      }

      if (changed) {
        drawRegions(id);
      }
    }

    if (moving) {
      animateRegions();
    }
  });
}

/**
 * Draws window id's regions as shown: the server's pixels moved by the distance between shown and sent positions (at
 * most the region), the part the server has not sent yet filled with the color of the edge the content left. The
 * distance is never more than the input in flight (reconcile), so the gap is what one round trip uncovers.
 */
function drawRegions(id) {
  const map = regions.get(id);
  const image = images.get(id);
  const target = wf.surface(id);
  if (!map || !image || !target) {
    return;
  }

  const context = target.context;
  for (const r of map.values()) {
    const ox = Math.max(-r.w, Math.min(r.w, Math.round(r.showX - r.posX)));
    const oy = Math.max(-r.h, Math.min(r.h, Math.round(r.showY - r.posY)));
    if (ox === 0 && oy === 0) {
      if (r.drawn) {
        // Back to what the server sent.
        context.putImageData(image.image, 0, 0, r.x, r.y, r.w, r.h);
        r.drawn = false;
      }

      continue;
    }

    // Where the content left: the color along the edge it left from.
    context.fillStyle = edgeColor(image, r, ox, oy);
    if (oy > 0) {
      context.fillRect(r.x, r.y + r.h - oy, r.w, oy);
    } else if (oy < 0) {
      context.fillRect(r.x, r.y, r.w, -oy);
    }

    if (ox > 0) {
      context.fillRect(r.x + r.w - ox, r.y, ox, r.h);
    } else if (ox < 0) {
      context.fillRect(r.x, r.y, -ox, r.h);
    }

    const w = r.w - Math.abs(ox);
    const h = r.h - Math.abs(oy);
    if (w > 0 && h > 0) {
      context.putImageData(image.image, -ox, -oy, r.x + Math.max(0, ox), r.y + Math.max(0, oy), w, h);
    }

    r.drawn = true;
  }
}

/** The most common color along the edge of region r that moved content leaves (the bottom when it moves up). */
function edgeColor(image, r, ox, oy) {
  const counts = new Map();
  const data = image.data;
  for (let i = 0; i < 16; i++) {
    const x = oy !== 0 ? r.x + Math.floor((i + 0.5) * r.w / 16) : (ox > 0 ? r.x + r.w - 1 : r.x);
    const y = oy !== 0 ? (oy > 0 ? r.y + r.h - 1 : r.y) : r.y + Math.floor((i + 0.5) * r.h / 16);
    const o = (y * image.width + x) * 4;
    const key = (data[o] << 16) | (data[o + 1] << 8) | data[o + 2];
    counts.set(key, (counts.get(key) ?? 0) + 1);
  }

  const best = [...counts.entries()].sort((a, b) => b[1] - a[1])[0][0];
  return `rgb(${best >> 16},${(best >> 8) & 255},${best & 255})`;
}

wf.setWheelListener(onWheel);
wf.setTouchListener(onTouch);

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
