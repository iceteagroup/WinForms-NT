// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms.Platform;

/// <summary>
///  A web engine view hosted in a platform window, created with <see cref="IPlatform.CreateWebView"/>. It backs the
///  <see cref="WebBrowser"/> control, which never sees a native handle. See docs/WEBBROWSER.md.
/// </summary>
/// <remarks>
///  <para>
///   <b>Placement.</b> The view is a native child of the host window ("airspace") or an offscreen renderer that the
///   platform composes; either way WinForms-NT gives it its bounds and its visible part in the host window's surface
///   coordinates (the coordinates of <see cref="IPlatformWindow.Present"/>) and the platform applies
///   <see cref="IPlatformWindow.Scale"/>, the one of the window at the time of the call: when the scale changes (the
///   window moved to a monitor of another density), WinForms-NT gives the bounds and the visible part again, with the
///   same logical values, and the host converts them to its native units again.
///  </para>
///  <para>
///   <b>Threading.</b> All members are called on the UI thread and all events are raised on the UI thread, from inside
///   <see cref="IPlatform.ProcessEvents"/> (or synchronously from the call that caused them). Engines whose results
///   arrive asynchronously complete the returned tasks from <see cref="IPlatform.ProcessEvents"/>.
///  </para>
///  <para>
///   <b>Script bridge.</b> Every document gets the scripts added with <see cref="AddScriptToExecuteOnDocumentCreated"/>
///   before its own scripts run, and two global functions: <c>window.__wfntPostMessage(string)</c> raises
///   <see cref="WebMessageReceived"/>, and <see cref="PostWebMessage"/> calls <c>window.__wfntReceiveMessage(string)</c>
///   when the page defined it. Engines that can answer a page synchronously (a blocking script dialog, a sync IPC)
///   also define <c>window.__wfntSendSync(string)</c>, which raises <see cref="WebMessageReceived"/> and returns
///   <see cref="WebMessageReceivedEventArgs.Reply"/> to the page.
///  </para>
/// </remarks>
public interface IPlatformWebView : IDisposable
{
    // ---------------------------------------------------------------------------------------------------------
    // Placement, visibility, focus
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Places the view on <paramref name="bounds"/> (host window surface coordinates, converted with the current
    ///  <see cref="IPlatformWindow.Scale"/>; called again with the same bounds when the scale changes).
    /// </summary>
    void SetBounds(Rectangle bounds);

    /// <summary>
    ///  Restricts the view to the visible part of the control: a union of rectangles in host window surface
    ///  coordinates (parents' client areas, controls of the same window above it). <see langword="null"/> means the
    ///  whole bounds are visible; an empty array means nothing is visible.
    /// </summary>
    void SetClip(Rectangle[]? visibleRegion);

    /// <summary>Shows or hides the view.</summary>
    void SetVisible(bool visible);

    /// <summary>Gives the keyboard focus to the view (the first or last focusable element for Tab and Shift+Tab).</summary>
    void Focus(WebViewFocusReason reason);

    /// <summary>Whether the view has the keyboard focus.</summary>
    bool HasFocus { get; }

    /// <summary>
    ///  The focus moved from the view to another control of the host window: the native keyboard focus goes back to the
    ///  host window (a native child view keeps it otherwise, and the keys would still go to the page).
    /// </summary>
    void ReleaseFocus()
    {
    }

    // ---------------------------------------------------------------------------------------------------------
    // Navigation
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Starts a navigation (<see cref="NavigationStarting"/> is raised first and may cancel it).</summary>
    /// <param name="postData">The body of a POST request, or <see langword="null"/> for a GET.</param>
    /// <param name="headers">Additional request headers ("Name: value" lines), or <see langword="null"/>.</param>
    void Navigate(Uri uri, byte[]? postData = null, string? headers = null);

    /// <summary>Loads a document from a string. Its <see cref="Source"/> is <c>about:blank</c>.</summary>
    void NavigateToString(string html);

    bool CanGoBack { get; }

    bool CanGoForward { get; }

    void GoBack();

    void GoForward();

    void Reload();

    void Stop();

    /// <summary>The address of the current document, or <see langword="null"/> before the first navigation.</summary>
    Uri? Source { get; }

    /// <summary>The title of the current document.</summary>
    string DocumentTitle { get; }

    /// <summary>Whether a navigation or a document load is in progress.</summary>
    bool IsLoading { get; }

    /// <summary>The version of the engine (<see cref="WebBrowser.Version"/>).</summary>
    Version EngineVersion => new(0, 0);

    /// <summary>The MIME type of the current document (empty when unknown).</summary>
    string ContentType => "text/html";

    // ---------------------------------------------------------------------------------------------------------
    // Script
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Runs <paramref name="script"/> in the current document; the result is its value as JSON (<c>null</c> for undefined).</summary>
    Task<string> ExecuteScriptAsync(string script);

    /// <summary>Adds a script that runs in every new document before the document's own scripts.</summary>
    void AddScriptToExecuteOnDocumentCreated(string script);

    /// <summary>
    ///  Removes a script added with <see cref="AddScriptToExecuteOnDocumentCreated"/> (the same text): the next documents
    ///  no longer get it. Returns <see langword="false"/> when the engine cannot remove scripts.
    /// </summary>
    bool RemoveScriptToExecuteOnDocumentCreated(string script) => false;

    /// <summary>Sends <paramref name="message"/> to the page (<c>window.__wfntReceiveMessage</c>).</summary>
    void PostWebMessage(string message);

    // ---------------------------------------------------------------------------------------------------------
    // Settings and capture
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Takes a picture of the visible content, or <see langword="null"/> when the engine cannot.</summary>
    Task<Bitmap?> CaptureAsync();

    double ZoomFactor { get; set; }

    /// <summary>The user agent string; <see langword="null"/> or empty restores the engine's default.</summary>
    string? UserAgent { get; set; }

    /// <summary>Whether the engine shows script error dialogs or console warnings (<see cref="WebBrowser.ScriptErrorsSuppressed"/>).</summary>
    bool ScriptErrorsSuppressed { get => true; set { } }

    /// <summary>
    ///  Whether the user can open the developer tools of the engine from its context menu and shortcuts (F12,
    ///  Ctrl+Shift+I), as WebView2's <c>CoreWebView2Settings.AreDevToolsEnabled</c>: <see langword="true"/> by default
    ///  on the engine hosts, as in Microsoft's WebView2. The engines without such a switch report <see langword="false"/>.
    /// </summary>
    bool DevToolsEnabled { get => false; set { } }

    /// <summary>
    ///  Opens the developer tools of the engine for the current document in their own window (nothing when they are
    ///  open already), as WebView2's <c>CoreWebView2.OpenDevToolsWindow</c>. Does nothing on the engines that cannot
    ///  open them from the host.
    /// </summary>
    void OpenDevTools()
    {
    }

    // ---------------------------------------------------------------------------------------------------------
    // Events
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>A navigation is about to start (link, script, <see cref="Navigate"/>, history). Cancelable.</summary>
    event EventHandler<WebViewNavigationStartingEventArgs>? NavigationStarting;

    /// <summary>The navigation was committed: the new document replaces the old one and starts loading.</summary>
    event EventHandler<WebViewNavigationEventArgs>? NavigationCommitted;

    /// <summary>The document finished loading (or the navigation failed).</summary>
    event EventHandler<WebViewNavigationCompletedEventArgs>? NavigationCompleted;

    event EventHandler? SourceChanged;

    event EventHandler? DocumentTitleChanged;

    /// <summary><see cref="CanGoBack"/> or <see cref="CanGoForward"/> changed.</summary>
    event EventHandler? HistoryChanged;

    /// <summary>The page asks for a new window (target=_blank, window.open). Cancelable; not canceled, the engine opens it in this view.</summary>
    event EventHandler<WebViewNewWindowRequestedEventArgs>? NewWindowRequested;

    event EventHandler<WebViewProgressChangedEventArgs>? ProgressChanged;

    /// <summary>The status text (link under the mouse) changed.</summary>
    event EventHandler<WebViewStatusTextChangedEventArgs>? StatusTextChanged;

    /// <summary>The page sent a message (<c>window.__wfntPostMessage</c> or <c>window.__wfntSendSync</c>).</summary>
    event EventHandler<WebMessageReceivedEventArgs>? WebMessageReceived;

    /// <summary>The view took the keyboard focus by itself (the user clicked in it).</summary>
    event EventHandler? GotFocus;

    /// <summary>Tab or Shift+Tab moved past the last (first) element: the focus should go to the next control.</summary>
    event EventHandler<WebViewFocusLeavingEventArgs>? FocusLeaving;

    /// <summary>The engine is about to show its context menu. Cancelable (the host then shows its own menu).</summary>
    event EventHandler<WebViewContextMenuRequestedEventArgs>? ContextMenuRequested;

    /// <summary>A key went down in the view before the page handled it, so that the host can process shortcuts.</summary>
    event EventHandler<WebViewAcceleratorKeyEventArgs>? AcceleratorKeyPressed;

    /// <summary>A download is starting.</summary>
    event EventHandler<WebViewNavigationStartingEventArgs>? DownloadStarting;

    /// <summary>An uncaught script error.</summary>
    event EventHandler<WebViewScriptErrorEventArgs>? ScriptError;

    /// <summary>
    ///  The page asks for permissions (microphone, camera, clipboard...). A subscriber answers with
    ///  <see cref="WebViewPermissionRequestedEventArgs.Decide"/>, now or later; without one, the engine's default applies.
    ///  Never raised by the engines that cannot forward the request.
    /// </summary>
    event EventHandler<WebViewPermissionRequestedEventArgs>? PermissionRequested
    {
        add { }
        remove { }
    }
}

/// <summary>Why the view receives the focus.</summary>
public enum WebViewFocusReason
{
    /// <summary>Focus the view, keeping its focused element.</summary>
    Programmatic,

