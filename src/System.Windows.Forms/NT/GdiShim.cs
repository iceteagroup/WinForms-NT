// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// Managed replacements for the GDI helper types Windows Forms code draws with (DeviceContextHdcScope,
// CreatePenScope, CreateBrushScope and their extension methods). They have the same names so that ported drawing
// code keeps its shape, but they draw with System.Drawing.Managed and reproduce the GDI pixel rules: lines do not
// include their end point, rectangle outlines are drawn inside the rectangle. Colors are resolved through NTTheme.

/// <summary>Flags for <see cref="DeviceContextHdcScope"/> (kept for source compatibility; the graphics state always applies).</summary>
[Flags]
internal enum ApplyGraphicsProperties
{
    None = 0,
    Clipping = 1,
    TranslateTransform = 2,
    All = Clipping | TranslateTransform,
}

/// <summary>Draws on a <see cref="Graphics"/> with GDI semantics.</summary>
internal readonly ref struct DeviceContextHdcScope
{
    public DeviceContextHdcScope(PaintEventArgs e, bool applyGraphicsState = true)
        => Graphics = e.Graphics;

    public DeviceContextHdcScope(Graphics graphics, bool applyGraphicsState = true, bool saveHdcState = false)
        => Graphics = graphics;

    public DeviceContextHdcScope(Graphics graphics, ApplyGraphicsProperties applyGraphicsState, bool saveHdcState = false)
        => Graphics = graphics;

    public Graphics Graphics { get; }

    public void Dispose()
    {
    }
}

/// <summary>A pen of a resolved color (CreatePen).</summary>
internal readonly ref struct CreatePenScope
{
    public CreatePenScope(Color color, int width = 1) => Pen = new Pen(NTTheme.Resolve(color), width);

    public Pen Pen { get; }

    public void Dispose() => Pen.Dispose();
}

/// <summary>A brush of a resolved color (CreateSolidBrush).</summary>
internal readonly ref struct CreateBrushScope
{
    public CreateBrushScope(Color color) => Brush = new SolidBrush(NTTheme.Resolve(color));

    public SolidBrush Brush { get; }

    public void Dispose() => Brush.Dispose();
}

internal static class DeviceContextExtensions
{
    /// <summary>GDI LineTo: draws from (x1, y1) to (x2, y2) excluding the last pixel.</summary>
    internal static void DrawLine(this DeviceContextHdcScope hdc, CreatePenScope hpen, int x1, int y1, int x2, int y2)
        => DrawGdiLine(hdc.Graphics, hpen.Pen, x1, y1, x2, y2);

    internal static void DrawLine(this DeviceContextHdcScope hdc, CreatePenScope hpen, Point p1, Point p2)
        => DrawGdiLine(hdc.Graphics, hpen.Pen, p1.X, p1.Y, p2.X, p2.Y);

    /// <summary>Draws pairs of points (x1, y1, x2, y2, ...) as GDI lines.</summary>
    internal static void DrawLines(this DeviceContextHdcScope hdc, CreatePenScope hpen, ReadOnlySpan<int> lines)
    {
        for (int i = 0; i + 3 < lines.Length; i += 4)
        {
            DrawGdiLine(hdc.Graphics, hpen.Pen, lines[i], lines[i + 1], lines[i + 2], lines[i + 3]);
        }
    }

    /// <summary>GDI Rectangle with a null brush: the outline is inside the rectangle.</summary>
    internal static void DrawRectangle(this DeviceContextHdcScope hdc, Rectangle rectangle, CreatePenScope hpen)
        => DrawGdiRectangle(hdc.Graphics, hpen.Pen, rectangle);

    internal static void DrawRectangle(this DeviceContextHdcScope hdc, int left, int top, int right, int bottom, CreatePenScope hpen)
        => DrawGdiRectangle(hdc.Graphics, hpen.Pen, Rectangle.FromLTRB(left, top, right, bottom));

    internal static void FillRectangle(this DeviceContextHdcScope hdc, Rectangle rectangle, CreateBrushScope hbrush)
        => hdc.Graphics.FillRectangle(hbrush.Brush, rectangle);

    internal static void FillRectangle(this DeviceContextHdcScope hdc, CreateBrushScope hbrush, Rectangle rectangle)
        => hdc.Graphics.FillRectangle(hbrush.Brush, rectangle);

    /// <summary>All colors are available on a 32-bit surface.</summary>
    internal static Color FindNearestColor(this DeviceContextHdcScope hdc, Color color) => color;

    internal static void DrawGdiLine(Graphics g, Pen pen, int x1, int y1, int x2, int y2)
    {
        if (x1 == x2 && y1 == y2)
        {
            return;
        }

        // GDI excludes the end point: shorten the line by one pixel along its main direction.
        int dx = x2 - x1;
        int dy = y2 - y1;
        if (Math.Abs(dx) >= Math.Abs(dy))
        {
            x2 -= Math.Sign(dx);
            if (dy != 0)
            {
                y2 = y1 + (int)Math.Round((double)dy * (x2 - x1) / dx);
            }
        }
        else
        {
            y2 -= Math.Sign(dy);
            if (dx != 0)
            {
                x2 = x1 + (int)Math.Round((double)dx * (y2 - y1) / dy);
            }
        }

        if (x1 == x2 && y1 == y2)
        {
            // A one pixel line.
            using SolidBrush brush = new(pen.Color);
            g.FillRectangle(brush, x1, y1, 1, 1);
            return;
        }

        g.DrawLine(pen, x1, y1, x2, y2);
    }

    internal static void DrawGdiRectangle(Graphics g, Pen pen, Rectangle r)
    {
        if (r.Width <= 0 || r.Height <= 0)
        {
            return;
        }

        if (r.Width == 1 || r.Height == 1)
        {
            using SolidBrush brush = new(pen.Color);
            g.FillRectangle(brush, r);
            return;
        }

        if (pen.Width <= 1 && pen.PenType == System.Drawing.Drawing2D.PenType.SolidColor && pen.DashStyle == System.Drawing.Drawing2D.DashStyle.Solid)
        {
            // The outline on whole device pixels, as the borders of the controls (the same pixels at 100 %): a 1 pixel
            // pen at a fractional device position (125 %, 150 %, 175 %) covered one pixel on a side and two on the
            // other (the highlight border of the hot and checked tool strip buttons: 1 pixel at the top, 2 at the
            // bottom), and did not cover the frame of a theme part drawn on the same rectangle.
            NTPixelGrid.DrawFrame(g, pen.Color, r);
            return;
        }

        g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
    }
}

/// <summary>The cached screen device contexts of Windows Forms: a graphics on a 1x1 bitmap (for measuring).</summary>
internal static class GdiCache
{
    internal static ScreenGraphicsScope GetScreenDCGraphics() => new();

    internal readonly struct ScreenGraphicsScope : IDisposable
    {
        private readonly Bitmap _bitmap;

        public ScreenGraphicsScope()
        {
            _bitmap = new Bitmap(1, 1);
            Graphics = Graphics.FromImage(_bitmap);
        }

        public Graphics Graphics { get; }

        public void Dispose()
        {
            Graphics.Dispose();
            _bitmap.Dispose();
        }
    }
}
