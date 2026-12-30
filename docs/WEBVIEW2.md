# WebView2

`System.Windows.Forms.WebView2` is a `WebView2` control source compatible with Microsoft's
`Microsoft.Web.WebView2.WinForms.WebView2` (the WinForms control of the
[Microsoft.Web.WebView2](https://www.nuget.org/packages/Microsoft.Web.WebView2) package) and with the commonly used part of
its `Microsoft.Web.WebView2.Core` API, with the same namespaces, type names and signatures. It runs on every
WinForms-NT platform, on the web engine abstraction of `WebBrowser` (`IPlatformWebView`, see
[WEBBROWSER.md](WEBBROWSER.md)):

| Platform | Engine |
|---|---|
| Windows | Microsoft Edge WebView2 (`System.Windows.Forms.WebView.Windows`, the Core API of Microsoft's package) |
| macOS | WKWebView (`System.Windows.Forms.WebView.Mac`) |
| Linux | WebKitGTK 4.1 rendered offscreen, painted by the control (`System.Windows.Forms.WebView.Linux`) |
| Android | `android.webkit.WebView` (`System.Windows.Forms.Android`) |
| iOS | `WKWebView` (`System.Windows.Forms.iOS`) |
| Tests, CI, servers | the headless engine of the headless platform (`HeadlessWebView`) |

![WebView2Demo on WebKitGTK (CapturePreviewAsync)](images/webview2-webkitgtk.png)

## Porting an application

Replace the package reference with a reference to the assembly (and deploy the engine hosts, as for `WebBrowser`):

```xml
<!-- Before -->
<PackageReference Include="Microsoft.Web.WebView2" Version="1.0.*" />

<!-- After (WinForms-NT) -->
<ProjectReference Include="path/to/src/System.Windows.Forms.WebView2/System.Windows.Forms.WebView2.csproj" />
<ProjectReference Include="path/to/src/System.Windows.Forms.WebView.Windows/System.Windows.Forms.WebView.Windows.csproj" />
<ProjectReference Include="path/to/src/System.Windows.Forms.WebView.Mac/System.Windows.Forms.WebView.Mac.csproj" />
<ProjectReference Include="path/to/src/System.Windows.Forms.WebView.Linux/System.Windows.Forms.WebView.Linux.csproj" />
```

The code stays as it is: `using Microsoft.Web.WebView2.WinForms;`, `using Microsoft.Web.WebView2.Core;`,
`await webView.EnsureCoreWebView2Async()`, `webView.Source = ...`, `webView.CoreWebView2.WebMessageReceived += ...`,
designer code with `((ISupportInitialize)webView).BeginInit()/EndInit()`, pages that call `chrome.webview.postMessage` or
`chrome.webview.hostObjects`. `samples/WebView2Demo` is such an application (its `--auto` mode runs a scenario and checks
it, see "Verified").

The Windows engine host references Microsoft's package itself, with `PrivateAssets="all"`: its assemblies are copied
next to the application (`Microsoft.Web.WebView2.Core.dll`, `runtimes/win-*/native/WebView2Loader.dll`) but are not
given to the compiler of the projects that reference the host, so an application that references both the host and
`System.Windows.Forms.WebView2` sees one `Microsoft.Web.WebView2.Core.CoreWebView2`, the WinForms-NT one. (The two
assemblies have different names, so both load side by side at run time.)

## What is implemented

`Microsoft.Web.WebView2.WinForms`:

- `WebView2 : Control, ISupportInitialize`: `Source` (setting it navigates and initializes the control implicitly
  with `CreationProperties`; deferred between `BeginInit` and `EndInit`), `CoreWebView2`, `EnsureCoreWebView2Async(environment)`
  and `EnsureCoreWebView2Async(environment, controllerOptions)`, `CreationProperties`, `ZoomFactor`, `DefaultBackgroundColor`,
  `AllowExternalDrop`, `CanGoBack`/`CanGoForward`, `GoBack`/`GoForward`/`Reload`/`Stop`, `NavigateToString`,
  `ExecuteScriptAsync`; events `CoreWebView2InitializationCompleted`, `NavigationStarting`, `NavigationCompleted`,
  `SourceChanged`, `ContentLoading`, `WebMessageReceived`, `ZoomFactorChanged` (raised with the control as sender) and
  their protected `On*` methods.
- `CoreWebView2CreationProperties` (`BrowserExecutableFolder`, `UserDataFolder`, `Language`, `AdditionalBrowserArguments`,
  `ProfileName`, `IsInPrivateModeEnabled`, `AreBrowserExtensionsEnabled`, `ScriptLocale`).

`Microsoft.Web.WebView2.Core`:

- `CoreWebView2`: `Navigate`, `NavigateToString`, `GoBack`, `GoForward`, `Reload`, `Stop`, `Source`, `DocumentTitle`,
  `CanGoBack`, `CanGoForward`, `ExecuteScriptAsync`, `AddScriptToExecuteOnDocumentCreatedAsync`,
  `RemoveScriptToExecuteOnDocumentCreated`, `PostWebMessageAsJson`, `PostWebMessageAsString`, `AddHostObjectToScript`,
  `RemoveHostObjectFromScript`, `CapturePreviewAsync`, `SetVirtualHostNameToFolderMapping`,
  `ClearVirtualHostNameToFolderMapping`, `ShowPrintUI`, `Settings`, `Environment`, `StatusBarText`; events
  `NavigationStarting`, `ContentLoading`, `SourceChanged`, `HistoryChanged`, `NavigationCompleted`, `DOMContentLoaded`,
  `DocumentTitleChanged`, `WebMessageReceived`, `NewWindowRequested` (with `Handled`, `NewWindow` and `GetDeferral`),
  `ContextMenuRequested`, `StatusBarTextChanged`, `WindowCloseRequested`, `PermissionRequested` (see
  [Permissions](#permissions)).
- `CoreWebView2Settings`, `CoreWebView2Environment` (`CreateAsync`, `BrowserVersionString`, `UserDataFolder`,
  `GetAvailableBrowserVersionString`, `CompareBrowserVersions`, `CreateCoreWebView2ControllerOptions`),
  `CoreWebView2EnvironmentOptions`, `CoreWebView2ControllerOptions`, `CoreWebView2CustomSchemeRegistration`, the event
  args, `CoreWebView2Deferral`, `CoreWebView2ContextMenuItem`, `WebView2RuntimeNotFoundException`, and the enums
  `CoreWebView2WebErrorStatus`, `CoreWebView2PermissionKind`, `CoreWebView2PermissionState`, `CoreWebView2NavigationKind`,
  `CoreWebView2CapturePreviewImageFormat`, `CoreWebView2HostResourceAccessKind`, `CoreWebView2ProcessFailedKind`,
  `CoreWebView2ProcessFailedReason`, `CoreWebView2ContextMenuItemKind`, `CoreWebView2ContextMenuTargetKind`.

### Behavior

- **Initialization** is asynchronous as Microsoft's: `EnsureCoreWebView2Async` returns at once and continues from the
  message loop; `CoreWebView2InitializationCompleted` is raised on the UI thread, then the task completes, then `Source`
  (if set) is navigated. The control must be on a shown form for the engine view to exist: until then the task waits.
  Calling it again returns the same task; another environment throws `ArgumentException` (Microsoft's message). Without
  an engine (`IPlatform.CreateWebView` returns `null`) the initialization fails with `WebView2RuntimeNotFoundException`
  (`IsSuccess` false) and the control paints "Web content is not available on this platform". Members that need the
  engine throw `InvalidOperationException` before the initialization (`ExecuteScriptAsync`, `NavigateToString`) or do
  nothing (`GoBack`...), as Microsoft's.
- **Events** follow Microsoft's order: `NavigationStarting` → `SourceChanged` (`IsNewDocument`) → `ContentLoading` →
  `HistoryChanged` → `DocumentTitleChanged` → (`DOMContentLoaded`) → `NavigationCompleted`. Every navigation has a
  `NavigationId` (redirects keep it); `NavigationKind` tells `Reload`, `BackOrForward` and `NewDocument` apart.
  Canceling `NavigationStarting` reports `NavigationCompleted` with `IsSuccess = false` and
  `WebErrorStatus = OperationCanceled`. Failed navigations map the engine's error text to a `CoreWebView2WebErrorStatus`
  (timeouts, DNS, certificates, refused connections, aborted).
- **`ExecuteScriptAsync`** returns the JSON of the script's value (`null` for `undefined`, for functions and when the
  script throws), as Microsoft's.
- **Page side.** Every document gets `window.chrome.webview` (`postMessage`, `addEventListener`/`removeEventListener`
  for `message`, `hostObjects`, `hostObjects.sync`), injected before the page's own scripts on every engine, including
  Edge WebView2: there it replaces the native object (whose channels the host captured first), so messages and host
  objects take the same path everywhere. `PostWebMessageAsJson` delivers the parsed value as `event.data`,
  `PostWebMessageAsString` the string; `chrome.webview.postMessage(value)` raises `WebMessageReceived` with
  `WebMessageAsJson` = `JSON.stringify(value)` and `TryGetWebMessageAsString` (throws `ArgumentException` when the
  message is not a string). `window.close()` raises `WindowCloseRequested`.
- **Host objects.** `AddHostObjectToScript(name, obj)` makes `obj` reachable as `chrome.webview.hostObjects.name`:
  `await proxy.Method(args)` calls a method, `await proxy.Property` reads a property, `proxy.Property = value` sets it.
  `chrome.webview.hostObjects.sync.name` does the same synchronously on the engines that can answer the page
  synchronously (all three native engines; the headless engine with `SupportsSynchronousMessages`), else it throws.
  Members are found by reflection (public, case-insensitive), arguments converted from JSON to the parameter types
  (objects through `System.Text.Json`), results converted to JSON; a method returning a `Task` settles the page's
  promise when it completes. `CoreWebView2Settings.AreHostObjectsAllowed = false` rejects the calls. The machinery is
  the one of `WebBrowser.ObjectForScripting` (`WebBrowserScriptBridge.InvokeMember`).
- **Settings applied**: `IsWebMessageEnabled` (messages are dropped both ways), `AreHostObjectsAllowed`,
  `AreDefaultContextMenusEnabled` (`false`: no engine menu, the control's `ContextMenuStrip` instead, as
  `WebBrowser.IsWebBrowserContextMenuEnabled`), `AreBrowserAcceleratorKeysEnabled` (`false`: F-keys and Ctrl/Alt
  shortcuts other than editing keys do not reach the page), `UserAgent`, and `AreDevToolsEnabled` (`true` by default, as
  Microsoft's; the engine hosts default to it too, `WebBrowser` included, and the control gives the setting to each
  engine view as soon as it gets one). They can be changed at any time, also in `CoreWebView2InitializationCompleted` before the engine has
  created its controller (the engine host keeps them until then). The form's shortcuts (`ProcessCmdKey`) always see
  the keys first.
- **Developer tools** (`AreDevToolsEnabled`, `true` by default; `CoreWebView2.OpenDevToolsWindow()`):
  - Windows, Edge WebView2: Edge's setting (F12, Ctrl+Shift+I, "Inspect"); `OpenDevToolsWindow` opens Edge's DevTools
    window (on the engine's UI thread, once the engine is ready).
  - Linux, WebKitGTK: the developer extras (`webkit_settings_set_enable_developer_extras`: "Inspect Element" in the
    context menu); `OpenDevToolsWindow` shows the Web Inspector (`webkit_web_inspector_show`) in its own window. With
    the setting off it does nothing, as WebKit's inspector needs the developer extras.
  - macOS, WKWebView: `isInspectable` (macOS 13.3 and later; earlier versions have no public switch): Safari's Develop
    menu attaches to the page (Safari Settings, Advanced, "Show features for web developers"; then Develop, this Mac,
    the page). `OpenDevToolsWindow` is not supported, WKWebView has no API to open Web Inspector from the application
    (the standard error says so once).
- **Placement, focus, z-order**: the hosting of `WebBrowser` (`NTWebViewSite`): the engine view follows the control's
  bounds, is clipped to its visible part (controls of the same form above it are cut out), Tab/Shift+Tab enter and leave
  the page. When the window moves to a monitor of another DPI the view is placed again at once at the new scale (Edge:
  new pixel bounds and `RasterizationScale`), see docs/WEBBROWSER.md (Placement). Moved to another form, the control
  keeps its `CoreWebView2` (same instance, scripts, host objects, settings) on a new engine view and reloads the page.
- **Dispose** closes the `CoreWebView2`: its members throw `InvalidOperationException` afterwards, as do
  `WebView2.CoreWebView2` and `EnsureCoreWebView2Async`.

### Permissions

`CoreWebView2.PermissionRequested` lets the application allow or deny what a page asks for: the clipboard
(`navigator.clipboard.read`), the microphone and the camera (`getUserMedia`), the location, notifications.

```csharp
webView.CoreWebView2.PermissionRequested += async (_, e) =>
{
    if (e.Uri != "https://editor.example.com/")
        return;                                     // Default: the engine decides
    if (e.PermissionKind == CoreWebView2PermissionKind.ClipboardRead)
        e.State = CoreWebView2PermissionState.Allow;
    else if (e.PermissionKind is CoreWebView2PermissionKind.Microphone or CoreWebView2PermissionKind.Camera)
    {
        using CoreWebView2Deferral deferral = e.GetDeferral();
        e.State = await AskUserAsync(e.PermissionKind)   // a dialog of the application
            ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
    }
};
```

- The event is raised on the UI thread, with the page's origin in `Uri`. The answer is read when the handlers return, or
  when the deferral completes (on any thread). Each request is answered once; closing the view denies those that wait.
- Without a handler, or with `State` left at `Default`, the engine does what it does without the event.
- A page that asks for the microphone and the camera together raises `Microphone`, then, if that was allowed, `Camera`:
  it gets them only if both are allowed.
- A page asks only from a secure address (https, `localhost`, or a virtual host): not the HTML of `NavigateToString`.
- Per engine:
  - **Linux (WebKitGTK).** Without an answer every request is denied. The clipboard needs WebKitGTK 2.42 or later
    (earlier versions deny it without asking) and a user gesture: call `navigator.clipboard.read()` in a click
    handler. The page's scripts stand still until the request is answered, so show a dialog, but don't wait for the
    page. A page may read what it copied itself without a request. The microphone and the camera need GStreamer's
    capture plugins (`gstreamer1.0-plugins-good`, `-bad` on Debian and Ubuntu). For a request of an `<iframe>`,
    `Uri` is the top page's: WebKitGTK doesn't tell the frame's.
  - **Windows (Edge WebView2).** The engine's own event is forwarded. Default shows Edge's prompt. Edge keeps an answer in
    its profile and doesn't ask again for that origin, unless `SavesInProfile` is set to false.
  - **macOS (WKWebView).** The microphone and the camera, on macOS 12 and later; Default shows WebKit's own prompt. The
    application's `Info.plist` needs `NSMicrophoneUsageDescription` and `NSCameraUsageDescription`: macOS ends an
    application that captures without them, and it asks the user once for the application as well. WebKit has no public
    API for the clipboard: it decides itself (it shows its Paste button), and the event is not raised for it.
  - **Android and iOS.** Requests are not forwarded: the event is not raised, and the engine decides as before.

## Differences from Microsoft's control

Common to every engine:

- `CoreWebView2Environment`: `browserExecutableFolder` is ignored (the platform's engine is used), the user data folder
  and the options are kept but informational (each engine keeps its own data); `BrowserVersionString` is the version of
  the engine (WebKitGTK 2.52.6, Edge 1xx..., WKWebView's WebKit) once a control of the environment created its view
  (before that, the version of the last engine created in the process, or `0.0.0.0`); `GetAvailableBrowserVersionString`
  never throws; `NewBrowserVersionAvailable` is never raised; `CreateCoreWebView2ControllerAsync` throws
  `NotSupportedException` (no native window handles: use the control), so `CoreWebView2Controller` exists for source
  compatibility only.
- `ZoomFactorChanged` is raised when the application changes `ZoomFactor`, not when the user zooms with the engine's
  own gestures (the engines do not report it).
- `NewWindowRequested`: not handled, the page opens in the same view (the engines of WinForms-NT open no browser
  windows), as `WebBrowser.NewWindow`. `Handled = true` opens nothing, `NewWindow = otherWebView.CoreWebView2` loads the
  page in another control, `GetDeferral()` defers the decision.
- `ContextMenuRequested`: `MenuItems` is always empty (the engines do not expose their menu); `Handled` hides the
  engine menu.
- `SetVirtualHostNameToFolderMapping`: navigations to `http(s)://host/...` (from the host or from links) load the file
  of the folder as a `file:` document and `Source`/event addresses report the virtual address. The document's origin is
  `file:`, so absolute subresource addresses on the virtual host, `fetch`/XHR to it and CORS rules are not served
  (relative addresses work). `accessKind` is not applied.
- `AddHostObjectToScript`: any .NET object works (no `[ComVisible]` requirement); results that are objects are given to
  the page as JSON values, not as further proxies; host object proxies cannot be passed back as arguments;
  `hostObjects.options` exists but is not used.
- `PostWebMessageAsJson` before the page registered its `message` listener is lost (as on Edge when the page has no
  listener yet). `chrome.webview.postMessageWithAdditionalObjects` posts the message without the objects;
  `releaseBuffer` does nothing (no shared buffers).
- Settings kept without effect: `IsScriptEnabled`, `AreDefaultScriptDialogsEnabled`, `IsStatusBarEnabled` (the status
  text is in `StatusBarText`), `AreDevToolsEnabled` on Android and iOS, `IsZoomControlEnabled`,
  `IsBuiltInErrorPageEnabled`, `IsPasswordAutosaveEnabled`, `IsGeneralAutofillEnabled`, `IsPinchZoomEnabled`,
  `IsSwipeNavigationEnabled`, `IsReputationCheckingRequired`, `IsNonClientRegionSupportEnabled`;
  `CoreWebView2ControllerOptions` and `CreationProperties` profile/InPrivate/locale values are kept, not applied.
- Inert members: `OpenDevToolsWindow` on macOS (see "Developer tools": a message on the standard
  error) and on Android and iOS, `TrySuspendAsync` (returns `false`), `Resume`, `IsMuted` (kept), `BrowserProcessId` (0);
  `ProcessFailed` is never raised; `CallDevToolsProtocolMethodAsync` throws `NotSupportedException`.
- `DefaultBackgroundColor` is painted by the control until the engine view covers it; the engines draw their own page
  background (no transparent pages). `AllowExternalDrop` is kept; the engines decide.
- Not provided (an application using them does not compile until it drops them): `WebResourceRequested` and
  `AddWebResourceRequestedFilter`, `CookieManager`, `Profile`, `DownloadStarting`, `FrameNavigationStarting/Completed`,
  `ScriptDialogOpening`, `BasicAuthenticationRequested`, `ServerCertificateErrorDetected`, `PrintAsync`/`PrintToPdfAsync`,
  `ExecuteScriptWithResultAsync`, `GetDevToolsProtocolEventReceiver`, `NavigateWithWebResourceRequest`, the composition
  controller and the WPF control.

Per engine:

| | Edge WebView2 (Windows) | WKWebView (macOS) | WebKitGTK (Linux) | android.webkit.WebView | WKWebView (iOS) | Headless |
|---|---|---|---|---|---|---|
| `chrome.webview` | the WinForms-NT object replaces the native one | injected | injected | injected (document start with androidx.webkit, else at commit/finish and in `NavigateToString` HTML) | injected | not run (tests post the messages) |
| `hostObjects.sync` | yes (the host's `IDispatch` channel) | yes (a blocking prompt panel) | yes (`script-dialog`) | yes (`@JavascriptInterface`, JavaBridge thread) | yes (a blocking prompt panel) | with `SupportsSynchronousMessages` |
| `HttpStatusCode` | yes | yes | yes (main resource response) | 200 or the error status (`onReceivedHttpError`) | yes (navigation response) | 200 |
| `WebErrorStatus` | the engine's | from the error text | from the error text (POST: GLib error domains) | Android error codes | `NSURLErrorDomain` codes | n/a |
| `CapturePreviewAsync` | `CapturePreviewAsync` of the engine | `takeSnapshot` | `webkit_web_view_get_snapshot` | the view drawn into a bitmap | `takeSnapshot` | a white picture |
| `ZoomFactor` | the controller's | `pageZoom` | zoom level | text zoom | `pageZoom` | kept |
| `OpenDevToolsWindow`, `AreDevToolsEnabled` | Edge's DevTools window, Edge's setting | not supported (a message), `isInspectable` (13.3+: Safari's Develop menu) | the Web Inspector window, developer extras | nothing, kept | nothing, kept | recorded (`DevToolsOpenCount`, `DevToolsEnabled`) |
| `RemoveScriptToExecuteOnDocumentCreated` | engine ids | `removeAllUserScripts` + re-add | `webkit_user_content_manager_remove_script` | yes | `removeAllUserScripts` + re-add | removed |
| User zoom gestures, `ZoomFactorChanged` | not reported | not reported | not reported | not reported | not reported | n/a |
| Status of the code | written, compile-checked | written, compile-checked | verified (`WebView2Demo --auto` under Xvfb) | verified with `WebBrowser` (Gallery.Android); the control is the same code | written (not compiled here), run by the iOS CI job | unit tests |

## Verified

- Unit tests (`tests/System.Windows.Forms.Tests/WebView2Tests.cs`, headless engine): initialization sequence and its
  failure without engine, implicit initialization by `Source`, `ISupportInitialize`, event order and navigation ids,
  cancel, failures, `NavigateToString`, `NewWindowRequested` (handled, other control, deferral), virtual host names,
  `ExecuteScriptAsync`, document scripts, web messages both ways, DOMContentLoaded and `window.close`, host objects
  (synchronous, asynchronous, task results, errors, `AreHostObjectsAllowed`), settings (`AreDevToolsEnabled` given to
  the engine, also from `CoreWebView2InitializationCompleted` and on the view of another form), `OpenDevToolsWindow`,
  context menu, accelerator keys, zoom, `CapturePreviewAsync`, the placement after a scale change of the window (a tool
  bar above an application control holding the view), moving to another form, disposal; the page script
  (`chrome.webview`) run in Node.js on the prelude of each engine (Edge with a native `chrome.webview` stub, WebKit, an
  engine without synchronous channel). `NoNativeCodeTests` covers the assembly.
- `samples/WebView2Demo --auto capture.png` on WebKitGTK 2.52.6 under Xvfb (Linux): initialization, page →
  host (`chrome.webview.postMessage`, `hostObjects.calculator.Add`, `hostObjects.sync.calculator.Greet`), host → page
  (`PostWebMessageAsString/Json`, `ExecuteScriptAsync`), `AddScriptToExecuteOnDocumentCreatedAsync`,
  `CapturePreviewAsync` (the picture above), a link and `GoBack`:

  ```bash
  dotnet build samples/WebView2Demo
  xvfb-run -a -s "-screen 0 1024x700x24" dotnet samples/WebView2Demo/bin/Debug/net10.0/WebView2Demo.dll --auto capture.png
  ```

- The Windows and macOS engine paths are compile-checked on Linux; they are those of `WebBrowser` plus the capture of
  the native `chrome.webview` channels in the Edge prelude and the removal of document scripts. CI
  (`.github/workflows/ci.yml`) runs `WebView2Demo --auto` on each engine (Edge WebView2 with the Win32 backend,
  WKWebView, WebKitGTK under Xvfb); those runs have not happened yet (CI is paused).