    /// <summary>Tab moved the focus into the view: focus its first element.</summary>
    Next,

    /// <summary>Shift+Tab moved the focus into the view: focus its last element.</summary>
    Previous,
}

public class WebViewNavigationEventArgs : EventArgs
{
    public WebViewNavigationEventArgs(Uri? uri) => Uri = uri;

    public Uri? Uri { get; }
}

public sealed class WebViewNavigationStartingEventArgs : CancelEventArgs
{
    public WebViewNavigationStartingEventArgs(Uri? uri, bool isUserInitiated = false, bool isRedirect = false, string? targetFrameName = null)
    {
        Uri = uri;
        IsUserInitiated = isUserInitiated;
        IsRedirect = isRedirect;
        TargetFrameName = targetFrameName;
    }

    public Uri? Uri { get; }

    public bool IsUserInitiated { get; }

    public bool IsRedirect { get; }

    public string? TargetFrameName { get; }
}

public sealed class WebViewNavigationCompletedEventArgs : WebViewNavigationEventArgs
{
    public WebViewNavigationCompletedEventArgs(Uri? uri, bool isSuccess, int httpStatusCode = 0, string? error = null)
        : this(uri, isSuccess, httpStatusCode, error, WebViewErrorKind.Unknown)
    {
    }

    /// <param name="errorKind">Why the navigation failed, when the engine says it precisely (else guessed from <paramref name="error"/>).</param>
    public WebViewNavigationCompletedEventArgs(Uri? uri, bool isSuccess, int httpStatusCode, string? error, WebViewErrorKind errorKind)
        : base(uri)
    {
        IsSuccess = isSuccess;
        HttpStatusCode = httpStatusCode;
        Error = error;
        ErrorKind = errorKind;
    }

