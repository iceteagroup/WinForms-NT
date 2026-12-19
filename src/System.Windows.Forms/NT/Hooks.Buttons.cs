// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

public partial class Control
{
    /// <summary>
    ///  Whether the point (client coordinates) is over this control and no other control covers it there: what
    ///  <c>WindowFromPoint(PointToScreen(point)) == HWND</c> answered for a native window. A control that is not
    ///  in a top-level window is never under the mouse.
    /// </summary>
    internal bool NTIsMouseOverSelf(Point clientPoint)
        => NTTopLevel is not null && ClientRectangle.Contains(clientPoint) && NTIsTopMostAt(clientPoint);

    /// <summary>
    ///  Whether <paramref name="key"/> is down: what <c>GetKeyState(key) &lt; 0</c> answered. WinForms-NT only knows
    ///  the key whose key down is being processed (and the modifiers).
    /// </summary>
    internal static bool NTIsKeyDown(Keys key) => key switch
    {
        Keys.ShiftKey => (ModifierKeys & Keys.Shift) != 0,
        Keys.ControlKey => (ModifierKeys & Keys.Control) != 0,
        Keys.Menu => (ModifierKeys & Keys.Alt) != 0,
        _ => NTKeyboard.KeyDownInProgress == key,
    };
}
