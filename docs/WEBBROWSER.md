# WebBrowser plan

Goal: `System.Windows.Forms.WebBrowser` with the Windows Forms public API, hosted by the modern system web engine
of each platform:

| Platform | Engine | Binding |
|---|---|---|
| Windows 10/11 | Microsoft Edge WebView2 (Chromium, evergreen runtime preinstalled on Windows 10/11) | `Microsoft.Web.WebView2` package, Core API only (`CoreWebView2Environment`, `CoreWebView2Controller`); not its WinForms control |
| macOS | `WKWebView` (WebKit.framework, part of the OS) | Objective-C runtime interop (`objc_msgSend`, a small hand-written binding), because the TFM stays `net10.0` (no `net10.0-macos` workload) |
| Linux, X11 (and XWayland): the X11 backend, or SDL3 on X11 | WebKitGTK 6.0 (GTK 4), a child window of the backend's X window | P/Invoke to `libwebkitgtk-6.0.so.4` |
| Linux, Wayland: the Wayland backend, or SDL3 on Wayland | WPE WebKit 2.0, rendered offscreen and painted by the control | P/Invoke to `libWPEWebKit-2.0.so.1`, libwpe 1.x, WPEBackend-fdo 1.x |
| Android | `android.webkit.WebView` above the WinForms-NT view | the .NET for Android bindings (`System.Windows.Forms.Android`) |
| iOS | `WKWebView`, a subview of the WinForms-NT view | the .NET for iOS bindings (`System.Windows.Forms.iOS`) |

**Linux requirements.** The engines are the system's and are not in the package. WebKitGTK 6.0 is not installed by
default on Ubuntu 24.04: `sudo apt install libwebkitgtk-6.0-4` (it pulls GTK 4; Fedora: `webkitgtk6.0`, Arch:
`webkitgtk-6.0`). WPE WebKit 2.0: `libwpewebkit-2.0-1` and `libwpebackend-fdo-1.0-1` (Debian 13, Ubuntu 25.04+,
Fedora 40+). Without the engine the rest of the application runs: `WebBrowser` shows "Web content is not available on
this platform", the WebView2 control's `EnsureCoreWebView2Async` throws `WebView2RuntimeNotFoundException` whose message
names the missing library and the package to install, and the same text goes to the standard error once
(`NTWebViewSite.ReportEngineUnavailable`, from the host's `LastError`).

**WebKit's sandbox on Ubuntu 24.04.** WebKitGTK 6.0 and WPE WebKit run web pages in a sandbox (bubblewrap), which needs
unprivileged user namespaces. Ubuntu 24.04 allows these only to programs with an AppArmor profile, and has none for
bubblewrap; WebKit then ends the whole process. The Linux host therefore starts bubblewrap once before WebKit
(`WebKitSandbox`): when that fails, the application goes on without web views, as without the engine, and the controls,
the exception and the standard error say why and what to do. The sandbox is never turned off. (Ubuntu 25.04 and later
install a profile for bubblewrap.) To allow it:

- On one computer, for example a developer's, Ubuntu's own profile:

  ```sh
  sudo apt install apparmor-profiles
  sudo cp /usr/share/apparmor/extra-profiles/bwrap-userns-restrict /etc/apparmor.d/
  sudo apparmor_parser -r /etc/apparmor.d/bwrap-userns-restrict
  ```

- With an application you ship, a profile for its executable only, installed by its package (.deb) as
  `/etc/apparmor.d/myapp` and loaded with `apparmor_parser -r` after the installation. It applies to the application's own
  executable, not to `dotnet MyApp.dll`:

  ```
  abi <abi/4.0>,
  include <tunables/global>

  profile myapp /opt/myapp/MyApp flags=(unconfined) {
    userns,
  }
  ```

The rule "no native calls in the controls" stays: the engines live in the platform layer, exactly like SDL3. The
`WebBrowser` control in the core talks to an abstraction and never sees a handle.

## Architecture

```mermaid
flowchart TB
    wb["<b>WebBrowser</b> (core,<br/>managed)<br/>WebBrowser API, events,<br/>HtmlDocument subset"]
    iface["<b>IPlatformWebView</b><br/>bounds, clip, navigate,<br/>script, events, capture"]
    subgraph hosts ["Hosts"]
        direction LR
        wv2["<b>WebView2Host</b><br/>Windows"]
        wk["<b>WKWebViewHost</b><br/>macOS"]
        gtk["<b>WebKitHost</b><br/>Linux"]
        headless["<b>HeadlessWebView</b><br/>tests"]
        wv2 ~~~ wk
        gtk ~~~ headless
    end
    wb -- calls --> iface
    iface -- "implemented by" --> hosts
```

- `IPlatform.CreateWebView(IPlatformWindow host)` returns an `IPlatformWebView`, or `null` when the platform has no
  engine (the control then paints "Web content is not available on this platform" and raises no navigation).
- `IPlatformWebView`: `SetBounds(Rectangle)` (in window pixels), `SetVisible`, `SetClip(Rectangle[]?)`, `Focus()`,
  `Navigate(Uri)`, `NavigateToString(string)`, `GoBack/GoForward/Reload/Stop`, `ExecuteScriptAsync(string)`,
  `PostWebMessage(string)`, `CaptureAsync()` (bitmap), `ZoomFactor`, `UserAgent`, `DevToolsEnabled`, `OpenDevTools()`
  (Edge WebView2 only; the other engines keep the defaults: no switch, nothing opens), events: `NavigationStarting`
  (cancelable), `NavigationCompleted`, `SourceChanged`, `TitleChanged`, `NewWindowRequested`, `ProgressChanged`,
  `WebMessageReceived`, `FocusLeaving(forward)`, `ContextMenuRequested`.
- Hosting model: **native child view over the window surface** ("airspace"). The engine view is a child of the SDL
  window (WebView2 controller parented to the window HWND; `WKWebView` added to the NSWindow content view; on Linux
  see below). WinForms-NT keeps it positioned on the control's bounds: the control tracks its window position after
  layout, scrolling of parents and form moves, and clips the view to the visible part of the control (parents' client
  areas). Controls of the same window drawn over the browser are hidden by it (same limitation as WinForms with a
  native WebBrowser). Menus, drop-downs and tooltips are separate platform popup windows, so they still appear above.
- Offscreen rendering is the alternative where the platform supports it well: the engine renders into a buffer that
  the control paints like any other bitmap (no airspace limits, correct z-order, transparency, themes). It is used on
  Linux with WPE WebKit and as the `DrawToBitmap`/snapshot path everywhere (`CaptureAsync`).

### Windows: WebView2

- `CoreWebView2Environment.CreateAsync(userDataFolder: %LOCALAPPDATA%/<app>/WebView2)`, then
  `CreateCoreWebView2ControllerAsync(hwnd)` with the backend's window handle (the Win32 backend's HWND; with SDL3, `SDL_PROP_WINDOW_WIN32_HWND_POINTER`).
  `Controller.Bounds` follows the control; clipping by giving each WebBrowser its own child HWND sized to the visible
  rectangle (the controller is parented to it).
- Focus: `Controller.MoveFocus` when the control gets the focus; `MoveFocusRequested` (Tab out) moves the focus to the
  next WinForms-NT control; `AcceleratorKeyPressed` lets form shortcuts and `ProcessCmdKey` see keys first.
