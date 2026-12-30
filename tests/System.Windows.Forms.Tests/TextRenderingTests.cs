// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Drawing.Text;

namespace System.Windows.Forms.Tests;

/// <summary>
///  Text is drawn with hinted glyphs at the positions of the unhinted layout (<see cref="NTTextRendering"/>): sharper
///  with hinted fonts (Segoe UI on Windows), the same layout, unchanged with unhinted fonts.
/// </summary>
public class TextRenderingTests : HeadlessTest
{
    private const string Sample = "WinForms-NT Gallery windows11-light Panel 10 FixedSingle";

    [Fact]
    public void TextRenderer_DrawsHinted_AndRestoresTheGraphics()
    {
        using Bitmap bitmap = new(200, 30, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bitmap);
        g.TextRenderingHint = TextRenderingHint.SingleBitPerPixel;
        g.FractionalGridFitAdvances = false;
        TextRenderer.DrawText(g, "Hinted", SystemFonts.DefaultFont, new Point(2, 2), Color.Black);
        Assert.Equal(TextRenderingHint.SingleBitPerPixel, g.TextRenderingHint);
        Assert.False(g.FractionalGridFitAdvances);
        Assert.Equal(TextRenderingHint.AntiAliasGridFit, NTTextRendering.Hint);
    }

    [Theory]
    [InlineData("antialias", TextRenderingHint.AntiAlias)]
    [InlineData("ClearTypeGridFit", TextRenderingHint.ClearTypeGridFit)]
    [InlineData(" AntiAliasGridFit ", TextRenderingHint.AntiAliasGridFit)]
    [InlineData("SingleBitPerPixel", TextRenderingHint.AntiAliasGridFit)]
    [InlineData(null, TextRenderingHint.AntiAliasGridFit)]
    public void TheHint_CanBeChosen(string? value, TextRenderingHint expected)
        => Assert.Equal(expected, NTTextRendering.Parse(value, TextRenderingHint.AntiAliasGridFit));

    /// <summary>A hinted TrueType font of the machine: Segoe UI (Windows), DejaVu Sans (Linux), or none.</summary>
    private static FontFamily? HintedFamily()
    {
        foreach (string name in new[] { "Segoe UI", "DejaVu Sans" })
        {
            if (FontFamily.Families.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } family)
            {
                return family;
            }
        }

        return null;
    }

    private static (int Left, int Right, double HalfCovered) Render(Font font, float scale, bool hinted)
    {
        using Bitmap bitmap = new((int)(520 * scale), (int)(26 * scale), PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.White);
            g.ScaleTransform(scale, scale);
            if (hinted)
            {
                NTTextRendering.Apply(g, font);
            }
            else
            {
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
            }

            // At a fractional position, as a label in a layout can be.
            g.DrawString(Sample, font, Brushes.Black, new PointF(4.3f, 3.6f));
        }

        int left = int.MaxValue, right = -1, ink = 0, half = 0;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                double coverage = (255 - bitmap.GetPixel(x, y).G) / 255.0;
                if (coverage > 0.04)
                {
                    ink++;
                    half += coverage is > 0.2 and < 0.8 ? 1 : 0;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                }
            }
        }

        return (left, right, ink == 0 ? 0 : half / (double)ink);
    }

    [SkippableFact]
    public void SmallText_OfHintedFonts_IsSharper_WithTheSameLayout()
    {
        if (HintedFamily() is not { } family)
        {
            throw new SkipException("No hinted font is installed.");
        }

        // 9 pt at 100 %: 12 pixels per em, hinted.
        using Font font = new(family, 9f);
        (int left, int right, double soft) = Render(font, 1f, hinted: false);
        (int hintedLeft, int hintedRight, double hintedSoft) = Render(font, 1f, hinted: true);

        // The same extent (each glyph moves by less than a pixel to start on a whole pixel)...
        Assert.InRange(hintedLeft, left - 2, left + 2);
        Assert.InRange(hintedRight, right - 3, right + 3);

        // ...and fewer half-covered pixels (smeared stems and edges).
        Assert.True(hintedSoft < soft, $"half-covered ink pixels: hinted {hintedSoft:P1}, unhinted {soft:P1}");
    }

    [Fact]
    public void LargerText_IsNotHinted()
    {
        using Bitmap bitmap = new(10, 10);
        using Graphics g = Graphics.FromImage(bitmap);
        using Font small = new(FontFamily.GenericSansSerif, 9f);
        NTTextRendering.Apply(g, small);
        Assert.Equal(TextRenderingHint.AntiAliasGridFit, g.TextRenderingHint);
        Assert.True(g.FractionalGridFitAdvances);

        // 9 pt at 150 % is 18 pixels per em.
        g.ScaleTransform(1.5f, 1.5f);
        NTTextRendering.Apply(g, small);
        Assert.Equal(TextRenderingHint.AntiAlias, g.TextRenderingHint);
    }
}
