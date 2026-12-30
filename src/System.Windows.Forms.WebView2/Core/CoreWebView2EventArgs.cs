// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Text.Json;

namespace Microsoft.Web.WebView2.Core;

/// <summary>
///  Postpones the end of an event (<c>GetDeferral()</c> of the event args): the decision taken in the event args is applied
///  when <see cref="Complete"/> is called.
/// </summary>
public class CoreWebView2Deferral : IDisposable
{
    private Action? _complete;

    internal CoreWebView2Deferral(Action complete) => _complete = complete;

    /// <summary>Completes the deferred event.</summary>
    public void Complete()
    {
        Action? complete = _complete;
        _complete = null;
        complete?.Invoke();
    }

    public void Dispose() => GC.SuppressFinalize(this);
}

/// <summary>The event args of <c>WebView2.CoreWebView2InitializationCompleted</c>.</summary>
public class CoreWebView2InitializationCompletedEventArgs : EventArgs
{
    public CoreWebView2InitializationCompletedEventArgs(Exception? ex = null) => InitializationException = ex;

    /// <summary>Whether the initialization succeeded.</summary>
    public bool IsSuccess => InitializationException is null;

    /// <summary>The exception of a failed initialization, or <see langword="null"/>.</summary>
    public Exception? InitializationException { get; }
}

/// <summary>The event args of <see cref="CoreWebView2.NavigationStarting"/>.</summary>
public class CoreWebView2NavigationStartingEventArgs : EventArgs
{
    internal CoreWebView2NavigationStartingEventArgs(string uri, bool isUserInitiated, bool isRedirected, ulong navigationId, CoreWebView2NavigationKind kind)
    {
        Uri = uri;
        IsUserInitiated = isUserInitiated;
        IsRedirected = isRedirected;
        NavigationId = navigationId;
        NavigationKind = kind;
    }

    /// <summary>The address of the navigation.</summary>
    public string Uri { get; }

    /// <summary>Whether the user started the navigation (a link), not a script or the host.</summary>
    public bool IsUserInitiated { get; }

    /// <summary>Whether this is a redirection of a navigation (same <see cref="NavigationId"/>).</summary>
    public bool IsRedirected { get; }

    /// <summary>The identifier of the navigation, shared by its events.</summary>
    public ulong NavigationId { get; }

    public CoreWebView2NavigationKind NavigationKind { get; }

    /// <summary>Set to <see langword="true"/> to cancel the navigation (<c>NavigationCompleted</c> then reports <see cref="CoreWebView2WebErrorStatus.OperationCanceled"/>).</summary>
    public bool Cancel { get; set; }

    /// <summary>Stored only: no engine supports additional frame ancestors.</summary>
    public string AdditionalAllowedFrameAncestors { get; set; } = string.Empty;
}

/// <summary>The event args of <see cref="CoreWebView2.NavigationCompleted"/>.</summary>
public class CoreWebView2NavigationCompletedEventArgs : EventArgs
{
    internal CoreWebView2NavigationCompletedEventArgs(bool isSuccess, CoreWebView2WebErrorStatus status, int httpStatusCode, ulong navigationId)
    {
        IsSuccess = isSuccess;
        WebErrorStatus = status;
        HttpStatusCode = httpStatusCode;
        NavigationId = navigationId;
    }

    public bool IsSuccess { get; }

    /// <summary>Why the navigation failed (<see cref="CoreWebView2WebErrorStatus.Unknown"/> when it succeeded).</summary>
    public CoreWebView2WebErrorStatus WebErrorStatus { get; }

    /// <summary>The HTTP status of the response (0 when unknown: canceled, network error, engines that do not report it).</summary>
    public int HttpStatusCode { get; }

    public ulong NavigationId { get; }
}

/// <summary>The event args of <see cref="CoreWebView2.ContentLoading"/>.</summary>
public class CoreWebView2ContentLoadingEventArgs : EventArgs
{
    internal CoreWebView2ContentLoadingEventArgs(bool isErrorPage, ulong navigationId)
    {
        IsErrorPage = isErrorPage;
        NavigationId = navigationId;
    }

    public bool IsErrorPage { get; }

    public ulong NavigationId { get; }
}

