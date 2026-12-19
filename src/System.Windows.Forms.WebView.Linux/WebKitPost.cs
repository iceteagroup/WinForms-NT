// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.WebKit;

/// <summary>
///  A POST navigation of <see cref="WebKitWebViewBase.Navigate"/>: the WebKit GLib API (WebKitGTK 6.0, WPE 2.0) has no request body
///  (<c>webkit_web_view_load_request</c> only sends GETs), so the request is sent with libsoup 3 (the HTTP library
///  WebKitGTK itself uses) and the response is loaded into the view with <c>webkit_web_view_load_bytes</c> at the address
///  of the response (after redirects), with its MIME type and charset: the document has the right URL, origin and base
///  for its links, scripts and later requests.
/// </summary>
/// <remarks>
///  <para>
///  Cookies stay shared: the request carries the cookies of the view's network session for the address
///  (<c>webkit_cookie_manager_get_cookies</c>, put into a <c>SoupCookieJar</c> of the request's session, which also
///  follows redirects with them), and the cookies of the jar are given back to the view's cookie manager after the
///  response (<c>Set-Cookie</c> of the response and of its redirects). The user agent is the view's.
///  </para>
///  <para>
///  History: the document is a history item with the response's address; going back or forward to it, or reloading it,
///  requests that address again with a GET (no "resend the form" prompt, as WebKit does for data loads). The
///  certificate of the response is not shown to WebKit (<c>EncryptionLevel</c> comes from the https scheme).
///  </para>
/// </remarks>
internal sealed unsafe class WebKitPost
{
    private readonly WebKitWebViewBase _owner;
    private readonly Uri _uri;
    private readonly byte[] _body;
    private readonly string? _headers;
    private readonly string? _userAgent;
    private readonly nint _cookieManager;
    private nint _session;
    private nint _jar;
    private nint _message;
    private GCHandle _self;

    private WebKitPost(WebKitWebViewBase owner, nint cookieManager, Uri uri, byte[] body, string? headers, string? userAgent)
    {
        _owner = owner;
        _cookieManager = cookieManager;
        _uri = uri;
        _body = body;
        _headers = headers;
        _userAgent = userAgent;
    }

    /// <summary>Starts the request; the result comes back through <see cref="WebKitWebViewBase.OnPostResponse"/> or <see cref="WebKitWebViewBase.OnPostFailed"/>.</summary>
    internal static void Start(WebKitWebViewBase owner, nint webView, Uri uri, byte[] body, string? headers, string? userAgent)
    {
        nint cookieManager = WebKitNative.NetworkSessionGetCookieManager(WebKitNative.GetNetworkSession(webView));
        WebKitPost post = new(owner, cookieManager, uri, body, headers, userAgent);
        post._self = GCHandle.Alloc(post);
        WebKitNative.CookieManagerGetCookies(cookieManager, uri.AbsoluteUri, 0, (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnCookies, GCHandle.ToIntPtr(post._self));
    }

    /// <summary>The request headers of Windows Forms that libsoup or the body set itself.</summary>
    internal static bool IsManagedHeader(string name)
        => name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase) || name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Host", StringComparison.OrdinalIgnoreCase);

    [UnmanagedCallersOnly]
    private static void OnCookies(nint source, nint result, nint data)
    {
        WebKitPost post = (WebKitPost)GCHandle.FromIntPtr(data).Target!;
        try
        {
            post.Send(result);
        }
        catch (Exception ex)
        {
            WebKitGtk.ReportException(ex);
            post.Fail(WebViewErrorKind.UnexpectedError, ex.Message);
        }
    }

