// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms;

// What the native BS_GROUPBOX button did for FlatStyle.System (no UserPaint). The .NET 11 modern renderer
// (VisualStylesMode.Net11) is in GroupBox.Modern.cs.
public partial class GroupBox
{
    /// <summary>
    ///  BS_GROUPBOX: the button control does not erase its background (GroupBox did it on WM_ERASEBKGND), then draws
    ///  the themed frame and the caption.
    /// </summary>
    internal override bool NTPaintNativeClient(PaintEventArgs e)
    {
        PaintBackground(e, ClientRectangle);
        DrawThemedGroupBox(e);
        return true;
    }

    private void DrawThemedGroupBox(PaintEventArgs e)
    {
        GroupBoxState state = Enabled ? GroupBoxState.Normal : GroupBoxState.Disabled;
        TextFormatFlags textFlags = TextFormatFlags.TextBoxControl | TextFormatFlags.WordBreak
            | TextFormatFlags.PreserveGraphicsTranslateTransform | TextFormatFlags.PreserveGraphicsClipping;

        if (!ShowKeyboardCues)
        {
            textFlags |= TextFormatFlags.HidePrefix;
        }

        if (RightToLeft == RightToLeft.Yes)
        {
            textFlags |= TextFormatFlags.Right | TextFormatFlags.RightToLeft;
        }

        Rectangle bounds = new(0, 0, Width, Height);
        if (Application.RenderWithVisualStyles)
        {
            // The box starts at the middle of the caption (GroupBoxRenderer).
            int top = Font.Height / 2;
            Rectangle box = new(0, top, Width, Height - top);
            NTSetPaintedHalo("BUTTON", 4, (int)state, box);
            if (System.Windows.Forms.NTHalo.Of("BUTTON", 4, (int)state, box) is { } halo)
            {
                // The renderer draws the box within its bounds: the light above it, behind the caption.
                GraphicsState saved = e.Graphics.Save();
                e.Graphics.IntersectClip(new Rectangle(0, 0, Width, top));
                halo.Paint(e.Graphics);
                e.Graphics.Restore(saved);
            }
        }

        // ForeColor is ambient: a color set on the parent counts like one set here.
        if (ShouldSerializeForeColor() || ForeColor != DefaultForeColor || !Enabled)
        {
            Color textColor = Enabled ? ForeColor : NTDisabledTextColor(BackColor);
            GroupBoxRenderer.DrawGroupBox(e.Graphics, bounds, Text, Font, textColor, textFlags, state);
        }
        else
        {
            GroupBoxRenderer.DrawGroupBox(e.Graphics, bounds, Text, Font, textFlags, state);
        }
    }

    /// <summary>TextRenderer.DisabledTextColor.</summary>
    private static Color NTDisabledTextColor(Color backColor)
    {
        // NT: in dark mode the dark palette's ControlDark is too close to the background; use GrayText.
        if (SystemInformation.HighContrast || Application.IsDarkModeEnabled)
        {
            return SystemColors.GrayText;
        }

        return ControlPaint.IsDarker(backColor, SystemColors.Control)
            ? ControlPaint.Dark(backColor)
            : SystemColors.ControlDark;
    }
}
