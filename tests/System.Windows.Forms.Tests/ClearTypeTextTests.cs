// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace System.Windows.Forms.Tests;

/// <summary>
///  ClearType text (<see cref="NTTextRendering.UsesClearType"/>): subpixel text at 100 % on a desktop with ClearType
///  (the headless platform pretends to be one) in the windows11 themes; grayscale at higher scales, with other themes,
///  without ClearType, over transparent pixels; the same layout either way; the right subpixel order in mirrored
///  controls.
/// </summary>
public class ClearTypeTextTests : HeadlessTest
{
    private const string Sample = "ClearType Hamburgefonstiv WAVE 0123";

    private static Form Show(string theme, float scale, RightToLeft rtl = RightToLeft.No)
    {
        Application.SetTheme(theme);
        Platform.WindowScale = scale;
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(20, 20),
            ClientSize = new Size(320, 60),
            BackColor = Color.White,
            RightToLeft = rtl,
            RightToLeftLayout = rtl == RightToLeft.Yes,
        };
        form.Controls.Add(new Label { Text = Sample, AutoSize = true, Location = new Point(8, 8), ForeColor = Color.Black, BackColor = Color.White });
        form.Show();
        DoEvents();
        return form;
    }

    private static int Colored(Bitmap b) => Enumerable.Range(0, b.Height).Sum(y => Enumerable.Range(0, b.Width).Count(x =>
    {
        Color c = b.GetPixel(x, y);
        return Math.Abs(c.R - c.B) > 24;
    }));

    /// <summary>
    ///  The orientation of the color fringes: positive when the left edges of dark strokes are red and their right
    ///  edges blue, as on an RGB display (the red subpixel, on the left, is outside a stroke that starts in the pixel).
    /// </summary>
    private static double Orientation(Bitmap b)
    {
        double sum = 0;
        for (int y = 0; y < b.Height; y++)
        {
            for (int x = 1; x < b.Width - 1; x++)
            {
                Color c = b.GetPixel(x, y);
                double gradient = Luminance(b.GetPixel(x - 1, y)) - Luminance(b.GetPixel(x + 1, y));
                sum += (c.R - c.B) * Math.Sign(gradient);
            }
        }

        return sum;
    }

    private static double Luminance(Color c) => 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;

    [Fact]
    public void Windows11_At100Percent_OnAClearTypeDesktop_DrawsSubpixelText()
    {
        Platform.TextSmoothing = NTTextSmoothing.WindowsDefault;
        using Form form = Show("windows11-light", 1f);
        Bitmap surface = Snapshot(form, "ClearType_windows11_100");
        Assert.True(Colored(surface) > 40, $"{Colored(surface)} colored pixels");
        Assert.True(Orientation(surface) > 0, "the color fringes are not those of an RGB display");
    }

    [Fact]
    public void BgrDisplay_GetsTheOppositeFringes()
    {
        Platform.TextSmoothing = NTTextSmoothing.WindowsDefault with { Order = TextSubpixelOrder.Bgr };
        using Form form = Show("windows11-light", 1f);
        Bitmap surface = Snapshot(form, "ClearType_windows11_100_bgr");
        Assert.True(Orientation(surface) < 0, "the color fringes are not those of a BGR display");
    }

    [Fact]
    public void MirroredControls_KeepTheDisplaysSubpixelOrder()
    {
        Platform.TextSmoothing = NTTextSmoothing.WindowsDefault;
        using Form form = Show("windows11-light", 1f, RightToLeft.Yes);
        Bitmap surface = Snapshot(form, "ClearType_windows11_100_rtl");
        Assert.True(Colored(surface) > 40);
        Assert.True(Orientation(surface) > 0, "mirrored text has the fringes of the wrong subpixel order");
    }

    [Theory]
    [InlineData("windows11-light", 1.5f, true)]
    [InlineData("windows11-light", 1.25f, true)]
    [InlineData("classic", 1f, true)]
    [InlineData("macos-light", 1f, true)]
    [InlineData("windows11-light", 1f, false)]
    public void Grayscale_AtHigherScales_OtherThemes_OrWithoutClearType(string theme, float scale, bool desktopClearType)
    {
        Platform.TextSmoothing = desktopClearType ? NTTextSmoothing.WindowsDefault : NTTextSmoothing.Grayscale;
        using Form form = Show(theme, scale);
        Bitmap surface = Snapshot(form, $"ClearType_off_{theme}_{scale}_{desktopClearType}");
        Assert.Equal(0, Colored(surface));
    }

    [Fact]
    public void TheSettingCanTurnItOffOrOn()
    {
        Platform.TextSmoothing = NTTextSmoothing.WindowsDefault;
        NTTextRendering.ClearTypeOverride = false;
        using (Form form = Show("windows11-light", 1f))
        {
            Assert.Equal(0, Colored(Snapshot(form, "ClearType_forced_off")));
        }

        Platform.TextSmoothing = NTTextSmoothing.Grayscale;
        NTTextRendering.ClearTypeOverride = true;
        using (Form form = Show("classic", 1f))
        {
            Assert.True(Colored(Snapshot(form, "ClearType_forced_on")) > 40);
        }

        Assert.Equal((TextRenderingHint.AntiAliasGridFit, (bool?)true), NTTextRendering.ParseSetting("ClearType", TextRenderingHint.AntiAliasGridFit));
        Assert.Equal((TextRenderingHint.AntiAliasGridFit, (bool?)false), NTTextRendering.ParseSetting("grayscale", TextRenderingHint.AntiAliasGridFit));
        Assert.Equal((TextRenderingHint.AntiAliasGridFit, (bool?)null), NTTextRendering.ParseSetting("auto", TextRenderingHint.AntiAliasGridFit));
    }

    // A theme that opts in to DirectWrite's enhanced contrast (the windows11 themes do not: GDI has none).
    private const string WithEnhancedContrast = """
        { "name": "windows11-contrast", "base": "windows11-light", "metrics": { "Text.EnhancedContrast": 100 } }
        """;

    // Selawik, embedded in System.Windows.Forms: the same font on every machine. A system font may not be installed,
    // and its replacement may ask for aliased text at this size (Microsoft Sans Serif for DejaVu Sans on Windows: its
    // gasp table), which no enhanced contrast changes.
    private static readonly Lazy<PrivateFontCollection> s_selawik = new(() =>
    {
        using Stream stream = typeof(Control).Assembly.GetManifestResourceStream("System.Windows.Forms.Fonts.selawk.ttf")
            ?? throw new InvalidOperationException("Selawik resource not found");
        byte[] data = new byte[stream.Length];
        stream.ReadExactly(data);
        PrivateFontCollection collection = new();
        IntPtr memory = Marshal.AllocHGlobal(data.Length);
        try
        {
            Marshal.Copy(data, 0, memory, data.Length);
            collection.AddMemoryFont(memory, data.Length);
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }

        return collection;
    });

    // The ink of TextRenderer text drawn black on white at 100 % with the current theme and desktop.
    private static long Ink()
    {
        using Font font = new(s_selawik.Value.Families[0], 9f);
        using Bitmap bitmap = new(300, 30, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.White);
            TextRenderer.DrawText(g, Sample, font, new Point(2, 2), Color.Black);
            Assert.Equal(0f, g.TextEnhancedContrast);
        }

        long ink = 0;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                Color c = bitmap.GetPixel(x, y);
                ink += 765 - c.R - c.G - c.B;
            }
        }

        return ink;
    }

    [Fact]
    public void EnhancedContrast_DarkensTheTextOfAWindowsDesktop_OnlyInThemesThatAskForIt()
    {
        // ClearType desktop (enhanced contrast 1): a theme with the metric boosts the coverage like DirectWrite;
        // windows11 does not (Windows Forms draws its text with GDI, which has no enhanced contrast: with it, all the
        // text looked bold at 100 %).
        Platform.TextSmoothing = NTTextSmoothing.WindowsDefault;
        Application.SetTheme(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(WithEnhancedContrast)));
        long boosted = Ink();
        Application.SetTheme("windows11-light");
        long plain = Ink();
        Assert.InRange(boosted / (double)plain, 1.03, 1.6);
        Application.SetTheme("windows11-dark");
        Assert.Equal(0f, NTTextRendering.EnhancedContrast(NTTextSmoothing.WindowsDefault));

        // Grayscale smoothing of a Windows desktop (enhanced contrast from the ClearType contrast): boosted too.
        Application.SetTheme(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(WithEnhancedContrast)));
        Platform.TextSmoothing = NTTextSmoothing.Grayscale with { EnhancedContrast = 1f };
        long grayBoosted = Ink();
        Platform.TextSmoothing = NTTextSmoothing.Grayscale;
        long gray = Ink();
        Assert.InRange(grayBoosted / (double)gray, 1.03, 1.6);

        // A desktop that does not smooth like Windows (the headless default, Linux, macOS): no change.
        Application.SetTheme("windows11-light");
        Assert.Equal(gray, Ink());
    }

    [Fact]
    public void TheLayout_IsTheSame_AndTheGraphicsIsRestored()
    {
        Application.SetTheme("windows11-light");
        using Font font = new("Segoe UI", 9f);
        Size grayscale = TextRenderer.MeasureText(Sample, font);
        Platform.TextSmoothing = NTTextSmoothing.WindowsDefault;
        Assert.Equal(grayscale, TextRenderer.MeasureText(Sample, font));

        using Bitmap bitmap = new(300, 30, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);
        TextRenderer.DrawText(g, Sample, font, new Point(2, 2), Color.Black);
        Assert.Equal(TextSubpixelOrder.None, g.TextSubpixelOrder);
        Assert.Equal(1f, g.TextGamma);
        Assert.Equal(0f, g.TextEnhancedContrast);
        Assert.True(Colored(bitmap) > 40);

        // Over transparent pixels: grayscale coverage (no color fringes in the alpha of a layered window).
        using Bitmap transparent = new(300, 30, PixelFormat.Format32bppArgb);
        using (Graphics t = Graphics.FromImage(transparent))
        {
            t.Clear(Color.Transparent);
            TextRenderer.DrawText(t, Sample, font, new Point(2, 2), Color.Black);
        }

        Assert.Equal(0, Colored(transparent));
    }
}
