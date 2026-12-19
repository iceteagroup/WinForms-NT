// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  The colors of the Windows 11 title bar, computed from the desktop settings (platform independent, so they can be
///  tested everywhere; the Win32 backend reads the settings): the accent color when "Show accent color on title bars
///  and window borders" is on, else an approximation of the Mica material over the wallpaper.
/// </summary>
/// <remarks>
///  Mica (WinUI <c>MicaController</c> defaults): the wallpaper, blurred, takes the luminosity of the base color
///  (luminosity blend, luminosity opacity 1), then the base color is laid over it at the tint opacity: light base
///  <c>#F3F3F3</c> at 50 %, dark base <c>#202020</c> at 80 %. DWM samples the wallpaper behind each window; this
///  approximation uses the average color of the whole wallpaper (or the solid desktop color), so a window shows the
///  overall tint of the wallpaper, not the part it covers. Inactive windows show the base color (Mica turns off).
/// </remarks>
internal static class NTMica
{
    internal static readonly Color LightBase = Color.FromArgb(0xF3, 0xF3, 0xF3);

    internal static readonly Color DarkBase = Color.FromArgb(0x20, 0x20, 0x20);

    /// <summary>The base color of Mica, also the caption of inactive windows.</summary>
    internal static Color Base(bool dark) => dark ? DarkBase : LightBase;

    /// <summary>The caption color of an active window over a wallpaper of average color <paramref name="wallpaper"/>.</summary>
    internal static Color Caption(Color wallpaper, bool dark)
    {
        Color tint = Base(dark);
        float opacity = dark ? 0.8f : 0.5f;
        (float r, float g, float b) = SetLuminosity(wallpaper.R / 255f, wallpaper.G / 255f, wallpaper.B / 255f, Luminosity(tint.R / 255f, tint.G / 255f, tint.B / 255f));
        return Color.FromArgb(
            Channel(r + (tint.R / 255f - r) * opacity),
            Channel(g + (tint.G / 255f - g) * opacity),
            Channel(b + (tint.B / 255f - b) * opacity));
    }

    /// <summary>
    ///  The title color on a caption of color <paramref name="caption"/> (an accent color): black on light colors,
    ///  white on dark ones, the test of Windows (<c>5 G + 2 R + B &gt; 8 × 128</c>).
    /// </summary>
    internal static Color TextOn(Color caption) => 5 * caption.G + 2 * caption.R + caption.B > 8 * 128 ? Color.Black : Color.White;

    /// <summary>A color from the DWM registry format (<c>0xAABBGGRR</c>), opaque.</summary>
    internal static Color FromAbgr(uint abgr) => Color.FromArgb((int)(abgr & 0xFF), (int)((abgr >> 8) & 0xFF), (int)((abgr >> 16) & 0xFF));

    private static int Channel(float value) => Math.Clamp((int)MathF.Round(value * 255), 0, 255);

    // W3C compositing, non-separable blend modes (luminosity): SetLum and ClipColor.
    private static float Luminosity(float r, float g, float b) => 0.3f * r + 0.59f * g + 0.11f * b;

    private static (float R, float G, float B) SetLuminosity(float r, float g, float b, float luminosity)
    {
        float d = luminosity - Luminosity(r, g, b);
        r += d;
        g += d;
        b += d;
        float l = Luminosity(r, g, b);
        float n = Math.Min(r, Math.Min(g, b));
        float x = Math.Max(r, Math.Max(g, b));
        if (n < 0)
        {
            r = l + (r - l) * l / (l - n);
            g = l + (g - l) * l / (l - n);
            b = l + (b - l) * l / (l - n);
        }

        if (x > 1)
        {
            r = l + (r - l) * (1 - l) / (x - l);
            g = l + (g - l) * (1 - l) / (x - l);
            b = l + (b - l) * (1 - l) / (x - l);
        }

        return (r, g, b);
    }
}
