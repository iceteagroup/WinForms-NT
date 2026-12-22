// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  Drawing helpers of the workflow controls (Stepper, Timeline, ApprovalTrail, ActionCard, CommandPalette, DropZone,
///  QueryBuilder, DiffViewer): rounded shapes, vector glyphs (the web widgets use ✓ × → ↶ characters that the UI font
///  may not have), text and fonts in CSS pixels, icon images.
/// </summary>
internal static class WorkflowDraw
{
    internal const TextFormatFlags SingleLine = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
        | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;

    internal const TextFormatFlags Wrap = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak
        | TextFormatFlags.TextBoxControl;

    private static readonly ConcurrentDictionary<(float Size, FontStyle Style, bool Mono), Font> s_fonts = new();
    private static readonly ConcurrentDictionary<string, Image?> s_images = new(StringComparer.Ordinal);

    // ---------------------------------------------------------------------------------------------------------
    // Colors
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>A palette color of the current theme (see <see cref="ModernTheme.Get(string, string, string)"/>).</summary>
    internal static Color C(string name, string light, string dark) => ModernTheme.Get(name, light, dark);

    /// <summary>A palette color whose dark default is a theme color (surfaces follow the theme's window color).</summary>
    internal static Color C(string name, string light, Color dark) => ModernTheme.Get(name, ModernTheme.Parse(light), dark);

    /// <summary>A surface color (cards, panels): white in light themes, the theme's window color lifted in dark ones.</summary>
    internal static Color Surface(string name, string light = "#FFFFFF")
        => C(name, light, Mix(ModernTheme.System(KnownColor.Window), Color.White, 0.06f));

