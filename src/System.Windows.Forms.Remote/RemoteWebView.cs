// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform.Remote;

/// <summary>
///  <see cref="WebBrowser"/> and WebView2 in a page: an &lt;iframe&gt; over the host window's canvas (inside the
///  window's element, so it moves and stacks with it). The browser's own rules apply: a page of another origin can only
///  be shown (no script, no title, no navigation events but the load, and only if the site allows framing), while a
///  document of the application's origin and the documents of <see cref="NavigateToString"/> get the full bridge
///  (scripts, <c>window.__wfntPostMessage</c>, <c>window.__wfntReceiveMessage</c>, title, navigation). The history is
///  the view's own (the iframe's would move the whole page). Only http and https pages are shown, loaded by the
///  browser (the user's network, not the server's). <see cref="ExecuteScriptAsync"/> completes with the page's answer.
/// </summary>
internal sealed class RemoteWebView : IPlatformWebView
{
    private static int s_nextId = 1;

    private readonly RemotePlatform _platform;
    private readonly RemoteWindow _host;
    private readonly List<string> _scripts = [];
    private readonly List<Uri?> _history = [];
    private readonly Dictionary<int, TaskCompletionSource<string>> _scriptsRunning = [];
    private int _nextScript;
    private bool _reloading;
    private int _index = -1;
    private bool _historyNavigation;
    private bool _disposed;
    private string? _userAgent;

    internal RemoteWebView(RemotePlatform platform, RemoteWindow host)
    {
        _platform = platform;
        _host = host;
        Id = s_nextId++;
        RemoteInterop.WebViewCreate(host.Id, Id);
        platform.AddWebView(this);
    }

    internal int Id { get; }

    public void SetBounds(Rectangle bounds)
    {
        float s = _host.Scale;
        RemoteInterop.WebViewBounds(Id, bounds.X / s, bounds.Y / s, bounds.Width / s, bounds.Height / s);
    }

    public void SetClip(Rectangle[]? visibleRegion)
    {
        float s = _host.Scale;
        if (visibleRegion is null)
        {
            RemoteInterop.WebViewClip(Id, false, 0, 0, 0, 0);
            return;
        }

        // CSS clip: the bounding box of the visible rectangles (a hole in the middle is not cut out).
        Rectangle box = Rectangle.Empty;
        foreach (Rectangle r in visibleRegion)
        {
            box = box.IsEmpty ? r : Rectangle.Union(box, r);
        }

        RemoteInterop.WebViewClip(Id, true, box.X / s, box.Y / s, box.Width / s, box.Height / s);
    }

    public void SetVisible(bool visible) => RemoteInterop.WebViewVisible(Id, visible);

    public void Focus(WebViewFocusReason reason)
    {
        HasFocus = true;
        RemoteInterop.WebViewFocus(Id);
        GotFocus?.Invoke(this, EventArgs.Empty);
    }

    public bool HasFocus { get; private set; }

    public void ReleaseFocus()
    {
        HasFocus = false;
        RemoteInterop.WebViewReleaseFocus();
    }

    public void Navigate(Uri uri, byte[]? postData = null, string? headers = null)
    {
        WebViewNavigationStartingEventArgs e = new(uri);
        NavigationStarting?.Invoke(this, e);
        if (e.Cancel)
        {
            return;
        }

        if (uri.Scheme is not ("http" or "https"))
        {
            // The page shows web pages only (no file: of the user's computer, no other scheme of the browser).
            _historyNavigation = false;
            NavigationCompleted?.Invoke(this, new WebViewNavigationCompletedEventArgs(uri, false, 0));
            return;
        }

        Begin(uri);
        RemoteInterop.WebViewNavigate(Id, uri.AbsoluteUri);
    }

    public void NavigateToString(string html)
    {
        Uri blank = new("about:blank");
        WebViewNavigationStartingEventArgs e = new(blank);
        NavigationStarting?.Invoke(this, e);
        if (e.Cancel)
        {
            return;
        }

        Begin(blank);
        RemoteInterop.WebViewHtml(Id, html);
    }

    private void Begin(Uri? uri)
    {
        IsLoading = true;
        if (!_historyNavigation)
        {
            if (_index < _history.Count - 1)
            {
                _history.RemoveRange(_index + 1, _history.Count - _index - 1);
            }

            _history.Add(uri);
            _index = _history.Count - 1;
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }

        _historyNavigation = false;
        if (Source != uri)
        {
            Source = uri;
            SourceChanged?.Invoke(this, EventArgs.Empty);
        }

        NavigationCommitted?.Invoke(this, new WebViewNavigationEventArgs(uri));
        ProgressChanged?.Invoke(this, new WebViewProgressChangedEventArgs(0, 100));
    }

    public bool CanGoBack => _index > 0;

    public bool CanGoForward => _index >= 0 && _index < _history.Count - 1;

    public void GoBack()
    {
        if (CanGoBack)
        {
            Go(_index - 1);
        }
    }

    public void GoForward()
    {
        if (CanGoForward)
        {
            Go(_index + 1);
        }
    }

