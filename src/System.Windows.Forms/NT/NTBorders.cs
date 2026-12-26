// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

/// <summary>
///  The non-client borders Windows drew for the WS_BORDER (<see cref="BorderStyle.FixedSingle"/>) and
///  WS_EX_CLIENTEDGE (<see cref="BorderStyle.Fixed3D"/>) window styles.
/// </summary>
internal static class NTBorders
{
    internal static Padding GetPadding(BorderStyle style) => style switch
    {
        BorderStyle.FixedSingle => new Padding(1),
        BorderStyle.Fixed3D => new Padding(2),
        _ => Padding.Empty,
    };

    /// <summary>Paints a window border; <paramref name="bounds"/> is the whole window.</summary>
    internal static void Paint(Graphics g, Rectangle bounds, BorderStyle style)
    {
        switch (style)
        {
            case BorderStyle.FixedSingle:
                NTPixelGrid.DrawFrame(g, NTTheme.Resolve(SystemColors.WindowFrame), bounds);
                break;
            case BorderStyle.Fixed3D:
                PaintSunkenEdge(g, bounds);
                break;
        }
    }

    /// <summary>The classic sunken 3D edge (EDGE_SUNKEN): 2 pixels.</summary>
    internal static void PaintSunkenEdge(Graphics g, Rectangle r)
    {
        int right = r.Right - 1;
        int bottom = r.Bottom - 1;
        Pen dark = NTThemeBrushes.Pen(SystemColors.ControlDark);
        Pen light = NTThemeBrushes.Pen(SystemColors.ControlLightLight);
        Pen darkDark = NTThemeBrushes.Pen(SystemColors.ControlDarkDark);
        Pen lightInner = NTThemeBrushes.Pen(SystemColors.ControlLight);

        g.DrawLine(dark, r.X, r.Y, right - 1, r.Y);
        g.DrawLine(dark, r.X, r.Y, r.X, bottom - 1);
        g.DrawLine(light, r.X, bottom, right, bottom);
        g.DrawLine(light, right, r.Y, right, bottom);

        g.DrawLine(darkDark, r.X + 1, r.Y + 1, right - 2, r.Y + 1);
        g.DrawLine(darkDark, r.X + 1, r.Y + 1, r.X + 1, bottom - 2);
        g.DrawLine(lightInner, r.X + 1, bottom - 1, right - 1, bottom - 1);
        g.DrawLine(lightInner, right - 1, r.Y + 1, right - 1, bottom - 1);
    }

    /// <summary>
    ///  The themed border of edit controls (text boxes, list boxes...) under visual styles: 1 pixel whose color
    ///  follows the state, or the 2 pixel sunken edge when the theme gives the EDIT part a 3D border (classic).
    ///  Returns the width of the border drawn.
    /// </summary>
    /// <remarks>
    ///  When the theme rounds the EDIT part (radius, at most 4 so that the client area stays inside the outline) and
    ///  <paramref name="back"/> and <paramref name="outside"/> are given, the corners are filled with the color
    ///  outside the control and the whole border area with <paramref name="back"/>: the result is 2. The focused
    ///  outline is as wide as the <c>borderWidth</c> of the focused EDIT state (1 or 2).
    /// </remarks>
    internal static int PaintThemedEditBorder(Graphics g, Rectangle r, bool enabled, bool focused, bool hot, Color back = default, Color outside = default)
    {
        NTPartStyle editStyle = NTVisualStyles.GetStyle("EDIT", 1, 1);
        if (editStyle.EdgeStyle is { } edge and not NTEdgeStyle.Flat)
        {
            NTClassic.DrawEdge(g, r, edge switch
            {
                NTEdgeStyle.Raised3D => 0x5,
                NTEdgeStyle.Etched => 0x6,
                NTEdgeStyle.Bump => 0x9,
                _ => 0xA,
            }, 0xF);
            return 2;
        }

        Color color = !enabled ? NTTheme.ControlBorderDisabled
            : focused ? NTTheme.ControlBorderFocused
            : hot ? NTTheme.ControlBorderHot
            : NTTheme.ControlBorder;

        int radius = Math.Min(editStyle.Radius ?? 0, 4);
        if (radius > 0 && !back.IsEmpty && !outside.IsEmpty && r.Width > 2 * radius && r.Height > 2 * radius)
        {
            g.FillRectangle(NTThemeBrushes.Brush(outside), r);
            SmoothingMode smoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath fill = NTThemePainter.CreateRoundedRectangle(r, radius))
            {
                g.FillPath(NTThemeBrushes.Brush(back), fill);
            }

            // The focused state may ask for a thicker outline (Material: 2 px): it fits in the 2 pixel border area.
            float width = enabled && focused ? Math.Clamp(NTVisualStyles.GetStyle("EDIT", 1, 5).BorderWidth ?? 1, 1, 2) : 1;
            float half = width / 2f;
            using (GraphicsPath outline = NTThemePainter.CreateRoundedRectangle(new RectangleF(r.X + half, r.Y + half, r.Width - width, r.Height - width), radius - half))
            {
                g.DrawPath(NTThemeBrushes.Pen(color, width), outline);
            }

            g.SmoothingMode = smoothing;
            return 2;
        }

