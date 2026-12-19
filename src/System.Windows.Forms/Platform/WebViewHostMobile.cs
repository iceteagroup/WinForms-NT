// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;

namespace System.Windows.Forms.Platform;

/// <summary>
///  Document scripts for engines that cannot add a script before every document by themselves (Android's
///  <c>android.webkit.WebView</c> without androidx.webkit's <c>addDocumentStartJavaScript</c>): the host claims the
///  document with <see cref="ClaimDocumentScript"/> when the main frame starts, commits and finishes loading a document,
///  and injects the scripts when the claim succeeds (once per document); <see cref="InjectIntoHtml"/> writes them into
///  the HTML of <see cref="IPlatformWebView.NavigateToString"/> documents, where they run before the page's own scripts.
/// </summary>
public static partial class WebViewHostScripts
{
    private const string MarkerProperty = "__wfntDocumentScripts";

    /// <summary>The name of the JavaScript interface of the Android host (<c>addJavascriptInterface</c>).</summary>
    public const string AndroidBridgeName = "__wfntAndroid";

    /// <summary>
    ///  The prelude of the Android host: the channels are the methods of its JavaScript interface (<c>postMessage</c>,
    ///  and <c>sendSync</c>, which blocks the page until the host answers); Tab hand-off and the context menu go through
    ///  the page (android.webkit.WebView has no event for them).
    /// </summary>
    public static string AndroidPrelude { get; } = CreatePrelude(
        "window." + AndroidBridgeName + ".postMessage(s);",
        "return window." + AndroidBridgeName + ".sendSync(s);",
        tabHandOff: true,
        contextMenuBySendSync: true);

    /// <summary>The marker of the synchronous <c>prompt()</c> of the WKWebView hosts (macOS, iOS).</summary>
    public const string WebKitSyncMarker = "__wfnt_sync__";

    /// <summary>
    ///  The prelude of the iOS host (WKWebView): <c>webkit.messageHandlers.wfnt</c> for messages, a <c>prompt()</c> with
    ///  a marker answered by the UI delegate for synchronous calls, Tab hand-off, the context menu and the focus through
    ///  the page (no WKWebView event for them on iOS).
    /// </summary>
    public static string IOSPrelude { get; } = CreatePrelude(
        "window.webkit.messageHandlers.wfnt.postMessage(s);",
        "return window.prompt('" + WebKitSyncMarker + "', s);",
        tabHandOff: true,
        contextMenuBySendSync: true,
        focusReport: true);

    /// <summary>
    ///  The expression that marks the document as having its document scripts and returns <c>true</c>, or returns
    ///  <c>false</c> when it already had them.
    /// </summary>
    public static string ClaimDocumentScript { get; } =
        $"(function () {{ if (document.{MarkerProperty}) {{ return false; }} document.{MarkerProperty} = true; return true; }})()";

    /// <summary>
    ///  Writes <paramref name="scripts"/> into <paramref name="html"/> as the first elements of the document (after the
    ///  doctype), one <c>&lt;script&gt;</c> each (a syntax error stays in its script), after a script that marks the
    ///  document as claimed (<see cref="ClaimDocumentScript"/> then returns <c>false</c>), so that they run once and
    ///  before the scripts of the page.
    /// </summary>
    public static string InjectIntoHtml(string html, IReadOnlyList<string> scripts)
    {
        if (scripts.Count == 0)
        {
            return html;
        }

        StringBuilder block = new();
        block.Append("<script>document.").Append(MarkerProperty).Append(" = true;</script>");
        foreach (string script in scripts)
        {
            // "</script" ends the element whatever JavaScript thinks; "<\/script" is the same string in JavaScript.
            block.Append("<script>").Append(EndTag().Replace(script, "<\\/$1")).Append("</script>");
        }

        Match doctype = Doctype().Match(html);
        int at = doctype.Success ? doctype.Index + doctype.Length : 0;
        return html.Insert(at, block.ToString());
    }

