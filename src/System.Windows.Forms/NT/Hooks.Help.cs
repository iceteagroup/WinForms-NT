// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

// Core hook for the help system (HelpProvider, Control.HelpRequested).
public partial class Control
{
    /// <summary>
    ///  WM_HELP (Control.WmHelp): F1 was pressed and not processed. Raises <see cref="HelpRequested"/> with the
    ///  mouse position; unhandled requests bubble to the parent (<see cref="OnHelpRequested"/>).
    /// </summary>
    internal void NTOnHelpKey()
    {
        HelpEventArgs hevent = new(MousePosition);
        OnHelpRequested(hevent);
    }
}
