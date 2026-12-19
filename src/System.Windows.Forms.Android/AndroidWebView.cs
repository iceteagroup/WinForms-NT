// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using ABitmap = Android.Graphics.Bitmap;
using ACanvas = Android.Graphics.Canvas;
using AContext = Android.Content.Context;
using AFrameLayout = Android.Widget.FrameLayout;
using AInputMethodManager = Android.Views.InputMethods.InputMethodManager;
using AView = Android.Views.View;
using AViewGroup = Android.Views.ViewGroup;
using AWebView = Android.Webkit.WebView;
using SdmBitmap = System.Drawing.Bitmap;

namespace System.Windows.Forms.Platform.Android;

/// <summary>
///  <see cref="IPlatformWebView"/> on <c>android.webkit.WebView</c> (the system WebView, Chromium): a native view added
///  above the <see cref="WinFormsView"/> in the activity's layout, inside a clipping container placed on the visible part
///  of the control. See docs/WEBBROWSER.md (Android).
/// </summary>
/// <remarks>
///  <para>
///  <b>Threads.</b> WinForms-NT calls the view on its UI thread; the Android views live on the main thread. Every call is
///  posted to the main thread (in order, through the main looper), every engine callback is posted back to the UI thread
///  (<see cref="AndroidPlatform.Post"/>), and the state the interface reads synchronously (<see cref="Source"/>,
///  <see cref="CanGoBack"/>, the title...) is a copy kept on the UI thread. Two engine callbacks need an answer before
///  they return: <c>shouldOverrideUrlLoading</c> (<see cref="NavigationStarting"/>, cancelable) blocks the main thread
///  while the UI thread raises the event (at most <see cref="DecisionTimeoutMs"/>), and <c>window.__wfntSendSync</c>
///  (synchronous <c>window.external</c> calls) runs on the WebView's JavaBridge thread, which waits for the UI thread.
///  </para>
///  <para>
///  <b>Document scripts.</b> With androidx.webkit in the application and a WebView that supports it
///  (<c>WebViewFeature.DOCUMENT_START_SCRIPT</c>, WebView 89+), the scripts are added with
///  <c>WebViewCompat.addDocumentStartJavaScript</c> (found by reflection: the backend does not depend on the library).
///  Otherwise they are injected with <c>evaluateJavascript</c> when the main frame starts (<c>onPageStarted</c>:
///  the commit of the document on recent WebViews, the start of the navigation on old ones), shows
///  (<c>onPageCommitVisible</c>) and finishes loading a document, once per document
///  (<see cref="WebViewHostScripts.ClaimDocumentScript"/>; <see cref="NavigationCompleted"/> is raised after them), and
///  written into the HTML of <see cref="NavigateToString"/>, where they run before the page's scripts. Injected
///  scripts may run after the page's own scripts.
///  </para>
/// </remarks>
internal sealed class AndroidWebView : IPlatformWebView
{
    /// <summary>The longest the main thread waits for the UI thread to answer <see cref="NavigationStarting"/>.</summary>
    internal const int DecisionTimeoutMs = 3000;

    /// <summary>The longest a synchronous <c>window.external</c> call waits for the UI thread.</summary>
    internal const int SyncMessageTimeoutMs = 30000;

    private const string BridgeName = WebViewHostScripts.AndroidBridgeName;

    /// <summary>
    ///  New windows reported by the page: <c>target=_blank</c> links (unless a page handler prevented the click) and
    ///  <c>window.open</c>. WebView's <c>onCreateWindow</c> gives no address, and its new WebView does not navigate unless
    ///  it is shown, so the page tells the host.
    /// </summary>
    internal const string NewWindowScript = """
        (function () {
          if (window.__wfntNewWindowHook) { return; }
          window.__wfntNewWindowHook = true;
          function report(url, user) {
            window.__wfntAndroid.postMessage(JSON.stringify({ t: '__wfntNewWindow', url: String(url), user: !!user }));
          }
          document.addEventListener('click', function (e) {
            var a = e.target && e.target.closest ? e.target.closest('a[target=_blank]') : null;
            if (!a || !a.href || e.defaultPrevented) { return; }
            e.preventDefault();
            report(a.href, e.isTrusted);
          }, false);
          window.open = function (url) {
            if (url) { report(new URL(url, location.href).href, false); }
            return null;
          };
        })();
        """;

    private const string NewWindowMessage = "{\"t\":\"__wfntNewWindow\"";

    private readonly AndroidPlatform _platform;
    private readonly AndroidWindow _host;
    private readonly HashSet<TaskCompletionSource<string>> _pendingScripts = [];

    // UI thread state.
    private readonly List<(int Id, string Source)> _scripts = [];
    private int _nextScriptId;
    private Rectangle _bounds = new(0, 0, 1, 1);
    private Rectangle[]? _clip = [];
    private bool _visible;
    private (Rectangle Container, Rectangle Content, Rectangle[]? Mask, bool Shown)? _placed;
    private Uri? _source;
    private string _title = string.Empty;
    private bool _canGoBack;
    private bool _canGoForward;
    private string? _backUrl;
    private string? _forwardUrl;
    private bool _loading;
    private bool _hasFocus;
    private double _zoom = 1;
    private string? _userAgent;
    private string _defaultUserAgent = string.Empty;
    private Version _engineVersion = new(0, 0);
    private volatile bool _disposed;

    // Main thread state.
    private AWebView? _webView;
    private ClipContainer? _container;
    private readonly WebViewNavigationTracker _tracker = new();
    private (int Id, string Source)[] _mainScripts = [];
    private readonly Dictionary<int, Java.Lang.Object> _documentStartHandles = [];
    private bool? _documentStartSupported;

