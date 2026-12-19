// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The SDM glyph mask cache must not hand out a glyph drawn at one pixel size for another size
///  (docs/sdm-issues/glyph-cache.md). Only SDM APIs are used: a fresh <see cref="PrivateFontCollection"/> gives a
///  face no other test has drawn with, so the result does not depend on test order.
/// </summary>
public class GlyphMaskCacheTests
{
    [Theory]
    [InlineData(GraphicsUnit.Pixel, 10f, 14f)]
    [InlineData(GraphicsUnit.Pixel, 12f, 16f)]
    [InlineData(GraphicsUnit.Pixel, 14f, 10f)]
    [InlineData(GraphicsUnit.Point, 7.5f, 10.5f)] // 10 px and 14 px at 96 dpi: point fonts on a quarter pixel collide too
    public void SameGlyph_AtTwoPixelSizes_IsDrawnAtEachSize(GraphicsUnit unit, float first, float second)
    {
        using PrivateFontCollection collection = LoadSelawikBold();
        FontFamily family = collection.Families[0];
        using Font firstFont = new(family, first, FontStyle.Bold, unit);
        using Font secondFont = new(family, second, FontStyle.Bold, unit);

        // Glyph masks are cached per eighth of a pixel of the glyph origin: draw the first size at every sub-pixel
        // position, so the second size lands on a position the first one already used.
        for (int i = 0; i < 8; i++)
        {
            for (int j = 0; j < 8; j++)
            {
                InkHeight(firstFont, 8 + (i / 8f), 8 + (j / 8f));
            }
        }

        int firstHeight = InkHeight(firstFont, 8, 8);
        int secondHeight = InkHeight(secondFont, 8, 8);

        // Selawik's cap height is about 0.7 em: 10 px -> ~7 px, 14 px -> ~10 px. With the bug, the glyph drawn
        // second came out of the cache at the first size.
        float expected = (second - first) * (unit == GraphicsUnit.Point ? 96f / 72f : 1f) * 0.7f;
        Assert.True(
            Math.Abs((secondHeight - firstHeight) - expected) <= 1.5f,
            $"'N' at {first} {unit} is {firstHeight} px tall, at {second} {unit} {secondHeight} px tall (expected a difference of ~{expected:0.#} px)");
    }

    /// <summary>Draws "N" at (<paramref name="x"/>, <paramref name="y"/>) and returns its ink height in pixels.</summary>
    private static int InkHeight(Font font, float x, float y)
    {
        using Bitmap bitmap = new(64, 64, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.White);
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.DrawString("N", font, Brushes.Black, x, y);
        }

        int top = -1, bottom = -1;
        for (int row = 0; row < bitmap.Height; row++)
        {
            for (int column = 0; column < bitmap.Width; column++)
            {
                if (bitmap.GetPixel(column, row).R < 128)
                {
                    if (top < 0)
                    {
                        top = row;
                    }

                    bottom = row;
                    break;
                }
            }
        }

        Assert.True(top >= 0, $"Nothing drawn at {font.Size} {font.Unit}");
        return bottom - top + 1;
    }

    private static PrivateFontCollection LoadSelawikBold()
    {
        using Stream stream = typeof(Control).Assembly.GetManifestResourceStream("System.Windows.Forms.Fonts.selawkb.ttf")
            ?? throw new InvalidOperationException("Selawik Bold resource not found");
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
    }
}