        NTPixelGrid.DrawFrame(g, color, r);
        return 1;
    }

    /// <summary>
    ///  Whether the theme draws edit controls (text boxes, lists, trees) as wells: the EDIT part has soft shadows, painted
    ///  over the content of the control (<see cref="PaintWell"/>).
    /// </summary>
    internal static bool HasWells => NTVisualStyles.GetStyle("EDIT", 1, 1).Shadows is { Count: > 0 };

    /// <summary>
    ///  Paints the edge of a well over a painted control: the corners outside the rounded outline in the color around the
    ///  control (the radius of the EDIT part, which the client area does not limit here), the inner shadows, and the
    ///  border of the state.
    /// </summary>
    internal static void PaintWell(Graphics g, Rectangle r, bool enabled, bool focused, bool hot, Color outside)
    {
        NTPartStyle style = NTVisualStyles.GetStyle("EDIT", 1, !enabled ? 4 : focused ? 5 : hot ? 2 : 1);
        if (style.Shadows is not { Count: > 0 } shadows || r.Width <= 0 || r.Height <= 0)
        {
            return;
        }

        NTThemeDefinition theme = NTTheme.Current;
        float radius = Math.Min(style.Radius ?? 0, Math.Min(r.Width, r.Height) / 2f);
        SmoothingMode smoothing = g.SmoothingMode;
        PixelOffsetMode pixelOffset = g.PixelOffsetMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        try
        {
            if (radius > 0)
            {
                using GraphicsPath corners = NTThemePainter.CreateRoundedRectangle(r, radius);
                corners.FillMode = FillMode.Alternate;
                corners.AddRectangle(Rectangle.Inflate(r, 1, 1));
                g.FillPath(NTThemeBrushes.Brush(outside), corners);
            }

            NTSoftShadow.Draw(g, theme, shadows, r, radius, inner: true);
            if (theme.ParseColor(style.Border) is { A: > 0 } border)
            {
                float width = style.BorderWidth ?? 1;
                using GraphicsPath outline = NTThemePainter.CreateRoundedRectangle(
                    new RectangleF(r.X + width / 2, r.Y + width / 2, r.Width - width, r.Height - width), radius - width / 2);
                g.DrawPath(NTThemeBrushes.Pen(border, width), outline);
            }
        }
        finally
        {
            g.SmoothingMode = smoothing;
            g.PixelOffsetMode = pixelOffset;
        }
    }

    /// <summary>
    ///  Fills the non-client band between a 1 pixel border drawn by <see cref="NTPixelGrid.DrawFrame"/> around
    ///  <paramref name="bounds"/> and the client area <paramref name="inset"/> logical pixels inside (the line of the
    ///  background of themed edit and list borders), on whole device pixels: the band meets the border and the client
    ///  area without a gap or an overlap at every scale.
    /// </summary>
    internal static void FillInsideBorder(Graphics g, Rectangle bounds, Color color, int inset = 2)
        => FillInsideBorder(g, bounds, Rectangle.Inflate(bounds, -inset, -inset), color);

    /// <summary>
    ///  Fills, on whole device pixels, the band between the inside of a 1 pixel border drawn by
    ///  <see cref="NTPixelGrid.DrawFrame"/> around <paramref name="bounds"/> and the logical rectangle
    ///  <paramref name="inner"/> (the edit of an up-down control).
    /// </summary>
    internal static void FillInsideBorder(Graphics g, Rectangle bounds, Rectangle inner, Color color)
    {
        NTPixelGrid grid = NTPixelGrid.Of(g);
        Rectangle outer = grid.ToDeviceByCenters(bounds);
        int stroke = grid.ControlStrokePixels();
        outer.Inflate(-stroke, -stroke);
        if (outer.Width <= 0 || outer.Height <= 0)
        {
            return;
        }

        inner = grid.ToDeviceByCenters(inner);
        inner.Intersect(outer);
        Brush brush = NTThemeBrushes.Brush(color);
        grid.FillDevice(g, brush, Rectangle.FromLTRB(outer.Left, outer.Top, outer.Right, inner.Top));
        grid.FillDevice(g, brush, Rectangle.FromLTRB(outer.Left, inner.Bottom, outer.Right, outer.Bottom));
        grid.FillDevice(g, brush, Rectangle.FromLTRB(outer.Left, inner.Top, inner.Left, inner.Bottom));
        grid.FillDevice(g, brush, Rectangle.FromLTRB(inner.Right, inner.Top, outer.Right, inner.Bottom));
    }
}