    [GeneratedRegex("^\\uFEFF?\\s*(<!--.*?-->\\s*)*<!DOCTYPE[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Doctype();

    [GeneratedRegex("</(script)", RegexOptions.IgnoreCase)]
    private static partial Regex EndTag();
}

/// <summary>
///  Region arithmetic of the hosts that share their surface with windows drawn by WinForms-NT itself (Android, iOS:
///  menus, dropdowns, tooltips and dialogs are drawn in the same native view as the form that holds the web view, so
///  the native web view must leave out the parts they cover).
/// </summary>
public static class WebViewRegion
{
    /// <summary>
    ///  The part of <paramref name="bounds"/> in <paramref name="visibleRegion"/> (<see langword="null"/>: all of it)
    ///  that none of <paramref name="covering"/> covers. Returns <paramref name="visibleRegion"/> itself when nothing
    ///  covers the bounds, an empty array when nothing is left.
    /// </summary>
    public static Rectangle[]? Exclude(Rectangle bounds, Rectangle[]? visibleRegion, IEnumerable<Rectangle> covering)
    {
        List<Rectangle>? parts = null;
        foreach (Rectangle cover in covering)
        {
            if (!cover.IntersectsWith(bounds) || cover.Width <= 0 || cover.Height <= 0)
            {
                continue;
            }

            parts ??= visibleRegion is null ? [bounds] : [.. visibleRegion];
            List<Rectangle> next = new(parts.Count + 4);
            foreach (Rectangle part in parts)
            {
                Subtract(part, cover, next);
            }

            parts = next;
        }

        return parts is null ? visibleRegion : [.. parts];
    }

    /// <summary>Adds the parts of <paramref name="rect"/> outside <paramref name="hole"/> to <paramref name="result"/> (at most four bands).</summary>
    public static void Subtract(Rectangle rect, Rectangle hole, List<Rectangle> result)
    {
        Rectangle overlap = Rectangle.Intersect(rect, hole);
        if (overlap.Width <= 0 || overlap.Height <= 0)
        {
            if (rect.Width > 0 && rect.Height > 0)
            {
                result.Add(rect);
            }

            return;
        }

        // Above and below the hole across the whole width, then left and right of it in its rows.
        AddIfNotEmpty(result, Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, overlap.Top));
        AddIfNotEmpty(result, Rectangle.FromLTRB(rect.Left, overlap.Bottom, rect.Right, rect.Bottom));
        AddIfNotEmpty(result, Rectangle.FromLTRB(rect.Left, overlap.Top, overlap.Left, overlap.Bottom));
        AddIfNotEmpty(result, Rectangle.FromLTRB(overlap.Right, overlap.Top, rect.Right, overlap.Bottom));
    }

    /// <summary>Moves the rectangles by (<paramref name="dx"/>, <paramref name="dy"/>); <see langword="null"/> stays <see langword="null"/>.</summary>
    public static Rectangle[]? Offset(Rectangle[]? region, int dx, int dy)
    {
        if (region is null)
        {
            return null;
        }

        Rectangle[] moved = new Rectangle[region.Length];
        for (int i = 0; i < region.Length; i++)
        {
            Rectangle r = region[i];
            r.Offset(dx, dy);
            moved[i] = r;
        }

        return moved;
    }

    private static void AddIfNotEmpty(List<Rectangle> result, Rectangle rect)
    {
        if (rect.Width > 0 && rect.Height > 0)
        {
            result.Add(rect);
        }
    }
}

/// <summary>HTTP helpers of the hosts that issue or describe requests themselves.</summary>
public static class WebViewHttp
{
    /// <summary>Windows Forms headers (<c>"Name: value"</c> lines, CR LF or LF) as name/value pairs.</summary>
    public static IEnumerable<(string Name, string Value)> ParseHeaders(string? headers)
    {
        if (string.IsNullOrEmpty(headers))
        {
            yield break;
        }

        foreach (string line in headers.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int colon = line.IndexOf(':');
            if (colon > 0)
            {
                yield return (line[..colon].Trim(), line[(colon + 1)..].Trim());
            }
        }
    }

    /// <summary>
    ///  The <c>Content-Type</c> of a POST body given in the headers, or the Windows Forms default
    ///  (<c>application/x-www-form-urlencoded</c>, as Internet Explorer sent it).
    /// </summary>
    public static string PostContentType(string? headers)
    {
        foreach ((string name, string value) in ParseHeaders(headers))
        {
            if (name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase) && value.Length > 0)
            {
                return value;
            }
        }

