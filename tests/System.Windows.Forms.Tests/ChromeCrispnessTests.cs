// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>
///  The window chrome at fractional device scales: the caption button glyphs and the border are drawn on whole device
///  pixels (no blurred or missing rows at 1.25, 1.5, 1.75), see <see cref="NTPixelGrid"/>.
/// </summary>
public class ChromeCrispnessTests : HeadlessTest
{
    public static TheoryData<float, string> Cases => new()
    {
        { 1f, "windows11-light" },
        { 1.25f, "windows11-light" },
        { 1.5f, "windows11-light" },
        { 1.75f, "windows11-light" },
        { 2f, "windows11-light" },
        { 1.5f, "windows11-dark" },
        { 1.25f, "classic" },
        { 1.75f, "macos-light" },
    };

    private static Form Show(float scale, string theme)
    {
        Application.SetTheme(theme);
        Platform.WindowScale = scale;
        Form form = new()
        {
            Text = "Crisp",
            StartPosition = FormStartPosition.Manual,
            Location = new Point(13, 17),
            ClientSize = new Size(331, 157),
            BackColor = Color.White,
        };
        form.Show();
        DoEvents();
        return form;
    }

    /// <summary>The device pixels whose centers are inside the logical rectangle.</summary>
    private static Rectangle Device(Rectangle logical, float scale)
        => Rectangle.FromLTRB(
            (int)Math.Ceiling(logical.Left * scale - 0.5f),
            (int)Math.Ceiling(logical.Top * scale - 0.5f),
            (int)Math.Ceiling(logical.Right * scale - 0.5f),
            (int)Math.Ceiling(logical.Bottom * scale - 0.5f));