/// <summary>The event args of <see cref="CoreWebView2.SourceChanged"/>.</summary>
public class CoreWebView2SourceChangedEventArgs : EventArgs
{
    internal CoreWebView2SourceChangedEventArgs(bool isNewDocument) => IsNewDocument = isNewDocument;

    /// <summary>Whether a new document is loaded (<see langword="false"/> for a fragment or a <c>history.pushState</c> change).</summary>
    public bool IsNewDocument { get; }
}

/// <summary>The event args of <see cref="CoreWebView2.DOMContentLoaded"/>.</summary>
public class CoreWebView2DOMContentLoadedEventArgs : EventArgs
{
    internal CoreWebView2DOMContentLoadedEventArgs(ulong navigationId) => NavigationId = navigationId;

    public ulong NavigationId { get; }
}

/// <summary>The event args of <see cref="CoreWebView2.WebMessageReceived"/>.</summary>
public class CoreWebView2WebMessageReceivedEventArgs : EventArgs
{
    internal CoreWebView2WebMessageReceivedEventArgs(string source, string webMessageAsJson)
    {
        Source = source;
        WebMessageAsJson = webMessageAsJson;
    }

    /// <summary>The address of the document that sent the message.</summary>
    public string Source { get; }

    /// <summary>The message (<c>chrome.webview.postMessage(message)</c>) as JSON.</summary>
    public string WebMessageAsJson { get; }

    /// <summary>The message when the page posted a string.</summary>
    /// <exception cref="ArgumentException">The message is not a string.</exception>
    public string TryGetWebMessageAsString()
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(WebMessageAsJson);
            if (document.RootElement.ValueKind == JsonValueKind.String)
            {
                return document.RootElement.GetString()!;
            }
        }
        catch (JsonException)
        {
        }

        throw new ArgumentException("The web message is not a string.");
    }
}

/// <summary>The event args of <see cref="CoreWebView2.NewWindowRequested"/>.</summary>
public class CoreWebView2NewWindowRequestedEventArgs : EventArgs
{
    private readonly Func<Action, CoreWebView2Deferral> _deferral;

    internal CoreWebView2NewWindowRequestedEventArgs(string uri, bool isUserInitiated, Func<Action, CoreWebView2Deferral> deferral)
    {
        Uri = uri;
        IsUserInitiated = isUserInitiated;
        _deferral = deferral;
    }

    /// <summary>The address the page wants to open.</summary>
    public string Uri { get; }

    public bool IsUserInitiated { get; }

    /// <summary>The name of the window (<c>window.open</c> target); empty when unknown.</summary>
    public string Name { get; internal set; } = string.Empty;

    /// <summary>
    ///  Another <see cref="CoreWebView2"/> (of another <c>WebView2</c> control) that loads the address instead of a new
    ///  window.
    /// </summary>
    public CoreWebView2? NewWindow { get; set; }

    /// <summary>
    ///  <see langword="true"/>: no window opens (unless <see cref="NewWindow"/> is set). Not handled, the engines of
    ///  WinForms-NT open the address in the same view (there are no separate browser windows).
    /// </summary>
    public bool Handled { get; set; }

    internal bool DeferralTaken { get; private set; }

    internal Action? DeferralCompleted { get; set; }

    public CoreWebView2Deferral GetDeferral()
    {
        DeferralTaken = true;
        return _deferral(() => DeferralCompleted?.Invoke());
    }
}

/// <summary>An item of the context menu (<see cref="CoreWebView2ContextMenuRequestedEventArgs.MenuItems"/>).</summary>
public class CoreWebView2ContextMenuItem
{
    internal CoreWebView2ContextMenuItem(string name, string label, int commandId, CoreWebView2ContextMenuItemKind kind)
    {
        Name = name;
        Label = label;
        CommandId = commandId;
        Kind = kind;
    }

    public string Name { get; }

    public string Label { get; }

    public int CommandId { get; }

    public string ShortcutKeyDescription => string.Empty;

    public CoreWebView2ContextMenuItemKind Kind { get; }

    public bool IsEnabled { get; set; } = true;

    public bool IsChecked { get; set; }

    public IList<CoreWebView2ContextMenuItem> Children { get; } = new List<CoreWebView2ContextMenuItem>();

    public event EventHandler<object>? CustomItemSelected;

    internal void RaiseCustomItemSelected() => CustomItemSelected?.Invoke(this, null!);
}

