// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.PropertyGridInternal;

internal partial class PropertyGridView
{
    private sealed partial class GridViewTextBox : TextBox, IMouseHookClient
    {
        private bool _filter;

        private readonly MouseHook _mouseHook;

        public GridViewTextBox(PropertyGridView gridView)
        {
            PropertyGridView = gridView;
            _mouseHook = new MouseHook(this, this, gridView);
        }

        internal PropertyGridView PropertyGridView { get; }

        public bool InSetText { get; private set; }

        /// <summary>
        ///  Setting this to true will cause this <see cref="GridViewTextBox"/> to always
        ///  report that it is not focused.
        /// </summary>
        public bool HideFocusState { private get; set; }

        public bool Filter
        {
            get => _filter;
            set => _filter = value;
        }

        public override bool Focused => !HideFocusState && base.Focused;

        [AllowNull]
        public override string Text
        {
            get => base.Text;
            set
            {
                InSetText = true;
                base.Text = value;
                InSetText = false;
            }
        }

        public bool DisableMouseHook
        {
            set => _mouseHook.DisableMouseHook = value;
        }

        public bool HookMouseDown
        {
            get => _mouseHook.HookMouseDown;
            set
            {
                _mouseHook.HookMouseDown = value;
                if (value)
                {
                    Focus();
                }
            }
        }

        protected override void DestroyHandle()
        {
            _mouseHook.HookMouseDown = false;
            base.DestroyHandle();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _mouseHook.Dispose();
            }

            base.Dispose(disposing);
        }

        public void FilterKeyPress(char keyChar)
        {
            if (IsInputChar(keyChar))
            {
                Focus();
                SelectAll();
                // NT: PostMessage(WM_CHAR) upstream. The grid view has handled its own key press already, so the
                // character is typed now: posting it would put it after the next characters typed (now in the box).
                NTKeyboard.ProcessChar(this, keyChar, sysChar: false);
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            // Overridden to handle TAB key.
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Escape:
                case Keys.Tab:
                case Keys.F4:
                case Keys.F1:
                case Keys.Return:
                    return false;
            }

            if (PropertyGridView.EditTextBoxNeedsCommit)
            {
                return false;
            }

            return base.IsInputKey(keyData);
        }

