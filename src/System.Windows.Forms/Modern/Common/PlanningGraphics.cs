// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  Drawing helpers shared by the Planning controls (KanbanBoard, GanttView, SchedulerView, OrgChart, MapView):
///  anti-aliased rounded shapes, color blending, text and initials.
/// </summary>
internal static class PlanningGraphics
{
    /// <summary>A rounded rectangle path (radius clamped to half the smaller side).</summary>
    internal static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        GraphicsPath path = new();
        radius = Math.Min(radius, Math.Min(r.Width, r.Height) / 2);
        if (radius <= 0.5f)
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

    /// <summary>Fills a rounded rectangle (anti-aliased).</summary>
    internal static void FillRound(Graphics g, Color color, RectangleF r, float radius)
    {
        if (color.A == 0 || r.Width <= 0 || r.Height <= 0)
        {
            return;
        }

        using SolidBrush brush = new(color);
        using GraphicsPath path = RoundRect(r, radius);
        g.FillPath(brush, path);
    }

    /// <summary>Strokes a rounded rectangle inside <paramref name="r"/> (the pen is centered half a pixel in).</summary>
    internal static void DrawRound(Graphics g, Color color, float width, RectangleF r, float radius, DashStyle dash = DashStyle.Solid)
    {
        if (color.A == 0 || r.Width <= 0 || r.Height <= 0)
        {
            return;
        }

        using Pen pen = new(color, width) { DashStyle = dash };
        RectangleF inner = RectangleF.Inflate(r, -width / 2, -width / 2);
        using GraphicsPath path = RoundRect(inner, Math.Max(0, radius - width / 2));
        g.DrawPath(pen, path);
    }

    /// <summary>Fills an ellipse (anti-aliased).</summary>
    internal static void FillCircle(Graphics g, Color color, PointF center, float radius)
    {
        using SolidBrush brush = new(color);
        g.FillEllipse(brush, center.X - radius, center.Y - radius, radius * 2, radius * 2);
    }

    /// <summary>Draws a line.</summary>
    internal static void Line(Graphics g, Color color, float width, float x1, float y1, float x2, float y2)
    {
        using Pen pen = new(color, width);
        g.DrawLine(pen, x1, y1, x2, y2);
    }

    /// <summary><paramref name="color"/> with <paramref name="alpha"/> (0..1) opacity.</summary>
    internal static Color WithAlpha(Color color, float alpha)
        => Color.FromArgb((int)Math.Round(Math.Clamp(alpha, 0, 1) * color.A), color.R, color.G, color.B);

    /// <summary>The opaque mix of <paramref name="color"/> over <paramref name="background"/> at <paramref name="amount"/>.</summary>
    internal static Color Blend(Color color, Color background, float amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            (int)Math.Round(background.R + (color.R - background.R) * amount),
            (int)Math.Round(background.G + (color.G - background.G) * amount),
            (int)Math.Round(background.B + (color.B - background.B) * amount));
    }

    /// <summary>Text drawn in a single line, vertically centered, ending with an ellipsis when it does not fit.</summary>
    internal const TextFormatFlags SingleLine = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    /// <summary>Draws text (no-op for empty text or empty bounds).</summary>
    internal static void Text(Graphics g, string? text, Font font, Rectangle bounds, Color color, TextFormatFlags flags = SingleLine)
    {
        if (string.IsNullOrEmpty(text) || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        TextRenderer.DrawText(g, text, font, bounds, color, flags);
    }

    /// <summary>The size of single line text.</summary>
    internal static Size Measure(string? text, Font font)
        => string.IsNullOrEmpty(text) ? Size.Empty : TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

    /// <summary>Up to two initials (first and last word) of a display name, upper case.</summary>
    internal static string Initials(string? name)
    {
        string[] words = (name ?? "").Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return "";
        }

        string first = FirstElement(words[0]);
        string last = words.Length > 1 ? FirstElement(words[^1]) : "";
        return (first + last).ToUpper(Globalization.CultureInfo.CurrentCulture);

        static string FirstElement(string word) => Globalization.StringInfo.GetNextTextElement(word, 0);
    }

    /// <summary>A small font derived from <paramref name="font"/> (the mixins' 11px detail font).</summary>
    internal static Font Small(Font font, float size = 8.25f) => new(font.FontFamily, size, font.Style & ~FontStyle.Bold, GraphicsUnit.Point);

    /// <summary>The mixins' monospace detail font (Consolas, or the platform monospace family).</summary>
    internal static Font Mono(float size = 8.25f)
    {
        Font font = new("Consolas", size, FontStyle.Regular, GraphicsUnit.Point);
        if (string.Equals(font.Name, "Consolas", StringComparison.OrdinalIgnoreCase))
        {
            return font;
        }

        font.Dispose();
        return new Font(FontFamily.GenericMonospace, size, FontStyle.Regular, GraphicsUnit.Point);
    }

    /// <summary>Prepares <paramref name="g"/> for anti-aliased shapes.</summary>
    internal static void Smooth(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
    }

    /// <summary>A soft drop shadow under a rounded rectangle (a few translucent layers).</summary>
    internal static void Shadow(Graphics g, RectangleF r, float radius, Color color, int size = 6)
    {
        for (int i = size; i >= 1; i--)
        {
            RectangleF layer = RectangleF.Inflate(r, i, i);
            layer.Offset(0, size / 2f);
            FillRound(g, WithAlpha(color, 0.022f), layer, radius + i);
        }
    }
}
