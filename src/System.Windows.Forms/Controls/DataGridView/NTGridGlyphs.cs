// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

/// <summary>The symbols of the row headers of a <see cref="DataGridView"/>.</summary>
internal enum NTGridGlyph
{
    None,

    /// <summary>The current row: a chevron.</summary>
    CurrentRow,

    /// <summary>The row for new records: a plus.</summary>
    NewRow,

    /// <summary>The row for new records when it is the current row: the chevron and the plus.</summary>
    CurrentNewRow,

    /// <summary>The row being edited: a pencil.</summary>
    EditedRow
}

/// <summary>
///  NT: draws the symbols of the row headers and the error icon of <see cref="DataGridView"/>, in every theme, instead
///  of the 12 × 11 pixel bitmaps of Windows Forms (DataGridViewRow.*.ico): those are blurred above 100 % and keep
///  their dark ink with a white outline on dark themes.
/// </summary>
internal static class NTGridGlyphs
{
    // The box of the bitmaps, which the layout of the cells keeps.
    private const float DesignWidth = 12;
    private const float DesignHeight = 11;

    /// <summary>
    ///  Draws <paramref name="glyph"/> in <paramref name="color"/>. The symbols fill <paramref name="box"/> (12 × 11
    ///  pixels); <see cref="NTGridGlyph.CurrentNewRow"/> also takes 2 pixels of the 3 pixel margin after it.
    /// </summary>
    internal static void Draw(Graphics g, NTGridGlyph glyph, Rectangle box, Color color, bool rightToLeft)
    {
        if (glyph == NTGridGlyph.None || box.Width <= 0 || box.Height <= 0)
        {
            return;
        }

        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            switch (glyph)
            {
                case NTGridGlyph.CurrentRow:
                    DrawChevron(g, box, 3, 4, color, rightToLeft);
                    break;
                case NTGridGlyph.NewRow:
                    DrawPlus(g, box, 5.5f, 4.5f, color, rightToLeft);
                    break;
                case NTGridGlyph.CurrentNewRow:
                    DrawChevron(g, box, 0.75f, 3.5f, color, rightToLeft);
                    DrawPlus(g, box, 10.5f, 3.5f, color, rightToLeft);
                    break;
                case NTGridGlyph.EditedRow:
                    DrawPencil(g, box, color, rightToLeft);
                    break;
            }
        }
        finally
        {
            g.SmoothingMode = smoothing;
        }
    }

    /// <summary>Draws the error icon of rows and cells: an exclamation mark in a circle of the error color of the theme.</summary>
    internal static void DrawError(Graphics g, Rectangle box)
    {
        Color back = NTTheme.Get("ToolTip.ErrorIcon");
        Color mark = back.GetBrightness() > 0.75f ? Color.Black : Color.White;
        float size = Math.Min(box.Width, box.Height);
        float unit = size / DesignHeight;
        RectangleF circle = new(box.X + ((box.Width - size) / 2), box.Y + ((box.Height - size) / 2), size, size);

        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            g.FillEllipse(NTThemeBrushes.Brush(back), circle);
        }
        finally
        {
            g.SmoothingMode = smoothing;
        }

        float left = circle.X + (5 * unit);
        NTPixelGrid.FillSnapped(g, NTThemeBrushes.Brush(mark), new RectangleF(left, circle.Y + (2 * unit), unit, 4.5f * unit));
        NTPixelGrid.FillSnapped(g, NTThemeBrushes.Brush(mark), new RectangleF(left, circle.Y + (8 * unit), unit, unit));
    }

    /// <summary>A plus on whole device pixels, centered at <paramref name="x"/> in the box: sharp at every scale.</summary>
    private static void DrawPlus(Graphics g, Rectangle box, float x, float radius, Color color, bool rightToLeft)
    {
        PointF center = Map(box, x, DesignHeight / 2, rightToLeft);
        float unit = box.Height / DesignHeight;
        NTPixelGrid grid = NTPixelGrid.Of(g);
        int stroke = grid.StrokePixels(1.3f * unit);
        int arm = Math.Max(1, (int)NTPixelGrid.Round((radius - 0.5f) * unit * grid.Scale));
        float left = NTPixelGrid.Round(grid.ToDeviceX(center.X) - (stroke / 2f));
        float top = NTPixelGrid.Round(grid.ToDeviceY(center.Y) - (stroke / 2f));
        Brush brush = NTThemeBrushes.Brush(color);
        grid.FillDevice(g, brush, new RectangleF(left - arm, top, stroke + (2 * arm), stroke));

        // In two parts: a translucent color is not drawn twice at the center.
        grid.FillDevice(g, brush, new RectangleF(left, top - arm, stroke, arm));
        grid.FillDevice(g, brush, new RectangleF(left, top + stroke, stroke, arm));
    }

    private static void DrawChevron(Graphics g, Rectangle box, float x, float height, Color color, bool rightToLeft)
    {
        const float Middle = DesignHeight / 2;
        using Pen pen = CreatePen(box, color, 1.3f);
        g.DrawLines(pen, new[]
        {
            Map(box, x, Middle - height, rightToLeft),
            Map(box, x + height, Middle, rightToLeft),
            Map(box, x, Middle + height, rightToLeft)
        });
    }

    private static void DrawPencil(Graphics g, Rectangle box, Color color, bool rightToLeft)
    {
        using Pen pen = CreatePen(box, color, 1);
        g.DrawPolygon(pen, new[]
        {
            Map(box, 1, 10.25f, rightToLeft),
            Map(box, 1.7f, 7.4f, rightToLeft),
            Map(box, 8.1f, 1, rightToLeft),
            Map(box, 10.3f, 3.2f, rightToLeft),
            Map(box, 3.9f, 9.6f, rightToLeft)
        });
        g.DrawLine(pen, Map(box, 6.5f, 2.6f, rightToLeft), Map(box, 8.7f, 4.8f, rightToLeft));
    }

    private static Pen CreatePen(Rectangle box, Color color, float width)
        => new(color, width * box.Height / DesignHeight) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

    private static PointF Map(Rectangle box, float x, float y, bool rightToLeft)
    {
        float offset = x * box.Width / DesignWidth;
        return new PointF(rightToLeft ? box.Right - offset : box.X + offset, box.Y + (y * box.Height / DesignHeight));
    }
}