    public bool IsSuccess { get; }

    public int HttpStatusCode { get; }

    public string? Error { get; }

    /// <summary>Why the navigation failed (<see cref="WebViewErrorKind.Unknown"/> when the engine only gave <see cref="Error"/>).</summary>
    public WebViewErrorKind ErrorKind { get; }
}

/// <summary>
///  Why a navigation failed: the values of WebView2's <c>CoreWebView2WebErrorStatus</c>, which the engines' error codes
///  map to (<see cref="WebViewErrorMapping"/>).
/// </summary>
public enum WebViewErrorKind
{
    Unknown = 0,
    CertificateCommonNameIsIncorrect = 1,
    CertificateExpired = 2,
    ClientCertificateContainsErrors = 3,
    CertificateRevoked = 4,
    CertificateIsInvalid = 5,
    ServerUnreachable = 6,
    Timeout = 7,
    ErrorHttpInvalidServerResponse = 8,
    ConnectionAborted = 9,
    ConnectionReset = 10,
    Disconnected = 11,
    CannotConnect = 12,
    HostNameNotResolved = 13,
    OperationCanceled = 14,
    RedirectFailed = 15,
    UnexpectedError = 16,
    ValidAuthenticationCredentialsRequired = 17,
    ValidProxyAuthenticationRequired = 18,
}

public sealed class WebViewNewWindowRequestedEventArgs : CancelEventArgs
{
    public WebViewNewWindowRequestedEventArgs(Uri? uri, bool isUserInitiated = true)
    {
        Uri = uri;
        IsUserInitiated = isUserInitiated;
    }

