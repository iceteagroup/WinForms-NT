// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

/// <summary>Kinds of frame controls (the DFC_* values of DrawFrameControl).</summary>
internal enum DFC_TYPE : uint
{
    DFC_CAPTION = 1,
    DFC_MENU = 2,
    DFC_SCROLL = 3,
    DFC_BUTTON = 4,
    DFC_POPUPMENU = 5,
}

/// <summary>States and parts of frame controls (the DFCS_* values of DrawFrameControl).</summary>
[Flags]
internal enum DFCS_STATE : uint
{
    DFCS_CAPTIONCLOSE = 0x0,
    DFCS_CAPTIONMIN = 0x1,
    DFCS_CAPTIONMAX = 0x2,
    DFCS_CAPTIONRESTORE = 0x3,
    DFCS_CAPTIONHELP = 0x4,
    DFCS_MENUARROW = 0x0,
    DFCS_MENUCHECK = 0x1,
    DFCS_MENUBULLET = 0x2,
    DFCS_MENUARROWRIGHT = 0x4,
    DFCS_SCROLLUP = 0x0,
    DFCS_SCROLLDOWN = 0x1,
    DFCS_SCROLLLEFT = 0x2,
    DFCS_SCROLLRIGHT = 0x3,
    DFCS_SCROLLCOMBOBOX = 0x5,
    DFCS_SCROLLSIZEGRIP = 0x8,
    DFCS_SCROLLSIZEGRIPRIGHT = 0x10,
    DFCS_BUTTONCHECK = 0x0,
    DFCS_BUTTONRADIOIMAGE = 0x1,
    DFCS_BUTTONRADIOMASK = 0x2,
    DFCS_BUTTONRADIO = 0x4,
    DFCS_BUTTON3STATE = 0x8,
    DFCS_BUTTONPUSH = 0x10,
    DFCS_INACTIVE = 0x100,
    DFCS_PUSHED = 0x200,
    DFCS_CHECKED = 0x400,
    DFCS_TRANSPARENT = 0x800,
    DFCS_HOT = 0x1000,
    DFCS_ADJUSTRECT = 0x2000,
    DFCS_FLAT = 0x4000,
    DFCS_MONO = 0x8000,
}

/// <summary>
///  Managed implementations of the classic Windows drawing primitives DrawEdge and DrawFrameControl, used by
///  <see cref="ControlPaint"/> for the classic (non themed) visuals.
/// </summary>
internal static class NTClassic
{
    private const int BDR_RAISEDOUTER = 0x1;
    private const int BDR_SUNKENOUTER = 0x2;
    private const int BDR_RAISEDINNER = 0x4;
    private const int BDR_SUNKENINNER = 0x8;
    private const int BF_LEFT = 0x1;
    private const int BF_TOP = 0x2;
    private const int BF_RIGHT = 0x4;
    private const int BF_BOTTOM = 0x8;
    private const int BF_DIAGONAL = 0x10;
    private const int BF_MIDDLE = 0x800;
    private const int BF_SOFT = 0x1000;
    private const int BF_ADJUST = 0x2000;
    private const int BF_FLAT = 0x4000;
    private const int BF_MONO = 0x8000;

    private static Color Face => NTTheme.Get(KnownColor.Control);

    private static Color Light => NTTheme.Get(KnownColor.ControlLight);

    private static Color Highlight => NTTheme.Get(KnownColor.ControlLightLight);

    private static Color Shadow => NTTheme.Get(KnownColor.ControlDark);

    private static Color DarkShadow => NTTheme.Get(KnownColor.ControlDarkDark);

