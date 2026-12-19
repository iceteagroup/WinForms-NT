// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

public partial class ToolStrip
{
    internal sealed class RestoreFocusMessageFilter : IMessageFilter
    {
        private readonly ToolStrip _ownerToolStrip;

        public RestoreFocusMessageFilter(ToolStrip ownerToolStrip)
        {
            _ownerToolStrip = ownerToolStrip;
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (_ownerToolStrip.Disposing || _ownerToolStrip.IsDisposed || _ownerToolStrip.IsDropDown)
            {
                return false;
            }

            // if the app has changed activation, restore focus

            switch (m.Msg)
            {
                case Message.WM_LBUTTONDOWN:
                case Message.WM_RBUTTONDOWN:
                case Message.WM_MBUTTONDOWN:
                    if (_ownerToolStrip.ContainsFocus)
                    {
                        // If we've clicked on something that's not a child of the toolstrip and we currently have focus, restore it.
                        Control? clicked = Control.FromHandle(m.HWnd);
                        if (clicked is not null && clicked != _ownerToolStrip && !_ownerToolStrip.Contains(clicked))
                        {
                            if (ToolStripManager.GetRootWindow(clicked) == ToolStripManager.GetRootWindow(_ownerToolStrip))
                            {
                                // Only RestoreFocus if the control is in the root window and isn't on the toolstrip.
                                RestoreFocusInternal();
                            }
                        }
                    }

                    return false;

                default:
                    return false;
            }
        }

        private void RestoreFocusInternal()
        {
            _ownerToolStrip.BeginInvoke(new BooleanMethodInvoker(_ownerToolStrip.RestoreFocusInternal), [ToolStripManager.ModalMenuFilter.InMenuMode]);
            Application.RemoveMessageFilter(this);
        }
    }
}
