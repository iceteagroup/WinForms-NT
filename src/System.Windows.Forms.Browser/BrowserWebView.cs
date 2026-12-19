// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform.Browser;

/// <summary>
///  <see cref="WebBrowser"/> and WebView2 in a page: an &lt;iframe&gt; over the host window's canvas (inside the
///  window's element, so it moves and stacks with it). The browser's own rules apply: a page of another origin can only
///  be shown (no script, no title, no navigation events but the load, and only if the site allows framing), while a
///  document of the application's origin and the documents of <see cref="NavigateToString"/> get the full bridge
///  (scripts, <c>window.__wfntPostMessage</c>, <c>window.__wfntReceiveMessage</c>, title, navigation). The history is
///  the view's own (the iframe's would move the whole page).
/// </summary>
internal sealed class BrowserWebView : IPlatformWebView
{
    private static int s_nextId = 1;

    private readonly BrowserPlatform _platform;
    private readonly BrowserWindow _host;
    private readonly List<string> _scripts = [];
    private readonly List<Uri?> _history = [];
    private int _index = -1;
    private bool _historyNavigation;
    private bool _disposed;
    private string? _userAgent;

    internal BrowserWebView(BrowserPlatform platform, BrowserWindow host)
    {
        _platform = platform;
        _host = host;
        Id = s_nextId++;
        BrowserInterop.WebViewCreate(host.Id, Id);
        platform.AddWebView(this);
    }

    internal int Id { get; }

    public void SetBounds(Rectangle bounds)
    {
        float s = _host.Scale;
        BrowserInterop.WebViewBounds(Id, bounds.X / s, bounds.Y / s, bounds.Width / s, bounds.Height / s);
    }

    public void SetClip(Rectangle[]? visibleRegion)
    {
        float s = _host.Scale;
        if (visibleRegion is null)
        {
            BrowserInterop.WebViewClip(Id, false, 0, 0, 0, 0);
            return;
        }

        // CSS clip: the bounding box of the visible rectangles (a hole in the middle is not cut out).
        Rectangle box = Rectangle.Empty;
        foreach (Rectangle r in visibleRegion)
        {
            box = box.IsEmpty ? r : Rectangle.Union(box, r);
        }

        BrowserInterop.WebViewClip(Id, true, box.X / s, box.Y / s, box.Width / s, box.Height / s);
    }

    public void SetVisible(bool visible) => BrowserInterop.WebViewVisible(Id, visible);

    public void Focus(WebViewFocusReason reason)
    {
        HasFocus = true;
        BrowserInterop.WebViewFocus(Id);
        GotFocus?.Invoke(this, EventArgs.Empty);
    }

    public bool HasFocus { get; private set; }

    public void ReleaseFocus()
    {
        HasFocus = false;
        BrowserInterop.WebViewReleaseFocus();
    }

    public void Navigate(Uri uri, byte[]? postData = null, string? headers = null)
    {
        WebViewNavigationStartingEventArgs e = new(uri);
        NavigationStarting?.Invoke(this, e);
        if (e.Cancel)
        {
            return;
        }

        Begin(uri);
        BrowserInterop.WebViewNavigate(Id, uri.AbsoluteUri);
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
        BrowserInterop.WebViewHtml(Id, html);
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

    public void Reload() => BrowserInterop.WebViewReload(Id);

    public void Stop()
    {
        BrowserInterop.WebViewStop(Id);
        IsLoading = false;
    }

    public Uri? Source { get; private set; }

    public string DocumentTitle { get; private set; } = string.Empty;

    public bool IsLoading { get; private set; }

    public Version EngineVersion => new(1, 0);

    public Task<string> ExecuteScriptAsync(string script)
    {
        try
        {
            return Task.FromResult(BrowserInterop.WebViewEval(Id, script));
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            return Task.FromException<string>(new InvalidOperationException($"The script cannot run in this document (another origin): {ex.Message}", ex));
        }
    }

    public void AddScriptToExecuteOnDocumentCreated(string script)
    {
        _scripts.Add(script);
        BrowserInterop.WebViewScripts(Id, [.. _scripts]);
    }

    public bool RemoveScriptToExecuteOnDocumentCreated(string script)
    {
        bool removed = _scripts.Remove(script);
        BrowserInterop.WebViewScripts(Id, [.. _scripts]);
        return removed;
    }

    public void PostWebMessage(string message) => BrowserInterop.WebViewPost(Id, message);

    public Task<Bitmap?> CaptureAsync() => Task.FromResult<Bitmap?>(null);

    public double ZoomFactor { get; set; } = 1;

    public string? UserAgent
    {
        get => _userAgent;
        set => _userAgent = value;
    }

    /// <summary>An event of the iframe (winforms-nt.js): 1 loaded (ok, url, title), 2 message, 3 title, 4 focus.</summary>
    internal void OnEvent(int kind, string text, string extra, bool ok)
    {
        switch (kind)
        {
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
                NavigationCompleted?.Invoke(this, new WebViewNavigationCompletedEventArgs(Source, ok, ok ? 200 : 0));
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
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _platform.RemoveWebView(this);
            BrowserInterop.WebViewDestroy(Id);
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
