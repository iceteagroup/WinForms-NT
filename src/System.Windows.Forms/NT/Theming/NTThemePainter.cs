// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace System.Windows.Forms;

/// <summary>
///  Draws <see cref="NTPartStyle"/> records: generic primitives (shapes with fill and border, glyphs, 9-slice images)
///  driven by the theme data. Nothing here knows about specific controls.
/// </summary>
internal static class NTThemePainter
{
    private static readonly Dictionary<string, Bitmap?> s_images = [];

    /// <summary>Draws <paramref name="style"/> in <paramref name="bounds"/>.</summary>
    internal static void Draw(Graphics g, NTThemeDefinition theme, NTPartStyle style, Rectangle bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        Rectangle r = GetShapeBounds(style, bounds);
        if (r.Width > 0 && r.Height > 0)
        {
            DrawShape(g, theme, style, r);
            if (style.Image is { Length: > 0 } image && LoadImage(theme.ResolveImage(image)) is { } bitmap)
            {
                DrawNineSlice(g, bitmap, r, style.ImageMargins ?? Padding.Empty);
            }

            if (style.Glyph is { } glyph and not NTGlyph.None)
            {
                Rectangle box = style.GlyphSize is > 0 and int size
                    ? new Rectangle(r.X + (r.Width - size) / 2, r.Y + (r.Height - size) / 2, size, size)
                    : r;
                DrawGlyph(g, glyph, box, theme.ParseColor(style.GlyphColor) ?? theme.GetColor("ControlText", Color.Black), style.GlyphThickness ?? 1f);
            }
        }

        if (style.Layers is { } layers)
        {
            foreach (NTPartStyle layer in layers)
            {
                Draw(g, theme, layer, bounds);
            }
        }
    }

    /// <summary>The rectangle the shape is drawn in: the bounds less the inset, or the fixed size centered.</summary>
    internal static Rectangle GetShapeBounds(NTPartStyle style, Rectangle bounds)
    {
        Rectangle r = bounds;
        if (style.Inset is { } inset)
        {
            r = new Rectangle(r.X + inset.Left, r.Y + inset.Top, r.Width - inset.Horizontal, r.Height - inset.Vertical);
        }

        if (style.FixedSize == true && style.Size is { } size)
        {
            r = new Rectangle(r.X + (r.Width - size.Width) / 2, r.Y + (r.Height - size.Height) / 2, size.Width, size.Height);
        }

        return r;
    }

    /// <summary>The outline of the shape, for regions and hit testing.</summary>
    internal static GraphicsPath? GetShapePath(NTPartStyle style, Rectangle r)
    {
        NTShape shape = style.Shape ?? NTShape.Rectangle;
        int radius = style.Radius ?? 0;
        switch (shape)
        {
            case NTShape.Ellipse:
                {
                    GraphicsPath path = new();
                    path.AddEllipse(r);
                    return path;
                }

            case NTShape.PointerUp or NTShape.PointerDown or NTShape.PointerLeft or NTShape.PointerRight:
                {
                    GraphicsPath path = new();
                    path.AddPolygon(PointerPolygon(shape, r));
                    return path;
                }

            case NTShape.Rectangle when radius > 0:
                return CreateRoundedRectangle(r, radius);
            default:
                return null;
        }
    }