    public Uri? Uri { get; }

    public bool IsUserInitiated { get; }
}

public sealed class WebViewProgressChangedEventArgs : EventArgs
{
    public WebViewProgressChangedEventArgs(long current, long maximum)
    {
        Current = current;
        Maximum = maximum;
    }

    public long Current { get; }

    public long Maximum { get; }
}

public sealed class WebViewStatusTextChangedEventArgs : EventArgs
{
    public WebViewStatusTextChangedEventArgs(string text) => Text = text;

    public string Text { get; }
}

public sealed class WebMessageReceivedEventArgs : EventArgs
{
    public WebMessageReceivedEventArgs(string message, bool isSynchronous = false)
    {
        Message = message;
        IsSynchronous = isSynchronous;
    }

    public string Message { get; }

    /// <summary>Whether the page waits for <see cref="Reply"/> (<c>window.__wfntSendSync</c>).</summary>
    public bool IsSynchronous { get; }

    /// <summary>The answer returned to the page by a synchronous message.</summary>
    public string? Reply { get; set; }
}

public sealed class WebViewFocusLeavingEventArgs : EventArgs
{
    public WebViewFocusLeavingEventArgs(bool forward) => Forward = forward;

    /// <summary><see langword="true"/> for Tab, <see langword="false"/> for Shift+Tab.</summary>
    public bool Forward { get; }
}

public sealed class WebViewContextMenuRequestedEventArgs : CancelEventArgs
{
    /// <param name="location">Where the menu is requested, in view coordinates; (-1, -1) from the keyboard.</param>
    public WebViewContextMenuRequestedEventArgs(Point location) => Location = location;

    public Point Location { get; }
}

public sealed class WebViewAcceleratorKeyEventArgs : EventArgs
{
    public WebViewAcceleratorKeyEventArgs(Keys keyData) => KeyData = keyData;

    /// <summary>The key with its modifiers.</summary>
    public Keys KeyData { get; }

    /// <summary>Set by the host when it processed the key: the page does not see it.</summary>
    public bool Handled { get; set; }
}

public sealed class WebViewScriptErrorEventArgs : EventArgs
{
    public WebViewScriptErrorEventArgs(string message, string url, int lineNumber)
    {
        Message = message;
        Url = url;
        LineNumber = lineNumber;
    }

    public string Message { get; }

    public string Url { get; }

    public int LineNumber { get; }
}

/// <summary>What a page asks for: the values of WebView2's <c>CoreWebView2PermissionKind</c>.</summary>
public enum WebViewPermissionKind
{
    Unknown = 0,
    Microphone = 1,
    Camera = 2,
    Geolocation = 3,
    Notifications = 4,
    OtherSensors = 5,
    ClipboardRead = 6,
    MultipleAutomaticDownloads = 7,
    FileReadWrite = 8,
    Autoplay = 9,
    LocalFonts = 10,
    MidiSystemExclusiveMessages = 11,
    WindowManagement = 12,
}

/// <summary>One request of a page for one or more permissions, which are allowed or denied together.</summary>
public sealed class WebViewPermissionRequestedEventArgs : EventArgs
{
    private Action<bool?, bool>? _decide;

