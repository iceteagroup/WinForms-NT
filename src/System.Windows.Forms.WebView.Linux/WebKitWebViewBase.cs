// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.WebKit;

/// <summary>
///  The part of the WebKitGTK 4.1 host that does not depend on how the view is shown: navigation, history, script, the
///  script bridge, settings and the engine events. <see cref="WebKitGtkWebView"/> draws it and gives it its input.
/// </summary>
/// <remarks>
///  The script bridge contract of <see cref="IPlatformWebView"/>: <c>window.__wfntPostMessage</c> posts to the
///  "wfnt" script message handler; <c>window.__wfntSendSync</c> is a <c>prompt()</c> with a marker that the
///  <c>script-dialog</c> signal answers synchronously; <see cref="PostWebMessage"/> calls
///  <c>window.__wfntReceiveMessage</c>. The Tab hand-off is done by a small script that reports Tab on the last
///  (Shift+Tab on the first) focusable element.
/// </remarks>
public abstract unsafe class WebKitWebViewBase : IPlatformWebView
{
    private const string SyncMarker = "__wfnt_sync__";
    private const string MessageHandler = "wfnt";

    internal static readonly string Prelude = WebViewHostScripts.CreatePrelude(
        "window.webkit.messageHandlers.wfnt.postMessage(s);",
        "return window.prompt('" + SyncMarker + "', s);",
        tabHandOff: true);

    private protected GCHandle _self;
    private protected nint _webView;
    private nint _contentManager;
    private readonly List<(string Source, nint Script)> _userScripts = [];
    private bool _loadFailed;
    private bool _canGoBack;
    private bool _canGoForward;
    private protected bool _disposed;
    private bool _postPending;
    private bool _postLoadStarting;
    private int? _postStatus;
    private readonly List<WebViewPermissionRequestedEventArgs> _permissions = [];

    private protected WebKitWebViewBase()
    {
        _self = GCHandle.Alloc(this);
    }

    /// <summary>Connects the engine signals and the script bridge of the view (called by the constructor of the host).</summary>
    private protected void InitializeView(nint webView)
    {
        _webView = webView;
        nint self = GCHandle.ToIntPtr(_self);
        nint settings = WebKitNative.GetSettings(_webView);
        WebKitNative.SettingsSetWriteConsoleMessagesToStdout(settings, false);
        WebKitNative.SettingsSetEnableDeveloperExtras(settings, _devToolsEnabled);

        // navigator.mediaDevices, which some builds of WebKitGTK have off; its requests come with "permission-request".
        WebKitNative.SettingsSetEnableMediaStream(settings, true);

        _contentManager = WebKitNative.GetUserContentManager(_webView);
        WebKitNative.RegisterScriptMessageHandler(_contentManager, MessageHandler);
        AddScriptToExecuteOnDocumentCreated(Prelude);

        GObject.Connect(_contentManager, "script-message-received::" + MessageHandler, (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnScriptMessage, self);
        GObject.Connect(_webView, "decide-policy", (nint)(delegate* unmanaged<nint, nint, int, nint, int>)&OnDecidePolicy, self);
        GObject.Connect(_webView, "load-changed", (nint)(delegate* unmanaged<nint, int, nint, void>)&OnLoadChanged, self);
        GObject.Connect(_webView, "load-failed", (nint)(delegate* unmanaged<nint, int, nint, nint, nint, int>)&OnLoadFailed, self);
        GObject.Connect(_webView, "notify::title", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnTitleChanged, self);
        GObject.Connect(_webView, "notify::uri", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnUriChanged, self);
        GObject.Connect(_webView, "notify::estimated-load-progress", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnProgressChanged, self);
        GObject.Connect(_webView, "mouse-target-changed", (nint)(delegate* unmanaged<nint, nint, uint, nint, void>)&OnMouseTargetChanged, self);
        GObject.Connect(_webView, "context-menu", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, int>)&OnContextMenu, self);
        GObject.Connect(_webView, "permission-request", (nint)(delegate* unmanaged<nint, nint, nint, int>)&OnPermissionRequest, self);
        GObject.Connect(_webView, "script-dialog", (nint)(delegate* unmanaged<nint, nint, nint, int>)&OnScriptDialog, self);
    }