        return "application/x-www-form-urlencoded";
    }

    /// <summary>Splits a <c>Content-Type</c> value into its MIME type (lower case) and its <c>charset</c> parameter.</summary>
    public static (string MimeType, string? Charset) ParseContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            return ("application/octet-stream", null);
        }

        string[] parts = contentType.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        string mime = parts.Length > 0 ? parts[0].ToLowerInvariant() : "application/octet-stream";
        string? charset = null;
        for (int i = 1; i < parts.Length; i++)
        {
            int equals = parts[i].IndexOf('=');
            if (equals > 0 && parts[i][..equals].Trim().Equals("charset", StringComparison.OrdinalIgnoreCase))
            {
                charset = parts[i][(equals + 1)..].Trim().Trim('"');
            }
        }

        return (mime, charset);
    }
}

/// <summary>The error codes of the engines mapped to <see cref="WebViewErrorKind"/> (no native calls: unit-tested everywhere).</summary>
public static class WebViewErrorMapping
{
    /// <summary>
    ///  An <c>android.webkit.WebViewClient.ERROR_*</c> code (the <c>errorCode</c> of <c>onReceivedError</c>).
    /// </summary>
    public static WebViewErrorKind FromAndroid(int errorCode) => errorCode switch
    {
        -2 => WebViewErrorKind.HostNameNotResolved,         // ERROR_HOST_LOOKUP
        -3 => WebViewErrorKind.ValidAuthenticationCredentialsRequired, // ERROR_UNSUPPORTED_AUTH_SCHEME
        -4 => WebViewErrorKind.ValidAuthenticationCredentialsRequired, // ERROR_AUTHENTICATION
        -5 => WebViewErrorKind.ValidProxyAuthenticationRequired,       // ERROR_PROXY_AUTHENTICATION
        -6 => WebViewErrorKind.CannotConnect,               // ERROR_CONNECT
        -7 => WebViewErrorKind.Disconnected,                // ERROR_IO
        -8 => WebViewErrorKind.Timeout,                     // ERROR_TIMEOUT
        -9 => WebViewErrorKind.RedirectFailed,              // ERROR_REDIRECT_LOOP
        -10 => WebViewErrorKind.UnexpectedError,            // ERROR_UNSUPPORTED_SCHEME
        -11 => WebViewErrorKind.CertificateIsInvalid,       // ERROR_FAILED_SSL_HANDSHAKE
        -12 => WebViewErrorKind.UnexpectedError,            // ERROR_BAD_URL
        -13 => WebViewErrorKind.UnexpectedError,            // ERROR_FILE
        -14 => WebViewErrorKind.ServerUnreachable,          // ERROR_FILE_NOT_FOUND
        -15 => WebViewErrorKind.ServerUnreachable,          // ERROR_TOO_MANY_REQUESTS
        -16 => WebViewErrorKind.UnexpectedError,            // ERROR_UNSAFE_RESOURCE (Safe Browsing)
        _ => WebViewErrorKind.Unknown,                      // ERROR_UNKNOWN (-1) and future codes
    };

    /// <summary>An <c>android.net.http.SslError</c> primary error (<c>onReceivedSslError</c>).</summary>
    public static WebViewErrorKind FromAndroidSsl(int primaryError) => primaryError switch
    {
        1 => WebViewErrorKind.CertificateExpired,               // SSL_EXPIRED
        2 => WebViewErrorKind.CertificateCommonNameIsIncorrect, // SSL_IDMISMATCH
        _ => WebViewErrorKind.CertificateIsInvalid,             // SSL_NOTYETVALID, SSL_UNTRUSTED, SSL_DATE_INVALID, SSL_INVALID
    };

