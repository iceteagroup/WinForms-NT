// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.PropertyGridInternal;

// The window procedure of the grid view (WndProc upstream): WM_SETFOCUS, WM_GETDLGCODE, WM_SYSCOLORCHANGE, the
// TTN_SHOW notification of the in-place tooltip, and the overlay presentation of the scroll bar.
internal sealed partial class PropertyGridView
{
    /// <summary>
    ///  The bounds of the label (or value) cell of a visible grid item in client coordinates, or an empty rectangle
    ///  when the item is not visible (for tests and tools).
    /// </summary>
    internal Rectangle NTGetItemBounds(GridItem item, bool value)
    {
        int row = GetRowFromGridEntry(item as GridEntry);
        return row < 0 || row >= _visibleRows ? Rectangle.Empty : GetRectangle(row, value ? RowValue : RowLabel);
    }

    /// <summary>The bounds of the outline glyph (+/-) of a visible grid item in client coordinates.</summary>
    internal Rectangle NTGetOutlineBounds(GridItem item)
    {
        Rectangle label = NTGetItemBounds(item, value: false);
        if (label.IsEmpty || item is not GridEntry entry)
        {
            return Rectangle.Empty;
        }

        Rectangle outline = entry.OutlineRectangle;
        outline.Offset(label.X, label.Y);
        return outline;
    }

    internal Control NTEditTextBox => EditTextBox;

    private List<Exception>? _ntAutomationErrors;

    /// <summary>
    ///  Commits a value as the user's edit does (CommitValue), for automation: a value the property refuses (its setter
    ///  throws) is returned as the exception instead of shown in the grid's error dialog, and the edit is reverted.
    /// </summary>
    internal Exception? NTAutomationCommit(GridEntry entry, object? value)
    {
        List<Exception>? previous = _ntAutomationErrors;
        _ntAutomationErrors = [];
        try
        {
            bool committed = CommitValue(entry, value);
            if (_ntAutomationErrors.Count > 0 || !committed)
            {
                Refresh();
                return _ntAutomationErrors.FirstOrDefault() ?? new InvalidOperationException("the grid refused the value");
            }

            return null;
        }
        finally
        {
            _ntAutomationErrors = previous;
        }
    }

    internal Control NTDropDownButton => DropDownButton;

    internal Control NTDialogButton => DialogButton;

    internal ListBox NTDropDownListBox => DropDownListBox;

    internal Control? NTDropDownHolder => _dropDownHolder;

    /// <summary>
    ///  TTN_SHOW: move the tooltip over the text of the label or value under the mouse (or over the edit box).
    ///  Returns <see langword="false"/> to let the tooltip use its default position.
    /// </summary>
    private bool NTOnToolTipShowing(Control tool)
    {
        if (tool == _editTextBox)
        {
            _editTextBox.OnToolTipShowing();
            return true;
        }

        // We want to move the tooltip over where our text would be.
        Point mouseLoc = PointToClient(Cursor.Position);
        mouseLoc = FindPosition(mouseLoc.X, mouseLoc.Y);
        if (mouseLoc == InvalidPosition)
        {
            return false;
        }

        GridEntry? curEntry = GetGridEntryFromRow(mouseLoc.Y);
        if (curEntry is null)
        {
            return false;
        }

        // Get the proper rectangle.
        Rectangle itemRect = GetRectangle(mouseLoc.Y, mouseLoc.X);
        Point tipPt;

        // If we need a tooltip, move the tooltip control to that point.
        if (mouseLoc.X == RowLabel)
        {
            Point client = PointToClient(Cursor.Position);
            tipPt = curEntry.GetLabelToolTipLocation(client.X - itemRect.X, client.Y - itemRect.Y);
        }
        else if (mouseLoc.X == RowValue)
        {
            tipPt = curEntry.ValueToolTipLocation;
        }
        else
        {
            return false;
        }

        if (tipPt == InvalidPoint)
        {
            return false;
        }

        itemRect.Offset(tipPt);
        PositionTooltip(this, ToolTip, itemRect);
        return true;
    }

    // WM_SETFOCUS: if we get focus in the error state, make sure we push it back to the edit.
    internal override void NTOnSetFocus()
    {
        base.NTOnSetFocus();
        if (!InPropertySet && EditTextBox.Visible && (_errorState != ErrorState.None || !CommitEditTextBox()))
        {
            EditTextBox.Focus();
        }
    }

    // WM_GETDLGCODE.
    internal override NTDialogCodes NTDialogCode
    {
        get
        {
            NTDialogCodes codes = NTDialogCodes.WantChars | NTDialogCodes.WantArrows;

            // If we're going backwards, we don't want the tab. Otherwise we only want it if we have an edit.
            if (_selectedGridEntry is not null && (ModifierKeys & Keys.Shift) == 0 && _editTextBox is { Visible: true })
            {
                codes |= NTDialogCodes.WantTab;
            }

            return codes;
        }
    }

    // WM_SYSCOLORCHANGE.
    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        Invalidate();
    }

    /// <summary>Overlay scroll bars: the scroll bar child has a zero thickness and its indicator is drawn over the rows.</summary>
    private void NTAttachOverlayScrollBar(VScrollBar scrollBar)
        => scrollBar.NTEngine.AttachOverlay(this, () => scrollBar.Visible, () => new Rectangle(1, 1, Width - 2, Height - 2));

    /// <summary>
    ///  SystemEvents.UserPreferenceChanged (Color): the theme changed. What <see cref="OnSysColorChange"/> does (the
    ///  event args type throws PlatformNotSupportedException outside Windows).
    /// </summary>
    private void NTOnThemeChanged(object? sender, EventArgs e) => SetFlag(Flags.NeedUpdateUIBasedOnFont, true);

    /// <summary>The scroll bar metrics may have changed (scroll bar mode): lay the scroll bar out again.</summary>
    internal override void NTOnMetricsChanged()
    {
        LayoutWindow(invalidate: true);
        if (_scrollBar is not null)
        {
            SetScrollbarLength();
        }
    }
}