    /// <summary>Linear interpolation between two colors (0 = <paramref name="a"/>, 1 = <paramref name="b"/>).</summary>
    internal static Color Mix(Color a, Color b, float amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            (int)Math.Round(a.A + (b.A - a.A) * amount),
            (int)Math.Round(a.R + (b.R - a.R) * amount),
            (int)Math.Round(a.G + (b.G - a.G) * amount),
            (int)Math.Round(a.B + (b.B - a.B) * amount));
    }

    /// <summary>The color with the given opacity (0-1) applied.</summary>
    internal static Color Alpha(Color color, float opacity) => Color.FromArgb((int)Math.Round(color.A * Math.Clamp(opacity, 0, 1)), color);

    /// <summary>Half opacity for disabled controls (the mixins' "disabled: opacity 0.5").</summary>
    internal static Color Fade(Color color, bool enabled) => enabled ? color : Alpha(color, 0.5f);

    // ---------------------------------------------------------------------------------------------------------
    // Fonts
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The UI font at a size in CSS pixels (the theme mixins give font sizes in pixels).</summary>
    internal static Font Font(float pixels, FontStyle style = FontStyle.Regular)
        => s_fonts.GetOrAdd((pixels, style, false), static key => new Font(ModernTheme.DefaultFont.FontFamily, key.Size, key.Style, GraphicsUnit.Pixel));

    /// <summary>A monospace font at a size in CSS pixels (the mixins use Consolas for meta texts).</summary>
    internal static Font Mono(float pixels, FontStyle style = FontStyle.Regular)
        => s_fonts.GetOrAdd((pixels, style, true), static key =>
        {
            try
            {
                return new Font(FontFamily.GenericMonospace, key.Size, key.Style, GraphicsUnit.Pixel);
            }
            catch (ArgumentException)
            {
                return new Font(ModernTheme.DefaultFont.FontFamily, key.Size, key.Style, GraphicsUnit.Pixel);
            }
        });

    // ---------------------------------------------------------------------------------------------------------
    // Text
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The size of a single line of text (no padding).</summary>
    internal static Size Measure(string? text, Font font)
        => string.IsNullOrEmpty(text) ? new Size(0, font.Height) : TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

    /// <summary>The size of wrapped text in <paramref name="width"/> pixels (no padding).</summary>
    internal static Size Measure(string? text, Font font, int width)
    {
        if (string.IsNullOrEmpty(text))
        {
            return new Size(0, font.Height);
        }

        Size size = TextRenderer.MeasureText(text, font, new Size(Math.Max(1, width), int.MaxValue), Wrap);
        return new Size(Math.Min(size.Width, Math.Max(1, width)), Math.Max(size.Height, font.Height));
    }

    internal static void Text(Graphics g, string? text, Font font, Rectangle bounds, Color color, TextFormatFlags flags = SingleLine)
    {
        if (!string.IsNullOrEmpty(text) && bounds.Width > 0 && bounds.Height > 0)
        {
            TextRenderer.DrawText(g, text, font, bounds, color, flags);
        }
    }

    /// <summary>The initials of a name: the first letters of the first and last words, upper case.</summary>
    internal static string Initials(string? text)
    {
        string[] words = (text ?? "").Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return "?";
        }

        string first = char.ConvertFromUtf32(char.ConvertToUtf32(words[0], 0));
        string last = words.Length > 1 ? char.ConvertFromUtf32(char.ConvertToUtf32(words[^1], 0)) : "";
        return (first + last).ToUpperInvariant();
    }

    /// <summary>The avatar color index (0-5) of a name: the FNV-1a hash of wisej.web.Avatar.colorIndex.</summary>
    internal static int ColorIndex(string? text)
    {
        uint hash = 2166136261;
        string value = (text ?? "").Trim().Normalize(System.Text.NormalizationForm.FormC).ToUpperInvariant();
        for (int i = 0; i < value.Length; i++)
        {
            int codePoint = char.ConvertToUtf32(value, i);
            if (char.IsHighSurrogate(value[i]))
            {
                i++;
            }

            hash = unchecked((hash ^ (uint)codePoint) * 16777619);
        }

        return (int)(hash % 6);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Shapes
    // ---------------------------------------------------------------------------------------------------------

    internal static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        GraphicsPath path = new();
        radius = Math.Min(radius, Math.Min(r.Width, r.Height) / 2);
        if (radius <= 0.01f)
        {
            path.AddRectangle(r);
            return path;
        }

        float d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    internal static void Fill(Graphics g, Color color, RectangleF r, float radius)
    {
        if (color.A == 0 || r.Width <= 0 || r.Height <= 0)
        {
            return;
        }

        using SolidBrush brush = new(color);
        using GraphicsPath path = RoundRect(r, radius);
        g.FillPath(brush, path);
    }

    /// <summary>
    ///  A border of whole pixels inside <paramref name="r"/>: the area between two rounded rectangles. (A pen of one pixel
    ///  is between two pixels with <see cref="PixelOffsetMode.Half"/>, as in GDI+.)
    /// </summary>
    internal static void Border(Graphics g, Color color, RectangleF r, float radius, float width = 1)
    {
        if (color.A == 0 || r.Width <= width * 2 || r.Height <= width * 2)
        {
            return;
        }

        using SolidBrush brush = new(color);
        using GraphicsPath path = RoundRect(r, radius);
        using GraphicsPath inner = RoundRect(RectangleF.Inflate(r, -width, -width), Math.Max(0, radius - width));
        path.FillMode = FillMode.Alternate;
        path.AddPath(inner, connect: false);
        g.FillPath(brush, path);
    }

    /// <summary>Strokes a rounded rectangle inside <paramref name="r"/> (CSS border-box semantics).</summary>
    internal static void Stroke(Graphics g, Color color, RectangleF r, float radius, float width = 1, bool dashed = false)
    {
        if (color.A == 0 || width <= 0 || r.Width <= 0 || r.Height <= 0)
        {
            return;
        }

        RectangleF inner = RectangleF.Inflate(r, -width / 2, -width / 2);
        using Pen pen = new(color, width);
        if (dashed)
        {
            pen.DashPattern = [4, 3];
        }

        using GraphicsPath path = RoundRect(inner, Math.Max(0, radius - width / 2));
        g.DrawPath(pen, path);
    }

    internal static void Circle(Graphics g, Color color, RectangleF r)
    {
        if (color.A == 0)
        {
            return;
        }

        using SolidBrush brush = new(color);
        g.FillEllipse(brush, r);
    }

    internal static void Ring(Graphics g, Color color, RectangleF r, float width)
    {
        if (color.A == 0)
        {
            return;
        }

        using Pen pen = new(color, width);
        g.DrawEllipse(pen, RectangleF.Inflate(r, -width / 2, -width / 2));
    }

    /// <summary>The keyboard focus ring: a 2 pixel halo outside the shape (the mixins' focus "shadowSpreadRadius: 2").</summary>
    internal static void FocusRing(Graphics g, Color color, RectangleF r, float radius)
        => Stroke(g, color, RectangleF.Inflate(r, 2, 2), radius + 2, 2);

    internal static Pen GlyphPen(Color color, float width)
        => new(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

    /// <summary>✓ centered in <paramref name="r"/>.</summary>
    internal static void Check(Graphics g, Color color, RectangleF r, float width = 2)
    {
        using Pen pen = GlyphPen(color, width);
        float s = Math.Min(r.Width, r.Height);
        float x = r.X + (r.Width - s) / 2, y = r.Y + (r.Height - s) / 2;
        g.DrawLines(pen, [new PointF(x + s * 0.2f, y + s * 0.52f), new PointF(x + s * 0.42f, y + s * 0.74f), new PointF(x + s * 0.8f, y + s * 0.3f)]);
    }

    /// <summary>× centered in <paramref name="r"/>.</summary>
    internal static void Cross(Graphics g, Color color, RectangleF r, float width = 1.6f)
    {
        using Pen pen = GlyphPen(color, width);
        float s = Math.Min(r.Width, r.Height) * 0.5f;
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        g.DrawLine(pen, cx - s / 2, cy - s / 2, cx + s / 2, cy + s / 2);
        g.DrawLine(pen, cx + s / 2, cy - s / 2, cx - s / 2, cy + s / 2);
    }

    /// <summary>− (a horizontal bar) centered in <paramref name="r"/>.</summary>
    internal static void Dash(Graphics g, Color color, RectangleF r, float width = 2)
    {
        using Pen pen = GlyphPen(color, width);
        float s = Math.Min(r.Width, r.Height) * 0.5f;
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        g.DrawLine(pen, cx - s / 2, cy, cx + s / 2, cy);
    }

    /// <summary>! centered in <paramref name="r"/>.</summary>
    internal static void Exclamation(Graphics g, Color color, RectangleF r, float width = 2)
    {
        using Pen pen = GlyphPen(color, width);
        float s = Math.Min(r.Width, r.Height);
        float cx = r.X + r.Width / 2, top = r.Y + (r.Height - s) / 2;
        g.DrawLine(pen, cx, top + s * 0.22f, cx, top + s * 0.56f);
        Circle(g, color, new RectangleF(cx - width * 0.65f, top + s * 0.72f, width * 1.3f, width * 1.3f));
    }

    /// <summary>→ centered in <paramref name="r"/>.</summary>
    internal static void ArrowRight(Graphics g, Color color, RectangleF r, float width = 1.5f)
    {
        using Pen pen = GlyphPen(color, width);
        float s = Math.Min(Math.Min(r.Width, r.Height), 14);
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        g.DrawLine(pen, cx - s / 2, cy, cx + s / 2, cy);
        g.DrawLines(pen, [new PointF(cx + s / 2 - s * 0.32f, cy - s * 0.32f), new PointF(cx + s / 2, cy), new PointF(cx + s / 2 - s * 0.32f, cy + s * 0.32f)]);
    }

    /// <summary>↶ (undo) centered in <paramref name="r"/>.</summary>
    internal static void Revert(Graphics g, Color color, RectangleF r, float width = 1.5f)
    {
        using Pen pen = GlyphPen(color, width);
        float s = Math.Min(Math.Min(r.Width, r.Height), 14);
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        RectangleF arc = new(cx - s * 0.4f, cy - s * 0.3f, s * 0.8f, s * 0.7f);
        g.DrawArc(pen, arc, 180, 240);
        PointF tip = new(arc.X, arc.Y + arc.Height / 2);
        g.DrawLines(pen, [new PointF(tip.X - s * 0.18f, tip.Y - s * 0.26f), tip, new PointF(tip.X + s * 0.24f, tip.Y - s * 0.16f)]);
    }

    /// <summary>A magnifier (the palette's search mark).</summary>
    internal static void Search(Graphics g, Color color, RectangleF r, float width = 2)
    {
        using Pen pen = GlyphPen(color, width);
        float s = Math.Min(r.Width, r.Height);
        float x = r.X + (r.Width - s) / 2, y = r.Y + (r.Height - s) / 2;
        g.DrawEllipse(pen, x + s * 0.1f, y + s * 0.1f, s * 0.58f, s * 0.58f);
        g.DrawLine(pen, x + s * 0.6f, y + s * 0.6f, x + s * 0.88f, y + s * 0.88f);
    }

    /// <summary>An upload glyph: an arrow up over a tray.</summary>
    internal static void Upload(Graphics g, Color color, RectangleF r, float width = 2)
    {
        using Pen pen = GlyphPen(color, width);
        float s = Math.Min(r.Width, r.Height);
        float x = r.X + (r.Width - s) / 2, y = r.Y + (r.Height - s) / 2;
        float cx = x + s / 2;
        g.DrawLine(pen, cx, y + s * 0.12f, cx, y + s * 0.62f);
        g.DrawLines(pen, [new PointF(cx - s * 0.22f, y + s * 0.32f), new PointF(cx, y + s * 0.1f), new PointF(cx + s * 0.22f, y + s * 0.32f)]);
        g.DrawLines(pen, [new PointF(x + s * 0.12f, y + s * 0.6f), new PointF(x + s * 0.12f, y + s * 0.86f), new PointF(x + s * 0.88f, y + s * 0.86f), new PointF(x + s * 0.88f, y + s * 0.6f)]);
    }

    /// <summary>A small down chevron (dropdowns).</summary>
    internal static void Chevron(Graphics g, Color color, RectangleF r, float width = 1.5f)
    {
        using Pen pen = GlyphPen(color, width);
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        g.DrawLines(pen, [new PointF(cx - 4, cy - 2), new PointF(cx, cy + 2), new PointF(cx + 4, cy - 2)]);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Images
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The image of an icon string: a file path (absolute or relative to the application directory) or a
    ///  <c>data:image/...;base64,</c> URL. Wisej theme icon names ("icon-ok") and web URLs have no image here:
    ///  <see langword="null"/> is returned and the controls draw their text marker instead.
    /// </summary>
    internal static Image? Icon(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return null;
        }

        return s_images.GetOrAdd(source, static source =>
        {
            try
            {
                if (source.StartsWith("data:image", StringComparison.OrdinalIgnoreCase))
                {
                    int comma = source.IndexOf(',');
                    if (comma < 0 || !source.AsSpan(0, comma).Contains(";base64", StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }

                    byte[] data = Convert.FromBase64String(source[(comma + 1)..]);
                    using MemoryStream stream = new(data);
                    using Image image = Image.FromStream(stream);
                    return new Bitmap(image);
                }

                if (source.Contains("://", StringComparison.Ordinal))
                {
                    return null;
                }

                string path = Path.IsPathRooted(source) ? source : Path.Combine(AppContext.BaseDirectory, source);
                if (!File.Exists(path))
                {
                    return null;
                }

                using Image file = Image.FromFile(path);
                return new Bitmap(file);
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException or IOException or UnauthorizedAccessException or OutOfMemoryException or NotSupportedException)
            {
                return null;
            }
        });
    }

    internal static void DrawImage(Graphics g, Image image, RectangleF r)
    {
        InterpolationMode old = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(image, r);
        g.InterpolationMode = old;
    }

    /// <summary>Prepares a graphics for the workflow controls: anti-aliased shapes.</summary>
    internal static void Prepare(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
    }
}
