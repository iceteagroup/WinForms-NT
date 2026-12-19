// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// The context menu of the native EDIT control (Undo, Cut, Copy, Paste, Delete, Select All), shown on a right click or
// Shift+F10 when the text box has no ContextMenuStrip: NTEditContextMenu.
public abstract partial class TextBoxBase
{
    private NTEditContextMenu? _ntEditMenu;

    /// <summary>The edit menu, once shown.</summary>
    internal NTEditContextMenu? NTEditMenu => _ntEditMenu;

    /// <summary>
    ///  Whether the control shows the edit menu when it has no <see cref="Control.ContextMenuStrip"/> (the EDIT
    ///  control's menu; a RichTextBox shows it too, as WPF NT's and MAUI NT's rich text boxes do).
    /// </summary>
    private protected virtual bool NTShowsEditMenu => true;

    internal override bool NTHasBuiltInContextMenu => ShortcutsEnabled && NTShowsEditMenu && NTEditContextMenu.ShownOnLongPress;

    internal override void NTOnContextMenu(Point clientLocation, bool keyboardActivated)
    {
        // TextBoxBase.WndProc(WM_CONTEXTMENU): the text box's own ContextMenuStrip; else, with ShortcutsEnabled, the
        // EDIT control's menu (never a parent's: EDIT does not pass the message on); without ShortcutsEnabled nothing
        // (WmTextBoxContextMenu).
        if (ContextMenuStrip is { } contextMenuStrip)
        {
            Point point = keyboardActivated ? new Point(Width / 2, Height / 2) : clientLocation;
            contextMenuStrip.ShowInternal(this, point, keyboardActivated);
            return;
        }

        if (!ShortcutsEnabled)
        {
            return;
        }

        if (!NTShowsEditMenu)
        {
            base.NTOnContextMenu(clientLocation, keyboardActivated);
            return;
        }

        if (!Enabled || IsDisposed)
        {
            return;
        }

        // The EDIT control takes the focus before it shows its menu.
        if (CanFocus && !Focused)
        {
            Focus();
        }

        _ntEditMenu ??= new NTEditContextMenu();
        _ntEditMenu.Show(this, new EditMenuTarget(this), clientLocation, keyboardActivated);
    }

    private void NTDisposeEditMenu()
    {
        _ntEditMenu?.Dispose();
        _ntEditMenu = null;
    }

    private sealed class EditMenuTarget(TextBoxBase owner) : NTEditContextMenu.Target
    {
        internal override bool CanUndo => owner.CanUndo;

        internal override bool ReadOnly => owner.ReadOnly;

        internal override bool IsPassword => owner.PasswordProtect;

        internal override int TextLength => owner.TextLength;

        internal override int SelectionStart => owner.SelectionStart;

        internal override int SelectionLength => owner.SelectionLength;

        internal override void Undo() => owner.Undo();

        internal override void Cut() => owner.Cut();

        internal override void Copy() => owner.Copy();

        internal override void Paste()
        {
            if (!owner.ReadOnly)
            {
                owner.Paste();
            }
        }

        // WM_CLEAR.
        internal override void Delete()
        {
            if (!owner.ReadOnly)
            {
                owner.NTClearCore();
            }
        }

        internal override void SelectAll() => owner.SelectAll();
    }
}