    /// <summary>DrawEdge: draws the 3D edges of <paramref name="rect"/>. Returns the interior rectangle.</summary>
    internal static Rectangle DrawEdge(Graphics g, Rectangle rect, int edge, int flags)
    {
        if ((flags & BF_DIAGONAL) != 0)
        {
            // Diagonal edges are only used by obsolete visuals: draw a single line.
            using Pen pen = new(Shadow);
            g.DrawLine(pen, rect.Left, rect.Bottom - 1, rect.Right - 1, rect.Top);
            return rect;
        }

        bool mono = (flags & BF_MONO) != 0;
        bool flat = (flags & BF_FLAT) != 0;
        bool soft = (flags & BF_SOFT) != 0;

        Color outerTopLeft, outerBottomRight, innerTopLeft, innerBottomRight;
        if (mono)
        {
            outerTopLeft = outerBottomRight = NTTheme.Get(KnownColor.WindowFrame);
            innerTopLeft = innerBottomRight = Color.Empty;
        }
        else if (flat)
        {
            outerTopLeft = outerBottomRight = Shadow;
            innerTopLeft = innerBottomRight = Face;
        }
        else
        {
            (outerTopLeft, outerBottomRight) = (edge & (BDR_RAISEDOUTER | BDR_SUNKENOUTER)) switch
            {
                BDR_RAISEDOUTER => (soft ? Highlight : Light, DarkShadow),
                BDR_SUNKENOUTER => (soft ? DarkShadow : Shadow, Highlight),
                _ => (Color.Empty, Color.Empty),
            };

            (innerTopLeft, innerBottomRight) = (edge & (BDR_RAISEDINNER | BDR_SUNKENINNER)) switch
            {
                BDR_RAISEDINNER => (soft ? Light : Highlight, Shadow),
                BDR_SUNKENINNER => (soft ? Shadow : DarkShadow, Light),
                _ => (Color.Empty, Color.Empty),
            };
        }

        Rectangle r = rect;
        DrawEdgeLine(g, ref r, flags, outerTopLeft, outerBottomRight);
        DrawEdgeLine(g, ref r, flags, innerTopLeft, innerBottomRight);

        if ((flags & BF_MIDDLE) != 0 && r.Width > 0 && r.Height > 0)
        {
            using SolidBrush brush = new(mono || flat ? NTTheme.Get(KnownColor.Window) : Face);
            g.FillRectangle(brush, r);
        }

        return (flags & BF_ADJUST) != 0 ? r : rect;
    }

    private static void DrawEdgeLine(Graphics g, ref Rectangle r, int flags, Color topLeft, Color bottomRight)
    {
        if (r.Width <= 0 || r.Height <= 0)
        {
            return;
        }

        if (!topLeft.IsEmpty)
        {
            using SolidBrush brush = new(topLeft);
            if ((flags & BF_LEFT) != 0)
            {
                g.FillRectangle(brush, r.Left, r.Top, 1, r.Height);
            }

            if ((flags & BF_TOP) != 0)
            {
                g.FillRectangle(brush, r.Left, r.Top, r.Width, 1);
            }
        }

        if (!bottomRight.IsEmpty)
        {
            using SolidBrush brush = new(bottomRight);
            if ((flags & BF_RIGHT) != 0)
            {
                g.FillRectangle(brush, r.Right - 1, r.Top, 1, r.Height);
            }

            if ((flags & BF_BOTTOM) != 0)
            {
                g.FillRectangle(brush, r.Left, r.Bottom - 1, r.Width, 1);
            }
        }

        if (topLeft.IsEmpty && bottomRight.IsEmpty)
        {
            return;
        }

        int left = (flags & BF_LEFT) != 0 ? 1 : 0;
        int top = (flags & BF_TOP) != 0 ? 1 : 0;
        int right = (flags & BF_RIGHT) != 0 ? 1 : 0;
        int bottom = (flags & BF_BOTTOM) != 0 ? 1 : 0;
        r = new Rectangle(r.X + left, r.Y + top, r.Width - left - right, r.Height - top - bottom);
    }

    /// <summary>DrawFrameControl: draws a classic frame control filling <paramref name="rect"/>.</summary>
    internal static void DrawFrameControl(Graphics g, Rectangle rect, DFC_TYPE kind, DFCS_STATE state)
    {
        bool pushed = (state & DFCS_STATE.DFCS_PUSHED) != 0;
        bool inactive = (state & DFCS_STATE.DFCS_INACTIVE) != 0;
        bool flat = (state & DFCS_STATE.DFCS_FLAT) != 0;
        bool mono = (state & DFCS_STATE.DFCS_MONO) != 0;
        bool transparent = (state & DFCS_STATE.DFCS_TRANSPARENT) != 0;
        switch (kind)
        {
            case DFC_TYPE.DFC_BUTTON:
                DrawButtonFrame(g, rect, state, pushed, inactive, flat, mono, transparent);
                break;
            case DFC_TYPE.DFC_SCROLL:
                DrawScrollFrame(g, rect, state, pushed, inactive, flat);
                break;
            case DFC_TYPE.DFC_CAPTION:
                Rectangle inner = DrawPushFrame(g, rect, pushed, flat, mono, fill: true);
                DrawCaptionGlyph(g, inner, (DFCS_STATE)((uint)state & 0xFF), inactive, pushed);
                break;
            case DFC_TYPE.DFC_MENU:
            case DFC_TYPE.DFC_POPUPMENU:
                DrawMenuGlyph(g, rect, (DFCS_STATE)((uint)state & 0xFF), NTTheme.Get(KnownColor.MenuText));
                break;
        }
    }

