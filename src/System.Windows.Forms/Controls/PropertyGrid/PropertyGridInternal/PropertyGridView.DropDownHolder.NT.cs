// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.PropertyGridInternal;

internal partial class PropertyGridView
{
    // The native holder was a WS_POPUP tool window with a one pixel border, activated to give the focus to the hosted
    // control and closed by a mouse hook (clicks outside) or WM_ACTIVATE (another window activated). In WinForms-NT it
    // is a popup (Control.NTShowPopup) that takes the keyboard; the popup manager closes it on clicks outside and
    // when the application is deactivated.
    internal sealed partial class DropDownHolder
    {
        /// <summary>Shows the holder at <paramref name="screenBounds"/>, owned by the grid view's window.</summary>
        internal void ShowPopup(Rectangle screenBounds)
        {
            NTShowPopup(
                _gridView,
                screenBounds,
                new NTPopupOptions
                {
                    TakesKeyboard = true,
                    AutoClose = true,
                });

            // The popup was registered before its platform window existed: register it again so that it receives
            // the keyboard (NTWindowManager.KeyboardPopup), as ToolStripDropDown does.
            if (Visible && NTIsPopupOpen)
            {
                NTPopupManager.Register(this);
            }
        }

        internal override bool NTCanActivate => false;

        /// <summary>
        ///  WM_ACTIVATE(WA_INACTIVE): the native holder was activated with the focus of the hosted control and closed
        ///  when another window (not owned by it) was activated. Here: once the focus has been inside the holder,
        ///  the holder closes when the focus goes to a control outside it, unless that control is in a modal dialog
        ///  or another popup (opened by the hosted editor).
        /// </summary>
        private void NTCheckDeactivated(ref bool hadFocus)
        {
            if (!Visible || IsDisposed)
            {
                return;
            }

            Control? focused = NTWindowManager.FocusedControl;
            if (focused is not null && (focused == this || Contains(focused)))
            {
                hadFocus = true;
                return;
            }

            if (!hadFocus || focused is null)
            {
                return;
            }

            Control top = focused;
            while (top.ParentInternal is not null)
            {
                top = top.ParentInternal;
            }

            if (top is Form { Modal: true } || (top != this && top.NTIsPopupOpen))
            {
                return;
            }

            _gridView.CloseDropDownInternal(resetFocus: false);
        }

        internal override void NTOnPopupCloseRequested(NTPopupCloseReason reason)
        {
            switch (reason)
            {
                case NTPopupCloseReason.Keyboard:
                    _gridView.OnEscape(this);
                    break;
                default:
                    // OnClickHooked / WM_ACTIVATE(WA_INACTIVE): close without resetting the focus.
                    _gridView.CloseDropDownInternal(resetFocus: false);
                    break;
            }

            if (Visible)
            {
                NTHidePopup();
            }
        }

        // WS_BORDER.
        internal override Padding NTNonClientPadding => new(DropDownHolderBorder);

        internal override void NTPaintNonClient(Graphics g)
        {
            using var pen = SystemColors.WindowFrame.GetCachedPenScope();
            g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using var brush = BackColor.GetCachedSolidBrushScope();
            e.Graphics.FillRectangle(brush, ClientRectangle);
        }
    }
}
