// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  A platform that knows colors of the desktop that a theme can follow: the title bar of Windows 11 (accent color
///  on title bars, or the Mica material tinted by the wallpaper). Theme palette entries reference them as
///  <c>"system:Name, fallback"</c> (<see cref="NTThemeDefinition.ParseColor"/>); platforms without the color (and
///  every platform but Win32) give the fallback, the theme constant.
/// </summary>
internal interface IPlatformSystemPalette
{
    /// <summary>
    ///  The system color <paramref name="name"/> (<see cref="NTSystemPalette"/> names) for a light or dark
    ///  (<paramref name="dark"/>) window, or <see langword="null"/> when the desktop does not define it.
    /// </summary>
    Color? GetSystemColor(string name, bool dark);
}

/// <summary>The system colors themes can reference (<c>"system:Name, fallback"</c>), see <see cref="IPlatformSystemPalette"/>.</summary>
internal static class NTSystemPalette
{
    /// <summary>The background of the caption of the active window.</summary>
    internal const string Caption = "Caption";

    /// <summary>The background of the caption of inactive windows.</summary>
    internal const string CaptionInactive = "CaptionInactive";

    /// <summary>The title and caption button glyphs of the active window.</summary>
    internal const string CaptionText = "CaptionText";

    /// <summary>The 1 pixel border of the active window.</summary>
    internal const string Border = "Border";

    private static int s_version;

    /// <summary>Incremented when the system colors change: themes drop the colors they resolved from them.</summary>
    internal static int Version => Volatile.Read(ref s_version);

    /// <summary>The system color <paramref name="name"/> of the current platform, or <see langword="null"/>.</summary>
    internal static Color? Get(string name, bool dark)
    {
        try
        {
            return NTPlatform.IsInitialized && NTPlatform.Current is IPlatformSystemPalette palette ? palette.GetSystemColor(name, dark) : null;
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            return null;
        }
    }

    /// <summary>
    ///  The platform reports that the system colors changed (accent color, "Show accent color on title bars", the
    ///  wallpaper): the themes resolve them again and every window repaints.
    /// </summary>
    internal static void OnChanged()
    {
        Interlocked.Increment(ref s_version);
        NTThemeBrushes.Clear();
        foreach (NTTopLevelWindow window in NTWindowManager.Windows)
        {
            window.InvalidateAll();
        }
    }
}