    private static Rectangle DrawPushFrame(Graphics g, Rectangle rect, bool pushed, bool flat, bool mono, bool fill)
    {
        int flags = BF_LEFT | BF_TOP | BF_RIGHT | BF_BOTTOM | BF_ADJUST | (fill ? BF_MIDDLE : 0) | (flat ? BF_FLAT : 0) | (mono ? BF_MONO : 0);
        if (pushed && !flat && !mono)
        {
            // A pushed classic button: a dark frame then a shadow line.
            using (SolidBrush face = new(Face))
            {
                g.FillRectangle(face, rect);
            }

            using Pen frame = new(DarkShadow);
            g.DrawRectangle(frame, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
            using Pen shadow = new(Shadow);
            g.DrawRectangle(shadow, rect.X + 1, rect.Y + 1, rect.Width - 3, rect.Height - 3);
            return new Rectangle(rect.X + 3, rect.Y + 3, rect.Width - 4, rect.Height - 4);
        }

        return DrawEdge(g, rect, BDR_RAISEDOUTER | BDR_RAISEDINNER, flags | BF_SOFT);
    }

    private static void DrawButtonFrame(Graphics g, Rectangle rect, DFCS_STATE state, bool pushed, bool inactive, bool flat, bool mono, bool transparent)
    {
        if ((state & DFCS_STATE.DFCS_BUTTONPUSH) != 0)
        {
            DrawPushFrame(g, rect, pushed || (state & DFCS_STATE.DFCS_CHECKED) != 0, flat, mono, fill: !transparent);
            return;
        }

        bool radio = (state & (DFCS_STATE.DFCS_BUTTONRADIO | DFCS_STATE.DFCS_BUTTONRADIOIMAGE | DFCS_STATE.DFCS_BUTTONRADIOMASK)) != 0;
        bool isChecked = (state & DFCS_STATE.DFCS_CHECKED) != 0;
        bool threeState = (state & DFCS_STATE.DFCS_BUTTON3STATE) != 0 && (state & DFCS_STATE.DFCS_BUTTONRADIO) == 0;
        int size = Math.Min(rect.Width, rect.Height);
        Rectangle box = new(rect.X + (rect.Width - size) / 2, rect.Y + (rect.Height - size) / 2, size, size);
        Color fill = pushed || inactive ? Face : NTTheme.Get(KnownColor.Window);
        Color mark = inactive || threeState ? Shadow : NTTheme.Get(KnownColor.WindowText);

        if (radio)
        {
            SmoothingMode smoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush back = new(fill))
            {
                g.FillEllipse(back, box.X + 1, box.Y + 1, box.Width - 2, box.Height - 2);
            }

            using (Pen outer = new(flat || mono ? Shadow : Shadow))
            {
                g.DrawArc(outer, box.X, box.Y, box.Width - 1, box.Height - 1, 135, 180);
            }

            using (Pen outer2 = new(flat || mono ? Shadow : Highlight))
            {
                g.DrawArc(outer2, box.X, box.Y, box.Width - 1, box.Height - 1, 315, 180);
            }

            if (!flat && !mono)
            {
                using Pen inner = new(DarkShadow);
                g.DrawArc(inner, box.X + 1, box.Y + 1, box.Width - 3, box.Height - 3, 135, 180);
                using Pen inner2 = new(Light);
                g.DrawArc(inner2, box.X + 1, box.Y + 1, box.Width - 3, box.Height - 3, 315, 180);
            }

            if (isChecked)
            {
                int dot = Math.Max(2, size / 3);
                using SolidBrush brush = new(mark);
                g.FillEllipse(brush, box.X + (size - dot) / 2f, box.Y + (size - dot) / 2f, dot, dot);
            }

            g.SmoothingMode = smoothing;
            return;
        }

        using (SolidBrush back = new(fill))
        {
            g.FillRectangle(back, box);
        }

        if (flat || mono)
        {
            using Pen pen = new(Shadow);
            g.DrawRectangle(pen, box.X, box.Y, box.Width - 1, box.Height - 1);
        }
        else
        {
            DrawEdge(g, box, BDR_SUNKENOUTER | BDR_SUNKENINNER, BF_LEFT | BF_TOP | BF_RIGHT | BF_BOTTOM);
        }

        if (isChecked)
        {
            DrawCheckMark(g, Rectangle.Inflate(box, -2, -2), mark);
        }
    }

