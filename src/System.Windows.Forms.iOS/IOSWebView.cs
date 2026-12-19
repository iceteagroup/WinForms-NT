// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using UIKit;
using WebKit;

namespace System.Windows.Forms.Platform.iOS;

/// <summary>
///  <see cref="IPlatformWebView"/> on <c>WKWebView</c>: the web view is a subview of the <see cref="WinFormsView"/>
///  inside a clipping container placed on the visible part of the control (in points, the logical units of the
///  windows). See docs/WEBBROWSER.md (iOS).
/// </summary>
/// <remarks>
///  <para>
///  <b>Threads.</b> Windows Forms runs on the main thread on iOS, so the view is used directly. WebKit calls its
///  delegates from the main run loop, which the message loop runs; the events are queued
///  (<see cref="WebViewEventQueue"/>) and raised from <see cref="IOSPlatform.ProcessEvents"/>, after the delegate
///  returned. Decisions (<c>decidePolicyForNavigationAction</c>, the prompt of synchronous calls) keep WebKit's
///  completion handler and answer it once the event ran.
///  </para>
///  <para>
///  <b>Script bridge.</b> The prelude (<see cref="WebViewHostScripts.IOSPrelude"/>) posts messages to the "wfnt"
///  script message handler and makes synchronous calls with a <c>prompt()</c> that the UI delegate answers; document
///  scripts are <c>WKUserScript</c>s injected at document start. Menus, dropdowns and dialogs drawn by WinForms-NT in the
///  same view are left out of the container's mask (a <c>CAShapeLayer</c>), and touches on them go to the view below.
///  </para>
/// </remarks>
internal sealed class IOSWebView : IPlatformWebView
{
    private const string MessageHandlerName = "wfnt";

    private readonly IOSPlatform _platform;
    private readonly IOSWindow _host;
    private readonly WebViewEventQueue _events;
    private readonly List<string> _scripts = [];
    private readonly List<IDisposable> _observers = [];
    private readonly HashSet<TaskCompletionSource<string>> _pendingScripts = [];
    private readonly ClipView _container;
    private readonly WKWebView _webView;
    private readonly MessageHandler _messageHandler;
    private Rectangle _bounds = new(0, 0, 1, 1);
    private Rectangle[]? _clip = [];
    private bool _visible;
    private (Rectangle Container, Rectangle Content, Rectangle[]? Mask, bool Shown)? _placed;
    private bool _loadFailed;
    private bool _canGoBack;
    private bool _canGoForward;
    private bool _hasFocus;
    private bool _stringDocument;
    private int _status;
    private string? _defaultUserAgent;
    private bool _disposed;

    internal IOSWebView(IOSPlatform platform, IOSWindow host)
    {
        _platform = platform;
        _host = host;
        _events = new WebViewEventQueue(() => platform.Post(DrainEvents), ex => IOSPlatform.Log($"WebView event handler: {ex}"));

        WKWebViewConfiguration configuration = new();
        configuration.UserContentController = new WKUserContentController();
        configuration.AllowsInlineMediaPlayback = true;
        _messageHandler = new MessageHandler(this);
        configuration.UserContentController.AddScriptMessageHandler(_messageHandler, MessageHandlerName);

        _webView = new WKWebView(CGRect.Empty, configuration)
        {
            NavigationDelegate = new NavigationDelegate(this),
            UIDelegate = new UIDelegate(this),
            AllowsBackForwardNavigationGestures = false,
        };
        _container = new ClipView { ClipsToBounds = true, Hidden = true };
        _container.AddSubview(_webView);
        platform.View.AddSubview(_container);

        AddScriptToExecuteOnDocumentCreated(WebViewHostScripts.IOSPrelude);
        Observe("title", () => DocumentTitleChanged?.Invoke(this, EventArgs.Empty));
        Observe("URL", () => SourceChanged?.Invoke(this, EventArgs.Empty));
        Observe("estimatedProgress", () => ProgressChanged?.Invoke(this, new WebViewProgressChangedEventArgs((long)Math.Round(_webView.EstimatedProgress * 100), 100)));
        Observe("canGoBack", CheckHistory);
        Observe("canGoForward", CheckHistory);

        // WKWebView has no property for its default user agent: the page tells it.
        _webView.EvaluateJavaScript("navigator.userAgent", (result, error) => _defaultUserAgent ??= (result as NSString)?.ToString());
    }

