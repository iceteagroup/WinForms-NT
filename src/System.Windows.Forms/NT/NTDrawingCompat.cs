// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace System.Windows.Forms;

/// <summary>
///  System.Drawing APIs that Windows Forms code uses (added to System.Drawing.Common in .NET 8/9) and that
///  System.Drawing.Managed does not provide yet. When SDM adds them, the instance methods take precedence over these
///  extension methods and this file can be reduced.
/// </summary>
internal static class NTDrawingCompat
{
    internal static ColorMatrix CreateColorMatrix(ReadOnlySpan<float> values)
    {
        if (values.Length != 25)
        {
            throw new ArgumentException(null, nameof(values));
        }

        float[][] matrix = new float[5][];
        for (int i = 0; i < 5; i++)
        {
            matrix[i] = values.Slice(i * 5, 5).ToArray();
        }

        return new ColorMatrix(matrix);
    }

    internal static void SetRemapTable(this ImageAttributes attributes, ColorAdjustType type, ReadOnlySpan<(Color OldColor, Color NewColor)> map)
    {
        ColorMap[] colorMap = new ColorMap[map.Length];
        for (int i = 0; i < map.Length; i++)
        {
            colorMap[i] = new ColorMap { OldColor = map[i].OldColor, NewColor = map[i].NewColor };
        }

        attributes.SetRemapTable(colorMap, type);
    }

    internal static void DrawImage(
        this Graphics graphics,
        Image image,
        Rectangle destRect,
        int srcX,
        int srcY,
        int srcWidth,
        int srcHeight,
        GraphicsUnit srcUnit,
        ImageAttributes? imageAttrs,
        Delegate? callback,
        IntPtr callbackData)
        => graphics.DrawImage(image, destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttrs);

    internal static void FillRoundedRectangle(this Graphics graphics, Brush brush, Rectangle rect, Size radius)
    {
        using GraphicsPath path = CreateRoundedRectangle(rect, radius);
        graphics.FillPath(brush, path);
    }

    internal static void DrawRoundedRectangle(this Graphics graphics, Pen pen, Rectangle rect, Size radius)
    {
        using GraphicsPath path = CreateRoundedRectangle(rect, radius);
        graphics.DrawPath(pen, path);
    }

    internal static void FillRoundedRectangle(this Graphics graphics, Brush brush, RectangleF rect, SizeF radius)
    {
        using GraphicsPath path = CreateRoundedRectangle(rect, radius);
        graphics.FillPath(brush, path);
    }

    internal static void DrawRoundedRectangle(this Graphics graphics, Pen pen, RectangleF rect, SizeF radius)
    {
        using GraphicsPath path = CreateRoundedRectangle(rect, radius);
        graphics.DrawPath(pen, path);
    }

    internal static GraphicsPath CreateRoundedRectangle(RectangleF rect, SizeF radius)
    {
        GraphicsPath path = new();
        float w = Math.Min(radius.Width * 2, rect.Width);
        float h = Math.Min(radius.Height * 2, rect.Height);
        if (w <= 0 || h <= 0)
        {
            path.AddRectangle(rect);
            return path;
        }

        path.AddArc(rect.X, rect.Y, w, h, 180, 90);
        path.AddArc(rect.Right - w, rect.Y, w, h, 270, 90);
        path.AddArc(rect.Right - w, rect.Bottom - h, w, h, 0, 90);
        path.AddArc(rect.X, rect.Bottom - h, w, h, 90, 90);
        path.CloseFigure();
        return path;
    }
}
