// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

/// <summary>
///  The device pixel grid of a <see cref="Graphics"/> being painted by <see cref="NTPainter"/>: maps logical
///  coordinates (the current transform) to surface pixels and back, so that thin strokes (window borders, caption
///  button glyphs, scroll arrows, check marks) land on whole device pixels at fractional scales (1.25, 1.5, 1.75).
/// </summary>
/// <remarks>
///  A 1 logical pixel line at an integer logical coordinate covers 1.5 device pixels at a scale of 1.5: it was drawn
///  as one sharp row at some positions and as two half-covered (blurred) rows or a missing row at others. Snapped, a
///  stroke is a whole number of device pixels (<see cref="StrokePixels"/>) and starts on a pixel boundary. SDM fills
///  by pixel centers, so a fill between two snapped edges covers exactly the pixels between them.
/// </remarks>
internal readonly struct NTPixelGrid
{
    private readonly float _sx;   // device pixels per logical unit along x (negative when mirrored)
    private readonly float _sy;
    private readonly float _ox;   // device position of the logical origin
    private readonly float _oy;

    private NTPixelGrid(float sx, float sy, float ox, float oy)
    {
        _sx = sx;
        _sy = sy;
        _ox = ox;
        _oy = oy;
    }

    /// <summary>Device pixels per logical unit.</summary>
    internal float Scale => Math.Abs(_sy);

    /// <summary>The grid of <paramref name="g"/>: its transform, the device scale and the scroll snap of the painter.</summary>
    internal static NTPixelGrid Of(Graphics g)
    {
        float device = NTPainter.CurrentDeviceScale;
        PointF snap = NTPainter.CurrentSnap;
        using Matrix matrix = g.Transform;
        float[] e = matrix.Elements;
        if (e[1] != 0 || e[2] != 0 || e[0] == 0 || e[3] == 0)
        {
            // Rotated or skewed: no grid to snap to.
            return new NTPixelGrid(device, device, 0, 0);
        }

        return new NTPixelGrid(e[0] * device, e[3] * device, (e[4] + snap.X) * device, (e[5] + snap.Y) * device);
    }

    /// <summary>
    ///  The grid of the window overlay of a surface at <paramref name="scale"/> (no transform, no scroll snap): what
    ///  <see cref="Of"/> gives while <see cref="Control.NTPaintWindowOverlay"/> paints, for computing it outside a paint.
    /// </summary>
    internal static NTPixelGrid ForScale(float scale) => new(scale, scale, 0, 0);

    /// <summary>The device x of a logical x.</summary>
    internal float ToDeviceX(float x) => x * _sx + _ox;

    /// <summary>The device y of a logical y.</summary>
    internal float ToDeviceY(float y) => y * _sy + _oy;

    /// <summary>The logical x of a device x.</summary>
    internal float FromDeviceX(float x) => (x - _ox) / _sx;

    /// <summary>The logical y of a device y.</summary>
    internal float FromDeviceY(float y) => (y - _oy) / _sy;

    /// <summary>The nearest device pixel boundary (halves round up, the same way at every position).</summary>
    internal static float Round(float device) => MathF.Floor(device + 0.5f);

    /// <summary>
    ///  The device pixels whose centers are inside the logical rectangle <paramref name="logical"/>: the pixels a fill
    ///  or a clip of SDM covers (left &lt;= center &lt; right; a rectangle ending at 142.5 covers pixel 141, not 142). The
    ///  borders of controls are snapped this way so that they agree with the clip of the control at every position:
    ///  rounded half up, the right or bottom border at a half pixel fell outside the control's clip and disappeared.
    /// </summary>
    internal Rectangle ToDeviceByCenters(RectangleF logical)
    {
        float l = ToDeviceX(logical.Left), r = ToDeviceX(logical.Right), t = ToDeviceY(logical.Top), b = ToDeviceY(logical.Bottom);
        static int Edge(float v) => (int)MathF.Ceiling(v - 0.5f - 1e-4f);
        return Rectangle.FromLTRB(Edge(Math.Min(l, r)), Edge(Math.Min(t, b)), Edge(Math.Max(l, r)), Edge(Math.Max(t, b)));
    }

    internal float SnapX(float x) => FromDeviceX(Round(ToDeviceX(x)));

    internal float SnapY(float y) => FromDeviceY(Round(ToDeviceY(y)));

    /// <summary>The rectangle whose edges are the device pixel boundaries nearest to the edges of <paramref name="r"/>.</summary>
    internal RectangleF Snap(RectangleF r)
    {
        float left = SnapX(r.Left), right = SnapX(r.Right), top = SnapY(r.Top), bottom = SnapY(r.Bottom);
        return RectangleF.FromLTRB(Math.Min(left, right), Math.Min(top, bottom), Math.Max(left, right), Math.Max(top, bottom));
    }

    /// <summary>The logical length of <paramref name="pixels"/> device pixels.</summary>
    internal float Length(float pixels) => pixels / Scale;

    /// <summary>
    ///  The device width of a stroke of <paramref name="logical"/> logical pixels: at least 1, rounded down past a
    ///  quarter (a 1 pixel border is 1 device pixel at 1.25 and 1.5, 2 at 1.75 and 2).
    /// </summary>
    internal int StrokePixels(float logical = 1f) => Math.Max(1, (int)MathF.Floor(logical * Scale + 0.25f));

    /// <summary>
    ///  The device width of the border of a control, <paramref name="logical"/> logical pixels wide: the whole device
    ///  pixels that always fit in the border (its non-client band): 1 up to 199 %, 2 from 200 %. At 175 % a 1 pixel
    ///  border band covers 1 or 2 pixel centers depending on the position, so a 2 pixel border was partly covered by
    ///  the client area (the edit or the buttons of an up-down) on some sides: 1 or 2 pixels on different sides.
    /// </summary>
    internal int ControlStrokePixels(float logical = 1f) => Math.Max(1, (int)MathF.Floor(logical * Scale + 0.001f));

    /// <summary>The device rectangle (whole pixels) of a snapped logical rectangle.</summary>
    internal Rectangle ToDevice(RectangleF snapped)
    {
        float l = ToDeviceX(snapped.Left), r = ToDeviceX(snapped.Right), t = ToDeviceY(snapped.Top), b = ToDeviceY(snapped.Bottom);
        return Rectangle.FromLTRB((int)Round(Math.Min(l, r)), (int)Round(Math.Min(t, b)), (int)Round(Math.Max(l, r)), (int)Round(Math.Max(t, b)));
    }

    /// <summary>The logical rectangle of a device rectangle.</summary>
    internal RectangleF FromDevice(RectangleF device)
    {
        float l = FromDeviceX(device.Left), r = FromDeviceX(device.Right), t = FromDeviceY(device.Top), b = FromDeviceY(device.Bottom);
        return RectangleF.FromLTRB(Math.Min(l, r), Math.Min(t, b), Math.Max(l, r), Math.Max(t, b));
    }

    /// <summary>The logical point of a device point.</summary>
    internal PointF FromDevice(float x, float y) => new(FromDeviceX(x), FromDeviceY(y));

    /// <summary>Fills whole device pixels: <paramref name="device"/> is in surface pixels.</summary>
    internal void FillDevice(Graphics g, Brush brush, RectangleF device)
    {
        if (device.Width > 0 && device.Height > 0)
        {
            g.FillRectangle(brush, FromDevice(device));
        }
    }

    /// <summary>
    ///  Draws a rectangle outline of <paramref name="stroke"/> device pixels inside the device rectangle
    ///  <paramref name="device"/>, as four fills (crisp at every scale).
    /// </summary>
    internal void DrawFrameDevice(Graphics g, Brush brush, RectangleF device, int stroke)
    {
        FillDevice(g, brush, new RectangleF(device.X, device.Y, device.Width, stroke));
        FillDevice(g, brush, new RectangleF(device.X, device.Bottom - stroke, device.Width, stroke));
        FillDevice(g, brush, new RectangleF(device.X, device.Y + stroke, stroke, device.Height - 2 * stroke));
        FillDevice(g, brush, new RectangleF(device.Right - stroke, device.Y + stroke, stroke, device.Height - 2 * stroke));
    }

    /// <summary>Fills the whole device pixels nearest to the logical rectangle <paramref name="logical"/> (crisp edges at every scale).</summary>
    internal static void FillSnapped(Graphics g, Brush brush, RectangleF logical)
    {
        NTPixelGrid grid = Of(g);
        grid.FillDevice(g, brush, grid.ToDeviceByCenters(logical));
    }

    /// <summary>
    ///  Draws the outline of the logical rectangle <paramref name="logical"/> (what <c>DrawRectangle(pen, x, y,
    ///  width - 1, height - 1)</c> draws at 100 %: a border inside the rectangle) on whole device pixels: its outer edges
    ///  are those of the pixels the rectangle covers (<see cref="ToDeviceByCenters"/>), every side is <see cref="ControlStrokePixels"/> of
    ///  <paramref name="logicalWidth"/> wide (1 device pixel up to 199 %, 2 from 200 %), so the four sides and corners
    ///  are the same at every scale and position. A pen of 1 logical pixel at a fractional device position covered one
    ///  pixel on a side and two (half blended) on the other.
    /// </summary>
    internal static void DrawFrame(Graphics g, Color color, RectangleF logical, float logicalWidth = 1f)
    {
        if (logical.Width <= 0 || logical.Height <= 0 || color.A == 0)
        {
            return;
        }

        NTPixelGrid grid = Of(g);
        Rectangle device = grid.ToDeviceByCenters(logical);
        int stroke = Math.Min(grid.ControlStrokePixels(logicalWidth), Math.Max(1, Math.Min(device.Width, device.Height) / 2));
        if (device.Width <= 2 * stroke || device.Height <= 2 * stroke)
        {
            grid.FillDevice(g, NTThemeBrushes.Brush(color), device);
            return;
        }

        grid.DrawFrameDevice(g, NTThemeBrushes.Brush(color), device, stroke);
    }
}
