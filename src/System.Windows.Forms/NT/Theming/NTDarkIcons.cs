// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace System.Windows.Forms;

/// <summary>
///  NT: the icons of tool strips, menus, trees, list views and tabs on the dark backgrounds of a dark theme.
/// </summary>
/// <remarks>
///  <para>
///   Most such icons are line art made for light backgrounds: black or dark gray strokes (about #212121) on
///   transparent pixels, which vanish on the #202020 of windows11-dark. Microsoft's dark mode
///   (<see cref="Application.SetColorMode"/>) draws them unchanged: it only inverts the glyphs of check marks.
///  </para>
///  <para>
///   In a dark theme, on a dark background, such an icon is drawn with the lightness of its gray and very dark pixels
///   inverted, their hue and saturation kept: black strokes become white, a light gray fill a dark gray one. Colored
///   parts (a yellow folder, a blue pen, a logo) stay as they are. Only icons are changed: images of at most
///   <see cref="MaxSize"/> pixels that have transparent pixels (pictures are opaque) and dark gray "ink" to make visible
///   (an icon made for dark backgrounds, light on transparent, has none). The theme metric <c>Icon.DarkAdapt</c> set
///   to 0 turns it off (docs/THEMES.md, "Icons on dark themes").
///  </para>
///  <para>
///   The adapted copies are cached by the content of the image (a tool strip item may hand out a new copy of an image
///   list image for each paint): they belong to the cache and are never disposed by the callers.
///  </para>
/// </remarks>
internal static class NTDarkIcons
{
    /// <summary>The largest icon adapted, in pixels: larger images are pictures.</summary>
    internal const int MaxSize = 48;

    /// <summary>The saturation (0 to 1) under which a pixel is gray: its lightness is inverted.</summary>
    private const float GraySaturation = 0.3f;

    /// <summary>The lightness (0 to 1) under which a colored pixel is too dark to see: its lightness is inverted too.</summary>
    private const float DarkLightness = 0.25f;

    /// <summary>The lightness (0 to 1) under which a gray pixel is "ink" that would vanish on a dark background.</summary>
    private const float InkLightness = 0.4f;

    private const int CacheSize = 512;

    private static readonly Dictionary<(int Width, int Height, ulong Hash), Bitmap?> s_cache = [];

    /// <summary>
    ///  Whether icons drawn on <paramref name="background"/> are adapted: a dark theme (or dark mode), a dark background
    ///  and the metric <c>Icon.DarkAdapt</c> on.
    /// </summary>
    internal static bool AppliesTo(Color background)
    {
        if (!(NTTheme.IsDark || Application.IsDarkModeEnabled) || NTTheme.GetMetric("Icon.DarkAdapt", 1) == 0)
        {
            return false;
        }

        Color resolved = background.A == 0 ? NTTheme.Get(KnownColor.Control) : NTTheme.Resolve(background);
        return ControlPaint.IsDark(resolved);
    }

    /// <summary>
    ///  The image to draw for <paramref name="image"/> on <paramref name="background"/>: its adapted copy when the icon
    ///  is drawn on a dark background of a dark theme and needs it, otherwise <paramref name="image"/> itself (also a
    ///  stock symbol: <see cref="NTStockGlyphs"/> draws it in the text color).
    /// </summary>
    internal static Image? For(Image? image, Color background)
        => image is not null && NTStockGlyphs.Find(image) == NTStockGlyph.None && AppliesTo(background) ? Adapt(image) : image;

