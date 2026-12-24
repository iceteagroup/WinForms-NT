// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  Drawing helpers shared by the visual modern controls (chips, avatars, meters, gauges, charts...): rounded shapes,
///  opacity, pixel-sized fonts, image sources and text.
/// </summary>
internal static class VisualPaint
{
    private static readonly Dictionary<(string Family, float Size, FontStyle Style), Font> s_fonts = [];

    // The resized copies of the fonts with a weight, letter spacing or line height, by the font they are made from.
    private static readonly Dictionary<(Font Font, float Size, FontStyle Style), Font> s_settingsFonts = [];
    private static readonly Dictionary<string, FontFamily> s_families = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Image?> s_images = new(StringComparer.Ordinal);
    private static string? s_monoFamily;

    /// <summary>Prepares a graphics object for anti-aliased shapes and text.</summary>
    internal static void Smooth(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
    }

    /// <summary><paramref name="color"/> with its alpha multiplied by <paramref name="opacity"/>.</summary>
    internal static Color Alpha(Color color, double opacity)
        => Color.FromArgb((int)Math.Round(Math.Clamp(opacity, 0, 1) * color.A), color.R, color.G, color.B);

    /// <summary>Mixes <paramref name="color"/> over <paramref name="background"/> (both opaque) with <paramref name="amount"/> of the first.</summary>
    internal static Color Mix(Color color, Color background, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            (int)Math.Round(color.R * amount + background.R * (1 - amount)),
            (int)Math.Round(color.G * amount + background.G * (1 - amount)),
            (int)Math.Round(color.B * amount + background.B * (1 - amount)));
    }

    /// <summary>A rounded rectangle path; the radius is capped to half the shorter side (999 = pill).</summary>
    internal static GraphicsPath RoundRect(RectangleF r, float radius) => RoundRect(r, radius, radius, radius, radius);

    /// <summary>A rounded rectangle path with a radius per corner (top-left, top-right, bottom-right, bottom-left).</summary>
    internal static GraphicsPath RoundRect(RectangleF r, float tl, float tr, float br, float bl)
    {
        GraphicsPath path = new();
        float max = Math.Max(0, Math.Min(r.Width, r.Height) / 2);
        tl = Math.Clamp(tl, 0, max);
        tr = Math.Clamp(tr, 0, max);
        br = Math.Clamp(br, 0, max);
        bl = Math.Clamp(bl, 0, max);
        if (r.Width <= 0 || r.Height <= 0)
        {
            return path;
        }

        if (tl > 0) path.AddArc(r.Left, r.Top, tl * 2, tl * 2, 180, 90); else path.AddLine(r.Left, r.Top, r.Left, r.Top);
        if (tr > 0) path.AddArc(r.Right - tr * 2, r.Top, tr * 2, tr * 2, 270, 90); else path.AddLine(r.Right, r.Top, r.Right, r.Top);
        if (br > 0) path.AddArc(r.Right - br * 2, r.Bottom - br * 2, br * 2, br * 2, 0, 90); else path.AddLine(r.Right, r.Bottom, r.Right, r.Bottom);
        if (bl > 0) path.AddArc(r.Left, r.Bottom - bl * 2, bl * 2, bl * 2, 90, 90); else path.AddLine(r.Left, r.Bottom, r.Left, r.Bottom);
        path.CloseFigure();
        return path;
    }

    internal static void FillRound(Graphics g, Color color, RectangleF r, float radius)
    {
        if (color.A == 0 || r.Width <= 0 || r.Height <= 0)
        {
            return;
        }

        using SolidBrush brush = new(color);
        if (radius <= 0)
        {
            g.FillRectangle(brush, r);
            return;
        }

        using GraphicsPath path = RoundRect(r, radius);
        g.FillPath(brush, path);
    }

    /// <summary>Strokes a rounded rectangle whose outer edge is <paramref name="r"/>.</summary>
    internal static void StrokeRound(Graphics g, Color color, RectangleF r, float radius, float width = 1, DashStyle dash = DashStyle.Solid)
    {
        if (color.A == 0 || width <= 0 || r.Width <= width || r.Height <= width)
        {
            return;
        }

        RectangleF inner = RectangleF.Inflate(r, -width / 2, -width / 2);
        using Pen pen = new(color, width) { DashStyle = dash };
        using GraphicsPath path = RoundRect(inner, Math.Max(0, radius - width / 2));
        g.DrawPath(pen, path);
    }

    internal static void FillEllipse(Graphics g, Color color, RectangleF r)
    {
        if (color.A == 0)
        {
            return;
        }

        using SolidBrush brush = new(color);
        g.FillEllipse(brush, r);
    }

    /// <summary>
    ///  Paints with an overall opacity (the CSS "opacity" of the Wisej mixins, e.g. 0.5 for disabled controls):
    ///  <paramref name="paint"/> draws into an offscreen layer that is composited with the alpha.
    /// </summary>
    internal static void WithOpacity(Graphics g, Size size, double opacity, Action<Graphics> paint)
    {
        if (opacity >= 1 || size.Width <= 0 || size.Height <= 0)
        {
            paint(g);
            return;
        }

        using Bitmap layer = new(size.Width, size.Height, PixelFormat.Format32bppArgb);
        using (Graphics lg = Graphics.FromImage(layer))
        {
            Smooth(lg);
            paint(lg);
        }

        using ImageAttributes attributes = new();
        ColorMatrix matrix = new() { Matrix33 = (float)Math.Clamp(opacity, 0, 1) };
        attributes.SetColorMatrix(matrix);
        g.DrawImage(layer, new Rectangle(Point.Empty, size), 0, 0, size.Width, size.Height, GraphicsUnit.Pixel, attributes);
    }

    /// <summary>The UI font family (Segoe UI or its Selawik substitute) at a pixel size.</summary>
    internal static Font UIFont(float pixels, FontStyle style = FontStyle.Regular)
    {
        FontFamily family = Control.DefaultFont.FontFamily;
        lock (s_fonts)
        {
            s_families.TryAdd(family.Name, family);
        }

        return GetFont(family.Name, pixels, style);
    }

    /// <summary>A monospace font (Consolas when installed) at a pixel size, as used by the mixin captions.</summary>
    internal static Font MonoFont(float pixels, FontStyle style = FontStyle.Regular)
    {
        s_monoFamily ??= FindMonoFamily();
        return GetFont(s_monoFamily, pixels, style);
    }

    private static string FindMonoFamily()
    {
        try
        {
            using InstalledFontCollection installed = new();
            foreach (string name in (ReadOnlySpan<string>)["Consolas", "Cascadia Mono", "DejaVu Sans Mono", "Liberation Mono", "Menlo", "Courier New"])
            {
                if (installed.Families.Any(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)))
                {
                    return name;
                }
            }

            return FontFamily.GenericMonospace.Name;
        }
        catch (Exception)
        {
            return Control.DefaultFont.FontFamily.Name;
        }
    }

    private static Font GetFont(string family, float pixels, FontStyle style)
    {
        pixels = Math.Max(1, (float)Math.Round(pixels * 2) / 2);
        lock (s_fonts)
        {
            if (!s_fonts.TryGetValue((family, pixels, style), out Font? font))
            {
                try
                {
                    // Families of private collections (Selawik) cannot be created by name. The size is given in points:
                    // SDM caches glyphs by family, style and size, and pixel fonts got glyphs of point fonts of the same size.
                    font = s_families.TryGetValue(family, out FontFamily? known)
                        ? new Font(known, pixels * 0.75f, style, GraphicsUnit.Point)
                        : new Font(family, pixels * 0.75f, style, GraphicsUnit.Point);
                }
                catch (ArgumentException)
                {
                    font = new Font(Control.DefaultFont.FontFamily, pixels * 0.75f, style, GraphicsUnit.Point);
                }

                s_fonts[(family, pixels, style)] = font;
            }

            return font;
        }
    }

    /// <summary>A font of the same family as <paramref name="font"/> at a pixel size.</summary>
    internal static Font Resize(Font font, float pixels, FontStyle? style = null)
    {
        lock (s_fonts)
        {
            s_families.TryAdd(font.FontFamily.Name, font.FontFamily);
        }

        Font resized = GetFont(font.FontFamily.Name, pixels, style ?? font.Style);
        if (!NTFonts.HasTextSettings(font))
        {
            return resized;
        }

        lock (s_fonts)
        {
            (Font, float, FontStyle) key = (font, resized.Size, resized.Style);
            if (!s_settingsFonts.TryGetValue(key, out Font? copy))
            {
                copy = ((Font)resized.Clone()).CopyTextSettings(font);
                s_settingsFonts[((Font)font.Clone(), resized.Size, resized.Style)] = copy;
            }

            return copy;
        }
    }

    /// <summary>The pixel height of a font (its size in pixels).</summary>
    internal static float Pixels(Font font) => font.Unit == GraphicsUnit.Pixel ? font.Size : font.SizeInPoints * 96f / 72f;

    internal const TextFormatFlags SingleLine = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;

    /// <summary>Draws one line of text vertically centered in <paramref name="bounds"/>.</summary>
    internal static void Text(Graphics g, string? text, Font font, Rectangle bounds, Color color, HorizontalAlignment align = HorizontalAlignment.Left, bool rtl = false)
    {
        if (string.IsNullOrEmpty(text) || bounds.Width <= 0 || color.A == 0)
        {
            return;
        }

        TextFormatFlags flags = SingleLine | TextFormatFlags.VerticalCenter;
        flags |= align switch
        {
            HorizontalAlignment.Center => TextFormatFlags.HorizontalCenter,
            HorizontalAlignment.Right => TextFormatFlags.Right,
            _ => TextFormatFlags.Left,
        };

        if (rtl)
        {
            flags |= TextFormatFlags.RightToLeft;
        }

        TextRenderer.DrawText(g, text, font, bounds, color, flags);
    }

    /// <summary>Draws text anchored at a baseline-ish point (as SVG text): start, middle or end.</summary>
    internal static void TextAt(Graphics g, string? text, Font font, float x, float y, Color color, StringAlignment anchor = StringAlignment.Near)
    {
        if (string.IsNullOrEmpty(text) || color.A == 0)
        {
            return;
        }

        Size size = Measure(text, font);
        float left = anchor switch
        {
            StringAlignment.Center => x - size.Width / 2f,
            StringAlignment.Far => x - size.Width,
            _ => x,
        };

        // SVG places the baseline at y; approximate the ascent with 0.78 em.
        float top = y - Pixels(font) * 0.95f;
        TextRenderer.DrawText(g, text, font, new Rectangle((int)Math.Round(left), (int)Math.Round(top), size.Width + 2, size.Height), color, SingleLine & ~TextFormatFlags.EndEllipsis);
    }

    internal static Size Measure(string? text, Font font)
        => string.IsNullOrEmpty(text) ? Size.Empty : TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), SingleLine & ~TextFormatFlags.EndEllipsis);

    /// <summary>Measures wrapped text.</summary>
    internal static Size MeasureWrapped(string? text, Font font, int width)
        => string.IsNullOrEmpty(text) ? Size.Empty : TextRenderer.MeasureText(text, font, new Size(Math.Max(1, width), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

    /// <summary>
    ///  Resolves a Wisej-style image source: a file path, a <c>file:</c> URL or a <c>data:image/...;base64,</c> URI.
    ///  Theme image names and remote URLs cannot be resolved and return null (the controls fall back to their default
    ///  art). Images are cached and owned by the cache.
    /// </summary>
    internal static Image? ResolveImage(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return null;
        }

        lock (s_images)
        {
            if (s_images.TryGetValue(source, out Image? cached))
            {
                return cached;
            }

            Image? image = null;
            try
            {
                if (source.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    int comma = source.IndexOf(',');
                    if (comma > 0 && source.AsSpan(0, comma).Contains(";base64", StringComparison.OrdinalIgnoreCase))
                    {
                        image = LoadImage(new MemoryStream(Convert.FromBase64String(source[(comma + 1)..])));
                    }
                }
                else
                {
                    string path = source;
                    if (Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) && uri.IsFile)
                    {
                        path = uri.LocalPath;
                    }

                    if (!source.Contains("://", StringComparison.Ordinal) && File.Exists(path))
                    {
                        image = LoadImage(File.OpenRead(path));
                    }
                    else if (uri is { IsFile: true } && File.Exists(path))
                    {
                        image = LoadImage(File.OpenRead(path));
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or FormatException or ArgumentException or UnauthorizedAccessException or NotSupportedException)
            {
                image = null;
            }

            s_images[source] = image;
            return image;
        }
    }

    private static Image LoadImage(Stream stream)
    {
        using (stream)
        {
            using Image loaded = Image.FromStream(stream);
            return new Bitmap(loaded);
        }
    }

    /// <summary>Draws an image scaled to fit (or to cover) a rectangle, clipped by an optional path.</summary>
    internal static void DrawImage(Graphics g, Image image, RectangleF bounds, bool cover = false)
    {
        if (image.Width <= 0 || image.Height <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        float scale = cover
            ? Math.Max(bounds.Width / image.Width, bounds.Height / image.Height)
            : Math.Min(bounds.Width / image.Width, bounds.Height / image.Height);
        float w = image.Width * scale, h = image.Height * scale;
        InterpolationMode old = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(image, bounds.X + (bounds.Width - w) / 2, bounds.Y + (bounds.Height - h) / 2, w, h);
        g.InterpolationMode = old;
    }

    /// <summary>The theme's focus ring color for the modern controls (the mixins use #b5c5ff around a #4f46e5 accent).</summary>
    internal static Color FocusRing => ModernTheme.Get("Modern.FocusRing", "#B5C5FF", "#5B63D9");

    /// <summary>Whether a control should show its keyboard focus cue.</summary>
    internal static bool ShowFocus(Control control) => control.Focused && control.ShowFocusCues;
}