- Later option: `CoreWebView2CompositionController` (DirectComposition visual) for proper z-order with our surface,
  if the SDL backend moves to a DirectComposition swap chain.
- Deployment: the runtime is present on Windows 10/11; `WebView2Loader.dll` ships with the package
  (`runtimes/win-*/native`).

### macOS: WKWebView

- Objective-C interop in `System.Windows.Forms.WebView.Mac`: `objc_getClass`, `sel_registerName`, `objc_msgSend`
  variants, a delegate class built at run time (`objc_allocateClassPair`) for `WKNavigationDelegate`,
  `WKUIDelegate` and `WKScriptMessageHandler`. All calls on the main thread (the WinForms-NT UI thread is the main
  thread on macOS).
- The view is added to `[NSWindow contentView]` (`SDL_PROP_WINDOW_COCOA_WINDOW_POINTER`) with flipped coordinates
  converted; clipping with a container `NSView` (`wantsLayer`, `masksToBounds`) sized to the visible rectangle.
- Script bridge: `evaluateJavaScript:completionHandler:`, `userContentController addScriptMessageHandler:` for
  `window.external`/`ObjectForScripting`, the prompt panel for its synchronous calls (see "Windows and macOS hosts").

### Linux: WebKit

Two candidates, decided by a spike (first milestone):

1. **WPE WebKit 2.44+ with the WPE Platform API (preferred)**: the web view renders offscreen into shared-memory or
   dma-buf buffers; the control copies each frame into its bitmap and forwards mouse, wheel, keyboard and IME events.
   No airspace problem and it works the same under X11, Wayland and headless. Packages: `libwpewebkit-2.0`,
   `libwpe-platform` (Debian/Ubuntu 24.04+, Fedora 40+).
2. **WebKitGTK 6.0 (GTK 4)**, the standard Linux web view: needs a GTK main loop (pumped from the WinForms-NT
   dispatcher with `g_main_context_iteration(null, false)`) and a GTK window. On X11 the GTK window is made a child
   of the backend's X window (`XReparentWindow`) and kept on the control's bounds; on Wayland GTK cannot be embedded in
   another client's surface, so it would be a borderless popup that follows the control (acceptable fallback).

### Mobile

Both mobile backends host the system web view themselves (`AndroidPlatform.CreateWebView`, `IOSPlatform.CreateWebView`,
no separate assembly): see "Android" and "iOS" below.

## Status (milestones 1–4 and 6: Linux (X11 and Wayland) and Android hosts verified; Windows, macOS and iOS hosts written, their first runs are on CI)

| Part | State |
|---|---|
| `IPlatformWebView` + `IPlatform.CreateWebView` (default `null`) | done (`src/System.Windows.Forms/Platform/IPlatformWebView.cs`) |
| `WebBrowser`, `WebBrowserBase`, `HtmlDocument`/`HtmlElement`/`HtmlWindow`/`HtmlHistory`/collections, event args | done: the whole public API (`tools/api-status.sh`: of the 432 missing WebBrowser/Html* entries only the delegate `Invoke` entries remain, which the analyzer reports for every delegate of the project) |
| `HeadlessWebView` (headless platform) | done: records placement/focus/navigations/scripts, navigation events, history, tiny DOM + bridge, `Simulate*` helpers; `HeadlessPlatform.WebViewSupported`/`WebViewCreated` configure it |
| Tests | `tests/System.Windows.Forms.Tests/WebBrowserTests.cs` (control on the headless engine), `WebViewHostSupportTests.cs` (shared host code, pure parts of the Windows/macOS hosts, prelude + bridge in Node.js) |
| Shared host support (prelude, clip layout, deferred events, `ReleaseFocus`) | done (`src/System.Windows.Forms/Platform/WebViewHostSupport.cs`) |
| Linux host: WebKitGTK 6.0 embedded in the SDL X11 window | working, verified locally under Xvfb, run by CI (`src/System.Windows.Forms.WebView.Linux`, `samples/WebBrowserDemo`) |
| Windows host: WebView2 Core API in a clipping child window | written, compile-checked; first runs on CI's `windows-latest` (`src/System.Windows.Forms.WebView.Windows`) |
| macOS host: WKWebView through the Objective-C runtime | written, compile-checked; first runs on CI's `macos-latest`, arm64 (`src/System.Windows.Forms.WebView.Mac`) |
| Linux POST bodies and extra headers (WebKitGTK and WPE) | done, verified (`WebBrowserDemo --auto`: POST body, extra headers, cookie set by the POST response sent with the next request) |
| Linux Wayland host: WPE WebKit 2.0 offscreen (`WpeWebView`, `IPlatformOffscreenWebView`) | working, verified with WPE WebKit 2.48.3 (Debian 13) with SDL's offscreen driver (no X11, no Wayland compositor): `WebBrowserDemo --auto` and `WebView2Demo --auto`, input given through the control |
| Android host: `android.webkit.WebView` (`System.Windows.Forms.Android/AndroidWebView.cs`) | working, verified on the API 28 emulator (WebView 66): `Gallery.Android`, deep link `winformsnt://gallery/web-test` |
| iOS host: `WKWebView` (`System.Windows.Forms.iOS/IOSWebView.cs`) | written against the documented Microsoft.iOS WebKit API, not compiled here (no ios workload); the gallery smoke run of the iOS CI job checks it (`samples/Gallery.iOS/WebSmoke.cs`) |

### How the control works

- **Lifetime.** The view is created when the control gets its "handle" (attached to a shown window) and destroyed with
  it; moved to another form, the control creates a new view in the new window and reloads its page. A navigation
  requested before the view exists (`DocumentText` set in a form constructor) runs when it is created. Without an engine
  (`CreateWebView` returns `null`) the control paints "Web content is not available on this platform", navigation does
  nothing and `Document` is `null`.
- **Events** are mapped in the Windows Forms order: `NavigationStarting` → `Navigating` (cancelable; `AllowNavigation =
  false` cancels every navigation after the first completed document, as `BeforeNavigate2`), `NavigationCommitted` →
  `Navigated` (and `EncryptionLevelChanged`: https = `Bit128`), `NavigationCompleted` → `DocumentCompleted`;
  `ProgressChanged`, `DocumentTitleChanged`, `StatusTextChanged`, `CanGoBack/ForwardChanged`, `NewWindow` (cancel; not
  canceled, the page opens in the same control: there are no separate browser windows), `FileDownload`.
  `DocumentText`/`DocumentStream` load with `NavigateToString` (URL `about:blank`, one Navigating/Navigated/
  DocumentCompleted sequence, as on Windows); reading them serializes the current DOM.