    /// <summary>
    ///  The adapted copy of <paramref name="image"/> (cached, not to be disposed), or <paramref name="image"/> itself
    ///  when it is not an icon of dark line art.
    /// </summary>
    internal static Image Adapt(Image image)
    {
        if (image is not Bitmap bitmap || bitmap.Width is 0 or > MaxSize || bitmap.Height is 0 or > MaxSize
            || ImageAnimator.CanAnimate(bitmap))
        {
            return image;
        }

        int width = bitmap.Width;
        int height = bitmap.Height;
        int[] pixels = new int[width * height];
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(data.Scan0 + (y * data.Stride), pixels, y * width, width);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        (int, int, ulong) key = (width, height, Hash(pixels));
        lock (s_cache)
        {
            if (s_cache.TryGetValue(key, out Bitmap? cached))
            {
                return cached ?? image;
            }
        }

        Bitmap? adapted = Create(pixels, width, height);
        lock (s_cache)
        {
            if (s_cache.Count >= CacheSize)
            {
                // Dropped, not disposed: a copy handed out may still be drawn.
                s_cache.Clear();
            }

            s_cache[key] = adapted;
        }

        return adapted ?? image;
    }

    /// <summary>The adapted copy of the pixels, or null when the image is not an icon of dark line art.</summary>
    private static Bitmap? Create(int[] pixels, int width, int height)
    {
        int transparent = 0;
        int visible = 0;
        int ink = 0;
        foreach (int pixel in pixels)
        {
            int alpha = (pixel >> 24) & 0xFF;
            if (alpha < 255)
            {
                transparent++;
            }

            if (alpha < 128)
            {
                continue;
            }

            visible++;
            Classify(pixel, out float lightness, out float saturation);
            if (saturation < GraySaturation && lightness < InkLightness)
            {
                ink++;
            }
        }

        // An opaque image is a picture; without dark gray ink the icon is colored, or made for dark backgrounds.
        if (transparent == 0 || visible == 0 || ink < Math.Max(3, visible / 20))
        {
            return null;
        }

        int[] result = new int[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            int pixel = pixels[i];
            if (((pixel >> 24) & 0xFF) == 0)
            {
                result[i] = pixel;
                continue;
            }

            Classify(pixel, out float lightness, out float saturation);
            result[i] = saturation < GraySaturation || lightness < DarkLightness ? InvertLightness(pixel) : pixel;
        }

        Bitmap adapted = new(width, height, PixelFormat.Format32bppArgb);
        BitmapData data = adapted.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(result, y * width, data.Scan0 + (y * data.Stride), width);
            }
        }
        finally
        {
            adapted.UnlockBits(data);
        }

        return adapted;
    }

    /// <summary>The HSL lightness and saturation (0 to 1) of an ARGB pixel.</summary>
    private static void Classify(int pixel, out float lightness, out float saturation)
    {
        int r = (pixel >> 16) & 0xFF;
        int g = (pixel >> 8) & 0xFF;
        int b = pixel & 0xFF;
        int max = Math.Max(r, Math.Max(g, b));
        int min = Math.Min(r, Math.Min(g, b));
        int sum = max + min;
        lightness = sum / 510f;
        int chroma = max - min;
        saturation = chroma == 0 ? 0 : chroma / (float)(sum <= 255 ? sum : 510 - sum);
    }

    /// <summary>
    ///  The pixel with its HSL lightness L replaced by 1 - L, its hue, saturation and alpha kept: the chroma does not
    ///  change, so every channel moves by the same amount, 255 - (max + min). Gray v becomes 255 - v.
    /// </summary>
    internal static int InvertLightness(int pixel)
    {
        int r = (pixel >> 16) & 0xFF;
        int g = (pixel >> 8) & 0xFF;
        int b = pixel & 0xFF;
        int shift = 255 - Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
        return (pixel & unchecked((int)0xFF000000))
            | (Math.Clamp(r + shift, 0, 255) << 16)
            | (Math.Clamp(g + shift, 0, 255) << 8)
            | Math.Clamp(b + shift, 0, 255);
    }

    /// <summary>FNV-1a of the pixels.</summary>
    private static ulong Hash(int[] pixels)
    {
        ulong hash = 14695981039346656037;
        foreach (int pixel in pixels)
        {
            hash = (hash ^ (uint)pixel) * 1099511628211;
        }

        return hash;
    }
}
