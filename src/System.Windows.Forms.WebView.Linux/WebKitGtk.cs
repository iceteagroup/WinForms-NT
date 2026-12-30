// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.WebKit;

/// <summary>
///  Entry point of the WebKitGTK host, called by the platform backend (SdlPlatform.CreateWebView) through reflection so
///  that the backend does not depend on WebKit: <see cref="Create"/> returns <see langword="null"/> when WebKitGTK 6.0
///  or an X11 display is not available.
/// </summary>
public static class WebKitGtk
{
    private static bool s_initialized;
    private static bool s_available;
    private static readonly List<WebKitGtkWebView> s_views = [];

    /// <summary>The last error of <see cref="Create"/>, for diagnostics.</summary>
    public static string? LastError { get; private set; }

    /// <summary>Whether WebKitGTK was initialized in this process (then WPE WebKit cannot be used: one port per process).</summary>
    internal static bool WasInitialized => s_initialized && s_available;

    /// <summary>Whether WebKitGTK 6.0 and GTK 4 can be loaded (without initializing them).</summary>
    public static bool IsInstalled
        => NativeLibrary.TryLoad("libwebkitgtk-6.0.so.4", out nint webkit) && NativeLibrary.TryLoad("libgtk-4.so.1", out nint gtk)
            && webkit != 0 && gtk != 0;

    /// <summary>
    ///  Creates a web view embedded in the X11 window <paramref name="x11Window"/> of <paramref name="host"/>.
    ///  <paramref name="addEventPump"/> registers a function that the host's event loop calls to dispatch the GTK
    ///  events (it returns whether it dispatched anything).
    /// </summary>
    public static IPlatformWebView? Create(IPlatformWindow host, nint x11Display, ulong x11Window, Action<Func<bool>> addEventPump)
    {
        if (!OperatingSystem.IsLinux() || x11Window == 0)
        {
            LastError = "WebKitGTK embedding needs an X11 window.";
            return null;
        }

        if (!s_initialized)
        {
            if (WebKitLibraries.IsWpe)
            {
                LastError = "WPE WebKit is already used by this process (one WebKit port per process).";
                return null;
            }

            s_initialized = true;
            WebKitLibraries.Register();
            try
            {
                if (!IsInstalled)
                {
                    LastError = "WebKitGTK 6.0 is not installed (libwebkitgtk-6.0.so.4 or libgtk-4.so.1 not found). Install it "
                        + "(Ubuntu, Debian: sudo apt install libwebkitgtk-6.0-4; Fedora: sudo dnf install webkitgtk6.0; Arch: "
                        + "sudo pacman -S webkitgtk-6.0), or use WPE WebKit (WINFORMSNT_WEBVIEW=WPE).";
                    return null;
                }

                if (WebKitSandbox.FindProblem() is { } problem)
                {
                    LastError = problem;
                    NTWebViewSite.EngineNotice = problem;
                    return null;
                }

                // GTK must talk to the same X server as the host window: the X11 backend, never Wayland.
                Gtk.GdkSetAllowedBackends("x11");
                s_available = Gtk.InitCheck();
                if (!s_available)
                {
                    LastError = "gtk_init_check failed (no X11 display?).";
                    return null;
                }

                addEventPump(Pump);
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                LastError = ex.Message;
                s_available = false;
            }
        }

        if (!s_available)
        {
            return null;
        }

        WebKitGtkWebView view = new(host, x11Display, (nuint)x11Window);
        s_views.Add(view);
        return view;
    }

    internal static void Unregister(WebKitGtkWebView view) => s_views.Remove(view);

    /// <summary>Dispatches the pending GTK/GLib events. Returns whether anything was dispatched.</summary>
    public static bool Pump()
    {
        bool any = false;
        for (int i = 0; i < 100 && GLib.MainContextPending(0); i++)
        {
            GLib.MainContextIteration(0, mayBlock: false);
            any = true;
        }

        return any;
    }

    internal static void ReportException(Exception exception)
    {
        Debug.WriteLine(exception);
        Console.Error.WriteLine($"WinForms-NT WebKitGTK host: {exception}");
    }
}
