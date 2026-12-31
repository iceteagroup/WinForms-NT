// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;

namespace System.Windows.Forms.Platform.Browser;

/// <summary>The calls into winforms-nt.js (registered as the "winforms-nt" module) and the native wait.</summary>
internal static partial class BrowserInterop
{
    internal const string Module = "winforms-nt";

    [JSImport("init", Module)]
    internal static partial void Init(JSObject runtime);

    [JSImport("jspiSupported", Module)]
    internal static partial bool JspiSupported();

    [JSImport("blockingMode", Module)]
    internal static partial string BlockingMode();

    [JSImport("startLoop", Module)]
    internal static partial void StartLoop(int entry, int pumpEntry, int queryUnloadEntry);

    [JSImport("fatal", Module)]
    internal static partial void Fatal(string text);

    [JSImport("wakeup", Module)]
    internal static partial void Wakeup();

    [JSImport("takeEvents", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] TakeEvents();

    [JSImport("takeTexts", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.String>>]
    internal static partial string[] TakeTexts();

    [JSImport("screenInfo", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] ScreenInfo();

    [JSImport("createWindow", Module)]
    internal static partial void CreateWindow(int id, int kind, bool transparent);

    [JSImport("destroyWindow", Module)]
    internal static partial void DestroyWindow(int id);

    [JSImport("setBounds", Module)]
    internal static partial void SetBounds(int id, int x, int y, int width, int height, int surfaceWidth, int surfaceHeight);

    [JSImport("setVisible", Module)]
    internal static partial void SetVisible(int id, bool visible);

    [JSImport("setOpacity", Module)]
    internal static partial void SetOpacity(int id, double opacity);

    [JSImport("setZOrder", Module)]
    internal static partial void SetZOrder([JSMarshalAs<JSType.Array<JSType.Number>>] int[] ids);

    [JSImport("setTitle", Module)]
    internal static partial void SetTitle(string title);

    [JSImport("setPage", Module)]
    internal static partial void SetPage(int id, bool page);

    [JSImport("setFavicon", Module)]
    internal static partial void SetFavicon(string url);

    [JSImport("endApplication", Module)]
    internal static partial void EndApplication(string text, string exitUrl);

    [JSImport("setCursor", Module)]
    internal static partial void SetCursor(int id, string css);

    [JSImport("present", Module)]
    internal static partial void Present(int id, int pointer, int width, int height, int x, int y, int w, int h);

    [JSImport("stats", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] Stats();

    [JSImport("requestFrame", Module)]
    internal static partial void RequestFrame();

    [JSImport("setTextInput", Module)]
    internal static partial void SetTextInput(bool active, bool editing, int x, int y, int w, int h);

    [JSImport("setTextMirror", Module)]
    internal static partial void SetTextMirror(int id, [JSMarshalAs<JSType.Array<JSType.Number>>] double[] values, string text, string fontFamily);

    [JSImport("armKeyboard", Module)]
    internal static partial void ArmKeyboard(bool armed);

    [JSImport("setTextInputOptions", Module)]
    internal static partial void SetTextInputOptions(string mode, string enter, string capitalize, bool autoCorrect);

    [JSImport("clipboardWriteText", Module)]
    internal static partial void ClipboardWriteText(string text);

    [JSImport("clipboardWritePng", Module)]
    internal static partial void ClipboardWritePng(byte[] png);

    [JSImport("clipboardRefresh", Module)]
    internal static partial void ClipboardRefresh();

    [JSImport("fileName", Module)]
    internal static partial string FileName(int index);

    [JSImport("fileData", Module)]
    internal static partial byte[] FileData(int index);

    [JSImport("filesDone", Module)]
    internal static partial void FilesDone();

    [JSImport("openUri", Module)]
    internal static partial void OpenUri(string uri);

    [JSImport("beep", Module)]
    internal static partial void Beep();

    [JSImport("now", Module)]
    internal static partial double Now();

    [JSImport("log", Module)]
    internal static partial void Log(string text);

    [JSImport("fetchFiles", Module)]
    [return: JSMarshalAs<JSType.Promise<JSType.Number>>]
    internal static partial Task<int> FetchFiles([JSMarshalAs<JSType.Array<JSType.String>>] string[] urls);

    [JSImport("hasUserActivation", Module)]
    internal static partial bool HasUserActivation();

    [JSImport("pickFiles", Module)]
    internal static partial void PickFiles(int request, string accept, bool multiple);

    [JSImport("download", Module)]
    internal static partial void Download(string name, byte[] data, string contentType);

    [JSImport("storageGet", Module)]
    internal static partial string? StorageGet(string key);

    [JSImport("storageSet", Module)]
    internal static partial void StorageSet(string key, string? value);

    [JSImport("storageKeys", Module)]
    internal static partial string[] StorageKeys();

    [JSImport("browserInfo", Module)]
    internal static partial string BrowserInfo();

    [JSImport("evalScript", Module)]
    internal static partial Task<string?> EvalScript(string script);

    [JSImport("mediaCreate", Module)]
    internal static partial void MediaCreate(int id);

    [JSImport("mediaDestroy", Module)]
    internal static partial void MediaDestroy(int id);

    [JSImport("mediaOpen", Module)]
    internal static partial void MediaOpen(int id, string url);

    [JSImport("mediaOpenBytes", Module)]
    internal static partial void MediaOpenBytes(int id, byte[] data, string contentType);

    [JSImport("mediaClose", Module)]
    internal static partial void MediaClose(int id);

    [JSImport("mediaRate", Module)]
    internal static partial void MediaRate(int id, double rate);

    [JSImport("mediaSeek", Module)]
    internal static partial void MediaSeek(int id, double seconds);

    [JSImport("mediaVolume", Module)]
    internal static partial void MediaVolume(int id, double volume);

    /// <summary>[position s, duration s, width, height, buffering (0/1), download progress 0..1].</summary>
    [JSImport("mediaInfo", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] MediaInfo(int id);

    [JSImport("mediaFramePixels", Module)]
    internal static partial byte[] MediaFramePixels(int id);

    [JSImport("webviewCreate", Module)]
    internal static partial void WebViewCreate(int windowId, int id);

    [JSImport("webviewDestroy", Module)]
    internal static partial void WebViewDestroy(int id);

    [JSImport("webviewBounds", Module)]
    internal static partial void WebViewBounds(int id, double x, double y, double width, double height);

    [JSImport("webviewClip", Module)]
    internal static partial void WebViewClip(int id, bool clip, double x, double y, double width, double height);

    [JSImport("webviewVisible", Module)]
    internal static partial void WebViewVisible(int id, bool visible);

    [JSImport("webviewFocus", Module)]
    internal static partial void WebViewFocus(int id);

    [JSImport("webviewReleaseFocus", Module)]
    internal static partial void WebViewReleaseFocus();

    [JSImport("webviewNavigate", Module)]
    internal static partial void WebViewNavigate(int id, string url);

    [JSImport("webviewHtml", Module)]
    internal static partial void WebViewHtml(int id, string html);

    [JSImport("webviewReload", Module)]
    internal static partial void WebViewReload(int id);

    [JSImport("webviewStop", Module)]
    internal static partial void WebViewStop(int id);

    [JSImport("webviewEval", Module)]
    internal static partial string WebViewEval(int id, string script);

    [JSImport("webviewScripts", Module)]
    internal static partial void WebViewScripts(int id, [JSMarshalAs<JSType.Array<JSType.String>>] string[] scripts);

    [JSImport("webviewPost", Module)]
    internal static partial void WebViewPost(int id, string message);

    [JSImport("accessibilityStart", Module)]
    internal static partial bool AccessibilityStart(int mode);

    /// <summary>The elements of a window that changed (<see cref="AriaDocument"/>).</summary>
    [JSImport("accessibilityUpdate", Module)]
    internal static partial void AccessibilityUpdate(int id, string changes);

    [JSImport("accessibilityFocus", Module)]
    internal static partial void AccessibilityFocus(int id, int node);

    [JSImport("accessibilityBlocked", Module)]
    internal static partial void AccessibilityBlocked(int id, bool blocked);

    [JSImport("accessibilityAnnounce", Module)]
    internal static partial void AccessibilityAnnounce(string text, bool assertive);

    /// <summary>
    ///  Waits for an event, a wakeup or the timeout (-1: none) by suspending the WebAssembly stack (JSPI). Returns at once
    ///  (0) when the stack cannot be suspended. Native: wfnt_browser.c.
    /// </summary>
    [DllImport("wfnt_browser", EntryPoint = "wfnt_wait")]
    internal static extern int Wait(int milliseconds);
}
