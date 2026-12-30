// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace System.Windows.Forms.Platform.Headless;

/// <summary>
///  The web view of <see cref="HeadlessPlatform"/>: no engine, but the behavior tests need. It records what the control
///  asks (placement, focus, navigations, scripts), raises the navigation events in the engine order, keeps a history,
///  holds a tiny DOM (<see cref="HeadlessDomNode"/>) built from simple HTML, and answers the WinForms-NT DOM protocol
///  (<c>window.__wfnt.dom(...)</c>) against it. The <c>Simulate*</c> methods play the user and the page.
/// </summary>
public sealed class HeadlessWebView : IPlatformWebView
{
    private const string BridgeMarker = "window.__wfnt";

    private readonly List<(Uri Uri, string? Html)> _history = [];
    private readonly Dictionary<int, HeadlessDomNode> _nodes = [];
    private readonly HashSet<(int Handle, string Event)> _listeners = [];
    private int _historyIndex = -1;
    private int _nextHandle = 1;
    private (Uri Uri, string? Html, bool Replace, int Index)? _pending;
    private int _externalCallId;
    private string? _lastExternalReply;
    private HeadlessDomNode? _focusedElement;

    internal HeadlessWebView(HeadlessPlatform platform, IPlatformWindow host)
    {
        Platform = platform;
        Host = host;
        LoadDocument("<html><head></head><body></body></html>");
    }

    public HeadlessPlatform Platform { get; }

    /// <summary>The window the view is hosted in.</summary>
    public IPlatformWindow Host { get; }

    public bool IsDisposed { get; private set; }

    // -----------------------------------------------------------------------------------------------------------
    // Configuration
    // -----------------------------------------------------------------------------------------------------------

