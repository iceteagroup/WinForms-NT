// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace System.Windows.Forms.ButtonInternal;

/// <summary>
///  Replaces <c>GdiCache.GetScreenHdc()</c>/<c>GetScreenDCGraphics()</c> for the button adapters: a measuring
///  <see cref="Graphics"/> (on a 1x1 bitmap, one per thread) used to lay out buttons outside of painting.
/// </summary>
internal static class ButtonGdiCache
{
    [ThreadStatic]
    private static Graphics? t_graphics;

    private static Graphics ScreenGraphics
    {
        get
        {
            if (t_graphics is null)
            {
                Bitmap bitmap = new(1, 1, PixelFormat.Format32bppArgb);
                t_graphics = Graphics.FromImage(bitmap);
                t_graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
            }

            return t_graphics;
        }
    }

    public static ScreenScope GetScreenHdc() => new(ScreenGraphics);

    public static ScreenScope GetScreenDCGraphics() => new(ScreenGraphics);

    internal readonly struct ScreenScope(Graphics graphics) : IDisposable
    {
        public Graphics Graphics { get; } = graphics;

        public static implicit operator Graphics(ScreenScope scope) => scope.Graphics;

        public void Dispose()
        {
        }
    }
}

/// <summary>GDI helpers used by the button adapters (see <see cref="DeviceContextHdcScope"/>).</summary>
internal static class ButtonGdiExtensions
{
    internal static DeviceContextHdcScope ToHdcScope(
        this Graphics graphics,
        ApplyGraphicsProperties applyGraphicsState = ApplyGraphicsProperties.All)
        => new(graphics, applyGraphicsState);

    /// <summary>Ellipse (GDI Ellipse: the outline is drawn with the pen and the inside filled with the brush).</summary>
    internal static void DrawAndFillEllipse(this DeviceContextHdcScope hdc, CreatePenScope pen, CreateBrushScope brush, Rectangle bounds)
    {
        Graphics g = hdc.Graphics;
        System.Drawing.Drawing2D.SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.FillEllipse(brush.Brush, bounds);
        g.DrawEllipse(pen.Pen, bounds);
        g.SmoothingMode = smoothing;
    }
}