    private static void DrawShape(Graphics g, NTThemeDefinition theme, NTPartStyle style, Rectangle r)
    {
        NTShape shape = style.Shape ?? NTShape.Rectangle;
        if (shape == NTShape.None)
        {
            return;
        }

        Color? fill = theme.ParseColor(style.Fill);
        Color? fillEnd = theme.ParseColor(style.FillEnd);
        Color? border = theme.ParseColor(style.Border);
        int borderWidth = border is null ? 0 : style.BorderWidth ?? 1;
        int radius = style.Radius ?? 0;
        NTSides sides = style.BorderSides ?? NTSides.All;

        if (style.Shadows is { Count: > 0 } shadows && shape is NTShape.Rectangle or NTShape.Ellipse)
        {
            DrawShadowedShape(g, theme, style, r, shadows);
            return;
        }

        if (shape == NTShape.Rectangle && radius <= 0)
        {
            // Crisp, pixel-aligned rectangles (what uxtheme bitmaps look like).
            if (fill is { } f && f.A > 0)
            {
                // On the same whole device pixels as the border below: unsnapped, the fill spilled half a pixel
                // outside the border at fractional scales (a light line outside one side of buttons at 125 %).
                using Brush brush = CreateFill(f, fillEnd, r, style.FillAngle);
                NTPixelGrid.FillSnapped(g, brush, r);
            }

            if (style.EdgeStyle is { } edge and not NTEdgeStyle.Flat)
            {
                // Classic 3D borders (DrawEdge with BF_RECT).
                int edgeFlags = edge switch
                {
                    NTEdgeStyle.Raised3D => 0x5,
                    NTEdgeStyle.Sunken3D => 0xA,
                    NTEdgeStyle.Etched => 0x6,
                    _ => 0x9,
                };

                NTClassic.DrawEdge(g, r, edgeFlags, 0xF);
            }
            else if (border is { } b && b.A > 0 && borderWidth > 0)
            {
                // On whole device pixels: at a fractional scale a 1 pixel band at an integer position covers one or two
                // pixel rows depending on the position (a check box with a 2 pixel left edge and a 1 pixel right edge).
                using SolidBrush brush = new(b);
                NTPixelGrid grid = NTPixelGrid.Of(g);
                RectangleF d = grid.ToDeviceByCenters(r);
                int w = grid.ControlStrokePixels(borderWidth);
                float bw = Math.Min(w, d.Width), bh = Math.Min(w, d.Height);
                if ((sides & NTSides.Top) != 0)
                {
                    grid.FillDevice(g, brush, new RectangleF(d.X, d.Y, d.Width, bh));
                }

                if ((sides & NTSides.Bottom) != 0)
                {
                    grid.FillDevice(g, brush, new RectangleF(d.X, d.Bottom - bh, d.Width, bh));
                }

                if ((sides & NTSides.Left) != 0)
                {
                    grid.FillDevice(g, brush, new RectangleF(d.X, d.Y, bw, d.Height));
                }

                if ((sides & NTSides.Right) != 0)
                {
                    grid.FillDevice(g, brush, new RectangleF(d.Right - bw, d.Y, bw, d.Height));
                }
            }

            return;
        }

        SmoothingMode smoothing = g.SmoothingMode;
        PixelOffsetMode pixelOffset = g.PixelOffsetMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        try
        {
            if (fill is { } f && f.A > 0)
            {
                using GraphicsPath? path = GetShapePath(style, r);
                using Brush brush = CreateFill(f, fillEnd, r, style.FillAngle);
                if (path is null)
                {
                    g.FillRectangle(brush, r);
                }
                else
                {
                    g.FillPath(brush, path);
                }
            }

            if (border is { } b && b.A > 0 && borderWidth > 0)
            {
                // The pen is centered on the outline: draw it half a width inside so that it stays in the bounds.
                float half = borderWidth / 2f;
                RectangleF inner = new(r.X + half, r.Y + half, r.Width - borderWidth, r.Height - borderWidth);
                using Pen pen = new(b, borderWidth);
                switch (shape)
                {
                    case NTShape.Ellipse:
                        g.DrawEllipse(pen, inner);
                        break;
                    case NTShape.Rectangle:
                        {
                            using GraphicsPath path = CreateRoundedRectangle(inner, Math.Max(0, radius - half));
                            g.DrawPath(pen, path);
                            break;
                        }

                    default:
                        g.DrawPolygon(pen, PointerPolygon(shape, inner));
                        break;
                }
            }
        }
        finally
        {
            g.SmoothingMode = smoothing;
            g.PixelOffsetMode = pixelOffset;
        }
    }

