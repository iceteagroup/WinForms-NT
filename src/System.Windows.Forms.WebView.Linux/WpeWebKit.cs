// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.WebKit;

/// <summary>
///  Entry point of the WPE WebKit host (offscreen rendering, <see cref="WpeWebView"/>), called by the platform backend
///  (SdlPlatform.CreateWebView) through reflection when the window has no X11 handle (SDL on Wayland) or when
///  WINFORMSNT_WEBVIEW=WPE. <see cref="Create"/> returns <see langword="null"/> when WPE WebKit 2.0, libwpe 1.x or
///  WPEBackend-fdo 1.x are not installed (Debian 13+/Ubuntu 25.04+: <c>libwpewebkit-2.0-1 libwpebackend-fdo-1.0-1</c>;
///  Fedora: <c>wpewebkit wpebackend-fdo</c>).
/// </summary>
public static class WpeWebKit
{
    private static bool s_initialized;
    private static bool s_available;
    private static readonly List<WpeWebView> s_views = [];

    /// <summary>The last error of <see cref="Create"/>, for diagnostics.</summary>
    public static string? LastError { get; private set; }

    /// <summary>Whether WPE WebKit 2.0, libwpe and WPEBackend-fdo can be loaded (without initializing them).</summary>
    public static bool IsInstalled
        => NativeLibrary.TryLoad(WebKitLibraries.Wpe, out _) && NativeLibrary.TryLoad("libwpe-1.0.so.1", out _)
            && NativeLibrary.TryLoad(WpeNative.FdoBackendLibrary, out _) && NativeLibrary.TryLoad("libwayland-server.so.0", out _);

    /// <summary>
    ///  Creates an offscreen web view for <paramref name="host"/>. <paramref name="addEventPump"/> registers a function
    ///  that the host's event loop calls to dispatch the GLib events (it returns whether it dispatched anything).
    /// </summary>
    public static IPlatformWebView? Create(IPlatformWindow host, Action<Func<bool>> addEventPump)
    {
        if (!OperatingSystem.IsLinux())
        {
            LastError = "WPE WebKit runs on Linux.";
            return null;
        }

        if (!s_initialized)
        {
            s_initialized = true;
            try
            {
                if (!IsInstalled)
                {
                    LastError = "WPE WebKit 2.0 is not installed (libWPEWebKit-2.0.so.1, libwpe-1.0.so.1 or libWPEBackend-fdo-1.0.so.1 "
                        + "not found): web views in a Wayland window need it. Install it where it is packaged (Debian 13+, Ubuntu 25.04+: "
                        + "sudo apt install libwpewebkit-2.0-1 libwpebackend-fdo-1.0-1), or run on X11 (XWayland) with WebKitGTK 6.0: "
                        + "WINFORMS_NT_PLATFORM=x11.";
                    return null;
                }

                if (WebKitGtk.WasInitialized)
                {
                    LastError = "WebKitGTK is already used by this process (one WebKit port per process).";
                    return null;
                }

                if (WebKitSandbox.FindProblem() is { } problem)
                {
                    LastError = problem;
                    NTWebViewSite.EngineNotice = problem;
                    return null;
                }

                WebKitLibraries.UseWpe();

                // The frames are read from shared memory: the web process renders with Mesa's software rasterizer
                // (a GPU would export EGL buffers, which this host does not read).
                // (g_setenv: the native environment, which the WebKit processes inherit.)
                GLib.SetEnv("LIBGL_ALWAYS_SOFTWARE", "1", overwrite: false);

                if (!WpeNative.LoaderInit(WpeNative.FdoBackendLibrary))
                {
                    LastError = "wpe_loader_init(libWPEBackend-fdo-1.0.so.1) failed.";
                    return null;
                }

                if (!WpeNative.FdoInitializeShm())
                {
                    LastError = "wpe_fdo_initialize_shm failed.";
                    return null;
                }

                s_available = true;
                addEventPump(WebKitGtk.Pump);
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

        WpeWebView view = new(host);
        s_views.Add(view);
        return view;
    }

    internal static void Unregister(WpeWebView view) => s_views.Remove(view);
}