    internal IOSWindow Host => _host;

    private void Observe(string keyPath, Action changed)
        => _observers.Add(_webView.AddObserver(keyPath, NSKeyValueObservingOptions.New, _ => _events.Enqueue(() =>
        {
            if (!_disposed)
            {
                changed();
            }
        })));

    private void DrainEvents()
    {
        if (!_disposed)
        {
            _events.Drain();
        }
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
    ///  Places the container on the visible part of the control, leaving out the windows above the host window
    ///  (menus, dropdowns, tooltips; a form or dialog above it hides the view). Called again by the platform after
    ///  every flush of the window layers.
    /// </summary>
    internal void UpdatePlacement()
    {
        if (_disposed)
        {
            return;
        }

        Rectangle hostBounds = _host.Bounds;
        bool shown = _visible && _host.Visible;
        List<Rectangle> covering = [];
        bool above = false;
        foreach (IOSWindow window in _platform.VisibleWindows)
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

            Rectangle r = window.Bounds;
            r.Offset(-hostBounds.X, -hostBounds.Y);
            covering.Add(r);
        }

        Rectangle[]? region = WebViewRegion.Exclude(_bounds, _clip, covering);
        WebViewClipLayout layout = WebViewClipLayout.Compute(_bounds, region);
        Rectangle container = layout.Container;
        container.Offset(hostBounds.X, hostBounds.Y);
        shown &= !layout.IsEmpty;
        if (_placed is { } placed && placed.Container == container && placed.Content == layout.Content && placed.Shown == shown
            && SameRects(placed.Mask, layout.Mask))
        {
            return;
        }

        _placed = (container, layout.Content, layout.Mask, shown);
        CATransaction.Begin();
        CATransaction.DisableActions = true;
        try
        {
            _container.Hidden = !shown;
            if (shown)
            {
                _container.Frame = new CGRect(container.X, container.Y, container.Width, container.Height);
                _webView.Frame = new CGRect(layout.Content.X, layout.Content.Y, layout.Content.Width, layout.Content.Height);
                _container.SetMask(layout.Mask);

                // Above the layers of the windows (the platform re-inserts them below its subviews).
                _platform.View.BringSubviewToFront(_container);
            }
        }
        finally
        {
            CATransaction.Commit();
        }
    }

    private static bool SameRects(Rectangle[]? a, Rectangle[]? b)
        => a is null ? b is null : b is not null && a.AsSpan().SequenceEqual(b);

    public void Focus(WebViewFocusReason reason)
    {
        _webView.BecomeFirstResponder();
        _hasFocus = true;
        if (WebViewHostScripts.FocusEdgeScript(reason) is { } script)
        {
            _webView.EvaluateJavaScript(script, null);
        }
    }

    public bool HasFocus => _hasFocus;

    public void ReleaseFocus()
    {
        if (!_hasFocus)
        {
            return;
        }

        // The keyboard of a field of the page closes; the text input of WinForms-NT takes over again.
        _hasFocus = false;
        _webView.EndEditing(true);
        _webView.EvaluateJavaScript("document.activeElement && document.activeElement.blur && document.activeElement.blur()", null);
    }

    // -----------------------------------------------------------------------------------------------------------
    // Navigation
    // -----------------------------------------------------------------------------------------------------------

