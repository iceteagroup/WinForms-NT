// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;

namespace System.Windows.Forms.Platform.Edge;

/// <summary>
///  <see cref="IPlatformWebView"/> on Microsoft Edge WebView2 (Core API). The <see cref="CoreWebView2Controller"/> is
///  parented to a child window of the host window that covers the visible part of the control (the bounding box of
///  <see cref="SetClip"/>, with a window region when that part is not a rectangle); the controller sits inside it at
///  the control's bounds. See <see cref="WebViewClipLayout"/>.
/// </summary>
/// <remarks>
///  <para>
///   <b>Threading.</b> Everything runs on the STA UI thread. WebView2 runs its callbacks serially and cannot run them
///   while an event handler runs a nested message loop (the synchronous <c>HtmlDocument</c> API waits for scripts that
///   way), so the events are raised from a message posted to the child window (<see cref="WebViewEventQueue"/>), after
///   the WebView2 callback returned. Cancelable events with a WebView2 deferral (new window, context menu, download)
///   complete it there. <c>NavigationStarting</c> and <c>AcceleratorKeyPressed</c> have no deferral and are raised
///   synchronously (<c>NavigationStarting</c> after the queued events, to keep the order).
///  </para>
///  <para>
///   <b>Script bridge.</b> <c>__wfntPostMessage</c> is <c>chrome.webview.postMessage</c> (<c>WebMessageReceived</c>);
///   <c>__wfntSendSync</c> calls the host object <c>chrome.webview.hostObjects.sync.wfnt.Send</c>
///   (<see cref="WebView2ScriptChannel"/>, a COM-visible object WebView2 calls through <c>IDispatch</c> while the page
///   waits), defined only when that proxy works (otherwise <c>window.external</c> falls back to promises).
///   <see cref="PostWebMessage"/> runs <c>window.__wfntReceiveMessage</c>.
///  </para>
/// </remarks>
public sealed unsafe class WebView2WebView : IPlatformWebView
{
    private const string WindowClass = "WinFormsNT.WebView2Host";
    private const uint WM_RUN_EVENTS = User32.WM_APP + 0x57;
    private const string HostObjectName = "wfnt";
    private const string PingMessage = "{\"t\":\"__wfntPing\"}";

    private static readonly Dictionary<nint, WebView2WebView> s_views = [];
    private static bool s_classRegistered;
    private static nint s_locationHook;

    private readonly IPlatformWindow _host;
    private readonly nint _parent;
    private readonly Action _wakeup;
    private readonly int _uiThread;
    private readonly WebViewEventQueue _events;
    private readonly List<string> _scripts = [];
    private readonly List<(string Script, Task<string> Id)> _scriptIds = [];
    private readonly List<Action<CoreWebView2>> _pending = [];
    private readonly HashSet<ulong> _canceledNavigations = [];
    private readonly List<WebViewPermissionRequestedEventArgs> _permissions = [];
    private nint _child;
    private CoreWebView2Environment? _environment;
    private CoreWebView2Controller? _controller;
    private CoreWebView2? _core;
    private bool _ready;
    private Rectangle _bounds = new(0, 0, 1, 1);
    private Rectangle[]? _clip;
    private Rectangle[]? _appliedMask;
    private double _appliedScale;
    private bool _rasterizationScaleSupported;
    private bool _visible;
    private bool _hasFocus;
    private WebViewFocusReason? _pendingFocus;
    private double _zoomFactor = 1;
    private string? _userAgent;
    private string? _defaultUserAgent;

    /// <summary>
    ///  The developer tools are on by default, as in Microsoft's WebView2 (<c>CoreWebView2Settings.AreDevToolsEnabled</c>):
    ///  F12, Ctrl+Shift+I, "Inspect" in the context menu and <c>OpenDevToolsWindow</c> work without a debugger. The
    ///  WebView2 control also gives its setting as soon as the view is created (CoreWebView2.Attach).
    /// </summary>
    internal const bool DefaultDevToolsEnabled = true;

    private bool _devToolsEnabled = DefaultDevToolsEnabled;
    private bool _pendingDevTools;

    private bool _canGoBack;
    private bool _canGoForward;
    private bool _loading;
    private bool _pendingStringDocument;
    private bool _stringDocument;
    private bool _disposed;

    internal WebView2WebView(IPlatformWindow host, nint parent, Task<CoreWebView2Environment> environment, string browserVersion, Action wakeup)
    {
        _host = host;
        _parent = parent;
        _wakeup = wakeup;
        _uiThread = Environment.CurrentManagedThreadId;
        EngineVersion = WebView2Host.ParseVersion(browserVersion);
        _events = new WebViewEventQueue(() => User32.PostMessage(_child, WM_RUN_EVENTS, 0, 0), WebView2Host.ReportException);

        RegisterWindowClass();
        fixed (char* className = WindowClass)
        {
            _child = User32.CreateWindowEx(
                User32.WS_EX_NOPARENTNOTIFY,
                className,
                null,
                User32.WS_CHILD | User32.WS_CLIPCHILDREN | User32.WS_CLIPSIBLINGS,
                0,
                0,
                1,
                1,
                parent,
                0,
                Kernel32.GetModuleHandle(0),
                0);
        }

        if (_child == 0)
        {
            throw new InvalidOperationException($"CreateWindowEx failed ({Marshal.GetLastPInvokeError()}).");
        }

        s_views[_child] = this;
        HookParentMoves();

        AddScriptToExecuteOnDocumentCreated(Prelude);
        Then(environment, OnEnvironmentCreated);
    }

