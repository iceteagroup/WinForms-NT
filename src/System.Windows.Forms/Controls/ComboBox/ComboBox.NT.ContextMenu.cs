// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// The context menu of the edit field (DropDown and Simple styles): the native combo box's EDIT child shows its menu
// (Undo, Cut, Copy, Paste, Delete, Select All) on a right click or Shift+F10 when the combo box has no ContextMenuStrip.
public partial class ComboBox
{
    private NTEditContextMenu? _ntEditMenu;

    /// <summary>The edit menu, once shown.</summary>
    internal NTEditContextMenu? NTEditMenu => _ntEditMenu;

    internal override bool NTHasBuiltInContextMenu => NTHasEdit && NTEditContextMenu.ShownOnLongPress;

    internal override void NTOnContextMenu(Point clientLocation, bool keyboardActivated)
    {
        // ComboBox.ChildWndProc(WM_CONTEXTMENU): the combo box's ContextMenuStrip first, else the edit's own menu for a
        // click in the edit field; elsewhere (the button, the list of a simple combo box) the default handling.
        bool inEdit = keyboardActivated || (NTEditRectangle.Contains(clientLocation) && !NTButtonRectangle.Contains(clientLocation));
        if (ContextMenuStrip is not null || !NTHasEdit || !inEdit || !Enabled || !IsHandleCreated || IsDisposed)
        {
            base.NTOnContextMenu(clientLocation, keyboardActivated);
            return;
        }

        if (_ntDroppedDown)
        {
            NTCloseUp(commit: false);
        }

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

    private sealed class EditMenuTarget(ComboBox owner) : NTEditContextMenu.Target
    {
        private NTTextEditor Editor => owner.NTEditor;

        internal override bool CanUndo => Editor.CanUndo;

        internal override bool ReadOnly => false;

        internal override bool IsPassword => false;

        internal override int TextLength => Editor.TextLength;

        internal override int SelectionStart => Editor.SelectionStart;

        internal override int SelectionLength => Editor.SelectionLength;

        internal override void Undo() => Editor.Undo();

        internal override void Cut() => Editor.Cut();

        internal override void Copy() => Editor.Copy();

        internal override void Paste() => Editor.Paste();

        internal override void Delete()
        {
            if (Editor.SelectionLength > 0)
            {
                Editor.Delete();
            }
        }

        internal override void SelectAll() => Editor.SelectAll();
    }
}