    [Theory]
    [MemberData(nameof(Cases))]
    public void CaptionButtonGlyphs_AreOnWholeDevicePixels(float scale, string theme)
    {
        using Form form = Show(scale, theme);
        Bitmap surface = Snapshot(form, $"ChromeCrisp_{theme}_{scale}");
        if (NTFormChrome.IsClassic || NTFormChrome.IsMac)
        {
            // Other chromes: the border check below only.
            return;
        }

        int back = NTFormChrome.CaptionBackColor(active: true).ToArgb();
        int glyph = NTTheme.Get("Window.Button.Glyph").ToArgb();
        int stroke = Math.Max(1, (int)Math.Floor(scale + 0.25f));
        int size = (int)Math.Floor(NTFormChrome.GetCaptionGlyphSize(form) * scale + 0.5f);

        Rectangle minimize = Device(NTFormChrome.GetButtons(form).Single(b => b.Part == NTFormChrome.Part.Minimize).Bounds, scale);
        (int glyphPixels, int others, Rectangle ink) = Classify(surface, minimize, back, glyph);
        if (NTTheme.GetMetric("Window.CaptionButtonGlyphRadius", 0) > 0 && size % 2 != stroke % 2)
        {
            // Windows 11 at 100 %: the 1 pixel line is centered on the 10 pixel glyph, two rows at half coverage, as
            // Windows draws ChromeMinimize (FluentCaptionGlyphs_MatchWindows11At100Percent).
            Assert.Equal(0, glyphPixels);
            Assert.Equal(2 * size, others);
        }
        else
        {
            Assert.True(others == 0, $"minimize: {others} blended pixels (blurred line) at {scale}");
            Assert.Equal(new Size(size, stroke), ink.Size);
            Assert.Equal(size * stroke, glyphPixels);
        }

        // Maximize: the middle row crosses the two vertical edges, each a whole stroke of pure glyph pixels; the middle
        // column the two horizontal edges.
        Rectangle maximize = Device(NTFormChrome.GetButtons(form).Single(b => b.Part == NTFormChrome.Part.Maximize).Bounds, scale);
        (_, _, Rectangle square) = Classify(surface, maximize, back, glyph);
        Assert.Equal(new Size(size, size), square.Size);
        AssertLine(surface, square.X, square.Y + square.Height / 2, 1, 0, square.Width, back, glyph, 2 * stroke, "maximize row");
        AssertLine(surface, square.X + square.Width / 2, square.Y, 0, 1, square.Height, back, glyph, 2 * stroke, "maximize column");

        // Close: the two diagonals are symmetric.
        Rectangle close = Device(NTFormChrome.GetButtons(form).Single(b => b.Part == NTFormChrome.Part.Close).Bounds, scale);
        Point center = new(close.X + close.Width / 2, close.Y + close.Height / 2);
        close = Rectangle.Intersect(close, new Rectangle(center.X - size, center.Y - size, 2 * size, 2 * size));
        (_, _, Rectangle x) = Classify(surface, close, back, glyph, tolerance: true);
        Assert.Equal(x.Width, x.Height);
        for (int dy = 0; dy < x.Height; dy++)
        {
            for (int dx = 0; dx < x.Width; dx++)
            {
                Color a = surface.GetPixel(x.X + dx, x.Y + dy), m = surface.GetPixel(x.Right - 1 - dx, x.Y + dy);
                Assert.True(Math.Abs(a.R - m.R) + Math.Abs(a.G - m.G) + Math.Abs(a.B - m.B) <= 96 && Math.Abs(a.R - m.R) <= 32, $"close glyph not symmetric at {dx},{dy}: {a} / {m}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void WindowBorder_IsAWholeNumberOfDevicePixels_OnEverySide(float scale, string theme)
    {
        using Form form = Show(scale, theme);
        Bitmap surface = WindowOf(form).Surface!;
        if (NTFormChrome.IsClassic)
        {
            return;
        }

        int border = NTTheme.Get("Window.Border.Active").ToArgb();
        int stroke = Math.Max(1, (int)Math.Floor(scale + 0.25f));
        int y = surface.Height / 2;
        int x = surface.Width / 2;
        Assert.True(stroke == CountRun(surface, 0, y, 1, 0, border), $"left border: {string.Join(" ", Enumerable.Range(0, 16).Select(i => surface.GetPixel(i, y).ToArgb().ToString("X8")))}, border {border:X8}");
        Assert.True(stroke == CountRun(surface, surface.Width - 1, y, -1, 0, border), $"right border: {string.Join(" ", Enumerable.Range(0, 16).Select(i => surface.GetPixel(surface.Width - 1 - i, y).ToArgb().ToString("X8")))}");
        Assert.True(stroke == CountRun(surface, x, surface.Height - 1, 0, -1, border), $"bottom border: {string.Join(" ", Enumerable.Range(0, 16).Select(i => surface.GetPixel(x, surface.Height - 1 - i).ToArgb().ToString("X8")))}");

        // Between the transparent margin and the border, and between the border and the inside, no blended pixel.
        foreach (Color c in new[] { surface.GetPixel(0, y), surface.GetPixel(surface.Width - 1, y) })
        {
            Assert.True(c.A == 0 || c.A == 255, $"half transparent edge pixel {c}");
        }
    }

    public static TheoryData<float, string, FormBorderStyle, bool, bool, bool> MarginCases()
    {
        TheoryData<float, string, FormBorderStyle, bool, bool, bool> cases = [];
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 1.75f, 2f })
        {
            foreach (bool odd in new[] { false, true })
            {
                cases.Add(scale, "windows11-light", FormBorderStyle.Sizable, false, false, odd);
                cases.Add(scale, "windows11-light", FormBorderStyle.Sizable, false, true, odd);
            }

            cases.Add(scale, "windows11-dark", FormBorderStyle.Sizable, true, false, false);
            cases.Add(scale, "windows11-light", FormBorderStyle.FixedSingle, false, false, true);
            cases.Add(scale, "windows11-light", FormBorderStyle.SizableToolWindow, false, false, true);
            cases.Add(scale, "macos-light", FormBorderStyle.Sizable, false, false, true);
            cases.Add(scale, "classic", FormBorderStyle.Sizable, false, false, true);
            cases.Add(scale, "classic", FormBorderStyle.Sizable, true, false, false);
        }

        return cases;
    }

    /// <summary>
    ///  <see cref="NTFormChrome.GetInvisibleMarginDevice"/> is exactly the transparent band the chrome leaves around the
    ///  visible frame of the surface, on every side, at every scale (the right and bottom bands depend on the size by a
    ///  pixel at 1.25, 1.5 and 1.75), maximized (the margin outside the monitor on the four sides), with a chrome laid out
    ///  right to left, and empty where the chrome paints its margin (classic). The Win32 backend sizes its windows by it:
    ///  a pixel too few leaves a see-through column inside the window, a pixel too many cuts the border.
    /// </summary>
    [Theory]
    [MemberData(nameof(MarginCases))]
    public void InvisibleMarginDevice_IsTheTransparentBandAroundTheFrame(float scale, string theme, FormBorderStyle style, bool maximized, bool chrome, bool odd)
    {
        Application.SetTheme(theme);
        Platform.WindowScale = scale;
        using Form form = new()
        {
            FormBorderStyle = style,
            Text = "Margin",
            StartPosition = FormStartPosition.Manual,
            Location = new Point(13, 17),
            BackColor = Color.White,
        };

        if (chrome)
        {
            form.WindowChrome = new WindowChrome();
            form.RightToLeft = RightToLeft.Yes;
            form.RightToLeftLayout = true;
        }

        form.Size = new Size(odd ? 401 : 400, odd ? 301 : 300);
        form.Show();
        DoEvents();
        if (maximized)
        {
            form.WindowState = FormWindowState.Maximized;
            DoEvents();
        }

        string name = $"InvisibleMargin_{theme}_{style}_{(int)(scale * 100)}{(maximized ? "_max" : "")}{(chrome ? "_chrome_rtl" : "")}{(odd ? "_odd" : "")}";
        Bitmap surface = Snapshot(form, name);
        Padding margin = NTFormChrome.GetInvisibleMarginDevice(form, form.Size, scale, maximized);
        Assert.Equal(maximized, form.WindowState == FormWindowState.Maximized);
        Assert.Equal(NTTopLevelWindow.ToDeviceSize(form.Size, scale), surface.Size);
        if (NTFormChrome.IsClassic)
        {
            // The classic chrome paints its margin: none when normal; maximized, the frame's margin outside the monitor
            // (painted, but cut away with the rest of what is off screen).
            int offScreen = maximized ? (int)Math.Floor(NTTheme.GetMetric("Window.ResizeMarginMaximized", 8) * scale + 0.5f) : 0;
            Assert.Equal(new Padding(offScreen), margin);
            return;
        }

        Assert.True(margin.Left > 0 && margin.Right > 0 && margin.Bottom > 0, $"{name}: margin {margin}");
        Assert.Equal(maximized, margin.Top > 0);
        int width = surface.Width, height = surface.Height, midX = width / 2, midY = height / 2;
        int Alpha(int x, int y) => surface.GetPixel(x, y).A;
        string Row(int y) => string.Join(" ", Enumerable.Range(0, Math.Min(width, 16)).Select(i => $"{Alpha(i, y)}|{Alpha(width - 1 - i, y)}"));
        string Column(int x) => string.Join(" ", Enumerable.Range(0, Math.Min(height, 16)).Select(i => $"{Alpha(x, i)}|{Alpha(x, height - 1 - i)}"));

        for (int x = 0; x < margin.Left; x++)
        {
            Assert.True(Alpha(x, midY) == 0, $"{name}: left band at {x} is not transparent (margin {margin}; left|right alphas {Row(midY)})");
        }

        for (int x = width - margin.Right; x < width; x++)
        {
            Assert.True(Alpha(x, midY) == 0, $"{name}: right band at {x} is not transparent (margin {margin}; left|right alphas {Row(midY)})");
        }

        for (int y = 0; y < margin.Top; y++)
        {
            Assert.True(Alpha(midX, y) == 0, $"{name}: top band at {y} is not transparent (margin {margin}; top|bottom alphas {Column(midX)})");
        }

        for (int y = height - margin.Bottom; y < height; y++)
        {
            Assert.True(Alpha(midX, y) == 0, $"{name}: bottom band at {y} is not transparent (margin {margin}; top|bottom alphas {Column(midX)})");
        }

        // The first pixels inside are the visible frame (its border).
        Assert.True(Alpha(margin.Left, midY) > 0, $"{name}: no frame at the left edge {margin.Left} (left|right alphas {Row(midY)})");
        Assert.True(Alpha(width - margin.Right - 1, midY) > 0, $"{name}: no frame at the right edge {width - margin.Right - 1} (left|right alphas {Row(midY)})");
        Assert.True(Alpha(midX, margin.Top) > 0, $"{name}: no frame at the top edge {margin.Top} (top|bottom alphas {Column(midX)})");
        Assert.True(Alpha(midX, height - margin.Bottom - 1) > 0, $"{name}: no frame at the bottom edge {height - margin.Bottom - 1} (top|bottom alphas {Column(midX)})");
    }

    /// <summary>
    ///  The coverage (percent) of the caption button glyphs of Windows 11 at 100 %, measured on a Windows 11 screenshot
    ///  (Segoe Fluent Icons ChromeMinimize, ChromeMaximize, ChromeClose at 10 pixels; docs/images/caption-buttons-windows11-100.png).
    /// </summary>
    private static readonly int[][] s_windows11Minimize =
    [
        [50, 50, 50, 50, 50, 50, 50, 50, 50, 50],
        [50, 50, 50, 50, 50, 50, 50, 50, 50, 50],
    ];

    private static readonly int[][] s_windows11Maximize =
    [
        [54, 100, 100, 100, 100, 100, 100, 100, 100, 54],
        [100, 0, 0, 0, 0, 0, 0, 0, 0, 100],
        [100, 0, 0, 0, 0, 0, 0, 0, 0, 100],
        [100, 0, 0, 0, 0, 0, 0, 0, 0, 100],
        [100, 0, 0, 0, 0, 0, 0, 0, 0, 100],
        [100, 0, 0, 0, 0, 0, 0, 0, 0, 100],
        [100, 0, 0, 0, 0, 0, 0, 0, 0, 100],
        [100, 0, 0, 0, 0, 0, 0, 0, 0, 100],
        [100, 0, 0, 0, 0, 0, 0, 0, 0, 100],
        [54, 100, 100, 100, 100, 100, 100, 100, 100, 54],
    ];

    private static readonly int[][] s_windows11Close =
    [
        [100, 25, 0, 0, 0, 0, 0, 0, 25, 100],
        [25, 100, 25, 0, 0, 0, 0, 25, 100, 25],
        [0, 25, 100, 25, 0, 0, 25, 100, 25, 0],
        [0, 0, 25, 100, 25, 25, 100, 25, 0, 0],
        [0, 0, 0, 25, 100, 100, 25, 0, 0, 0],
        [0, 0, 0, 25, 100, 100, 25, 0, 0, 0],
        [0, 0, 25, 100, 25, 25, 100, 25, 0, 0],
        [0, 25, 100, 25, 0, 0, 25, 100, 25, 0],
        [25, 100, 25, 0, 0, 0, 0, 25, 100, 25],
        [100, 25, 0, 0, 0, 0, 0, 0, 25, 100],
    ];

    [Fact]
    public void FluentCaptionGlyphs_MatchWindows11At100Percent()
    {
        using Form form = Show(1f, "windows11-light");
        Bitmap surface = WindowOf(form).Surface!;
        Color back = NTFormChrome.CaptionBackColor(active: true);
        Color glyph = NTTheme.Get("Window.Button.Glyph");
        Rectangle frame = NTFormChrome.GetFrame(form);
        foreach ((NTFormChrome.Part part, int[][] expected) in new[]
        {
            (NTFormChrome.Part.Minimize, s_windows11Minimize),
            (NTFormChrome.Part.Maximize, s_windows11Maximize),
            (NTFormChrome.Part.Close, s_windows11Close),
        })
        {
            Rectangle button = NTFormChrome.GetButtons(form).Single(b => b.Part == part).Bounds;

            // The 10 pixel box is centered in the 46 pixel button and in the caption band including the top border
            // (Windows 11: 31 pixels at 100 %, the glyph from row 11 to row 20, its center rounded down by half a pixel).
            int x0 = button.X + (button.Width - 10) / 2;
            int y0 = (int)Math.Floor((frame.Top + button.Bottom) / 2f - 5 + 0.5f);
            int top = y0 + (10 - expected.Length) / 2;
            for (int y = top - 1; y <= top + expected.Length; y++)
            {
                for (int x = x0 - 1; x <= x0 + 10; x++)
                {
                    bool inside = y >= top && y < top + expected.Length && x >= x0 && x < x0 + 10;
                    int want = inside ? expected[y - top][x - x0] : 0;
                    int got = Coverage(surface.GetPixel(x, y), back, glyph);
                    Assert.True(Math.Abs(want - got) <= 4, $"{part} at {x - x0},{y - top}: coverage {got} %, Windows 11 {want} %");
                }
            }
        }
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void FluentRestoreGlyph_FillsTheGlyphBox(float scale)
    {
        using Form form = Show(scale, "windows11-light");
        form.WindowState = FormWindowState.Maximized;
        Bitmap surface = Snapshot(form, $"FluentRestore_{scale}");
        int back = NTFormChrome.CaptionBackColor(active: true).ToArgb();
        int glyph = NTTheme.Get("Window.Button.Glyph").ToArgb();
        int size = (int)Math.Floor(10 * scale + 0.5f);
        Rectangle restore = Device(NTFormChrome.GetButtons(form).Single(b => b.Part == NTFormChrome.Part.Maximize).Bounds, scale);
        (int glyphPixels, _, Rectangle ink) = Classify(surface, restore, back, glyph);
        Assert.Equal(new Size(size, size), ink.Size);
        Assert.True(glyphPixels >= 4 * (size - 4), $"{glyphPixels} glyph pixels");
    }

    /// <summary>The coverage in percent of a pixel blended from <paramref name="back"/> towards <paramref name="glyph"/>.</summary>
    private static int Coverage(Color pixel, Color back, Color glyph)
    {
        int range = (back.R - glyph.R) + (back.G - glyph.G) + (back.B - glyph.B);
        int value = (back.R - pixel.R) + (back.G - pixel.G) + (back.B - pixel.B);
        return (int)Math.Round(100.0 * value / range);
    }

    /// <summary>The length of the run of <paramref name="color"/> pixels met first walking from a point (transparent pixels skipped).</summary>
    private static int CountRun(Bitmap b, int x, int y, int dx, int dy, int color)
    {
        while (x >= 0 && y >= 0 && x < b.Width && y < b.Height && b.GetPixel(x, y).A == 0)
        {
            x += dx;
            y += dy;
        }

        int count = 0;
        while (x >= 0 && y >= 0 && x < b.Width && y < b.Height && b.GetPixel(x, y).ToArgb() == color)
        {
            count++;
            x += dx;
            y += dy;
        }

        return count;
    }

    private static (int Glyph, int Others, Rectangle Ink) Classify(Bitmap b, Rectangle area, int back, int glyph, bool tolerance = false)
    {
        int glyphPixels = 0, others = 0;
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (int y = area.Top + 1; y < area.Bottom - 1; y++)
        {
            for (int x = area.Left + 1; x < area.Right - 1; x++)
            {
                int c = b.GetPixel(x, y).ToArgb();
                if (c == back)
                {
                    continue;
                }

                if (c == glyph)
                {
                    glyphPixels++;
                }
                else
                {
                    others++;
                    if (!tolerance)
                    {
                        continue;
                    }
                }

                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x + 1);
                bottom = Math.Max(bottom, y + 1);
            }
        }

        return (glyphPixels, others, right < 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right, bottom));
    }

    private static void AssertLine(Bitmap b, int x, int y, int dx, int dy, int length, int back, int glyph, int expectedGlyph, string what)
    {
        int glyphs = 0;
        for (int i = 0; i < length; i++)
        {
            int c = b.GetPixel(x + i * dx, y + i * dy).ToArgb();
            Assert.True(c == back || c == glyph, $"{what}: blended pixel at {i}");
            glyphs += c == glyph ? 1 : 0;
        }

        Assert.Equal(expectedGlyph, glyphs);
    }
}