    /// <summary>The bridge functions on top of <c>chrome.webview</c> (see the remarks of the class).</summary>
    /// <remarks>
    ///  The native <c>chrome.webview</c> channels are captured first (<c>window.__wfntNativeWebView</c>): the WebView2
    ///  control of System.Windows.Forms.WebView2 replaces <c>window.chrome.webview</c> with its own object on every
    ///  engine, so that page messages and host objects take the same path everywhere.
    /// </remarks>
    internal static readonly string Prelude = """
        (function () {
          var w = window.chrome && window.chrome.webview;
          if (w && !window.__wfntNativeWebView) {
            Object.defineProperty(window, '__wfntNativeWebView', { value: { postMessage: w.postMessage.bind(w), hostObjects: w.hostObjects } });
          }
        })();

        """
        + WebViewHostScripts.CreatePrelude("window.__wfntNativeWebView.postMessage(s);", sendSyncBody: null, tabHandOff: false)
        + """
        (function () {
          var ok;
          function channel() { return window.__wfntNativeWebView.hostObjects.sync.wfnt; }
          Object.defineProperty(window, '__wfntSendSync', {
            configurable: true,
            get: function () {
              if (ok === undefined) {
                try { ok = typeof channel().Send('{"t":"__wfntPing"}') === 'string'; } catch (e) { ok = false; }
              }
              return ok ? function (s) { return channel().Send(String(s)); } : undefined;
            }
          });
        })();
        """;

    /// <summary>The version of the WebView2 runtime (Chromium-based Edge).</summary>
    public Version EngineVersion { get; }

    /// <summary>The child window that holds the controller (tests and diagnostics).</summary>
    internal nint ChildWindow => _child;

    // -----------------------------------------------------------------------------------------------------------
    // Engine start
    // -----------------------------------------------------------------------------------------------------------