    /// <param name="kinds">What the page asks for (microphone and camera can come in one request).</param>
    /// <param name="uri">The page, or its origin, whichever the engine tells.</param>
    /// <param name="isUserInitiated">Whether a user gesture led to the request (<see langword="false"/> when the engine does not tell).</param>
    /// <param name="decide">
    ///  Called once with the answer: allow, deny, or <see langword="null"/> for the engine's default; and whether the
    ///  engine may remember it for the next requests of the site.
    /// </param>
    public WebViewPermissionRequestedEventArgs(IReadOnlyList<WebViewPermissionKind> kinds, Uri? uri, bool isUserInitiated, Action<bool?, bool> decide)
    {
        Kinds = kinds;
        Uri = uri;
        IsUserInitiated = isUserInitiated;
        _decide = decide;
    }

    public IReadOnlyList<WebViewPermissionKind> Kinds { get; }

    public Uri? Uri { get; }

    public bool IsUserInitiated { get; }

    /// <summary>Whether the request was answered (the engine denies it when the view is disposed first).</summary>
    public bool IsDecided => _decide is null;

    /// <summary>Answers the request on the UI thread. Only the first call counts.</summary>
    public void Decide(bool? allow, bool remember = true)
    {
        Action<bool?, bool>? decide = _decide;
        _decide = null;
        decide?.Invoke(allow, remember);
    }
}

/// <summary>
///  An <see cref="IPlatformWebView"/> that renders offscreen (WebKitGTK on Linux): no native view covers the window; the
///  control paints the engine's frames like any other picture (so controls, menus and tooltips above it keep their
///  z-order), gives the engine its mouse and keyboard input, and shows the menus, dialogs, tooltips and the cursor of the
///  page. See docs/WEBBROWSER.md (Linux).
/// </summary>
/// <remarks>
///  <see cref="IPlatformWebView.SetBounds"/> gives the size of the frames (the position does not matter);
///  <see cref="IPlatformWebView.SetClip"/> is not needed; <see cref="IPlatformWebView.SetVisible"/> pauses or resumes
///  the rendering; <see cref="IPlatformWebView.Focus"/> and <see cref="IPlatformWebView.ReleaseFocus"/> follow the focus of
///  the control.
/// </remarks>
public interface IPlatformOffscreenWebView : IPlatformWebView
{
    /// <summary>
    ///  Paints the last frame on <paramref name="graphics"/> into <paramref name="destination"/> (control client
    ///  coordinates, logical units). Returns <see langword="false"/> when there is no frame yet.
    /// </summary>
    bool PaintFrame(Graphics graphics, Rectangle destination);

    /// <summary>A new frame is ready (raised on the UI thread): the control repaints.</summary>
    event EventHandler? FrameReady;

    /// <summary>A pointer event at <paramref name="location"/> (control client coordinates, logical units).</summary>
    /// <param name="kind">What happened.</param>
    /// <param name="location">Where.</param>
    /// <param name="button">The button of <see cref="WebViewMouseKind.Down"/> and <see cref="WebViewMouseKind.Up"/>.</param>
    /// <param name="clicks">The click count of <see cref="WebViewMouseKind.Down"/>.</param>
    /// <param name="delta">The wheel delta (120 per notch) of <see cref="WebViewMouseKind.Wheel"/> and <see cref="WebViewMouseKind.HorizontalWheel"/>.</param>
    /// <param name="modifiers">The modifier keys.</param>
    void SendMouse(WebViewMouseKind kind, Point location, MouseButtons button, int clicks, int delta, Keys modifiers);

    /// <summary>A key went down or up (<paramref name="keyData"/> with its modifiers). Characters come with <see cref="SendCharacter"/>.</summary>
    void SendKey(Keys keyData, bool down);

    /// <summary>A typed character (WM_CHAR, KeyPress).</summary>
    void SendCharacter(char character, Keys modifiers);

    /// <summary>
    ///  The text an input method composes (<see cref="IPlatformWindowSink.OnTextComposition"/>), which the page shows at its
    ///  caret; empty when it ends. Its result comes right after with <see cref="SendCharacter"/>. The default ignores it.
    /// </summary>
    void SendComposition(string text, int cursor)
    {
    }

    /// <summary>The caret of the page (control client coordinates, logical units), where input methods place their windows.</summary>
    Rectangle PageCaret => Rectangle.Empty;