    private void Send(nint cookiesResult)
    {
        _session = Soup.SessionNew();
        _jar = Soup.CookieJarNew();
        Soup.SessionAddFeature(_session, _jar);
        if (!string.IsNullOrEmpty(_userAgent))
        {
            Soup.SessionSetUserAgent(_session, _userAgent);
        }

        nint error = 0;
        nint cookies = WebKitNative.CookieManagerGetCookiesFinish(_cookieManager, cookiesResult, &error);
        if (cookies != 0)
        {
            // The jar takes the cookies (owned by us).
            foreach (nint cookie in GLib.ListItems(cookies))
            {
                Soup.CookieJarAddCookie(_jar, cookie);
            }

            GLib.ListFree(cookies);
        }
        else if (error != 0)
        {
            GLib.ErrorFree(error);
        }

        _message = Soup.MessageNew("POST", _uri.AbsoluteUri);
        if (_message == 0)
        {
            Fail(WebViewErrorKind.UnexpectedError, $"Invalid address {_uri}");
            return;
        }

        nint headers = Soup.MessageGetRequestHeaders(_message);
        foreach ((string name, string value) in WebViewHttp.ParseHeaders(_headers))
        {
            if (!IsManagedHeader(name))
            {
                Soup.MessageHeadersAppend(headers, name, value);
            }
        }

        fixed (byte* body = _body)
        {
            nint bytes = GLib.BytesNew(body, (nuint)_body.Length);
            Soup.MessageSetRequestBodyFromBytes(_message, WebViewHttp.PostContentType(_headers), bytes);
            GLib.BytesUnref(bytes);
        }

        Soup.SessionSendAndReadAsync(_session, _message, 0, 0, (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnResponse, GCHandle.ToIntPtr(_self));
    }

    [UnmanagedCallersOnly]
    private static void OnResponse(nint source, nint result, nint data)
    {
        WebKitPost post = (WebKitPost)GCHandle.FromIntPtr(data).Target!;
        try
        {
            post.Receive(result);
        }
        catch (Exception ex)
        {
            WebKitGtk.ReportException(ex);
            post.Fail(WebViewErrorKind.UnexpectedError, ex.Message);
        }
    }

    private void Receive(nint result)
    {
        nint error = 0;
        nint bytes = Soup.SessionSendAndReadFinish(_session, result, &error);
        if (bytes == 0)
        {
            (string domain, int code) = GLib.ErrorDomainAndCode(error);
            string message = GLib.ErrorMessage(error);
            GLib.ErrorFree(error);
            Fail(WebViewErrorMapping.FromGError(domain, code), message);
            return;
        }

        int status = (int)Soup.MessageGetStatus(_message);
        string address = GLib.TakeString(GLib.UriToString(Soup.MessageGetUri(_message))) ?? _uri.AbsoluteUri;
        string? contentType = Marshal.PtrToStringUTF8(Soup.MessageHeadersGetOne(Soup.MessageGetResponseHeaders(_message), "Content-Type"));
        (string mimeType, string? charset) = WebViewHttp.ParseContentType(contentType);

        // Set-Cookie of the response (and of its redirects) go to the view's cookie manager.
        nint cookies = Soup.CookieJarAllCookies(_jar);
        foreach (nint cookie in GLib.ListItems(cookies))
        {
            WebKitNative.CookieManagerAddCookie(_cookieManager, cookie, 0, 0, 0);
            Soup.CookieFree(cookie);
        }

        GLib.SListFree(cookies);

        _owner.OnPostResponse(bytes, mimeType, charset, address, status);
        GLib.BytesUnref(bytes);
        Release();
    }

    private void Fail(WebViewErrorKind kind, string message)
    {
        _owner.OnPostFailed(_uri, kind, message);
        Release();
    }

    private void Release()
    {
        if (_message != 0)
        {
            GObject.Unref(_message);
            _message = 0;
        }

        if (_jar != 0)
        {
            GObject.Unref(_jar);
            _jar = 0;
        }

        if (_session != 0)
        {
            GObject.Unref(_session);
            _session = 0;
        }

        if (_self.IsAllocated)
        {
            _self.Free();
        }
    }
}