    /// <summary>A shape with soft shadows: the outer ones, the fill, the inner ones over it, then the border.</summary>
    private static void DrawShadowedShape(Graphics g, NTThemeDefinition theme, NTPartStyle style, Rectangle r, IReadOnlyList<NTShadow> shadows)
    {
        float radius = style.Shape == NTShape.Ellipse ? Math.Min(r.Width, r.Height) / 2f : style.Radius ?? 0;
        NTSoftShadow.Draw(g, theme, shadows, r, radius, inner: false);
        DrawShape(g, theme, style.MergeWith(new NTPartStyle { Shadows = [], Border = string.Empty }), r);
        NTSoftShadow.Draw(g, theme, shadows, r, radius, inner: true);
        if (!string.IsNullOrEmpty(style.Border))
        {
            DrawShape(g, theme, style.MergeWith(new NTPartStyle { Shadows = [], Fill = string.Empty }), r);
        }
    }

    private static Brush CreateFill(Color fill, Color? fillEnd, Rectangle r, float? angle)
        => fillEnd is { } end && end != fill && r.Height > 0 && r.Width > 0
            ? new LinearGradientBrush(Rectangle.Inflate(r, 1, 1), fill, end, angle ?? 90f)
            : new SolidBrush(fill);

    internal static GraphicsPath CreateRoundedRectangle(RectangleF r, float radius)
    {
        GraphicsPath path = new();
        if (radius <= 0.5f)
        {
            path.AddRectangle(r);
            return path;
        }

        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d < 1)
        {
            // Tiny or empty rectangles (a 1x1 control, an inset larger than the bounds): arcs need a positive size.
            if (r.Width > 0 && r.Height > 0)
            {
                path.AddRectangle(r);
            }

            return path;
        }

        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>A rectangle ending in a point on one side (the pointer is a third of the length).</summary>
    private static PointF[] PointerPolygon(NTShape shape, RectangleF r)
    {
        float l = r.Left, t = r.Top, rt = r.Right, b = r.Bottom;
        float cx = (l + rt) / 2, cy = (t + b) / 2;
        switch (shape)
        {
            case NTShape.PointerDown:
                {
                    float p = b - r.Width / 2;
                    return [new(l, t), new(rt, t), new(rt, p), new(cx, b), new(l, p)];
                }

            case NTShape.PointerUp:
                {
                    float p = t + r.Width / 2;
                    return [new(cx, t), new(rt, p), new(rt, b), new(l, b), new(l, p)];
                }

            case NTShape.PointerRight:
                {
                    float p = rt - r.Height / 2;
                    return [new(l, t), new(p, t), new(rt, cy), new(p, b), new(l, b)];
                }

            default:
                {
                    float p = l + r.Height / 2;
                    return [new(l, cy), new(p, t), new(rt, t), new(rt, b), new(p, b)];
                }
        }
    }

