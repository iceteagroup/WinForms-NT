// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.WebKit;

/// <summary>
///  Entry point of the WebKitGTK 4.1 host, called by the platform backends (X11, Wayland, SDL: CreateWebView) through
///  reflection so that they do not depend on WebKit. WinForms-NT, WPF NT and MAUI NT use the same engine the same way:
///  WebKitGTK 4.1 in a GTK 3 offscreen window. <see cref="Create"/> returns <see langword="null"/> when WebKitGTK 4.1 or a
///  display is not available.
/// </summary>
public static class WebKitGtk
{
    private static bool s_initialized;
    private static nint s_context;

    /// <summary>The last error of <see cref="Create"/>, for diagnostics.</summary>
    public static string? LastError { get; private set; }

    /// <summary>
    ///  Creates an offscreen web view for <paramref name="host"/>. <paramref name="addEventPump"/> registers a function
    ///  that the host's event loop calls to dispatch the GTK events (it returns whether it dispatched anything).
    /// </summary>
    public static IPlatformWebView? Create(IPlatformWindow host, Action<Func<bool>> addEventPump)
    {
        if (!OperatingSystem.IsLinux())
        {
            LastError = "WebKitGTK runs on Linux.";
            return null;
        }

        if (!s_initialized)
        {
            s_initialized = true;
            try
            {
                LastError = Initialize(addEventPump);
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                LastError = ex.Message;
            }
        }

        return s_context == 0 ? null : new WebKitGtkWebView(host, s_context);
    }

    /// <summary>Starts GTK and creates the web context. Returns why that is not possible, or <see langword="null"/>.</summary>
    private static string? Initialize(Action<Func<bool>> addEventPump)
    {
        // JavaScriptCore, loaded into this process with WebKitGTK, installs signal handlers of its own (WebAssembly's
        // fault handling, its VM traps), which clash with .NET's. The page's scripts run in WebKit's web process, not
        // here, so this process's JavaScriptCore needs neither. An environment that sets them wins.
        if (NativeLibrary.TryLoad("libglib-2.0.so.0", out _))
        {
            GLib.SetEnv("JSC_useWasmFaultSignalHandler", "0", overwrite: false);
            GLib.SetEnv("JSC_usePollingTraps", "1", overwrite: false);
        }

        if (!NativeLibrary.TryLoad("libwebkit2gtk-4.1.so.0", out _) || !NativeLibrary.TryLoad("libgtk-3.so.0", out _))
        {
            return "WebKitGTK 4.1 is not installed (libwebkit2gtk-4.1.so.0 or libgtk-3.so.0 not found). Install it "
                + "(Ubuntu, Debian: sudo apt install libwebkit2gtk-4.1-0; Fedora: sudo dnf install webkit2gtk4.1; Arch: "
                + "sudo pacman -S webkit2gtk-4.1).";
        }

        Version version = new((int)WebKitNative.GetMajorVersion(), (int)WebKitNative.GetMinorVersion());
        if (version < new Version(2, 40))
        {
            return $"WebKitGTK 2.40 or later is needed; {version} is installed.";
        }

        if (NativeUI.WebViewSandbox && WebKitSandbox.FindProblem() is { } problem)
        {
            NTWebViewSite.EngineNotice = problem;
            return problem;
        }

        if (!Gtk.InitCheck(0, 0))
        {
            return "GTK 3 could not open a display (DISPLAY or WAYLAND_DISPLAY is not set or not reachable).";
        }

        // GDK ends the process on an X error nobody traps. Input given to an offscreen window can make GTK query the
        // pointer over windows it does not have (BadWindow): a trap that is never popped makes these errors harmless.
        Gtk.GdkErrorTrapPush();

        // WebKit zooms pages by the desktop's font resolution (Xft.dpi: 192 at 200 %), which is the window's scale that
        // the views zoom them by already (WebKitWebViewBase.SetScale).
        nint settings = Gtk.SettingsGetDefault();
        if (settings != 0)
        {
            Gtk.SettingsSetLongProperty(settings, "gtk-xft-dpi", 96 * 1024, "WinFormsNT");
        }

        s_context = WebKitNative.WebContextNew();
        if (NativeUI.WebViewSandbox)
        {
            // Before the first web process of the context starts: WebKit ends the application otherwise.
            WebKitNative.WebContextSetSandboxEnabled(s_context, true);
        }

        addEventPump(Pump);
        return null;
    }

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