    /// <summary>The engine version.</summary>
    public Version EngineVersion => new((int)WebKitNative.GetMajorVersion(), (int)WebKitNative.GetMinorVersion(), (int)WebKitNative.GetMicroVersion());

    /// <summary>The <c>WebKitWebView</c> (tests).</summary>
    internal nint Handle => _webView;

    private protected static WebKitWebViewBase? From(nint data) => GCHandle.FromIntPtr(data).Target as WebKitWebViewBase;

    // -----------------------------------------------------------------------------------------------------------
    // Placement and focus (the hosts)
    // -----------------------------------------------------------------------------------------------------------

    public abstract void SetBounds(Rectangle bounds);

    public abstract void SetClip(Rectangle[]? visibleRegion);

    public abstract void SetVisible(bool visible);

    public abstract void Focus(WebViewFocusReason reason);

    public abstract bool HasFocus { get; }

    public abstract void ReleaseFocus();

    // -----------------------------------------------------------------------------------------------------------
    // Navigation
    // -----------------------------------------------------------------------------------------------------------

    public void Navigate(Uri uri, byte[]? postData = null, string? headers = null)
    {
        bool http = uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
        if (http && postData is { Length: > 0 })
        {
            // WebKitGTK cannot send a body: libsoup sends the request, the view shows the response (WebKitPost).
            WebViewNavigationStartingEventArgs starting = new(uri);
            NavigationStarting?.Invoke(this, starting);
            if (starting.Cancel || _disposed)
            {
                return;
            }

            _postPending = true;
            ProgressChanged?.Invoke(this, new WebViewProgressChangedEventArgs(10, 100));
            WebKitPost.Start(this, _webView, uri, postData, headers, UserAgent);
            return;
        }

        if (http && !string.IsNullOrWhiteSpace(headers))
        {
            // Extra headers of a GET: the SoupMessageHeaders of the WebKitURIRequest are sent with it.
            nint request = WebKitNative.UriRequestNew(uri.AbsoluteUri);
            nint requestHeaders = WebKitNative.UriRequestGetHttpHeaders(request);
            foreach ((string name, string value) in WebViewHttp.ParseHeaders(headers))
            {
                if (requestHeaders != 0 && !name.Equals("Host", StringComparison.OrdinalIgnoreCase))
                {
                    Soup.MessageHeadersReplace(requestHeaders, name, value);
                }
            }

            WebKitNative.LoadRequest(_webView, request);
            GObject.Unref(request);
            return;
        }

        WebKitNative.LoadUri(_webView, uri.IsFile ? uri.AbsoluteUri : uri.ToString());
    }

    /// <summary>The response of a POST (<see cref="WebKitPost"/>) is loaded at its address.</summary>
    internal void OnPostResponse(nint bytes, string mimeType, string? charset, string address, int status)
    {
        if (_disposed || !_postPending)
        {
            return;
        }

        _postPending = false;

        // NavigationStarting was raised for the POST: the load of its response raises no other.
        _postLoadStarting = true;
        _postStatus = status;
        WebKitNative.LoadBytes(_webView, bytes, mimeType, charset, address);
    }

    /// <summary>The POST failed before any response (DNS, connection, TLS...).</summary>
    internal void OnPostFailed(Uri uri, WebViewErrorKind kind, string message)
    {
        if (_disposed || !_postPending)
        {
            return;
        }

        _postPending = false;
        Guard(() => NavigationCompleted?.Invoke(this, new WebViewNavigationCompletedEventArgs(uri, false, 0, message, kind)));
    }

    public void NavigateToString(string html) => WebKitNative.LoadHtml(_webView, html, null);

    public bool CanGoBack => WebKitNative.CanGoBack(_webView);

    public bool CanGoForward => WebKitNative.CanGoForward(_webView);

    public void GoBack() => WebKitNative.GoBack(_webView);