    internal AndroidWebView(AndroidPlatform platform, AndroidWindow host)
    {
        _platform = platform;
        _host = host;
        AddScriptToExecuteOnDocumentCreated(WebViewHostScripts.AndroidPrelude);
        AddScriptToExecuteOnDocumentCreated(NewWindowScript);
        Main(CreateNative);
    }

    internal AndroidWindow Host => _host;

    // -----------------------------------------------------------------------------------------------------------
    // Threads
    // -----------------------------------------------------------------------------------------------------------

    /// <summary>Runs <paramref name="action"/> on the main thread with the native view (after the calls posted before it).</summary>
    private void Main(Action action)
    {
        _platform.RunOnMainThread(() =>
        {
            if (_disposed && action != DisposeNative)
            {
                return;
            }

            try
            {
                action();
            }
            catch (Exception ex)
            {
                global::Android.Util.Log.Warn("WinFormsNT", $"WebView: {ex}");
            }
        });
    }

    /// <summary>Raises an event on the UI thread (from a main thread callback).</summary>
    private void Ui(Action action)
    {
        _platform.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                action();
            }
            catch (Exception ex)
            {
                global::Android.Util.Log.Error("WinFormsNT", $"WebView event handler: {ex}");
            }
        });
    }

    /// <summary>Asks the UI thread from another thread and waits for its answer (<paramref name="fallback"/> after <paramref name="timeoutMs"/>).</summary>
    private T AskUi<T>(Func<T> question, T fallback, int timeoutMs)
    {
        if (_disposed)
        {
            return fallback;
        }

        using ManualResetEventSlim done = new(false);
        T answer = fallback;
        bool timedOut = false;
        object sync = new();
        _platform.Post(() =>
        {
            T result = fallback;
            try
            {
                if (!_disposed)
                {
                    result = question();
                }
            }
            catch (Exception ex)
            {
                global::Android.Util.Log.Error("WinFormsNT", $"WebView event handler: {ex}");
            }

            lock (sync)
            {
                if (!timedOut)
                {
                    answer = result;
                    done.Set();
                }
            }
        });

        if (!done.Wait(timeoutMs))
        {
            lock (sync)
            {
                timedOut = !done.IsSet;
            }

            if (timedOut)
            {
                global::Android.Util.Log.Warn("WinFormsNT", "WebView: the UI thread did not answer in time.");
            }
        }

        return answer;
    }

    // -----------------------------------------------------------------------------------------------------------
    // Native view (main thread)
    // -----------------------------------------------------------------------------------------------------------

    private void CreateNative()
    {
        AContext context = _platform.Activity;
        AWebView webView = new(context);
        global::Android.Webkit.WebSettings settings = webView.Settings;
        settings.JavaScriptEnabled = true;
        settings.DomStorageEnabled = true;
        settings.JavaScriptCanOpenWindowsAutomatically = true;
        settings.SetSupportMultipleWindows(true);
        settings.AllowFileAccess = true;
        settings.MediaPlaybackRequiresUserGesture = true;
        settings.BuiltInZoomControls = true;
        settings.DisplayZoomControls = false;

        webView.SetWebViewClient(new Client(this));
        webView.SetWebChromeClient(new ChromeClient(this));
        webView.SetDownloadListener(new DownloadListener(this));
        webView.AddJavascriptInterface(new Bridge(this), BridgeName);
        webView.FocusChange += OnNativeFocusChange;
        webView.KeyPress += OnNativeKey;
        webView.Focusable = true;
        webView.FocusableInTouchMode = true;

        ClipContainer container = new(context);
        container.AddView(webView, new AFrameLayout.LayoutParams(1, 1));
        container.Visibility = global::Android.Views.ViewStates.Gone;
        _platform.AddWebViewContainer(container);

        _webView = webView;
        _container = container;

        string defaultAgent = settings.UserAgentString ?? string.Empty;
        Version version = ParseChromeVersion(defaultAgent);
        Ui(() =>
        {
            _defaultUserAgent = defaultAgent;
            _engineVersion = version;
        });

        ApplyDocumentScripts();
    }

    private void DisposeNative()
    {
        if (_webView is { } webView)
        {
            _webView = null;
            webView.FocusChange -= OnNativeFocusChange;
            webView.KeyPress -= OnNativeKey;
            webView.StopLoading();
            webView.RemoveJavascriptInterface(BridgeName);
            (webView.Parent as AViewGroup)?.RemoveView(webView);
            webView.Destroy();
        }

        if (_container is { } container)
        {
            _container = null;
            _platform.RemoveWebViewContainer(container);
        }
    }

    /// <summary>The Chrome version in a WebView user agent ("... Chrome/66.0.3359.158 Mobile ...").</summary>
    internal static Version ParseChromeVersion(string userAgent)
    {
        int at = userAgent.IndexOf("Chrome/", StringComparison.Ordinal);
        if (at < 0)
        {
            return new Version(0, 0);
        }

        int start = at + 7;
        int end = start;
        while (end < userAgent.Length && (char.IsDigit(userAgent[end]) || userAgent[end] == '.'))
        {
            end++;
        }

        return Version.TryParse(userAgent[start..end], out Version? version) ? version : new Version(0, 0);
    }

    // -----------------------------------------------------------------------------------------------------------
    // Placement
    // -----------------------------------------------------------------------------------------------------------

    public void SetBounds(Rectangle bounds)
    {
        _bounds = bounds;
        UpdatePlacement();
    }

    public void SetClip(Rectangle[]? visibleRegion)
    {
        _clip = visibleRegion;
        UpdatePlacement();
    }

    public void SetVisible(bool visible)
    {
        _visible = visible;
        UpdatePlacement();
    }

    /// <summary>
    ///  UI thread: computes the native placement from the bounds, the visible region and the windows above the host
    ///  window (menus, dropdowns, tooltips are drawn by WinForms-NT in the same view: the web view leaves them out; a form
    ///  or dialog above the host window hides it), and posts it when it changed.
    /// </summary>
    internal void UpdatePlacement()
    {
        if (_disposed)
        {
            return;
        }

        float density = _platform.Density;
        Rectangle hostBounds = _host.Bounds;
        bool shown = _visible && _host.Visible;
        List<Rectangle> covering = [];
        bool above = false;
        foreach (AndroidWindow window in _platform.VisibleWindows)
        {
            if (window == _host)
            {
                above = true;
                continue;
            }

            if (!above)
            {
                continue;
            }

            if (window.IsFullScreen)
            {
                shown = false;
                break;
            }

            // Window coordinates of the host.
            Rectangle r = window.Bounds;
            r.Offset(-hostBounds.X, -hostBounds.Y);
            covering.Add(r);
        }

        Rectangle[]? region = WebViewRegion.Exclude(_bounds, _clip, covering);
        WebViewClipLayout layout = WebViewClipLayout.Compute(_bounds, region, density);
        Rectangle container = layout.Container;
        container.Offset((int)Math.Floor(hostBounds.X * density), (int)Math.Floor(hostBounds.Y * density));
        shown &= !layout.IsEmpty;
        var placement = (container, layout.Content, layout.Mask, shown);
        if (_placed is { } placed && placed.Container == placement.container && placed.Content == placement.Content
            && placed.Shown == shown && SameRects(placed.Mask, placement.Mask))
        {
            return;
        }

        _placed = placement;
        Main(() => ApplyPlacement(placement.container, placement.Content, placement.Mask, shown));
    }

    private static bool SameRects(Rectangle[]? a, Rectangle[]? b)
        => a is null ? b is null : b is not null && a.AsSpan().SequenceEqual(b);

    private void ApplyPlacement(Rectangle container, Rectangle content, Rectangle[]? mask, bool shown)
    {
        if (_container is not { } view || _webView is not { } webView)
        {
            return;
        }

        if (!shown)
        {
            view.Visibility = global::Android.Views.ViewStates.Gone;
            return;
        }

        AView host = _platform.View;
        AFrameLayout.LayoutParams containerParams = new(Math.Max(1, container.Width), Math.Max(1, container.Height))
        {
            LeftMargin = host.Left + container.X,
            TopMargin = host.Top + container.Y,
            Gravity = global::Android.Views.GravityFlags.Left | global::Android.Views.GravityFlags.Top,
        };
        view.LayoutParameters = containerParams;
        webView.LayoutParameters = new AFrameLayout.LayoutParams(content.Width, content.Height)
        {
            LeftMargin = content.X,
            TopMargin = content.Y,
            Gravity = global::Android.Views.GravityFlags.Left | global::Android.Views.GravityFlags.Top,
        };
        view.SetMask(mask);
        view.Visibility = global::Android.Views.ViewStates.Visible;
    }

    public void Focus(WebViewFocusReason reason)
    {
        Main(() =>
        {
            _webView?.RequestFocus();
            if (WebViewHostScripts.FocusEdgeScript(reason) is { } script)
            {
                _webView?.EvaluateJavascript(script, null);
            }
        });
    }

    public bool HasFocus => _hasFocus;

    public void ReleaseFocus()
    {
        Main(() =>
        {
            if (_webView is not { HasFocus: true } webView)
            {
                return;
            }

            // The keyboard focus (and the soft keyboard's input connection) goes back to the WinForms-NT view.
            if (webView.Context?.GetSystemService(AContext.InputMethodService) is AInputMethodManager imm)
            {
                imm.HideSoftInputFromWindow(webView.WindowToken, global::Android.Views.InputMethods.HideSoftInputFlags.None);
            }

            _platform.View.RequestFocus();
        });
    }

    private void OnNativeFocusChange(object? sender, AView.FocusChangeEventArgs e)
    {
        bool focused = e.HasFocus;
        Ui(() =>
        {
            bool had = _hasFocus;
            _hasFocus = focused;
            if (focused && !had)
            {
                GotFocus?.Invoke(this, EventArgs.Empty);
            }
        });
    }

    /// <summary>Main thread: shortcuts of a hardware keyboard (Ctrl/Alt combinations, F keys) go to the form first.</summary>
    private void OnNativeKey(object? sender, AView.KeyEventArgs e)
    {
        e.Handled = false;
        if (e.Event is not { Action: global::Android.Views.KeyEventActions.Down } key)
        {
            return;
        }

        Keys code = AndroidPlatform.MapKey(key.KeyCode);
        bool command = key.IsCtrlPressed || key.IsAltPressed || code is >= Keys.F1 and <= Keys.F24;
        if (code == Keys.None || !command)
        {
            return;
        }

        if (key.IsShiftPressed)
        {
            code |= Keys.Shift;
        }

        if (key.IsCtrlPressed)
        {
            code |= Keys.Control;
        }

        if (key.IsAltPressed)
        {
            code |= Keys.Alt;
        }

        e.Handled = AskUi(() =>
        {
            WebViewAcceleratorKeyEventArgs args = new(code);
            AcceleratorKeyPressed?.Invoke(this, args);
            return args.Handled;
        }, false, 500);
    }

    // -----------------------------------------------------------------------------------------------------------
    // Navigation
    // -----------------------------------------------------------------------------------------------------------

    public void Navigate(Uri uri, byte[]? postData = null, string? headers = null)
    {
        // loadUrl does not call shouldOverrideUrlLoading: the event is raised here.
        if (RaiseNavigationStarting(uri, userInitiated: false))
        {
            return;
        }

        string url = uri.IsFile ? uri.AbsoluteUri : uri.ToString();
        Dictionary<string, string> extra = [];
        foreach ((string name, string value) in WebViewHttp.ParseHeaders(headers))
        {
            extra[name] = value;
        }

        _loading = true;
        Main(() =>
        {
            _tracker.Starting();
            if (postData is { Length: > 0 })
            {
                // postUrl sends application/x-www-form-urlencoded and no extra headers (android.webkit has no request API).
                _webView?.PostUrl(url, postData);
            }
            else if (extra.Count > 0)
            {
                _webView?.LoadUrl(url, extra);
            }
            else
            {
                _webView?.LoadUrl(url);
            }
        });
    }

    public void NavigateToString(string html)
    {
        if (RaiseNavigationStarting(new Uri("about:blank"), userInitiated: false))
        {
            return;
        }

        _loading = true;
        Main(() =>
        {
            _tracker.Starting(stringDocument: true);
            string document = html;
            if (_documentStartSupported != true)
            {
                // The document scripts run before the page's own scripts: they are part of the document.
                List<string> scripts = new(_mainScripts.Length);
                foreach ((int _, string source) in _mainScripts)
                {
                    scripts.Add(source);
                }

                document = WebViewHostScripts.InjectIntoHtml(html, scripts);
            }

            // A null base URL gives the document the address about:blank (and an opaque origin), as on the other engines.
            _webView?.LoadDataWithBaseURL(null, document, "text/html", "utf-8", null);
        });
    }

    /// <summary>Raises <see cref="NavigationStarting"/> on the UI thread; returns whether it was canceled.</summary>
    private bool RaiseNavigationStarting(Uri? uri, bool userInitiated)
    {
        WebViewNavigationStartingEventArgs e = new(uri, userInitiated);
        NavigationStarting?.Invoke(this, e);
        return e.Cancel;
    }

    public bool CanGoBack => _canGoBack;

    public bool CanGoForward => _canGoForward;

    public void GoBack()
    {
        if (!_canGoBack || RaiseNavigationStarting(HistoryUri(_backUrl), userInitiated: false))
        {
            return;
        }

        Main(() =>
        {
            _tracker.Starting();
            _webView?.GoBack();
        });
    }

    public void GoForward()
    {
        if (!_canGoForward || RaiseNavigationStarting(HistoryUri(_forwardUrl), userInitiated: false))
        {
            return;
        }

        Main(() =>
        {
            _tracker.Starting();
            _webView?.GoForward();
        });
    }

    public void Reload()
    {
        if (RaiseNavigationStarting(_source, userInitiated: false))
        {
            return;
        }

        Main(() =>
        {
            _tracker.Starting(stringDocument: _source?.AbsoluteUri == "about:blank");
            _webView?.Reload();
        });
    }

    public void Stop()
    {
        Main(() =>
        {
            if (_tracker.IsLoading)
            {
                _tracker.Failed(WebViewErrorKind.OperationCanceled, "Navigation stopped");
            }

            _webView?.StopLoading();
        });
    }

    public Uri? Source => _source;

    public string DocumentTitle => _title;

    public bool IsLoading => _loading;

    public Version EngineVersion => _engineVersion;

    private static Uri? ToUri(string? url)
        => string.IsNullOrEmpty(url) ? null : Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ? uri : null;

    /// <summary>The address of a history item: <c>about:blank</c> for the documents of <see cref="NavigateToString"/> (data: URLs).</summary>
    private static Uri? HistoryUri(string? url)
        => url is not null && url.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? new Uri("about:blank") : ToUri(url);

    // -----------------------------------------------------------------------------------------------------------
    // Script
    // -----------------------------------------------------------------------------------------------------------

    public Task<string> ExecuteScriptAsync(string script)
    {
        TaskCompletionSource<string> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_disposed)
        {
            completion.SetException(new ObjectDisposedException(nameof(AndroidWebView)));
            return completion.Task;
        }

        lock (_pendingScripts)
        {
            _pendingScripts.Add(completion);
        }

        Main(() =>
        {
            if (_webView is not { } webView)
            {
                Complete(completion, "null");
                return;
            }

            webView.EvaluateJavascript(script, new ValueCallback(value => Complete(completion, value ?? "null")));
        });

        return completion.Task;
    }

    private void Complete(TaskCompletionSource<string> completion, string result)
    {
        lock (_pendingScripts)
        {
            _pendingScripts.Remove(completion);
        }

        Ui(() => completion.TrySetResult(result));
    }

    public void AddScriptToExecuteOnDocumentCreated(string script)
    {
        _scripts.Add((_nextScriptId++, script));
        PublishScripts();
    }

    public bool RemoveScriptToExecuteOnDocumentCreated(string script)
    {
        int index = _scripts.FindIndex(s => s.Source == script);
        if (index >= 0)
        {
            _scripts.RemoveAt(index);
            PublishScripts();
        }

        return true;
    }

    private void PublishScripts()
    {
        (int, string)[] scripts = [.. _scripts];
        Main(() =>
        {
            _mainScripts = scripts;
            ApplyDocumentScripts();
        });
    }

    /// <summary>
    ///  Main thread: registers the document scripts with <c>WebViewCompat.addDocumentStartJavaScript</c> when the
    ///  application ships androidx.webkit and the WebView supports it (the next documents get them before their own
    ///  scripts); otherwise they are injected by <see cref="InjectDocumentScripts"/>.
    /// </summary>
    private void ApplyDocumentScripts()
    {
        if (_webView is not { } webView)
        {
            return;
        }

        _documentStartSupported ??= DocumentStart.IsSupported();
        if (_documentStartSupported != true)
        {
            return;
        }

        HashSet<int> wanted = [];
        foreach ((int id, string source) in _mainScripts)
        {
            wanted.Add(id);
            if (!_documentStartHandles.ContainsKey(id) && DocumentStart.Add(webView, source) is { } handle)
            {
                _documentStartHandles[id] = handle;
            }
        }

        foreach (int id in new List<int>(_documentStartHandles.Keys))
        {
            if (!wanted.Contains(id))
            {
                DocumentStart.Remove(_documentStartHandles[id]);
                _documentStartHandles.Remove(id);
            }
        }
    }

    /// <summary>
    ///  Main thread: injects the document scripts into the current document unless it has them (see the remarks), then
    ///  runs <paramref name="then"/> (after the scripts: the evaluations run in order).
    /// </summary>
    private void InjectDocumentScripts(Action? then = null)
    {
        if (_documentStartSupported == true || _webView is not { } webView || _mainScripts.Length == 0)
        {
            then?.Invoke();
            return;
        }

        webView.EvaluateJavascript(WebViewHostScripts.ClaimDocumentScript, new ValueCallback(value =>
        {
            if (value == "true" && _webView is { } current)
            {
                foreach ((int _, string source) in _mainScripts)
                {
                    current.EvaluateJavascript(source, null);
                }
            }

            then?.Invoke();
        }));
    }

    public void PostWebMessage(string message)
        => Main(() => _webView?.EvaluateJavascript(WebViewHostScripts.ReceiveMessageScript(message), null));

    // -----------------------------------------------------------------------------------------------------------
    // Capture and settings
    // -----------------------------------------------------------------------------------------------------------

    public Task<SdmBitmap?> CaptureAsync()
    {
        TaskCompletionSource<SdmBitmap?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Main(() =>
        {
            if (_webView is not { Width: > 0, Height: > 0 } webView)
            {
                Ui(() => completion.TrySetResult(null));
                return;
            }

            int width = webView.Width;
            int height = webView.Height;
            int[] pixels = new int[width * height];
            using (ABitmap bitmap = ABitmap.CreateBitmap(width, height, ABitmap.Config.Argb8888!)!)
            {
                using (ACanvas canvas = new(bitmap))
                {
                    webView.Draw(canvas);
                }

                bitmap.GetPixels(pixels, 0, width, 0, 0, width, height);
                bitmap.Recycle();
            }

            Ui(() => completion.TrySetResult(ToBitmap(pixels, width, height)));
        });

        return completion.Task;
    }

    /// <summary>Android ARGB colors (unpremultiplied ints) into a 32 bpp ARGB bitmap (the same in memory on little-endian).</summary>
    private static SdmBitmap ToBitmap(int[] pixels, int width, int height)
    {
        SdmBitmap result = new(width, height, PixelFormat.Format32bppArgb);
        BitmapData data = result.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(pixels, y * width, data.Scan0 + (y * data.Stride), width);
            }
        }
        finally
        {
            result.UnlockBits(data);
        }

        return result;
    }

    /// <summary>The text zoom of the page (<c>WebSettings.setTextZoom</c>, 1 = 100 %): the layout width does not change.</summary>
    public double ZoomFactor
    {
        get => _zoom;
        set
        {
            _zoom = Math.Clamp(value, 0.25, 5);
            int percent = (int)Math.Round(_zoom * 100);
            Main(() =>
            {
                if (_webView is { } webView)
                {
                    webView.Settings.TextZoom = percent;
                }
            });
        }
    }

    public string? UserAgent
    {
        get => _userAgent ?? _defaultUserAgent;
        set
        {
            _userAgent = string.IsNullOrEmpty(value) ? null : value;
            string? agent = _userAgent;
            Main(() =>
            {
                if (_webView is { } webView)
                {
                    // null restores the default user agent.
                    webView.Settings.UserAgentString = agent;
                }
            });
        }
    }

    public bool ScriptErrorsSuppressed { get; set; } = true;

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

    // The status text (link under the mouse) has no WebView event on a touch screen.
    public event EventHandler<WebViewStatusTextChangedEventArgs>? StatusTextChanged
    {
        add { }
        remove { }
    }

    public event EventHandler<WebMessageReceivedEventArgs>? WebMessageReceived;

    public event EventHandler? GotFocus;

    public event EventHandler<WebViewFocusLeavingEventArgs>? FocusLeaving;

    public event EventHandler<WebViewContextMenuRequestedEventArgs>? ContextMenuRequested;

    public event EventHandler<WebViewAcceleratorKeyEventArgs>? AcceleratorKeyPressed;

    public event EventHandler<WebViewNavigationStartingEventArgs>? DownloadStarting;

    // Uncaught errors are reported by the WinForms-NT bridge script (window 'error' listener).
    public event EventHandler<WebViewScriptErrorEventArgs>? ScriptError
    {
        add { }
        remove { }
    }

    // Main thread callbacks of the clients.

    /// <summary>shouldOverrideUrlLoading of the main frame: <see langword="true"/> cancels the navigation.</summary>
    private bool OnShouldOverride(string url, bool userGesture, bool redirect)
    {
        Uri? uri = ToUri(url);
        bool web = uri is null || uri.Scheme is "http" or "https" or "file" or "about" or "data" or "blob" or "javascript" or "content";
        bool cancel = AskUi(() =>
        {
            WebViewNavigationStartingEventArgs e = new(uri, userGesture, redirect);
            NavigationStarting?.Invoke(this, e);
            return e.Cancel;
        }, false, DecisionTimeoutMs);

        if (cancel)
        {
            return true;
        }

        if (!web)
        {
            // mailto:, tel:, intent:, market:... are not web pages: another application opens them.
            Ui(() => _platform.OpenUri(url));
            return true;
        }

        _tracker.Starting();
        return false;
    }

    private void OnPageStarted(string? url)
    {
        InjectDocumentScripts();

        if (!_tracker.Committed(url))
        {
            return;
        }

        Uri? source = _tracker.Source;
        Ui(() =>
        {
            _loading = true;
            bool changed = source != _source;
            _source = source;
            if (changed)
            {
                SourceChanged?.Invoke(this, EventArgs.Empty);
            }

            NavigationCommitted?.Invoke(this, new WebViewNavigationEventArgs(source));
        });
    }

    private void OnPageFinished(string? url)
    {
        // The document gets its scripts (if the earlier injections missed it) before DocumentCompleted handlers use them.
        InjectDocumentScripts(() => RaiseCompleted(url));
    }

    private void RaiseCompleted(string? url)
    {
        UpdateHistory();
        if (_tracker.Finished(url) is not { } args)
        {
            return;
        }

        string title = _webView?.Title ?? string.Empty;
        Ui(() =>
        {
            _loading = false;
            if (title != _title && title.Length > 0)
            {
                _title = title;
                DocumentTitleChanged?.Invoke(this, EventArgs.Empty);
            }

            NavigationCompleted?.Invoke(this, args);
        });
    }

    /// <summary>Main thread: copies the history state (and the addresses <see cref="GoBack"/>/<see cref="GoForward"/> report).</summary>
    private void UpdateHistory()
    {
        if (_webView is not { } webView)
        {
            return;
        }

        bool back = webView.CanGoBack();
        bool forward = webView.CanGoForward();
        string? backUrl = null;
        string? forwardUrl = null;
        if (webView.CopyBackForwardList() is { } list)
        {
            int index = list.CurrentIndex;
            if (index > 0)
            {
                backUrl = list.GetItemAtIndex(index - 1)?.Url;
            }

            if (index + 1 < list.Size)
            {
                forwardUrl = list.GetItemAtIndex(index + 1)?.Url;
            }
        }

        Uri? source = _tracker.Source;
        Ui(() =>
        {
            _backUrl = backUrl;
            _forwardUrl = forwardUrl;
            if (source is not null && source != _source)
            {
                // A same-document navigation (fragment, history.pushState).
                _source = source;
                SourceChanged?.Invoke(this, EventArgs.Empty);
            }

            if (back != _canGoBack || forward != _canGoForward)
            {
                _canGoBack = back;
                _canGoForward = forward;
                HistoryChanged?.Invoke(this, EventArgs.Empty);
            }
        });
    }

    private void OnTitle(string? title)
    {
        string text = title ?? string.Empty;

        // WebView reports the address as the title of a document without one.
        if (text.StartsWith("data:", StringComparison.Ordinal) || text == "about:blank")
        {
            text = string.Empty;
        }

        Ui(() =>
        {
            if (text != _title)
            {
                _title = text;
                DocumentTitleChanged?.Invoke(this, EventArgs.Empty);
            }
        });
    }

    private void OnProgress(int progress)
        => Ui(() => ProgressChanged?.Invoke(this, new WebViewProgressChangedEventArgs(progress, 100)));

    private void OnNewWindow(string url, bool userGesture)
    {
        Uri? uri = ToUri(url);
        Ui(() =>
        {
            WebViewNewWindowRequestedEventArgs e = new(uri, userGesture);
            NewWindowRequested?.Invoke(this, e);
            if (!e.Cancel && uri is not null)
            {
                // No separate windows: the page opens in this view.
                Navigate(uri);
            }
        });
    }

    private void OnDownload(string url)
    {
        Uri? uri = ToUri(url);
        Ui(() =>
        {
            WebViewNavigationStartingEventArgs e = new(uri);
            DownloadStarting?.Invoke(this, e);
            if (!e.Cancel && uri is not null && uri.Scheme is "http" or "https")
            {
                // android.webkit.WebView does not download: the browser (or the download manager) does.
                _platform.OpenUri(uri.AbsoluteUri);
            }
        });
    }

    /// <summary>JavaBridge thread: a message of the page (<c>window.__wfntPostMessage</c>).</summary>
    private void OnPostMessage(string message)
    {
        if (message.StartsWith(NewWindowMessage, StringComparison.Ordinal))
        {
            try
            {
                using System.Text.Json.JsonDocument json = System.Text.Json.JsonDocument.Parse(message);
                string url = json.RootElement.GetProperty("url").GetString() ?? string.Empty;
                bool user = json.RootElement.TryGetProperty("user", out System.Text.Json.JsonElement u) && u.ValueKind == System.Text.Json.JsonValueKind.True;
                OnNewWindow(url, user);
            }
            catch (System.Text.Json.JsonException)
            {
            }

            return;
        }

        Ui(() =>
        {
            if (WebViewHostScripts.TryParseHostMessage(message, out WebViewHostMessage host))
            {
                if (host.Kind == WebViewHostMessageKind.FocusLeaving)
                {
                    FocusLeaving?.Invoke(this, new WebViewFocusLeavingEventArgs(host.Forward));
                }
                else if (host.Kind == WebViewHostMessageKind.GotFocus && !_hasFocus)
                {
                    _hasFocus = true;
                    GotFocus?.Invoke(this, EventArgs.Empty);
                }

                return;
            }

            WebMessageReceived?.Invoke(this, new WebMessageReceivedEventArgs(message));
        });
    }

    /// <summary>JavaBridge thread: a synchronous message of the page (<c>window.__wfntSendSync</c>); the page waits for the answer.</summary>
    private string OnSendSync(string message)
    {
        if (WebViewHostScripts.TryParseHostMessage(message, out WebViewHostMessage host) && host.Kind == WebViewHostMessageKind.ContextMenu)
        {
            return AskUi(() =>
            {
                WebViewContextMenuRequestedEventArgs e = new(host.Location);
                ContextMenuRequested?.Invoke(this, e);
                return e.Cancel ? WebViewHostScripts.ContextMenuCancelReply : string.Empty;
            }, string.Empty, DecisionTimeoutMs);
        }

        return AskUi(() =>
        {
            WebMessageReceivedEventArgs e = new(message, isSynchronous: true);
            WebMessageReceived?.Invoke(this, e);
            return e.Reply ?? "{}";
        }, "{}", SyncMessageTimeoutMs);
    }

    // -----------------------------------------------------------------------------------------------------------
    // Dispose
    // -----------------------------------------------------------------------------------------------------------

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _platform.UnregisterWebView(this);
        lock (_pendingScripts)
        {
            foreach (TaskCompletionSource<string> pending in _pendingScripts)
            {
                pending.TrySetException(new ObjectDisposedException(nameof(AndroidWebView)));
            }

            _pendingScripts.Clear();
        }

        Main(DisposeNative);
    }

    // -----------------------------------------------------------------------------------------------------------
    // Java objects
    // -----------------------------------------------------------------------------------------------------------

    /// <summary>The navigation callbacks of the main frame.</summary>
    private sealed class Client : global::Android.Webkit.WebViewClient
    {
        private readonly AndroidWebView _owner;

        public Client(AndroidWebView owner) => _owner = owner;

        public override bool ShouldOverrideUrlLoading(AWebView? view, global::Android.Webkit.IWebResourceRequest? request)
        {
            if (request is null || !request.IsForMainFrame || request.Url?.ToString() is not { } url)
            {
                return false;
            }

            return _owner.OnShouldOverride(url, request.HasGesture, request.IsRedirect);
        }

        public override void OnPageStarted(AWebView? view, string? url, ABitmap? favicon)
        {
            base.OnPageStarted(view, url, favicon);
            _owner.OnPageStarted(url);
        }

        public override void OnPageCommitVisible(AWebView? view, string? url)
        {
            base.OnPageCommitVisible(view, url);
            _owner.InjectDocumentScripts();
        }

        public override void OnPageFinished(AWebView? view, string? url)
        {
            base.OnPageFinished(view, url);
            _owner.OnPageFinished(url);
        }

        public override void OnReceivedError(AWebView? view, global::Android.Webkit.IWebResourceRequest? request, global::Android.Webkit.WebResourceError? error)
        {
            base.OnReceivedError(view, request, error);
            if (request is { IsForMainFrame: true } && error is not null)
            {
                _owner._tracker.Failed(WebViewErrorMapping.FromAndroid((int)error.ErrorCode), error.Description?.ToString());
            }
        }

        public override void OnReceivedHttpError(AWebView? view, global::Android.Webkit.IWebResourceRequest? request, global::Android.Webkit.WebResourceResponse? errorResponse)
        {
            base.OnReceivedHttpError(view, request, errorResponse);
            if (request is { IsForMainFrame: true } && errorResponse is not null)
            {
                _owner._tracker.HttpStatus(errorResponse.StatusCode);
            }
        }

        public override void OnReceivedSslError(AWebView? view, global::Android.Webkit.SslErrorHandler? handler, global::Android.Net.Http.SslError? error)
        {
            // As every browser by default: an invalid certificate stops the load.
            handler?.Cancel();
            if (error is not null && _owner._tracker.IsLoading == false)
            {
                _owner._tracker.Failed(WebViewErrorMapping.FromAndroidSsl((int)error.PrimaryError), $"Certificate error {error.PrimaryError} for {error.Url}");
            }
        }

        public override void DoUpdateVisitedHistory(AWebView? view, string? url, bool isReload)
        {
            base.DoUpdateVisitedHistory(view, url, isReload);
            if (url is not null)
            {
                // A same-document navigation (fragment, history.pushState) changes the address without a page load.
                _owner._tracker.SameDocumentNavigated(url);
            }

            _owner.UpdateHistory();
        }
    }

    /// <summary>Title, progress and new windows.</summary>
    private sealed class ChromeClient : global::Android.Webkit.WebChromeClient
    {
        private readonly AndroidWebView _owner;

        public ChromeClient(AndroidWebView owner) => _owner = owner;

        public override void OnProgressChanged(AWebView? view, int newProgress)
        {
            base.OnProgressChanged(view, newProgress);
            _owner.OnProgress(newProgress);
        }

        public override void OnReceivedTitle(AWebView? view, string? title)
        {
            base.OnReceivedTitle(view, title);
            _owner.OnTitle(title);
        }

        /// <summary>
        ///  target=_blank and window.open: the address of the new window is only known once it navigates, so a throwaway
        ///  WebView receives the navigation and reports it (<see cref="NewWindowRequested"/>).
        /// </summary>
        public override bool OnCreateWindow(AWebView? view, bool isDialog, bool isUserGesture, global::Android.OS.Message? resultMsg)
        {
            if (view?.Context is not { } context || resultMsg?.Obj is not AWebView.WebViewTransport transport)
            {
                return false;
            }


            AWebView probe = new(context);
            probe.SetWebViewClient(new NewWindowProbe(_owner, isUserGesture));
            transport.WebView = probe;
            resultMsg.SendToTarget();
            return true;
        }
    }

    private sealed class NewWindowProbe : global::Android.Webkit.WebViewClient
    {
        private readonly AndroidWebView _owner;
        private readonly bool _userGesture;
        private bool _reported;

        public NewWindowProbe(AndroidWebView owner, bool userGesture)
        {
            _owner = owner;
            _userGesture = userGesture;
        }

        public override bool ShouldOverrideUrlLoading(AWebView? view, global::Android.Webkit.IWebResourceRequest? request)
        {
            Report(view, request?.Url?.ToString());
            return true;
        }

        public override void OnPageStarted(AWebView? view, string? url, ABitmap? favicon)
        {
            Report(view, url);
            view?.StopLoading();
        }

        private void Report(AWebView? view, string? url)
        {
            if (_reported || string.IsNullOrEmpty(url) || url == "about:blank")
            {
                return;
            }

            _reported = true;
            _owner.OnNewWindow(url, _userGesture);
            view?.Post(() => view.Destroy());
        }
    }

    private sealed class DownloadListener : Java.Lang.Object, global::Android.Webkit.IDownloadListener
    {
        private readonly AndroidWebView _owner;

        public DownloadListener(AndroidWebView owner) => _owner = owner;

        public void OnDownloadStart(string? url, string? userAgent, string? contentDisposition, string? mimetype, long contentLength)
        {
            if (url is not null)
            {
                _owner.OnDownload(url);
            }
        }
    }

    private sealed class ValueCallback : Java.Lang.Object, global::Android.Webkit.IValueCallback
    {
        private readonly Action<string?> _callback;

        public ValueCallback(Action<string?> callback) => _callback = callback;

        public void OnReceiveValue(Java.Lang.Object? value) => _callback(value?.ToString());
    }

    /// <summary>The object behind <c>window.__wfntAndroid</c> (its methods run on the WebView's JavaBridge thread).</summary>
    private sealed class Bridge : Java.Lang.Object
    {
        private readonly WeakReference<AndroidWebView> _owner;

        public Bridge(AndroidWebView owner) => _owner = new WeakReference<AndroidWebView>(owner);

        [global::Android.Webkit.JavascriptInterface]
        [Java.Interop.Export("postMessage")]
        public void PostMessage(string? message)
        {
            if (_owner.TryGetTarget(out AndroidWebView? owner))
            {
                owner.OnPostMessage(message ?? string.Empty);
            }
        }

        [global::Android.Webkit.JavascriptInterface]
        [Java.Interop.Export("sendSync")]
        public string SendSync(string? message)
            => _owner.TryGetTarget(out AndroidWebView? owner) ? owner.OnSendSync(message ?? string.Empty) : "{}";
    }

    /// <summary>
    ///  The clipping container: children are clipped to its bounds (the visible bounding box); a non-rectangular visible
    ///  part (a control or a menu above the browser) is a clip path, and touches outside it go to the view below.
    /// </summary>
    internal sealed class ClipContainer : AFrameLayout
    {
        private Rectangle[]? _mask;
        private global::Android.Graphics.Path? _path;

        public ClipContainer(AContext context)
            : base(context)
        {
            SetClipChildren(true);
        }

        public void SetMask(Rectangle[]? mask)
        {
            _mask = mask;
            _path = null;
            if (mask is not null)
            {
                _path = new global::Android.Graphics.Path();
                foreach (Rectangle r in mask)
                {
                    _path.AddRect(r.Left, r.Top, r.Right, r.Bottom, global::Android.Graphics.Path.Direction.Cw!);
                }
            }

            Invalidate();
        }

        protected override void DispatchDraw(ACanvas? canvas)
        {
            if (canvas is null)
            {
                return;
            }

            if (_path is null)
            {
                base.DispatchDraw(canvas);
                return;
            }

            canvas.Save();
            canvas.ClipPath(_path);
            base.DispatchDraw(canvas);
            canvas.Restore();
        }

        public override bool DispatchTouchEvent(global::Android.Views.MotionEvent? e)
        {
            if (e is not null && _mask is not null && e.ActionMasked == global::Android.Views.MotionEventActions.Down)
            {
                Point point = new((int)e.GetX(), (int)e.GetY());
                bool inside = false;
                foreach (Rectangle r in _mask)
                {
                    inside |= r.Contains(point);
                }

                if (!inside)
                {
                    return false;
                }
            }

            return base.DispatchTouchEvent(e);
        }
    }

    /// <summary>
    ///  androidx.webkit's <c>WebViewCompat.addDocumentStartJavaScript</c> through Java reflection, when the application
    ///  ships the library (Xamarin.AndroidX.WebKit) and the WebView supports <c>DOCUMENT_START_SCRIPT</c>.
    /// </summary>
    private static class DocumentStart
    {
        private static Java.Lang.Reflect.Method? s_add;
        private static Java.Lang.Reflect.Method? s_remove;

        public static bool IsSupported()
        {
            try
            {
                Java.Lang.Class feature = Java.Lang.Class.ForName("androidx.webkit.WebViewFeature");
                Java.Lang.Reflect.Method? isSupported = feature.GetMethod("isFeatureSupported", Java.Lang.Class.FromType(typeof(Java.Lang.String)));
                if (isSupported?.Invoke(null, new Java.Lang.String("DOCUMENT_START_SCRIPT")) is not Java.Lang.Boolean { } supported || !supported.BooleanValue())
                {
                    return false;
                }

                Java.Lang.Class compat = Java.Lang.Class.ForName("androidx.webkit.WebViewCompat");
                s_add = compat.GetMethod("addDocumentStartJavaScript", Java.Lang.Class.FromType(typeof(AWebView)), Java.Lang.Class.FromType(typeof(Java.Lang.String)), Java.Lang.Class.FromType(typeof(Java.Util.ISet)));
                s_remove = Java.Lang.Class.ForName("androidx.webkit.ScriptHandler").GetMethod("remove");
                return s_add is not null;
            }
            catch (Java.Lang.Throwable)
            {
                // ClassNotFoundException: the application does not ship androidx.webkit.
                return false;
            }
        }

        public static Java.Lang.Object? Add(AWebView webView, string script)
        {
            try
            {
                Java.Util.HashSet origins = new();
                origins.Add(new Java.Lang.String("*"));
                return s_add?.Invoke(null, webView, new Java.Lang.String(script), origins);
            }
            catch (Java.Lang.Throwable ex)
            {
                global::Android.Util.Log.Warn("WinFormsNT", $"addDocumentStartJavaScript: {ex.Message}");
                return null;
            }
        }

        public static void Remove(Java.Lang.Object handle)
        {
            try
            {
                s_remove?.Invoke(handle);
            }
            catch (Java.Lang.Throwable)
            {
            }
        }
    }
}