    // -------------------------------------------------------------------------------------------------------------
    // Glyphs
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>Draws <paramref name="glyph"/>; <paramref name="mirrored"/> flips it horizontally (right to left).</summary>
    internal static void DrawGlyph(Graphics g, NTGlyph glyph, Rectangle box, Color color, float thickness = 1f, bool mirrored = false)
    {
        if (box.Width <= 0 || box.Height <= 0 || color.A == 0)
        {
            return;
        }

        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            using Pen pen = new(color, thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            using SolidBrush brush = new(color);
            float x = box.X, y = box.Y, w = box.Width, h = box.Height;
            if (mirrored)
            {
                glyph = glyph switch
                {
                    NTGlyph.ArrowLeft => NTGlyph.ArrowRight,
                    NTGlyph.ArrowRight => NTGlyph.ArrowLeft,
                    NTGlyph.ChevronLeft => NTGlyph.ChevronRight,
                    NTGlyph.ChevronRight => NTGlyph.ChevronLeft,
                    _ => glyph
                };
            }

            switch (glyph)
            {
                case NTGlyph.Check:
                    pen.StartCap = pen.EndCap = LineCap.Flat;
                    pen.LineJoin = LineJoin.Miter;
                    g.DrawLines(pen, new PointF[] { new(x + w * 0.16f, y + h * 0.52f), new(x + w * 0.4f, y + h * 0.76f), new(x + w * 0.86f, y + h * 0.26f) });
                    break;
                case NTGlyph.Dash:
                    g.FillRectangle(brush, new RectangleF(x + w * 0.25f, y + h / 2f - thickness / 2f, w * 0.5f, thickness));
                    break;
                case NTGlyph.Square:
                    g.SmoothingMode = SmoothingMode.None;
                    g.FillRectangle(brush, box);
                    break;
                case NTGlyph.Dot:
                    g.FillEllipse(brush, new RectangleF(x, y, w, h));
                    break;
                case NTGlyph.ArrowUp or NTGlyph.ArrowDown or NTGlyph.ArrowLeft or NTGlyph.ArrowRight:
                    g.FillPolygon(brush, ArrowPolygon(glyph, box));
                    break;
                case NTGlyph.ChevronUp or NTGlyph.ChevronDown or NTGlyph.ChevronLeft or NTGlyph.ChevronRight:
                    g.DrawLines(pen, ChevronPoints(glyph, box));
                    break;
                case NTGlyph.Close:
                    NTClassic.DrawCaptionGlyph(g, box, CaptionButton.Close, color, thickness);
                    break;
                case NTGlyph.Minimize:
                    NTClassic.DrawCaptionGlyph(g, box, CaptionButton.Minimize, color, thickness);
                    break;
                case NTGlyph.Maximize:
                    NTClassic.DrawCaptionGlyph(g, box, CaptionButton.Maximize, color, thickness);
                    break;
                case NTGlyph.Restore:
                    NTClassic.DrawCaptionGlyph(g, box, CaptionButton.Restore, color, thickness);
                    break;
                case NTGlyph.Help:
                    NTClassic.DrawCaptionGlyph(g, box, CaptionButton.Help, color, thickness);
                    break;
                case NTGlyph.Plus:
                    g.DrawLine(pen, x + w * 0.2f, y + h / 2f, x + w * 0.8f, y + h / 2f);
                    g.DrawLine(pen, x + w / 2f, y + h * 0.2f, x + w / 2f, y + h * 0.8f);
                    break;
                case NTGlyph.Minus:
                    g.DrawLine(pen, x + w * 0.2f, y + h / 2f, x + w * 0.8f, y + h / 2f);
                    break;
                case NTGlyph.SizeGrip:
                    g.SmoothingMode = SmoothingMode.None;
                    for (int row = 0; row < 3; row++)
                    {
                        for (int col = 2 - row; col < 3; col++)
                        {
                            g.FillRectangle(brush, box.Right - 4 * (3 - col) + 1, box.Bottom - 4 * (3 - row) + 1, 2, 2);
                        }
                    }

                    break;
                case NTGlyph.GripperHorizontal or NTGlyph.GripperVertical:
                    {
                        g.SmoothingMode = SmoothingMode.None;
                        bool horizontal = glyph == NTGlyph.GripperHorizontal;
                        int length = horizontal ? box.Width : box.Height;
                        for (int i = 0; i + 2 <= length; i += 3)
                        {
                            Rectangle dot = horizontal
                                ? new Rectangle(box.X + i, box.Y + (box.Height - 2) / 2, 2, 2)
                                : new Rectangle(box.X + (box.Width - 2) / 2, box.Y + i, 2, 2);
                            g.FillRectangle(brush, dot);
                        }

                        break;
                    }

                case NTGlyph.Ticks:
                    g.SmoothingMode = SmoothingMode.None;
                    if (box.Width >= box.Height)
                    {
                        g.FillRectangle(brush, box.X, box.Y + box.Height / 2, box.Width, 1);
                    }
                    else
                    {
                        g.FillRectangle(brush, box.X + box.Width / 2, box.Y, 1, box.Height);
                    }

                    break;
                case >= NTGlyph.First:
                    NTIconPainter.Draw(g, glyph, box, color, pen, thickness, mirrored);
                    break;
            }
        }
        finally
        {
            g.SmoothingMode = smoothing;
        }
    }