    private void Go(int index)
    {
        _index = index;
        _historyNavigation = true;
        HistoryChanged?.Invoke(this, EventArgs.Empty);
        if (_history[index] is { } uri)
        {
            Navigate(uri);
        }
    }

    public void Reload() => RemoteInterop.WebViewReload(Id);

    public void Stop()
    {
        RemoteInterop.WebViewStop(Id);
        IsLoading = false;
    }

    public Uri? Source { get; private set; }

    public string DocumentTitle { get; private set; } = string.Empty;

    public bool IsLoading { get; private set; }

    public Version EngineVersion => new(1, 0);

    /// <summary>
    ///  Runs a script in the document (one of the application's origin) and completes with its result as JSON, when the
    ///  page answers (on the UI thread). Fails when the script throws, when the document is of another origin, and when
    ///  the page was replaced before it answered (a reload: the document was loaded again).
    /// </summary>
    public Task<string> ExecuteScriptAsync(string script)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        TaskCompletionSource<string> result = new();
        int request = ++_nextScript;
        _scriptsRunning[request] = result;
        RemoteInterop.WebViewEval(Id, request, script);
        return result.Task;
    }

    private void Answer(string text, string request, int ok)
    {
        if (!int.TryParse(request, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int id)
            || !_scriptsRunning.Remove(id, out TaskCompletionSource<string>? result))
        {
            return;
        }

        if (ok == 1)
        {
            result.TrySetResult(text);
        }
        else
        {
            result.TrySetException(new InvalidOperationException(ok == 2
                ? "The script cannot run in this document (another origin)."
                : $"The script failed: {text}"));
        }
    }

    /// <summary>
    ///  A page connected again: it shows the document again (its load is not a navigation), and the scripts it was
    ///  running will not answer.
    /// </summary>
    internal void OnReconnected()
    {
        _reloading = Source is not null;
        foreach (TaskCompletionSource<string> running in _scriptsRunning.Values)
        {
            running.TrySetException(new InvalidOperationException("The page was loaded again before the script answered."));
        }

        _scriptsRunning.Clear();
    }

    public void AddScriptToExecuteOnDocumentCreated(string script)
    {
        _scripts.Add(script);
        RemoteInterop.WebViewScripts(Id, [.. _scripts]);
    }

    public bool RemoveScriptToExecuteOnDocumentCreated(string script)
    {
        bool removed = _scripts.Remove(script);
        RemoteInterop.WebViewScripts(Id, [.. _scripts]);
        return removed;
    }

    public void PostWebMessage(string message) => RemoteInterop.WebViewPost(Id, message);

    public Task<Bitmap?> CaptureAsync() => Task.FromResult<Bitmap?>(null);

    public double ZoomFactor { get; set; } = 1;

    public string? UserAgent
    {
        get => _userAgent;
        set => _userAgent = value;
    }

    /// <summary>
    ///  An event of the iframe (winforms-nt.js): 1 loaded (ok, url, title), 2 message, 3 title, 4 focus, 5 a script's
    ///  result (the JSON, the request; ok 1, 0 the script threw, 2 another origin).
    /// </summary>
    internal void OnEvent(int kind, string text, string extra, int ok)
    {
        switch (kind)
        {
            case 1 when _reloading:
                // The document shown again for a page that connected again.
                _reloading = false;
                break;
            case 1:
                IsLoading = false;
                Uri? loaded = Uri.TryCreate(text, UriKind.Absolute, out Uri? u) ? u : Source;
                if (loaded is not null && loaded != Source && loaded.Scheme != "about")
                {
                    // A link followed inside a document of the application's origin.
                    Begin(loaded);
                    IsLoading = false;
                }

                if (extra != DocumentTitle)
                {
                    DocumentTitle = extra;
                    DocumentTitleChanged?.Invoke(this, EventArgs.Empty);
                }

                ProgressChanged?.Invoke(this, new WebViewProgressChangedEventArgs(100, 100));
                NavigationCompleted?.Invoke(this, new WebViewNavigationCompletedEventArgs(Source, ok != 0, ok != 0 ? 200 : 0));
                break;
            case 2:
                WebMessageReceived?.Invoke(this, new WebMessageReceivedEventArgs(text));
                break;
            case 3:
                DocumentTitle = text;
                DocumentTitleChanged?.Invoke(this, EventArgs.Empty);
                break;
            case 4:
                HasFocus = true;
                GotFocus?.Invoke(this, EventArgs.Empty);
                break;
            case 5:
                Answer(text, extra, ok);
                break;
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _platform.RemoveWebView(this);
            RemoteInterop.WebViewDestroy(Id);
            foreach (TaskCompletionSource<string> running in _scriptsRunning.Values)
            {
                running.TrySetCanceled();
            }

            _scriptsRunning.Clear();
        }
    }

#pragma warning disable CS0067 // Events the iframe cannot report.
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
    public event EventHandler<WebViewScriptErrorEventArgs>? ScriptError;
#pragma warning restore CS0067
}
