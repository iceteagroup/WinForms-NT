// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms.Tests;

/// <summary>The IDeviceContext overloads draw exactly like the Graphics ones.</summary>
public class DeviceContextTests : HeadlessTest
{
    private static Bitmap Render(Action<Graphics> draw)
    {
        Bitmap bitmap = new(160, 60);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);
        draw(g);
        return bitmap;
    }

    private static void AssertSame(Bitmap expected, Bitmap actual)
    {
        int ink = 0;
        for (int y = 0; y < expected.Height; y++)
        {
            for (int x = 0; x < expected.Width; x++)
            {
                Assert.Equal(expected.GetPixel(x, y).ToArgb(), actual.GetPixel(x, y).ToArgb());
                if (expected.GetPixel(x, y).ToArgb() != Color.White.ToArgb())
                {
                    ink++;
                }
            }
        }

        Assert.True(ink > 20, "Something must have been drawn.");
    }

    private sealed class ForeignDeviceContext : IDeviceContext
    {
        public IntPtr GetHdc() => 1;

        public void ReleaseHdc()
        {
        }

        public void Dispose()
        {
        }
    }

    [Fact]
    public void TextRenderer_DeviceContextOverloads_DrawLikeGraphics()
    {
        Font font = Control.DefaultFont;
        Rectangle bounds = new(4, 4, 150, 50);
        TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter;
        using Bitmap expected = Render(g => TextRenderer.DrawText(g, "Device context text", font, bounds, Color.Navy, flags));
        using Bitmap viaInterface = Render(g => TextRenderer.DrawText((IDeviceContext)g, "Device context text", font, bounds, Color.Navy, flags));
        using Bitmap viaPaintArgs = Render(g =>
        {
            using PaintEventArgs e = new(g, bounds);
            TextRenderer.DrawText(e, "Device context text".AsSpan(), font, bounds, Color.Navy, flags);
        });
        AssertSame(expected, viaInterface);
        AssertSame(expected, viaPaintArgs);

        using Bitmap scratch = new(1, 1);
        using Graphics measure = Graphics.FromImage(scratch);
        Assert.Equal(
            TextRenderer.MeasureText(measure, "Measure me", font, new Size(80, 0), TextFormatFlags.WordBreak),
            TextRenderer.MeasureText((IDeviceContext)measure, "Measure me", font, new Size(80, 0), TextFormatFlags.WordBreak));

        Assert.Throws<ArgumentException>(() => TextRenderer.DrawText(new ForeignDeviceContext(), "x", font, Point.Empty, Color.Black));
        Assert.Throws<ArgumentNullException>(() => TextRenderer.DrawText((IDeviceContext)null!, "x", font, Point.Empty, Color.Black));
    }

    [Fact]
    public void VisualStyleRenderer_And_ControlPaint_DeviceContextOverloads_DrawLikeGraphics()
    {
        VisualStyleRenderer renderer = new(VisualStyleElement.Button.PushButton.Normal);
        Rectangle bounds = new(10, 10, 120, 30);
        using Bitmap expected = Render(g =>
        {
            renderer.DrawBackground(g, bounds);
            renderer.DrawText(g, bounds, "OK");
        });
        using Bitmap actual = Render(g =>
        {
            renderer.DrawBackground((IDeviceContext)g, bounds);
            renderer.DrawText((IDeviceContext)g, bounds, "OK");
        });
        AssertSame(expected, actual);

        using Bitmap scratch = new(1, 1);
        using Graphics measure = Graphics.FromImage(scratch);
        Assert.Equal(renderer.GetPartSize(measure, ThemeSizeType.True), renderer.GetPartSize((IDeviceContext)measure, ThemeSizeType.True));

        using Bitmap disabledG = Render(g => ControlPaint.DrawStringDisabled(g, "Disabled", Control.DefaultFont, SystemColors.Control, bounds, TextFormatFlags.Default));
        using Bitmap disabledDc = Render(g =>
        {
            using DrawItemEventArgs e = new(g, Control.DefaultFont, bounds, 0, DrawItemState.None);
            ControlPaint.DrawStringDisabled(e, "Disabled", Control.DefaultFont, SystemColors.Control, bounds, TextFormatFlags.Default);
        });
        AssertSame(disabledG, disabledDc);
    }
}