    private static PointF[] ArrowPolygon(NTGlyph glyph, Rectangle r)
    {
        // A triangle as wide as the box (or twice as wide as high for up/down), centered.
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
        bool vertical = glyph is NTGlyph.ArrowUp or NTGlyph.ArrowDown;
        float half = (vertical ? Math.Min(r.Width, r.Height * 2) : Math.Min(r.Height, r.Width * 2)) / 2f;
        float depth = half;
        return glyph switch
        {
            NTGlyph.ArrowUp => [new(cx - half, cy + depth / 2), new(cx + half, cy + depth / 2), new(cx, cy - depth / 2)],
            NTGlyph.ArrowDown => [new(cx - half, cy - depth / 2), new(cx + half, cy - depth / 2), new(cx, cy + depth / 2)],
            NTGlyph.ArrowLeft => [new(cx + depth / 2, cy - half), new(cx + depth / 2, cy + half), new(cx - depth / 2, cy)],
            _ => [new(cx - depth / 2, cy - half), new(cx - depth / 2, cy + half), new(cx + depth / 2, cy)],
        };
    }

    private static PointF[] ChevronPoints(NTGlyph glyph, Rectangle r)
    {
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
        bool vertical = glyph is NTGlyph.ChevronUp or NTGlyph.ChevronDown;
        float half = (vertical ? r.Width : r.Height) / 2f;
        float depth = Math.Min(half, (vertical ? r.Height : r.Width) / 2f);
        return glyph switch
        {
            NTGlyph.ChevronUp => [new(cx - half, cy + depth / 2), new(cx, cy - depth / 2), new(cx + half, cy + depth / 2)],
            NTGlyph.ChevronDown => [new(cx - half, cy - depth / 2), new(cx, cy + depth / 2), new(cx + half, cy - depth / 2)],
            NTGlyph.ChevronLeft => [new(cx + depth / 2, cy - half), new(cx - depth / 2, cy), new(cx + depth / 2, cy + half)],
            _ => [new(cx - depth / 2, cy - half), new(cx + depth / 2, cy), new(cx - depth / 2, cy + half)],
        };
    }

    // -------------------------------------------------------------------------------------------------------------
    // Images
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>Decodes a base64 encoded image (PNG, BMP...) of a theme. Decoded images are cached.</summary>
    internal static Bitmap? LoadImage(string data)
    {
        lock (s_images)
        {
            if (s_images.TryGetValue(data, out Bitmap? cached))
            {
                return cached;
            }

            Bitmap? bitmap = null;
            try
            {
                string base64 = data.StartsWith("data:", StringComparison.Ordinal) ? data[(data.IndexOf(',') + 1)..] : data;
                using MemoryStream stream = new(Convert.FromBase64String(base64));
                using Bitmap decoded = new(stream);
                bitmap = new Bitmap(decoded.Width, decoded.Height, PixelFormat.Format32bppArgb);
                using Graphics g = Graphics.FromImage(bitmap);
                g.DrawImage(decoded, 0, 0, decoded.Width, decoded.Height);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or IOException)
            {
                bitmap = null;
            }

            s_images[data] = bitmap;
            return bitmap;
        }
    }

    /// <summary>Stretches <paramref name="image"/> into <paramref name="r"/> keeping the corners (9-slice).</summary>
    internal static void DrawNineSlice(Graphics g, Bitmap image, Rectangle r, Padding margins)
    {
        int l = margins.Left, t = margins.Top, rt = margins.Right, b = margins.Bottom;
        if (l + rt > image.Width || t + b > image.Height || (l | t | rt | b) == 0)
        {
            g.DrawImage(image, r);
            return;
        }

        int[] sx = [0, l, image.Width - rt, image.Width];
        int[] sy = [0, t, image.Height - b, image.Height];
        int[] dx = [r.X, r.X + l, r.Right - rt, r.Right];
        int[] dy = [r.Y, r.Y + t, r.Bottom - b, r.Bottom];
        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 3; col++)
            {
                Rectangle source = Rectangle.FromLTRB(sx[col], sy[row], sx[col + 1], sy[row + 1]);
                Rectangle dest = Rectangle.FromLTRB(dx[col], dy[row], dx[col + 1], dy[row + 1]);
                if (source.Width > 0 && source.Height > 0 && dest.Width > 0 && dest.Height > 0)
                {
                    g.DrawImage(image, dest, source, GraphicsUnit.Pixel);
                }
            }
        }
    }
}