    /// <summary>Draws a check mark glyph in <paramref name="r"/>.</summary>
    internal static void DrawCheckMark(Graphics g, Rectangle r, Color color)
    {
        float s = Math.Min(r.Width, r.Height);
        float x = r.X + (r.Width - s) / 2f;
        float y = r.Y + (r.Height - s) / 2f;
        PointF[] points =
        [
            new(x + s * 0.15f, y + s * 0.50f),
            new(x + s * 0.40f, y + s * 0.75f),
            new(x + s * 0.85f, y + s * 0.22f),
        ];
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using Pen pen = new(color, Math.Max(1.5f, s / 6f));
        pen.LineJoin = LineJoin.Miter;
        g.DrawLines(pen, points);
        g.SmoothingMode = smoothing;
    }

    private static void DrawScrollFrame(Graphics g, Rectangle rect, DFCS_STATE state, bool pushed, bool inactive, bool flat)
    {
        DFCS_STATE part = (DFCS_STATE)((uint)state & 0x1F);
        if (part is DFCS_STATE.DFCS_SCROLLSIZEGRIP or DFCS_STATE.DFCS_SCROLLSIZEGRIPRIGHT)
        {
            DrawSizeGrip(g, rect, Face, part == DFCS_STATE.DFCS_SCROLLSIZEGRIPRIGHT);
            return;
        }

        Rectangle inner = flat
            ? DrawEdge(g, rect, 0, BF_LEFT | BF_TOP | BF_RIGHT | BF_BOTTOM | BF_FLAT | BF_MIDDLE | BF_ADJUST)
            : DrawPushFrame(g, rect, pushed, flat: false, mono: false, fill: true);
        if (pushed && !flat)
        {
            inner.Offset(1, 1);
        }

        ArrowDirection direction = part switch
        {
            DFCS_STATE.DFCS_SCROLLUP => ArrowDirection.Up,
            DFCS_STATE.DFCS_SCROLLLEFT => ArrowDirection.Left,
            DFCS_STATE.DFCS_SCROLLRIGHT => ArrowDirection.Right,
            _ => ArrowDirection.Down,
        };

        if (inactive)
        {
            Rectangle shifted = inner;
            shifted.Offset(1, 1);
            DrawArrow(g, shifted, direction, Highlight);
            DrawArrow(g, inner, direction, Shadow);
        }
        else
        {
            DrawArrow(g, inner, direction, NTTheme.Get(KnownColor.ControlText));
        }
    }

    /// <summary>Draws a classic (pixel) arrow glyph centered in <paramref name="r"/>.</summary>
    internal static void DrawArrow(Graphics g, Rectangle r, ArrowDirection direction, Color color)
    {
        int size = Math.Max(2, (Math.Min(r.Width, r.Height) + 1) / 4);
        int cx = r.X + r.Width / 2;
        int cy = r.Y + r.Height / 2;
        using SolidBrush brush = new(color);
        for (int i = 0; i < size; i++)
        {
            switch (direction)
            {
                case ArrowDirection.Down:
                    g.FillRectangle(brush, cx - (size - 1 - i), cy - size / 2 + i, 2 * (size - 1 - i) + 1, 1);
                    break;
                case ArrowDirection.Up:
                    g.FillRectangle(brush, cx - i, cy - size / 2 + i, 2 * i + 1, 1);
                    break;
                case ArrowDirection.Right:
                    g.FillRectangle(brush, cx - size / 2 + i, cy - (size - 1 - i), 1, 2 * (size - 1 - i) + 1);
                    break;
                case ArrowDirection.Left:
                    g.FillRectangle(brush, cx - size / 2 + i, cy - i, 1, 2 * i + 1);
                    break;
            }
        }
    }

    /// <summary>Draws the diagonal lines of a size grip in the bottom right (or bottom left) corner.</summary>
    internal static void DrawSizeGrip(Graphics g, Rectangle r, Color backColor, bool rightToLeft = false)
    {
        Color dark = ControlPaint.Dark(backColor);
        Color light = ControlPaint.LightLight(backColor);
        using Pen darkPen = new(dark);
        using Pen lightPen = new(light);
        int size = Math.Min(r.Width, r.Height);
        for (int offset = 2; offset < size; offset += 4)
        {
            if (rightToLeft)
            {
                g.DrawLine(lightPen, r.Left, r.Bottom - size + offset - 1, r.Left + size - offset, r.Bottom - 1);
                g.DrawLine(darkPen, r.Left, r.Bottom - size + offset, r.Left + size - offset - 1, r.Bottom - 1);
            }
            else
            {
                g.DrawLine(lightPen, r.Right - size + offset - 1, r.Bottom - 1, r.Right - 1, r.Bottom - size + offset - 1);
                g.DrawLine(darkPen, r.Right - size + offset, r.Bottom - 1, r.Right - 1, r.Bottom - size + offset);
                g.DrawLine(darkPen, r.Right - size + offset + 1, r.Bottom - 1, r.Right - 1, r.Bottom - size + offset + 1);
            }
        }
    }