- **Script bridge** (`Controls/WebBrowser/WebBrowserScriptBridge.cs`), injected in every document with
  `AddScriptToExecuteOnDocumentCreated`: a small DOM protocol `window.__wfnt.dom({op, ...})` (elements are handles
  registered by the script) used by `HtmlDocument`, `HtmlElement`, `HtmlWindow`, `HtmlHistory`; DOM events the host
  subscribes to are forwarded as web messages; `window.external` is a `Proxy` whose calls go to `ObjectForScripting`
  (public methods and properties by reflection, case-insensitive like IDispatch, arguments converted, `HtmlElement`
  arguments supported). With an engine that answers synchronously (`window.__wfntSendSync`; WebKitGTK: a `prompt()`
  answered in the `script-dialog` signal) `window.external.X()` returns the value as on Windows; otherwise it returns a
  promise. The synchronous `HtmlDocument` API waits for `ExecuteScriptAsync` while running the dispatcher
  (`WebBrowser.NTScriptTimeout`, 10 s). `HtmlElementEventArgs.ReturnValue/BubbleEvent` have no effect (the event
  reached the host after the page handled it). MSHTML-only members (`DomDocument`, `DomElement`, `DomWindow`,
  `DomHistory`, setting `Encoding`) throw `PlatformNotSupportedException`; frames are not reached yet
  (`HtmlWindow.Frames` is empty). The ActiveX members (`ActiveXInstance`, `AttachInterfaces`, `CreateSink`...) are
  obsolete (WFNT0001) and do nothing.
- **Placement.** The hosting (view lifetime, placement, focus hand-off) is `NTWebViewSite`
  (`Controls/WebBrowser/NTWebViewSite.cs`), shared with the `WebView2` control ([WEBVIEW2.md](WEBVIEW2.md)). After every
  layout/paint round (`NTWindowManager.LayoutAndPaintAll` calls `NTWebViewSite.SyncPlacements`) and on the control's own move/resize/visibility changes, the control computes its
  bounds in window surface coordinates and its visible region: the intersection of the ancestors' client areas
  (scrolling of `AutoScroll` parents included) minus the visible controls above it or above one of its ancestors and
  the child windows (error provider icons); only changes are pushed (`SetBounds`, `SetClip`, `SetVisible`).
  The hosts convert the bounds and the region to native units with the scale of the window when they receive them, so
  a change of the window's scale (a move to a monitor of another DPI: `IPlatformWindowSink.OnScaleChanged`,
  WM_DPICHANGED on Win32) counts as a change: the same logical values are pushed again, at once from `OnScaleChanged`
  (`NTWebViewSite.OnScaleChanged`; WM_DPICHANGED arrives inside the modal move loop of Windows, where the layout/paint
  round does not run). The placement used to be cached on the logical values only: after a DPI change the Edge view
  kept its old pixel bounds (over the controls above it, with the rest of the control empty).
  While the control or an ancestor animates (docs/ANIMATIONS.md, Native child views), a native view is hidden and its
  picture (`CaptureAsync`) is painted by the control instead, so the animation composes it.
- **Focus.** Tab/Shift+Tab into the control call `Focus(Next/Previous)` (the engine focuses its first/last element);
  `FocusLeaving` (Tab past the last element) selects the next control of the form; `GotFocus` (a click in the page)
  makes the control the focused control. Engine shortcuts (`AcceleratorKeyPressed`) go to `ProcessCmdKey` of the
  control/form first, then are suppressed when `WebBrowserShortcutsEnabled` is `false` (the `Shortcut` keys, as the
  `IDocHostUIHandler.TranslateAccelerator` of Windows Forms). `IsWebBrowserContextMenuEnabled = false` cancels the
  engine menu and shows the control's `ContextMenuStrip`.
- `GoHome`/`GoSearch` navigate to `WebBrowser.HomePage`/`SearchPage` (`about:blank` by default);
  `Print`/`ShowPrintDialog`/`ShowPrintPreviewDialog` run `window.print()`; the other dialogs do nothing; `IsOffline`
  is `false`; `Version` is the engine version.

## Linux spike result

Environment of the spike: Ubuntu 24.04 container, no GPU, Xvfb, `apt` available. WPE WebKit 2.x is **not packaged**
for Ubuntu 24.04 (`libwpewebkit-2.0`/`libwpe-platform` come with Debian 13, Ubuntu 25.04+, Fedora 40+); WebKitGTK 6.0
is (`apt install libwebkitgtk-6.0-4`: WebKitGTK 2.52.6, it pulls GTK 4). So the spike implements option 2, and it
works:

![WebKitGTK in a WinForms-NT form](images/webbrowser-webkitgtk-x11.png)

- `System.Windows.Forms.WebView.Linux` (P/Invoke to GLib/GObject, GTK 4, WebKitGTK 6.0, JavaScriptCore, X11,
  Xext): a GTK toplevel window holding a `WebKitWebView` is realized (not mapped), reparented under the SDL X11 window
  (`SDL_PROP_WINDOW_X11_WINDOW_NUMBER`) with `XReparentWindow`, then mapped, so no window manager ever manages it.
  Placement is `XMoveResizeWindow` in window pixels (× `IPlatformWindow.Scale`), clipping is `XShapeCombineRectangles`
  with the visible region (the gold `Label` over the page in the screenshot is a WinForms-NT control drawn by SDL: the
  view is shaped around it), focus is `XSetInputFocus` + `gtk_widget_grab_focus`.
- GTK runs on the UI thread with the X11 backend forced (`gdk_set_allowed_backends("x11")`, the same X server as SDL,
  also in a Wayland session through XWayland). `SdlPlatform` got `AddEventPump`: while a pump is registered,
  `ProcessEvents` waits for SDL events in 8 ms slices and dispatches the GLib main context between them.
- `SdlPlatform.CreateWebView` loads `System.Windows.Forms.WebView.Linux` by reflection when the application deploys
  it (the SDL backend does not depend on WebKit); `WINFORMSNT_WEBVIEW=None` disables web views.
- Events: `decide-policy` (navigation → `NavigationStarting`, new window → `NewWindowRequested`, unsupported MIME
  type → `DownloadStarting`), `load-changed` (committed/finished), `load-failed`,
  `notify::title/uri/estimated-load-progress/has-focus`, `mouse-target-changed` (status text), `context-menu`, a
  capture-phase GTK key controller (shortcuts), the `wfnt` script message handler (`__wfntPostMessage`) and
  `script-dialog` (`__wfntSendSync`: synchronous `window.external`). Tab hand-off: a document script reports Tab on the
  last focusable element. `CaptureAsync` uses `webkit_web_view_get_snapshot` (a `GdkTexture` downloaded into a bitmap).
- Demo: `samples/WebBrowserDemo` serves a page from an in-process `HttpListener`; `--auto <png>` runs the scenario
  (page → host `window.external.Hello/Add`, host → page `Document.InvokeScript`, `GetElementById` and
  `InvokeMember("click")`, link navigation and `GoBack`), takes the screenshot and exits (exit code 0 = passed):

  ```bash
  sudo apt install libwebkitgtk-6.0-4 xvfb imagemagick     # a developer desktop only needs libwebkitgtk-6.0-4
  dotnet build samples/WebBrowserDemo
  xvfb-run -a -s "-screen 0 1024x700x24" dotnet samples/WebBrowserDemo/bin/Debug/net10.0/WebBrowserDemo.dll --auto shot.png
  ```

  Output: `Navigating/Navigated/DocumentCompleted http://127.0.0.1:<port>/`, `InvokeScript('setFromHost') -> page got
  hi from WinForms`, `ObjectForScripting calls: Hello(page), Add(20, 22)`, then the second page and back.