    /// <summary><see cref="PageCaret"/> changed.</summary>
    event EventHandler? PageCaretChanged
    {
        add { }
        remove { }
    }

    /// <summary>The page ended the composition itself (a click elsewhere, a script): the input method must forget it.</summary>
    event EventHandler? CompositionEnded
    {
        add { }
        remove { }
    }

    /// <summary>The cursor of the page under the pointer; <see langword="null"/> for the arrow.</summary>
    Cursor? PageCursor => null;

    /// <summary><see cref="PageCursor"/> changed.</summary>
    event EventHandler? PageCursorChanged
    {
        add { }
        remove { }
    }

    /// <summary>The tooltip of the element the pointer rests on (its <c>title</c>), or <see langword="null"/>.</summary>
    string? PageToolTip => null;

    /// <summary><see cref="PageToolTip"/> changed.</summary>
    event EventHandler? PageToolTipChanged
    {
        add { }
        remove { }
    }

    /// <summary>The page wants a menu: its context menu, or the list of a <c>select</c> element.</summary>
    event EventHandler<WebViewMenuEventArgs>? MenuRequested
    {
        add { }
        remove { }
    }

    /// <summary>The page called <c>alert</c>, <c>confirm</c> or <c>prompt</c>, or asks before it is left.</summary>
    event EventHandler<WebViewScriptDialogEventArgs>? ScriptDialogRequested
    {
        add { }
        remove { }
    }
}

/// <summary>An item of <see cref="WebViewMenuEventArgs"/>. A separator has no text; a header (of an <c>optgroup</c>) cannot be chosen.</summary>
public sealed record WebViewMenuItem(string Text, bool Enabled = true, bool Checked = false, bool IsSeparator = false, bool IsHeader = false);

/// <summary>A menu of the page of an <see cref="IPlatformOffscreenWebView"/>, which the control shows.</summary>
public sealed class WebViewMenuEventArgs : EventArgs
{
    private Action<int>? _choose;

    /// <param name="items">The items.</param>
    /// <param name="bounds">The element the menu belongs to (it opens below it), or an empty rectangle at the point it opens at (client coordinates, logical units).</param>
    /// <param name="choose">Called once with the index of the chosen item, or -1.</param>
    public WebViewMenuEventArgs(IReadOnlyList<WebViewMenuItem> items, Rectangle bounds, Action<int> choose)
    {
        Items = items;
        Bounds = bounds;
        _choose = choose;
    }

    public IReadOnlyList<WebViewMenuItem> Items { get; }

    public Rectangle Bounds { get; }

    /// <summary>Gives the page the choice: the index of an item, or -1 when the menu was closed. Only the first call counts.</summary>
    public void Choose(int index) => Interlocked.Exchange(ref _choose, null)?.Invoke(index);
}

/// <summary>The kinds of <see cref="WebViewScriptDialogEventArgs"/>.</summary>
public enum WebViewScriptDialogKind
{
    Alert,
    Confirm,
    Prompt,
    BeforeUnload,
}

/// <summary>A dialog of the page of an <see cref="IPlatformOffscreenWebView"/>, which the control shows. The page waits for <see cref="Complete"/>.</summary>
public sealed class WebViewScriptDialogEventArgs : EventArgs
{
    private Action<bool, string>? _complete;

    public WebViewScriptDialogEventArgs(WebViewScriptDialogKind kind, string message, string defaultText, Action<bool, string> complete)
    {
        Kind = kind;
        Message = message;
        DefaultText = defaultText;
        _complete = complete;
    }

    public WebViewScriptDialogKind Kind { get; }

    public string Message { get; }

    /// <summary>The text a <see cref="WebViewScriptDialogKind.Prompt"/> starts with.</summary>
    public string DefaultText { get; }

    /// <summary>Answers the page: whether the dialog was accepted, and the text of a prompt. Only the first call counts.</summary>
    public void Complete(bool accepted, string text = "") => Interlocked.Exchange(ref _complete, null)?.Invoke(accepted, text);
}

/// <summary>The pointer events of <see cref="IPlatformOffscreenWebView.SendMouse"/>.</summary>
public enum WebViewMouseKind
{
    Move,
    Down,
    Up,
    Wheel,
    HorizontalWheel,
    Leave,
}