    /// <summary>Continues on the UI thread when <paramref name="task"/> completes (WebView2 completes on it already).</summary>
    private void Then<T>(Task<T> task, Action<Task<T>> continuation)
    {
        task.ContinueWith(
            t =>
            {
                if (Environment.CurrentManagedThreadId == _uiThread)
                {
                    Guard(() => continuation(t));
                }
                else
                {
                    _events.Enqueue(() => continuation(t));
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void OnEnvironmentCreated(Task<CoreWebView2Environment> task)
    {
        if (_disposed)
        {
            return;
        }

        if (!task.IsCompletedSuccessfully)
        {
            Fail("CoreWebView2Environment.CreateAsync", task.Exception);
            return;
        }

        _environment = task.Result;
        Then(_environment.CreateCoreWebView2ControllerAsync(_child), OnControllerCreated);
    }

    private void OnControllerCreated(Task<CoreWebView2Controller> task)
    {
        if (!task.IsCompletedSuccessfully)
        {
            Fail("CreateCoreWebView2ControllerAsync", task.Exception);
            return;
        }

        CoreWebView2Controller controller = task.Result;
        if (_disposed)
        {
            controller.Close();
            return;
        }

        _controller = controller;
        CoreWebView2 core = controller.CoreWebView2;
        _core = core;

        CoreWebView2Settings settings = core.Settings;
        settings.IsStatusBarEnabled = false;      // the status text goes to WebBrowser.StatusText
        settings.AreHostObjectsAllowed = true;
        settings.IsWebMessageEnabled = true;

        // The value given before the controller existed: the WebView2 control raises CoreWebView2InitializationCompleted
        // (where applications set their settings) when this view is created, before WebView2 created its controller.
        settings.AreDevToolsEnabled = _devToolsEnabled;
        _defaultUserAgent = settings.UserAgent;
        if (!string.IsNullOrEmpty(_userAgent))
        {
            settings.UserAgent = _userAgent;
        }

        controller.ZoomFactor = _zoomFactor;

        // The scale of the page is the scale of the host window, given by ApplyPlacement with the bounds (see there):
        // WebView2 must not track the monitor by itself. Bounds are device pixels (the default bounds mode, set
        // explicitly: UseRasterizationScale would multiply the pixel bounds of WebViewClipLayout by the scale again).
        // ICoreWebView2Controller3 (every evergreen runtime): without it (NotImplementedException) WebView2 keeps
        // following the monitor by itself, as before.
        try
        {
            controller.BoundsMode = CoreWebView2BoundsMode.UseRawPixels;
            controller.ShouldDetectMonitorScaleChanges = false;
            _rasterizationScaleSupported = true;
        }
        catch (NotImplementedException)
        {
            _rasterizationScaleSupported = false;
        }
        core.AddHostObjectToScript(HostObjectName, new WebView2ScriptChannel(this));

        core.NavigationStarting += OnNavigationStarting;
        core.ContentLoading += OnContentLoading;
        core.SourceChanged += (s, e) => _events.Enqueue(() => SourceChanged?.Invoke(this, EventArgs.Empty));
        core.HistoryChanged += (s, e) => _events.Enqueue(CheckHistory);
        core.NavigationCompleted += OnNavigationCompleted;
        core.DocumentTitleChanged += (s, e) => _events.Enqueue(() => DocumentTitleChanged?.Invoke(this, EventArgs.Empty));
        core.NewWindowRequested += OnNewWindowRequested;
        core.PermissionRequested += OnPermissionRequested;
        core.WebMessageReceived += OnWebMessageReceived;
        core.StatusBarTextChanged += (s, e) =>
        {
            string text = core.StatusBarText ?? string.Empty;
            _events.Enqueue(() => StatusTextChanged?.Invoke(this, new WebViewStatusTextChangedEventArgs(text)));
        };
        core.ContextMenuRequested += OnContextMenuRequested;
        core.DownloadStarting += OnDownloadStarting;
        core.ProcessFailed += (s, e) => WebView2Host.ReportError($"WebView2 process failed: {e.ProcessFailedKind} ({e.Reason}, exit code {e.ExitCode}).");
        controller.AcceleratorKeyPressed += OnAcceleratorKeyPressed;
        controller.MoveFocusRequested += OnMoveFocusRequested;
        controller.GotFocus += (s, e) =>
        {
            bool had = _hasFocus;
            _hasFocus = true;
            if (!had)
            {
                _events.Enqueue(() => GotFocus?.Invoke(this, EventArgs.Empty));
            }
        };
        controller.LostFocus += (s, e) => _hasFocus = false;

        ApplyPlacement();

        // The document scripts must be registered before the first navigation runs.
        List<Task> scripts = [];
        foreach (string script in _scripts)
        {
            Task<string> id = core.AddScriptToExecuteOnDocumentCreatedAsync(script);
            _scriptIds.Add((script, id));
            scripts.Add(id);
        }

        Task.WhenAll(scripts).ContinueWith(
            t =>
            {
                if (Environment.CurrentManagedThreadId == _uiThread)
                {
                    Guard(OnScriptsAdded);
                }
                else
                {
                    _events.Enqueue(OnScriptsAdded);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void OnScriptsAdded()
    {
        if (_disposed || _core is not { } core)
        {
            return;
        }

        _ready = true;
        Action<CoreWebView2>[] pending = [.. _pending];
        _pending.Clear();
        foreach (Action<CoreWebView2> action in pending)
        {
            action(core);
        }

        if (_pendingFocus is { } reason)
        {
            _pendingFocus = null;
            Focus(reason);
        }

        if (_pendingDevTools)
        {
            _pendingDevTools = false;
            core.OpenDevToolsWindow();
        }
    }

    private void Fail(string operation, AggregateException? exception)
    {
        string message = $"{operation} failed: {exception?.InnerException?.Message ?? exception?.Message ?? "unknown error"}";
        WebView2Host.LastError = message;
        WebView2Host.ReportError(message);
    }

    /// <summary>Runs <paramref name="action"/> on the engine now, or once it is ready.</summary>
    private void RunOrQueue(Action<CoreWebView2> action)
    {
        if (_disposed)
        {
            return;
        }

        if (_ready && _core is { } core)
        {
            action(core);
        }
        else
        {
            _pending.Add(action);
        }
    }

    // -----------------------------------------------------------------------------------------------------------
    // The child window
    // -----------------------------------------------------------------------------------------------------------

    private static void RegisterWindowClass()
    {
        if (s_classRegistered)
        {
            return;
        }

        fixed (char* className = WindowClass)
        {
            User32.WNDCLASSEXW wc = new()
            {
                cbSize = (uint)sizeof(User32.WNDCLASSEXW),
                lpfnWndProc = (nint)(delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint>)&WindowProc,
                hInstance = Kernel32.GetModuleHandle(0),
                lpszClassName = (nint)className,
            };

            // The class name is copied by RegisterClassEx. 0 with ERROR_CLASS_ALREADY_EXISTS (1410) is fine too.
            if (User32.RegisterClassEx(&wc) == 0 && Marshal.GetLastPInvokeError() != 1410)
            {
                throw new InvalidOperationException($"RegisterClassEx failed ({Marshal.GetLastPInvokeError()}).");
            }
        }

        s_classRegistered = true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint WindowProc(nint hwnd, uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case WM_RUN_EVENTS:
                if (s_views.TryGetValue(hwnd, out WebView2WebView? view))
                {
                    if (view._events.Drain())
                    {
                        view._wakeup();
                    }
                }

                return 0;
            case User32.WM_ERASEBKGND:
                return 1;
            default:
                return User32.DefWindowProc(hwnd, message, wParam, lParam);
        }
    }

    /// <summary>Tells the controllers when their host window moves (popups, IME and accessibility positions).</summary>
    private static void HookParentMoves()
    {
        if (s_locationHook != 0)
        {
            return;
        }

        uint processId = (uint)Environment.ProcessId;
        s_locationHook = User32.SetWinEventHook(
            User32.EVENT_OBJECT_LOCATIONCHANGE,
            User32.EVENT_OBJECT_LOCATIONCHANGE,
            0,
            (nint)(delegate* unmanaged[Stdcall]<nint, uint, nint, int, int, uint, uint, void>)&OnLocationChanged,
            processId,
            Kernel32.GetCurrentThreadId(),
            User32.WINEVENT_OUTOFCONTEXT);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnLocationChanged(nint hook, uint eventType, nint hwnd, int objectId, int childId, uint thread, uint time)
    {
        if (objectId != User32.OBJID_WINDOW || hwnd == 0)
        {
            return;
        }

        foreach (WebView2WebView view in s_views.Values)
        {
            if (view._parent == hwnd && view._controller is { } controller)
            {
                Guard(controller.NotifyParentWindowPositionChanged);
            }
        }
    }

    // -----------------------------------------------------------------------------------------------------------
    // Placement
    // -----------------------------------------------------------------------------------------------------------

    public void SetBounds(Rectangle bounds)
    {
        _bounds = bounds;
        ApplyPlacement();
    }

    public void SetClip(Rectangle[]? visibleRegion)
    {
        _clip = visibleRegion;
        ApplyPlacement();
    }

    public void SetVisible(bool visible)
    {
        _visible = visible;
        ApplyPlacement();
    }

    private static uint s_surfaceOffsetMessage;

    /// <summary>
    ///  Where the client area of <paramref name="parent"/> starts in the host window's units: the answer of a Win32
    ///  backend window to the registered message "WinFormsNT.SurfaceOffset" (MAKELPARAM(left, top) of the invisible
    ///  margin left out of the window); 0 for other windows (SDL), whose client area is the whole host window.
    /// </summary>
    private static Point ClientOffset(nint parent)
    {
        if (s_surfaceOffsetMessage == 0)
        {
            fixed (char* name = "WinFormsNT.SurfaceOffset")
            {
                s_surfaceOffsetMessage = User32.RegisterWindowMessage(name);
            }
        }

        nint offset = s_surfaceOffsetMessage == 0 ? 0 : User32.SendMessage(parent, s_surfaceOffsetMessage, 0, 0);
        return new Point((short)((long)offset & 0xFFFF), (short)(((long)offset >> 16) & 0xFFFF));
    }

    /// <summary>
    ///  Places the child window and the controller: the logical bounds and region converted to pixels of the host
    ///  window with its current scale (WinForms-NT gives them again when the scale changes: WM_DPICHANGED, the window
    ///  moved to a monitor of another DPI), and the page rasterized at that scale.
    /// </summary>
    private void ApplyPlacement()
    {
        if (_disposed)
        {
            return;
        }

        float scale = _host.Scale;
        WebViewClipLayout layout = WebViewClipLayout.Compute(_bounds, _clip, scale);
        bool show = _visible && !layout.IsEmpty;
        if (!layout.IsEmpty)
        {
            // The container is in the host window's units, from its surface's origin; the client area of a Win32 backend
            // window starts after the invisible margin of the form's frame (left and top), which it gives.
            Rectangle c = layout.Container;
            Point offset = ClientOffset(_parent);
            User32.SetWindowPos(_child, 0, c.X - offset.X, c.Y - offset.Y, c.Width, c.Height, User32.SWP_NOZORDER | User32.SWP_NOACTIVATE | User32.SWP_NOOWNERZORDER);
            ApplyMask(layout.Mask);
        }

        if (_controller is { } controller)
        {
            // The page at the scale of the window (the scale WinForms-NT draws the controls at), set with the bounds so
            // that a DPI change resizes and rescales the page at the same time. WebView2's own monitor tracking is off
            // (OnControllerCreated): it would change the scale at a moment of its own, and under the SDL backend the
            // window scale can differ from the monitor's (WINFORMS_NT_SCALE).
            if (_rasterizationScaleSupported && scale > 0 && scale != _appliedScale)
            {
                _appliedScale = scale;
                controller.RasterizationScale = scale;
            }

            controller.Bounds = layout.Content;
            controller.IsVisible = show;
        }

        User32.ShowWindow(_child, show ? User32.SW_SHOWNOACTIVATE : User32.SW_HIDE);
        _controller?.NotifyParentWindowPositionChanged();
    }

    private void ApplyMask(Rectangle[]? mask)
    {
        if (mask is null && _appliedMask is null)
        {
            return;
        }

        if (mask is not null && _appliedMask is not null && mask.AsSpan().SequenceEqual(_appliedMask))
        {
            return;
        }

        _appliedMask = mask;
        nint region = CreateRegion(mask);

        // The system owns the region after a successful SetWindowRgn.
        if (User32.SetWindowRgn(_child, region, 1) == 0 && region != 0)
        {
            Gdi32.DeleteObject(region);
        }
    }

    /// <summary>A GDI region of <paramref name="rects"/> (window coordinates), or 0 (no region) for <see langword="null"/>.</summary>
    private static nint CreateRegion(Rectangle[]? rects)
    {
        if (rects is null)
        {
            return 0;
        }

        nint region = Gdi32.CreateRectRgn(0, 0, 0, 0);
        foreach (Rectangle r in rects)
        {
            nint part = Gdi32.CreateRectRgn(r.Left, r.Top, r.Right, r.Bottom);
            Gdi32.CombineRgn(region, region, part, Gdi32.RGN_OR);
            Gdi32.DeleteObject(part);
        }

        return region;
    }

    // -----------------------------------------------------------------------------------------------------------
    // Focus
    // -----------------------------------------------------------------------------------------------------------

    public void Focus(WebViewFocusReason reason)
    {
        if (_controller is not { } controller || !_ready)
        {
            _pendingFocus = reason;
            return;
        }

        controller.MoveFocus(reason switch
        {
            WebViewFocusReason.Next => CoreWebView2MoveFocusReason.Next,
            WebViewFocusReason.Previous => CoreWebView2MoveFocusReason.Previous,
            _ => CoreWebView2MoveFocusReason.Programmatic,
        });
        _hasFocus = true;
    }

    public bool HasFocus => _hasFocus;

    public void ReleaseFocus()
    {
        _pendingFocus = null;
        if (_hasFocus)
        {
            _hasFocus = false;
            User32.SetFocus(_parent);
        }
    }

    private void OnMoveFocusRequested(object? sender, CoreWebView2MoveFocusRequestedEventArgs e)
    {
        if (e.Reason is not (CoreWebView2MoveFocusReason.Next or CoreWebView2MoveFocusReason.Previous))
        {
            return;
        }

        // Tab past the last element (Shift+Tab past the first): the next control of the form.
        e.Handled = true;
        bool forward = e.Reason == CoreWebView2MoveFocusReason.Next;
        _events.Enqueue(() => FocusLeaving?.Invoke(this, new WebViewFocusLeavingEventArgs(forward)));
    }

    private void OnAcceleratorKeyPressed(object? sender, CoreWebView2AcceleratorKeyPressedEventArgs e)
    {
        if (e.KeyEventKind is not (CoreWebView2KeyEventKind.KeyDown or CoreWebView2KeyEventKind.SystemKeyDown))
        {
            return;
        }

        bool control = User32.GetKeyState(User32.VK_CONTROL) < 0;
        bool alt = e.KeyEventKind == CoreWebView2KeyEventKind.SystemKeyDown || User32.GetKeyState(User32.VK_MENU) < 0;
        bool shift = User32.GetKeyState(User32.VK_SHIFT) < 0;
        Keys key = MapAccelerator(e.VirtualKey, control, alt, shift);
        if (key == Keys.None)
        {
            return;
        }

        // No deferral for this event: raised now (a handler that runs a modal loop delays the other WebView2 events).
        WebViewAcceleratorKeyEventArgs args = new(key);
        Guard(() => AcceleratorKeyPressed?.Invoke(this, args));
        if (args.Handled)
        {
            e.Handled = true;
        }
    }

    /// <summary>
    ///  The key data of a WebView2 accelerator (a virtual key, which is a <see cref="Keys"/> value), or
    ///  <see cref="Keys.None"/> when it is not a shortcut the host should see first: keys with Control or Alt, and the
    ///  function keys.
    /// </summary>
    internal static Keys MapAccelerator(uint virtualKey, bool control, bool alt, bool shift)
    {
        Keys key = (Keys)(virtualKey & 0xFFFF);
        if (key is Keys.ShiftKey or Keys.ControlKey or Keys.Menu or Keys.LShiftKey or Keys.RShiftKey or Keys.LControlKey
            or Keys.RControlKey or Keys.LMenu or Keys.RMenu or Keys.None)
        {
            return Keys.None;
        }

        bool function = key is >= Keys.F1 and <= Keys.F24;
        if (!control && !alt && !function)
        {
            return Keys.None;
        }

        if (shift)
        {
            key |= Keys.Shift;
        }

        if (control)
        {
            key |= Keys.Control;
        }

        if (alt)
        {
            key |= Keys.Alt;
        }

        return key;
    }

    // -----------------------------------------------------------------------------------------------------------
    // Navigation
    // -----------------------------------------------------------------------------------------------------------

    public void Navigate(Uri uri, byte[]? postData = null, string? headers = null)
    {
        string address = uri.IsFile ? uri.AbsoluteUri : uri.ToString();
        RunOrQueue(core =>
        {
            if ((postData is null || postData.Length == 0) && string.IsNullOrEmpty(headers))
            {
                core.Navigate(address);
                return;
            }

            CoreWebView2WebResourceRequest request = _environment!.CreateWebResourceRequest(
                address,
                postData is { Length: > 0 } ? "POST" : "GET",
                postData is { Length: > 0 } ? new MemoryStream(postData) : null,
                NormalizeHeaders(headers));
            core.NavigateWithWebResourceRequest(request);
        });
    }

    /// <summary>Windows Forms headers ("Name: value" lines separated by CR LF or LF) as WebView2 expects them (CR LF).</summary>
    internal static string NormalizeHeaders(string? headers)
    {
        if (string.IsNullOrEmpty(headers))
        {
            return string.Empty;
        }

        string[] lines = headers.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join("\r\n", lines);
    }

    public void NavigateToString(string html)
        => RunOrQueue(core =>
        {
            _pendingStringDocument = true;
            core.NavigateToString(html);
        });

    public bool CanGoBack => _ready && _core is { } core && core.CanGoBack;

    public bool CanGoForward => _ready && _core is { } core && core.CanGoForward;

    public void GoBack() => RunOrQueue(core => core.GoBack());

    public void GoForward() => RunOrQueue(core => core.GoForward());

    public void Reload() => RunOrQueue(core => core.Reload());

    public void Stop() => RunOrQueue(core => core.Stop());

    public Uri? Source
    {
        get
        {
            if (_stringDocument)
            {
                return new Uri("about:blank");
            }

            string? source = _ready ? _core?.Source : null;
            return string.IsNullOrEmpty(source) ? null : Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) ? uri : null;
        }
    }

    public string DocumentTitle => (_ready ? _core?.DocumentTitle : null) ?? string.Empty;

    public bool IsLoading => _loading || (!_ready && _pending.Count > 0);

    private static Uri? ToUri(string? text)
        => string.IsNullOrEmpty(text) ? null : Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) ? uri : null;

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        // A NavigateToString document is reported as about:blank (WebView2 shows a data: URI), as Windows Forms does.
        bool stringDocument = _pendingStringDocument && !e.IsRedirected;
        _pendingStringDocument = false;
        Uri? uri = stringDocument ? new Uri("about:blank") : ToUri(e.Uri);

        // No deferral for this event: raised now, after the events queued before it.
        _events.Drain();
        WebViewNavigationStartingEventArgs args = new(uri, e.IsUserInitiated, e.IsRedirected);
        Guard(() => NavigationStarting?.Invoke(this, args));
        if (args.Cancel)
        {
            e.Cancel = true;
            _canceledNavigations.Add(e.NavigationId);
            return;
        }

        _stringDocument = stringDocument;
        _loading = true;
        _events.Enqueue(() => ProgressChanged?.Invoke(this, new WebViewProgressChangedEventArgs(10, 100)));
    }

    private void OnContentLoading(object? sender, CoreWebView2ContentLoadingEventArgs e)
    {
        _events.Enqueue(() =>
        {
            NavigationCommitted?.Invoke(this, new WebViewNavigationEventArgs(Source));
            ProgressChanged?.Invoke(this, new WebViewProgressChangedEventArgs(50, 100));
            CheckHistory();
        });
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_canceledNavigations.Remove(e.NavigationId))
        {
            // Canceled by NavigationStarting: no document, no event (as Windows Forms).
            return;
        }

        bool success = e.IsSuccess;
        int status = e.HttpStatusCode;
        string? error = success ? null : e.WebErrorStatus.ToString();
        _events.Enqueue(() =>
        {
            _loading = false;
            CheckHistory();
            ProgressChanged?.Invoke(this, new WebViewProgressChangedEventArgs(100, 100));
            NavigationCompleted?.Invoke(this, new WebViewNavigationCompletedEventArgs(Source, success, status, error));
        });
    }

    private void CheckHistory()
    {
        bool back = CanGoBack;
        bool forward = CanGoForward;
        if (back != _canGoBack || forward != _canGoForward)
        {
            _canGoBack = back;
            _canGoForward = forward;
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        CoreWebView2Deferral deferral = e.GetDeferral();
        Uri? uri = ToUri(e.Uri);
        bool user = e.IsUserInitiated;
        _events.Enqueue(() =>
        {
            try
            {
                WebViewNewWindowRequestedEventArgs args = new(uri, user);
                NewWindowRequested?.Invoke(this, args);

                // No separate browser windows: not canceled, the page opens in this view.
                e.Handled = true;
                if (!args.Cancel && uri is not null)
                {
                    _core?.Navigate(uri.AbsoluteUri);
                }
            }
            finally
            {
                deferral.Complete();
            }
        });
    }

    private void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        if (PermissionRequested is null)
        {
            // Edge asks the user.
            return;
        }

        CoreWebView2Deferral deferral = e.GetDeferral();
        WebViewPermissionRequestedEventArgs? args = null;
        args = new([(WebViewPermissionKind)(int)e.PermissionKind], ToUri(e.Uri), e.IsUserInitiated, (allow, remember) =>
        {
            _permissions.Remove(args!);
            if (allow is { } answer)
            {
                e.State = answer ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
                if (!remember)
                {
                    e.SavesInProfile = false;
                }
            }

            deferral.Complete();
        });
        _permissions.Add(args);
        _events.Enqueue(() =>
        {
            if (PermissionRequested is { } handler)
            {
                handler(this, args);
            }
            else
            {
                args.Decide(null);
            }
        });
    }

    private void OnContextMenuRequested(object? sender, CoreWebView2ContextMenuRequestedEventArgs e)
    {
        CoreWebView2Deferral deferral = e.GetDeferral();
        Point location = e.Location;
        _events.Enqueue(() =>
        {
            try
            {
                WebViewContextMenuRequestedEventArgs args = new(location);
                ContextMenuRequested?.Invoke(this, args);
                e.Handled = args.Cancel;
            }
            finally
            {
                deferral.Complete();
            }
        });
    }

    private void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        CoreWebView2Deferral deferral = e.GetDeferral();
        Uri? uri = ToUri(e.DownloadOperation?.Uri);
        _events.Enqueue(() =>
        {
            try
            {
                WebViewNavigationStartingEventArgs args = new(uri);
                DownloadStarting?.Invoke(this, args);
                e.Cancel = args.Cancel;
            }
            finally
            {
                deferral.Complete();
            }
        });
    }

    // -----------------------------------------------------------------------------------------------------------
    // Script
    // -----------------------------------------------------------------------------------------------------------

    public Task<string> ExecuteScriptAsync(string script)
    {
        TaskCompletionSource<string> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_disposed)
        {
            completion.SetException(new ObjectDisposedException(nameof(WebView2WebView)));
            return completion.Task;
        }

        RunOrQueue(core => core.ExecuteScriptAsync(script).ContinueWith(
            t =>
            {
                if (t.IsCompletedSuccessfully)
                {
                    completion.TrySetResult(string.IsNullOrEmpty(t.Result) ? "null" : t.Result);
                }
                else if (t.Exception is { } exception)
                {
                    completion.TrySetException(exception.InnerExceptions);
                }
                else
                {
                    completion.TrySetCanceled();
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default));
        return completion.Task;
    }

    public void AddScriptToExecuteOnDocumentCreated(string script)
    {
        _scripts.Add(script);
        if (_ready && _core is { } core)
        {
            _scriptIds.Add((script, core.AddScriptToExecuteOnDocumentCreatedAsync(script)));
        }
    }

    public bool RemoveScriptToExecuteOnDocumentCreated(string script)
    {
        _scripts.Remove(script);
        int index = _scriptIds.FindIndex(s => s.Script == script);
        if (index >= 0)
        {
            Task<string> id = _scriptIds[index].Id;
            _scriptIds.RemoveAt(index);
            Then(id, t =>
            {
                if (t.IsCompletedSuccessfully && !_disposed && _core is { } core)
                {
                    core.RemoveScriptToExecuteOnDocumentCreated(t.Result);
                }
            });
        }

        return true;
    }

    public void PostWebMessage(string message) => _ = ExecuteScriptAsync(WebViewHostScripts.ReceiveMessageScript(message));

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string message;
        try
        {
            message = e.TryGetWebMessageAsString();
        }
        catch (ArgumentException)
        {
            return; // not a string (the bridge only posts strings)
        }

        if (WebViewHostScripts.TryParseHostMessage(message, out WebViewHostMessage host))
        {
            if (host.Kind == WebViewHostMessageKind.FocusLeaving)
            {
                _events.Enqueue(() => FocusLeaving?.Invoke(this, new WebViewFocusLeavingEventArgs(host.Forward)));
            }

            return;
        }

        _events.Enqueue(() => WebMessageReceived?.Invoke(this, new WebMessageReceivedEventArgs(message)));
    }

    /// <summary>A <c>window.__wfntSendSync</c> call: the page waits for the reply (called by <see cref="WebView2ScriptChannel"/>).</summary>
    internal string OnSyncMessage(string message)
    {
        if (_disposed || message == PingMessage)
        {
            return "{}";
        }

        if (WebViewHostScripts.TryParseHostMessage(message, out _))
        {
            return string.Empty;
        }

        string reply = "{}";
        Guard(() =>
        {
            WebMessageReceivedEventArgs args = new(message, isSynchronous: true);
            WebMessageReceived?.Invoke(this, args);
            reply = args.Reply ?? "{}";
        });

        return reply;
    }

    // -----------------------------------------------------------------------------------------------------------
    // Capture and settings
    // -----------------------------------------------------------------------------------------------------------

    public Task<Bitmap?> CaptureAsync()
    {
        TaskCompletionSource<Bitmap?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_disposed || !_ready || _core is not { } core)
        {
            completion.SetResult(null);
            return completion.Task;
        }

        MemoryStream stream = new();
        core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream).ContinueWith(
            t =>
            {
                try
                {
                    if (!t.IsCompletedSuccessfully || stream.Length == 0)
                    {
                        completion.TrySetResult(null);
                        return;
                    }

                    stream.Position = 0;
                    using Bitmap decoded = new(stream);
                    completion.TrySetResult(new Bitmap(decoded));
                }
                catch (Exception ex)
                {
                    WebView2Host.ReportException(ex);
                    completion.TrySetResult(null);
                }
                finally
                {
                    stream.Dispose();
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        return completion.Task;
    }

    public double ZoomFactor
    {
        get => _controller?.ZoomFactor ?? _zoomFactor;
        set
        {
            _zoomFactor = value;
            if (_controller is { } controller)
            {
                controller.ZoomFactor = value;
            }
        }
    }

    public string? UserAgent
    {
        get => _ready && _core is { } core ? core.Settings.UserAgent : _userAgent;
        set
        {
            _userAgent = value;
            if (_core is { } core)
            {
                core.Settings.UserAgent = string.IsNullOrEmpty(value) ? _defaultUserAgent ?? string.Empty : value;
            }
        }
    }

    // WebView2 shows no script error dialogs; the bridge reports uncaught errors as messages.
    public bool ScriptErrorsSuppressed { get; set; }

    public bool DevToolsEnabled
    {
        get => _devToolsEnabled;
        set
        {
            // Kept until the controller exists (OnControllerCreated applies it), then given to WebView2 at once.
            _devToolsEnabled = value;
            if (_core is { } core)
            {
                core.Settings.AreDevToolsEnabled = value;
            }
        }
    }

    public void OpenDevTools()
    {
        if (_disposed)
        {
            return;
        }

        if (_ready && _core is { } core)
        {
            core.OpenDevToolsWindow();
            return;
        }

        // Asked right after the initialization of the WebView2 control, before WebView2 created its controller: opened
        // once the engine is ready (OnScriptsAdded). Not queued with the navigations, which IsLoading counts.
        _pendingDevTools = true;
    }

    // -----------------------------------------------------------------------------------------------------------
    // Events
    // -----------------------------------------------------------------------------------------------------------

    public event EventHandler<WebViewNavigationStartingEventArgs>? NavigationStarting;

    public event EventHandler<WebViewNavigationEventArgs>? NavigationCommitted;

    public event EventHandler<WebViewNavigationCompletedEventArgs>? NavigationCompleted;

    public event EventHandler? SourceChanged;

    public event EventHandler? DocumentTitleChanged;

    public event EventHandler? HistoryChanged;

    public event EventHandler<WebViewNewWindowRequestedEventArgs>? NewWindowRequested;

    public event EventHandler<WebViewProgressChangedEventArgs>? ProgressChanged;

    public event EventHandler<WebViewStatusTextChangedEventArgs>? StatusTextChanged;

    public event EventHandler<WebMessageReceivedEventArgs>? WebMessageReceived;

    public event EventHandler? GotFocus;

    public event EventHandler<WebViewFocusLeavingEventArgs>? FocusLeaving;

    public event EventHandler<WebViewContextMenuRequestedEventArgs>? ContextMenuRequested;

    public event EventHandler<WebViewAcceleratorKeyEventArgs>? AcceleratorKeyPressed;

    public event EventHandler<WebViewNavigationStartingEventArgs>? DownloadStarting;

    public event EventHandler<WebViewPermissionRequestedEventArgs>? PermissionRequested;

    // Uncaught errors are reported by the WinForms-NT bridge script (window 'error' listener).
    public event EventHandler<WebViewScriptErrorEventArgs>? ScriptError
    {
        add { }
        remove { }
    }

    private static void Guard(Action action)
    {
        // Exceptions must not unwind through native frames.
        try
        {
            action();
        }
        catch (Exception ex)
        {
            WebView2Host.ReportException(ex);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _events.Clear();
        _pending.Clear();
        foreach (WebViewPermissionRequestedEventArgs permission in _permissions.ToArray())
        {
            // Not remembered: nobody answered.
            Guard(() => permission.Decide(false, remember: false));
        }

        if (_hasFocus)
        {
            User32.SetFocus(_parent);
        }

        try
        {
            _controller?.Close();
        }
        catch (Exception ex)
        {
            WebView2Host.ReportException(ex);
        }

        _controller = null;
        _core = null;
        s_views.Remove(_child);
        User32.DestroyWindow(_child);
        _child = 0;
        if (s_views.Count == 0 && s_locationHook != 0)
        {
            User32.UnhookWinEvent(s_locationHook);
            s_locationHook = 0;
        }
    }
}

/// <summary>
///  The host object behind <c>window.__wfntSendSync</c> (<c>chrome.webview.hostObjects.sync.wfnt.Send</c>): WebView2
///  calls it through <c>IDispatch</c> on the UI thread while the page waits for the reply. Public and COM-visible
///  because WebView2 needs a dispatch interface; not part of the WinForms-NT API.
/// </summary>
[ComVisible(true)]
[ClassInterface(ClassInterfaceType.AutoDispatch)]
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class WebView2ScriptChannel
{
    private readonly WeakReference<WebView2WebView> _view;

    internal WebView2ScriptChannel(WebView2WebView view) => _view = new WeakReference<WebView2WebView>(view);

    /// <summary>Delivers a synchronous message of the page and returns the host's reply.</summary>
    public string Send(string message) => _view.TryGetTarget(out WebView2WebView? view) ? view.OnSyncMessage(message ?? string.Empty) : "{}";
}