- No GPU needed: GTK falls back to its Cairo renderer (its GL/Vulkan renderers fail on Xvfb with warnings), WebKit
  renders in software. The WebKit sandbox (bubblewrap) works in the container: no environment variable is needed.

Limits and next steps of the Linux host (milestone 4):

- Wayland (no X11 window): WPE WebKit offscreen, see "Linux on Wayland: WPE WebKit offscreen" below.
- POST data and extra headers: see "POST bodies and extra headers on Linux" below.
- `window.open` opens in the same view; HiDPI is scaled but untested; IME goes to GTK directly.
- The first `DocumentCompleted` can come before WebKit reports the title (`DocumentTitleChanged` follows).
- Unit tests run on the headless engine; CI runs `WebBrowserDemo --auto` under Xvfb.

### POST bodies and extra headers on Linux

The WebKit GLib API (WebKitGTK 6.0 and WPE 2.0) loads requests without a body (`webkit_web_view_load_request` sends a
GET), so `WebBrowser.Navigate(url, frame, postData, headers)` works this way (`WebKitWebViewBase.Navigate`,
`WebKitPost`):

- **Extra headers of a GET** go into the `SoupMessageHeaders` of a `WebKitURIRequest`
  (`webkit_uri_request_get_http_headers`) loaded with `webkit_web_view_load_request`: WebKit sends them, everything
  else (cookies, history, cache) is the engine's own.
- **A POST** is sent with libsoup 3 (the HTTP library of WebKit itself): `NavigationStarting` is raised first
  (cancelable); the request carries the cookies of the view's network session for the address
  (`webkit_cookie_manager_get_cookies`, given to a `SoupCookieJar` of the request's session, which also keeps them through
  redirects), the extra headers, the view's user agent and the body with the `Content-Type` of the headers (default
  `application/x-www-form-urlencoded`, as Internet Explorer). The response is loaded with `webkit_web_view_load_bytes`
  with its MIME type and charset at the address of the response (after redirects): the document has the right URL,
  origin and base for its links, scripts and later requests, `NavigationCompleted` reports the response's HTTP status,
  and the cookies of the jar (`Set-Cookie` of the response and of its redirects) are given back to the view's cookie
  manager. A request that fails before a response raises `NavigationCompleted` with the error (GLib/libsoup error
  domains mapped to `WebViewErrorKind`).
- Why not a custom URI scheme: a `WebKitURISchemeRequest` document would have the custom scheme as its origin (wrong
  relative links, cookies and CORS); loading the response at its own address keeps cookies and history sane.
- Limits: the POST document is a history item at the response's address; going back or forward to it, or reloading it,
  requests that address again with a GET (no "resend the form" prompt). The TLS certificate of the response is not
  shown to WebKit. A POST with `file:` or other non-HTTP addresses is loaded without its body.

### Linux on Wayland: WPE WebKit offscreen

On Wayland (the Wayland backend, or SDL3 on its Wayland driver) the window has no X11 handle and GTK cannot put a view into another client's surface (a GTK
popup that follows the control would be a separate toplevel that Wayland does not let a client position). The chosen
approach is **WPE WebKit rendered offscreen** (`System.Windows.Forms.WebView.Linux/WpeWebView.cs`): no native surface at
all, the control paints the engine's frames like any other picture, so it works on any display server (Wayland, X11 with
`WINFORMSNT_WEBVIEW=WPE`, even SDL's offscreen driver) and has no airspace limits (controls, menus and tooltips drawn
over the browser keep their z-order, the form can be captured with `DrawToBitmap`).

![WPE WebKit painted by the WebBrowser control (DrawToBitmap of the form)](images/webbrowser-wpe-offscreen.png)

- **Contract**: `IPlatformOffscreenWebView : IPlatformWebView` (core): `PaintFrame(Graphics, Rectangle)`, `FrameReady`,
  `SendMouse`, `SendKey`, `SendCharacter`. `NTWebViewSite` (shared by `WebBrowser` and the `WebView2` control) repaints
  the control on `FrameReady`, and the controls forward their `OnPaint`, mouse, wheel and key events (after the form's
  shortcuts: `ProcessCmdKey` sees the keys first, naturally); `IsInputKey` gives every key but Alt combinations to the
  page; Tab past the page's last element moves to the next control (the prelude's hand-off). `SetClip` is not needed.
- **Engine**: WPE WebKit 2.0 with the libwpe view backend of WPEBackend-fdo in SHM mode (`wpe_loader_init`,
  `wpe_fdo_initialize_shm`, `wpe_view_backend_exportable_fdo_create`): the web process renders into `wl_shm` buffers of
  WPEBackend-fdo's internal Wayland display, each frame comes back through `export_shm_buffer`; the host copies it into a
  bitmap, releases the buffer, completes the frame (`dispatch_frame_complete`) and the control repaints. The host forces
  Mesa's software rasterizer for the web process (`LIBGL_ALWAYS_SOFTWARE=1` unless set) so that frames are SHM buffers
  (a GPU would export EGL buffers, which this host does not read). Size and device scale: `wpe_view_backend_dispatch_set_size`
  and `..._set_device_scale_factor`; visibility and focus: activity states.
- **Input**: libwpe pointer (buttons 1 left, 2 right, 3 middle), 2D smooth axis (wheel: 40 px per notch) and keyboard
  events (keysyms: navigation/editing/function keys from `KeyDown`, characters from `KeyPress` as Latin-1 or
  `0x01000000 + code point` keysyms, Ctrl/Alt letters as shortcuts); the mapping is `WpeInput` (unit-tested).
- **Engine code shared with WebKitGTK**: both ports export the same WebKit GLib API, so navigation, history, the script
  bridge, settings, events and POST are `WebKitWebViewBase`; a `DllImportResolver` sends the `libwebkitgtk-6.0`/
  `libjavascriptcoregtk-6.0` imports to `libWPEWebKit-2.0.so.1` once WPE is chosen (one port per process).
  `WebKitGtkWebView` (X11 child window) and `WpeWebView` (offscreen) only differ in placement, focus, capture and input.
- **Selection**: the Wayland backend always uses WPE (`WaylandPlatform.CreateWebView`); the X11 backend
  (`X11Platform.CreateWebView`) and SDL3 (`SdlPlatform.CreateWebView`) use WebKitGTK, or WPE with
  `WINFORMSNT_WEBVIEW=WPE` (and SDL3 when its window has no X11 handle); `WINFORMSNT_WEBVIEW=None` disables web views. `WpeWebKit.Create` returns `null` (placeholder) when WPE WebKit 2.0, libwpe or WPEBackend-fdo are
  not installed (`WpeWebKit.LastError` tells which).
- **Packages**: Debian 13 / Ubuntu 25.04+: `libwpewebkit-2.0-1 libwpebackend-fdo-1.0-1`; Fedora: `wpewebkit
  wpebackend-fdo`. Ubuntu 24.04 does not package WPE: there, the Wayland backend shows the placeholder, and
  `WINFORMS_NT_PLATFORM=X11` (through XWayland) gives WebKitGTK.
- **Why not the WPE Platform API** (`WPEDisplay`/`WPEView`, WPE 2.44+): Debian 13's WPE 2.48 is built without it, and
  the libwpe + WPEBackend-fdo API is what distributions ship today; the platform API is the next step once it is common
  (WebKit plans to retire libwpe).