    public void GoForward() => WebKitNative.GoForward(_webView);

    public void Reload() => WebKitNative.Reload(_webView);

    public void Stop()
    {
        if (_postPending)
        {
            // The response of the POST will be dropped.
            _postPending = false;
            NavigationCompleted?.Invoke(this, new WebViewNavigationCompletedEventArgs(Source, false, 0, "Navigation stopped", WebViewErrorKind.OperationCanceled));
        }

        WebKitNative.StopLoading(_webView);
    }

    public Uri? Source
    {
        get
        {
            string? uri = Marshal.PtrToStringUTF8(WebKitNative.GetUri(_webView));
            return string.IsNullOrEmpty(uri) ? null : Uri.TryCreate(uri, UriKind.Absolute, out Uri? result) ? result : null;
        }
    }

    public string DocumentTitle => Marshal.PtrToStringUTF8(WebKitNative.GetTitle(_webView)) ?? string.Empty;

    public bool IsLoading => WebKitNative.IsLoading(_webView);

    // -----------------------------------------------------------------------------------------------------------
    // Script
    // -----------------------------------------------------------------------------------------------------------

    public Task<string> ExecuteScriptAsync(string script)
    {
        TaskCompletionSource<string> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_disposed)
        {
            completion.SetException(new ObjectDisposedException(nameof(WebKitWebViewBase)));
            return completion.Task;
        }

        GCHandle state = GCHandle.Alloc((this, completion));
        WebKitNative.EvaluateJavascript(_webView, script, -1, null, null, 0, (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnScriptFinished, GCHandle.ToIntPtr(state));
        return completion.Task;
    }

    [UnmanagedCallersOnly]
    private static void OnScriptFinished(nint source, nint result, nint data)
    {
        GCHandle state = GCHandle.FromIntPtr(data);
        (WebKitWebViewBase view, TaskCompletionSource<string> completion) = ((WebKitWebViewBase, TaskCompletionSource<string>))state.Target!;
        state.Free();
        nint error = 0;
        nint value = WebKitNative.EvaluateJavascriptFinish(source, result, &error);
        if (value == 0)
        {
            completion.SetException(new InvalidOperationException(GLib.ErrorMessage(error)));
            GLib.ErrorFree(error);
            return;
        }

        string json = Jsc.ValueIsUndefined(value) ? "null" : GLib.TakeString(Jsc.ValueToJson(value, 0)) ?? "null";
        GObject.Unref(value);
        completion.SetResult(json);
    }

    public void AddScriptToExecuteOnDocumentCreated(string script)
    {
        nint userScript = WebKitNative.UserScriptNew(script, WebKitNative.InjectTopFrame, WebKitNative.InjectAtDocumentStart, 0, 0);
        WebKitNative.AddScript(_contentManager, userScript);

        // The reference is kept for RemoveScriptToExecuteOnDocumentCreated (released with the view).
        _userScripts.Add((script, userScript));
    }

    public bool RemoveScriptToExecuteOnDocumentCreated(string script)
    {
        int index = _userScripts.FindIndex(s => s.Source == script);
        if (index >= 0)
        {
            nint userScript = _userScripts[index].Script;
            _userScripts.RemoveAt(index);
            WebKitNative.RemoveScript(_contentManager, userScript);
            WebKitNative.UserScriptUnref(userScript);
        }

        return true;
    }

    public void PostWebMessage(string message)
        => _ = ExecuteScriptAsync(WebViewHostScripts.ReceiveMessageScript(message));

    // -----------------------------------------------------------------------------------------------------------
    // Capture and settings
    // -----------------------------------------------------------------------------------------------------------

    public abstract Task<Bitmap?> CaptureAsync();

    public double ZoomFactor
    {
        get => _zoom;
        set
        {
            _zoom = value;
            WebKitNative.SetZoomLevel(_webView, _zoom * _scale);
        }
    }

    private double _zoom = 1;
    private protected double _scale = 1;

