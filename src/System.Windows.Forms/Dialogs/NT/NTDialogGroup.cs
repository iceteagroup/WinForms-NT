// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  A group of a dialog's controls: the group box of the classic theme; in the others its caption with a line after it,
///  without a frame around the controls.
/// </summary>
internal sealed class NTDialogGroup : GroupBox
{
    protected override void OnPaint(PaintEventArgs e)
    {
        if (!NTDialogs.IsFlat)
        {
            base.OnPaint(e);
            return;
        }

        bool rightToLeft = RightToLeft == RightToLeft.Yes;
        TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        if (!ShowKeyboardCues)
        {
            flags |= TextFormatFlags.HidePrefix;
        }

        if (rightToLeft)
        {
            flags |= TextFormatFlags.Right | TextFormatFlags.RightToLeft;
        }

        Size text = TextRenderer.MeasureText(e.Graphics, Text, Font, Size, flags);
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(0, 0, Width, text.Height), Enabled ? ForeColor : NTTheme.Get(KnownColor.GrayText), flags);
        int gap = text.Width + LogicalToDeviceUnits(8);
        int y = (text.Height / 2) + 1;
        using SolidBrush line = new(NTDialogs.SoftLine);
        e.Graphics.FillRectangle(line, rightToLeft ? 0 : gap, y, Math.Max(0, Width - gap), 1);
    }
}
