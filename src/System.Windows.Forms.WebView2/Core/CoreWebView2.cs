// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Text.Json;
using System.Windows.Forms;
using System.Windows.Forms.Platform;

namespace Microsoft.Web.WebView2.Core;

/// <summary>
///  The web content of a <c>WebView2</c> control: navigation, scripts, web messages, host objects, settings and events,
///  as Microsoft's <c>CoreWebView2</c>, on the engine of the platform (<see cref="IPlatformWebView"/>).
/// </summary>
/// <remarks>
///  <para>
///   An instance belongs to one <c>WebView2</c> control and lives until the control is disposed. The engine view
///   underneath can change (the control moved to another form): the scripts, host objects and settings are given to the
///   new view and the current page is loaded again.
///  </para>
///  <para>
///   All members are called on the UI thread; all events are raised on it.
///  </para>
/// </remarks>
public class CoreWebView2
{
    private readonly Control _owner;
    private readonly List<(string Id, string Script)> _scripts = [];
    private readonly Dictionary<string, object> _hostObjects = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _virtualHosts = new(StringComparer.OrdinalIgnoreCase);
    private IPlatformWebView? _view;
    private int _nextScriptId;
    private ulong _navigationId;
    private bool _navigationPending;
    private CoreWebView2NavigationKind _nextKind = CoreWebView2NavigationKind.NewDocument;
    private Uri? _redirecting;
    private Uri? _pendingUri;
    private string? _pendingHtml;
    private bool _closed;

    internal CoreWebView2(Control owner, CoreWebView2Environment environment)
    {
        _owner = owner;
        Environment = environment;
        Settings = new CoreWebView2Settings(this);
    }

    /// <summary>The environment the control was initialized with.</summary>
    public CoreWebView2Environment Environment { get; }

    public CoreWebView2Settings Settings { get; }

    /// <summary>The engine view (tests, diagnostics), or <see langword="null"/> while the control is not in a window.</summary>
    internal IPlatformWebView? PlatformWebView => _view;

    // ---------------------------------------------------------------------------------------------------------
    // State
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The address of the current document (<c>about:blank</c> before the first navigation).</summary>
    public string Source
    {
        get
        {
            Uri? source = _view?.Source ?? _pendingUri;
            if (source is null)
            {
                return "about:blank";
            }

            return (MapFromFile(source) ?? source).AbsoluteUri;
        }
    }

    public string DocumentTitle => _view?.DocumentTitle ?? string.Empty;

    public bool CanGoBack => _view?.CanGoBack ?? false;

    public bool CanGoForward => _view?.CanGoForward ?? false;

    /// <summary>The text of the status bar (the address of the link under the mouse).</summary>
    public string StatusBarText { get; private set; } = string.Empty;

    /// <summary>0: the engines of WinForms-NT do not expose their process.</summary>
    public uint BrowserProcessId => 0;

    public bool IsSuspended => false;

    /// <summary>Kept (the engines are not muted from the host).</summary>
    public bool IsMuted { get; set; }

    public bool IsDocumentPlayingAudio => false;

    public bool ContainsFullScreenElement => false;

    public string FaviconUri => string.Empty;

    // ---------------------------------------------------------------------------------------------------------
    // Navigation
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Navigates to <paramref name="uri"/> (an absolute address).</summary>
    /// <exception cref="ArgumentException">The address is not an absolute URI.</exception>
    public void Navigate(string uri)
    {
        ThrowIfClosed();
        ArgumentNullException.ThrowIfNull(uri);
        if (!System.Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed))
        {
            throw new ArgumentException($"'{uri}' is not an absolute URI.", nameof(uri));
        }