- **Verified**: with WPE WebKit 2.48.3 from Debian 13 in a chroot (this machine runs Ubuntu 24.04), SDL's offscreen video
  driver (no X server, no compositor), the WebKit sandbox on: `WebBrowserDemo --auto` (page, `window.external` both ways,
  InvokeScript, link, GoBack, POST, headers, cookies, a click and typing given through the control's input path, the
  picture above is `DrawToBitmap` of the form) and `WebView2Demo --auto`; `tools/linux/wpe-chroot.sh` (`setup`, `run`,
  `clean`) reproduces it on Ubuntu 24.04. Not verified: a real Wayland compositor session
  (the offscreen path does not depend on it), HiDPI scale factors, IME (characters only, no composition), drag and drop
  into the page, the mouse cursor shape of the page (the control keeps its cursor).

### Android: `android.webkit.WebView`

`AndroidPlatform.CreateWebView` returns an `AndroidWebView` (`src/System.Windows.Forms.Android/AndroidWebView.cs`,
`AndroidPlatform.WebView.cs`):

![android.webkit.WebView in a WinForms-NT form (Gallery.Android, API 28 emulator)](images/android-webbrowser.png)

- **Threads**: WinForms-NT runs on its own UI thread on Android, the views on the main thread. Every call is posted to
  the main thread (in order); every callback is posted back to the UI thread; what the interface reads synchronously
  (`Source`, `DocumentTitle`, `CanGoBack`...) is a copy kept on the UI thread. Two callbacks need an answer before they
  return: `shouldOverrideUrlLoading` blocks the main thread while the UI thread raises `NavigationStarting` (at most 3 s,
  then the navigation goes on), and `window.__wfntSendSync` (synchronous `window.external`) runs on the WebView's
  JavaBridge thread, which waits for the UI thread (at most 30 s).
- **Placement**: a clipping `FrameLayout` added to the activity's content layout above the `WinFormsView` (positioned with
  layout margins in pixels: logical units × density, plus the host window's offset), the WebView inside at the clip
  layout's offset; a non-rectangular visible part is a clip path, and touches outside it fall through to the WinForms-NT
  view. Menus, dropdowns and tooltips are drawn by WinForms-NT in the same view: the region they cover is left out
  (`WebViewRegion.Exclude`) and a transparent overlay view above the web views draws them again (the WebView's own
  drawing may ignore clip paths); a form or dialog above the host window hides the view (below: a WinForms-NT menu over
  the page and the gold label, a control above the browser, cut out of the view).

  ![A WinForms-NT menu above the WebView](images/android-webbrowser-menu.png)
 The placement is recomputed when
  windows are shown, hidden or moved, and when the density changes.
- **Focus and keyboard**: a tap in the page gives the WebView the Android focus (`GotFocus` → the control is focused);
  `Focus` requests it (with the Tab edge script); `ReleaseFocus` hides the soft keyboard of the page and gives the focus
  back to the WinForms-NT view (whose text input then shows its own keyboard); the WinForms-NT view no longer hides the
  keyboard while another view has the focus. Hardware-keyboard shortcuts (Ctrl/Alt, F keys) go to `ProcessCmdKey` first
  (a 500 ms synchronous question).
- **Navigation events**: `shouldOverrideUrlLoading` (main frame: `NavigationStarting`, cancel; `mailto:`, `tel:`,
  `intent:`... open another application), and `NavigationStarting` raised by the host itself for `Navigate`,
  `NavigateToString`, `GoBack/GoForward/Reload` (WebView calls no callback for them). `onPageStarted`, `onReceivedError`,
  `onReceivedHttpError`, `onReceivedSslError` (the load is canceled, as browsers do) and `onPageFinished` go through
  `WebViewNavigationTracker` (core, unit-tested: one commit and one completion per document whatever the order of
  Android's callbacks, the error of the main frame, the HTTP status, `about:blank` for string documents);
  `doUpdateVisitedHistory` (history, fragment and `pushState` addresses), `WebChromeClient` title and progress. Error
  codes map to `WebViewErrorKind` (`WebViewErrorMapping.FromAndroid`), which the WebView2 control reports as
  `CoreWebView2WebErrorStatus`.
- **New windows**: a document script reports `target=_blank` link clicks (unless a page handler prevented them) and
  `window.open` calls (which return `null`) as `NewWindowRequested`; not canceled, the page opens in the same view.
  WebView's own `onCreateWindow` gives no address and its new WebView does not navigate unless it is shown (seen on the
  emulator), so it is only a fallback (a throwaway WebView that reports its first navigation).
- **Script**: `evaluateJavascript` (its JSON result, `null` for undefined); web messages and synchronous calls through
  a `@JavascriptInterface` object (`window.__wfntAndroid.postMessage/sendSync`, `WebViewHostScripts.AndroidPrelude`);
  the context menu through the page (`contextmenu` asks the host synchronously).
- **Document scripts**: with androidx.webkit in the application (Xamarin.AndroidX.WebKit) and a WebView 89+, they are
  added with `WebViewCompat.addDocumentStartJavaScript` (found by reflection: the backend does not depend on androidx).
  Otherwise they are injected with `evaluateJavascript` when the main frame starts a document (`onPageStarted`: the commit
  on recent WebViews, the start of the navigation on old ones), shows it (`onPageCommitVisible`) and finishes it, once per
  document (`WebViewHostScripts.ClaimDocumentScript`; `NavigationCompleted` is raised after them, so `DocumentCompleted`
  handlers can use the bridge); for `NavigateToString` they are written into the HTML before the page's own scripts
  (`WebViewHostScripts.InjectIntoHtml`). Without androidx, a page's own inline scripts may run before the injected ones.
- **POST and headers**: `postUrl` (form-urlencoded body, no extra headers: android.webkit has no request API) and
  `loadUrl(url, headers)`.
- **Capture**: the WebView drawn into a bitmap. **Zoom**: `WebSettings.textZoom` (text only, the layout width stays).
  **User agent**: `WebSettings.userAgentString`. **Downloads**: `DownloadStarting`; not canceled, the address opens in the
  browser (android.webkit.WebView does not download). `StatusTextChanged` and `ScriptError` (beyond the bridge's own
  error listener) are not raised.
- **Verified** on the API 28 x86_64 emulator (Android System WebView 66, no androidx: the injection path): the Gallery's
  web page (`Web page ›` button, deep link `winformsnt://gallery/web`); `winformsnt://gallery/web-test` runs
  `WebPage.RunSelfTestAsync` (`DocumentText` page with its title, `InvokeScript` round trip, `GetElementById` +
  `InvokeMember("click")` → synchronous `window.external.Hello` → the page shows the value, engine snapshot, a file page,
  a link (Navigating from `shouldOverrideUrlLoading`), `CanGoBack`, `GoBack`, a `target=_blank` link (`NewWindow`, opened
  in the control), a WinForms-NT menu over the page) and
  logs `WEBTEST PASSED` (logcat tag `GalleryWeb`):

  ```bash
  dotnet build samples/Gallery.Android -p:AndroidSdkDirectory=/opt/android-sdk -p:RuntimeIdentifier=android-x64 -p:EmbedAssembliesIntoApk=true
  adb install -r samples/Gallery.Android/bin/Debug/net10.0-android/android-x64/org.winformsnt.gallery-Signed.apk
  adb shell am start -a android.intent.action.VIEW -d winformsnt://gallery/web-test org.winformsnt.gallery
  adb logcat -s GalleryWeb
  ```

  Not verified: the androidx.webkit path (needs WebView 89+ and the package), the soft keyboard of a field of the page
  and the focus hand-off back to a WinForms text box (implemented, not driven by the test), a hardware keyboard,
  rotation with a page shown, several web views in one form. The web views pause and resume with the activity.

