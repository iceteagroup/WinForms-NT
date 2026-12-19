// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>
///  The 1 pixel borders of the controls at fractional device scales (125, 150, 175 %): on every side the border is
///  the same number of whole device pixels (<see cref="NTPixelGrid.ControlStrokePixels"/>: 1 up to 199 %, then 2), of one
///  color, with nothing blended outside it, and the four corners are mirror images of each other. Controls at
///  integer logical positions land on fractional device positions (13 * 1.25 = 16.25): borders and fills drawn there
///  without snapping covered one pixel on a side and two on the other, half blended (a Windows 11 screenshot at 125 %
///  showed buttons with a dark 1 pixel right edge and a light 2 pixel left edge).
/// </summary>
public class BorderCrispnessTests : HeadlessTest
{
    public static TheoryData<float, string> Cases => new()
    {
        { 1f, "windows11-light" },
        { 1.25f, "windows11-light" },
        { 1.5f, "windows11-light" },
        { 1.75f, "windows11-light" },
        { 2f, "windows11-light" },
        { 1.25f, "windows11-dark" },
        { 1.5f, "windows11-dark" },
    };

    private static Form Show(float scale, string theme, Control control)
    {
        Application.SetTheme(theme);
        Platform.WindowScale = scale;
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(20, 20),
            ClientSize = new Size(220, 120),
        };
        // The focus elsewhere: the focused and default looks have their own (accent, double) borders.
        TextBox focus = new() { Bounds = new Rectangle(180, 100, 30, 15), BorderStyle = BorderStyle.None };
        form.Controls.Add(control);
        form.Controls.Add(focus);
        form.Show();
        focus.Focus();
        DoEvents();
        return form;
    }

    private static readonly string[] s_controls = ["Button", "TextBox", "ComboBox", "ComboBoxList", "NumericUpDown", "ListBox", "GroupBox", "Panel"];

    private static Control Create(string kind) => kind switch
    {
        "Button" => new Button { Text = string.Empty },
        "TextBox" => new TextBox(),
        "ComboBox" => new ComboBox(),
        "ComboBoxList" => new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList },
        "NumericUpDown" => new NumericUpDown { TextAlign = HorizontalAlignment.Right, Value = 1 },
        "ListBox" => new ListBox { IntegralHeight = false },
        "GroupBox" => new GroupBox { Text = string.Empty },
        "Panel" => new Panel { BorderStyle = BorderStyle.FixedSingle },
        _ => throw new ArgumentException(kind),
    };

    /// <summary>The run of identical pixels starting at the first pixel that differs from the outside.</summary>
    private static (int Start, int Length, Color Color, Color Outside, Color Inside) Edge(Bitmap s, int x, int y, int dx, int dy, int max)
    {
        Color outside = s.GetPixel(x, y);
        int i = 0;
        while (i < max && s.GetPixel(x + dx * i, y + dy * i).ToArgb() == outside.ToArgb())
        {
            i++;
        }

        Color border = s.GetPixel(x + dx * i, y + dy * i);
        int start = i;
        while (i < max && s.GetPixel(x + dx * i, y + dy * i).ToArgb() == border.ToArgb())
        {
            i++;
        }

        return (start, i - start, border, outside, s.GetPixel(x + dx * i, y + dy * i));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Borders_AreWholeDevicePixels_OnEverySide(float scale, string theme)
    {
        List<string> failures = [];
        foreach (string kind in s_controls)
        {
            // Odd logical positions and sizes: fractional device edges at 125 and 175 %.
            foreach (Rectangle bounds in new[] { new Rectangle(13, 17, 101, 27), new Rectangle(26, 31, 98, 26) })
            {
                Control control = Create(kind);
                control.Bounds = bounds;
                if (kind == "ListBox" || kind == "GroupBox" || kind == "Panel")
                {
                    control.Height = 61;
                }

                using Form form = Show(scale, theme, control);
                Bitmap s = Snapshot(form, $"Borders_{kind}_{theme}_{scale}_{bounds.X}");
                Rectangle b = control.Bounds;
                int left = (int)(b.Left * scale) - 3, right = (int)Math.Ceiling(b.Right * scale) + 2;
                int top = (int)(b.Top * scale) - 3, bottom = (int)Math.Ceiling(b.Bottom * scale) + 2;
                int midY = (int)((b.Top + b.Height * 0.6f) * scale);

                // Columns away from the text, the drop-down button and the spin buttons.
                int colX = (int)((b.Left + 6) * scale);
                int max = (int)(8 * scale);
                var l = Edge(s, left, midY, 1, 0, max);
                var r = Edge(s, right, midY, -1, 0, max);
                var t = Edge(s, colX, top, 0, 1, max);
                var bo = Edge(s, colX, bottom, 0, -1, max);
                string what = $"{kind} at {b} ({theme}, {scale}): left {l.Length}px {l.Color} (outside {l.Outside}), right {r.Length}px {r.Color}, top {t.Length}px {t.Color}, bottom {bo.Length}px {bo.Color}";
                int stroke = Math.Max(1, (int)Math.Floor(scale + 0.001f));
                var sides = kind == "GroupBox" ? new[] { l, r, bo } : new[] { l, r, t, bo };
                if (sides.Any(e => e.Length != stroke) || sides.Any(e => e.Color.ToArgb() != l.Color.ToArgb()))
                {
                    failures.Add(what);
                    continue;
                }

                // No stray line between the border and the inside (a column of another color next to the border).
                int ix = left + l.Start + l.Length;
                if (s.GetPixel(ix, midY).ToArgb() != s.GetPixel(ix + 1, midY).ToArgb() || s.GetPixel(ix, midY).ToArgb() != s.GetPixel(ix + 2, midY).ToArgb())
                {
                    failures.Add($"{what}: a line inside the left border: {s.GetPixel(ix, midY)} {s.GetPixel(ix + 1, midY)} {s.GetPixel(ix + 2, midY)}");
                }

                if (kind == "GroupBox")
                {
                    continue;
                }

                // The corners are mirror images (the same pixels after flipping): 3 pixels around each.
                int x0 = left + l.Start, x1 = right - r.Start, y0 = top + t.Start, y1 = bottom - bo.Start;
                for (int dy = 0; dy < stroke + 2; dy++)
                {
                    for (int dx = 0; dx < stroke + 2; dx++)
                    {
                        int tl = s.GetPixel(x0 + dx, y0 + dy).ToArgb();
                        int tr = s.GetPixel(x1 - dx, y0 + dy).ToArgb();
                        int bl = s.GetPixel(x0 + dx, y1 - dy).ToArgb();
                        int br = s.GetPixel(x1 - dx, y1 - dy).ToArgb();
                        // Combo and up-down boxes have their buttons on the right: their left corners only.
                        bool symmetric = kind is not ("ComboBox" or "ComboBoxList" or "NumericUpDown");
                        if (tl != bl || (symmetric && (tl != tr || tl != br)))
                        {
                            failures.Add($"{what}: corners differ at {dx},{dy}: {tl:X8} {tr:X8} {bl:X8} {br:X8}");
                            dy = stroke + 2;
                            break;
                        }
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}
