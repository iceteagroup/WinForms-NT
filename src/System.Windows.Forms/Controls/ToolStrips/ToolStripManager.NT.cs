// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

// The menu key: Windows' DefWindowProc turns a released Alt (pressed alone), a released F10 and an unprocessed
// Alt+character (WM_SYSCHAR) into WM_SYSCOMMAND SC_KEYMENU, which Control.WndProc gave to ProcessMenuKey.
public static partial class ToolStripManager
{
    private const int SC_KEYMENU = 0xF100;
    private const int WM_SYSCOMMAND = 0x0112;

    private static bool s_menuKeyPending;
    private static bool s_ntHooked;

    /// <summary>A key went down (called by NTKeyboard before the key is processed).</summary>
    internal static void NTOnKeyDown(Keys keyCode)
    {
        if (!s_ntHooked)
        {
            s_ntHooked = true;

            // Alt+click does not activate the menu when Alt is released.
            NTWindowManager.MouseDownAnywhere += (_, _) => s_menuKeyPending = false;
        }

        s_menuKeyPending = keyCode is Keys.Menu;
    }

    /// <summary>
    ///  A key went up and no message filter took it. Returns whether it was a menu key that a menu used.
    /// </summary>
    internal static bool NTOnKeyUp(Control target, Keys keyCode)
    {
        bool menuKey = (keyCode == Keys.Menu && s_menuKeyPending)
            || (keyCode == Keys.F10 && (Control.ModifierKeys & (Keys.Alt | Keys.Control)) == 0);
        s_menuKeyPending = false;
        return menuKey && NTProcessMenuKey(target, '\0');
    }

    /// <summary>WM_SYSCOMMAND SC_KEYMENU sent to the window of <paramref name="target"/>.</summary>
    internal static bool NTProcessMenuKey(Control target, char c)
    {
        if (target.IsDisposed)
        {
            return false;
        }

        Control window = target.TopLevelControlInternal ?? target;
        Message m = Message.Create(window, WM_SYSCOMMAND, SC_KEYMENU, c);
        if (ProcessMenuKey(ref m))
        {
            return true;
        }

        // DefWindowProc: Alt+Space opens the system menu, Alt+- the one of the active MDI child.
        return c is ' ' or '-' && NTSystemMenu.ProcessMenuKey(target, c);
    }

    /// <summary>Leaves the menu mode and forgets the menu key state (between tests).</summary>
    internal static void NTResetForTests()
    {
        s_menuKeyPending = false;
        ModalMenuFilter.MenuKeyToggle = false;
        ModalMenuFilter.ExitMenuMode();
        NTPopupManager.Reset();
        NTWindowManager.KeyboardPopup = null;
    }
}