        protected override bool IsInputChar(char keyChar) => (Keys)keyChar switch
        {
            // Overridden to handle TAB key.
            Keys.Tab or Keys.Return => false,
            _ => base.IsInputChar(keyChar),
        };

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);

            // MSAA Event:
            AccessibilityNotifyClients(AccessibleEvents.Focus, childID: -1);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            // This is because on a dialog we may not get a chance to pre-process.
            if (ProcessDialogKey(e.KeyData))
            {
                e.Handled = true;
                return;
            }

            base.OnKeyDown(e);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (!IsInputChar(e.KeyChar))
            {
                e.Handled = true;
                return;
            }

            base.OnKeyPress(e);
        }

        public bool OnClickHooked() => !PropertyGridView.CommitEditTextBox();

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);

            if (!Focused)
            {
                using Graphics graphics = CreateGraphics();
                if (PropertyGridView.SelectedGridEntry is not null &&
                    ClientRectangle.Width <= PropertyGridView.SelectedGridEntry.GetValueTextWidth(Text, graphics, Font))
                {
                    PropertyGridView.ToolTip.ToolTip = PasswordProtect ? "" : Text;
                }
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Make sure we allow the Edit to handle ctrl-z.
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Z:
                case Keys.C:
                case Keys.X:
                case Keys.V:
                    if (((keyData & Keys.Control) != 0) && ((keyData & Keys.Shift) == 0) && ((keyData & Keys.Alt) == 0))
                    {
                        return false;
                    }

                    break;

                case Keys.A:
                    if (((keyData & Keys.Control) != 0) && ((keyData & Keys.Shift) == 0) && ((keyData & Keys.Alt) == 0))
                    {
                        SelectAll();
                        return true;
                    }

                    break;

                case Keys.Insert:
                    if (((keyData & Keys.Alt) == 0))
                    {
                        if (((keyData & Keys.Control) != 0) ^ ((keyData & Keys.Shift) == 0))
                        {
                            return false;
                        }
                    }

                    break;

                case Keys.Delete:
                    if (((keyData & Keys.Control) == 0) && ((keyData & Keys.Shift) != 0) && ((keyData & Keys.Alt) == 0))
                    {
                        return false;
                    }
                    else if (((keyData & Keys.Control) == 0) && ((keyData & Keys.Shift) == 0) && ((keyData & Keys.Alt) == 0))
                    {
                        // If this is just the delete key and we're on a non-text editable property that
                        // is resettable, reset it now.
                        if (PropertyGridView.SelectedGridEntry is not null
                            && !PropertyGridView.SelectedGridEntry.Enumerable
                            && !PropertyGridView.SelectedGridEntry.IsTextEditable
                            && PropertyGridView.SelectedGridEntry.CanResetPropertyValue())
                        {
                            object? oldValue = PropertyGridView.SelectedGridEntry.PropertyValue;
                            PropertyGridView.SelectedGridEntry.ResetPropertyValue();
                            PropertyGridView.UnfocusSelection();
                            PropertyGridView.OwnerGrid.OnPropertyValueSet(PropertyGridView.SelectedGridEntry, oldValue);
                        }
                    }

                    break;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            // We don't do anything with modified keys here.
            if ((keyData & (Keys.Shift | Keys.Control | Keys.Alt)) == 0)
            {
                switch (keyData & Keys.KeyCode)
                {
                    case Keys.Return:
                        bool fwdReturn = !PropertyGridView.EditTextBoxNeedsCommit;
                        if (PropertyGridView.UnfocusSelection() && fwdReturn && PropertyGridView.SelectedGridEntry is not null)
                        {
                            PropertyGridView.SelectedGridEntry.OnValueReturnKey();
                        }

                        return true;
                    case Keys.Escape:
                        PropertyGridView.OnEscape(this);
                        return true;
                    case Keys.F4:
                        PropertyGridView.F4Selection(true);
                        return true;
                }
            }

            // For the tab key we want to commit before we allow it to be processed.
            if ((keyData & Keys.KeyCode) == Keys.Tab && ((keyData & (Keys.Control | Keys.Alt)) == 0))
            {
                return !PropertyGridView.CommitEditTextBox();
            }

            return base.ProcessDialogKey(keyData);
        }

        // WM_GETDLGCODE: arrows and characters, and every key (Tab included) while the value needs a commit.
        internal override NTDialogCodes NTDialogCode
        {
            get
            {
                NTDialogCodes codes = base.NTDialogCode | NTDialogCodes.WantArrows | NTDialogCodes.WantChars;
                if (PropertyGridView.EditTextBoxNeedsCommit || PropertyGridView.WantsTab(forward: (ModifierKeys & Keys.Shift) == 0))
                {
                    codes |= NTDialogCodes.WantAllKeys | NTDialogCodes.WantTab;
                }

                return codes;
            }
        }

        // NT: TTN_SHOW of the in-place tooltip: show it over the text of the box.
        internal void OnToolTipShowing() => PositionTooltip(this, PropertyGridView.ToolTip, ClientRectangle);

        /// <summary>
        ///  NT: the formatting rectangle puts the text exactly where <c>GridEntry.PaintValue</c> draws the value, so
        ///  that it does not move when the box shows. <c>SelectRow</c> places the box (as upstream, for the
        ///  margins of the native EDIT) 3 pixels right of the value's text rectangle, at its top, and the value is drawn
        ///  past TextRenderer's left margin; with the 1 pixel margins of <see cref="TextBoxBase"/> the text moved one
        ///  pixel right and one down when editing started (and back when it ended). The value has GDI's baseline
        ///  (<see cref="NTGdiTextMetrics"/>), which can be a pixel away from that of the text box.
        /// </summary>
        private protected override Rectangle NTFormattingRectangle
        {
            get
            {
                Size client = ClientSize;
                int left = Math.Max(0, TextRenderer.GetMargins(Font, TextFormatFlags.TextBoxControl).Left - 3);
                int top = NTGdiTextMetrics.For(Font, null)?.EngineBaselineOffset ?? 0;
                return new Rectangle(left, top, Math.Max(0, client.Width - left - 1), client.Height - top);
            }
        }

        protected override void SetVisibleCore(bool value)
        {
            // Make sure we don't have the mouse captured if we're going invisible.
            if (!value && HookMouseDown)
            {
                _mouseHook.HookMouseDown = false;
            }

            base.SetVisibleCore(value);
        }

    }
}