    /// <summary>The pages served by URL (absolute URI). Other addresses get a page whose title is the address.</summary>
    public Dictionary<string, string> Pages { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Global script functions of the pages, for <c>InvokeScript</c>: name -> implementation.</summary>
    public Dictionary<string, Func<object?[], object?>> ScriptFunctions { get; } = new(StringComparer.Ordinal);

    /// <summary>Evaluates scripts that are not DOM protocol calls (default: <c>null</c> result).</summary>
    public Func<string, string>? ScriptEvaluator { get; set; }

    /// <summary>
    ///  When <see langword="false"/>, a navigation stops after <see cref="NavigationStarting"/>: call
    ///  <see cref="CompleteNavigation"/> to commit and complete it (to test <c>IsBusy</c> and <c>Stop</c>).
    /// </summary>
    public bool CompleteNavigationsImmediately { get; set; } = true;

    /// <summary>Whether the page can call the host synchronously (<c>window.__wfntSendSync</c>).</summary>
    public bool SupportsSynchronousMessages { get; set; }

    /// <summary>The answer of <c>confirm()</c> and <c>prompt()</c> in the page.</summary>
    public object? DialogResult { get; set; }

    // -----------------------------------------------------------------------------------------------------------
    // Recorded state
    // -----------------------------------------------------------------------------------------------------------

    /// <summary>Everything the control asked, in order ("SetBounds {X=...}", "Navigate http://...", "Focus Next"...).</summary>
    public List<string> Log { get; } = [];

    public Rectangle Bounds { get; private set; }

    public Rectangle[]? Clip { get; private set; }

    /// <summary>
    ///  The <see cref="IPlatformWindow.Scale"/> of <see cref="Host"/> when <see cref="Bounds"/> were given: the native
    ///  hosts convert them to native units with it at that moment (<see cref="WebViewClipLayout.Compute"/>).
    /// </summary>
    public float BoundsScale { get; private set; }

    /// <summary>The <see cref="IPlatformWindow.Scale"/> of <see cref="Host"/> when <see cref="Clip"/> was given.</summary>
    public float ClipScale { get; private set; }

    /// <summary>How many times the developer tools were asked for (<see cref="OpenDevTools"/>).</summary>
    public int DevToolsOpenCount { get; private set; }

    public bool Visible { get; private set; }

    public bool HasFocus { get; set; }

    public WebViewFocusReason? LastFocusReason { get; private set; }

    /// <summary>The addresses navigated to (committed navigations), in order.</summary>
    public List<Uri> Navigations { get; } = [];

    public List<string> ExecutedScripts { get; } = [];

    public List<string> DocumentCreatedScripts { get; } = [];

    /// <summary>Messages the host sent to the page with <see cref="PostWebMessage"/>.</summary>
    public List<string> PostedMessages { get; } = [];

    /// <summary>The alert/confirm/prompt messages shown by the page.</summary>
    public List<string> Dialogs { get; } = [];

    /// <summary>The elements scrolled into view.</summary>
    public List<HeadlessDomNode> ScrolledIntoView { get; } = [];

    /// <summary>The elements clicked through the DOM protocol (<c>InvokeMember("click")</c>).</summary>
    public List<HeadlessDomNode> Clicked { get; } = [];

    /// <summary>The DOM events the host listens to (handle, event name).</summary>
    public IReadOnlyCollection<(int Handle, string Event)> Listeners => _listeners;

    /// <summary>The HTML element of the current document.</summary>
    public HeadlessDomNode DocumentElement { get; private set; } = null!;

    public string? Doctype { get; private set; }

    public HeadlessDomNode Body => DocumentElement.ElementChildren.First(n => n.TagName == "BODY");

    /// <summary>The first element with the id <paramref name="id"/>, or <see langword="null"/>.</summary>
    public HeadlessDomNode? GetElementById(string id) => DocumentElement.DescendantsAndSelf().FirstOrDefault(n => !n.IsText && n.GetAttribute("id") == id);

    public bool HasBridge => DocumentCreatedScripts.Any(s => s.Contains(BridgeMarker, StringComparison.Ordinal));

    public string Cookie { get; set; } = string.Empty;

    public string StatusText { get; private set; } = string.Empty;

    // -----------------------------------------------------------------------------------------------------------
    // IPlatformWebView
    // -----------------------------------------------------------------------------------------------------------

    public void SetBounds(Rectangle bounds)
    {
        Bounds = bounds;
        BoundsScale = Host.Scale;
        Log.Add($"SetBounds {bounds}");
    }

    public void SetClip(Rectangle[]? visibleRegion)
    {
        Clip = visibleRegion;
        ClipScale = Host.Scale;
        Log.Add(visibleRegion is null ? "SetClip all" : $"SetClip [{string.Join(", ", visibleRegion)}]");
    }

    public void SetVisible(bool visible)
    {
        Visible = visible;
        Log.Add($"SetVisible {visible}");
    }

    public void Focus(WebViewFocusReason reason)
    {
        HasFocus = true;
        LastFocusReason = reason;
        Log.Add($"Focus {reason}");
    }

    public void ReleaseFocus()
    {
        HasFocus = false;
        Log.Add("ReleaseFocus");
    }

    public void Navigate(Uri uri, byte[]? postData = null, string? headers = null)
    {
        Log.Add($"Navigate {uri}" + (postData is null ? string.Empty : $" POST {postData.Length} bytes"));
        StartNavigation(uri, null, replace: false, index: -1, userInitiated: false);
    }

    public void NavigateToString(string html)
    {
        Log.Add("NavigateToString");
        StartNavigation(new Uri("about:blank"), html, replace: false, index: -1, userInitiated: false);
    }

    public bool CanGoBack => _historyIndex > 0;

    public bool CanGoForward => _historyIndex >= 0 && _historyIndex < _history.Count - 1;

    public void GoBack()
    {
        Log.Add("GoBack");
        if (CanGoBack)
        {
            (Uri uri, string? html) = _history[_historyIndex - 1];
            StartNavigation(uri, html, replace: false, index: _historyIndex - 1, userInitiated: false);
        }
    }

    public void GoForward()
    {
        Log.Add("GoForward");
        if (CanGoForward)
        {
            (Uri uri, string? html) = _history[_historyIndex + 1];
            StartNavigation(uri, html, replace: false, index: _historyIndex + 1, userInitiated: false);
        }
    }

    public void Reload()
    {
        Log.Add("Reload");
        if (_historyIndex >= 0)
        {
            (Uri uri, string? html) = _history[_historyIndex];
            StartNavigation(uri, html, replace: true, index: _historyIndex, userInitiated: false);
        }
    }

    public void Stop()
    {
        Log.Add("Stop");
        if (_pending is { } pending)
        {
            _pending = null;
            IsLoading = false;
            NavigationCompleted?.Invoke(this, new WebViewNavigationCompletedEventArgs(pending.Uri, isSuccess: false, error: "Stopped"));
        }
    }

    public Uri? Source { get; private set; }

    public string DocumentTitle => FindTitle()?.InnerText.Trim() ?? (Source?.AbsoluteUri ?? string.Empty);

    public bool IsLoading { get; private set; }

    public Task<string> ExecuteScriptAsync(string script)
    {
        ExecutedScripts.Add(script);
        string trimmed = script.Trim();
        if (trimmed.StartsWith(WebBrowserScriptBridge.DomCallPrefix, StringComparison.Ordinal) && trimmed.EndsWith(')'))
        {
            if (!HasBridge)
            {
                return Task.FromException<string>(new InvalidOperationException("ReferenceError: __wfnt is not defined"));
            }

            string json = trimmed[WebBrowserScriptBridge.DomCallPrefix.Length..^1];
            return Task.FromResult(Dom(json));
        }

        return Task.FromResult(ScriptEvaluator?.Invoke(script) ?? "null");
    }

    public void AddScriptToExecuteOnDocumentCreated(string script) => DocumentCreatedScripts.Add(script);

    public bool RemoveScriptToExecuteOnDocumentCreated(string script)
    {
        DocumentCreatedScripts.Remove(script);
        return true;
    }

    public void PostWebMessage(string message)
    {
        PostedMessages.Add(message);
        try
        {
            using JsonDocument document = JsonDocument.Parse(message);
            if (document.RootElement.TryGetProperty("t", out JsonElement t) && t.GetString() == "extResult")
            {
                _lastExternalReply = message;
            }
        }
        catch (JsonException)
        {
        }
    }

    /// <summary>The color of the pictures taken by <see cref="CaptureAsync"/> (white by default).</summary>
    public Color CaptureColor { get; set; } = Color.White;

    /// <summary>How many pictures were taken.</summary>
    public int CaptureCount { get; private set; }

    public Task<Bitmap?> CaptureAsync()
    {
        CaptureCount++;
        Bitmap bitmap = new(Math.Max(1, Bounds.Width), Math.Max(1, Bounds.Height), PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(CaptureColor);
        }

        return Task.FromResult<Bitmap?>(bitmap);
    }

    public double ZoomFactor { get; set; } = 1;

    public string? UserAgent { get; set; }

    public bool ScriptErrorsSuppressed { get; set; }

    /// <summary>
    ///  The developer tools setting: <see langword="false"/> by default, unlike the engine hosts, so that the tests see the
    ///  WebView2 control give its own setting (true by default) to the engine.
    /// </summary>
    public bool DevToolsEnabled
    {
        get;
        set
        {
            field = value;
            Log.Add($"DevToolsEnabled {value}");
        }
    }

    public void OpenDevTools()
    {
        DevToolsOpenCount++;
        Log.Add("OpenDevTools");
    }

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

    public event EventHandler<WebViewPermissionRequestedEventArgs>? PermissionRequested;

    private readonly List<WebViewPermissionRequestedEventArgs> _permissions = [];

    /// <summary>
    ///  The page asks for permissions. <paramref name="answered"/> gets the answer once: allow, deny (also when the view is
    ///  disposed first), or <see langword="null"/> for the engine's default.
    /// </summary>
    public void RequestPermission(Action<bool?> answered, params WebViewPermissionKind[] kinds)
    {
        WebViewPermissionRequestedEventArgs? args = null;
        args = new(kinds, Source, isUserInitiated: true, (allow, _) =>
        {
            _permissions.Remove(args!);
            answered(allow);
        });
        _permissions.Add(args);
        if (PermissionRequested is { } handler)
        {
            handler(this, args);
        }
        else
        {
            args.Decide(null);
        }
    }

    public void Dispose()
    {
        if (!IsDisposed)
        {
            IsDisposed = true;
            Log.Add("Dispose");
            foreach (WebViewPermissionRequestedEventArgs permission in _permissions.ToArray())
            {
                permission.Decide(false);
            }

            Platform.RemoveWebView(this);
        }
    }

    // -----------------------------------------------------------------------------------------------------------
    // Navigation
    // -----------------------------------------------------------------------------------------------------------

    private void StartNavigation(Uri uri, string? html, bool replace, int index, bool userInitiated)
    {
        WebViewNavigationStartingEventArgs starting = new(uri, userInitiated);
        NavigationStarting?.Invoke(this, starting);
        if (starting.Cancel)
        {
            Log.Add($"Canceled {uri}");
            return;
        }

        IsLoading = true;
        ProgressChanged?.Invoke(this, new WebViewProgressChangedEventArgs(0, 100));
        _pending = (uri, html, replace, index);
        if (CompleteNavigationsImmediately)
        {
            CompleteNavigation();
        }
    }

    /// <summary>Commits and completes the pending navigation (see <see cref="CompleteNavigationsImmediately"/>).</summary>
    public void CompleteNavigation(bool success = true)
    {
        if (_pending is not { } pending)
        {
            return;
        }

        _pending = null;
        bool couldGoBack = CanGoBack;
        bool couldGoForward = CanGoForward;
        if (pending.Index >= 0)
        {
            _historyIndex = pending.Index;
        }
        else if (!pending.Replace)
        {
            if (_historyIndex < _history.Count - 1)
            {
                _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
            }

            _history.Add((pending.Uri, pending.Html));
            _historyIndex = _history.Count - 1;
        }

        string oldTitle = DocumentTitle;
        string html = pending.Html
            ?? (Pages.TryGetValue(pending.Uri.AbsoluteUri, out string? page) ? page : DefaultPage(pending.Uri));
        LoadDocument(html);
        Uri? oldSource = Source;
        Source = pending.Uri;
        Navigations.Add(pending.Uri);
        if (oldSource != Source)
        {
            SourceChanged?.Invoke(this, EventArgs.Empty);
        }

        NavigationCommitted?.Invoke(this, new WebViewNavigationEventArgs(pending.Uri));
        if (couldGoBack != CanGoBack || couldGoForward != CanGoForward)
        {
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }

        if (DocumentTitle != oldTitle)
        {
            DocumentTitleChanged?.Invoke(this, EventArgs.Empty);
        }

        ProgressChanged?.Invoke(this, new WebViewProgressChangedEventArgs(100, 100));
        IsLoading = false;
        NavigationCompleted?.Invoke(this, new WebViewNavigationCompletedEventArgs(pending.Uri, success, success ? 200 : 0));
        DispatchEvent(null, "load", bubbles: false, handle: -1);
    }

    private static string DefaultPage(Uri uri)
        => uri.AbsoluteUri == "about:blank"
            ? "<html><head></head><body></body></html>"
            : $"<html><head><title>{System.Net.WebUtility.HtmlEncode(uri.AbsoluteUri)}</title></head><body></body></html>";

    private void LoadDocument(string html)
    {
        _nodes.Clear();
        _listeners.Clear();
        _focusedElement = null;
        DocumentElement = HeadlessDomNode.ParseDocument(html, CreateNode, out string? doctype);
        Doctype = doctype;
    }

    private HeadlessDomNode CreateNode(string tag, string? text)
    {
        HeadlessDomNode node = new(_nextHandle++, tag, text);
        _nodes[node.Handle] = node;
        return node;
    }

    private HeadlessDomNode? FindTitle()
        => DocumentElement.ElementChildren.FirstOrDefault(n => n.TagName == "HEAD")?.ElementChildren.FirstOrDefault(n => n.TagName == "TITLE");

    // -----------------------------------------------------------------------------------------------------------
    // Simulation (the user and the page)
    // -----------------------------------------------------------------------------------------------------------

    /// <summary>The user follows a link (or the page sets <c>location</c>): a navigation the host did not start.</summary>
    public void SimulateLinkNavigation(Uri uri) => StartNavigation(uri, null, replace: false, index: -1, userInitiated: true);

    /// <summary>The page asks for a new window. Returns whether the host canceled it.</summary>
    public bool SimulateNewWindow(Uri uri)
    {
        WebViewNewWindowRequestedEventArgs e = new(uri);
        NewWindowRequested?.Invoke(this, e);
        if (!e.Cancel)
        {
            StartNavigation(uri, null, replace: false, index: -1, userInitiated: true);
        }

        return e.Cancel;
    }

    /// <summary>The mouse moves over a link: the status text changes.</summary>
    public void SimulateStatusText(string text)
    {
        StatusText = text;
        StatusTextChanged?.Invoke(this, new WebViewStatusTextChangedEventArgs(text));
    }

    /// <summary>The user clicks in the page: the view takes the focus.</summary>
    public void SimulateClickInside()
    {
        HasFocus = true;
        GotFocus?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Tab (or Shift+Tab) moves past the last (first) element of the page.</summary>
    public void SimulateTabOut(bool forward)
    {
        HasFocus = false;
        FocusLeaving?.Invoke(this, new WebViewFocusLeavingEventArgs(forward));
    }

    /// <summary>The user asks for the context menu. Returns whether the engine menu was suppressed.</summary>
    public bool SimulateContextMenu(Point location)
    {
        WebViewContextMenuRequestedEventArgs e = new(location);
        ContextMenuRequested?.Invoke(this, e);
        return e.Cancel;
    }

    /// <summary>A key is pressed in the page. Returns whether the host handled it (the page does not see it).</summary>
    public bool SimulateAcceleratorKey(Keys keyData)
    {
        WebViewAcceleratorKeyEventArgs e = new(keyData);
        AcceleratorKeyPressed?.Invoke(this, e);
        return e.Handled;
    }

    public void SimulateDownload(Uri uri) => DownloadStarting?.Invoke(this, new WebViewNavigationStartingEventArgs(uri));

    /// <summary>An uncaught script error, as the bridge reports it (or the engine when the page has no bridge).</summary>
    public void SimulateScriptError(string message, int line)
    {
        if (HasBridge)
        {
            PostToHost(new JsonObject { ["t"] = "error", ["message"] = message, ["url"] = Source?.AbsoluteUri ?? string.Empty, ["line"] = line });
        }
        else
        {
            ScriptError?.Invoke(this, new WebViewScriptErrorEventArgs(message, Source?.AbsoluteUri ?? string.Empty, line));
        }
    }

    /// <summary>
    ///  The page calls <c>window.external.<paramref name="method"/>(<paramref name="args"/>)</c>. Returns the result
    ///  (string, double, bool or null); throws <see cref="InvalidOperationException"/> with the host's error.
    /// </summary>
    public object? SimulateExternalCall(string method, params object?[] args)
    {
        JsonArray array = [];
        foreach (object? arg in args)
        {
            array.Add(arg is HeadlessDomNode node ? new JsonObject { ["$el"] = node.Handle, ["tag"] = node.TagName } : JsonValue.Create(arg));
        }

        JsonObject message = new() { ["t"] = "ext", ["m"] = method, ["a"] = array };
        string? reply;
        if (SupportsSynchronousMessages)
        {
            WebMessageReceivedEventArgs e = new(message.ToJsonString(), isSynchronous: true);
            WebMessageReceived?.Invoke(this, e);
            reply = e.Reply;
        }
        else
        {
            int id = ++_externalCallId;
            message["id"] = id;
            _lastExternalReply = null;
            PostToHost(message);
            reply = _lastExternalReply;
        }

        if (reply is null)
        {
            throw new InvalidOperationException("The host did not answer.");
        }

        using JsonDocument document = JsonDocument.Parse(reply);
        if (document.RootElement.TryGetProperty("e", out JsonElement error))
        {
            throw new InvalidOperationException(error.GetString());
        }

        return document.RootElement.TryGetProperty("r", out JsonElement r) ? ToClr(r) : null;
    }

    /// <summary>The page sends <paramref name="message"/> with <c>window.__wfntPostMessage</c>.</summary>
    public void SimulateWebMessage(string message) => WebMessageReceived?.Invoke(this, new WebMessageReceivedEventArgs(message));

    /// <summary>
    ///  The page sends <paramref name="message"/> with <c>window.__wfntSendSync</c> and waits for the reply (requires
    ///  <see cref="SupportsSynchronousMessages"/>). Returns the reply, or <see langword="null"/>.
    /// </summary>
    public string? SimulateSynchronousWebMessage(string message)
    {
        if (!SupportsSynchronousMessages)
        {
            throw new InvalidOperationException("The view does not support synchronous messages (SupportsSynchronousMessages).");
        }

        WebMessageReceivedEventArgs e = new(message, isSynchronous: true);
        WebMessageReceived?.Invoke(this, e);
        return e.Reply;
    }

    /// <summary>The user acts on an element: raises the DOM event <paramref name="eventName"/> ("click", "mouseover"...).</summary>
    public void SimulateDomEvent(HeadlessDomNode element, string eventName, JsonObject? info = null)
    {
        bool bubbles = eventName is not ("focus" or "blur" or "mouseenter" or "mouseleave" or "load" or "unload" or "scroll");
        if (eventName == "click")
        {
            Clicked.Add(element);
        }

        DispatchEvent(element, eventName, bubbles, element.Handle, info);
    }

    private void DispatchEvent(HeadlessDomNode? element, string eventName, bool bubbles, int handle, JsonObject? info = null)
    {
        List<int> path = [handle];
        if (bubbles && element is not null)
        {
            for (HeadlessDomNode? n = element.Parent; n is not null; n = n.Parent)
            {
                path.Add(n.Handle);
            }

            path.Add(0);
            path.Add(-1);
        }

        foreach (int h in path)
        {
            if (_listeners.Contains((h, eventName)))
            {
                JsonObject ev = info is null ? [] : (JsonObject)info.DeepClone();
                ev["type"] = eventName;
                if (element is not null && eventName is "mouseover" or "mouseenter")
                {
                    ev["to"] = new JsonObject { ["$el"] = element.Handle, ["tag"] = element.TagName };
                }

                PostToHost(new JsonObject { ["t"] = "event", ["h"] = h, ["e"] = eventName, ["ev"] = ev });
            }
        }
    }

    private void PostToHost(JsonObject message)
        => WebMessageReceived?.Invoke(this, new WebMessageReceivedEventArgs(message.ToJsonString()));

    // -----------------------------------------------------------------------------------------------------------
    // The DOM protocol (see WebBrowserScriptBridge)
    // -----------------------------------------------------------------------------------------------------------

    private string Dom(string requestJson)
    {
        JsonObject result = [];
        try
        {
            JsonObject request = JsonNode.Parse(requestJson)!.AsObject();
            result["r"] = Evaluate(request);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or KeyNotFoundException or FormatException or NullReferenceException)
        {
            result = new JsonObject { ["e"] = ex.Message };
        }

        return result.ToJsonString();
    }

    private HeadlessDomNode Node(JsonObject request, string key = "h")
    {
        int handle = request[key]?.GetValue<int>() ?? 0;
        if (handle == 0)
        {
            return DocumentElement;
        }

        return _nodes.TryGetValue(handle, out HeadlessDomNode? node) ? node : throw new InvalidOperationException("The element is no longer available.");
    }

    private static JsonNode? El(HeadlessDomNode? node)
        => node is null || node.IsText ? null : new JsonObject { ["$el"] = node.Handle, ["tag"] = node.TagName };

    private static JsonArray List(IEnumerable<HeadlessDomNode> nodes) => [.. nodes.Where(n => !n.IsText).Select(El)];

    private IEnumerable<HeadlessDomNode> All => DocumentElement.DescendantsAndSelf().Where(n => !n.IsText);

    private JsonNode? Evaluate(JsonObject a)
    {
        string op = a["op"]!.GetValue<string>();
        int handle = a["h"]?.GetValue<int>() ?? 0;
        switch (op)
        {
            case "doc":
                return new JsonObject
                {
                    ["title"] = DocumentTitleOrEmpty(),
                    ["url"] = Source?.AbsoluteUri ?? "about:blank",
                    ["contentType"] = "text/html",
                    ["charset"] = "UTF-8",
                    ["domain"] = Source?.Host ?? string.Empty,
                    ["cookie"] = Cookie,
                    ["dir"] = DocumentElement.GetAttribute("dir") ?? string.Empty,
                    ["readyState"] = IsLoading ? "loading" : "complete",
                    ["hasFocus"] = HasFocus,
                    ["html"] = (Doctype is null ? string.Empty : $"<!DOCTYPE {Doctype}>") + DocumentElement.OuterHtml,
                };
            case "byId":
                return El(GetElementById(a["id"]!.GetValue<string>()));
            case "byTag":
                {
                    string tag = a["tag"]!.GetValue<string>();
                    IEnumerable<HeadlessDomNode> scope = handle == 0 ? All : Node(a).DescendantElements();
                    return List(tag == "*" ? scope : scope.Where(n => string.Equals(n.TagName, tag, StringComparison.OrdinalIgnoreCase)));
                }

            case "byName":
                return List(All.Where(n => n.GetAttribute("name") == a["name"]!.GetValue<string>()));
            case "coll":
                {
                    string n = a["n"]!.GetValue<string>();
                    return n switch
                    {
                        "links" => List(All.Where(e => e.TagName is "A" or "AREA" && e.GetAttribute("href") is not null)),
                        "images" => List(All.Where(e => e.TagName == "IMG")),
                        "forms" => List(All.Where(e => e.TagName == "FORM")),
                        _ => List(handle == 0 ? All : Node(a).DescendantElements()),
                    };
                }

            case "children":
                return List(Node(a).ElementChildren);
            case "body":
                return El(Body);
            case "active":
                return El(_focusedElement ?? Body);
            case "fromPoint":
                return El(Body);
            case "create":
                return El(CreateNode(a["tag"]!.GetValue<string>().ToUpperInvariant(), null));
            case "rel":
                {
                    HeadlessDomNode node = Node(a);
                    return a["r"]!.GetValue<string>() switch
                    {
                        "parent" or "offsetParent" => El(node.Parent),
                        "first" => El(node.ElementChildren.FirstOrDefault()),
                        _ => El(node.Parent?.ElementChildren.SkipWhile(n => n != node).Skip(1).FirstOrDefault()),
                    };
                }

            case "get":
                return GetProperty(handle, a["p"]!.GetValue<string>());
            case "set":
                SetProperty(handle, a["p"]!.GetValue<string>(), a["v"]);
                return null;
            case "getAttr":
                return Node(a).GetAttribute(a["n"]!.GetValue<string>()) ?? string.Empty;
            case "setAttr":
                Node(a).SetAttribute(a["n"]!.GetValue<string>(), a["v"]?.ToString() ?? string.Empty);
                return null;
            case "style":
                if (a.ContainsKey("v"))
                {
                    Node(a).SetAttribute("style", a["v"]?.ToString());
                    return null;
                }

                return Node(a).GetAttribute("style") ?? string.Empty;
            case "rect":
                {
                    HeadlessDomNode node = Node(a);
                    int Prop(string name) => node.Properties.TryGetValue(name, out object? v) && v is int i ? i : 0;
                    return new JsonObject { ["x"] = Prop("scrollLeft"), ["y"] = Prop("scrollTop"), ["w"] = 0, ["h"] = 0 };
                }

            case "call":
                return Call(handle, a["m"]!.GetValue<string>(), a["args"] as JsonArray ?? []);
            case "invoke":
                {
                    string name = a["n"]!.GetValue<string>();
                    if (!ScriptFunctions.TryGetValue(name, out Func<object?[], object?>? function))
                    {
                        throw new InvalidOperationException($"{name} is not a function");
                    }

                    object?[] args = [.. (a["args"] as JsonArray ?? []).Select(ToClrNode)];
                    return FromClr(function(args));
                }

            case "insert":
                {
                    HeadlessDomNode node = Node(a);
                    HeadlessDomNode child = Node(a, "c");
                    switch (a["w"]?.GetValue<string>())
                    {
                        case "beforebegin":
                            node.Parent?.InsertChild(node.Parent.Children.IndexOf(node), child);
                            break;
                        case "afterbegin":
                            node.InsertChild(0, child);
                            break;
                        case "afterend":
                            node.Parent?.InsertChild(node.Parent.Children.IndexOf(node) + 1, child);
                            break;
                        default:
                            node.AppendChild(child);
                            break;
                    }

                    return El(child);
                }

            case "raise":
                SimulateDomEvent(Node(a), a["e"]!.GetValue<string>());
                return null;
            case "listen":
                {
                    (int, string) key = (handle, a["e"]!.GetValue<string>());
                    if (a["off"]?.GetValue<bool>() == true)
                    {
                        _listeners.Remove(key);
                    }
                    else
                    {
                        _listeners.Add(key);
                    }

                    return null;
                }

            case "exec":
                Log.Add($"ExecCommand {a["c"]}");
                return true;
            case "history":
                if (a["n"]!.GetValue<string>() == "go")
                {
                    int delta = a["v"]!.GetValue<int>();
                    int target = _historyIndex + delta;
                    if (target >= 0 && target < _history.Count)
                    {
                        (Uri uri, string? html) = _history[target];
                        StartNavigation(uri, html, replace: false, index: target, userInitiated: false);
                    }

                    return null;
                }

                return _history.Count;
            case "window":
                if (a["m"]!.GetValue<string>() == "info")
                {
                    return new JsonObject
                    {
                        ["name"] = WindowName, ["x"] = Host.Bounds.X + Bounds.X, ["y"] = Host.Bounds.Y + Bounds.Y,
                        ["w"] = Bounds.Width, ["h"] = Bounds.Height, ["status"] = WindowStatus, ["closed"] = false, ["frames"] = 0,
                    };
                }

                return null;
            default:
                throw new InvalidOperationException($"Unknown operation {op}.");
        }
    }

    /// <summary>The <c>window.name</c> of the page.</summary>
    public string WindowName { get; set; } = string.Empty;

    /// <summary>The <c>window.status</c> of the page.</summary>
    public string WindowStatus { get; set; } = string.Empty;

    private string DocumentTitleOrEmpty() => FindTitle()?.InnerText.Trim() ?? string.Empty;

    private JsonNode? GetProperty(int handle, string property)
    {
        if (handle == -1)
        {
            return property switch
            {
                "name" => WindowName,
                "status" => WindowStatus,
                _ => null,
            };
        }

        if (handle == 0)
        {
            return property switch
            {
                "title" => DocumentTitleOrEmpty(),
                "cookie" => Cookie,
                "dir" => DocumentElement.GetAttribute("dir") ?? string.Empty,
                _ => DocumentElement.Properties.TryGetValue("document." + property, out object? value) ? FromClr(value) : null,
            };
        }

        HeadlessDomNode node = _nodes.TryGetValue(handle, out HeadlessDomNode? n) ? n : throw new InvalidOperationException("The element is no longer available.");
        return property switch
        {
            "id" or "className" or "title" or "href" or "src" or "name" or "type" =>
                node.GetAttribute(property == "className" ? "class" : property) ?? string.Empty,
            "tagName" => node.TagName,
            "innerHTML" => node.InnerHtml,
            "outerHTML" => node.OuterHtml,
            "innerText" or "textContent" or "outerText" => node.InnerText,
            "disabled" => node.GetAttribute("disabled") is not null,
            "tabIndex" => int.TryParse(node.GetAttribute("tabindex"), out int tab) ? tab : (node.TagName is "A" or "INPUT" or "BUTTON" or "SELECT" or "TEXTAREA" ? 0 : -1),
            "value" => node.Properties.TryGetValue("value", out object? v) ? FromClr(v) : node.GetAttribute("value") ?? string.Empty,
            _ => node.Properties.TryGetValue(property, out object? value) ? FromClr(value) : (node.GetAttribute(property) is { } attribute ? attribute : null),
        };
    }

    private void SetProperty(int handle, string property, JsonNode? value)
    {
        object? clr = ToClrNode(value);
        string text = clr switch
        {
            null => string.Empty,
            double d => HeadlessDomNode.Format(d),
            bool b => b ? "true" : "false",
            _ => clr.ToString() ?? string.Empty,
        };

        if (handle == -1)
        {
            if (property == "name")
            {
                WindowName = text;
            }
            else if (property == "status")
            {
                WindowStatus = text;
                SimulateStatusText(text);
            }

            return;
        }

        if (handle == 0)
        {
            switch (property)
            {
                case "title":
                    {
                        string oldTitle = DocumentTitle;
                        HeadlessDomNode head = DocumentElement.ElementChildren.First(n => n.TagName == "HEAD");
                        HeadlessDomNode title = FindTitle() ?? CreateAndAppend(head, "TITLE");
                        title.Children.Clear();
                        title.AppendChild(CreateNode("#text", text));
                        if (oldTitle != DocumentTitle)
                        {
                            DocumentTitleChanged?.Invoke(this, EventArgs.Empty);
                        }

                        break;
                    }

                case "cookie":
                    Cookie = string.IsNullOrEmpty(Cookie) ? text : Cookie + "; " + text;
                    break;
                case "dir":
                    DocumentElement.SetAttribute("dir", text);
                    break;
                default:
                    DocumentElement.Properties["document." + property] = clr;
                    break;
            }

            return;
        }

        HeadlessDomNode node = _nodes.TryGetValue(handle, out HeadlessDomNode? n) ? n : throw new InvalidOperationException("The element is no longer available.");
        switch (property)
        {
            case "id" or "title" or "href" or "src" or "name" or "type":
                node.SetAttribute(property, text);
                break;
            case "className":
                node.SetAttribute("class", text);
                break;
            case "innerHTML":
                node.Children.Clear();
                foreach (HeadlessDomNode child in HeadlessDomNode.ParseFragment(text, CreateNode))
                {
                    node.AppendChild(child);
                }

                break;
            case "outerHTML":
                if (node.Parent is { } parent)
                {
                    int index = parent.Children.IndexOf(node);
                    node.Remove();
                    foreach (HeadlessDomNode child in HeadlessDomNode.ParseFragment(text, CreateNode))
                    {
                        parent.InsertChild(index++, child);
                    }
                }

                break;
            case "innerText" or "textContent":
                node.Children.Clear();
                node.AppendChild(CreateNode("#text", text));
                break;
            case "outerText":
                if (node.Parent is { } textParent)
                {
                    int index = textParent.Children.IndexOf(node);
                    node.Remove();
                    textParent.InsertChild(index, CreateNode("#text", text));
                }

                break;
            case "disabled":
                node.SetAttribute("disabled", clr is true ? string.Empty : null);
                break;
            case "tabIndex":
                node.SetAttribute("tabindex", text);
                break;
            default:
                node.Properties[property] = clr is double d && d == Math.Floor(d) && Math.Abs(d) < int.MaxValue ? (int)d : clr;
                break;
        }
    }

    private HeadlessDomNode CreateAndAppend(HeadlessDomNode parent, string tag)
    {
        HeadlessDomNode node = CreateNode(tag, null);
        parent.AppendChild(node);
        return node;
    }

    private JsonNode? Call(int handle, string method, JsonArray args)
    {
        object?[] values = [.. args.Select(ToClrNode)];
        if (handle == -1)
        {
            switch (method)
            {
                case "alert":
                    Dialogs.Add($"alert: {values.FirstOrDefault()}");
                    return null;
                case "confirm":
                    Dialogs.Add($"confirm: {values.FirstOrDefault()}");
                    return DialogResult is bool b && b;
                case "prompt":
                    Dialogs.Add($"prompt: {values.FirstOrDefault()}");
                    return DialogResult is string s ? s : null;
                case "focus":
                    HasFocus = true;
                    return null;
                case "blur":
                    HasFocus = false;
                    return null;
                case "print":
                    Log.Add("Print");
                    return null;
                case "open":
                    {
                        string url = values.FirstOrDefault()?.ToString() ?? "about:blank";
                        string target = values.Skip(1).FirstOrDefault()?.ToString() ?? "_blank";
                        Uri uri = new(Source ?? new Uri("about:blank"), url);
                        if (target is "_self" or "_top" or "_parent")
                        {
                            SimulateLinkNavigation(uri);
                        }
                        else
                        {
                            SimulateNewWindow(uri);
                        }

                        return null;
                    }

                default:
                    Log.Add($"window.{method}");
                    return null;
            }
        }

        if (handle == 0)
        {
            switch (method)
            {
                case "write":
                    foreach (HeadlessDomNode child in HeadlessDomNode.ParseFragment(string.Concat(values), CreateNode))
                    {
                        Body.AppendChild(child);
                    }

                    return null;
                case "open":
                    LoadDocument("<html><head></head><body></body></html>");
                    return null;
                default:
                    Log.Add($"document.{method}");
                    return null;
            }
        }

        HeadlessDomNode node = _nodes.TryGetValue(handle, out HeadlessDomNode? n) ? n : throw new InvalidOperationException("The element is no longer available.");
        switch (method)
        {
            case "click":
                SimulateDomEvent(node, "click");
                return null;
            case "focus":
                {
                    HeadlessDomNode? old = _focusedElement;
                    if (old is not null && old != node)
                    {
                        SimulateDomEvent(old, "blur");
                        SimulateDomEvent(old, "focusout");
                    }

                    _focusedElement = node;
                    SimulateDomEvent(node, "focus");
                    SimulateDomEvent(node, "focusin");
                    return null;
                }

            case "blur":
                if (_focusedElement == node)
                {
                    _focusedElement = null;
                    SimulateDomEvent(node, "blur");
                    SimulateDomEvent(node, "focusout");
                }

                return null;
            case "scrollIntoView":
                ScrolledIntoView.Add(node);
                return null;
            case "getAttribute":
                return node.GetAttribute(values.FirstOrDefault()?.ToString() ?? string.Empty);
            case "setAttribute":
                node.SetAttribute(values[0]?.ToString() ?? string.Empty, values.Skip(1).FirstOrDefault()?.ToString() ?? string.Empty);
                return null;
            case "appendChild" when values.FirstOrDefault() is HeadlessDomNode child:
                node.AppendChild(child);
                return El(child);
            default:
                // Not a method: a property read, as the bridge does.
                return GetProperty(handle, method);
        }
    }

    private object? ToClrNode(JsonNode? node)
    {
        if (node is JsonObject o && o["$el"] is JsonNode h && _nodes.TryGetValue(h.GetValue<int>(), out HeadlessDomNode? element))
        {
            return element;
        }

        return node is null ? null : ToClr(JsonSerializer.Deserialize<JsonElement>(node.ToJsonString()));
    }

    private static object? ToClr(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Array => value.EnumerateArray().Select(ToClr).ToArray(),
        JsonValueKind.Object => value.GetRawText(),
        _ => null,
    };

    private static JsonNode? FromClr(object? value) => value switch
    {
        null => null,
        HeadlessDomNode node => El(node),
        JsonNode json => json.DeepClone(),
        string s => s,
        bool b => b,
        int i => i,
        double d => d,
        IConvertible c and not char => c.ToDouble(System.Globalization.CultureInfo.InvariantCulture),
        object?[] array => new JsonArray([.. array.Select(FromClr)]),
        _ => value.ToString(),
    };
}