    /// <summary>The scale of the window: the view has the size in device pixels, and WebKit's zoom makes a CSS pixel a logical unit.</summary>
    private protected void SetScale(double scale)
    {
        _scale = scale;
        WebKitNative.SetZoomLevel(_webView, _zoom * _scale);
    }

    public string? UserAgent
    {
        get => Marshal.PtrToStringUTF8(WebKitNative.SettingsGetUserAgent(WebKitNative.GetSettings(_webView)));
        set => WebKitNative.SettingsSetUserAgent(WebKitNative.GetSettings(_webView), string.IsNullOrEmpty(value) ? null : value);
    }

    public bool ScriptErrorsSuppressed { get; set; }

    /// <summary>The developer tools are on by default, as in Microsoft's WebView2 (<c>CoreWebView2Settings.AreDevToolsEnabled</c>).</summary>
    internal const bool DefaultDevToolsEnabled = true;

    private bool _devToolsEnabled = DefaultDevToolsEnabled;

    /// <summary>
    ///  WebKit's developer extras (<c>webkit_settings_set_enable_developer_extras</c>): the Web Inspector, with "Inspect
    ///  Element" in the context menu.
    /// </summary>
    public bool DevToolsEnabled
    {
        get => _devToolsEnabled;
        set
        {
            _devToolsEnabled = value;
            if (_webView != 0 && !_disposed)
            {
                WebKitNative.SettingsSetEnableDeveloperExtras(WebKitNative.GetSettings(_webView), value);
            }
        }
    }

    /// <summary>Opens the Web Inspector in its own window.</summary>
    public abstract void OpenDevTools();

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

    // The control has the focus and the keys: it gives them to the page, after the form's shortcuts.
    public event EventHandler? GotFocus
    {
        add { }
        remove { }
    }

    public event EventHandler<WebViewFocusLeavingEventArgs>? FocusLeaving;

    public event EventHandler<WebViewContextMenuRequestedEventArgs>? ContextMenuRequested;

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

    public event EventHandler<WebViewPermissionRequestedEventArgs>? PermissionRequested;

    [UnmanagedCallersOnly]
    private static int OnPermissionRequest(nint webView, nint request, nint data)
    {
        if (From(data) is not { } self || self.PermissionRequested is not { } handler)
        {
            // Not handled: WebKit's default.
            return 0;
        }

        Guard(() =>
        {
            string? type = GObject.TypeName(request);

            // WebKit asks for the clipboard only in a user gesture, and does not tell for the others.
            bool clipboard = type == "WebKitClipboardPermissionRequest";
            IReadOnlyList<WebViewPermissionKind> kinds = type switch
            {
                // The class exists since WebKitGTK 2.42; earlier versions refuse the page without asking.
                "WebKitClipboardPermissionRequest" => [WebViewPermissionKind.ClipboardRead],
                "WebKitGeolocationPermissionRequest" => [WebViewPermissionKind.Geolocation],
                "WebKitNotificationPermissionRequest" => [WebViewPermissionKind.Notifications],
                "WebKitUserMediaPermissionRequest" => MediaKinds(request),
                _ => [WebViewPermissionKind.Unknown],
            };

            GObject.Ref(request);
            WebViewPermissionRequestedEventArgs? args = null;
            args = new(kinds, self.Source, clipboard, (allow, _) =>
            {
                self._permissions.Remove(args!);

                // WebKit's own defaults: a page may lock the pointer, and nothing else.
                if (allow ?? type == "WebKitPointerLockPermissionRequest")
                {
                    WebKitNative.PermissionRequestAllow(request);
                }
                else
                {
                    WebKitNative.PermissionRequestDeny(request);
                }

                GObject.Unref(request);
            });
            self._permissions.Add(args);
            handler(self, args);
        });
        return 1;
    }

    /// <summary>What a <c>getUserMedia</c> asks for: one request for both the microphone and the camera, or neither for the screen.</summary>
    private static IReadOnlyList<WebViewPermissionKind> MediaKinds(nint request)
        => (WebKitNative.UserMediaIsForAudio(request), WebKitNative.UserMediaIsForVideo(request)) switch
        {
            (true, true) => [WebViewPermissionKind.Microphone, WebViewPermissionKind.Camera],
            (true, false) => [WebViewPermissionKind.Microphone],
            (false, true) => [WebViewPermissionKind.Camera],
            _ => [WebViewPermissionKind.Unknown],
        };

