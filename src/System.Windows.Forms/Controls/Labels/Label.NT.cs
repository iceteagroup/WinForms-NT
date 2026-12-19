// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace System.Windows.Forms;

// What the native STATIC control did for Label: the WS_BORDER/SS_SUNKEN borders and, for FlatStyle.System (no
// UserPaint), the background and the text.
public partial class Label
{
    [ThreadStatic]
    private static Graphics? t_measureGraphics;

    /// <summary>The tooltip that shows the whole text of a truncated <see cref="AutoEllipsis"/> label.</summary>
    internal ToolTip? NTAutoEllipsisToolTip => _textToolTip;

    /// <summary>A screen-compatible graphics used to measure GDI+ text (GdiCache.GetScreenDCGraphics).</summary>
    private static Graphics NTMeasureGraphics
    {
        get
        {
            if (t_measureGraphics is null)
            {
                Bitmap bitmap = new(1, 1, PixelFormat.Format32bppArgb);
                t_measureGraphics = Graphics.FromImage(bitmap);
                t_measureGraphics.TextRenderingHint = TextRenderingHint.AntiAlias;
            }

            return t_measureGraphics;
        }
    }

    /// <summary>
    ///  WS_BORDER (<see cref="BorderStyle.FixedSingle"/>) is a 1 pixel frame; SS_SUNKEN
    ///  (<see cref="BorderStyle.Fixed3D"/>) is the 1 pixel static edge (WS_EX_STATICEDGE).
    /// </summary>
    internal override Padding NTNonClientPadding => BorderStyle == BorderStyle.None ? Padding.Empty : new Padding(1);

    internal override void NTPaintNonClient(Graphics g)
    {
        Rectangle r = new(Point.Empty, Size);
        switch (BorderStyle)
        {
            case BorderStyle.FixedSingle:
                NTBorders.Paint(g, r, BorderStyle.FixedSingle);
                break;
            case BorderStyle.Fixed3D:
                // BDR_SUNKENOUTER: shadow on the top and left, highlight on the bottom and right.
                Pen dark = NTThemeBrushes.Pen(SystemColors.ControlDark);
                Pen light = NTThemeBrushes.Pen(SystemColors.ControlLightLight);
                g.DrawLine(dark, r.X, r.Y, r.Right - 2, r.Y);
                g.DrawLine(dark, r.X, r.Y, r.X, r.Bottom - 2);
                g.DrawLine(light, r.X, r.Bottom - 1, r.Right - 1, r.Bottom - 1);
                g.DrawLine(light, r.Right - 1, r.Y, r.Right - 1, r.Bottom - 1);
                break;
        }
    }

    /// <summary>
    ///  The STATIC control painting of <see cref="FlatStyle.System"/>: the background (WM_CTLCOLORSTATIC) and the
    ///  text drawn with DrawText (SS_LEFT/SS_CENTER/SS_RIGHT, word wrapping, SS_NOPREFIX). The image, the padding
    ///  and the vertical alignment are ignored, as on Windows.
    /// </summary>
    internal override bool NTPaintNativeClient(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Rectangle client = ClientRectangle;
        Color back = BackColor;
        if (back.A > 0)
        {
            if (back.A == 255)
            {
                g.FillRectangle(NTThemeBrushes.Brush(back), client);
            }
            else
            {
                PaintBackground(e, client);
            }
        }

        TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.ExpandTabs | TextFormatFlags.NoPadding;
        flags |= (TextAlign & WindowsFormsUtils.AnyRightAlign) != 0 ? TextFormatFlags.Right
            : (TextAlign & WindowsFormsUtils.AnyCenterAlign) != 0 ? TextFormatFlags.HorizontalCenter
            : TextFormatFlags.Left;
        if (!UseMnemonic)
        {
            flags |= TextFormatFlags.NoPrefix;
        }
        else if (!ShowKeyboardCues)
        {
            flags |= TextFormatFlags.HidePrefix;
        }

        if (RightToLeft == RightToLeft.Yes)
        {
            flags |= TextFormatFlags.RightToLeft;
        }

        Color color = Enabled ? ForeColor : SystemColors.GrayText;
        TextRenderer.DrawTextInternal(g, Text, Font, client, color, Color.Empty, flags);
        return true;
    }

    /// <summary>TextRenderer.DisabledTextColor: the color of disabled text painted by the control itself.</summary>
    private static Color NTDisabledTextColor(Color backColor)
    {
        // NT: in dark mode the dark palette's ControlDark is too close to the background; use GrayText.
        if (SystemInformation.HighContrast || Application.IsDarkModeEnabled)
        {
            return SystemColors.GrayText;
        }

        // If the color is darker than SystemColors.Control make it slightly darker,
        // otherwise use the standard control dark color.
        return ControlPaint.IsDarker(backColor, SystemColors.Control)
            ? ControlPaint.Dark(backColor)
            : SystemColors.ControlDark;
    }
}