    public void Navigate(Uri uri, byte[]? postData = null, string? headers = null)
    {
        if (_disposed || NSUrl.FromString(uri.AbsoluteUri) is not { } url)
        {
            return;
        }

        _stringDocument = false;
        if (uri.IsFile)
        {
            // Read access to the folder of the file (its images, styles and linked pages).
            string folder = Path.GetDirectoryName(uri.LocalPath) ?? uri.LocalPath;
            _webView.LoadFileUrl(url, NSUrl.FromFilename(folder));
            return;
        }

        NSMutableUrlRequest request = new(url);
        if (postData is { Length: > 0 })
        {
            request.HttpMethod = "POST";
            request.Body = NSData.FromArray(postData);
        }

        NSMutableDictionary fields = new();
        foreach ((string name, string value) in WebViewHttp.ParseHeaders(headers))
        {
            fields[new NSString(name)] = new NSString(value);
        }

        if (postData is { Length: > 0 } && fields[new NSString("Content-Type")] is null)
        {
            fields[new NSString("Content-Type")] = new NSString(WebViewHttp.PostContentType(headers));
        }

        if (fields.Count > 0)
        {
            request.Headers = fields;
        }

        _webView.LoadRequest(request);
    }

    public void NavigateToString(string html)
    {
        if (!_disposed)
        {
            _stringDocument = true;
            _webView.LoadHtmlString(html, null);
        }
    }

    public bool CanGoBack => _webView.CanGoBack;

    public bool CanGoForward => _webView.CanGoForward;

    public void GoBack() => _webView.GoBack();

    public void GoForward() => _webView.GoForward();

    public void Reload() => _webView.Reload();

    public void Stop() => _webView.StopLoading();

    public Uri? Source
    {
        get
        {
            string? url = _webView.Url?.AbsoluteString;
            if (string.IsNullOrEmpty(url))
            {
                return _stringDocument ? new Uri("about:blank") : null;
            }

            return Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ? uri : null;
        }
    }

    public string DocumentTitle => _webView.Title ?? string.Empty;

    public bool IsLoading => _webView.IsLoading;

    /// <summary>The iOS version: WebKit follows the system.</summary>
    public Version EngineVersion => Version.TryParse(UIDevice.CurrentDevice.SystemVersion, out Version? version) ? version : new Version(0, 0);

    private void CheckHistory()
    {
        bool back = _webView.CanGoBack;
        bool forward = _webView.CanGoForward;
        if (back != _canGoBack || forward != _canGoForward)
        {
            _canGoBack = back;
            _canGoForward = forward;
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static Uri? ToUri(NSUrl? url)
        => url?.AbsoluteString is { Length: > 0 } text && Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) ? uri : null;

    // -----------------------------------------------------------------------------------------------------------
    // Script
    // -----------------------------------------------------------------------------------------------------------

    public Task<string> ExecuteScriptAsync(string script)
    {
        TaskCompletionSource<string> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_disposed)
        {
            completion.SetException(new ObjectDisposedException(nameof(IOSWebView)));
            return completion.Task;
        }

        _pendingScripts.Add(completion);
        _webView.EvaluateJavaScript(script, (result, error) =>
        {
            string json = error is null ? ToJson(result) : "null";
            _events.Enqueue(() =>
            {
                _pendingScripts.Remove(completion);
                completion.TrySetResult(json);
            });
        });
        return completion.Task;
    }

    /// <summary>The JSON of a script result (NSJSONSerialization of a one-element array, so that fragments work).</summary>
    private static string ToJson(NSObject? result)
    {
        if (result is null or NSNull)
        {
            return "null";
        }

        try
        {
            using NSArray array = NSArray.FromNSObjects(result);
            NSData? data = NSJsonSerialization.Serialize(array, 0, out NSError? error);
            string? text = error is null ? data?.ToString(NSStringEncoding.UTF8) : null;
            return text is { Length: >= 2 } ? text[1..^1] : "null";
        }
        catch (Exception)
        {
            // An unsupported result type (a DOM node...).
            return "null";
        }
    }

    public void AddScriptToExecuteOnDocumentCreated(string script)
    {
        _scripts.Add(script);
        _webView.Configuration.UserContentController.AddUserScript(new WKUserScript(new NSString(script), WKUserScriptInjectionTime.AtDocumentStart, true));
    }

