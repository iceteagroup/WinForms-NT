# Remote backend: an application on a server, shown in a web browser

The remote backend runs a WinForms-NT application on a server and shows it in a web browser. The application is
unchanged: it is the same build that runs on the desktop, a .NET process on the server with its own file system,
database connections and native libraries. The browser receives pixels and sends input. Nothing of the application,
neither its assemblies nor its data, goes to the client. Modal dialogs work as on the desktop, and a browser that loses
its connection or reloads comes back to its running instance.

```bash
winforms-nt serve path/to/App.exe                      # http://127.0.0.1:8080/: every browser gets its own instance
winforms-nt serve --host 0.0.0.0 --token auto --cert site.pfx path/to/App.dll
```

`winforms-nt serve` (the runner, [RUNNER.md](RUNNER.md#winforms-nt-serve)) serves **both kinds of application**: a
compiled Windows build (`net6.0-windows` ... `net10.0-windows`, run as `winforms-nt run` runs it, with the compat
directory) and an application built on WinForms-NT. Neither needs anything for it: no reference, no code, no rebuild.

It complements the [browser backend](WASM.md), which runs the application *inside* the browser as WebAssembly:

| | Browser backend (WASM) | Remote backend |
|---|---|---|
| Where the application runs | In the browser tab | On the server, one process per session |
| What the client downloads | The runtime and the application (MBs) | The display client (a few scripts, tens of KB) |
| Modal loops, `ShowDialog`, `Thread.Sleep` | Need JSPI, or the asynchronous mode | Work as on the desktop (the UI thread blocks normally) |
| Files, databases, native libraries | The browser's sandbox | The server's |
| Compiled Windows builds | No (rebuilt for browser-wasm) | Yes, through the runner |
| Network per user | None after the download | Input up, changed pixels down |
| Works offline | Yes | No |
| Server cost | Static files | A process (memory, CPU) per session |

## Contents

- [Use it](#use-it)
- [Windows builds, and applications without the backend](#windows-builds-and-applications-without-the-backend)
- [Features](#features)
- [Goals](#goals)
- [Components](#components)
- [Sessions](#sessions)
- [Transport](#transport)
- [The protocol](#the-protocol)
- [Frames](#frames)
- [Input](#input)
- [Windows and screens](#windows-and-screens)
- [Platform services](#platform-services)
- [Security](#security)
- [Hosting](#hosting)
- [Tests](#tests)
- [Phases](#phases)
- [Decisions](#decisions)
- [Open questions](#open-questions)

## Use it

```bash
# Many users, each with an instance:
winforms-nt serve App.dll                              # http://127.0.0.1:8080/
winforms-nt serve --host 0.0.0.0 --token auto --cert site.pfx App.exe

# One user, without serve (development): the application serves its page itself, on loopback.
winforms-nt run --platform remote App.exe              # http://127.0.0.1:8090/ (a Windows build, or a WinForms-NT application)
WINFORMS_NT_PLATFORM=remote dotnet App.dll             # a WinForms-NT application that ships the backend
WINFORMS_NT_PLATFORM=remote WINFORMS_NT_REMOTE=127.0.0.1:9000 dotnet App.dll
```

The backend is `System.Windows.Forms.Remote` (`src/System.Windows.Forms.Remote`), in the IceTeaGroup.WinForms-NT package
(`lib/net10.0`) and in the runner's compat directory. It is never chosen by default: `WINFORMS_NT_PLATFORM=remote`
(any case; `winforms-nt serve` and `winforms-nt run --platform remote` set it), the AppContext switch
`System.Windows.Forms.Platform`, or `Application.SetPlatform(new RemotePlatform())` select it
([ARCHITECTURE.md](ARCHITECTURE.md#choosing-the-platform)).

| Variable | Meaning |
|---|---|
| `WINFORMS_NT_PLATFORM=remote` | The remote backend (serve sets it) |
| `WINFORMS_NT_REMOTE` | Where browsers come from: `127.0.0.1:8090` (the default; `http://host:port` or a port also work), or `unix:/path.sock` (set by serve) |
| `WINFORMS_NT_REMOTE_TOKEN` | Without serve: the page needs `?token=`. Required for an address other than loopback |
| `WINFORMS_NT_REMOTE_KEEP` | Minutes the application waits for its browser to come back after a lost connection (default 10; then `Application.Exit`; serve's `--keep`) |
| `WINFORMS_NT_REMOTE_LEAVE` | Seconds the application waits after its page was closed or reloaded (default 10; serve's `--leave`) |
| `WINFORMS_NT_REMOTE_WAIT` | Minutes to wait for the first browser (default: forever; serve sets 2) |
| `WINFORMS_NT_REMOTE_MAX_UPLOAD` | Megabytes the page uploads at once, files picked or dropped together (default 40; a message of the page carries them in base64) |
| `WINFORMS_NT_REMOTE_CULTURE=server` | The application keeps the server's culture and time zone instead of the browser's |
| `WINFORMS_NT_REMOTE_CLIENT_KEY` | `required` (the default): the session is bound to a key of its browser and every message of the page is signed ([Security](#security)); `optional`: a page without Web Crypto gets a session not bound to a key; `off`: no keys. serve passes it on to its applications and tells the page |
| `WINFORMS_NT_REMOTE_PAGE_MODE=0` | The main form is a window on the page like the others (its caption and borders are WinForms-NT's), not the page |
| `WINFORMS_NT_REMOTE_TOUCH_UI=1` / `0` | Force the touch-first look (overlay scroll bars, no mouse) instead of what the browser says |
| `WINFORMSNT_REMOTEFILES=Server` | The file dialogs are WinForms-NT's own, over the server's file system, instead of uploads and downloads (`NativeUI.RemoteFiles`, [NATIVE-UI.md](NATIVE-UI.md)) |
| `WINFORMS_NT_REMOTE_TRACE=1` | Every page event and frame on the standard error |
| `WINFORMS_NT_REMOTE_BROKER` | Set by serve: its process id; the session ends when serve ends, even killed |

`Remote` (`System.Windows.Forms.Remote`, in the backend's assembly) has the same as properties (`MainFormIsPage`,
`TouchUserInterface`, `EndPageText`), the hooks (`Uploading`, `Downloading`, `OpeningUri`,
`WritingClipboard`) and `Beep()`. An application that uses it references the backend (the package has it).

What is about the page rather than the remote backend is in WinForms-NT itself, the same with the browser backend
(WebAssembly), so the same code runs in both:

- **`Browser`** (`System.Windows.Forms`): `IsAvailable`, `Info` (user agent, address, referrer, operating system,
  languages, time zone, phone or tablet, features), `Url`, `QueryParameters`, `Culture`, `TimeZone`,
  `EvalAsync(script)` (JavaScript run in the page: the value of its last statement as JSON, a promise awaited; a
  script that throws faults the task with `BrowserScriptException`), `Download(name, bytes)` (through `Downloading`
  here) and `Storage` (the application's part of the page's `localStorage`, its keys prefixed with the application's
  path; the server keeps a copy for the session: what the page had when it connected, at most 48 KB, then the
  application's changes, written in the page and again when it connects again). The page's Content Security Policy
  allows `eval` for `EvalAsync` (`script-src 'self' 'unsafe-eval'`): the only code it evaluates is what the server
  sends over the signed connection; inline scripts stay blocked.
- **`Device`** (`System.Windows.Forms.Devices`), as on Android and iOS, with the browser's APIs
  (`WebDeviceModules`, shared with the browser backend): `Launcher` (links open in a new tab through `OpeningUri`; a
  file is downloaded), `Email`, `PhoneDialer`, `Map`, `Sms` (`mailto:`, `tel:`, map and `sms:` links), `Sharing`
  (`navigator.share`: title, text and link), `Geolocation` (`navigator.geolocation`; no listening), `Vibration` and
  `HapticFeedback` (`navigator.vibrate`), `Preferences` (in `Browser.Storage`: the user's browser keeps them, not the
  server), and the file pickers of the dialogs.

An application in a namespace that ends in `.Remote` (or `.Browser`) writes `Forms.Remote` (`Forms.Browser`): there
the short name is its own namespace.

## Windows builds, and applications without the backend

`winforms-nt serve` starts every session the way `winforms-nt run` starts the application
(`tools/winforms-nt/Serve/ServeCommand.cs`, `RemoteBackend.cs`), with `WINFORMS_NT_PLATFORM=remote` and the session's
socket (`WINFORMS_NT_REMOTE=unix:...`):

- **A compiled Windows build** (WinForms-NT's `System.Windows.Forms.dll` is not next to it): `winforms-nt run --
  App.dll` with the compat directory (`WINFORMS_NT_COMPAT`, from `--compat` or the runner's own). WinForms-NT is
  loaded from the compat directory into the application's load context, and with it the backend:
  `compat/System.Windows.Forms.Remote.dll`, found by name like the other backends.
- **An application built on WinForms-NT**: its own process (its apphost, or `dotnet App.dll`), with its own
  WinForms-NT, as `winforms-nt run` starts it. The backend is the application's own when it has it (the WinForms-NT
  package puts `System.Windows.Forms.Remote.dll` next to every desktop application; a project reference does too).
  Without it, the runner's copy (`compat/System.Windows.Forms.Remote.dll`) is loaded as a startup hook
  (`DOTNET_STARTUP_HOOKS`): the runtime loads it before `Main` and runs its `StartupHook`, which answers WinForms-NT's
  request for the assembly `System.Windows.Forms.Remote` by name. That copy uses WinForms-NT's internals
  (`InternalsVisibleTo`, as every backend), so it serves applications built on the same WinForms-NT as the runner; an
  application on another version ships its own backend.

`winforms-nt run --platform remote App` does the same for one user, without serve: the application serves its page on
loopback (`http://127.0.0.1:8090/`, `WINFORMS_NT_REMOTE` for another address). serve refuses an application it could
not give the backend (a WinForms-NT application without it and a runner without the compat directory's copy), and a
session whose application does not start the backend within a minute ends with a message in serve's log.

## Features

What the backend does, feature by feature ("Yes" means as on a desktop backend):

| Feature | Remote backend |
|---|---|
| **Windows** | Every top-level form is a canvas in the page; the caption and borders are WinForms-NT's own (move and resize) |
| The main window is the page | Yes: it fills the viewport and follows its size, without a frame; only code closes it (`MainFormIsSurface`). Off: `WINFORMS_NT_REMOTE_PAGE_MODE=0`, `Remote.MainFormIsPage` |
| Page title and icon | The page form's text and icon; without one, the active form's text |
| Topmost windows | Above the other forms, below popups |
| **Popups** (menus, drop-downs, tooltips) | Bare canvases above the windows, transparent ones with alpha |
| **Modal dialogs** | `ShowDialog`, `MessageBox.Show` block as on a desktop; the owner is disabled |
| Windows of a second UI thread | Not applicable: WinForms-NT has one UI thread per application (`NTDispatcher`) |
| **Input**: mouse, wheel, keyboard | The page captures, the server interprets (double clicks, hover, drag thresholds, modifiers) |
| IME and dictation | The page's hidden text field at the caret; compositions and committed text |
| Keys the browser keeps | Ctrl+W, Ctrl+T, Ctrl+N, F11 |
| **Touch** | A finger is the mouse, pans scroll (with a fling), a long press is a right click; past the end of the content the page pulls like a rubber band and springs back, a fling bounces (`NTOverscroll`); scroll bars become overlay indicators on touch-first devices |
| Touch-first look | `WINFORMS_NT_REMOTE_TOUCH_UI=1`/`0`, `Remote.TouchUserInterface` force it (read when controls are created) |
| **Soft keyboard** (phones, tablets) | Opened for the finger that tapped a text box, its kind from the control (`SoftKeyboard` options: numbers, telephone, e-mail, URL; the enter key; capitalization; autocorrect off for passwords) |
| **Clipboard**: copy | Text, or an image as PNG when there is no text, written to the browser's clipboard (needs the page's focus); other formats stay in the application |
| Paste with Ctrl+V, Shift+Insert | The page's paste event updates the clipboard before the key reaches the application |
| Paste without the paste key (Edit > Paste, a context menu, a button) | When the page lost the focus since it last saw the clipboard (the user may have copied elsewhere), a read of the clipboard reads the browser's first (the Clipboard API: the browser asks for the permission once; without it, what the page saw last) |
| Pasting images from the browser | No: text only |
| **File dialogs** | `OpenFileDialog` uploads what the user picks, `SaveFileDialog` downloads what the application wrote, a folder dialog is cancelled; one more click when the browser no longer counts the user's |
| The server's files instead | `WINFORMSNT_REMOTEFILES=Server`, `NativeUI.RemoteFiles = NativeUIRemoteFiles.Server`: WinForms-NT's own dialogs |
| **Drag and drop** from the user's computer | Files and text onto the control under the pointer, with its drop cursor while dragging; files uploaded at the drop |
| Dragging out of the application | No |
| Upload limit | `WINFORMS_NT_REMOTE_MAX_UPLOAD` (40 MB); refused in the page, progress in its status line |
| **Downloads** | The save dialog's file; `Browser.Download(name, bytes)` |
| **Links** | `Process.Start` of a URL, `Help`, link labels, `Device.Launcher` open a new tab; http, https, mailto, tel and sms |
| **Web views** | `WebBrowser`, `WebView2`: an iframe of the page over the control |
| Pages shown | http and https only, loaded by the browser (the user's network, not the server's); a page of another origin can only be shown and posted to |
| The application's HTML (`NavigateToString`) | A document of the page's origin with the bridge and the document-created scripts first in it, served by the page's service worker so that its scripts run (secure contexts: HTTPS, localhost; elsewhere a srcdoc without scripts) |
| Scripts (`ExecuteScriptAsync`) | Completed with the page's answer (JSON); `WebBrowser`'s `InvokeScript` and document wait for it |
| Messages | `window.chrome.webview.postMessage` and `PostWebMessageAsJson` both ways; `parent.postMessage({ wfnt: … })` from another origin |
| Custom schemes (`WebResourceRequested`) | Not available |
| Cookies, zoom, capture | No: the browser's |
| **Media** (video) | Decoded on the server (GStreamer), drawn as pixels; no sound |
| **Sounds**: beeps | `SystemSounds`, `MessageBeep`, `Console.Beep` through WinForms-NT's `Beep`, and `Remote.Beep()`: the page plays a short tone |
| Printing | Runs on the server |
| **Locale** | The browser's first language .NET knows (with its hour cycle) is the application's culture, its time zone `TimeZoneInfo.Local` on Linux and macOS; `WINFORMS_NT_REMOTE_CULTURE=server`; `Browser.Culture`, `Browser.TimeZone` |
| Dark mode, reduced motion | From the page, followed |
| **Hooks** on what goes to the user's computer | `Remote.Uploading`, `Downloading`, `OpeningUri`, `WritingClipboard` (refuse by setting `Cancel`) |
| Unhandled exceptions of page events | `Application.ThreadException` |
| End page | `Remote.EndPageText` |
| **Keys and signing** | The session is bound to a key of the browser and every message is signed (`WINFORMS_NT_REMOTE_CLIENT_KEY`) |
| **Reconnect** | A reload or a lost connection returns to the running instance with the page's state (`WINFORMS_NT_REMOTE_KEEP`) |
| Leave, close | Closing the tab ends the application, a reload does not (`WINFORMS_NT_REMOTE_LEAVE`, serve's `--leave`) |
| **Standalone** (no serve) | The application serves its page on loopback (`WINFORMS_NT_REMOTE`, `_TOKEN`, `_WAIT`; `winforms-nt run --platform remote`) |
| **Windows builds** | Served through `winforms-nt run` and the compat directory, which has the backend |
| **WinForms-NT applications without the backend** | serve loads the runner's copy as a startup hook |
| Trace | `WINFORMS_NT_REMOTE_TRACE=1`: the page's events and the frames on the standard error |
| Automation (MCP) | WinForms-NT's MCP drives the application on the server (the end-to-end tests use it) |
| Accessibility (screen readers) | Not yet |
| Notify icons | No (none on a page) |

## Goals

- **Any WinForms-NT application, unchanged.** `WINFORMS_NT_PLATFORM=remote` selects the backend, as `headless` selects
  that one. No recompilation and no code generation; compiled Windows builds through the runner.
- **Faithful.** The client shows exactly what the application draws, because the server draws it. There are no font
  or layout differences between client and server.
- **Responsive on ordinary connections.** Typing and clicking feel local on a LAN and usable at 50–100 ms round
  trips. The mouse pointer and its cursor shape never wait for the server.
- **Secure by default.** The server's file system is not shown. Only http, https and mailto links open on the client.
  One OS process per session, each bound to a key of its browser.
- **Simple to host.** One command (`winforms-nt serve App.exe`) with no ASP.NET, IIS or reverse proxy needed. It also
  works behind a reverse proxy.
- **Reuse.** The headless backend's in-memory surfaces, the browser backend's JavaScript, and the MCP bridge's
  WebSocket code.

Out of scope for the first version: audio streaming, multiple browser tabs as multiple monitors, collaborative
sessions (two viewers driving one session), and drawing-command streaming (see [Decisions](#decisions)).

## Components

```mermaid
flowchart LR
    client["<b>Browser tab</b><br/>display client<br/>winforms-nt-remote.js:<br/>canvases, input, IME,<br/>touch, clipboard, files"]
    serve["<b>Server</b><br/>winforms-nt serve<br/>HTTP: page, scripts<br/>WebSocket: sessions<br/>token, TLS, limits"]
    proc["<b>Application process</b><br/>System.Windows.Forms +<br/>System.Windows.Forms.Remote<br/>(RemotePlatform), draws<br/>into memory surfaces"]
    client <-- "wss://<br/>frames, JSON calls" --> serve
    serve <-- "Unix socket<br/>per session" --> proc
```

1. **The backend: `System.Windows.Forms.Remote`** (`src/System.Windows.Forms.Remote`). `RemotePlatform`,
   `RemoteWindow` (with touch, clipboard, file dialogs and web views) call their page through one class,
   `RemoteInterop`, which goes to `RemoteHost`: it sends each call to the page as a message, keeps the page's state
   for a client that connects again, answers the calls that have a result (the screen, the queued events, the wait),
   and turns the pixels into frames (`RemoteFrames`). `RemoteServer` listens (loopback HTTP, or serve's Unix socket).
   `Transport/` holds what does not depend on WinForms-NT: the HTTP (`RemoteHttp`), a client's socket
   (`RemoteConnection`), the frames (`RemoteFrames`), the key of a page (`RemoteClientKey`), the locale
   (`RemoteLocale`). Declared with `[assembly: WinFormsPlatform(typeof(RemotePlatform))]`, selected by the short name
   `remote`. The platform classes started as a copy of the browser backend's; they are maintained on their own.
2. **The broker, `winforms-nt serve`** (`tools/winforms-nt/Serve`). It serves the page and the display client over
   HTTP, accepts WebSocket connections, checks the token and the origin, starts one application process per session,
   and relays messages between the browser's socket and the session's Unix domain socket. It holds TLS, the token and
   the limits, so the application process never opens a network port. It compiles the backend's `RemoteHttp.cs` and
   `RemoteClientKey.cs` and embeds the same client files.
3. **The display client** (`src/System.Windows.Forms.Remote/client`): `winforms-nt.js` (the windows, one canvas per
   top-level window, the DOM events translated, the IME text field, touch, the clipboard; started from the browser
   backend's script, without its WebAssembly parts), `winforms-nt-remote.js` (the connection: runs the server's calls,
   applies the frames, sends the queued events), `remote-scroll.js` (local scrolling), `remote-key.js` (the key of the session, the signatures),
   `remote-webview.js` and `remote-webview-sw.js` (the application's documents in web views), with `index.html`.
   Embedded in the backend and in the runner.

## Sessions

- **One application process per session.** WinForms state is per process (`Application.OpenForms`, the UI thread,
  static caches, `NTPlatform.Current`), and a process is the isolation unit the OS already enforces: memory, a crash,
  a hang, a user account. Many sessions in one process was rejected (see [Decisions](#decisions)).
- **Lifecycle.** A browser opens the page, makes the key of its session (below) and connects with the page's token.
  serve starts the application ([Windows builds, and applications without the
  backend](#windows-builds-and-applications-without-the-backend)) with `WINFORMS_NT_PLATFORM=remote` and
  `WINFORMS_NT_REMOTE=unix:<path>`; the application listens there, and serve connects and relays. When the
  application exits, its page shows that it ended (`endApplication`), and serve closes the browser's socket; a reload
  starts a new instance.
- **Disconnects keep the session.** When the socket drops, the application keeps running: modal dialogs stay open and
  work in progress is kept. The client reconnects, with serve's routing id of the session and signed with the
  session's key, for up to `--keep` minutes (default 10), after a lost connection or a reload. On reconnect the
  application sends the page's whole state (windows, bounds, z-order, title, cursors, text input) and every window in
  full. After the keep time the application calls `Application.Exit` itself; serve kills what is still running a
  minute later. If serve itself ends (even killed), its sessions end: they watch its process
  (`WINFORMS_NT_REMOTE_BROKER`).
- **Closing the tab ends the application; a reload does not.** While the application runs, the page asks the browser
  to confirm before it goes (`beforeunload`: "Leave site?", "Reload site?"; browsers ask only on a page the user has
  interacted with). Browsers do not tell a closed tab from a reload, so when the page does go it tells the server
  (`{"t": "leave"}`, and its socket closes as "going away", 1001, which serve passes on to the application), and
  the application waits `--leave` seconds (default 10) instead of the keep time: a reload comes back within them with
  the session's routing id (in `sessionStorage`) and its key (in IndexedDB), a closed tab does not, and the
  application ends (`Application.Exit`; ended after 30 seconds more if it does not). A page restored from the
  back/forward cache reconnects.
- **Limits.** Maximum sessions (`--max-sessions`, default 20; a browser over the limit is told the server is busy and
  tries again). A new session starts only for a page's hello: serve reads the first message of a WebSocket that
  names no session, within 10 seconds, checks it as the application will (`--client-keys`: by default its public key
  and its signature), and only then starts the application, to which it passes the hello. A connection that never
  says hello (a script, a scanner) starts no process and holds no place in `--max-sessions`; a hello refused closes
  with the application's 4401 and text. Planned: sessions per user, an idle timeout, a memory limit per process
  (cgroup or job object).
- **The key of a session.** A page that starts a session makes an ECDSA P-256 key pair with Web Crypto, whose private
  key script can use but not read (non-extractable), and sends the public key in its hello; the application binds its
  instance to the first key it gets, with a valid signature of that hello, and never replaces it. The key is kept in
  IndexedDB (database `winforms-nt-remote`, store `keys`) under a random id the tab keeps in `sessionStorage`, so a
  reload signs with it again; a new tab, cleared storage or a page whose key cannot be read makes a new key and starts
  a new session. Keys not used for 30 days are deleted when a new one is made, and a key is deleted when its session
  ends or refuses it. Without IndexedDB (some private modes) the key lives in the page's memory: the session works,
  but a reload starts a new one.
- **One viewer per session.** A second connection signed with the session's key (a duplicated tab, which copies
  `sessionStorage`) takes the session over, and the first is told why (4403) and stops. A connection that is not
  signed with it is refused (4401) and the session's connection is not disturbed. Shared viewing is an open question.

## Transport

- **Browser to serve: one WebSocket per session.** It is built like the MCP bridge
  (`tools/winforms-nt/Mcp/McpBridgeServer.cs`): `TcpListener`, an HTTP/1.1 upgrade, then
  `WebSocket.CreateFromStream`. TLS comes from `SslStream` with `--cert`, or from a reverse proxy in front. One socket
  carries everything: frames, input, clipboard and file transfers.
- **serve to application: a Unix domain socket per session** (Windows 10 and later have them too), in a directory
  only the user can open. Each browser connection is a new connection to the application, carrying WebSocket frames
  without an HTTP handshake, so serve relays messages as they are. An application started without serve
  (`WINFORMS_NT_REMOTE=127.0.0.1:8090`, the default) serves the page and the socket on loopback itself, for one user
  at a time.
- **Flow control.** The client acknowledges each frame (`ack <sequence>`). The server keeps at most 3 frames
  unacknowledged per session. While it waits, new damage is *merged* into the pending region and nothing queues, so a
  slow link shows fewer intermediate frames instead of falling behind.

## The protocol

Two kinds of WebSocket messages:

- **Text: JSON.** From the server, a call of `winforms-nt.js`: `{"c": "setBounds", "a": [3, 10, 10, 640, 480, 640, 480]}`
  (bytes as base64). The calls are those of the platform classes (`createWindow`, `setBounds`, `setVisible`,
  `setZOrder`, `setTitle`, `setCursor`, `setTextInput`, `clipboardWriteText`, `clipboardRefresh(request)` (read the
  browser's clipboard), `pickFiles`, `setDropEffect`, `setUploadLimit`, `notice` (a text in the status line),
  `download`, `endApplication`, the web view calls: `webviewCreate(window, id)`, `webviewBounds`, `webviewNavigate`
  (http and https only), `webviewHtml`, `webviewEval(id, request, script)`, `webviewScripts`, `webviewPost`...):
  `RemoteInterop` sends every call that has no result by its JavaScript name, and the client runs it from a list of
  allowed functions (`openUri` only for http, https and mailto). From the client: `{"t": "hello", "v": 1, "screen":
  [width, height, devicePixelRatio, dark, reduced motion, touch], "locale": {"languages": ["de-AT", "de"], "timeZone":
  "Europe/Vienna", "hourCycle": "h23"}}` first, then `{"t": "input", "e": [...], "x": [...], "f": [...]}` (the events of
  `takeEvents`, eight numbers each, the texts they refer to, and dropped or picked files), `{"t": "ack", "s":
  sequence}` and `{"t": "leave"}`. The hello also carries the page's public key, `"key": {"kty": "EC", "crv": "P-256",
  "x": ..., "y": ...}` (a JWK), and the id of the session it signs for, `"sid"` (16 random bytes in base64url, made by
  the page with the key). serve adds one call of its own, `__session` (the routing id that resumes the session).
- **Signed: every message of the page.** Each text the page sends is `{epoch}.{sequence}.{signature}`, a line end,
  then the JSON: the signature is ECDSA P-256 with SHA-256 of the UTF-8 of `{sid}.{epoch}.{sequence}`, the session and
  the counter, as r||s (64 bytes, Web Crypto's format), in base64url. The message itself is not signed: signing costs
  the same for an acknowledgement and a large upload, and the content is protected by TLS; the signature proves that
  the page holds the session's key, and the counter that the message is not a replay. The epoch is the time the page
  started (a reload starts a higher one, also when the clock went back) and the sequence counts the page's messages,
  across its reconnects. A page that unloads cannot wait for a signature, so the page signs its `leave` when it
  connects, with a sequence above any other (2^50): sent, it is the last message of its epoch. Signing is
  asynchronous: the messages are signed one after the other in a queue and go out in that order. Messages of the
  server are not signed: they travel over TLS like the page itself.
- **Binary: frames** (below).

Calls with a result are answered on the server: the screen comes from the hello and later resize and scale events,
the events and texts from the input messages (their text indices are moved so that several batches can wait
together), the wait blocks on them. Two answers come from the page as events: a web view's script result (event 19,
kind 5: the JSON, the request; `ExecuteScriptAsync` completes with it, and `WebBrowser`'s `InvokeScript` and document
wait for it while the loop runs) and a read of the browser's clipboard (event 23: the text, the request, whether it
could be read; the reader waits for it, at most 3 seconds, and a later answer is a clipboard event).

## Frames

The application draws as on the desktop: `RemoteWindow.Present(surface, dirty)` is called on the UI thread with the
window's surface and the changed rectangle.

1. **Capture (UI thread, fast).** The 64×64 tiles that hold the dirty rectangle are copied out of the surface,
   converted to RGBA, into pooled tile buffers that wait for the encoder; a tile drawn again before it is sent is
   overwritten, so damage not yet sent merges. The UI thread never waits for encoding or for the network.

   **Memory.** Besides the surface the application draws into, a window keeps one whole image: the shadow, what the
   client has. A tile that is not waiting is what the shadow holds, so the window's current picture is the shadow
   with the waiting tiles over it; a client that connects again gets it from there. Waiting tiles are a frame's
   worth at most, and only until it is sent (whole windows after a resize or a reconnection, a few tiles otherwise).
   At 1920×1080, scale 1, each image is 8 MB.
2. **Encode (one encoder thread per session).** A waiting tile that equals what the client has is skipped; the others are encoded as one of (solid, copy, raw and lossless are
   implemented; cached and lossy are planned):
   - **solid**: one color (backgrounds, cleared areas), 4 bytes.
   - **cached**: a tile the client already has, by its 64-bit hash. The client keeps the last 4096 tiles, so a menu
     that closes or a tab switched back costs a few bytes per tile.
   - **copy**: rows moved within the window (scrolling), sent first, as a copy of what the client already has. In each
     column of marked tiles, the rows that moved since the client's picture are found by matching rows against it
     (the distance voted by rows whose content is unique, then checked row by row); neighbouring columns that moved
     alike are one copy. A list or grid scrolled by a mouse notch then costs only the rows that came in. A scroll hint
     from the framework (`IPlatformWindowScroll`) could spare the search; it is not needed so far.
   - **lossless**: the tile XOR-ed with the client's previous content of that tile (indexed when it has 256 colors
     or fewer, see below), then deflate. Text and UI
     compress very well: an unchanged tile is all zeros, and a caret blink is a few bytes. The client inflates with
     the browser's native `DecompressionStream("deflate-raw")`.
   - **raw**: the tile as it is, when that is simpler than the XOR (new content, such as the rows a scroll brings in:
     the XOR of two unrelated pictures has the details of both). The simpler one has fewer pixels unlike the one
     before them.
   - **lossy**: WebP (JPEG as fallback) for areas that change on most frames and have many colors, such as video in
     `MediaPlayerView`, animated charts or photos being dragged. A tile reverts to lossless when it stops changing,
     so it ends sharp.
3. **Send.** One binary message per window update: the sequence number and the window id (u32), the surface size
   (u16 each), then the tile operations deflated together (raw deflate). Each operation is a kind (1 solid, 2 XOR,
   3 copy, 4 raw), x, y, width and height (u16), then a color (RGBA, solid), the row the rows come from (u16, copy) or
   the tile's pixels (XOR-ed with the client's, or raw). With the kind's bit 0x80 (XOR and raw), the pixels are
   indexed: a count less one (u8), that many RGBA colors, then an index (u8) per pixel. A tile of a user interface has
   few colors (text anti-aliased on a background; a grid's tiles have about 60, rarely more than 120), so a tile with
   256 colors or fewer is sent indexed: a third less after deflate than RGBA, measured on the rows a grid scroll
   brings in. The client keeps
   each window's pixels, applies the operations to them and puts the changed tiles on the canvas; a frame for a size
   the window no longer has is dropped (the server sends the window again at its new size).

**Scale.** The surface is drawn at the client's devicePixelRatio, like the desktop backends at the monitor's scale,
so text is sharp on HiDPI screens. That costs DPR² the pixels; a cap (for example 1.5 on slow links) is planned.

**Animations.** `IPlatformFrameClock` is driven by the server, at 60 fps when the link keeps up and otherwise at the
acknowledgement rate. `PrefersReducedMotion` comes from the client.

**Measuring.** `WINFORMS_NT_REMOTE_STATS=1` writes a line per wheel event, present and frame to the standard error
(`WINFORMS-NT-STATS t=<ms> ...`): how long the wheel took to handle, the rectangle presented, each frame's operations
by kind, its size before and after deflate, and the encode and deflate times.

A grid scroll (AllControls, the DataGridView page at 1280×800, scale 1, 20 mouse notches of three rows, 75 ms each
way): the grid is presented about 15–20 ms after each notch, encoded in about 10 ms and deflated in about 1 ms; the
rows that moved are a copy, and the 75 rows that come in are about 20 KB (26 KB before the indexed tiles). At
1 Mbit/s the scroll ends 13% sooner with indexed tiles. Compared on the same rows: PNG-style row filters before
deflate make them larger (text on flat backgrounds already repeats), leaving the alpha out saves 1%, the highest
deflate level 4%; WebP lossless would be about a third smaller again, at about 12 ms per frame and a native library.

Measured (tests/remote/run.sh, AllControls at 1280×800, scale 1): the first page is about 165 KB; two clicks on a
button, with the repaints they cause, about 7 KB; switching to a tab that repaints most of the window, about 200 KB.

### Local scrolling

The wheel or a finger over a panel, list, tree, grid, text box or drop-down moves it in the page at once, before the server
answers, as RDP moves the pixels it has and then paints what came in: a notch used to show
nothing for a whole round trip and then jump. Measured on a link of 150 ms each way (Northwind at 1024×600): the page
moves 45–50 ms after a notch (it was about 410 ms), smoothly, and ends on the server's picture.

`remote-scroll.js` and `RemoteFrames.Regions.cs` (the wire format) are the same in WinForms-NT, WPF NT and MAUI NT: change
them in all three. What differs (when a press becomes a pan, the release velocity, the curve of a fling) is in the rules
each remote client gives the script, so each stack flings as it does on the desktop.

- **The regions.** With its pixels, each frame carries the window's scroll regions when they changed (operation 5,
  `RemoteFrames.ScrollRegion`): the visible `ScrollableControl`s that scroll on an axis and take the wheel as
  `ScrollableControl` does (one wheel unit, one pixel; no `MouseWheel` handler, no wheel code of their own), and the
  lists, trees, grids, multiline text boxes and combo box drop-downs (`Control.NTScrollArea`: whether they scroll by rows or pixels, the
  heights of the rows around the first one, their headers and frozen parts), and the controls of
  `System.Windows.Forms.Modern` that scroll (`GanttView`, `SchedulerView`, `OrgChart`, `HeatmapCalendar`, `Timeline` and
  the other workflow lists, Markdown and HTML views, `ChatBox`, and `KanbanBoard`, whose board and lanes are regions of their own:
  `Control.NTScrollAreas`), each with
  its visible client area, scroll position and largest position (device pixels), its axes, the device pixels of a
  wheel unit, and the parts of it where a control takes the wheel itself (controls with wheel code
  or a handler: `Control.NTMayTakeWheel`), where nothing is predicted. `RemoteWindow` collects them at each
  present, so the positions are those of the frame's pixels.
- **The prediction.** A wheel event goes to the server as before. The page also picks the region the server will
  scroll (the innermost one at the point that can still scroll that way, as scroll chaining does) and moves its
  target position by the same wheel units; the position shown follows the target (most of the way each animation
  frame, a notch in about 100 ms). The window's pixels stay what the server sent: the region is drawn on the canvas
  from them, moved by the distance between the position shown and the frame's position. Each frame with a new position
  shortens that distance, so the server's rows replace the gap without a jump.
- **The strip that came in.** What the server has not sent yet has the region's background color at first (the most
  common color in it), so nothing flickers on a fast link; when its rows are later than 150 ms (`LATE_MS`) it shimmers, a
  light that crosses the region, until they come (a plain tint with reduced motion). RDP shows the old pixels twice there.
- **What stays in place.** Headers and frozen columns are parts of the region that move on one axis or not at all; scroll
  indicators drawn over the content are drawn again where they are.
- **Under a finger** the page applies the server's own rules (RemotePlatform.Touch.cs): a press becomes a pan after
  8 CSS pixels unless the finger was held still 450 ms, the axes lock on the first movement, the finger's pixels
  become whole wheel units with the rest kept, from the control under the point where it went down; the position
  shown is the finger's, at once, with no easing. After the lift the page runs the fling (the velocity estimate of
  NTVelocityTracker, the curve of NTFling) and sends each animation frame's step to the server as a numbered fling
  event, which the server applies to the content the finger panned, as it applies the finger's moves: one curve, so
  the frames that come back show what the page predicted, however late they come (two curves, one on each side, drift
  apart on a slow link, and the content jumped back when the frames came). A step that no region takes ends it (the
  server bounces the content, NTOverscroll); where the page predicts nothing, the server ignores the steps once one is
  not taken. Measured
  with a 200 px drag on a link of 150 ms each way (Northwind on a phone): the content moves with the finger from the
  first event (43 ms), where it moved 425 ms later in three jumps.
- **A dragged scroll bar.** A region says where the thumbs of its scroll bars are and where they run
  (`Control.NTDragBars`; not the overlay indicators): the page moves the thumb with the pointer and the content with it,
  at the same share of the track as `NTScrollBar`. The arrows and the track of a scroll bar wait for the server.
- **The keys.** The list, tree or grid with the keyboard says how many presses of an arrow key only move its selection
  before it scrolls, and what an arrow and a page key then scroll (`NTScrollKeys`): the page counts the presses the
  server has not answered yet. The selection itself is drawn by the server. Sideways keys, multi-column lists and
  text boxes wait for the server, and a panel has no scroll keys in Windows Forms.
- **The focused text box on a phone or tablet** lies under the browser's own text field, which scrolls by itself, at
  once: the page moves the box's pixels to the field's position (`onTextScroll`) and sends it (`TEXTSCROLL`, numbered);
  the server's position goes to the field only after it rested for a second (`MIRROR_REST_MS`), so a late answer never
  pulls it back.
- **Reconciliation.** The page's move, wheel and frame events carry a sequence number (their last slot); the server
  applies them in order and sends, with each window's regions, the last one it applied as of the frame's pixels
  (`RemotePlatform.AppliedInput`; the regions go with the pixels, in the same `Present`). The page keeps each local
  scroll with the number of the event it predicts and shows the frame's position plus the local scrolls the frame
  does not include yet. So a wrong guess (the server scrolled another control, or nothing, or further) lasts one round
  trip, and the gap shown is never more than the input in flight uncovers. A local scroll no frame acknowledges (the
  server did not repaint) is forgotten after four times the measured acknowledgement time (0.5 to 4 s).
- Not predicted: the wheel over the lane headings of a `KanbanBoard` (it scrolls the board sideways), the keys of the
  Modern controls, a `DataGridView` from right to left, or with more than 5000 rows some of which are hidden,
  controls with their own wheel code, and touchpad momentum beyond what the wheel events say.

`tests/remote/scroll.js` checks each kind behind a link of 100 ms each way: the page moves first, the server ends where
the page did, nothing goes backwards, the strip is plain and then shimmers.

## Input

- **The client captures and the server interprets.** DOM events are translated to the backend's numeric events by
  `winforms-nt.js`: keys to `Keys`, mouse buttons and wheel deltas, touch to pointer events. They are batched per
  animation frame and mouse moves are coalesced, then sent as `input`. `RemotePlatform.ProcessEvents` waits on the
  queue (and `Wakeup`) and delivers to the window's `IPlatformWindowSink`, so the controls see ordinary input.
  Double-click counting, hover, drag thresholds and `Control.ModifierKeys` are worked out on the server from the
  events, as with every other backend.
- **The pointer is local.** The client draws the mouse pointer itself, with the cursor shape the server last set
  (`cursor`, as CSS cursors or a custom PNG). Moving the mouse never waits for a round trip, only what it causes
  (hover highlights) does.
- **The on-screen keyboard.** iPhone Safari opens it only for a focus made while the page handles the user's tap,
  and a quick tap on a far link lifts before the server's answer to its touch arrives. So the page decides on the tap
  itself: each window tells it, with its frames, where its controls that take text are (`setTextAreas`, the visible
  ones `NTTopLevelWindow.AcceptsTextEditingAt` accepts); a tap that lifts on one opens the keyboard there and then (the
  server's answer, `armKeyboard`, still counts when it comes in time). The server's text input calls carry the fingers
  lifted it has seen (`RemotePlatform.TouchUps`): one decided before the server saw the tap that opened the keyboard
  does not close it (it would, and a reopening outside the tap is refused).
- **Points during a press.** From a press to its release, the page measures a window's points from where the window
  was at the press, and so does the server (`RemotePlatform`, the press origin). The server moves the window meanwhile
  (a dragged caption or border, a form that follows the pointer) and the page shows each move a round trip later;
  measured from where the page shows the window, the points would be off by the moves not shown yet, and on a slow
  link a dragged dialog would swing back and forth.
- **Text input and IME.** The page's hidden text field takes composition and dictation, and on phones the soft
  keyboard. `textInput` positions it at the caret, so the candidate window appears in the right place. Committed text
  and compositions go to `OnTextInput` and `OnTextComposition`.
- **Keys the browser keeps.** Ctrl+W, Ctrl+T, Ctrl+N and F11 belong to the browser and cannot be taken. Ctrl+R, F5,
  Ctrl+S, Alt and F10 can be (`preventDefault`). That is the same list as the browser backend's
  ([WASM.md](WASM.md)).

## Windows and screens

- **The browser viewport is the screen.** `GetScreens` returns one `PlatformScreen` the size of the viewport (CSS
  pixels) at the client's scale. Resizing the browser changes it and the application sees a display change.
- **Each top-level window is a canvas** positioned in the page, with the window chrome drawn by WinForms-NT itself
  (as in the browser backend's page). Owned windows, popups, menus and tooltips are canvases above their owner, in the
  server's z-order. `KeepsWindowsOnScreen` is true.
- **The main form is the page** (`MainFormIsSurface`), as in the browser backend's page mode: the main form fills
  the viewport without chrome, and dialogs float over it. `WINFORMS_NT_REMOTE_PAGE_MODE=0`
  (`Remote.MainFormIsPage`) makes it a window like the others, with the caption and borders WinForms-NT draws.
- **One UI thread.** WinForms-NT has one UI thread per application (`NTDispatcher`: the thread that creates the first
  window), so the platform has one loop and every window's events are handled there.
- **The page title and favicon** follow the main form's text and icon.

## Platform services

| Service | Remote backend |
|---|---|
| Clipboard | Copy: `clipboard` to the client, which writes it with the async Clipboard API. Paste: on Ctrl+V and Shift+Insert the client reads the clipboard *before* sending the key, so `Clipboard.GetText()` in the key handler sees it. A paste without the key (Edit > Paste, a context menu, a button): when the page has lost the focus since it last saw the clipboard (the user may have copied elsewhere), the first read of the clipboard asks the page (`clipboardRefresh`), which reads it with the Clipboard API (the browser asks for the permission once) and answers; without permission, focus or answer, the application's clipboard is what it gets. Text and PNG. Without permission, a session clipboard on the server is used (copy and paste inside the application). |
| Open file dialog | The browser's file picker (`pickFiles`): the chosen files are uploaded into a temporary directory and their paths returned. When the click that opened the dialog reached the server too late for the browser to count it, the page asks for one more click. Files larger together than `WINFORMS_NT_REMOTE_MAX_UPLOAD` are not read: the page says so in its status line and the dialog is cancelled; large files show their progress there while they are read and sent. The managed dialog over the server's files only with `WINFORMSNT_REMOTEFILES=Server` (`NativeUI.RemoteFiles`), for trusted users of an internal tool. |
| Save file dialog | The application writes to a temporary directory, and once the file is written and closed it is sent to the browser as a `download`. |
| Drag and drop | Files or text dragged from the user's computer onto a window are WinForms' `DragEnter`, `DragOver`, `DragLeave` and `DragDrop` on the control under the pointer that allows drops, as on a desktop. While dragging, a page cannot read what is dragged (only that it is files or text), so the control sees pending data (`PlatformDataContent.IsPending`, as with WinForms-NT's Android and iOS backends): `GetDataPresent(DataFormats.FileDrop)` (or `UnicodeText`) is true, with no paths (no text) yet; its answer (`e.Effect`) is the browser's drop cursor (none, copy, move, link), from the server's answer to the previous move (`setDropEffect`). At the drop the files are uploaded into a folder of the session on the server (only its user can open it; removed when the application ends) and `DragDrop` gets their paths; dropped text is `DataFormats.UnicodeText` and `Text`. A drop the control does not accept is not uploaded. At most `WINFORMS_NT_REMOTE_MAX_UPLOAD` per drop (40 MB by default): a larger drop is refused in the page, which says so, and nothing is dropped. Dragging out of the application is not supported. |
| `Process.Start` of a URL, `OpenUri` | `openUri` opens a new tab; only http, https and mailto are allowed. |
| Printing | Runs on the server. Planned: `PrintDocument` prints to a PDF in the temporary directory, sent as a download (the browser prints it). |
| Message boxes, `ShowDialog`, modal loops | Unchanged: the server's UI thread blocks as on the desktop (`CanBlock` true). |
| `WebBrowser`, `WebView2` | An `<iframe>` positioned over the control, in its window's element. Navigation happens on the client, so it reaches sites the user can reach. That is not the server's network, and is documented as a difference. Only http and https pages are shown (a `file:` or another scheme fails its navigation). A page of another origin can only be shown and posted to (`parent.postMessage({ wfnt: message }, '*')`); the application's own HTML (`NavigateToString`, `DocumentText`) is a document of the page's origin with the bridge and the document-created scripts first in it, served by a service worker of the page (`remote-webview-sw.js`, under `webview/`) with a policy of its own, because the page's policy (its own scripts only) would also be the policy of a srcdoc document and stop its scripts; service workers exist in secure contexts only (HTTPS, localhost), elsewhere the document is a srcdoc without scripts. `ExecuteScriptAsync` completes with the page's answer. |
| Media (`MediaPlayerView`) | Decoded on the server (GStreamer and the other media backends) and sent as tiles (lossless). No sound. |
| Notify icons, system media controls | None (`null`). |
| `Beep`, `SystemSounds` | Played by the client. |
| Culture, time zone, dark mode, high contrast, reduced motion | From the client's `hello`. When the platform starts (before the first form) the application's `CurrentCulture` and `CurrentUICulture`, and those of new threads, are the culture of the browser's first language .NET knows (`navigator.languages`), with the browser's hour cycle (12 or 24 hours), unless the application set its own first or `WINFORMS_NT_REMOTE_CULTURE=server`. The browser's time zone is `TimeZoneInfo.Local` on Linux and macOS (`TZ`, set then); on Windows it stays the server's. `Remote.BrowserCulture` and `BrowserTimeZone` tell them either way. |
| Accessibility | Not yet. Later: the accessibility tree (`PlatformAccessibilityTree`) mirrored into hidden ARIA DOM elements, so screen readers work. |
| MCP | Works: the application process can `EnableMcp()` on the server (or run with `WINFORMS_NT_MCP=1`, which serve passes on), and `winforms-nt mcp` on the server drives it like any headless application. |

## Security

- **Authentication belongs to the host.** serve has the token (`--token <secret>` or `--token auto`: the page needs
  `?token=`), refuses another address than loopback without one, and `--insecure` for a reverse proxy in front that
  authenticates. Planned: an authentication hook (a .NET class that sees the HTTP request and returns a user, or
  refuses).
- **Sessions are bound to a key of the browser** (the design of Wisej.NET's `validateClient: "key"`;
  `WINFORMS_NT_REMOTE_CLIENT_KEY`, [Sessions](#sessions)). The application binds its instance to the public key of the
  first page that signed its hello, and checks every later message, on any connection, against it
  (`Transport/RemoteClientKey.cs`): a counter is accepted once (an anti-replay window: a lower epoch than the last is
  refused, a higher one starts again, and within an epoch a sequence is accepted once up to 64 below the highest, for
  messages still on the way from a socket the page replaced). A message that is not signed with the key, or whose
  counter was used, is not processed, and its connection is closed with 4401. A hello that is refused leaves the
  session's connection alone: the application replaces its connection only after the new one proved the key. So a
  routing id or a socket address copied from the browser (its developer tools, a log, a proxy) does not open the
  session, and a captured message cannot be sent again. Under serve a refused page starts a session of its own; an
  application that serves itself (no serve) has only the one session, and a second browser is told "This application
  is open in another browser."
  - *Limits.* Script running in the page (an extension, injected script) can still ask the browser to sign, as it
    can click. A duplicated tab copies `sessionStorage` and so has the key: it can take the session over, in the same
    browser. Without IndexedDB a reload starts a new session. Web Crypto exists only in secure contexts (HTTPS, or
    `localhost` and `127.0.0.1`): with keys required, a page served over plain http from another address says "This
    application needs a secure connection (HTTPS)." and does not connect, so off loopback HTTPS is needed (`--cert`
    or a reverse proxy), or `WINFORMS_NT_REMOTE_CLIENT_KEY=optional` (such a page then gets an unbound session).
  - *The routing id.* serve's id of a session (random, 256 bits) is sent to the page over the WebSocket and kept in
    the tab's `sessionStorage`; the page sends it back in the WebSocket's address when it reconnects (never in a
    cookie or the page's address). It only finds the session: it is no longer a credential. The WebSocket upgrade
    checks `Origin` against the page's host. The `--token` is in the page's address (`?token=`), for links handed to
    users; an authenticating proxy is the stronger choice.
- **TLS.** Required for anything not on loopback: `--cert` (a PKCS#12 file, `--cert-password`) or a reverse proxy.
- **Process isolation.** One process per session. Planned: the process as another OS user (`--run-as`) or in a
  container. The socket between serve and application is current-user only. The application process opens no network
  listener.
- **Exposure is opt-in.** No server file browsing without `WINFORMSNT_REMOTEFILES=Server`. Links are limited to
  http, https and mailto. Upload size is limited (`WINFORMS_NT_REMOTE_MAX_UPLOAD`, in the page before it reads the
  files and on the server). Clipboard writes go only from the application to the client's clipboard; it is read for a
  paste only (the paste event, or a read of the application's clipboard after the page lost the focus, which the
  browser allows only with the user's permission). The page is served with a Content Security Policy that allows its
  own scripts only, and may not be framed by another site.
- **Hooks.** `Remote` (`System.Windows.Forms.Remote`, the counterpart of `McpOptions`) lets the
  application see and refuse what goes between the server and its user's computer, on the UI thread before anything
  is written or sent: `Uploading` (the names and sizes of files picked or dropped: refused, the dialog is cancelled or
  nothing is dropped, and the page says so), `Downloading` (name and size), `OpeningUri` (the link) and
  `WritingClipboard` (the text, or an image: refused, it stays on the application's own clipboard). Everything is
  allowed unless a handler sets `Cancel`; a handler that throws refuses. Not done yet: logging the session's user.
- **Logs.** serve prints each session's start (with the browser's address and the process id) and end (exit code,
  duration). Planned: input rate and message size limits.

## Hosting

```bash
winforms-nt serve App.exe                           # http://127.0.0.1:8080/, loopback only
winforms-nt serve --port 443 --host 0.0.0.0 --cert site.pfx --token auto --max-sessions 50 App.dll
winforms-nt serve --leave 30 --keep 60 App.dll      # longer grace times after a closed tab, a lost connection
winforms-nt serve --app /crm=Crm.dll --app /sales=Sales.dll   # two applications: /crm/ and /sales/
```

- **Several applications on one port.** `--app /path=App.dll`, repeated, serves each application under its path
  (the page's scripts and its WebSocket are relative to it); the root lists them, and `--token`, `--max-sessions`
  apply to each.
- **A container.** `deploy/Dockerfile` builds an image with the runner, the Northwind dashboard and Relay CRM (or
  the applications of the `APPS` build argument), ready for Fly.io, Railway or any Docker host, whose proxy gives
  the HTTPS address: [deploy/README.md](../deploy/README.md).
- **serve does not end on an error.** A connection that fails (garbage, a request cut short, a WebSocket that breaks)
  ends that connection; a connection must finish its TLS handshake and its request within 15 seconds, so idle
  connections cannot hold every socket; serve takes at most as many connections at once as its file handles allow
  (RLIMIT_NOFILE less what the runtime and the sessions need: running out of handles made the runtime's socket layer
  fail where serve cannot catch it), the system queuing the next ones; a failed accept (the system out of sockets or file handles) is logged and
  retried after a pause; the end of a session, the sweep of abandoned sessions and the cleanup at exit catch what they
  meet; a log line that cannot be written (a closed terminal, a pipe whose reader is gone) is dropped; a second stop
  signal during the exit is the runtime's shutdown. Anything else is logged ("unexpected error") and is a bug.
- **Memory per session.** Each session is a process. serve starts it with a first-generation GC budget of 4 MB
  (`DOTNET_GCgen0size=0x400000`, unless `DOTNET_GCgen0size` is set for serve): by default the GC lets tens of MB of
  garbage pile up before it collects (its budget is sized from the CPU cache, not from the number of processes). With
  the Northwind dashboard at 1024×600, scrolled: 109–113 MB of private memory per session by default, 90 MB with
  the 4 MB budget, and no slower (the wheel's repaint 2 ms, the worst 9 ms either way). The scroll layer that the
  mouse wheel gets (NTScrollLayer) has a margin of a quarter of a viewport above and below, a finger's a viewport:
  it takes about 7 MB of that session with the margin of a finger, and saves the worst repaints of a scroll
  (about 45 ms without it).
- **The page.** serve gives a minimal page (the scripts, the window elements, a "connecting" and "ended" state).
  Planned: a host's own page that includes the script with `WinFormsNT.connect({ url, token, element })`, so the
  application can live inside an existing web site.
- **Embedding in ASP.NET Core** (later; a small optional package):
  `app.MapWinFormsNT("/app", new RemoteHostOptions { Application = "App.dll" })`. The host's authentication,
  routing and TLS would apply.
- **Scaling.** A session is pinned to its server (sticky routing on the session path). For capacity, measure
  per-session memory and CPU for the application.

## Tests

- **Unit** (`tests/System.Windows.Forms.Tests/Remote`): `RemoteBackendTests`: frames applied as the client does end
  equal to what the application drew, a small change sends only its tiles, unchanged pixels send nothing, at most a
  few frames wait for acknowledgements and the latest pixels win, a resized window is sent again at its size, a client
  that connects again gets every window in full; the JSON of calls; a client that connects again gets the page's state
  in order (and nothing destroyed, no beeps) plus its own screen size as a resize; texts of several input batches keep
  their events; the application ends when nobody comes back; the browser's locale from the hello (the first culture
  .NET knows, the hour cycle, the time zone; an application's own culture and `WINFORMS_NT_REMOTE_CULTURE=server`
  win); the upload limit (told to the page again when it connects again, larger files refused); `Remote`
  refusing uploads, downloads, links and clipboard writes; the read of the browser's clipboard (and its late answer),
  the web views and their last document for a client that connects again, and the options (page mode, touch, server
  files). `RemoteClientKeyTests`: the anti-replay window (in order, out of order within 64, duplicates, below the
  window, a higher epoch, a lower one, nothing after the leave), signatures made as Web Crypto makes them (.NET's
  ECDsa, r||s) and tampered texts, counters, keys, malformed lines and JWKs, the three policies. `RemoteHostKeyTests`:
  the first signed hello binds its key, an unsigned or replayed message closes its connection (4401) unprocessed, a
  hello of another key is refused while the session's connection keeps working, a reload signs a higher epoch and the
  old one is refused, a duplicated tab takes over (4403), `optional` and `off`. `PlatformSelectionTests`: the short
  name `remote` finds the backend by its attribute. 57 tests in `Remote/`.
- **End to end** (`tests/remote/run.sh`, Playwright and Chromium, through `winforms-nt serve`; the applications are
  checked through their MCP on the server):
  - `e2e.js`: `samples/AllControls` (no backend next to it: the runner's copy is loaded as a startup hook), a page in
    Chromium: the main form is the page; its pixels equal the application's own picture of the form (MCP screenshot,
    the animated marquee aside); clicks and typing (umlauts included) reach the controls; a blocking
    `MessageBox.Show` opens in the page and returns the answer clicked there; a reload returns to the same process
    with its state; File > Exit ends the application with exit code 0 and the page says so. Sizes are printed.
  - `leave.js`: closing the tab ends the application, a reload does not.
  - `keys.js` (a copy of AllControls with the DLL next to it): every message on the wire carries its signature line
    and the hello its key; another browser given the session's routing id is refused (4401), with no key or its own,
    and the page keeps working; a captured hello and input sent again on a socket of their own are refused; a reload
    returns to the same instance with a higher epoch; the page at the computer's own IP over http (not a secure
    context) says it needs HTTPS and does not connect.
  - `drop.js` (`tests/remote/apps/WinFormsDropProbe`, which references the backend): files and text dragged onto a
    drop target reach it, with the drop cursor it chose while dragging; with a limit of 3 MB a 4 MB file is refused in
    the page and a 2 MB one arrives whole, its progress in the status line.
  - `features.js` (`tests/remote/apps/WinFormsFeatureProbe`, without the backend, served with
    `WINFORMS_NT_REMOTE_PAGE_MODE=0` and `_TRACE=1`): a click on a button that reads the clipboard gets the browser's;
    a WebView2 is an iframe of the page over its control, its scripts' results come back from the page, its document
    and the application post messages both ways, a click in the document reaches its script, a navigation to `file:`
    is refused; the main form floats; the trace has the events and frames.
  - `scroll.js` (`tests/remote/apps/WinFormsScrollProbe`), behind a link of 100 ms each way: a panel, a list, a tree, a
    list view, a grid, a list with rows of different heights and text boxes, under the wheel, a finger and a fling ("Local
    scrolling").
  - `compat.js`: an unmodified Windows build, `tests/binary-compat/apps/CustomerDesk` (net8.0-windows, compiled
    against Microsoft's reference assemblies, its `CustomerDesk.exe` named), served through `winforms-nt run` and the
    compat directory: it runs on the remote backend; the page shows the application's pixels exactly; a click on a
    row of the grid selects that customer and a click on a tab switches it; typing (umlauts included) edits the bound
    text box and the grid follows, typing in the tool strip's filter box filters the grid; a reload returns to the
    same instance with its state and shows it again; File > Exit ends it with exit code 0.
- Checked by hand (before the move to this repository): two browsers get two processes; SIGTERM and SIGKILL of the
  broker end its sessions.

## Phases

1. **Core (done).** The remote backend, the protocol, solid and lossless tiles, flow control, the display client,
   `winforms-nt serve` (token, loopback by default, `--cert` for TLS, `--max-sessions`, `--keep`, `--leave`), the
   clipboard, uploads and downloads through the file dialogs, drops, web views, the locale, keys and signed messages,
   reconnect, unmodified Windows builds through the runner, unit and end-to-end tests. Enough for internal tools on a
   LAN.
2. **Production.** The authentication hook, `--run-as`, idle limits, logs of the session's user, printing to a PDF
   download, more measurements (latency at 50 and 150 ms, memory per session).
3. **Rich content.** Cached and copy tiles (the scroll hint), lossy tiles for video and animation, a desktop mode
   (windows with their chrome), checking mobile browsers (touch, soft keyboard: the code is there, untested
   remotely).
4. **Later.** Accessibility mirrored to ARIA, audio, ASP.NET Core embedding, shared sessions.

## Decisions

- **Pixels, not drawing commands.** Streaming GDI+ calls to a canvas would use less bandwidth for text-heavy screens,
  but the client would have to reproduce SDM's rendering exactly: its fonts, text shaping, antialiasing, clipping and
  image codecs. Text is measured on the server, so any client difference shifts layouts and truncates text. Pixels
  are right by construction, and tiles with caching, XOR and deflate make UI pixels cheap. Command streaming can be
  revisited for specific controls once pixels are measured.
- **One process per session.** WinForms keeps per-process state and assumes one UI thread. Sharing a process would
  mean making every static in the framework session-aware, and one crash or infinite loop would take all users down.
  Process start costs roughly 100–300 ms and some memory, which is acceptable for interactive sessions. A pool of
  pre-started processes can hide the start time later.
- **A broker in front.** TLS, authentication and limits stay in one process that does not run application code. The
  application never listens on the network, and restarting it never drops the listener.
- **The broker is the runner.** `winforms-nt serve` starts each session the way `winforms-nt run` starts an
  application, so the same command serves compiled Windows builds (the compat directory, which carries the backend)
  and WinForms-NT applications (their own backend, or the runner's as a startup hook). It needs no ASP.NET: the HTTP
  and the WebSocket upgrade are the backend's own small code (`RemoteHttp`), compiled into the runner.
- **Our own protocol over WebSocket, not VNC, RDP or Xpra.** Those work today for the X11 backend (Xpra or noVNC with
  an X server, a stopgap) but see a desktop, not windows. They don't know the caret position for the IME, the cursor
  shapes, the clipboard formats, the file dialogs or the DPI, and need an X server or a Windows session per user.
  WebRTC was considered for video and audio; it adds STUN/TURN and is kept for audio later.
- **A backend of its own, not the browser backend on a server.** The first version ran the browser backend itself on
  the server, with a socket behind its interop class: little new code, but the WebAssembly backend then carried the
  server's code and page, and the two could not be separated. The remote backend is its own assembly, started from a
  copy of the browser backend's platform classes and script; the browser backend has nothing of it.
- **JSON for calls, binary for frames.** Calls are few and small, and JSON keeps them readable in the browser's
  developer tools; frames are almost all of the bytes.
- **The session's routing id in `sessionStorage`, its key in IndexedDB.** Both survive a reload of the tab (the most
  common way to lose the connection) but are not shared with another tab, and neither goes into a cookie. The id is
  a bearer value anyone who sees it could use; the key's private half cannot be read by script, so the session is
  bound to the browser that made it, and every message proves it.
- **Signing every message, not only the hello.** A signed hello alone would bind the socket, not the messages: a
  relay or a proxy that saw them could inject its own. The cost is one ECDSA signature per message (a frame's
  acknowledgement included), a fraction of a millisecond in the browser (tests/remote/keys.js prints it).

## Open questions

1. **Shared sessions.** Should a second viewer (support, training) be able to watch or co-drive a session? The frames
   could fan out easily, but whose input wins?
2. **Audio.** Is sound needed for the first users (media, alerts beyond `Beep`)? It decides whether WebRTC comes early.
3. **Session per user or per tab.** Should two tabs of the same user share one application (multiple windows), or
   start two? Per tab is simpler, and is the default here.
4. **Windows server specifics.** Running sessions as other users needs a service and `CreateProcessAsUser` on
   Windows. Is Windows Server a target, or Linux containers first?
