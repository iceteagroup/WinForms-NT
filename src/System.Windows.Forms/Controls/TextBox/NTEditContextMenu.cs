// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  The context menu of an edit field without a <see cref="Control.ContextMenuStrip"/> (the one the native EDIT
///  control shows on a right click or Shift+F10): Undo, Cut, Copy, Paste, Delete and Select All, each enabled as
///  Windows enables it, with the shortcut keys (the same menu as WPF NT's and MAUI NT's text boxes). Used by
///  <see cref="TextBox"/>, <see cref="MaskedTextBox"/>, <see cref="RichTextBox"/> (which has no menu natively, as
///  WPF's has), the edit fields of the up-down controls, of a <see cref="DataGridView"/> cell and of a
///  <see cref="ToolStripTextBox"/>, and the edit field of a <see cref="ComboBox"/>.
/// </summary>
internal sealed class NTEditContextMenu : ContextMenuStrip
{
    private Target? _target;

    internal NTEditContextMenu()
    {
        // The same menu as WPF NT's and MAUI NT's text boxes, with the shortcut keys.
        Items.Add(Item(SR.NTEditMenuUndo, "Undo", "Ctrl+Z", t => t.Undo()));
        Items.Add(new ToolStripSeparator());
        Items.Add(Item(SR.NTEditMenuCut, "Cut", "Ctrl+X", t => t.Cut()));
        Items.Add(Item(SR.NTEditMenuCopy, "Copy", "Ctrl+C", t => t.Copy()));
        Items.Add(Item(SR.NTEditMenuPaste, "Paste", "Ctrl+V", t => PasteFromSystem(t.Paste)));
        Items.Add(Item(SR.NTEditMenuDelete, "Delete", "Del", t => t.Delete()));
        Items.Add(new ToolStripSeparator());
        Items.Add(Item(SR.NTEditMenuSelectAll, "SelectAll", "Ctrl+A", t => t.SelectAll()));
    }

    /// <summary>
    ///  Whether a long press in a text box is a right click that shows this menu: not where a long press already
    ///  selects with the system's handles and shows the system's edit menu (Android and iOS, <see cref="NativeUI.TextSelection"/>).
    /// </summary>
    internal static bool ShownOnLongPress
        => !(OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()) || NativeUI.TextSelection != NativeUIMode.Native;

    /// <summary>The edit field the menu works on, and the state of its items.</summary>
    internal abstract class Target
    {
        internal abstract bool CanUndo { get; }

        internal abstract bool ReadOnly { get; }

        internal abstract bool IsPassword { get; }

        internal abstract int TextLength { get; }

        internal abstract int SelectionStart { get; }

        internal abstract int SelectionLength { get; }

        internal abstract void Undo();

        internal abstract void Cut();

        internal abstract void Copy();

        internal abstract void Paste();

        internal abstract void Delete();

        internal abstract void SelectAll();
    }

    /// <summary>Shows the menu for <paramref name="target"/> at a client point of <paramref name="owner"/> (the middle for Shift+F10).</summary>
    internal void Show(Control owner, Target target, Point clientLocation, bool keyboardActivated)
    {
        _target = target;
        bool hasSelection = target.SelectionLength > 0;
        bool canPaste = !target.ReadOnly && (Clipboard.ContainsText() || SystemClipboardRefresh is not null);
        Items["Undo"]!.Enabled = target.CanUndo && !target.ReadOnly;
        Items["Cut"]!.Enabled = hasSelection && !target.ReadOnly && !target.IsPassword;
        Items["Copy"]!.Enabled = hasSelection && !target.IsPassword;
        Items["Paste"]!.Enabled = canPaste;
        Items["Delete"]!.Enabled = hasSelection && !target.ReadOnly;
        Items["SelectAll"]!.Enabled = target.TextLength > 0 && (target.SelectionStart > 0 || target.SelectionLength < target.TextLength);
        RightToLeft = owner.RightToLeft;
        Point point = keyboardActivated ? new Point(owner.Width / 2, owner.Height / 2) : clientLocation;
        ShowInternal(owner, point, keyboardActivated);
    }

    /// <summary>
    ///  The platform's clipboard when it only sees the system's clipboard on a paste key (the browser): a menu's Paste
    ///  reads the system's clipboard first.
    /// </summary>
    private static INTClipboardRefresh? SystemClipboardRefresh
        => NTPlatform.IsInitialized ? NTPlatform.Current.Clipboard as INTClipboardRefresh : null;

    private static void PasteFromSystem(Action paste)
    {
        if (SystemClipboardRefresh is { } refresh)
        {
            refresh.RefreshThen(paste);
        }
        else
        {
            paste();
        }
    }

    private ToolStripMenuItem Item(string text, string name, string shortcut, Action<Target> action)
        => new(text, null, (s, e) =>
        {
            if (_target is { } target)
            {
                action(target);
            }
        })
        { Name = name, ShortcutKeyDisplayString = shortcut };
}

/// <summary>
///  A platform clipboard that sees the system's clipboard only on a paste key (the browser's paste event), so a paste
///  from a menu has to read it first.
/// </summary>
internal interface INTClipboardRefresh
{
    /// <summary>
    ///  Reads the system's clipboard (asynchronously: the browser may ask the user), then runs <paramref name="then"/>,
    ///  also when the read was refused (the clipboard is then the last one the application saw).
    /// </summary>
    void RefreshThen(Action then);
}
