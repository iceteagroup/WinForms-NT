// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Routes keyboard input to controls with the same sequence as Windows Forms: message filters, then pre-processing
///  (<see cref="Control.PreProcessControlMessage"/>: <see cref="Control.ProcessCmdKey"/>,
///  <see cref="Control.IsInputKey"/>, <see cref="Control.ProcessDialogKey"/>, mnemonics), then the key events
///  (<see cref="Control.ProcessKeyMessage"/>: KeyPreview, KeyDown/KeyPress/KeyUp) and finally the control's own
///  default handling. A <see cref="Message"/> is created only because those virtual methods take one.
/// </summary>
internal static class NTKeyboard
{
    /// <summary>
    ///  Processes a key down. Returns <see langword="true"/> when it was consumed before reaching the control
    ///  (shortcut, dialog key...), in which case no character must be produced for it.
    /// </summary>
    internal static bool ProcessKeyDown(Control target, Keys keyData, bool alt, out bool suppressKeyPress)
    {
        Keys previous = KeyDownInProgress;
        KeyDownInProgress = keyData & Keys.KeyCode;
        try
        {
            return ProcessKeyDownCore(target, keyData, alt, out suppressKeyPress);
        }
        finally
        {
            KeyDownInProgress = previous;
        }
    }

    /// <summary>
    ///  The key whose key down is being processed (<see cref="Keys.None"/> otherwise): code that asked
    ///  GetKeyState(key) &lt; 0 while handling a key (e.g. RadioButton.OnEnter for Tab) checks it.
    /// </summary>
    internal static Keys KeyDownInProgress { get; private set; }

    private static bool ProcessKeyDownCore(Control target, Keys keyData, bool alt, out bool suppressKeyPress)
    {
        suppressKeyPress = false;
        Keys keyCode = keyData & Keys.KeyCode;
        ToolStripManager.NTOnKeyDown(keyCode);

        // F10 is a system key on Windows (WM_SYSKEYDOWN).
        Message m = Message.Create(target, alt || keyCode == Keys.F10 ? Message.WM_SYSKEYDOWN : Message.WM_KEYDOWN, (nint)keyCode, 1);
        if (Application.FilterMessage(ref m))
        {
            return true;
        }

        target = Retarget(target, m);
        target.NTObserveKeyDown(keyData);

        if (Control.PreProcessControlMessageInternal(target, ref m) == PreProcessControlState.MessageProcessed)
        {
            return true;
        }

        if (target.IsDisposed)
        {
            return true;
        }

        target.NTSuppressKeyPress = false;
        if (!target.ProcessKeyMessage(ref m) && !target.IsDisposed)
        {
            // comctl32 (RTLSwapLeftRightArrows): the default handling of a mirrored control swaps the Left and Right
            // arrows, which then follow the screen (the user code saw the real key).
            Keys key = (Keys)m.WParam;
            if (target.NTIsMirrored && key is Keys.Left or Keys.Right)
            {
                key = key == Keys.Left ? Keys.Right : Keys.Left;
            }

            KeyEventArgs e = new(key | Control.ModifierKeys);
            target.NTDefaultKeyDown(e);

            // DefWindowProc: an unprocessed F1 sends WM_HELP to the focused window.
            if (e.KeyData == Keys.F1 && !target.IsDisposed)
            {
                target.NTOnHelpKey();
            }

            // DefWindowProc: an unprocessed Alt+F4 (WM_SYSKEYDOWN) sends WM_SYSCOMMAND SC_CLOSE to the top-level window
            // (even without a control box).
            if (alt && keyCode == Keys.F4 && (keyData & Keys.Control) == 0 && !target.IsDisposed
                && target.TopLevelControlInternal is Form form)
            {
                form.NTCloseByUser();
            }
        }

        suppressKeyPress = target.NTSuppressKeyPress;
        return false;
    }