### iOS: `WKWebView`

`IOSPlatform.CreateWebView` returns an `IOSWebView` (`src/System.Windows.Forms.iOS/IOSWebView.cs`), on the .NET for iOS
WebKit bindings (the macOS host's knowledge, without its hand-written Objective-C binding):

- **Threads**: WinForms-NT runs on the main thread on iOS. WebKit's delegates run from the main run loop (inside the
  message loop); events are queued (`WebViewEventQueue`) and raised from `ProcessEvents` after the delegate returned;
  decision handlers (`decidePolicyForNavigationAction`, the prompt of synchronous calls) are kept and answered once the
  event ran.
- **Placement**: a clipping `UIView` (subview of the `WinFormsView`, kept above the window layers) on the visible part of
  the control in points (the logical units), the `WKWebView` inside; non-rectangular parts are a `CAShapeLayer` mask and
  touches there go to the WinForms-NT view (`hitTest:`). Windows above the host window (menus, dropdowns) are left out of
  the mask; a form above it hides the view. Recomputed after every flush of the window layers.
- **Navigation events**: `decidePolicyForNavigationAction` (main frame → `NavigationStarting`, cancel; new windows →
  `NewWindowRequested`; `tel:`/`mailto:` links → another application), `decidePolicyForNavigationResponse` (HTTP status;
  MIME types the view cannot show → `DownloadStarting`), `didCommitNavigation`, `didFinishNavigation`,
  `didFail(Provisional)Navigation` (`NSURLErrorDomain` codes → `WebViewErrorKind`; cancellations raise nothing), KVO on
  `title`, `URL`, `estimatedProgress`, `canGoBack`, `canGoForward`; `createWebViewWithConfiguration` → `NewWindowRequested`.
- **Script**: `evaluateJavaScript` (results serialized with `NSJSONSerialization`), `WKUserScript`s at document start
  (removal: remove all, add the others again), `webkit.messageHandlers.wfnt` for messages, a `prompt()` with a marker
  answered by the UI delegate for synchronous calls (`WebViewHostScripts.IOSPrelude`, with the Tab hand-off, the context
  menu and the focus reported by the page); `alert`/`confirm`/`prompt` of pages are system alerts.
- **POST and headers**: `NSMutableURLRequest` (method, body, header fields); `file:` with `loadFileURL:allowingReadAccessToURL:`
  (the file's folder); `NavigateToString` with `loadHTMLString:baseURL:nil` (`about:blank`).
- **Capture**: `takeSnapshotWithConfiguration:` (PNG). **Zoom**: `pageZoom`. **User agent**: `customUserAgent` (the
  default read from `navigator.userAgent`).
- **Status**: written against the documented Microsoft.iOS WebKit API; this machine has no ios workload, so it has not
  been compiled here. The iOS CI job (`.github/workflows/ios.yml`) builds it and runs it: the gallery smoke run opens the
  web page and runs the same self-test as Android (`samples/Gallery.iOS/WebSmoke.cs`, failures fail the run), then takes
  a simulator screenshot (the platform's own screenshot does not contain the WKWebView, which WebKit composites out of
  process).

### Windows and macOS hosts (milestones 2 and 3)

Both hosts follow the Linux host's contract and loading: `SdlPlatform.CreateWebView` (and, for WebView2,
`Win32Platform.CreateWebView`: the native Windows backend passes its own HWND and first switches a layered window to
a window region, since layered windows do not draw native children) finds them by reflection
(`System.Windows.Forms.Platform.Edge.WebView2Host.Create(host, hwnd, wakeup)`,
`System.Windows.Forms.Platform.Cocoa.WKWebViewHost.Create(host, nsWindow, wakeup)`), so the SDL backend does not depend
on them; an application deploys the host assemblies it wants (the demo references all three). Both target `net10.0` and
build on every OS (CI builds them on Linux too); they only run on their platform. What they share with the Linux host
without native code lives in the core (`Platform/WebViewHostSupport.cs`):

- `WebViewHostScripts`: the prelude injected before every document (`__wfntPostMessage`, `__wfntSendSync` on the
  engine's channels, `__wfntFocusEdge`, the Tab hand-off and context-menu/focus reports for engines without native
  events) and the parser of its host messages.
- `WebViewClipLayout`: bounds + visible region → a clipping container on the bounding box of the visible part, the
  engine view inside it at a (possibly negative) offset, and a mask only when the visible part is not a rectangle (a
  control drawn over the browser). Scrolling in a panel stays a plain rectangle: no region, no mask.
- `WebViewEventQueue`: engine callbacks queue the events, which run after the callback returned.
- `IPlatformWebView.ReleaseFocus`: the control lost the focus to another control (a click on a `TextBox` of the form):
  the native keyboard focus goes back to the backend's window (all three hosts implement it).

**Windows: `System.Windows.Forms.WebView.Windows` (WebView2).** `Microsoft.Web.WebView2` package, Core API only (its
WinForms/WPF assemblies are removed from the references by the project); `WebView2Loader.dll` comes in
`runtimes/win-*/native`.

- Engine start: `CoreWebView2Environment.GetAvailableBrowserVersionString()` (no runtime → `Create` returns `null`, the
  control paints its placeholder), then one shared `CoreWebView2Environment.CreateAsync(userDataFolder:
  %LOCALAPPDATA%\<app>\WebView2)` and `CreateCoreWebView2ControllerAsync(child)`. Until the controller is ready the view
  queues navigations, scripts and focus; the document scripts (prelude, bridge) are registered (awaited) before the
  first queued navigation runs.
- Threading: WebView2 needs an STA with a message pump. The UI thread is the thread of `Main` (`[STAThread]` required;
  `Create` refuses an MTA thread with a message), and SDL's event loop (`SDL_WaitEventTimeout` → `GetMessage`/
  `DispatchMessage` of every message of the thread) dispatches the WebView2 messages; WebView2 completes its tasks on
  that thread. Because WebView2 cannot run its callbacks while a handler runs a nested message loop (which the
  synchronous `HtmlDocument` API does while it waits for a script), the events are queued and raised from a message
  posted to the child window, after the callback returned; `NewWindowRequested`, `ContextMenuRequested` and
  `DownloadStarting` take a WebView2 deferral meanwhile. `NavigationStarting` (cancel) and `AcceleratorKeyPressed`
  (handled) have no deferral and are raised synchronously. After raising queued events the host wakes the SDL loop.