    /// <summary>A GLib <c>GError</c> of a network request (libsoup, GIO): its domain (the quark string) and code.</summary>
    public static WebViewErrorKind FromGError(string domain, int code) => domain switch
    {
        "g-resolver-error-quark" => WebViewErrorKind.HostNameNotResolved,
        "g-tls-error-quark" => WebViewErrorKind.CertificateIsInvalid,
        "soup-session-error-quark" => code is 2 or 4 or 5 ? WebViewErrorKind.RedirectFailed : WebViewErrorKind.ErrorHttpInvalidServerResponse,
        "g-io-error-quark" => code switch
        {
            19 => WebViewErrorKind.OperationCanceled,       // G_IO_ERROR_CANCELLED
            24 => WebViewErrorKind.Timeout,                 // G_IO_ERROR_TIMED_OUT
            28 => WebViewErrorKind.HostNameNotResolved,     // G_IO_ERROR_HOST_NOT_FOUND
            37 or 38 => WebViewErrorKind.ServerUnreachable, // G_IO_ERROR_HOST_UNREACHABLE, NETWORK_UNREACHABLE
            39 => WebViewErrorKind.CannotConnect,           // G_IO_ERROR_CONNECTION_REFUSED
            41 or 42 => WebViewErrorKind.ValidProxyAuthenticationRequired, // G_IO_ERROR_PROXY_AUTH_FAILED, PROXY_NEED_AUTH
            44 => WebViewErrorKind.ConnectionReset,         // G_IO_ERROR_CONNECTION_CLOSED (BROKEN_PIPE)
            45 => WebViewErrorKind.Disconnected,            // G_IO_ERROR_NOT_CONNECTED
            _ => WebViewErrorKind.Unknown,
        },
        _ => WebViewErrorKind.Unknown,
    };

    /// <summary>An <c>NSURLErrorDomain</c> code (WKWebView's <c>didFailProvisionalNavigation</c>/<c>didFailNavigation</c>).</summary>
    public static WebViewErrorKind FromNSUrlError(long code) => code switch
    {
        -999 => WebViewErrorKind.OperationCanceled,          // NSURLErrorCancelled
        -1001 => WebViewErrorKind.Timeout,                   // NSURLErrorTimedOut
        -1003 or -1006 => WebViewErrorKind.HostNameNotResolved, // CannotFindHost, DNSLookupFailed
        -1004 => WebViewErrorKind.CannotConnect,             // NSURLErrorCannotConnectToHost
        -1005 => WebViewErrorKind.ConnectionReset,           // NSURLErrorNetworkConnectionLost
        -1009 => WebViewErrorKind.Disconnected,              // NSURLErrorNotConnectedToInternet
        -1007 => WebViewErrorKind.RedirectFailed,            // NSURLErrorHTTPTooManyRedirects
        -1011 => WebViewErrorKind.ErrorHttpInvalidServerResponse, // NSURLErrorBadServerResponse
        -1012 => WebViewErrorKind.ValidAuthenticationCredentialsRequired, // NSURLErrorUserCancelledAuthentication
        -1013 => WebViewErrorKind.ValidAuthenticationCredentialsRequired, // NSURLErrorUserAuthenticationRequired
        -1201 or -1204 => WebViewErrorKind.CertificateExpired, // ServerCertificateHasBadDate, ServerCertificateNotYetValid
        -1205 or -1206 => WebViewErrorKind.ClientCertificateContainsErrors, // ClientCertificateRejected, ClientCertificateRequired
        -1200 or -1202 or -1203 => WebViewErrorKind.CertificateIsInvalid, // SecureConnectionFailed, ServerCertificateUntrusted, HasUnknownRoot
        -1100 => WebViewErrorKind.ServerUnreachable,         // NSURLErrorFileDoesNotExist
        -1002 => WebViewErrorKind.UnexpectedError,           // NSURLErrorUnsupportedURL
        _ => WebViewErrorKind.Unknown,
    };
}

/// <summary>
///  Turns the page load callbacks of engines that report loads per main frame document (Android's
///  <c>onPageStarted</c>/<c>onReceivedError</c>/<c>onPageFinished</c>, which may repeat or come in either order around
///  an error) into the <see cref="IPlatformWebView"/> sequence: one <see cref="IPlatformWebView.NavigationCommitted"/>
///  and one <see cref="IPlatformWebView.NavigationCompleted"/> per document, with the error of the main frame and the
///  <c>about:blank</c> address of <see cref="IPlatformWebView.NavigateToString"/> documents. Not thread-safe: one thread.
/// </summary>
public sealed class WebViewNavigationTracker
{
    private bool _stringPending;
    private bool _stringDocument;
    private string? _error;
    private WebViewErrorKind _errorKind;
    private int _status;

