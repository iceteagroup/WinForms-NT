// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Text.Json;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// The engine side of WebBrowser: the IPlatformWebView lifetime, its events mapped to the Windows Forms events, the
// placement of the view on the control (bounds and visible region in the window), the focus hand-off, the placeholder
// painted when the platform has no engine, and the script bridge used by the Html* classes and ObjectForScripting.
public partial class WebBrowser
{
    /// <summary>The text painted when the platform has no web engine.</summary>
    internal const string NTNoEngineText = "Web content is not available on this platform";

    /// <summary>How long a synchronous script call (the Html* classes) waits for the engine.</summary>
    internal static TimeSpan NTScriptTimeout { get; set; } = TimeSpan.FromSeconds(10);

    private NTWebViewSite? _siteField;
    private Action<IPlatformWebView>? _pendingNavigation;
    private string? _pendingTargetFrameName;
    private int _documentGeneration;
    private readonly Dictionary<(int Handle, string Event), List<Delegate>> _htmlHandlers = [];

    /// <summary>The engine view, or <see langword="null"/> when the control is not shown or the platform has no engine.</summary>
    /// <summary>The hosting of the engine view: lifetime, placement, focus hand-off (shared with the WebView2 control).</summary>
    private NTWebViewSite NTSite => _siteField ??= new NTWebViewSite(this, AttachView, DetachView);

    internal IPlatformWebView? NTWebView => NTSite.View;

    /// <summary>A picture of the page from the engine (<see cref="IPlatformWebView.CaptureAsync"/>), or <see langword="null"/>.</summary>
    internal Task<Bitmap?> NTCaptureAsync() => NTSite.View?.CaptureAsync() ?? Task.FromResult<Bitmap?>(null);

    /// <summary>Whether the control was shown on a platform without a web engine (it paints a placeholder).</summary>
    internal bool NTHasNoEngine => NTSite.NoEngine;

    internal int NTDocumentGeneration => _documentGeneration;

    private Version NTEngineVersion => NTSite.View!.EngineVersion;

