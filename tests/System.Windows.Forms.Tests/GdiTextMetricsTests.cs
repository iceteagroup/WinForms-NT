// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Text;
using Xunit;

namespace System.Windows.Forms.Tests;

/// <summary>
///  Text is placed vertically as GDI places it (<see cref="NTGdiTextMetrics"/>). The expected values were measured on
///  Windows (NativeReferenceTests.FontMetrics_OfGdi).
/// </summary>
public class GdiTextMetricsTests
{
    [Theory]
    [InlineData("Segoe UI", 9f, 15, 12)]
    [InlineData("Segoe UI", 11.25f, 20, 16)]
    [InlineData("Segoe UI", 12f, 21, 17)]
    [InlineData("Segoe UI", 18f, 32, 26)]
    [InlineData("Segoe UI Semibold", 9f, 15, 12)]
    [InlineData("Arial", 9f, 15, 12)]
    [InlineData("Arial", 12f, 18, 15)]
    [InlineData("Microsoft Sans Serif", 8.25f, 13, 11)]
    [InlineData("Microsoft Sans Serif", 16f, 26, 21)]
    public void Metrics_AreThoseOfWindows(string family, float size, int height, int ascent)
    {
        using Font font = NTFonts.Substitute(new Font(family, size));
        NTGdiTextMetrics metrics = NTGdiTextMetrics.For(font, null)!;
        Assert.Equal((height, ascent), (metrics.Height, metrics.Ascent));
    }

    [Fact]
    public void MeasureText_IsWholeLinesOfGdisHeight()
    {
        Assert.Equal(15, TextRenderer.MeasureText("Text", Control.DefaultFont).Height);
        Assert.Equal(45, TextRenderer.MeasureText("One\ntwo\nthree", Control.DefaultFont).Height);
    }

    [Fact]
    public void FontWithALineHeight_KeepsIt()
    {
        using Font font = new(Control.DefaultFont.FontFamily, 9f) { LineHeight = 2f };
        Assert.Null(NTGdiTextMetrics.For(font, null));
        Assert.Equal(24, TextRenderer.MeasureText("Text", font).Height);
    }

    // The first row of an H of Segoe UI, 9 rows above the baseline, that DrawText centers in boxes of these heights.
    [Theory]
    [InlineData(10, 1)]
    [InlineData(12, 2)]
    [InlineData(14, 3)]
    [InlineData(16, 3)]
    [InlineData(17, 4)]
    [InlineData(23, 7)]
    [InlineData(24, 7)]
    [InlineData(25, 8)]
    public void SingleLine_IsCenteredAsByDrawText(int box, int firstRow)
    {
        NTGdiTextMetrics metrics = NTGdiTextMetrics.For(Control.DefaultFont, null)!;
        float top = metrics.AlignLines(box, 1, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine, 1f);
        Assert.Equal(firstRow, top + metrics.Ascent - 9);
    }

    [Theory]
    [InlineData(23, 1, 4)]
    [InlineData(24, 1, 5)]
    [InlineData(40, 2, 5)]
    [InlineData(20, 2, 0)]
    public void Lines_AreCenteredAsByWindowsForms(int box, int lines, int top)
    {
        NTGdiTextMetrics metrics = NTGdiTextMetrics.For(Control.DefaultFont, null)!;
        Assert.Equal(top, metrics.AlignLines(box, lines, TextFormatFlags.VerticalCenter, 1f));
    }

    [Theory]
    [InlineData("Segoe UI", TextFormatFlags.Default, 12)]
    [InlineData("Segoe UI", TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine, 16)]
    [InlineData("Segoe UI", TextFormatFlags.Bottom | TextFormatFlags.SingleLine, 20)]
    [InlineData("Arial", TextFormatFlags.Default, 12)]
    [InlineData("Arial", TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine, 16)]
    public void DrawText_PutsTheBaselineWhereGdiDoes(string family, TextFormatFlags flags, int baseline)
    {
        using Font font = NTFonts.Substitute(new Font(family, 9f));
        using Bitmap bitmap = new(60, 40);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);
        TextRenderer.DrawText(g, "HHH", font, new Rectangle(0, 5, 60, 23), Color.Black, flags);

        int last = -1;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                last = bitmap.GetPixel(x, y).R < 128 ? y : last;
            }
        }

        Assert.Equal(5 + baseline, last + 1);
    }

    [Fact]
    public void Vdmx_IsReadForSquarePixels()
    {
        // Two ratios: 2:1 only, then the default; the group of the default has 12 and 13 pixels per em.
        byte[] table =
        [
            0, 1, 0, 2, 0, 2,
            1, 2, 1, 1, 1, 0, 0, 0, // bCharSet, xRatio, yStartRatio, yEndRatio
            0, 0, 0, 18,
            0, 2, 12, 13,
            0, 12, 0, 12, 0xFF, 0xFD,
            0, 13, 0, 14, 0xFF, 0xFD,
        ];
        Assert.True(NTGdiTextMetrics.TryGetVdmx(table, 13, out int ascent, out int descent));
        Assert.Equal((14, 3), (ascent, descent));
        Assert.False(NTGdiTextMetrics.TryGetVdmx(table, 14, out _, out _));
        Assert.False(NTGdiTextMetrics.TryGetVdmx([], 12, out _, out _));

        // GDI does not use a ratio with bCharSet 0 (Tahoma).
        table[10] = 0;
        Assert.False(NTGdiTextMetrics.TryGetVdmx(table, 13, out _, out _));
    }
}
