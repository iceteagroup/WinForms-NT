// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms;

namespace System;

/// <summary>
///  Replaces test/util/System.Windows.Forms/KeyboardSimulator.cs, which sends WM_KEYDOWN/WM_KEYUP to the window with
///  SendMessage: the message reaches the control's window procedure (ProcessKeyMessage, then the native default
///  handling) without the preprocessing of the message loop and without WM_CHAR. WinForms-NT does the same with its
///  managed window procedure equivalents.
/// </summary>
public static class KeyboardSimulator
{
    public static void KeyDown(Control control, Keys key)
    {
        Message m = Message.Create(control, Message.WM_KEYDOWN, (nint)key, 1);
        if (!control.ProcessKeyMessage(ref m) && !control.IsDisposed)
        {
            control.NTDefaultKeyDown(new KeyEventArgs((Keys)m.WParam | Control.ModifierKeys));
        }
    }

    public static void KeyPress(Control control, Keys key)
    {
        KeyDown(control, key);
        if (control.IsDisposed)
        {
            return;
        }

        Message m = Message.Create(control, Message.WM_KEYUP, (nint)key, unchecked((nint)0xC0000001));
        if (!control.ProcessKeyMessage(ref m) && !control.IsDisposed)
        {
            control.NTDefaultKeyUp(new KeyEventArgs((Keys)m.WParam | Control.ModifierKeys));
        }
    }
}
