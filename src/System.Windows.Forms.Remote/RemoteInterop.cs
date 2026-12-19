// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform.Remote;

/// <summary>
///  The calls of the backend into its page (client/winforms-nt.js in the browser), through <see cref="RemoteHost"/>:
///  those without a result are sent to the page by the name of their JavaScript function; the others (the screen, the
///  queued events, the files, the pixels, the wait) are answered by the host.
/// </summary>
internal static class RemoteInterop
{
    /// <summary>The connection to the page (set when the platform starts).</summary>
    internal static RemoteHost? Remote { get; set; }

    private static RemoteHost Host => Remote ?? throw new InvalidOperationException("WinForms-NT: the remote backend has not started.");

    internal static void Wakeup() => Host.Wakeup();

    internal static double[] TakeEvents() => Host.TakeEvents();

    internal static string[] TakeTexts() => Host.TakeTexts();

    internal static double[] ScreenInfo() => Host.ScreenInfo();

    internal static void CreateWindow(int id, int kind, bool transparent) => Host.Call("createWindow", id, kind, transparent);

    internal static void DestroyWindow(int id) => Host.Call("destroyWindow", id);

    internal static void SetBounds(int id, int x, int y, int width, int height, int surfaceWidth, int surfaceHeight) => Host.Call("setBounds", id, x, y, width, height, surfaceWidth, surfaceHeight);

    internal static void SetVisible(int id, bool visible) => Host.Call("setVisible", id, visible);

    internal static void SetOpacity(int id, double opacity) => Host.Call("setOpacity", id, opacity);

    internal static void SetZOrder(int[] ids) => Host.Call("setZOrder", ids);

    internal static void SetTitle(string title) => Host.Call("setTitle", title);

    internal static void SetPage(int id, bool page) => Host.Call("setPage", id, page);

    internal static void SetFavicon(string url) => Host.Call("setFavicon", url);

    internal static void EndApplication(string text, string exitUrl) => Host.Call("endApplication", text, exitUrl);

    internal static void SetCursor(int id, string css) => Host.Call("setCursor", id, css);

    internal static void Present(int id, int width, int height, System.Drawing.Rectangle tiles, nint pixels, int stride, RemoteFrames.ScrollRegion[] regions, long applied)
        => Host.Present(id, width, height, tiles, pixels, stride, regions, applied);

    internal static void RequestFrame() => Host.Call("requestFrame");

    internal static void SetTextInput(bool active, bool editing, int x, int y, int w, int h, int touchUps) => Host.Call("setTextInput", active, editing, x, y, w, h, touchUps);

    /// <summary>The invisible text field over the focused text box of window <paramref name="id"/> (winforms-nt.js, setTextMirror).</summary>
    internal static void SetTextMirror(int id, double[] values, string text, string fontFamily) => Host.Call("setTextMirror", id, values, text, fontFamily);

    internal static void ArmKeyboard(bool armed) => Host.Call("armKeyboard", armed);

    /// <summary>Where a tap opens the on-screen keyboard in window <paramref name="id"/>: x, y, width, height (CSS pixels of its canvas) each.</summary>
    internal static void SetTextAreas(int id, int[] rects) => Host.Call("setTextAreas", id, rects);

    internal static void SetTextInputOptions(string mode, string enter, string capitalize, bool autoCorrect) => Host.Call("setTextInputOptions", mode, enter, capitalize, autoCorrect);

    internal static void ClipboardWriteText(string text) => Host.Call("clipboardWriteText", text);

    internal static void ClipboardWritePng(byte[] png) => Host.Call("clipboardWritePng", png);

    internal static void ClipboardRefresh() => Host.Call("clipboardRefresh");

    internal static string FileName(int index) => Host.FileName(index);

    internal static byte[] FileData(int index) => Host.FileData(index);

    internal static void FilesDone() => Host.FilesDone();

    internal static long FileSize(int index) => Host.FileSize(index);

    /// <summary>The most the page may upload at once, in bytes.</summary>
    internal static long MaxUpload => Host.MaxUpload;

    /// <summary>A short message in the page's status line (a refused upload), shown for a few seconds.</summary>
    internal static void Notice(string text) => Host.Call("notice", text);

    /// <summary>What the control under a drag accepts (copy, move, link, none): the browser's drop cursor.</summary>
    internal static void SetDropEffect(string effect) => Host.Call("setDropEffect", effect);

    internal static void OpenUri(string uri) => Host.Call("openUri", uri);

    internal static void Beep() => Host.Call("beep");

    internal static double Now() => Host.Now();

    internal static void PickFiles(int request, string accept, bool multiple) => Host.Call("pickFiles", request, accept, multiple);

    internal static void Download(string name, byte[] data, string contentType) => Host.Call("download", name, data, contentType);

    internal static void WebViewCreate(int windowId, int id) => Host.Call("webviewCreate", windowId, id);

    internal static void WebViewDestroy(int id) => Host.Call("webviewDestroy", id);

    internal static void WebViewBounds(int id, double x, double y, double width, double height) => Host.Call("webviewBounds", id, x, y, width, height);

    internal static void WebViewClip(int id, bool clip, double x, double y, double width, double height) => Host.Call("webviewClip", id, clip, x, y, width, height);

    internal static void WebViewVisible(int id, bool visible) => Host.Call("webviewVisible", id, visible);

    internal static void WebViewFocus(int id) => Host.Call("webviewFocus", id);

    internal static void WebViewReleaseFocus() => Host.Call("webviewReleaseFocus");

    internal static void WebViewNavigate(int id, string url) => Host.Call("webviewNavigate", id, url);

    internal static void WebViewHtml(int id, string html) => Host.Call("webviewHtml", id, html);

    internal static void WebViewReload(int id) => Host.Call("webviewReload", id);

    internal static void WebViewStop(int id) => Host.Call("webviewStop", id);

    /// <summary>Runs a script in a web view's document; the page answers with an event (19, kind 5) for the request.</summary>
    internal static void WebViewEval(int id, int request, string script) => Host.Call("webviewEval", id, request, script);

    internal static void WebViewScripts(int id, string[] scripts) => Host.Call("webviewScripts", id, scripts);

    internal static void WebViewPost(int id, string message) => Host.Call("webviewPost", id, message);

    /// <summary>Waits for an event, a wakeup or the timeout (-1: none).</summary>
    internal static int Wait(int milliseconds) => Host.Wait(milliseconds);
}