    public bool RemoveScriptToExecuteOnDocumentCreated(string script)
    {
        if (!_scripts.Remove(script))
        {
            return true;
        }

        // WKUserContentController removes all its scripts at once: the others are added again.
        WKUserContentController controller = _webView.Configuration.UserContentController;
        controller.RemoveAllUserScripts();
        foreach (string remaining in _scripts)
        {
            controller.AddUserScript(new WKUserScript(new NSString(remaining), WKUserScriptInjectionTime.AtDocumentStart, true));
        }

        return true;
    }

    public void PostWebMessage(string message) => _webView.EvaluateJavaScript(WebViewHostScripts.ReceiveMessageScript(message), null);

    // -----------------------------------------------------------------------------------------------------------
    // Capture and settings
    // -----------------------------------------------------------------------------------------------------------

    public Task<Bitmap?> CaptureAsync()
    {
        TaskCompletionSource<Bitmap?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _webView.TakeSnapshot(new WKSnapshotConfiguration(), (image, error) =>
        {
            Bitmap? bitmap = null;
            if (image?.AsPNG() is { } png)
            {
                using Stream stream = png.AsStream();
                using MemoryStream copy = new();
                stream.CopyTo(copy);
                copy.Position = 0;
                bitmap = new Bitmap(copy);
            }

            _events.Enqueue(() => completion.TrySetResult(bitmap));
        });
        return completion.Task;
    }

    /// <summary>The page zoom (<c>WKWebView.pageZoom</c>).</summary>
    public double ZoomFactor
    {
        get => (double)_webView.PageZoom;
        set => _webView.PageZoom = (NFloat)Math.Clamp(value, 0.25, 5);
    }