        Navigate(parsed);
    }

    internal void Navigate(Uri uri)
    {
        _nextKind = CoreWebView2NavigationKind.NewDocument;
        if (_view is not { } view)
        {
            _pendingUri = uri;
            _pendingHtml = null;
            return;
        }

        view.Navigate(MapToFile(uri) ?? uri);
    }

    /// <summary>Loads <paramref name="htmlContent"/> as a document (its address is <c>about:blank</c>).</summary>
    public void NavigateToString(string htmlContent)
    {
        ThrowIfClosed();
        ArgumentNullException.ThrowIfNull(htmlContent);
        _nextKind = CoreWebView2NavigationKind.NewDocument;
        if (_view is not { } view)
        {
            _pendingHtml = htmlContent;
            _pendingUri = null;
            return;
        }

        view.NavigateToString(htmlContent);
    }

    public void GoBack()
    {
        ThrowIfClosed();
        if (_view is { CanGoBack: true } view)
        {
            _nextKind = CoreWebView2NavigationKind.BackOrForward;
            view.GoBack();
        }
    }

    public void GoForward()
    {
        ThrowIfClosed();
        if (_view is { CanGoForward: true } view)
        {
            _nextKind = CoreWebView2NavigationKind.BackOrForward;
            view.GoForward();
        }
    }

    public void Reload()
    {
        ThrowIfClosed();
        if (_view is { } view)
        {
            _nextKind = CoreWebView2NavigationKind.Reload;
            view.Reload();
        }
    }

    public void Stop()
    {
        ThrowIfClosed();
        _view?.Stop();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Script
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Runs <paramref name="javaScript"/> in the current document. The result is the value of the script as JSON
    ///  (<c>null</c> for <c>undefined</c>, a function, or when the script threw), as with Microsoft's WebView2.
    /// </summary>
    public Task<string> ExecuteScriptAsync(string javaScript)
    {
        ThrowIfClosed();
        ArgumentNullException.ThrowIfNull(javaScript);
        IPlatformWebView view = _view ?? throw new InvalidOperationException("The WebView2 control is not shown in a window: scripts cannot run.");
        Task<string> task;
        try
        {
            task = view.ExecuteScriptAsync(javaScript);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Task.FromResult("null");
        }

        return task.ContinueWith(
            t => t.IsCompletedSuccessfully ? t.Result ?? "null" : "null",
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary>Adds a script that runs in every new document before its own scripts. Returns the id of the script.</summary>
    public Task<string> AddScriptToExecuteOnDocumentCreatedAsync(string javaScript)
    {
        ThrowIfClosed();
        ArgumentNullException.ThrowIfNull(javaScript);
        string id = (++_nextScriptId).ToString(System.Globalization.CultureInfo.InvariantCulture);
        _scripts.Add((id, javaScript));
        _view?.AddScriptToExecuteOnDocumentCreated(javaScript);
        return Task.FromResult(id);
    }

    /// <summary>Removes a script added with <see cref="AddScriptToExecuteOnDocumentCreatedAsync"/>: the next documents no longer get it.</summary>
    public void RemoveScriptToExecuteOnDocumentCreated(string id)
    {
        ThrowIfClosed();
        int index = _scripts.FindIndex(s => s.Id == id);
        if (index < 0)
        {
            return;
        }

        string script = _scripts[index].Script;
        _scripts.RemoveAt(index);
        _view?.RemoveScriptToExecuteOnDocumentCreated(script);
    }

    /// <summary>Sends a message to the page: <c>chrome.webview</c> raises <c>message</c> with the parsed value as <c>data</c>.</summary>
    /// <exception cref="ArgumentException"><paramref name="webMessageAsJson"/> is not valid JSON.</exception>
    public void PostWebMessageAsJson(string webMessageAsJson)
    {
        ThrowIfClosed();
        ArgumentNullException.ThrowIfNull(webMessageAsJson);
        try
        {
            using JsonDocument document = JsonDocument.Parse(webMessageAsJson);
        }
        catch (JsonException ex)
        {
            throw new ArgumentException("The web message is not valid JSON.", nameof(webMessageAsJson), ex);
        }

        if (Settings.IsWebMessageEnabled)
        {
            _view?.PostWebMessage(WebView2PageScript.JsonMessage(webMessageAsJson));
        }
    }

    /// <summary>Sends a string to the page: <c>chrome.webview</c> raises <c>message</c> with the string as <c>data</c>.</summary>
    public void PostWebMessageAsString(string webMessageAsString)
    {
        ThrowIfClosed();
        ArgumentNullException.ThrowIfNull(webMessageAsString);
        if (Settings.IsWebMessageEnabled)
        {
            _view?.PostWebMessage(WebView2PageScript.StringMessage(webMessageAsString));
        }
    }

    /// <summary>
    ///  Makes <paramref name="rawObject"/> reachable from page script as <c>chrome.webview.hostObjects.&lt;name&gt;</c>
    ///  (asynchronous proxy: methods and property reads return promises) and
    ///  <c>chrome.webview.hostObjects.sync.&lt;name&gt;</c> (synchronous, on the engines that can answer the page
    ///  synchronously). Public methods and properties are found by reflection; arguments and results are converted
    ///  through JSON (other objects are not given to the page as proxies).
    /// </summary>
    public void AddHostObjectToScript(string name, object rawObject)
    {
        ThrowIfClosed();
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(rawObject);
        _hostObjects[name] = rawObject;
    }

    public void RemoveHostObjectFromScript(string name)
    {
        ThrowIfClosed();
        _hostObjects.Remove(name);
    }

    /// <summary>Takes a picture of the visible page and writes it to <paramref name="imageStream"/>.</summary>
    /// <exception cref="NotSupportedException">The engine cannot take pictures.</exception>
    public async Task CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat imageFormat, Stream imageStream)
    {
        ThrowIfClosed();
        ArgumentNullException.ThrowIfNull(imageStream);
        IPlatformWebView view = _view ?? throw new InvalidOperationException("The WebView2 control is not shown in a window.");
        using Bitmap bitmap = await view.CaptureAsync().ConfigureAwait(true)
            ?? throw new NotSupportedException("The web engine of this platform cannot capture its content.");
        bitmap.Save(imageStream, imageFormat == CoreWebView2CapturePreviewImageFormat.Jpeg ? ImageFormat.Jpeg : ImageFormat.Png);
    }

    /// <summary>
    ///  Serves the files of <paramref name="folderPath"/> under <c>http(s)://<paramref name="hostName"/>/</c>: navigations
    ///  to the host load the files (as <c>file:</c> documents, see docs/WEBVIEW2.md for the differences with Edge).
    /// </summary>
    public void SetVirtualHostNameToFolderMapping(string hostName, string folderPath, CoreWebView2HostResourceAccessKind accessKind)
    {
        ThrowIfClosed();
        ArgumentException.ThrowIfNullOrEmpty(hostName);
        ArgumentException.ThrowIfNullOrEmpty(folderPath);
        _virtualHosts[hostName] = Path.GetFullPath(folderPath);
    }

    public void ClearVirtualHostNameToFolderMapping(string hostName)
    {
        ThrowIfClosed();
        _virtualHosts.Remove(hostName);
    }

    /// <summary>Opens the print dialog of the page (<c>window.print()</c>).</summary>
    public void ShowPrintUI()
    {
        ThrowIfClosed();
        _ = _view?.ExecuteScriptAsync("window.print()");
    }

    /// <summary>
    ///  Opens the developer tools of the engine for the current document in their own window (nothing when they are
    ///  open already): Edge's DevTools on Windows, the Web Inspector of WebKitGTK on Linux. Not supported on macOS
    ///  (WKWebView has no API for it: Safari's Develop menu attaches to the page): there the standard error says so once (docs/WEBVIEW2.md).
    /// </summary>
    public void OpenDevToolsWindow()
    {
        ThrowIfClosed();
        _view?.OpenDevTools();
    }

    /// <summary>Not supported (Chrome DevTools protocol of Edge).</summary>
    public Task<string> CallDevToolsProtocolMethodAsync(string methodName, string parametersAsJson)
        => throw new NotSupportedException("The Chrome DevTools protocol is not available on the web engines of WinForms-NT.");

    /// <summary>Returns <see langword="false"/>: the engines are not suspended by the host.</summary>
    public Task<bool> TrySuspendAsync() => Task.FromResult(false);

    public void Resume()
    {
    }

    // ---------------------------------------------------------------------------------------------------------
    // Events
    // ---------------------------------------------------------------------------------------------------------

    public event EventHandler<CoreWebView2NavigationStartingEventArgs>? NavigationStarting;

    public event EventHandler<CoreWebView2ContentLoadingEventArgs>? ContentLoading;

    public event EventHandler<CoreWebView2SourceChangedEventArgs>? SourceChanged;

    public event EventHandler<object>? HistoryChanged;

    public event EventHandler<CoreWebView2NavigationCompletedEventArgs>? NavigationCompleted;

    public event EventHandler<CoreWebView2DOMContentLoadedEventArgs>? DOMContentLoaded;

    public event EventHandler<object>? DocumentTitleChanged;

    public event EventHandler<CoreWebView2WebMessageReceivedEventArgs>? WebMessageReceived;

    public event EventHandler<CoreWebView2NewWindowRequestedEventArgs>? NewWindowRequested;

    public event EventHandler<CoreWebView2ContextMenuRequestedEventArgs>? ContextMenuRequested;

    public event EventHandler<object>? StatusBarTextChanged;

    /// <summary>The page called <c>window.close()</c>.</summary>
    public event EventHandler<object>? WindowCloseRequested;

    /// <summary>
    ///  The page asks for the microphone, the camera, the clipboard or another permission. Raised on the UI thread; see
    ///  docs/WEBVIEW2.md (Permissions) for what each engine forwards.
    /// </summary>
    public event EventHandler<CoreWebView2PermissionRequestedEventArgs>? PermissionRequested;

    /// <summary>Never raised: the engines of WinForms-NT do not report their process failures.</summary>
    public event EventHandler<CoreWebView2ProcessFailedEventArgs>? ProcessFailed
    {
        add { }
        remove { }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Engine view
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Connects an engine view (the control got a window): scripts, settings, events, then the pending page.</summary>
    internal void Attach(IPlatformWebView view)
    {
        _view = view;
        Environment.ReportEngineVersion(view.EngineVersion);
        view.AddScriptToExecuteOnDocumentCreated(WebView2PageScript.Script);
        foreach ((string _, string script) in _scripts)
        {
            view.AddScriptToExecuteOnDocumentCreated(script);
        }

        if (Settings.CustomUserAgent is { } userAgent)
        {
            view.UserAgent = userAgent;
        }

        // Always given: the engine's own default is the one of WebBrowser (no developer tools without a debugger),
        // while Microsoft's WebView2 enables them by default.
        view.DevToolsEnabled = Settings.AreDevToolsEnabled;

        view.NavigationStarting += OnViewNavigationStarting;
        view.NavigationCommitted += OnViewNavigationCommitted;
        view.NavigationCompleted += OnViewNavigationCompleted;
        view.SourceChanged += OnViewSourceChanged;
        view.DocumentTitleChanged += OnViewDocumentTitleChanged;
        view.HistoryChanged += OnViewHistoryChanged;
        view.NewWindowRequested += OnViewNewWindowRequested;
        view.StatusTextChanged += OnViewStatusTextChanged;
        view.WebMessageReceived += OnViewWebMessageReceived;
        view.ContextMenuRequested += OnViewContextMenuRequested;
        view.PermissionRequested += OnViewPermissionRequested;
    }

    /// <summary>Runs the navigation requested while no view was connected (or the page of the previous view).</summary>
    internal void RunPendingNavigation()
    {
        if (_view is not { } view)
        {
            return;
        }

        if (_pendingHtml is { } html)
        {
            _pendingHtml = null;
            view.NavigateToString(html);
        }
        else if (_pendingUri is { } uri)
        {
            _pendingUri = null;
            view.Navigate(MapToFile(uri) ?? uri);
        }
    }

    /// <summary>Disconnects the engine view (it is about to be disposed): its page is loaded again by the next view.</summary>
    internal void Detach(IPlatformWebView view)
    {
        if (_view != view)
        {
            return;
        }

        if (view.Source is { } source && source.AbsoluteUri != "about:blank")
        {
            _pendingUri ??= MapFromFile(source) ?? source;
        }

        view.NavigationStarting -= OnViewNavigationStarting;
        view.NavigationCommitted -= OnViewNavigationCommitted;
        view.NavigationCompleted -= OnViewNavigationCompleted;
        view.SourceChanged -= OnViewSourceChanged;
        view.DocumentTitleChanged -= OnViewDocumentTitleChanged;
        view.HistoryChanged -= OnViewHistoryChanged;
        view.NewWindowRequested -= OnViewNewWindowRequested;
        view.StatusTextChanged -= OnViewStatusTextChanged;
        view.WebMessageReceived -= OnViewWebMessageReceived;
        view.ContextMenuRequested -= OnViewContextMenuRequested;
        view.PermissionRequested -= OnViewPermissionRequested;
        _view = null;
        _navigationPending = false;
    }

    /// <summary>The control was disposed: every member throws from now on.</summary>
    internal void Close()
    {
        if (_view is { } view)
        {
            Detach(view);
        }

        _pendingUri = null;
        _pendingHtml = null;
        _closed = true;
    }

    internal bool IsClosed => _closed;

    internal string? EngineUserAgent => _view?.UserAgent;

    internal void ApplyUserAgent(string? userAgent)
    {
        if (_view is { } view)
        {
            view.UserAgent = userAgent;
        }
    }

    internal void ApplyDevToolsEnabled(bool enabled)
    {
        if (_view is { } view)
        {
            view.DevToolsEnabled = enabled;
        }
    }

    private void ThrowIfClosed()
    {
        if (_closed)
        {
            throw new InvalidOperationException("The CoreWebView2 is no longer valid: its WebView2 control was disposed.");
        }
    }

    /// <summary>Runs <paramref name="action"/> after the current engine callback (on the UI thread).</summary>
    private void Post(Action action)
    {
        if (_owner.IsHandleCreated && !_owner.IsDisposed)
        {
            _owner.BeginInvoke(action);
        }
        else
        {
            action();
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Engine events
    // ---------------------------------------------------------------------------------------------------------

    // Posted: a handler may show a dialog, whose message loop must not run inside the engine's callback.
    private void OnViewPermissionRequested(object? sender, WebViewPermissionRequestedEventArgs e) => Post(() => AskPermission(e, 0, true));

    /// <summary>Raises the event for one of the permissions of a request; the next one follows when it is allowed.</summary>
    private void AskPermission(WebViewPermissionRequestedEventArgs e, int index, bool remember)
    {
        if (e.IsDecided)
        {
            // The view was closed (or its window recreated) in the meantime.
            return;
        }

        if (PermissionRequested is not { } handler)
        {
            e.Decide(null);
            return;
        }

        string uri = e.Uri is { } page ? OriginOf(MapFromFile(page) ?? page) : string.Empty;
        CoreWebView2PermissionRequestedEventArgs args = new(uri, (CoreWebView2PermissionKind)(int)e.Kinds[index], e.IsUserInitiated);
        try
        {
            handler(this, args);
        }
        finally
        {
            args.WhenComplete(() =>
            {
                if (_owner.InvokeRequired)
                {
                    // The deferral was completed on another thread.
                    Post(Answer);
                }
                else
                {
                    Answer();
                }
            });
        }

        void Answer()
        {
            remember &= args.SavesInProfile;
            if (args.State == CoreWebView2PermissionState.Allow && index + 1 < e.Kinds.Count)
            {
                AskPermission(e, index + 1, remember);
                return;
            }

            e.Decide(args.State switch
            {
                CoreWebView2PermissionState.Allow => true,
                CoreWebView2PermissionState.Deny => false,
                _ => null,
            }, remember);
        }
    }

    /// <summary>The origin as WebView2 writes it: <c>https://example.com/</c>. Addresses without a host stay as they are.</summary>
    private static string OriginOf(Uri uri) => uri.Host.Length > 0 ? uri.GetLeftPart(UriPartial.Authority) + "/" : uri.AbsoluteUri;

    private void OnViewNavigationStarting(object? sender, WebViewNavigationStartingEventArgs e)
    {
        if (_redirecting is { } redirect && e.Uri == redirect)
        {
            // The file of a virtual host address: the navigation was already reported with its virtual address.
            _redirecting = null;
            _navigationPending = true;
            return;
        }

        if (!e.IsRedirect || _navigationId == 0)
        {
            _navigationId++;
        }

        CoreWebView2NavigationKind kind = _nextKind;
        _nextKind = CoreWebView2NavigationKind.NewDocument;
        Uri? uri = e.Uri;
        string shown = uri is null ? "about:blank" : (MapFromFile(uri) ?? uri).AbsoluteUri;
        CoreWebView2NavigationStartingEventArgs args = new(shown, e.IsUserInitiated, e.IsRedirect, _navigationId, kind);
        NavigationStarting?.Invoke(this, args);
        if (args.Cancel)
        {
            e.Cancel = true;
            ulong id = _navigationId;
            Post(() => NavigationCompleted?.Invoke(this, new CoreWebView2NavigationCompletedEventArgs(false, CoreWebView2WebErrorStatus.OperationCanceled, 0, id)));
            return;
        }

        if (uri is not null && MapToFile(uri) is { } file)
        {
            // A link to a virtual host name: load its file instead.
            e.Cancel = true;
            _redirecting = file;
            Post(() => _view?.Navigate(file));
            return;
        }

        _navigationPending = true;
    }

    private void OnViewSourceChanged(object? sender, EventArgs e)
        => SourceChanged?.Invoke(this, new CoreWebView2SourceChangedEventArgs(_navigationPending));

    private void OnViewNavigationCommitted(object? sender, WebViewNavigationEventArgs e)
        => ContentLoading?.Invoke(this, new CoreWebView2ContentLoadingEventArgs(isErrorPage: false, _navigationId));

    private void OnViewNavigationCompleted(object? sender, WebViewNavigationCompletedEventArgs e)
    {
        _navigationPending = false;
        CoreWebView2WebErrorStatus status = e.IsSuccess ? CoreWebView2WebErrorStatus.Unknown
            : e.ErrorKind != WebViewErrorKind.Unknown ? (CoreWebView2WebErrorStatus)(int)e.ErrorKind : MapError(e.Error);
        NavigationCompleted?.Invoke(this, new CoreWebView2NavigationCompletedEventArgs(e.IsSuccess, status, e.HttpStatusCode, _navigationId));
    }

    private void OnViewDocumentTitleChanged(object? sender, EventArgs e) => DocumentTitleChanged?.Invoke(this, null!);

    private void OnViewHistoryChanged(object? sender, EventArgs e) => HistoryChanged?.Invoke(this, null!);

    private void OnViewStatusTextChanged(object? sender, WebViewStatusTextChangedEventArgs e)
    {
        StatusBarText = e.Text ?? string.Empty;
        StatusBarTextChanged?.Invoke(this, null!);
    }

    private void OnViewNewWindowRequested(object? sender, WebViewNewWindowRequestedEventArgs e)
    {
        Uri? target = e.Uri;
        string uri = target?.AbsoluteUri ?? "about:blank";
        CoreWebView2NewWindowRequestedEventArgs args = new(uri, e.IsUserInitiated, complete => new CoreWebView2Deferral(complete));
        NewWindowRequested?.Invoke(this, args);
        if (args.DeferralTaken)
        {
            // Decided later: the engine does not open anything now; Complete applies the decision.
            e.Cancel = true;
            args.DeferralCompleted = () =>
            {
                if (args.NewWindow is { } other && !other.IsClosed && target is not null)
                {
                    other.Navigate(target);
                }
                else if (!args.Handled && target is not null && !_closed)
                {
                    Navigate(target);
                }
            };
            return;
        }

        if (args.NewWindow is { } newWindow)
        {
            e.Cancel = true;
            if (target is not null && newWindow != this && !newWindow.IsClosed)
            {
                newWindow.Navigate(target);
            }
        }
        else if (args.Handled)
        {
            e.Cancel = true;
        }
    }

    private void OnViewContextMenuRequested(object? sender, WebViewContextMenuRequestedEventArgs e)
    {
        bool keyboard = e.Location.X == -1;
        Point location = keyboard ? new Point(_owner.Width / 2, _owner.Height / 2) : e.Location;
        if (Settings.AreDefaultContextMenusEnabled)
        {
            CoreWebView2ContextMenuRequestedEventArgs args = new(location);
            ContextMenuRequested?.Invoke(this, args);
            if (!args.Handled)
            {
                return;
            }

            e.Cancel = true;
            return;
        }

        // No engine menu: the control's ContextMenuStrip, if any (as WebBrowser.IsWebBrowserContextMenuEnabled).
        e.Cancel = true;
        if (_owner.ContextMenuStrip is { } menu && _owner.ClientRectangle.Contains(location))
        {
            menu.Show(_owner, location);
        }
    }

    private void OnViewWebMessageReceived(object? sender, WebMessageReceivedEventArgs e)
    {
        if (!e.Message.StartsWith('{'))
        {
            return;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(e.Message);
        }
        catch (JsonException)
        {
            return;
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("t", out JsonElement type) || type.ValueKind != JsonValueKind.String)
            {
                return;
            }

            switch (type.GetString())
            {
                case WebView2PageScript.MessageType:
                    if (Settings.IsWebMessageEnabled && root.TryGetProperty("j", out JsonElement json) && json.GetString() is { } text)
                    {
                        WebMessageReceived?.Invoke(this, new CoreWebView2WebMessageReceivedEventArgs(Source, text));
                    }

                    break;
                case WebView2PageScript.HostCallType:
                    HandleHostObjectCall(root, e);
                    break;
                case WebView2PageScript.DomContentLoadedType:
                    DOMContentLoaded?.Invoke(this, new CoreWebView2DOMContentLoadedEventArgs(_navigationId));
                    break;
                case WebView2PageScript.CloseType:
                    WindowCloseRequested?.Invoke(this, null!);
                    break;
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Host objects
    // ---------------------------------------------------------------------------------------------------------

    private void HandleHostObjectCall(JsonElement message, WebMessageReceivedEventArgs e)
    {
        JsonElement? id = message.TryGetProperty("id", out JsonElement idElement) ? idElement.Clone() : null;
        object? result;
        try
        {
            result = InvokeHostObject(message);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Reply(e, id, null, (ex is TargetInvocationException { InnerException: { } inner } ? inner : ex).Message);
            return;
        }

        if (result is Task task && !e.IsSynchronous)
        {
            // An asynchronous host method: the page's promise settles when the task completes.
            task.ContinueWith(
                t => NTDispatcher.Post(() =>
                {
                    if (t.IsCompletedSuccessfully)
                    {
                        Reply(null, id, ResultOf(t), null);
                    }
                    else
                    {
                        Reply(null, id, null, t.Exception?.InnerException?.Message ?? "The operation was canceled.");
                    }
                }),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return;
        }

        if (result is Task syncTask)
        {
            result = syncTask.IsCompletedSuccessfully ? ResultOf(syncTask) : throw new InvalidOperationException("A synchronous host object call cannot wait for a task.");
        }

        Reply(e, id, result, null);
    }

    private static object? ResultOf(Task task)
    {
        Type type = task.GetType();
        if (!type.IsGenericType)
        {
            return null;
        }

        object? value = type.GetProperty("Result")!.GetValue(task);
        return value?.GetType().FullName == "System.Threading.Tasks.VoidTaskResult" ? null : value;
    }

    private object? InvokeHostObject(JsonElement message)
    {
        if (!Settings.AreHostObjectsAllowed)
        {
            throw new InvalidOperationException("Host objects are not allowed (CoreWebView2Settings.AreHostObjectsAllowed is false).");
        }

        string name = message.TryGetProperty("o", out JsonElement o) ? o.GetString() ?? string.Empty : string.Empty;
        if (!_hostObjects.TryGetValue(name, out object? target))
        {
            throw new InvalidOperationException($"No host object named '{name}' was added with AddHostObjectToScript.");
        }

        string member = message.TryGetProperty("m", out JsonElement m) ? m.GetString() ?? string.Empty : string.Empty;
        string kind = message.TryGetProperty("k", out JsonElement k) ? k.GetString() ?? "call" : "call";
        JsonElement[] args = message.TryGetProperty("a", out JsonElement a) && a.ValueKind == JsonValueKind.Array
            ? [.. a.EnumerateArray().Select(x => x.Clone())]
            : [];

        Type type = target.GetType();
        if (kind == "get"
            && type.GetProperty(member, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase) is null
            && type.GetMethods(BindingFlags.Public | BindingFlags.Instance).Any(x => !x.IsSpecialName && string.Equals(x.Name, member, StringComparison.OrdinalIgnoreCase)))
        {
            return new MethodMarker();
        }

        ScriptMemberKind memberKind = kind switch
        {
            "get" => ScriptMemberKind.Get,
            "set" => ScriptMemberKind.Set,
            _ => ScriptMemberKind.Call,
        };

        try
        {
            return WebBrowserScriptBridge.InvokeMember(target, member, memberKind, args, document: null);
        }
        catch (MissingMethodException)
        {
            throw new MissingMemberException($"The host object '{name}' has no member '{member}' that takes {args.Length} argument(s).");
        }
    }

    private sealed class MethodMarker
    {
    }

    private void Reply(WebMessageReceivedEventArgs? e, JsonElement? id, object? result, string? error)
    {
        Dictionary<string, object?> reply = new() { ["t"] = WebView2PageScript.ResultType };
        if (id is { } value)
        {
            reply["id"] = value;
        }

        if (error is not null)
        {
            reply["e"] = error;
        }
        else
        {
            reply["r"] = ToJsonValue(result);
        }

        string json = JsonSerializer.Serialize(reply);
        if (e is { IsSynchronous: true })
        {
            e.Reply = json;
        }
        else if (!_closed)
        {
            _view?.PostWebMessage(json);
        }
    }

    /// <summary>Converts a host object result to a JSON value for the page.</summary>
    internal static object? ToJsonValue(object? value)
    {
        switch (value)
        {
            case null or DBNull:
                return null;
            case MethodMarker:
                return new Dictionary<string, bool> { [WebView2PageScript.MethodMarker] = true };
            case string or bool:
                return value;
            case char c:
                return c.ToString();
            case Enum e:
                return Convert.ToInt64(e, System.Globalization.CultureInfo.InvariantCulture);
            case byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal:
                return Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
            case DateTime date:
                return date.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            case Uri uri:
                return uri.ToString();
        }

        try
        {
            return JsonSerializer.SerializeToElement(value, value.GetType());
        }
        catch (Exception ex) when (ex is NotSupportedException or JsonException or InvalidOperationException)
        {
            return value.ToString();
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Virtual host names
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The file of a virtual host address, or <see langword="null"/>.</summary>
    private Uri? MapToFile(Uri uri)
    {
        if (_virtualHosts.Count == 0 || (uri.Scheme != System.Uri.UriSchemeHttp && uri.Scheme != System.Uri.UriSchemeHttps)
            || !_virtualHosts.TryGetValue(uri.Host, out string? folder))
        {
            return null;
        }

        string relative = System.Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
        string path = Path.GetFullPath(Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(folder, StringComparison.Ordinal))
        {
            return null;
        }

        UriBuilder builder = new(new Uri(path)) { Fragment = uri.Fragment.TrimStart('#') };
        return builder.Uri;
    }

    /// <summary>The virtual host address of a file under a mapped folder, or <see langword="null"/>.</summary>
    private Uri? MapFromFile(Uri uri)
    {
        if (_virtualHosts.Count == 0 || !uri.IsFile)
        {
            return null;
        }

        string path = uri.LocalPath;
        foreach ((string host, string folder) in _virtualHosts)
        {
            string prefix = folder.EndsWith(Path.DirectorySeparatorChar) ? folder : folder + Path.DirectorySeparatorChar;
            if (path.StartsWith(prefix, StringComparison.Ordinal))
            {
                string relative = path[prefix.Length..].Replace(Path.DirectorySeparatorChar, '/');
                string escaped = string.Join('/', relative.Split('/').Select(System.Uri.EscapeDataString));
                return new Uri($"https://{host}/{escaped}{uri.Fragment}");
            }
        }

        return null;
    }

    private static CoreWebView2WebErrorStatus MapError(string? error)
    {
        string text = error?.ToLowerInvariant() ?? string.Empty;
        return text switch
        {
            _ when text.Contains("stop", StringComparison.Ordinal) || text.Contains("cancel", StringComparison.Ordinal) || text.Contains("abort", StringComparison.Ordinal) => CoreWebView2WebErrorStatus.OperationCanceled,
            _ when text.Contains("timeout", StringComparison.Ordinal) || text.Contains("timed out", StringComparison.Ordinal) => CoreWebView2WebErrorStatus.Timeout,
            _ when text.Contains("resolve", StringComparison.Ordinal) || text.Contains("dns", StringComparison.Ordinal) || text.Contains("host", StringComparison.Ordinal) && text.Contains("not found", StringComparison.Ordinal) => CoreWebView2WebErrorStatus.HostNameNotResolved,
            _ when text.Contains("certificate", StringComparison.Ordinal) || text.Contains("tls", StringComparison.Ordinal) || text.Contains("ssl", StringComparison.Ordinal) => CoreWebView2WebErrorStatus.CertificateIsInvalid,
            _ when text.Contains("refused", StringComparison.Ordinal) || text.Contains("connect", StringComparison.Ordinal) => CoreWebView2WebErrorStatus.CannotConnect,
            _ when text.Contains("reset", StringComparison.Ordinal) => CoreWebView2WebErrorStatus.ConnectionReset,
            _ when text.Contains("redirect", StringComparison.Ordinal) => CoreWebView2WebErrorStatus.RedirectFailed,
            _ when text.Contains("disconnect", StringComparison.Ordinal) || text.Contains("offline", StringComparison.Ordinal) => CoreWebView2WebErrorStatus.Disconnected,
            _ => CoreWebView2WebErrorStatus.Unknown,
        };
    }
}
