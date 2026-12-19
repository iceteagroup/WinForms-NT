// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.Cocoa;

/// <summary>
///  Entry point of the WKWebView host, called by the platform backend (SdlPlatform.CreateWebView) through reflection so
///  that the backend does not depend on WebKit: <see cref="Create"/> returns <see langword="null"/> when WebKit cannot be
///  used (not on macOS, not on the main thread).
/// </summary>
public static class WKWebViewHost
{
    private const string WebKitFramework = "/System/Library/Frameworks/WebKit.framework/WebKit";

    private static bool? s_loaded;

    /// <summary>The last error of <see cref="Create"/>, for diagnostics.</summary>
    public static string? LastError { get; internal set; }

    /// <summary>
    ///  Creates a web view in the <c>NSWindow</c> <paramref name="nsWindow"/> of <paramref name="host"/> (the SDL window's
    ///  <c>SDL_PROP_WINDOW_COCOA_WINDOW_POINTER</c>). <paramref name="wakeup"/> makes the host's event loop return after
    ///  the view raised events (thread-safe).
    /// </summary>
    /// <remarks>
    ///  AppKit and WebKit must be used on the main thread: the WinForms-NT UI thread is the main thread on macOS (SDL
    ///  requires it for its windows; .NET runs <c>Main</c> on the process's main thread). WebKit's callbacks are
    ///  delivered by the main run loop, which the SDL event loop runs.
    /// </remarks>
    public static IPlatformWebView? Create(IPlatformWindow host, nint nsWindow, Action wakeup)
    {
        if (!OperatingSystem.IsMacOS() || nsWindow == 0)
        {
            LastError = "WKWebView needs an NSWindow on macOS.";
            return null;
        }

        s_loaded ??= NativeLibrary.TryLoad(WebKitFramework, out _);
        if (s_loaded != true)
        {
            LastError = "WebKit.framework could not be loaded.";
            return null;
        }

        try
        {
            using AutoreleasePool pool = new();
            if (!ObjC.SendReturnBool(ObjC.Class("NSThread"), "isMainThread"))
            {
                LastError = "WKWebView must be created on the main thread.";
                ReportError(LastError);
                return null;
            }

            if (ObjC.Class("WKWebView") == 0)
            {
                LastError = "The WKWebView class is not available.";
                return null;
            }

            return new CocoaWebView(host, nsWindow, wakeup);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            LastError = ex.Message;
            ReportError(ex.ToString());
            return null;
        }
    }

    internal static void ReportException(Exception exception)
    {
        Debug.WriteLine(exception);
        Console.Error.WriteLine($"WinForms-NT WKWebView host: {exception}");
    }

    internal static void ReportError(string message)
    {
        Debug.WriteLine(message);
        Console.Error.WriteLine($"WinForms-NT WKWebView host: {message}");
    }
}