    public string? UserAgent
    {
        get => _webView.CustomUserAgent is { Length: > 0 } custom ? custom : _defaultUserAgent;
        set => _webView.CustomUserAgent = string.IsNullOrEmpty(value) ? null : value;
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

    // The status text (link under the mouse) has no WKWebView event.
    public event EventHandler<WebViewStatusTextChangedEventArgs>? StatusTextChanged
    {
        add { }
        remove { }
    }

    public event EventHandler<WebMessageReceivedEventArgs>? WebMessageReceived;

    public event EventHandler? GotFocus;

    public event EventHandler<WebViewFocusLeavingEventArgs>? FocusLeaving;

    public event EventHandler<WebViewContextMenuRequestedEventArgs>? ContextMenuRequested;

    // Shortcuts of a hardware keyboard reach the page directly (no key event of WKWebView before the page).
    public event EventHandler<WebViewAcceleratorKeyEventArgs>? AcceleratorKeyPressed
    {
        add { }
        remove { }
    }

    public event EventHandler<WebViewNavigationStartingEventArgs>? DownloadStarting;

    // Uncaught errors are reported by the WinForms-NT bridge script (window 'error' listener).
    public event EventHandler<WebViewScriptErrorEventArgs>? ScriptError
    {
        add { }
        remove { }
    }

    private void OnMessage(string message, bool synchronous, Action<string>? reply)
    {
        if (WebViewHostScripts.TryParseHostMessage(message, out WebViewHostMessage host))
        {
            switch (host.Kind)
            {
                case WebViewHostMessageKind.FocusLeaving:
                    FocusLeaving?.Invoke(this, new WebViewFocusLeavingEventArgs(host.Forward));
                    break;
                case WebViewHostMessageKind.GotFocus when !_hasFocus:
                    _hasFocus = true;
                    GotFocus?.Invoke(this, EventArgs.Empty);
                    break;
                case WebViewHostMessageKind.ContextMenu:
                    WebViewContextMenuRequestedEventArgs menu = new(host.Location);
                    ContextMenuRequested?.Invoke(this, menu);
                    reply?.Invoke(menu.Cancel ? WebViewHostScripts.ContextMenuCancelReply : string.Empty);
                    return;
            }

            reply?.Invoke("{}");
            return;
        }

        WebMessageReceivedEventArgs e = new(message, synchronous);
        WebMessageReceived?.Invoke(this, e);
        reply?.Invoke(e.Reply ?? "{}");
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
        foreach (IDisposable observer in _observers)
        {
            observer.Dispose();
        }

        _observers.Clear();
        foreach (TaskCompletionSource<string> pending in _pendingScripts)
        {
            pending.TrySetException(new ObjectDisposedException(nameof(IOSWebView)));
        }

        _pendingScripts.Clear();
        _events.Clear();
        _webView.StopLoading();
        _webView.Configuration.UserContentController.RemoveScriptMessageHandler(MessageHandlerName);
        _webView.NavigationDelegate = null;
        _webView.UIDelegate = null;
        _container.RemoveFromSuperview();
        _webView.Dispose();
        _container.Dispose();
    }

    // -----------------------------------------------------------------------------------------------------------
    // Delegates
    // -----------------------------------------------------------------------------------------------------------

    private sealed class NavigationDelegate : WKNavigationDelegate
    {
        private readonly WeakReference<IOSWebView> _owner;

        public NavigationDelegate(IOSWebView owner) => _owner = new WeakReference<IOSWebView>(owner);

        public override void DecidePolicy(WKWebView webView, WKNavigationAction navigationAction, Action<WKNavigationActionPolicy> decisionHandler)
        {
            if (!_owner.TryGetTarget(out IOSWebView? owner) || owner._disposed)
            {
                decisionHandler(WKNavigationActionPolicy.Allow);
                return;
            }

            if (navigationAction.TargetFrame is { MainFrame: false })
            {
                decisionHandler(WKNavigationActionPolicy.Allow);
                return;
            }

            Uri? uri = ToUri(navigationAction.Request.Url);
            if (navigationAction.TargetFrame is null)
            {
                // target=_blank without a new web view (CreateWebView answers null).
                decisionHandler(WKNavigationActionPolicy.Cancel);
                owner._events.Enqueue(() => owner.RaiseNewWindow(uri, true));
                return;
            }

            bool user = navigationAction.NavigationType is WKNavigationType.LinkActivated or WKNavigationType.FormSubmitted;
            if (uri is { Scheme: not ("http" or "https" or "file" or "about" or "data" or "blob") })
            {
                // tel:, mailto:, maps: links: another application opens them.
                decisionHandler(WKNavigationActionPolicy.Cancel);
                owner._events.Enqueue(() =>
                {
                    WebViewNavigationStartingEventArgs e = new(uri, user);
                    owner.NavigationStarting?.Invoke(owner, e);
                    if (!e.Cancel)
                    {
                        owner._platform.OpenUri(uri.AbsoluteUri);
                    }
                });
                return;
            }

            if (uri?.AbsoluteUri == "about:blank" && owner._stringDocument)
            {
                uri = new Uri("about:blank");
            }

            owner._events.Enqueue(() =>
            {
                WebViewNavigationStartingEventArgs e = new(uri, user);
                owner.NavigationStarting?.Invoke(owner, e);
                if (!e.Cancel)
                {
                    owner._loadFailed = false;
                    owner._status = 0;
                }

                decisionHandler(e.Cancel ? WKNavigationActionPolicy.Cancel : WKNavigationActionPolicy.Allow);
            });
        }

        public override void DecidePolicy(WKWebView webView, WKNavigationResponse navigationResponse, Action<WKNavigationResponsePolicy> decisionHandler)
        {
            if (!_owner.TryGetTarget(out IOSWebView? owner) || owner._disposed)
            {
                decisionHandler(WKNavigationResponsePolicy.Allow);
                return;
            }

            if (navigationResponse.IsForMainFrame && navigationResponse.Response is NSHttpUrlResponse http)
            {
                owner._status = (int)http.StatusCode;
            }

            if (navigationResponse.CanShowMimeType)
            {
                decisionHandler(WKNavigationResponsePolicy.Allow);
                return;
            }

            // A file the view cannot show: the host decides; iOS has no download folder, so it opens elsewhere.
            Uri? uri = ToUri(navigationResponse.Response.Url);
            decisionHandler(WKNavigationResponsePolicy.Cancel);
            owner._events.Enqueue(() =>
            {
                WebViewNavigationStartingEventArgs e = new(uri);
                owner.DownloadStarting?.Invoke(owner, e);
                if (!e.Cancel && uri is not null)
                {
                    owner._platform.OpenUri(uri.AbsoluteUri);
                }
            });
        }

        public override void DidCommitNavigation(WKWebView webView, WKNavigation navigation)
        {
            if (_owner.TryGetTarget(out IOSWebView? owner))
            {
                owner._events.Enqueue(() =>
                {
                    owner.NavigationCommitted?.Invoke(owner, new WebViewNavigationEventArgs(owner.Source));
                    owner.CheckHistory();
                });
            }
        }

        public override void DidFinishNavigation(WKWebView webView, WKNavigation navigation)
        {
            if (_owner.TryGetTarget(out IOSWebView? owner))
            {
                owner._events.Enqueue(() =>
                {
                    owner.CheckHistory();
                    int status = owner._status;
                    owner.NavigationCompleted?.Invoke(owner, new WebViewNavigationCompletedEventArgs(owner.Source, !owner._loadFailed, status));
                });
            }
        }

        public override void DidFailNavigation(WKWebView webView, WKNavigation navigation, NSError error) => Failed(error);

        public override void DidFailProvisionalNavigation(WKWebView webView, WKNavigation navigation, NSError error) => Failed(error);

        private void Failed(NSError error)
        {
            if (!_owner.TryGetTarget(out IOSWebView? owner))
            {
                return;
            }

            // Canceled loads (a new navigation replaced it, a policy cancel, "frame load interrupted") raise nothing.
            if (error.Domain == "NSURLErrorDomain" && error.Code == -999 || error.Domain == "WebKitErrorDomain" && error.Code == 102)
            {
                return;
            }

            WebViewErrorKind kind = error.Domain == "NSURLErrorDomain" ? WebViewErrorMapping.FromNSUrlError((long)error.Code) : WebViewErrorKind.Unknown;
            string message = error.LocalizedDescription;
            owner._events.Enqueue(() =>
            {
                owner._loadFailed = true;
                owner.NavigationCompleted?.Invoke(owner, new WebViewNavigationCompletedEventArgs(owner.Source, false, owner._status, message, kind));
            });
        }
    }

    private void RaiseNewWindow(Uri? uri, bool user)
    {
        WebViewNewWindowRequestedEventArgs e = new(uri, user);
        NewWindowRequested?.Invoke(this, e);
        if (!e.Cancel && uri is not null)
        {
            // No separate windows: the page opens in this view.
            Navigate(uri);
        }
    }

    private sealed class UIDelegate : WKUIDelegate
    {
        private readonly WeakReference<IOSWebView> _owner;

        public UIDelegate(IOSWebView owner) => _owner = new WeakReference<IOSWebView>(owner);

        public override WKWebView? CreateWebView(WKWebView webView, WKWebViewConfiguration configuration, WKNavigationAction navigationAction, WKWindowFeatures windowFeatures)
        {
            if (_owner.TryGetTarget(out IOSWebView? owner))
            {
                Uri? uri = ToUri(navigationAction.Request.Url);
                bool user = navigationAction.NavigationType == WKNavigationType.LinkActivated;
                owner._events.Enqueue(() => owner.RaiseNewWindow(uri, user));
            }

            return null;
        }

        public override void RunJavaScriptTextInputPanel(WKWebView webView, string prompt, string? defaultText, WKFrameInfo frame, Action<string> completionHandler)
        {
            if (!_owner.TryGetTarget(out IOSWebView? owner) || owner._disposed)
            {
                completionHandler(string.Empty);
                return;
            }

            if (prompt == WebViewHostScripts.WebKitSyncMarker)
            {
                // window.__wfntSendSync: the page waits for the answer.
                string message = defaultText ?? string.Empty;
                owner._events.Enqueue(() => owner.OnMessage(message, true, reply => completionHandler(reply)));
                return;
            }

            ShowAlert(owner, prompt, defaultText, completionHandler, null, null);
        }

        public override void RunJavaScriptAlertPanel(WKWebView webView, string message, WKFrameInfo frame, Action completionHandler)
        {
            if (!_owner.TryGetTarget(out IOSWebView? owner) || owner._disposed)
            {
                completionHandler();
                return;
            }

            ShowAlert(owner, message, null, null, null, completionHandler);
        }

        public override void RunJavaScriptConfirmPanel(WKWebView webView, string message, WKFrameInfo frame, Action<bool> completionHandler)
        {
            if (!_owner.TryGetTarget(out IOSWebView? owner) || owner._disposed)
            {
                completionHandler(false);
                return;
            }

            ShowAlert(owner, message, null, null, completionHandler, null);
        }

        /// <summary>alert(), confirm() and prompt() of the page as a system alert.</summary>
        private static void ShowAlert(IOSWebView owner, string message, string? defaultText, Action<string>? prompt, Action<bool>? confirm, Action? alert)
        {
            UIAlertController controller = UIAlertController.Create(null, message, UIAlertControllerStyle.Alert);
            if (prompt is not null)
            {
                controller.AddTextField(field => field.Text = defaultText ?? string.Empty);
            }

            controller.AddAction(UIAlertAction.Create(SR.NTMessageBox_OK, UIAlertActionStyle.Default, _ =>
            {
                alert?.Invoke();
                confirm?.Invoke(true);
                prompt?.Invoke(controller.TextFields?.Length > 0 ? controller.TextFields[0].Text ?? string.Empty : string.Empty);
            }));
            if (alert is null)
            {
                controller.AddAction(UIAlertAction.Create(SR.NTMessageBox_Cancel, UIAlertActionStyle.Cancel, _ =>
                {
                    confirm?.Invoke(false);
                    prompt?.Invoke(null!);
                }));
            }

            owner._platform.Controller.Present(controller);
        }
    }

    private sealed class MessageHandler : NSObject, IWKScriptMessageHandler
    {
        private readonly WeakReference<IOSWebView> _owner;

        public MessageHandler(IOSWebView owner) => _owner = new WeakReference<IOSWebView>(owner);

        [Export("userContentController:didReceiveScriptMessage:")]
        public void DidReceiveScriptMessage(WKUserContentController userContentController, WKScriptMessage message)
        {
            if (_owner.TryGetTarget(out IOSWebView? owner) && !owner._disposed)
            {
                string text = message.Body?.ToString() ?? string.Empty;
                owner._events.Enqueue(() => owner.OnMessage(text, false, null));
            }
        }
    }

    /// <summary>
    ///  The clipping container: its layer clips the web view to the visible bounding box, a <c>CAShapeLayer</c> mask
    ///  leaves out what covers a non-rectangular visible part, and touches there go to the WinForms-NT view.
    /// </summary>
    private sealed class ClipView : UIView
    {
        private Rectangle[]? _mask;

        public void SetMask(Rectangle[]? mask)
        {
            _mask = mask;
            if (mask is null)
            {
                Layer.Mask = null;
                return;
            }

            CGPath path = new();
            foreach (Rectangle r in mask)
            {
                path.AddRect(new CGRect(r.X, r.Y, r.Width, r.Height));
            }

            Layer.Mask = new CAShapeLayer { Path = path, Frame = Bounds };
        }

        public override UIView? HitTest(CGPoint point, UIEvent? uievent)
        {
            if (_mask is not null)
            {
                bool inside = false;
                foreach (Rectangle r in _mask)
                {
                    inside |= r.Contains((int)point.X, (int)point.Y);
                }

                if (!inside)
                {
                    return null;
                }
            }

            return base.HitTest(point, uievent);
        }
    }
}
