// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

/// <summary>
///  Draws the pictograms of <see cref="NTGlyph"/> (from <see cref="NTGlyph.First"/> on): line icons designed on a grid
///  of 16 × 16 pixels. The strokes are a whole number of device pixels and their positions are rounded to device pixels,
///  so horizontal and vertical lines are sharp at every scale.
/// </summary>
internal readonly ref struct NTIconPainter
{
    private const float DesignSize = 16;

    private readonly Graphics _g;
    private readonly NTPixelGrid _grid;
    private readonly Pen _pen;
    private readonly float _left;   // the box, in device pixels
    private readonly float _top;
    private readonly float _width;
    private readonly float _unit;   // device pixels per design pixel
    private readonly int _stroke;
    private readonly bool _mirrored;

    private NTIconPainter(Graphics g, Rectangle box, Pen pen, float thickness, bool mirrored)
    {
        _g = g;
        _grid = NTPixelGrid.Of(g);
        _pen = pen;
        _mirrored = mirrored;
        _stroke = _grid.StrokePixels(thickness);
        _pen.Width = _grid.Length(_stroke);
        Rectangle device = _grid.ToDevice(box);
        _left = device.X;
        _top = device.Y;
        _width = device.Width;
        _unit = device.Height / DesignSize;
    }

    /// <summary>Draws <paramref name="glyph"/>; <paramref name="pen"/> has its color, with round caps and joins.</summary>
    internal static void Draw(Graphics g, NTGlyph glyph, Rectangle box, Color color, Pen pen, float thickness, bool mirrored)
    {
        NTIconPainter icon = new(g, box, pen, thickness, mirrored);
        switch (glyph)
        {
            case NTGlyph.First:
                icon.Lines(3.5f, 3.5f, 3.5f, 12.5f);
                icon.Lines(11.5f, 3.5f, 7, 8, 11.5f, 12.5f);
                break;
            case NTGlyph.Last:
                icon.Lines(12.5f, 3.5f, 12.5f, 12.5f);
                icon.Lines(4.5f, 3.5f, 9, 8, 4.5f, 12.5f);
                break;
            case NTGlyph.Trash:
                icon.Lines(2.5f, 3.5f, 13.5f, 3.5f);
                icon.Lines(5.5f, 3.5f, 5.5f, 1.5f, 10.5f, 1.5f, 10.5f, 3.5f);
                icon.Lines(3.5f, 3.5f, 4.5f, 14.5f, 11.5f, 14.5f, 12.5f, 3.5f);
                icon.Lines(6.5f, 6.5f, 6.5f, 11.5f);
                icon.Lines(9.5f, 6.5f, 9.5f, 11.5f);
                break;
            case NTGlyph.Pencil:
                icon.Polygon(1.5f, 14.5f, 2.5f, 10.5f, 11, 2, 14, 5, 5.5f, 13.5f);
                icon.Lines(9, 4, 12, 7);
                break;
            case NTGlyph.Printer:
                icon.Lines(4.5f, 5.5f, 4.5f, 1.5f, 11.5f, 1.5f, 11.5f, 5.5f);
                icon.Lines(4.5f, 11.5f, 1.5f, 11.5f, 1.5f, 5.5f, 14.5f, 5.5f, 14.5f, 11.5f, 11.5f, 11.5f);
                icon.Rectangle(4.5f, 9.5f, 11.5f, 14.5f);
                break;
            case NTGlyph.Magnifier:
                icon.Ellipse(1.5f, 1.5f, 10.5f, 10.5f);
                icon.Lines(9.3f, 9.3f, 14.5f, 14.5f);
                break;
            case NTGlyph.Page:
                icon.Rectangle(3.5f, 1.5f, 12.5f, 14.5f);
                icon.Lines(5.5f, 5.5f, 10.5f, 5.5f);
                icon.Lines(5.5f, 8.5f, 10.5f, 8.5f);
                icon.Lines(5.5f, 11.5f, 8.5f, 11.5f);
                break;
            case NTGlyph.PagesTwo:
                icon.Pages(columns: 2, rows: 1, 1.5f, 3.5f, 5, 9, 8);
                break;
            case NTGlyph.PagesThree:
                icon.Pages(columns: 3, rows: 1, 0.5f, 4.5f, 3, 7, 6);
                break;
            case NTGlyph.PagesFour:
                icon.Pages(columns: 2, rows: 2, 2.5f, 1.5f, 4, 5, 7);
                break;
            case NTGlyph.PagesSix:
                icon.Pages(columns: 3, rows: 2, 0.5f, 2.5f, 3, 4, 6);
                break;
            case NTGlyph.Categorized:
                icon.Rectangle(1.5f, 1.5f, 5.5f, 5.5f);
                icon.Lines(8.5f, 3.5f, 14.5f, 3.5f);
                icon.Lines(8.5f, 6.5f, 12.5f, 6.5f);
                icon.Rectangle(1.5f, 9.5f, 5.5f, 13.5f);
                icon.Lines(8.5f, 11.5f, 14.5f, 11.5f);
                icon.Lines(8.5f, 14.5f, 12.5f, 14.5f);
                break;
            case NTGlyph.Alphabetical:
                icon.Lines(1.5f, 6.5f, 4, 1.5f, 6.5f, 6.5f);
                icon.Lines(2.5f, 4.5f, 5.5f, 4.5f);
                icon.Lines(1.5f, 9.5f, 6.5f, 9.5f, 1.5f, 14.5f, 6.5f, 14.5f);
                icon.Lines(11.5f, 1.5f, 11.5f, 14.5f);
                icon.Lines(8.5f, 11.5f, 11.5f, 14.5f, 14.5f, 11.5f);
                break;
            case NTGlyph.PropertyPage:
                icon.Rectangle(1.5f, 2.5f, 14.5f, 13.5f);
                icon.Lines(1.5f, 5.5f, 14.5f, 5.5f);
                icon.Lines(4.5f, 8.5f, 6.5f, 8.5f);
                icon.Lines(9.5f, 8.5f, 11.5f, 8.5f);
                icon.Lines(4.5f, 10.5f, 6.5f, 10.5f);
                icon.Lines(9.5f, 10.5f, 11.5f, 10.5f);
                break;
            case NTGlyph.PropertyList:
                icon.Rectangle(1.5f, 2.5f, 14.5f, 13.5f);
                icon.Lines(6.5f, 2.5f, 6.5f, 13.5f);
                icon.Lines(1.5f, 6.5f, 14.5f, 6.5f);
                icon.Lines(1.5f, 9.5f, 14.5f, 9.5f);
                break;
            case NTGlyph.Lightning:
                icon.Polygon(9.5f, 1.5f, 3.5f, 9, 7.5f, 9, 6.5f, 14.5f, 12.5f, 6.5f, 8.5f, 6.5f);
                break;
            case NTGlyph.Picture:
                icon.Rectangle(1.5f, 2.5f, 14.5f, 13.5f);
                icon.Ellipse(9.5f, 4.5f, 11.5f, 6.5f);
                icon.Lines(1.5f, 11.5f, 5.5f, 7.5f, 11.5f, 13.5f);
                break;
            case NTGlyph.PictureError:
                icon.Rectangle(1.5f, 2.5f, 14.5f, 13.5f);
                icon.Lines(5.5f, 5.5f, 10.5f, 10.5f);
                icon.Lines(5.5f, 10.5f, 10.5f, 5.5f);
                break;
            case NTGlyph.ErrorCircle:
                DrawErrorCircle(g, box, color);
                break;
            case NTGlyph.OverflowDown:
                icon.Lines(2.5f, 1.5f, 13.5f, 1.5f);
                icon.Lines(2.5f, 7.5f, 8, 13, 13.5f, 7.5f);
                break;
            case NTGlyph.OverflowRight:
                icon.Lines(1.5f, 2.5f, 1.5f, 13.5f);
                icon.Lines(7.5f, 2.5f, 13, 8, 7.5f, 13.5f);
                break;
            case NTGlyph.SizeGripLines:
                DrawSizeGripLines(g, box, pen, mirrored);
                break;
        }
    }

    /// <summary>An exclamation mark in a filled circle.</summary>
    private static void DrawErrorCircle(Graphics g, Rectangle box, Color color)
    {
        // Designed on 11 pixels, the height of the error icon of the cells of DataGridView.
        Color mark = color.GetBrightness() > 0.75f ? Color.Black : Color.White;
        float size = Math.Min(box.Width, box.Height);
        float unit = size / 11;
        RectangleF circle = new(box.X + ((box.Width - size) / 2), box.Y + ((box.Height - size) / 2), size, size);
        g.FillEllipse(NTThemeBrushes.Brush(color), circle);

        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.None;
        float left = circle.X + (5 * unit);
        NTPixelGrid.FillSnapped(g, NTThemeBrushes.Brush(mark), new RectangleF(left, circle.Y + (2 * unit), unit, 4.5f * unit));
        NTPixelGrid.FillSnapped(g, NTThemeBrushes.Brush(mark), new RectangleF(left, circle.Y + (8 * unit), unit, unit));
        g.SmoothingMode = smoothing;
    }

    /// <summary>Two diagonal lines in the bottom right corner (bottom left when mirrored), whatever the size of the box.</summary>
    private static void DrawSizeGripLines(Graphics g, Rectangle box, Pen pen, bool mirrored)
    {
        foreach (int length in (ReadOnlySpan<int>)[8, 4])
        {
            float corner = mirrored ? box.Left + 3 : box.Right - 4;
            float end = mirrored ? corner + length : corner - length;
            g.DrawLine(pen, corner, box.Bottom - 4 - length, end, box.Bottom - 4);
        }
    }

    /// <summary>A grid of pages: the first one at (x, y), <paramref name="step"/> pixels from one to the next.</summary>
    private void Pages(int columns, int rows, float x, float y, float width, float height, float step)
    {
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                float left = x + (column * step);
                float top = y + (row * (height + (step - width)));
                Rectangle(left, top, left + width, top + height);
            }
        }
    }

    private void Rectangle(float left, float top, float right, float bottom) => Polygon(left, top, right, top, right, bottom, left, bottom);

    private void Lines(params ReadOnlySpan<float> coordinates) => _g.DrawLines(_pen, Map(coordinates));

    private void Polygon(params ReadOnlySpan<float> coordinates) => _g.DrawPolygon(_pen, Map(coordinates));

    private void Ellipse(float left, float top, float right, float bottom)
    {
        PointF a = Map(left, top), b = Map(right, bottom);
        _g.DrawEllipse(_pen, Math.Min(a.X, b.X), a.Y, Math.Abs(b.X - a.X), b.Y - a.Y);
    }

    private PointF[] Map(ReadOnlySpan<float> coordinates)
    {
        PointF[] points = new PointF[coordinates.Length / 2];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = Map(coordinates[2 * i], coordinates[(2 * i) + 1]);
        }

        return points;
    }

    /// <summary>
    ///  The logical point of a design point. The edge of the stroke is rounded to a device pixel; pens are centered on
    ///  the pixel centers, which are at whole coordinates.
    /// </summary>
    private PointF Map(float x, float y)
    {
        float half = _stroke / 2f;
        float dx = NTPixelGrid.Round((x * _unit) - half) + half;
        float dy = NTPixelGrid.Round((y * _unit) - half) + half;
        return _grid.FromDevice((_mirrored ? _left + _width - dx : _left + dx) - 0.5f, _top + dy - 0.5f);
    }
}