    private static Uri? ToUri(nint text)
    {
        string? uri = Marshal.PtrToStringUTF8(text);
        return string.IsNullOrEmpty(uri) ? null : Uri.TryCreate(uri, UriKind.Absolute, out Uri? result) ? result : null;
    }

    private protected static void Guard(Action action)
    {
        // Exceptions must not unwind through native frames.
        try
        {
            action();
        }
        catch (Exception ex)
        {
            WebKitGtk.ReportException(ex);
        }
    }

    [UnmanagedCallersOnly]
    private static int OnDecidePolicy(nint webView, nint decision, int type, nint data)
    {
        if (From(data) is not { } self)
        {
            return 0;
        }

        int handled = 0;
        Guard(() =>
        {
            if (type == WebKitNative.PolicyNavigationAction || type == WebKitNative.PolicyNewWindowAction)
            {
                nint action = WebKitNative.NavigationPolicyDecisionGetNavigationAction(decision);
                Uri? uri = ToUri(WebKitNative.UriRequestGetUri(WebKitNative.NavigationActionGetRequest(action)));
                bool user = WebKitNative.NavigationActionIsUserGesture(action);
                if (type == WebKitNative.PolicyNewWindowAction)
                {
                    WebViewNewWindowRequestedEventArgs e = new(uri, user);
                    self.NewWindowRequested?.Invoke(self, e);
                    WebKitNative.PolicyDecisionIgnore(decision);
                    handled = 1;
                    if (!e.Cancel && uri is not null)
                    {
                        // No separate windows: the page opens in this view.
                        WebKitNative.LoadUri(self._webView, uri.AbsoluteUri);
                    }

                    return;
                }

                if (self._postLoadStarting)
                {
                    // The load of a POST response (OnPostResponse): its NavigationStarting was raised for the POST.
                    self._postLoadStarting = false;
                    self._loadFailed = false;
                    return;
                }

                // Another navigation replaces a POST that has no response yet.
                self._postPending = false;
                string? frame = Marshal.PtrToStringUTF8(WebKitNative.NavigationActionGetFrameName(action));
                WebViewNavigationStartingEventArgs starting = new(uri, user, WebKitNative.NavigationActionIsRedirect(action), frame);
                self.NavigationStarting?.Invoke(self, starting);
                if (starting.Cancel)
                {
                    WebKitNative.PolicyDecisionIgnore(decision);
                    handled = 1;
                }
                else
                {
                    self._loadFailed = false;
                }
            }
            else if (type == WebKitNative.PolicyResponse && !WebKitNative.ResponsePolicyDecisionIsMimeTypeSupported(decision))
            {
                Uri? uri = ToUri(WebKitNative.UriRequestGetUri(WebKitNative.ResponsePolicyDecisionGetRequest(decision)));
                WebViewNavigationStartingEventArgs e = new(uri);
                self.DownloadStarting?.Invoke(self, e);
                if (e.Cancel)
                {
                    WebKitNative.PolicyDecisionIgnore(decision);
                }
                else
                {
                    WebKitNative.PolicyDecisionDownload(decision);
                }

                handled = 1;
            }
        });

        return handled;
    }

    [UnmanagedCallersOnly]
    private static void OnLoadChanged(nint webView, int loadEvent, nint data)
    {
        if (From(data) is not { } self)
        {
            return;
        }

        Guard(() =>
        {
            Uri? uri = self.Source;
            if (loadEvent == WebKitNative.LoadCommitted)
            {
                self.NavigationCommitted?.Invoke(self, new WebViewNavigationEventArgs(uri));
                self.CheckHistory();
            }
            else if (loadEvent == WebKitNative.LoadFinished)
            {
                self.CheckHistory();
                int status = self._postStatus ?? self.MainResourceStatusCode();
                self._postStatus = null;
                self.NavigationCompleted?.Invoke(self, new WebViewNavigationCompletedEventArgs(uri, !self._loadFailed, status));
                self._loadFailed = false;
            }
        });
    }