/// <summary>The event args of <see cref="CoreWebView2.ContextMenuRequested"/>.</summary>
public class CoreWebView2ContextMenuRequestedEventArgs : EventArgs
{
    internal CoreWebView2ContextMenuRequestedEventArgs(Point location) => Location = location;

    /// <summary>
    ///  The items of the engine menu. Always empty on WinForms-NT: the engines do not expose their menu; set
    ///  <see cref="Handled"/> to show the application's own menu instead.
    /// </summary>
    public IList<CoreWebView2ContextMenuItem> MenuItems { get; } = new List<CoreWebView2ContextMenuItem>();

    /// <summary>Where the menu is requested, in the coordinates of the control.</summary>
    public Point Location { get; }

    /// <summary><see langword="true"/>: the engine menu is not shown.</summary>
    public bool Handled { get; set; }

    /// <summary>Stored only (the engine menu is not customizable).</summary>
    public int SelectedCommandId { get; set; } = -1;

    public CoreWebView2Deferral GetDeferral() => new(() => { });
}

/// <summary>The event args of <see cref="CoreWebView2.PermissionRequested"/>. See docs/WEBVIEW2.md (Permissions).</summary>
public class CoreWebView2PermissionRequestedEventArgs : EventArgs
{
    private int _deferrals;
    private Action? _resume;

    internal CoreWebView2PermissionRequestedEventArgs(string uri, CoreWebView2PermissionKind kind, bool isUserInitiated)
    {
        Uri = uri;
        PermissionKind = kind;
        IsUserInitiated = isUserInitiated;
    }

    /// <summary>The origin of the page that asks (<c>https://example.com/</c>).</summary>
    public string Uri { get; }

    public CoreWebView2PermissionKind PermissionKind { get; }

    /// <summary>Whether a user gesture led to the request; <see langword="false"/> where the engine does not tell.</summary>
    public bool IsUserInitiated { get; }

    /// <summary>The answer. <see cref="CoreWebView2PermissionState.Default"/>: what the engine does without a handler.</summary>
    public CoreWebView2PermissionState State { get; set; }

    /// <summary>Stored only (WebView2 uses it to keep an event of a frame from its <c>CoreWebView2</c>).</summary>
    public bool Handled { get; set; }

    /// <summary>
    ///  Whether Edge remembers the answer for the site and does not ask again. No effect on macOS and Linux, whose engines
    ///  do not keep answers after the page is left.
    /// </summary>
    public bool SavesInProfile { get; set; } = true;

    /// <summary>The request waits for <see cref="CoreWebView2Deferral.Complete"/>: <see cref="State"/> is read then.</summary>
    public CoreWebView2Deferral GetDeferral()
    {
        Interlocked.Increment(ref _deferrals);
        return new CoreWebView2Deferral(Release);
    }

    /// <summary>After the handlers ran: runs <paramref name="resume"/> now, or when the last deferral completes.</summary>
    internal void WhenComplete(Action resume)
    {
        _resume = resume;
        Release();
    }

    private void Release()
    {
        if (Interlocked.Decrement(ref _deferrals) < 0)
        {
            Interlocked.Exchange(ref _resume, null)?.Invoke();
        }
    }
}

/// <summary>The event args of <see cref="CoreWebView2.ProcessFailed"/> (never raised on WinForms-NT, see docs/WEBVIEW2.md).</summary>
public class CoreWebView2ProcessFailedEventArgs : EventArgs
{
    internal CoreWebView2ProcessFailedEventArgs(CoreWebView2ProcessFailedKind kind, CoreWebView2ProcessFailedReason reason, int exitCode)
    {
        ProcessFailedKind = kind;
        Reason = reason;
        ExitCode = exitCode;
    }

    public CoreWebView2ProcessFailedKind ProcessFailedKind { get; }

    public CoreWebView2ProcessFailedReason Reason { get; }

    public int ExitCode { get; }

    public string ProcessDescription => string.Empty;
}

/// <summary>Thrown when no web engine is available (Microsoft's: the Edge WebView2 runtime is not installed).</summary>
public class WebView2RuntimeNotFoundException : Exception
{
    public WebView2RuntimeNotFoundException()
        : base("No web engine is available on this platform.")
    {
    }

    public WebView2RuntimeNotFoundException(string message)
        : base(message)
    {
    }

    public WebView2RuntimeNotFoundException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
