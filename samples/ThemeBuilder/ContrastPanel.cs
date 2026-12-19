// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace ThemeBuilder;

/// <summary>
///  The contrast of the text colors of the theme on their backgrounds (WCAG 2 contrast ratio): each pair as a sample,
///  its ratio and a rating (AAA from 7, AA from 4.5, AA for large text from 3, else too low; disabled text needs no
///  minimum but 3 is shown as the target). Pairs whose colors the base theme does not have are skipped.
/// </summary>
internal sealed class ContrastPanel : Control
{
    private const int RowHeight = 26;

    private static readonly (string Text, string Back, string Label, double Target)[] s_pairs =
    [
        ("ControlText", "Control", "Text", 4.5),
        ("WindowText", "Window", "Field text", 4.5),
        ("GrayText", "Control", "Disabled text", 3),
        ("HighlightText", "Highlight", "Selected text", 4.5),
        ("Button.Text", "Button.Face", "Button", 4.5),
        ("Button.DefaultText", "Button.DefaultFace", "Default button", 4.5),
        ("MenuText", "Menu", "Menu", 4.5),
        ("InfoText", "Info", "Tooltip", 4.5),
        ("Window.Caption.Text", "Window.Caption.Back", "Title bar", 4.5),
        ("HotTrack", "Window", "Links", 4.5),
    ];

    private readonly ThemeDocument _document;
    private readonly List<(string Label, Color Text, Color Back, double Ratio, double Target)> _rows = [];

    internal ContrastPanel(ThemeDocument document)
    {
        _document = document;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Width = 390;
        Margin = new Padding(0, 0, 0, 4);
        Recompute();
    }

    /// <summary>The pairs below their target.</summary>
    internal int Failing => _rows.Count(r => r.Ratio < r.Target);

    internal void Recompute()
    {
        _rows.Clear();
        foreach ((string text, string back, string label, double target) in s_pairs)
        {
            if (_document.PaletteColor(text) is not { } fore || _document.PaletteColor(back) is not { } background)
            {
                continue;
            }

            // Translucent colors are seen over the surface below them (the form, the field...).
            Color surface = _document.PaletteColor("Control") ?? Color.White;
            background = Over(background, Over(surface, Color.White));
            fore = Over(fore, background);
            _rows.Add((label, fore, background, Ratio(fore, background), target));
        }

        Height = (_rows.Count * RowHeight) + 2;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        using Font bold = new(Font, FontStyle.Bold);
        int y = 0;
        foreach ((string label, Color text, Color back, double ratio, double target) in _rows)
        {
            Rectangle sample = new(0, y + 2, 120, RowHeight - 4);
            using (SolidBrush brush = new(back))
            {
                g.FillRectangle(brush, sample);
            }

            using (Pen border = new(Color.FromArgb(90, 128, 128, 128)))
            {
                g.DrawRectangle(border, sample.X, sample.Y, sample.Width - 1, sample.Height - 1);
            }

            TextRenderer.DrawText(g, label, Font, sample, text, back, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, $"{ratio:0.0} : 1", Font, new Rectangle(130, y, 70, RowHeight), ForeColor, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

            string rating = ratio >= 7 ? "AAA" : ratio >= 4.5 ? "AA" : ratio >= 3 ? (target <= 3 ? "OK" : "AA large") : "Too low";
            Color color = ratio >= target ? Color.FromArgb(22, 128, 61) : ratio >= 3 ? Color.FromArgb(180, 110, 0) : Color.FromArgb(200, 40, 40);

            Rectangle chip = new(212, y + 4, 70, RowHeight - 8);
            using (SolidBrush brush = new(Color.FromArgb(36, color)))
            {
                g.FillRectangle(brush, chip);
            }

            TextRenderer.DrawText(g, rating, bold, chip, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            y += RowHeight;
        }
    }

    /// <summary>The WCAG 2 contrast ratio of two opaque colors.</summary>
    internal static double Ratio(Color a, Color b)
    {
        double la = Luminance(a);
        double lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color c)
    {
        static double Channel(int value)
        {
            double v = value / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(c.R)) + (0.7152 * Channel(c.G)) + (0.0722 * Channel(c.B));
    }

    private static Color Over(Color top, Color below)
    {
        if (top.A == 255)
        {
            return top;
        }

        double a = top.A / 255.0;
        return Color.FromArgb(
            (int)Math.Round((top.R * a) + (below.R * (1 - a))),
            (int)Math.Round((top.G * a) + (below.G * (1 - a))),
            (int)Math.Round((top.B * a) + (below.B * (1 - a))));
    }
}
