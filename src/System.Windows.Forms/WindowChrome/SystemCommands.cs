// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  The window commands of custom caption buttons (WPF's <c>System.Windows.SystemCommands</c>): what the theme caption
///  buttons and the system menu do, for buttons drawn by the application in a <see cref="WindowChrome"/> title bar.
/// </summary>
public static class SystemCommands
{
    /// <summary>Minimizes <paramref name="form"/> (SC_MINIMIZE).</summary>
    public static void MinimizeWindow(Form form)
    {
        ArgumentNullException.ThrowIfNull(form);
        form.WindowState = FormWindowState.Minimized;
    }

    /// <summary>Maximizes <paramref name="form"/> (SC_MAXIMIZE).</summary>
    public static void MaximizeWindow(Form form)
    {
        ArgumentNullException.ThrowIfNull(form);
        form.WindowState = FormWindowState.Maximized;
    }

    /// <summary>Restores <paramref name="form"/> from the minimized or maximized state (SC_RESTORE).</summary>
    public static void RestoreWindow(Form form)
    {
        ArgumentNullException.ThrowIfNull(form);
        form.WindowState = FormWindowState.Normal;
    }

    /// <summary>Closes <paramref name="form"/> as the close button does (SC_CLOSE: <see cref="CloseReason.UserClosing"/>).</summary>
    public static void CloseWindow(Form form)
    {
        ArgumentNullException.ThrowIfNull(form);
        if (form.IsHandleCreated && !form.NTIsSurface)
        {
            form.NTCloseByUser();
        }
        else
        {
            form.Close();
        }
    }

    /// <summary>
    ///  Shows the system menu of <paramref name="form"/> (Restore, Move, Size, Minimize, Maximize, Close: the themed
    ///  menu of WinForms-NT) at <paramref name="screenLocation"/>.
    /// </summary>
    public static void ShowSystemMenu(Form form, Point screenLocation)
    {
        ArgumentNullException.ThrowIfNull(form);
        NTSystemMenu.Show(form, screenLocation);
    }
}