    private static void DrawCaptionGlyph(Graphics g, Rectangle r, DFCS_STATE part, bool inactive, bool pushed)
    {
        Color color = inactive ? Shadow : NTTheme.Get(KnownColor.ControlText);
        int s = Math.Max(4, Math.Min(r.Width, r.Height) - 6);
        Rectangle box = new(r.X + (r.Width - s) / 2, r.Y + (r.Height - s) / 2, s, s);
        DrawCaptionGlyph(g, box, part switch
        {
            DFCS_STATE.DFCS_CAPTIONMIN => CaptionButton.Minimize,
            DFCS_STATE.DFCS_CAPTIONMAX => CaptionButton.Maximize,
            DFCS_STATE.DFCS_CAPTIONRESTORE => CaptionButton.Restore,
            DFCS_STATE.DFCS_CAPTIONHELP => CaptionButton.Help,
            _ => CaptionButton.Close,
        }, color);
    }

    /// <summary>Draws the glyph of a caption button (close, minimize, maximize, restore, help) in <paramref name="box"/>.</summary>
    internal static void DrawCaptionGlyph(Graphics g, Rectangle box, CaptionButton button, Color color, float penWidth = 1)
        => DrawCaptionGlyphCrisp(g, box, button, color, Math.Min(box.Width, box.Height), penWidth, 0);