- Placement: a `WS_CHILD | WS_CLIPCHILDREN | WS_CLIPSIBLINGS` window of the backend's window
  (`SDL_PROP_WINDOW_WIN32_HWND_POINTER`) on the layout's container (window pixels = logical units × `Scale`),
  `SetWindowRgn` with the mask, `Controller.Bounds` = the content rectangle (`BoundsMode = UseRawPixels`),
  `Controller.IsVisible`; a `SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE)` calls `NotifyParentWindowPositionChanged`
  when the backend's window moves (popups, IME). The page is rasterized at the scale of the window:
  `ShouldDetectMonitorScaleChanges = false` and `RasterizationScale = Scale`, set with the bounds, so that a DPI change
  (the bounds and region given again at the new scale, see "Placement" above) resizes and rescales the page together.
- Events: `NavigationStarting` (cancel; canceled navigations raise no `NavigationCompleted`), `ContentLoading` →
  committed, `NavigationCompleted` (success, HTTP status, `WebErrorStatus`), `SourceChanged`, `DocumentTitleChanged`,
  `HistoryChanged`, `NewWindowRequested` (opened in the same view unless canceled), `StatusBarTextChanged` (built-in
  status bar disabled), `ContextMenuRequested` (`Handled` = cancel), `DownloadStarting` (`Cancel`),
  `MoveFocusRequested` (Tab out → `FocusLeaving`), `AcceleratorKeyPressed` (Control/Alt combinations and F keys, with
  `GetKeyState` modifiers), controller `GotFocus`/`LostFocus`; progress is synthesized (10/50/100 %).
- Script bridge: `__wfntPostMessage` = `chrome.webview.postMessage` (`WebMessageReceived`, strings);
  `__wfntSendSync` = `chrome.webview.hostObjects.sync.wfnt.Send(s)`, a COM-visible `[ClassInterface(AutoDispatch)]`
  object added with `AddHostObjectToScript` that WebView2 calls through `IDispatch` while the page waits. The prelude
  defines `__wfntSendSync` as a getter that probes the proxy once: if the host object does not work, it stays
  undefined and `window.external` returns promises over `postMessage`. `ExecuteScriptAsync` returns WebView2's JSON;
  `CapturePreviewAsync(Png)` is the snapshot; `ZoomFactor` is the controller's; `UserAgent` is
  `CoreWebView2Settings.UserAgent` (empty restores the default); `DevToolsEnabled` is
  `CoreWebView2Settings.AreDevToolsEnabled` (kept until the controller exists; off by default unless a debugger is
  attached, the `WebView2` control gives its own setting, `true` by default) and `OpenDevTools` is
  `CoreWebView2.OpenDevToolsWindow` (asked before the engine is ready, once it is). POST data and headers use
  `CreateWebResourceRequest` + `NavigateWithWebResourceRequest`. `NavigateToString` documents report `about:blank`.

**macOS: `System.Windows.Forms.WebView.Mac` (WKWebView).** WebKit.framework (part of the OS) through a hand-written
Objective-C runtime binding; no Xamarin/macOS workload.

- Interop (`ObjC.cs`): `objc_getClass`, `sel_registerName`, and `objc_msgSend` through function pointers with the exact
  prototype of every call (arm64 passes variadic and fixed arguments differently, so no variadic declarations).
  Integers, pointers, `double`/`CGFloat` and `CGPoint`/`CGSize` come back in registers through `objc_msgSend` on x64 and
  arm64 (`objc_msgSend_fpret` only matters for `long double` on x64); `CGRect` (32 bytes) is an HFA in d0–d3 on arm64
  but a memory return on x64, where `objc_msgSend_stret` is called with the hidden result pointer first. `BOOL` is one
  byte on both (signed char / bool). `[super hitTest:]` uses `objc_msgSendSuper` with a `struct objc_super`. Calls made
  from managed code run inside `objc_autoreleasePoolPush/Pop`.
- Run-time classes: `WFNTWebViewDelegate` (`objc_allocateClassPair(NSObject)`, `UnmanagedCallersOnly` IMPs with
  matching type encodings) is the `WKNavigationDelegate`, `WKUIDelegate`, `WKScriptMessageHandler`,
  `WKDownloadDelegate` and key-value observer of a view; `WFNTClipView` (`NSView`) is the clipping container: flipped
  (top-left coordinates), layer-backed with `masksToBounds` (and `clipsToBounds` on macOS 14+), a `CAShapeLayer` mask
  for non-rectangular parts, and a `hitTest:` that lets clicks on masked-out parts reach the SDL view.
- Blocks: completion handlers created by managed code are global blocks (`_NSConcreteGlobalBlock`,
  `BLOCK_IS_GLOBAL | BLOCK_HAS_SIGNATURE`) from a pool, with a slot that maps to the pending managed call, so that
  `_Block_copy`/`_Block_release` never copy or free them. Handlers WebKit gives us (decision handlers, the prompt
  completion) are `_Block_copy`'d, answered after the deferred event ran, and answered with a default when the view
  is disposed first (WebKit requires every handler to be called).
