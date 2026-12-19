// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// What the window procedure of SplitContainer did with WM_SETCURSOR, WM_SETFOCUS and WM_KILLFOCUS.
public partial class SplitContainer
{
    /// <summary>WM_SETCURSOR: the splitter cursor while the mouse is over the splitter or dragging it.</summary>
    /// <remarks>
    ///  Windows does not send WM_SETCURSOR to a window that has the capture, so the split cursor stays while the
    ///  splitter is dragged even though OnMouseMove resets <see cref="OverrideCursor"/> outside the splitter.
    /// </remarks>
    internal override Cursor NTCurrentCursor
        => OverrideCursor
            ?? (_splitterClick && Capture && Cursor == DefaultCursor
                ? (Orientation == Orientation.Vertical ? Cursors.VSplit : Cursors.HSplit)
                : Cursor);

    private void NTApplyOverrideCursor()
    {
        if (NTTopLevel is { } window && (Capture || ClientRectangle.Contains(PointToClient(MousePosition))))
        {
            window.SetCursor(Application.UseWaitCursor || UseWaitCursor ? Cursors.WaitCursor : NTCurrentCursor);
        }
    }

    internal override void NTOnSetFocus()
    {
        _splitterFocused = true;
        base.NTOnSetFocus();
    }

    internal override void NTOnKillFocus()
    {
        _splitterFocused = false;
        base.NTOnKillFocus();
    }

    /// <summary>
    ///  The tool of a ToolTip set on the container is the splitter (the panels are child controls): its rectangle in
    ///  screen coordinates, as the mouse tooltip uses it.
    /// </summary>
    internal override Rectangle GetToolNativeScreenRectangle()
    {
        Rectangle container = base.GetToolNativeScreenRectangle();
        Rectangle splitter = SplitterRectangle;
        return new Rectangle(container.X + splitter.X, container.Y + splitter.Y, splitter.Width, splitter.Height);
    }
}
