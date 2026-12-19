// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Reflection;
using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.WebKit;

/// <summary>
///  The WebKit libraries the P/Invoke declarations go to: WebKitGTK 6.0 (<c>libwebkitgtk-6.0.so.4</c>,
///  <c>libjavascriptcoregtk-6.0.so.1</c>) by default, WPE WebKit 2.0 (<c>libWPEWebKit-2.0.so.1</c>, which also holds
///  JavaScriptCore) after <see cref="UseWpe"/>. Both ports export the same WebKit GLib API (<c>webkit_web_view_*</c>,
///  <c>jsc_value_*</c>), so <see cref="WebKitWebViewBase"/> serves both; a process uses one of them.
/// </summary>
internal static class WebKitLibraries
{
    internal const string WebKitGtk = "libwebkitgtk-6.0.so.4";
    internal const string JavaScriptCoreGtk = "libjavascriptcoregtk-6.0.so.1";
    internal const string Wpe = "libWPEWebKit-2.0.so.1";

    private static readonly object s_lock = new();
    private static bool s_registered;
    private static bool s_wpe;

    /// <summary>Whether the WPE port is used.</summary>
    internal static bool IsWpe => s_wpe;

    /// <summary>Installs the resolver (once per process, before the first WebKit call).</summary>
    internal static void Register()
    {
        lock (s_lock)
        {
            if (!s_registered)
            {
                s_registered = true;
                NativeLibrary.SetDllImportResolver(typeof(WebKitLibraries).Assembly, Resolve);
            }
        }
    }

    /// <summary>Sends the WebKit calls to WPE WebKit 2.0 (before any WebKitGTK call: one port per process).</summary>
    internal static void UseWpe()
    {
        Register();
        s_wpe = true;
    }

    private static nint Resolve(string name, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (s_wpe && name is WebKitGtk or JavaScriptCoreGtk)
        {
            return NativeLibrary.Load(Wpe, assembly, searchPath);
        }

        return 0;
    }
}