- Threading: the WinForms-NT UI thread is the main thread on macOS (SDL requires it for windows; .NET runs `Main` on the
  process's main thread; `Create` checks `+[NSThread isMainThread]`). WebKit delivers its callbacks through the main
  run loop, which SDL runs while it waits for events (`nextEventMatchingMask:untilDate:`); events are queued and run
  from `performSelectorOnMainThread:` after the callback, then the SDL loop is woken.
- Placement: the container is added on top of `[NSWindow contentView]` (`SDL_PROP_WINDOW_COCOA_WINDOW_POINTER`, kept
  above SDL's Metal view); frames are in points (= the logical units of the window, no scaling), converted to
  bottom-left coordinates when the content view is not flipped, with `NSViewMinYMargin` so that the top edge stays
  put while the window is resized.
- Events: `decidePolicyForNavigationAction` (main frame → `NavigationStarting`, cancel → policy cancel; new windows
  come through `createWebViewWithConfiguration:` → `NewWindowRequested`, opened in the same view; downloads
  (`shouldPerformDownload`, responses the view cannot show) → `DownloadStarting`, then `WKDownload` into `~/Downloads`
  on macOS 11.3+), `didCommitNavigation` → committed, `didFinishNavigation`/`didFail(Provisional)Navigation` →
  completed (cancellations and policy interruptions raise nothing), KVO on `title`, `URL`, `canGoBack`,
  `canGoForward`, `estimatedProgress` and the window's `firstResponder` (→ `GotFocus`), a local `NSEvent` key-down
  monitor for shortcuts typed in the view (Command = Control, as in the SDL backend; `nil` = handled).
- Script bridge: `__wfntPostMessage` = `webkit.messageHandlers.wfnt.postMessage`; `__wfntSendSync` = `prompt()` with a
  marker answered by `runJavaScriptTextInputPanelWithPrompt:...completionHandler:` (the page blocks until the handler
  runs; `WKScriptMessageHandlerWithReply` would only give a promise). The context menu has no public WKWebView event on
  macOS: a `contextmenu` listener asks the host synchronously and calls `preventDefault()` when the host cancels.
  `evaluateJavaScript:completionHandler:` results are serialized with `NSJSONSerialization` (inside a one-element array,
  so fragments work before macOS 10.15); "unsupported result type" is `null`. Snapshot: `takeSnapshotWithConfiguration:`
  → `CGImage` drawn into a BGRA CoreGraphics bitmap context over the bitmap's bits. `ZoomFactor` = `pageZoom` (macOS
  11+, else `magnification`), `UserAgent` = `customUserAgent`, POST data and headers through `NSMutableURLRequest`,
  `file:` URLs through `loadFileURL:allowingReadAccessToURL:`.

**Status.** Both hosts are written against the documented APIs and compile on Linux; the Linux build and unit tests run
their platform-neutral parts (clip layout, host messages, the prelude + bridge script run in Node.js against stubs of
WebView2's host object and WebKit's prompt channel, key/header/version mappings, download names). They have **not been
run on Windows or macOS by their author**: the CI jobs below are their first real runs. Not verified yet:

- WebView2 parented to a child window that is clipped by `SetWindowRgn` (DirectComposition content and window regions),
  negative `Controller.Bounds` offsets, the `IDispatch` host object from .NET 10 (the probe falls back to promises),
  `GetKeyState` modifiers in `AcceleratorKeyPressed`, focus hand-off between the backend's window and WebView2's windows.
- WKWebView: the x64 `objc_msgSend_stret` path (CI's `macos-latest` is arm64), the direction of the `CAShapeLayer`
  mask (`contentsAreFlipped`), KVO on `NSWindow.firstResponder` (the prelude's focus report is the fallback),
  `screencapture` permissions on CI (the screenshot is not a check; the engine snapshot is saved too).
- Both: high-DPI placement, IME, downloads, printing (`window.print()`), several browsers in one window.

Limits common to the three hosts: a handler of a synchronous `window.external` call (or of an event raised inside a
WebView2 callback without deferral) that itself waits for a script of the same page times out after
`WebBrowser.NTScriptTimeout` (the page is blocked); `alert()`/`confirm()`/`prompt()` of pages show no dialog on macOS
(no WinForms-NT UI for them yet); the status text (link under the mouse) is not available from WKWebView.

### Running the demo

```bash
dotnet build samples/WebBrowserDemo
dotnet samples/WebBrowserDemo/bin/Debug/net10.0/WebBrowserDemo.dll                    # interactive
dotnet samples/WebBrowserDemo/bin/Debug/net10.0/WebBrowserDemo.dll --auto shot.png     # unattended (CI)
```

On Linux without a display, prefix with `xvfb-run -a -s "-screen 0 1024x700x24"`. `--auto` prints each step and the
bridge results, saves a screenshot of the screen (`import` on Linux, `screencapture` on macOS, PowerShell
`CopyFromScreen` on Windows; not a check, CI machines may refuse it) and the engine's own snapshot
(`shot-view.png`, `IPlatformWebView.CaptureAsync`), then checks: `window.external.Hello/Add` reached
`ObjectForScripting` and the page got their values, `Document.InvokeScript` returned the page function's value and its
arguments arrived, the link navigation and `GoBack` completed. Exit code 0 = passed, 1 = a check failed (or an
exception), 2 = timeout (90 s), 3 = no web engine (the host's `LastError` is printed).

### What CI verifies

`.github/workflows/ci.yml` builds the solution and runs the headless tests on `ubuntu-latest`, `windows-latest` and
`macos-latest`, then runs `WebBrowserDemo --auto webbrowser.png` on each: WebKitGTK under Xvfb on Linux
(`libwebkitgtk-6.0-4`; the AppArmor restriction of unprivileged user namespaces is lifted for the WebKit sandbox),
WebView2 on Windows (the runtime is preinstalled), WKWebView on macOS. A failed check fails the job; the screenshots are
uploaded as the `webbrowser-<os>` artifact.

## Windows Forms API mapping

| WebBrowser API | Implementation |
|---|---|
| `Navigate(...)`, `Url`, `GoBack/GoForward/GoHome/GoSearch`, `Refresh`, `Stop`, `CanGoBack/Forward` (+changed events), `IsBusy`, `ReadyState` | engine navigation + history |
| `DocumentText` get/set, `DocumentStream`, `DocumentTitle`, `DocumentType`, `StatusText`, `EncryptionLevel` | `NavigateToString`, script (`document.documentElement.outerHTML`), title events; `EncryptionLevel` from the scheme/certificate when available |
| `Navigating` (cancel), `Navigated`, `DocumentCompleted`, `NewWindow` (cancel), `ProgressChanged`, `FileDownload`, `StatusTextChanged`, `DocumentTitleChanged` | engine events |
| `ObjectForScripting` + `window.external.Method(...)` | injected JS shim that posts messages; the host invokes the object by reflection and returns results |
| `Document` (`HtmlDocument`, `HtmlElement`, `HtmlWindow`) | a subset backed by script calls: `GetElementById`, `InvokeScript`, `Body.InnerHtml/InnerText`, `All`, `GetElementsByTagName`, attributes, `Click`/`Focus`, events through the message bridge. The MSHTML-specific members stay present (API compatible) and throw `PlatformNotSupportedException` |
| `ScriptErrorsSuppressed`, `IsWebBrowserContextMenuEnabled`, `WebBrowserShortcutsEnabled`, `AllowNavigation`, `AllowWebBrowserDrop` | engine settings / navigation filter / context-menu and accelerator events |
| `ShowPrintDialog`, `Print`, `ShowSaveAsDialog`, `ShowPageSetupDialog`, `ShowPropertiesDialog` | engine print (WebView2 `ShowPrintUI`, `WKWebView printOperation`); the others no-ops (printing is excluded) |
| `ActiveXInstance`, `AxHost` members | obsolete (WFNT0001), `null` |

## Testing

- A `HeadlessWebView` in the headless platform: records navigations, raises the event sequence, evaluates a tiny
  scripted DOM model; tests cover the WebBrowser event order, cancellation, `DocumentText`, the scripting bridge, bounds
  and clip updates while scrolling and after a scale change of the window (`DpiChangeTests`), focus hand-off.
- The shared host code and the platform-neutral parts of the hosts are unit-tested on every OS
  (`WebViewHostSupportTests`), including the prelude and the bridge script run in Node.js against stubs of each
  engine's channels.
- The mobile and Wayland hosts' shared parts (`WebViewHostMobileTests`): region arithmetic against windows drawn in the
  same view, document scripts in HTML and the per-document claim, HTTP helpers, the error mappings (Android, NSURL,
  GLib), the navigation tracker, the Android and iOS preludes with the bridge in Node.js, and the WPE input mapping.
- CI: `WebBrowserDemo --auto` on the real engine of each runner (WebView2 on `windows-latest`, WKWebView on
  `macos-latest`, WebKitGTK under Xvfb on `ubuntu-latest`), see "What CI verifies" above; the iOS job runs the gallery's
  web page in the simulator.

## Milestones

1. Abstraction (`IPlatformWebView`), `WebBrowser` API with the headless engine, tests. Linux engine spike (WPE vs
   WebKitGTK embedding).
2. Windows WebView2 host (navigation, events, bounds/clip, focus, script bridge).
3. macOS WKWebView host.
4. Linux host (the spike's choice).
5. `HtmlDocument` subset, `DrawToBitmap` via capture, printing hooks.
6. Mobile hosts (done: Android verified, iOS on CI) and the Wayland host (WPE offscreen, verified).