    internal static void ProcessKeyUp(Control target, Keys keyData)
    {
        bool alt = (keyData & Keys.Alt) != 0 || (keyData & Keys.KeyCode) is Keys.Menu or Keys.F10;
        Message m = Message.Create(target, alt ? Message.WM_SYSKEYUP : Message.WM_KEYUP, (nint)(keyData & Keys.KeyCode), unchecked((nint)0xC0000001));
        if (Application.FilterMessage(ref m))
        {
            return;
        }

        target = Retarget(target, m);

        // DefWindowProc turns a released Alt (pressed alone) or F10 into WM_SYSCOMMAND SC_KEYMENU.
        if (ToolStripManager.NTOnKeyUp(target, keyData & Keys.KeyCode))
        {
            return;
        }

        if (Control.PreProcessControlMessageInternal(target, ref m) == PreProcessControlState.MessageProcessed || target.IsDisposed)
        {
            return;
        }

        if (!target.ProcessKeyMessage(ref m) && !target.IsDisposed)
        {
            target.NTDefaultKeyUp(new KeyEventArgs((Keys)m.WParam | Control.ModifierKeys));
        }
    }

    /// <summary>Processes a character (WM_CHAR) or an Alt+character mnemonic (WM_SYSCHAR).</summary>
    internal static void ProcessChar(Control target, char c, bool sysChar)
    {
        Message m = Message.Create(target, sysChar ? Message.WM_SYSCHAR : Message.WM_CHAR, c, 1);
        if (Application.FilterMessage(ref m))
        {
            return;
        }

        target = Retarget(target, m);

        if (Control.PreProcessControlMessageInternal(target, ref m) == PreProcessControlState.MessageProcessed || target.IsDisposed)
        {
            return;
        }

        if (sysChar)
        {
            // An unprocessed mnemonic: DefWindowProc sends WM_SYSCOMMAND SC_KEYMENU with the character.
            ToolStripManager.NTProcessMenuKey(target, c);
            return;
        }

        if (!target.ProcessKeyMessage(ref m) && !target.IsDisposed)
        {
            char result = (char)m.WParam;
            if (result != '\0')
            {
                target.NTDefaultKeyPress(new KeyPressEventArgs(result));
            }
        }
    }

    /// <summary>The control a message filter redirected the message to (by changing <see cref="Message.HWnd"/>).</summary>
    private static Control Retarget(Control target, in Message m)
        => m.HWnd != target.HandleInternal && Control.FromHandle(m.HWnd) is { IsDisposed: false } redirected ? redirected : target;

    /// <summary>The WM_CHAR Windows would generate for keys that produce no text input on other platforms.</summary>
    internal static char GetControlCharacter(Keys keyData)
    {
        Keys keyCode = keyData & Keys.KeyCode;
        if ((keyData & Keys.Alt) != 0)
        {
            return '\0';
        }

        bool control = (keyData & Keys.Control) != 0;
        switch (keyCode)
        {
            case Keys.Enter:
                return control ? '\n' : '\r';
            case Keys.Back:
                return control ? '\x7f' : '\b';
            case Keys.Tab:
                return control ? '\0' : '\t';
            case Keys.Escape:
                return '\x1b';
        }

        if (control && keyCode is >= Keys.A and <= Keys.Z)
        {
            return (char)(keyCode - Keys.A + 1);
        }

        return '\0';
    }

    /// <summary>The character of an Alt+key mnemonic, as WM_SYSCHAR would carry it.</summary>
    internal static char GetMnemonicCharacter(Keys keyData)
    {
        Keys keyCode = keyData & Keys.KeyCode;
        if (keyCode is >= Keys.A and <= Keys.Z)
        {
            return (char)('a' + (keyCode - Keys.A));
        }

        if (keyCode is >= Keys.D0 and <= Keys.D9)
        {
            return (char)('0' + (keyCode - Keys.D0));
        }

        // Alt+Space (the system menu) and Alt+- (the system menu of the active MDI child).
        if (keyCode == Keys.Space)
        {
            return ' ';
        }

        if (keyCode is Keys.OemMinus or Keys.Subtract)
        {
            return '-';
        }

        return '\0';
    }
}
