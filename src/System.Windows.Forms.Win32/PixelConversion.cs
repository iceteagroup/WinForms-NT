// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>How the surface pixels are written into the DIB section of a window.</summary>
internal enum PixelMode
{
    /// <summary>BitBlt windows: the color is copied, the alpha byte forced to 255 (GDI ignores it, DWM does not).</summary>
    Opaque,

    /// <summary>UpdateLayeredWindow windows: premultiplied alpha (what ULW_ALPHA with AC_SRC_ALPHA expects).</summary>
    Premultiplied,

    /// <summary>
    ///  Like <see cref="Premultiplied"/>, but fully transparent pixels get an alpha of 1: a layered window lets the mouse
    ///  through pixels of alpha 0, and the transparent pixels of a sizable form (its rounded corners; the invisible
    ///  resize margin is outside the window, under <see cref="Win32ResizeBorder"/>) must still answer WM_NCHITTEST.
    ///  An alpha of 1/255 over black is invisible.
    /// </summary>
    PremultipliedHitTestable,
}

/// <summary>Conversions between the surface (32bpp straight ARGB, BGRA bytes) and the DIB sections of the windows.</summary>
internal static class PixelConversion
{
    /// <summary>Converts one row of <paramref name="width"/> pixels.</summary>
    public static unsafe void ConvertRow(uint* source, uint* destination, int width, PixelMode mode)
    {
        switch (mode)
        {
            case PixelMode.Opaque:
                for (int x = 0; x < width; x++)
                {
                    destination[x] = source[x] | 0xFF000000u;
                }

                break;
            default:
                uint floor = mode == PixelMode.PremultipliedHitTestable ? 0x01000000u : 0u;
                for (int x = 0; x < width; x++)
                {
                    destination[x] = Premultiply(source[x], floor);
                }

                break;
        }
    }

    /// <summary>Premultiplies a straight ARGB pixel; a fully transparent pixel becomes <paramref name="transparent"/>.</summary>
    public static uint Premultiply(uint argb, uint transparent = 0)
    {
        uint a = argb >> 24;
        if (a == 255)
        {
            return argb;
        }

        if (a == 0)
        {
            return transparent;
        }

        uint r = Scale((argb >> 16) & 0xFF, a);
        uint g = Scale((argb >> 8) & 0xFF, a);
        uint b = Scale(argb & 0xFF, a);
        return (a << 24) | (r << 16) | (g << 8) | b;
    }

    /// <summary>The straight ARGB pixel of a premultiplied one (for captures and tests).</summary>
    public static uint Unpremultiply(uint pargb)
    {
        uint a = pargb >> 24;
        if (a is 0 or 255)
        {
            return a == 0 ? 0 : pargb;
        }

        uint r = Math.Min(255, (((pargb >> 16) & 0xFF) * 255 + a / 2) / a);
        uint g = Math.Min(255, (((pargb >> 8) & 0xFF) * 255 + a / 2) / a);
        uint b = Math.Min(255, ((pargb & 0xFF) * 255 + a / 2) / a);
        return (a << 24) | (r << 16) | (g << 8) | b;
    }

    /// <summary>c * a / 255, rounded to the nearest integer (exact for all 8-bit values).</summary>
    private static uint Scale(uint c, uint a)
    {
        uint t = c * a + 128;
        return (t + (t >> 8)) >> 8;
    }

    /// <summary>
    ///  The part of a present that can be copied: <paramref name="dirty"/> clipped to the surface and to the DIB of the
    ///  window (both start at the window origin; they differ while the window and the surface disagree on the size, e.g.
    ///  between a resize and the next paint). The whole surface when <paramref name="full"/>.
    /// </summary>
    public static Rectangle ClipPresent(Rectangle dirty, Size surface, Size dib, bool full) => ClipPresent(dirty, surface, dib, full, Point.Empty);

    /// <summary>
    ///  <see cref="ClipPresent(Rectangle, Size, Size, bool)"/> for a window that shows the surface from
    ///  <paramref name="origin"/> (the invisible margin of the form's chrome is left out of the window): the part of
    ///  <paramref name="dirty"/> that the DIB shows, in surface coordinates (minus <paramref name="origin"/> in the DIB).
    /// </summary>
    public static Rectangle ClipPresent(Rectangle dirty, Size surface, Size dib, bool full, Point origin)
    {
        Rectangle shown = new(origin, dib);
        Rectangle area = full ? shown : dirty;
        area.Intersect(new Rectangle(Point.Empty, surface));
        area.Intersect(shown);
        return area.Width > 0 && area.Height > 0 ? area : Rectangle.Empty;
    }

    /// <summary>
    ///  Whether a present of <paramref name="area"/> can change the window region of a surface of <paramref name="size"/>
    ///  computed from its alpha channel (<see cref="AlphaRegion"/>): only the pixels near the edges (rounded corners,
    ///  margins) are transparent.
    /// </summary>
    public static bool TouchesEdges(Rectangle area, Size size, int band)
        => area.Left < band || area.Top < band || area.Right > size.Width - band || area.Bottom > size.Height - band;

    /// <summary>
    ///  Whether a surface can be presented in a window of <paramref name="window"/> physical pixels. It cannot when it
    ///  was painted at another scale: after a DPI change, until the repaint at the new scale, both sides differ by the
    ///  same ratio, the ratio of the scales (at least 1/8 between the usual scales: 1.75 to 2). Any other difference
    ///  (a resize in progress) is presented as before, clipped.
    /// </summary>
    internal static bool MatchesScale(Size surface, Size window)
    {
        if (window.Width <= 8 || window.Height <= 8 || surface.Width <= 8 || surface.Height <= 8)
        {
            return true;
        }

        double rw = surface.Width / (double)window.Width;
        double rh = surface.Height / (double)window.Height;
        bool uniform = Math.Abs(rw - rh) < 0.03;
        bool scaled = rw < 0.9 || rw > 1.11;
        return !(uniform && scaled);
    }
}
