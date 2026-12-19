// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

/// <summary>
///  Windows 11 menus and drop-down lists (theme metric <c>"Menu.Fluent"</c>, the windows11 themes): the item under the
///  mouse (or the keyboard) gets a subtle rounded fill inset from the edges of the popup and keeps its text color, as
///  the menus of Windows 11 and the lists of WinUI do; the chosen item of a combo box drop-down also shows the accent
///  "pill" on its left. Other themes keep the Windows 10 highlight (<see cref="KnownColor.Highlight"/> with
///  <see cref="KnownColor.HighlightText"/>, or the professional renderer's selection).
/// </summary>
/// <remarks>
///  Palette: <c>Menu.Fluent.HotFace</c> (the item under the mouse in menus and lists), <c>Menu.Fluent.Pill</c> (the
///  accent pill), <c>Menu.Fluent.Text</c> (the text on the highlight). Metrics: <c>Menu.Fluent.ItemRadius</c> (4),
///  <c>Menu.Fluent.ItemInset</c> (4, the horizontal inset of the highlight in menus; lists use 2) and
///  <c>Menu.Fluent.ListItemPadding</c> (the room above and below the text of the rows of drop-down lists).
/// </remarks>
internal static class NTFluentMenu
{
    /// <summary>Whether the theme draws Windows 11 menus and lists.</summary>
    internal static bool IsEnabled => NTTheme.GetMetric("Menu.Fluent", 0) != 0;

    internal static int ItemRadius => Math.Max(0, NTTheme.GetMetric("Menu.Fluent.ItemRadius", 4));

    internal static int ItemInset => Math.Max(0, NTTheme.GetMetric("Menu.Fluent.ItemInset", 4));

    /// <summary>
    ///  The room above and below the text of the rows of a drop-down list (metric <c>Menu.Fluent.ListItemPadding</c>):
    ///  0 without the Windows 11 menus and lists.
    /// </summary>
    internal static int ListItemPadding => IsEnabled ? Math.Max(0, NTTheme.GetMetric("Menu.Fluent.ListItemPadding", 0)) : 0;

    internal static Color HotFace => NTTheme.Get("Menu.Fluent.HotFace");

    internal static Color Pill => NTTheme.Get("Menu.Fluent.Pill");

    /// <summary>The text color on the highlight: the theme's, else the menu text color.</summary>
    internal static Color Text
    {
        get
        {
            Color text = NTTheme.Current.GetColor("Menu.Fluent.Text");
            return text.IsEmpty ? NTTheme.Get(KnownColor.MenuText) : text;
        }
    }

    /// <summary>The background of a menu item (<see cref="ToolStripProfessionalRenderer"/>).</summary>
    internal static void PaintItemBackground(Graphics g, ToolStripItem item, Rectangle bounds)
    {
        if (item.Selected || item.Pressed || (item is ToolStripMenuItem { IsOnDropDown: false } top && top.Pressed))
        {
            Rectangle highlight = item.IsOnDropDown
                ? Rectangle.Inflate(bounds, -ItemInset, 0)
                : Rectangle.Inflate(bounds, 0, -Math.Min(2, Math.Max(0, (bounds.Height - 16) / 2)));
            if (item.IsOnDropDown && highlight.Height > 6)
            {
                // A gap of a pixel between neighbouring highlights (keyboard and mouse can highlight two items).
                highlight.Inflate(0, -1);
            }

            FillRounded(g, HotFace, highlight, ItemRadius);
            return;
        }

        if (item.BackgroundImage is not null)
        {
            ControlPaint.DrawBackgroundImage(g, item.BackgroundImage, item.BackColor, item.BackgroundImageLayout, bounds, bounds);
        }
        else if (item.Owner is not null && item.BackColor != item.Owner.BackColor)
        {
            g.FillRectangle(NTThemeBrushes.Brush(item.BackColor), bounds);
        }
    }

    /// <summary>
    ///  An item of a drop-down list (combo box, auto-complete): the rounded highlight when <paramref name="hot"/>, the
    ///  accent pill when <paramref name="chosen"/>. Returns the text color.
    /// </summary>
    internal static Color PaintListItem(Graphics g, Rectangle bounds, Color back, Color fore, bool hot, bool chosen, bool rightToLeft)
    {
        g.FillRectangle(NTThemeBrushes.Brush(back), bounds);
        if (!hot && !chosen)
        {
            return fore;
        }

        Rectangle highlight = Rectangle.Inflate(bounds, -2, 0);
        if (highlight.Height > 8)
        {
            highlight.Inflate(0, -1);
        }

        FillRounded(g, HotFace, highlight, Math.Min(ItemRadius, highlight.Height / 2));
        if (chosen)
        {
            // WinUI: a 3 pixel wide pill, half the height of the item, centered vertically at the start of the item.
            int height = Math.Max(4, (highlight.Height + 1) / 2);
            Rectangle pill = new(rightToLeft ? highlight.Right - 3 : highlight.X, highlight.Y + (highlight.Height - height) / 2, 3, height);
            FillRounded(g, Pill, pill, 1.5f);
        }

        return Text;
    }

    /// <summary>The horizontal room the highlight and pill take before the text of a list item.</summary>
    internal const int ListTextIndent = 8;

    private static void FillRounded(Graphics g, Color color, RectangleF bounds, float radius)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0 || color.A == 0)
        {
            return;
        }

        if (radius <= 0)
        {
            g.FillRectangle(NTThemeBrushes.Brush(color), bounds);
            return;
        }

        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath path = NTThemePainter.CreateRoundedRectangle(NTPixelGrid.Of(g).Snap(bounds), radius))
        {
            g.FillPath(NTThemeBrushes.Brush(color), path);
        }

        g.SmoothingMode = smoothing;
    }
}