    // ---------------------------------------------------------------------------------------------------------
    // View lifetime
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        CreateView();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        DestroyViewKeepingPage();
        base.OnHandleDestroyed(e);
    }

    /// <summary>Destroys the view; the page is loaded again when a view is created (another window, handle recreated).</summary>
    private void DestroyViewKeepingPage()
    {
        Uri? source = NTSite.View?.Source;
        NTSite.DestroyView();
        if (source is not null && _pendingNavigation is null && !Disposing && !IsDisposed && source.AbsoluteUri != BlankUrl)
        {
            _pendingNavigation = view => view.Navigate(source);
        }
    }

    /// <summary>The engine view is a child of one window: moved to another window, the control needs a new view.</summary>
    private void EnsureViewInCurrentWindow()
    {
        if (NTSite.IsInOtherWindow)
        {
            DestroyViewKeepingPage();
        }

        if (NTSite.View is null && NTSite.CurrentWindow is not null && !NTSite.NoEngine)
        {
            CreateView();
        }
    }

    private void CreateView()
    {
        // On a design surface the control shows an empty page, as in the Windows Forms designer: no engine (the
        // designer's platform has none, and a page would run while the form is designed). The WebView2 control does
        // the same.
        if (NTSite.View is not null || DesignMode)
        {
            return;
        }

        IPlatformWebView? view = NTSite.CreateView();
        if (view is null)
        {
            if (NTSite.NoEngine)
            {
                _pendingNavigation = null;
            }

            return;
        }

        if (_pendingNavigation is { } pending)
        {
            _pendingNavigation = null;
            pending(view);
        }
    }

    private void AttachView(IPlatformWebView view)
    {
        view.ScriptErrorsSuppressed = _scriptErrorsSuppressed;
        view.AddScriptToExecuteOnDocumentCreated(WebBrowserScriptBridge.Script);
        view.NavigationStarting += OnViewNavigationStarting;
        view.NavigationCommitted += OnViewNavigationCommitted;
        view.NavigationCompleted += OnViewNavigationCompleted;
        view.DocumentTitleChanged += OnViewDocumentTitleChanged;
        view.HistoryChanged += OnViewHistoryChanged;
        view.NewWindowRequested += OnViewNewWindowRequested;
        view.ProgressChanged += OnViewProgressChanged;
        view.StatusTextChanged += OnViewStatusTextChanged;
        view.WebMessageReceived += OnViewWebMessageReceived;
        view.ContextMenuRequested += OnViewContextMenuRequested;
        view.AcceleratorKeyPressed += OnViewAcceleratorKeyPressed;
        view.DownloadStarting += OnViewDownloadStarting;
        view.ScriptError += OnViewScriptError;
    }

    private void DetachView(IPlatformWebView view)
    {
        view.NavigationStarting -= OnViewNavigationStarting;
        view.NavigationCommitted -= OnViewNavigationCommitted;
        view.NavigationCompleted -= OnViewNavigationCompleted;
        view.DocumentTitleChanged -= OnViewDocumentTitleChanged;
        view.HistoryChanged -= OnViewHistoryChanged;
        view.NewWindowRequested -= OnViewNewWindowRequested;
        view.ProgressChanged -= OnViewProgressChanged;
        view.StatusTextChanged -= OnViewStatusTextChanged;
        view.WebMessageReceived -= OnViewWebMessageReceived;
        view.ContextMenuRequested -= OnViewContextMenuRequested;
        view.AcceleratorKeyPressed -= OnViewAcceleratorKeyPressed;
        view.DownloadStarting -= OnViewDownloadStarting;
        view.ScriptError -= OnViewScriptError;

        _readyState = WebBrowserReadyState.Uninitialized;
        _documentGeneration++;
        _htmlHandlers.Clear();
        CanGoBackInternal = false;
        CanGoForwardInternal = false;
    }

    /// <summary>Runs <paramref name="action"/> on the view now, or when the view is created.</summary>
    private void NTRunOrQueue(Action<IPlatformWebView> action)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (DesignMode)
        {
            return;
        }

        if (NTSite.View is { } view)
        {
            action(view);
        }
        else if (!NTSite.NoEngine)
        {
            _pendingNavigation = action;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Engine events -> Windows Forms events
    // ---------------------------------------------------------------------------------------------------------

    private void OnViewNavigationStarting(object? sender, WebViewNavigationStartingEventArgs e)
    {
        // As DWebBrowserEvents2.BeforeNavigate2: navigation is always allowed until the first document completed.
        if (!AllowNavigation && _haveNavigated)
        {
            e.Cancel = true;
            return;
        }

        string? frame = e.TargetFrameName ?? _pendingTargetFrameName ?? string.Empty;
        _pendingTargetFrameName = null;
        WebBrowserNavigatingEventArgs args = new(e.Uri, frame);
        OnNavigating(args);
        e.Cancel = args.Cancel;
        if (!e.Cancel && Document is null)
        {
            _readyState = WebBrowserReadyState.Loading;
        }
    }

    private void OnViewNavigationCommitted(object? sender, WebViewNavigationEventArgs e)
    {
        // A new document: elements and event handlers of the previous one are gone.
        _documentGeneration++;
        _htmlHandlers.Clear();
        _readyState = WebBrowserReadyState.Interactive;

        WebBrowserEncryptionLevel level = e.Uri?.Scheme == Uri.UriSchemeHttps ? WebBrowserEncryptionLevel.Bit128 : WebBrowserEncryptionLevel.Insecure;
        if (level != _encryptionLevel)
        {
            _encryptionLevel = level;
            OnEncryptionLevelChanged(EventArgs.Empty);
        }

        AutoCompleteHistory.NTAddNavigatedUrl(e.Uri);
        OnNavigated(new WebBrowserNavigatedEventArgs(e.Uri));
    }

    private void OnViewNavigationCompleted(object? sender, WebViewNavigationCompletedEventArgs e)
    {
        _haveNavigated = true;
        _readyState = WebBrowserReadyState.Complete;
        if (!_scrollBarsEnabled)
        {
            ApplyScrollBarsEnabled();
        }

        OnDocumentCompleted(new WebBrowserDocumentCompletedEventArgs(e.Uri));
    }

    private void OnViewDocumentTitleChanged(object? sender, EventArgs e) => OnDocumentTitleChanged(EventArgs.Empty);

    private void OnViewHistoryChanged(object? sender, EventArgs e)
    {
        if (NTSite.View is { } view)
        {
            CanGoBackInternal = view.CanGoBack;
            CanGoForwardInternal = view.CanGoForward;
        }
    }

    private void OnViewNewWindowRequested(object? sender, WebViewNewWindowRequestedEventArgs e)
    {
        CancelEventArgs args = new();
        OnNewWindow(args);
        e.Cancel = args.Cancel;
    }

    private void OnViewProgressChanged(object? sender, WebViewProgressChangedEventArgs e)
        => OnProgressChanged(new WebBrowserProgressChangedEventArgs(e.Current, e.Maximum));

    private void OnViewStatusTextChanged(object? sender, WebViewStatusTextChangedEventArgs e)
    {
        _statusText = e.Text ?? string.Empty;
        OnStatusTextChanged(EventArgs.Empty);
    }

    private void OnViewDownloadStarting(object? sender, WebViewNavigationStartingEventArgs e) => OnFileDownload(EventArgs.Empty);

    private void OnViewContextMenuRequested(object? sender, WebViewContextMenuRequestedEventArgs e)
    {
        if (IsWebBrowserContextMenuEnabled)
        {
            return;
        }

        // As IDocHostUIHandler.ShowContextMenu: no engine menu; the control's ContextMenuStrip, if any, instead.
        e.Cancel = true;
        if (ContextMenuStrip is { } menu)
        {
            bool keyboard = e.Location.X == -1;
            Point client = keyboard ? new Point(Width / 2, Height / 2) : e.Location;
            if (ClientRectangle.Contains(client))
            {
                menu.Show(this, client);
            }
        }
    }

    private void OnViewAcceleratorKeyPressed(object? sender, WebViewAcceleratorKeyEventArgs e)
    {
        // The form sees the keys first (menu shortcuts, ProcessCmdKey overrides), as with the ActiveX control.
        Message msg = Message.Create(this, Message.WM_KEYDOWN, (nint)(e.KeyData & Keys.KeyCode), 0);
        if (ProcessCmdKey(ref msg, e.KeyData))
        {
            e.Handled = true;
            return;
        }

        if (!WebBrowserShortcutsEnabled && Enum.IsDefined((Shortcut)(int)e.KeyData))
        {
            e.Handled = true;
        }
    }

    private void OnViewScriptError(object? sender, WebViewScriptErrorEventArgs e) => NTRaiseScriptError(e.Message, e.Url, e.LineNumber);

    private void NTRaiseScriptError(string message, string url, int line)
    {
        HtmlElementErrorEventArgs args = new(message, url, line);
        if (_htmlHandlers.TryGetValue((HtmlWindow.Handle, "error"), out List<Delegate>? handlers))
        {
            HtmlWindow window = new(new HtmlDocument(this, _documentGeneration));
            foreach (Delegate handler in handlers.ToArray())
            {
                if (handler is HtmlElementErrorEventHandler errorHandler)
                {
                    errorHandler(window, args);
                }
            }
        }

        if (!args.Handled && !ScriptErrorsSuppressed)
        {
            Debug.WriteLine($"Script error: {message} ({url}:{line})");
        }
    }

    private void ApplyScrollBarsEnabled()
        => NTRunScriptNoWait(_scrollBarsEnabled
            ? "document.documentElement && (document.documentElement.style.overflow = '')"
            : "document.documentElement && (document.documentElement.style.overflow = 'hidden')");

    // ---------------------------------------------------------------------------------------------------------
    // Placement: bounds and visible region in the window
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Pushes the placement of every shown web view (after layout, scrolling, moves). Called by the window manager.</summary>
    internal static void NTSyncPlacements() => NTWebViewSite.SyncPlacements();

    /// <summary>The bounds of the view in the window (surface coordinates).</summary>
    internal Rectangle NTViewBounds => NTSite.ViewBounds;

    /// <summary>Computes the bounds and the visible region of the control and gives them to the view when they changed.</summary>
    internal void NTSyncPlacement() => NTSite.SyncPlacement();

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        NTSyncPlacement();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        NTSyncPlacement();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        NTSyncPlacement();
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        EnsureViewInCurrentWindow();
        NTSyncPlacement();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Focus
    // ---------------------------------------------------------------------------------------------------------

    protected override void Select(bool directed, bool forward)
    {
        NTSite.OnSelect(directed, forward);
        base.Select(directed, forward);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        NTSite.OnOwnerGotFocus();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        NTSite.OnOwnerLostFocus();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Painting
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        using (var brush = NTTheme.Resolve(SystemColors.Window).GetCachedSolidBrushScope())
        {
            g.FillRectangle(brush, ClientRectangle);
        }

        if (NTSite.PaintOffscreen(g))
        {
            return;
        }

        if (NTSite.NoEngine && !DesignMode)
        {
            TextRenderer.DrawText(
                g,
                NTWebViewSite.EngineNotice ?? NTNoEngineText,
                Font,
                ClientRectangle,
                NTTheme.Resolve(SystemColors.GrayText),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        // OnPaint fills the whole control.
    }

    // ---------------------------------------------------------------------------------------------------------
    // Input of offscreen engines (WebKitGTK): the control receives it and gives it to the engine
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The cursor of an offscreen engine's page, unless the application set <see cref="Control.Cursor"/>.</summary>
    protected override Cursor DefaultCursor => NTSite.PageCursor ?? base.DefaultCursor;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        NTSite.OnOwnerMouse(WebViewMouseKind.Move, e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        NTSite.OnOwnerMouse(WebViewMouseKind.Down, e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        NTSite.OnOwnerMouse(WebViewMouseKind.Up, e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        NTSite.OnOwnerMouse(WebViewMouseKind.Wheel, e);
    }

    /// <summary>A sideways wheel, which Windows Forms has no event for: the page scrolls by it.</summary>
    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        if (deltaX != 0)
        {
            NTSite.OnOwnerMouse(WebViewMouseKind.HorizontalWheel, new MouseEventArgs(MouseButtons.None, 0, location, deltaX));
        }

        return base.NTOnMouseWheel(location, deltaX, deltaY) || (deltaX != 0 && NTSite.IsOffscreen);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        NTSite.OnOwnerMouse(WebViewMouseKind.Leave, null);
    }

    protected override bool IsInputKey(Keys keyData) => NTSite.IsOwnerInputKey(keyData) || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!WebBrowserShortcutsEnabled && Enum.IsDefined((Shortcut)(int)e.KeyData))
        {
            e.Handled = true;
        }

        NTSite.OnOwnerKey(e, down: true);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        NTSite.OnOwnerKey(e, down: false);
    }

    internal override void NTOnTextComposition(string text, int cursor, int selectionLength)
    {
        base.NTOnTextComposition(text, cursor, selectionLength);
        NTSite.OnOwnerComposition(text, cursor);
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        NTSite.OnOwnerKeyPress(e);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Script bridge
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Runs a script and waits for its JSON result, processing the platform events meanwhile (engines answer
    ///  asynchronously). Returns <see langword="null"/> when there is no view, on timeout or on error.
    /// </summary>
    internal string? NTRunScript(string script)
    {
        if (NTSite.View is not { } view || NTSite.ScriptDialogOpen)
        {
            // While alert, confirm or prompt is open the page runs no script: waiting would only block the dialog.
            return null;
        }

        Task<string> task = view.ExecuteScriptAsync(script);
        if (!task.IsCompleted && !Application.CanBlock)
        {
            // The answer cannot be waited for where the platform cannot block (a browser without JSPI): no result, as
            // on a timeout. The synchronous DOM of WebBrowser (HtmlDocument, InvokeScript) is not available there.
            return null;
        }

        if (!task.IsCompleted)
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (!task.IsCompleted && watch.Elapsed < NTScriptTimeout && NTSite.View == view)
            {
                NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(5));
            }
        }

        return task.IsCompletedSuccessfully ? task.Result : null;
    }

    private void NTRunScriptNoWait(string script)
    {
        if (NTSite.View is { } view)
        {
            _ = view.ExecuteScriptAsync(script);
        }
    }

    /// <summary>
    ///  Sends a request of the DOM protocol (<see cref="WebBrowserScriptBridge"/>) for the document of
    ///  <paramref name="generation"/>. Returns the result, or <see langword="null"/> (and the error) when it failed.
    /// </summary>
    internal JsonElement? NTDom(int generation, Dictionary<string, object?> request, out string? error)
    {
        error = null;
        if (generation != _documentGeneration || NTSite.View is null)
        {
            error = "The document is no longer loaded.";
            return null;
        }

        string? json = NTRunScript(WebBrowserScriptBridge.DomCall(request));
        if (json is null)
        {
            error = "The script did not complete.";
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("r", out JsonElement result))
                {
                    return result.Clone();
                }

                if (root.TryGetProperty("e", out JsonElement message))
                {
                    error = message.ToString();
                    return null;
                }
            }

            error = "The page has no WinForms-NT script bridge.";
            return null;
        }
        catch (JsonException ex)
        {
            error = ex.Message;
            return null;
        }
    }

    internal JsonElement? NTDom(int generation, Dictionary<string, object?> request) => NTDom(generation, request, out _);

    /// <summary>Adds a handler of a DOM event of the element <paramref name="handle"/> (0: document, -1: window).</summary>
    internal void NTAddHtmlHandler(int generation, int handle, string eventName, Delegate? handler)
    {
        if (handler is null || generation != _documentGeneration)
        {
            return;
        }

        eventName = NormalizeEventName(eventName);
        if (!_htmlHandlers.TryGetValue((handle, eventName), out List<Delegate>? handlers))
        {
            handlers = [];
            _htmlHandlers[(handle, eventName)] = handlers;
            if (eventName != "error")
            {
                NTDom(generation, new() { ["op"] = "listen", ["h"] = handle, ["e"] = eventName });
            }
        }

        handlers.Add(handler);
    }

    internal void NTRemoveHtmlHandler(int generation, int handle, string eventName, Delegate? handler)
    {
        if (handler is null || generation != _documentGeneration)
        {
            return;
        }

        eventName = NormalizeEventName(eventName);
        if (_htmlHandlers.TryGetValue((handle, eventName), out List<Delegate>? handlers))
        {
            handlers.Remove(handler);
            if (handlers.Count == 0)
            {
                _htmlHandlers.Remove((handle, eventName));
                if (eventName != "error")
                {
                    NTDom(generation, new() { ["op"] = "listen", ["h"] = handle, ["e"] = eventName, ["off"] = true });
                }
            }
        }
    }

    private static string NormalizeEventName(string eventName)
    {
        eventName = eventName.Trim().ToLowerInvariant();
        return eventName.StartsWith("on", StringComparison.Ordinal) ? eventName[2..] : eventName;
    }

    private void OnViewWebMessageReceived(object? sender, WebMessageReceivedEventArgs e)
    {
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
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("t", out JsonElement type))
            {
                return;
            }

            switch (type.GetString())
            {
                case "event":
                    DispatchHtmlEvent(root);
                    break;
                case "ext":
                    HandleExternalCall(root, e);
                    break;
                case "error":
                    NTRaiseScriptError(
                        root.TryGetProperty("message", out JsonElement m) ? m.ToString() : string.Empty,
                        root.TryGetProperty("url", out JsonElement u) ? u.ToString() : string.Empty,
                        root.TryGetProperty("line", out JsonElement l) && l.TryGetInt32(out int line) ? line : 0);
                    break;
            }
        }
    }

    private void DispatchHtmlEvent(JsonElement message)
    {
        if (!message.TryGetProperty("h", out JsonElement h) || !h.TryGetInt32(out int handle)
            || !message.TryGetProperty("e", out JsonElement e) || e.GetString() is not { } eventName
            || !_htmlHandlers.TryGetValue((handle, eventName), out List<Delegate>? handlers))
        {
            return;
        }

        HtmlDocument document = new(this, _documentGeneration);
        object source = handle switch
        {
            HtmlDocument.Handle => document,
            HtmlWindow.Handle => new HtmlWindow(document),
            _ => new HtmlElement(document, handle, string.Empty),
        };

        JsonElement info = message.TryGetProperty("ev", out JsonElement ev) ? ev.Clone() : default;
        HtmlElementEventArgs args = new(document, eventName, info);
        foreach (Delegate handler in handlers.ToArray())
        {
            switch (handler)
            {
                case HtmlElementEventHandler htmlHandler:
                    htmlHandler(source, args);
                    break;
                case EventHandler plain:
                    plain(source, EventArgs.Empty);
                    break;
            }
        }
    }

    /// <summary>A <c>window.external.Name(args)</c> call from the page: invokes <see cref="ObjectForScripting"/>.</summary>
    private void HandleExternalCall(JsonElement message, WebMessageReceivedEventArgs e)
    {
        Dictionary<string, object?> reply = new() { ["t"] = "extResult" };
        if (message.TryGetProperty("id", out JsonElement id))
        {
            reply["id"] = id.Clone();
        }

        try
        {
            string name = message.TryGetProperty("m", out JsonElement m) ? m.GetString() ?? string.Empty : string.Empty;
            JsonElement[] args = message.TryGetProperty("a", out JsonElement a) && a.ValueKind == JsonValueKind.Array
                ? [.. a.EnumerateArray().Select(x => x.Clone())]
                : [];
            reply["r"] = WebBrowserScriptBridge.FromObject(InvokeScriptingObject(name, args));
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            reply["e"] = (ex is TargetInvocationException { InnerException: { } inner } ? inner : ex).Message;
        }

        string json = JsonSerializer.Serialize(reply);
        if (e.IsSynchronous)
        {
            e.Reply = json;
        }
        else
        {
            NTSite.View?.PostWebMessage(json);
        }
    }

    private object? InvokeScriptingObject(string name, JsonElement[] args)
    {
        object target = _objectForScripting ?? throw new InvalidOperationException("window.external is not available: ObjectForScripting is not set.");
        return WebBrowserScriptBridge.InvokeMember(target, name, ScriptMemberKind.Auto, args, new HtmlDocument(this, _documentGeneration));
    }
}