    /// <summary>The HTTP status of the main resource of the current document (0 when unknown: file, about:blank, string).</summary>
    private int MainResourceStatusCode()
    {
        nint resource = WebKitNative.GetMainResource(_webView);
        nint response = resource == 0 ? 0 : WebKitNative.WebResourceGetResponse(resource);
        return response == 0 ? 0 : (int)WebKitNative.UriResponseGetStatusCode(response);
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

    [UnmanagedCallersOnly]
    private static int OnLoadFailed(nint webView, int loadEvent, nint failingUri, nint error, nint data)
    {
        if (From(data) is { } self)
        {
            self._loadFailed = true;
        }

        return 0;
    }

    [UnmanagedCallersOnly]
    private static void OnTitleChanged(nint obj, nint spec, nint data)
    {
        if (From(data) is { } self)
        {
            Guard(() => self.DocumentTitleChanged?.Invoke(self, EventArgs.Empty));
        }
    }

    [UnmanagedCallersOnly]
    private static void OnUriChanged(nint obj, nint spec, nint data)
    {
        if (From(data) is { } self)
        {
            Guard(() => self.SourceChanged?.Invoke(self, EventArgs.Empty));
        }
    }

    [UnmanagedCallersOnly]
    private static void OnProgressChanged(nint obj, nint spec, nint data)
    {
        if (From(data) is { } self)
        {
            long progress = (long)Math.Round(WebKitNative.GetEstimatedLoadProgress(self._webView) * 100);
            Guard(() => self.ProgressChanged?.Invoke(self, new WebViewProgressChangedEventArgs(progress, 100)));
        }
    }

    [UnmanagedCallersOnly]
    private static void OnMouseTargetChanged(nint webView, nint hitTest, uint modifiers, nint data)
    {
        if (From(data) is { } self)
        {
            string text = Marshal.PtrToStringUTF8(WebKitNative.HitTestResultGetLinkUri(hitTest)) ?? string.Empty;
            Guard(() =>
            {
                self.OnPointerTarget(WebKitNative.HitTestResultIsLink(hitTest), WebKitNative.HitTestResultIsEditable(hitTest));
                self.StatusTextChanged?.Invoke(self, new WebViewStatusTextChangedEventArgs(text));
            });
        }
    }

    /// <summary>The element under the pointer changed.</summary>
    private protected abstract void OnPointerTarget(bool link, bool editable);

    /// <summary>Where the context menu was asked for, in view coordinates; (-1, -1) from the keyboard.</summary>
    private protected abstract Point ContextMenuLocation { get; }

    /// <summary>Shows the page's context menu (a WebKitContextMenu and its WebKitHitTestResult, valid during the call).</summary>
    private protected abstract void ShowContextMenu(nint menu, nint hitTest, Point location);

    /// <summary>Shows a dialog of the page; <paramref name="complete"/> gets the answer, now or later.</summary>
    private protected abstract void ShowScriptDialog(WebViewScriptDialogKind kind, string message, string defaultText, Action<bool, string> complete);

    /// <summary>A page opens in a new window (a context menu item): as a link with a target.</summary>
    private protected void RequestNewWindow(string address)
    {
        Uri? uri = Uri.TryCreate(address, UriKind.Absolute, out Uri? result) ? result : null;
        WebViewNewWindowRequestedEventArgs e = new(uri, isUserInitiated: true);
        NewWindowRequested?.Invoke(this, e);
        if (!e.Cancel && uri is not null)
        {
            // No separate windows: the page opens in this view.
            WebKitNative.LoadUri(_webView, uri.AbsoluteUri);
        }
    }

    [UnmanagedCallersOnly]
    private static int OnContextMenu(nint webView, nint menu, nint gdkEvent, nint hitTest, nint data)
    {
        if (From(data) is { } self)
        {
            Guard(() =>
            {
                WebViewContextMenuRequestedEventArgs e = new(self.ContextMenuLocation);
                self.ContextMenuRequested?.Invoke(self, e);
                if (!e.Cancel && !self._disposed)
                {
                    self.ShowContextMenu(menu, hitTest, e.Location);
                }
            });
        }

        // Never GTK's own menu: it would open relative to the offscreen window.
        return 1;
    }

    [UnmanagedCallersOnly]
    private static int OnScriptDialog(nint webView, nint dialog, nint data)
    {
        if (From(data) is not { } self)
        {
            return 0;
        }

        int type = WebKitNative.ScriptDialogGetDialogType(dialog);
        string message = Marshal.PtrToStringUTF8(WebKitNative.ScriptDialogGetMessage(dialog)) ?? string.Empty;
        string defaultText = type == WebKitNative.ScriptDialogPrompt
            ? Marshal.PtrToStringUTF8(WebKitNative.ScriptDialogPromptGetDefaultText(dialog)) ?? string.Empty
            : string.Empty;
        if (type != WebKitNative.ScriptDialogPrompt || message != SyncMarker)
        {
            // WebKit's own dialog is a GTK widget inside the offscreen view: the control shows one instead. The page waits
            // until the dialog is closed.
            WebKitNative.ScriptDialogRef(dialog);
            Guard(() => self.ShowScriptDialog((WebViewScriptDialogKind)type, message, defaultText, (accepted, text) =>
            {
                if (type == WebKitNative.ScriptDialogPrompt)
                {
                    if (accepted)
                    {
                        WebKitNative.ScriptDialogPromptSetText(dialog, text);
                    }
                }
                else if (type != WebKitNative.ScriptDialogAlert)
                {
                    WebKitNative.ScriptDialogConfirmSetConfirmed(dialog, accepted);
                }

                WebKitNative.ScriptDialogClose(dialog);
                WebKitNative.ScriptDialogUnref(dialog);
            }));
            return 1;
        }

        // window.__wfntSendSync: the page waits for the answer.
        string reply = "{}";
        Guard(() =>
        {
            WebMessageReceivedEventArgs e = new(defaultText, isSynchronous: true);
            self.WebMessageReceived?.Invoke(self, e);
            reply = e.Reply ?? "{}";
        });

        WebKitNative.ScriptDialogPromptSetText(dialog, reply);
        return 1;
    }

    [UnmanagedCallersOnly]
    private static void OnScriptMessage(nint manager, nint result, nint data)
    {
        if (From(data) is not { } self)
        {
            return;
        }

        string message = GLib.TakeString(Jsc.ValueToString(WebKitNative.JavascriptResultGetJsValue(result))) ?? string.Empty;
        Guard(() =>
        {
            if (WebViewHostScripts.TryParseHostMessage(message, out WebViewHostMessage host))
            {
                if (host.Kind == WebViewHostMessageKind.FocusLeaving)
                {
                    self.FocusLeaving?.Invoke(self, new WebViewFocusLeavingEventArgs(host.Forward));
                }

                return;
            }

            self.WebMessageReceived?.Invoke(self, new WebMessageReceivedEventArgs(message));
        });
    }

    /// <summary>Disposes the native objects of the host (the view is disconnected from the base already).</summary>
    private protected abstract void DisposeHost();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        nint self = GCHandle.ToIntPtr(_self);
        GObject.SignalHandlersDisconnectMatched(_webView, GObject.SignalMatchData, 0, 0, 0, 0, self);
        GObject.SignalHandlersDisconnectMatched(_contentManager, GObject.SignalMatchData, 0, 0, 0, 0, self);
        foreach ((string _, nint userScript) in _userScripts)
        {
            WebKitNative.UserScriptUnref(userScript);
        }

        _userScripts.Clear();
        foreach (WebViewPermissionRequestedEventArgs permission in _permissions.ToArray())
        {
            permission.Decide(false);
        }

        DisposeHost();
        _webView = 0;
        _self.Free();
    }
}