    /// <summary>The address of the current document (<see cref="IPlatformWebView.Source"/>).</summary>
    public Uri? Source { get; private set; }

    /// <summary>Whether a document is loading (committed, not finished).</summary>
    public bool IsLoading { get; private set; }

    /// <summary>
    ///  A navigation starts (<see cref="IPlatformWebView.NavigationStarting"/> was not canceled): forgets the error of an
    ///  earlier one. <paramref name="stringDocument"/> marks a <see cref="IPlatformWebView.NavigateToString"/> load.
    /// </summary>
    public void Starting(bool stringDocument = false)
    {
        _error = null;
        _errorKind = WebViewErrorKind.Unknown;
        _status = 0;
        _stringPending = stringDocument;
    }

    /// <summary>The address reported for <paramref name="url"/>: <c>about:blank</c> for the documents of <see cref="IPlatformWebView.NavigateToString"/>.</summary>
    public Uri? MapUrl(string? url)
    {
        if (_stringDocument || string.IsNullOrEmpty(url) || url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return string.IsNullOrEmpty(url) && !_stringDocument ? null : new Uri("about:blank");
        }

        return Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ? uri : null;
    }

    /// <summary>
    ///  The main frame committed a document at <paramref name="url"/>. Returns <see langword="false"/> when this repeats
    ///  the report of the document that is loading (no new <see cref="IPlatformWebView.NavigationCommitted"/>).
    /// </summary>
    public bool Committed(string? url)
    {
        bool stringDocument = _stringPending || (_stringDocument && IsLoading && (url is null || url.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || url == "about:blank"));
        _stringPending = false;
        _stringDocument = stringDocument;
        Uri? uri = MapUrl(url);
        if (IsLoading && uri == Source)
        {
            return false;
        }

        IsLoading = true;
        Source = uri;
        return true;
    }

    /// <summary>
    ///  The address changed without a new document (fragment, <c>history.pushState</c>; engines that report it while no
    ///  document loads). Ignored while a document loads (its <see cref="Committed"/> sets the address).
    /// </summary>
    public void SameDocumentNavigated(string url)
    {
        if (!IsLoading && MapUrl(url) is { } uri)
        {
            Source = uri;
        }
    }

    /// <summary>The main frame failed (its error may come before or after <see cref="Committed"/> of the error page).</summary>
    public void Failed(WebViewErrorKind kind, string? error)
    {
        if (_error is null)
        {
            _error = string.IsNullOrEmpty(error) ? kind.ToString() : error;
            _errorKind = kind;
        }
    }

    /// <summary>The HTTP status of the main resource (an error status: Android only reports those).</summary>
    public void HttpStatus(int status) => _status = status;

    /// <summary>
    ///  The main frame finished loading <paramref name="url"/>: the arguments of
    ///  <see cref="IPlatformWebView.NavigationCompleted"/>, or <see langword="null"/> when no document is loading (a
    ///  repeated report). A successful http(s) load without a known status reports 200.
    /// </summary>
    public WebViewNavigationCompletedEventArgs? Finished(string? url)
    {
        if (!IsLoading)
        {
            if (_error is null)
            {
                return null;
            }

            // Failed before anything committed (no error page): report the failure once.
            Source = MapUrl(url) ?? Source;
        }

        IsLoading = false;
        bool success = _error is null && (_status is 0 or (>= 200 and < 400));
        int status = _status;
        if (status == 0 && success && Source is { } source && (source.Scheme == Uri.UriSchemeHttp || source.Scheme == Uri.UriSchemeHttps))
        {
            status = 200;
        }

        WebViewNavigationCompletedEventArgs args = new(Source, success, status, success ? null : _error ?? $"HTTP {status}", success ? WebViewErrorKind.Unknown : _errorKind);
        _error = null;
        _errorKind = WebViewErrorKind.Unknown;
        _status = 0;
        return args;
    }
}
