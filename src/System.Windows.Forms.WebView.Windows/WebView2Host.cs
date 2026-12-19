// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Reflection;
using Microsoft.Web.WebView2.Core;

namespace System.Windows.Forms.Platform.Edge;

/// <summary>
///  Entry point of the WebView2 host, called by the platform backends (Win32Platform.CreateWebView, SdlPlatform.CreateWebView) through reflection so
///  that the backend does not depend on WebView2: <see cref="Create"/> returns <see langword="null"/> when the WebView2
///  runtime is not installed or the UI thread cannot host it.
/// </summary>
public static class WebView2Host
{
    private static Task<CoreWebView2Environment>? s_environment;
    private static string? s_browserVersion;

    /// <summary>The last error of <see cref="Create"/> (or of the asynchronous engine start), for diagnostics.</summary>
    public static string? LastError { get; internal set; }

    /// <summary>The version of the installed WebView2 runtime, or <see langword="null"/> when it is not installed.</summary>
    public static string? BrowserVersion
    {
        get
        {
            if (s_browserVersion is null && OperatingSystem.IsWindows())
            {
                try
                {
                    s_browserVersion = CoreWebView2Environment.GetAvailableBrowserVersionString();
                }
                catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
                {
                    LastError = ex.Message;
                }
            }

            return s_browserVersion;
        }
    }

    /// <summary>
    ///  Creates a web view in the Win32 window <paramref name="hwnd"/> of <paramref name="host"/> (the HWND of
    ///  the Win32 backend window, or the SDL window's <c>SDL_PROP_WINDOW_WIN32_HWND_POINTER</c>). <paramref name="wakeup"/> makes the host's event loop return after
    ///  the view raised events from a window message (thread-safe).
    /// </summary>
    /// <remarks>
    ///  WebView2 needs a single-threaded apartment with a message pump: the UI thread must be STA (<c>[STAThread]</c> on
    ///  <c>Main</c>) and the host's event loop must dispatch the thread's window messages (the Win32 and SDL backends do,
    ///  for all windows of the thread). The host window must not be presented with UpdateLayeredWindow (its children
    ///  would not be drawn): the Win32 backend switches it to a window region first. The engine starts asynchronously; the view queues navigations and scripts until it is ready.
    /// </remarks>
    public static IPlatformWebView? Create(IPlatformWindow host, nint hwnd, Action wakeup)
    {
        if (!OperatingSystem.IsWindows() || hwnd == 0)
        {
            LastError = "WebView2 needs a Win32 window.";
            return null;
        }

        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
        {
            LastError = "WebView2 needs a single-threaded apartment: mark Main with [STAThread].";
            ReportError(LastError);
            return null;
        }

        if (string.IsNullOrEmpty(BrowserVersion))
        {
            LastError ??= "The WebView2 runtime is not installed (https://developer.microsoft.com/microsoft-edge/webview2/).";
            return null;
        }

        if (s_environment is null || s_environment.IsFaulted || s_environment.IsCanceled)
        {
            // One environment (browser process, user data folder) for every view of the application.
            s_environment = CoreWebView2Environment.CreateAsync(browserExecutableFolder: null, userDataFolder: UserDataFolder());
        }

        try
        {
            return new WebView2WebView(host, hwnd, s_environment, s_browserVersion!, wakeup);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            LastError = ex.Message;
            ReportError(ex.ToString());
            return null;
        }
    }

    /// <summary>The user data folder of the application: <c>%LOCALAPPDATA%\&lt;application&gt;\WebView2</c>.</summary>
    internal static string UserDataFolder()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(root))
        {
            root = Path.GetTempPath();
        }

        return Path.Combine(root, ApplicationName(), "WebView2");
    }

    internal static string ApplicationName()
    {
        string? name = Assembly.GetEntryAssembly()?.GetName().Name;
        if (string.IsNullOrEmpty(name))
        {
            name = AppDomain.CurrentDomain.FriendlyName;
        }

        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid, '_');
        }

        return string.IsNullOrWhiteSpace(name) ? "WinFormsNT" : name;
    }

    /// <summary>Parses a WebView2 version string ("131.0.2903.70", possibly followed by a channel name).</summary>
    internal static Version ParseVersion(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return new Version(0, 0);
        }

        int space = text.IndexOf(' ');
        if (space >= 0)
        {
            text = text[..space];
        }

        return Version.TryParse(text, out Version? version) ? version : new Version(0, 0);
    }

    internal static void ReportException(Exception exception)
    {
        Debug.WriteLine(exception);
        Console.Error.WriteLine($"WinForms-NT WebView2 host: {exception}");
    }

    internal static void ReportError(string message)
    {
        Debug.WriteLine(message);
        Console.Error.WriteLine($"WinForms-NT WebView2 host: {message}");
    }
}