    /// <summary>
    ///  Draws the glyph of a caption button, <paramref name="size"/> logical pixels square, centered in
    ///  <paramref name="area"/>, with strokes of <paramref name="penWidth"/> logical pixels, on whole device pixels: the
    ///  size and the strokes are rounded to device pixels and the glyph starts on a pixel boundary (NTPixelGrid), so
    ///  the lines of the minimize, maximize and restore glyphs are sharp at every scale (they were blurred or missing a
    ///  row at 1.25, 1.5 and 1.75) and the diagonals of the close glyph are symmetric. <paramref name="radius"/> rounds
    ///  the corners of the maximize and restore squares (logical pixels; Windows 11 draws them rounded).
    /// </summary>
    internal static void DrawCaptionGlyphCrisp(Graphics g, RectangleF area, CaptionButton button, Color color, int size, float penWidth, float radius)
    {
        NTPixelGrid grid = NTPixelGrid.Of(g);
        float scale = grid.Scale;
        int n = Math.Max(3, (int)NTPixelGrid.Round(size * scale));
        int w = grid.StrokePixels(penWidth);
        float cx = (grid.ToDeviceX(area.Left) + grid.ToDeviceX(area.Right)) / 2f;
        float cy = (grid.ToDeviceY(area.Top) + grid.ToDeviceY(area.Bottom)) / 2f;
        float x0 = NTPixelGrid.Round(cx - n / 2f);
        float y0 = NTPixelGrid.Round(cy - n / 2f);
        float r = radius * scale;
        SmoothingMode smoothing = g.SmoothingMode;
        PixelOffsetMode offset = g.PixelOffsetMode;
        g.PixelOffsetMode = PixelOffsetMode.Default;
        using SolidBrush brush = new(color);
        switch (button)
        {
            case CaptionButton.Close:
                {
                    // Corner to corner of the square: symmetric whatever the scale.
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using Pen pen = new(color, grid.Length(w)) { StartCap = LineCap.Flat, EndCap = LineCap.Flat };
                    float inset = w / 2f * 0.7071f;
                    g.DrawLine(pen, grid.FromDevice(x0 + inset, y0 + inset), grid.FromDevice(x0 + n - inset, y0 + n - inset));
                    g.DrawLine(pen, grid.FromDevice(x0 + inset, y0 + n - inset), grid.FromDevice(x0 + n - inset, y0 + inset));
                    break;
                }

            case CaptionButton.Minimize:
                grid.FillDevice(g, brush, new RectangleF(x0, NTPixelGrid.Round(cy - w / 2f), n, w));
                break;
            case CaptionButton.Maximize:
                DrawSquare(g, grid, brush, color, new RectangleF(x0, y0, n, n), w, r);
                break;
            case CaptionButton.Restore:
                {
                    // The front square at the bottom left, the back one offset to the top right (only its visible edges).
                    int d = Math.Max(w + 1, (int)NTPixelGrid.Round(n / 5f));
                    int m = n - d;
                    DrawSquare(g, grid, brush, color, new RectangleF(x0, y0 + d, m, m), w, r);
                    {
                        grid.FillDevice(g, brush, new RectangleF(x0 + d, y0, n - d, w));                 // top
                        grid.FillDevice(g, brush, new RectangleF(x0 + n - w, y0, w, n - d));              // right
                        grid.FillDevice(g, brush, new RectangleF(x0 + d, y0, w, d));                      // left stub
                        grid.FillDevice(g, brush, new RectangleF(x0 + m, y0 + n - d - w, d, w));          // bottom stub
                    }

                    break;
                }

            case CaptionButton.Help:
                {
                    RectangleF box = grid.FromDevice(new RectangleF(x0, y0, n, n));
                    using Font font = new(FontFamily.GenericSansSerif, Math.Max(6, box.Height), FontStyle.Bold, GraphicsUnit.Pixel);
                    using StringFormat format = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("?", font, brush, box, format);
                    break;
                }
        }

        g.SmoothingMode = smoothing;
        g.PixelOffsetMode = offset;

        static void DrawSquare(Graphics g, NTPixelGrid grid, Brush brush, Color color, RectangleF device, int w, float r)
        {
            if (r <= 0)
            {
                grid.DrawFrameDevice(g, brush, device, w);
                return;
            }

            // The straight parts as fills on whole pixels, the corners as anti-aliased arcs clipped to the corner boxes.
            int c = Math.Max(1, (int)NTPixelGrid.Round(Math.Min(r, device.Width / 2f - w)));
            float box = c + w;
            grid.FillDevice(g, brush, new RectangleF(device.X + box, device.Y, device.Width - 2 * box, w));
            grid.FillDevice(g, brush, new RectangleF(device.X + box, device.Bottom - w, device.Width - 2 * box, w));
            grid.FillDevice(g, brush, new RectangleF(device.X, device.Y + box, w, device.Height - 2 * box));
            grid.FillDevice(g, brush, new RectangleF(device.Right - w, device.Y + box, w, device.Height - 2 * box));
            using Region previous = g.Clip;
            using (Region corners = new(RectangleF.Empty))
            {
                corners.Union(grid.FromDevice(new RectangleF(device.X, device.Y, box, box)));
                corners.Union(grid.FromDevice(new RectangleF(device.Right - box, device.Y, box, box)));
                corners.Union(grid.FromDevice(new RectangleF(device.X, device.Bottom - box, box, box)));
                corners.Union(grid.FromDevice(new RectangleF(device.Right - box, device.Bottom - box, box, box)));
                g.SetClip(corners, CombineMode.Intersect);
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using Pen pen = new(color, grid.Length(w));
            float half = w / 2f;
            RectangleF path = grid.FromDevice(new RectangleF(device.X + half, device.Y + half, device.Width - w, device.Height - w));
            using GraphicsPath rounded = NTThemePainter.CreateRoundedRectangle(path, grid.Length(c + half));
            g.DrawPath(pen, rounded);
            g.Clip = previous;
        }
    }

    /// <summary>Draws a menu glyph (submenu arrow, check mark, bullet).</summary>
    internal static void DrawMenuGlyph(Graphics g, Rectangle r, DFCS_STATE part, Color color)
    {
        switch (part)
        {
            case DFCS_STATE.DFCS_MENUCHECK:
                DrawCheckMark(g, Rectangle.Inflate(r, -2, -2), color);
                break;
            case DFCS_STATE.DFCS_MENUBULLET:
                SmoothingMode smoothing = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int d = Math.Max(3, Math.Min(r.Width, r.Height) / 3);
                using (SolidBrush brush = new(color))
                {
                    g.FillEllipse(brush, r.X + (r.Width - d) / 2f, r.Y + (r.Height - d) / 2f, d, d);
                }

                g.SmoothingMode = smoothing;
                break;
            case DFCS_STATE.DFCS_MENUARROWRIGHT:
                DrawArrow(g, r, ArrowDirection.Left, color);
                break;
            default:
                DrawArrow(g, r, ArrowDirection.Right, color);
                break;
        }
    }
}
