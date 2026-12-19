// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// Input of the managed list view: keyboard navigation per view and type-ahead (WM_KEYDOWN, WM_CHAR, LVN_KEYDOWN),
// mouse selection with Shift/Ctrl and the marquee, activation (LVN_ITEMACTIVATE), drag detection (LVN_BEGINDRAG),
// check boxes, groups (collapse, task link), the column header (HDN_* : click, resize, reorder), label editing
// (LVN_BEGINLABELEDIT/LVN_ENDLABELEDIT with a TextBox overlay) and item tooltips (LVN_GETINFOTIP).
public partial class ListView
{
    // Mouse press on an item (drag detection, deferred selection, label edit on click).
    private int _ntPressIndex = -1;
    private Point _ntPressPoint;
    private MouseButtons _ntPressButton;
    private int _ntDeferredSelect = -1;
    private bool _ntEditOnMouseUp;
    private bool _ntActivateOnMouseUp;
    private int _ntMouseDownIndex = -1;

    // Marquee selection (content coordinates).
    private bool _ntMarqueePending;
    private bool _ntMarqueeActive;
    private Point _ntMarqueeStart;
    private Point _ntMarqueeEnd;
    private HashSet<int>? _ntMarqueeInitial;
    private HashSet<int> _ntMarqueeSelected = [];
    private bool _ntMarqueeToggle;
    private NTTimer? _ntScrollTimer;

    // Groups under the mouse.
    private ListViewGroup? _ntHotGroup;
    private bool _ntHotGroupButton;
    private bool _ntHotGroupTask;

    // Column header: hot item, pressed item, resize and drag.
    private int _ntHotHeader = -1;
    private ColumnHeader? _ntPressedHeaderColumn;
    private bool _ntHeaderPressed;
    private bool _ntHeaderTracking;
    private ColumnHeader? _ntResizeColumn;
    private int _ntResizeStartX;
    private int _ntResizeStartWidth;
    private int _ntResizeCancelledWidth = -1;
    private bool _ntHeaderDividerHot;
    private Point _ntHeaderPressPoint;
    private ColumnHeader? _ntDragColumn;
    private int _ntDragColumnX;
    private int _ntDragOffset;

    // Type-ahead search.
    private string _ntSearch = string.Empty;
    private long _ntSearchTicks;

    // Hover (ItemMouseHover, HoverSelection) and item tooltips.
    private int _ntMouseIndex = -1;
    private NTTimer? _ntHoverTimer;
    private NTTimer? _ntToolTipTimer;
    private ToolTip? _ntItemToolTip;
    private int _ntToolTipIndex = -1;

    // Label editing.
    private NTLabelEditBox? _ntEditBox;
    private int _ntEditIndex = -1;
    private bool _ntEndingEdit;
    private NTTimer? _ntEditTimer;
    private int _ntEditTimerIndex = -1;

    /// <summary>The time after which a typed character starts a new incremental search.</summary>
    internal static int NTSearchTimeout { get; set; } = 1000;

    // ------------------------------------------------------------------------------------------------------------
    // Invalidation helpers
    // ------------------------------------------------------------------------------------------------------------

    internal void NTInvalidateItem(int index)
    {
        if (!IsHandleCreated || _ntLayoutDirty)
        {
            Invalidate();
            return;
        }

        Rectangle r = NTCellRect(index);
        if (r.IsEmpty)
        {
            return;
        }

        if (_viewStyle == View.Details)
        {
            r = new Rectangle(0, r.Top, ClientSize.Width, r.Height);
        }
        else if (_viewStyle == View.LargeIcon)
        {
            // The label of the focused item can extend below the cell.
            r.Height += 4 * FontHeight;
        }

        r.Inflate(2, 2);
        Invalidate(r);
    }

    private void NTInvalidateHeader()
    {
        if (IsHandleCreated && _ntHeaderHeight > 0)
        {
            Invalidate(new Rectangle(0, 0, ClientSize.Width, _ntHeaderHeight));
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Keyboard
    // ------------------------------------------------------------------------------------------------------------

    internal override NTDialogCodes NTDialogCode => NTDialogCodes.WantArrows | NTDialogCodes.WantChars;

    internal override void NTDefaultKeyDown(KeyEventArgs e)
    {
        if (e.Alt)
        {
            base.NTDefaultKeyDown(e);
            return;
        }

        NTEnsureLayout();
        Keys key = e.KeyCode;
        if (key == Keys.Escape && _ntMoveOrigins is not null)
        {
            NTEndItemMove(cancel: true);
            e.Handled = true;
            return;
        }

        bool control = e.Control;
        bool shift = e.Shift;
        int count = NTCount;
        switch (key)
        {
            case Keys.Up:
            case Keys.Down:
            case Keys.Left:
            case Keys.Right:
            case Keys.Home:
            case Keys.End:
            case Keys.PageUp:
            case Keys.PageDown:
                if (_viewStyle == View.Details && key is Keys.Left or Keys.Right)
                {
                    // Report view: Left and Right scroll horizontally.
                    NTScrollTo(_ntScrollX + (key == Keys.Left ? -FontHeight : FontHeight), _ntScrollY);
                    return;
                }

                if (count == 0)
                {
                    return;
                }

                int target = NTNavigate(_ntFocusedIndex, key);
                if (target >= 0)
                {
                    NTMoveFocus(target, control, shift);
                }

                return;
            case Keys.Space:
                NTOnSpace(control);
                return;
            case Keys.Return:
                if (_ntFocusedIndex >= 0 && NTSelectedCount > 0)
                {
                    OnItemActivate(EventArgs.Empty);
                }

                return;
            case Keys.F2:
                if (LabelEdit && _ntFocusedIndex >= 0)
                {
                    NTBeginEdit(_ntFocusedIndex);
                }

                return;
            case Keys.Add when control:
                if (_viewStyle == View.Details && _columnHeaders is not null)
                {
                    // Ctrl+Plus sizes every column to its content.
                    for (int i = 0; i < _columnHeaders.Length; i++)
                    {
                        SetColumnWidth(i, ColumnHeaderAutoResizeStyle.ColumnContent);
                    }
                }

                return;
        }

        base.NTDefaultKeyDown(e);
    }

    /// <summary>Space: toggles the check box of the focused item (and the selected ones), or selects it.</summary>
    private void NTOnSpace(bool control)
    {
        int focused = _ntFocusedIndex;
        if (focused < 0)
        {
            return;
        }

        if (control && MultiSelect)
        {
            NTSetSelected(focused, !NTIsSelected(focused));
            _ntAnchorIndex = focused;
            return;
        }

        if (CheckBoxes)
        {
            ListViewItem focusedItem = NTItem(focused);
            bool check = !focusedItem.Checked;
            if (!VirtualMode)
            {
                // LVN_KEYDOWN: the selected items follow the focused one.
                foreach (int index in NTSelectedIndices)
                {
                    if (index != focused)
                    {
                        _listViewItems[index].Checked = check;
                    }
                }
            }

            focusedItem.Checked = check;
            return;
        }

        if (!NTIsSelected(focused))
        {
            NTSetSelected(focused, true);
        }
    }

    /// <summary>Moves the focus with the keyboard: Ctrl moves only the focus, Shift extends the selection.</summary>
    private void NTMoveFocus(int target, bool control, bool shift)
    {
        if (shift && MultiSelect)
        {
            int anchor = _ntAnchorIndex >= 0 && _ntAnchorIndex < NTCount ? _ntAnchorIndex : Math.Max(0, _ntFocusedIndex);
            NTSelectVisualRange(anchor, target, clearOthers: !control);
            _ntAnchorIndex = anchor;
        }
        else if (!control || !MultiSelect)
        {
            NTSelectOnly(target);
            _ntAnchorIndex = target;
        }

        NTSetFocused(target);
        NTEnsureVisible(target, partialOk: false);
    }

    /// <summary>Selects one item and deselects the others.</summary>
    private void NTSelectOnly(int index)
    {
        NTClearSelection(index);
        NTSetSelected(index, true);
    }

    /// <summary>Selects the items between two items in visual order (Shift selection).</summary>
    private void NTSelectVisualRange(int from, int to, bool clearOthers)
    {
        int a = NTVisualPos(from);
        int b = NTVisualPos(to);
        if (a < 0 || b < 0)
        {
            NTSelectOnly(to);
            return;
        }

        if (a > b)
        {
            (a, b) = (b, a);
        }

        if (VirtualMode || !_ntGrouped)
        {
            // Visual order is the index order: ranges (one notification in virtual mode).
            if (clearOthers)
            {
                foreach (int index in NTSelectedIndices)
                {
                    if (index < a || index > b)
                    {
                        if (VirtualMode)
                        {
                            NTClearOutsideRange(a, b);
                            break;
                        }

                        NTSetSelected(index, false);
                    }
                }
            }

            NTSelectRange(a, b, true);
            return;
        }

        HashSet<int> range = [];
        for (int v = a; v <= b; v++)
        {
            range.Add(NTItemAtVisual(v));
        }

        if (clearOthers)
        {
            foreach (int index in NTSelectedIndices)
            {
                if (!range.Contains(index))
                {
                    NTSetSelected(index, false);
                }
            }
        }

        for (int v = a; v <= b; v++)
        {
            NTSetSelected(NTItemAtVisual(v), true);
        }
    }

    private void NTClearOutsideRange(int a, int b)
    {
        int count = _virtualListSize;
        if (a > 0)
        {
            NTSelectRange(0, a - 1, false);
        }

        if (b < count - 1)
        {
            NTSelectRange(b + 1, count - 1, false);
        }
    }

    /// <summary>The item reached from an item with a navigation key in the current view.</summary>
    private int NTNavigate(int from, Keys key)
    {
        int visualCount = _ntVisualCount;
        if (visualCount == 0)
        {
            return -1;
        }

        int vp = from >= 0 ? NTVisualPos(from) : -1;
        if (vp < 0)
        {
            return NTItemAtVisual(key is Keys.End ? visualCount - 1 : 0);
        }

        int page = NTPageSize();
        int target = vp;
        switch (key)
        {
            case Keys.Home:
                target = 0;
                break;
            case Keys.End:
                target = visualCount - 1;
                break;
            case Keys.PageUp:
                target = NTPageTarget(vp, -1, page);
                break;
            case Keys.PageDown:
                target = NTPageTarget(vp, 1, page);
                break;
            default:
                target = NTStep(vp, key);
                break;
        }

        return NTItemAtVisual(Math.Clamp(target, 0, visualCount - 1));
    }

    /// <summary>The number of rows (or columns in the List view) in a page.</summary>
    private int NTPageSize()
    {
        Size client = ClientSize;
        return _ntColumnMajor
            ? Math.Max(1, client.Width / Math.Max(1, _ntCell.Width))
            : Math.Max(1, (client.Height - NTItemsTop) / Math.Max(1, _ntCell.Height));
    }

    /// <summary>PageUp/PageDown: the first (last) fully visible item, then a page further.</summary>
    private int NTPageTarget(int vp, int direction, int page)
    {
        if (_viewStyle is View.Details or View.List)
        {
            int index = NTItemAtVisual(vp);
            Rectangle client = new(0, NTItemsTop, ClientSize.Width, Math.Max(0, ClientSize.Height - NTItemsTop));
            List<int> fully = [];
            foreach (int visible in NTVisibleItems(client))
            {
                Rectangle cell = NTCellRect(visible);
                bool inside = _ntColumnMajor ? cell.Left >= 0 && cell.Right <= client.Right : cell.Top >= client.Top && cell.Bottom <= client.Bottom;
                if (inside)
                {
                    fully.Add(NTVisualPos(visible));
                }
            }

            if (fully.Count > 0)
            {
                int edge = direction < 0 ? fully.Min() : fully.Max();
                if (vp != edge)
                {
                    return edge;
                }
            }

            int perPage = _ntColumnMajor ? page * _ntRowsPerColumn : page;
            _ = index;
            return vp + (direction * Math.Max(1, perPage - 1));
        }

        // Icon views: a page of rows in the same column.
        int target = vp;
        for (int i = 0; i < page; i++)
        {
            int next = NTStep(target, direction < 0 ? Keys.Up : Keys.Down);
            if (next == target)
            {
                break;
            }

            target = next;
        }

        return target;
    }

    /// <summary>One step with an arrow key, in visual positions.</summary>
    private int NTStep(int vp, Keys key)
    {
        if (NTUsesFreePositions)
        {
            // Without groups the visual positions are the indices.
            return NTFreeStep(vp, key);
        }

        int index = NTItemAtVisual(vp);
        NTSection section = NTSectionOf(index);
        int ordinal = vp - section.VisualStart;
        int sectionIndex = _ntSections.IndexOf(section);
        if (_ntColumnMajor)
        {
            return key switch
            {
                Keys.Up => vp - 1,
                Keys.Down => vp + 1,
                Keys.Left => vp - _ntRowsPerColumn >= 0 ? vp - _ntRowsPerColumn : vp,
                Keys.Right => Math.Min(_ntVisualCount - 1, vp + _ntRowsPerColumn),
                _ => vp,
            };
        }

        int cols = Math.Max(1, _ntCols);
        int row = ordinal / cols;
        int col = ordinal % cols;
        switch (key)
        {
            case Keys.Left:
                return col > 0 ? vp - 1 : vp;
            case Keys.Right:
                return col < cols - 1 && ordinal + 1 < section.Count ? vp + 1 : vp;
            case Keys.Up:
                if (row > 0)
                {
                    return vp - cols;
                }

                // The last row of the previous (visible) section, same column.
                for (int s = sectionIndex - 1; s >= 0; s--)
                {
                    NTSection previous = _ntSections[s];
                    if (previous.Collapsed || previous.Count == 0)
                    {
                        continue;
                    }

                    int lastRow = (previous.Count - 1) / cols;
                    int target = Math.Min((lastRow * cols) + col, previous.Count - 1);
                    return previous.VisualStart + target;
                }

                return vp;
            case Keys.Down:
                if ((row + 1) * cols < section.Count)
                {
                    return section.VisualStart + Math.Min(ordinal + cols, section.Count - 1);
                }

                for (int s = sectionIndex + 1; s < _ntSections.Count; s++)
                {
                    NTSection next = _ntSections[s];
                    if (next.Collapsed || next.Count == 0)
                    {
                        continue;
                    }

                    return next.VisualStart + Math.Min(col, next.Count - 1);
                }

                return vp;
        }

        return vp;
    }

    /// <summary>WM_CHAR: incremental search of the item texts (LVN_ODFINDITEM in virtual mode).</summary>
    internal override void NTDefaultKeyPress(KeyPressEventArgs e)
    {
        char c = e.KeyChar;
        int count = NTCount;
        if (char.IsControl(c) || count == 0 || (c == ' ' && _ntSearch.Length == 0))
        {
            base.NTDefaultKeyPress(e);
            return;
        }

        long now = Environment.TickCount64;
        bool newSearch = now - _ntSearchTicks > NTSearchTimeout;
        _ntSearchTicks = now;
        _ntSearch = newSearch ? c.ToString() : _ntSearch + c;

        // Typing the same character again cycles through the items that start with it.
        string search = _ntSearch;
        bool sameChar = search.Length > 1 && search.All(ch => char.ToUpperInvariant(ch) == char.ToUpperInvariant(search[0]));
        if (sameChar)
        {
            search = search[..1];
        }

        int focused = _ntFocusedIndex;
        int start = newSearch || sameChar ? focused + 1 : Math.Max(focused, 0);
        if (start >= count)
        {
            start = 0;
        }

        int found = -1;
        if (VirtualMode)
        {
            SearchForVirtualItemEventArgs args = new(true, true, false, search, Point.Empty, SearchDirectionHint.Down, start);
            OnSearchForVirtualItem(args);
            found = args.Index;
            if (found < 0 && start > 0)
            {
                args = new SearchForVirtualItemEventArgs(true, true, false, search, Point.Empty, SearchDirectionHint.Down, 0);
                OnSearchForVirtualItem(args);
                found = args.Index;
            }
        }
        else
        {
            for (int i = 0; i < count; i++)
            {
                int index = (start + i) % count;
                if (NTIsItemVisibleInLayout(index) && _listViewItems[index].Text.StartsWith(search, StringComparison.CurrentCultureIgnoreCase))
                {
                    found = index;
                    break;
                }
            }
        }

        if (found >= 0 && found < count)
        {
            NTSelectOnly(found);
            _ntAnchorIndex = found;
            NTSetFocused(found);
            NTEnsureVisible(found, partialOk: false);
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Focus
    // ------------------------------------------------------------------------------------------------------------

    internal override void NTOnSetFocus()
    {
        base.NTOnSetFocus();

        // WM_SETFOCUS: the first item gets the focus rectangle when no item has it.
        if (!RecreatingHandle && _ntFocusedIndex < 0 && NTCount > 0 && Focused)
        {
            _ntFocusedIndex = 0;
        }

        Invalidate();
    }

    internal override void NTOnKillFocus()
    {
        base.NTOnKillFocus();
        _ntEditTimer?.Stop();
        Invalidate();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Mouse
    // ------------------------------------------------------------------------------------------------------------

    internal override Cursor NTCurrentCursor
    {
        get
        {
            if (_ntResizeColumn is not null || _ntHeaderDividerHot)
            {
                return Cursors.VSplit;
            }

            if (_ntHotIndex >= 0 && (_activation == ItemActivation.OneClick || (_activation == ItemActivation.TwoClick && NTIsSelected(_ntHotIndex))))
            {
                return Cursors.Hand;
            }

            if (_ntHotGroupTask)
            {
                return Cursors.Hand;
            }

            return base.NTCurrentCursor;
        }
    }

    internal override void NTOnMouseDown(Point location, MouseButtons button, int clicks)
    {
        NTHideItemToolTip();
        _ntEditTimer?.Stop();
        if (_ntEditBox is not null)
        {
            NTEndEdit(cancel: false);
        }

        NTEnsureLayout();
        if (location.Y < _ntHeaderHeight)
        {
            NTHeaderMouseDown(location, button, clicks);
            return;
        }

        bool cancelLabelEdit = LabelEdit && _viewStyle == View.Details && NTHitTest(location, out int hitSub, out _, out _) is int hitIndex
            && hitIndex >= 0 && hitSub > 0 && NTIsSelected(hitIndex);

        _listViewState[LISTVIEWSTATE_mouseUpFired] = false;
        _listViewState[LISTVIEWSTATE_expectingMouseUp] = true;
        ItemCollectionChangedInMouseDown = false;
        _downButton = button;
        bool hadFocus = Focused;
        if (CanFocus && !Focused)
        {
            Focus();
        }

        // WmMouseDown: MouseDown is raised before the native processing.
        base.NTOnMouseDown(location, button, clicks);
        if (ValidationCancelled || IsDisposed)
        {
            return;
        }

        if (cancelLabelEdit)
        {
            CancelPendingLabelEdit();
        }

        int index = NTHitTest(location, out int subItem, out ListViewHitTestLocations hit, out ListViewGroup? group);
        bool onItem = index >= 0 && (hit & (ListViewHitTestLocations.Image | ListViewHitTestLocations.Label | ListViewHitTestLocations.StateImage)) != 0;
        _ntMouseDownIndex = onItem ? index : -1;
        bool control = (ModifierKeys & Keys.Control) != 0;
        bool shift = (ModifierKeys & Keys.Shift) != 0;

        if (group is not null && index < 0)
        {
            if (button == MouseButtons.Left)
            {
                NTGroupMouseDown(group, location, clicks);
            }

            return;
        }

        if (button == MouseButtons.Left)
        {
            if (onItem && clicks >= 2)
            {
                // NM_DBLCLK: double click on an item toggles its check box (WinForms) and activates it.
                _listViewState[LISTVIEWSTATE_doubleclickFired] = true;
                if (CheckBoxes && !VirtualMode)
                {
                    ListViewItem clicked = NTItem(index);
                    clicked.Checked = !clicked.Checked;
                }

                if (_activation == ItemActivation.Standard && hit != ListViewHitTestLocations.StateImage)
                {
                    OnItemActivate(EventArgs.Empty);
                }

                return;
            }

            if (onItem && hit == ListViewHitTestLocations.StateImage && CheckBoxes)
            {
                NTClickCheckBox(index);
                return;
            }

            if (onItem)
            {
                bool wasSelected = NTIsSelected(index);
                bool single = NTSelectedCount == 1;
                _ntEditOnMouseUp = LabelEdit && hadFocus && wasSelected && single && index == _ntFocusedIndex
                    && hit == ListViewHitTestLocations.Label && !control && !shift && (_viewStyle != View.Details || subItem <= 0);
                _ntActivateOnMouseUp = _activation == ItemActivation.OneClick || (_activation == ItemActivation.TwoClick && wasSelected);
                NTClickItem(index, control, shift, rightButton: false);
                NTStartPress(index, location, button);
                return;
            }

            // Empty area: deselect, then maybe a marquee.
            if (!control && !shift)
            {
                NTClearSelection(-1);
            }

            if (MultiSelect)
            {
                _ntMarqueePending = true;
                _ntMarqueeToggle = control;
                _ntMarqueeStart = new Point(location.X + _ntScrollX, location.Y + _ntScrollY);
                _ntMarqueeEnd = _ntMarqueeStart;
                _ntPressPoint = location;
            }

            return;
        }

        if (button == MouseButtons.Right)
        {
            if (onItem)
            {
                if (!NTIsSelected(index))
                {
                    NTSelectOnly(index);
                    _ntAnchorIndex = index;
                }

                NTSetFocused(index);
                NTStartPress(index, location, button);
            }
            else if (!control && !shift)
            {
                NTClearSelection(-1);
            }
        }
    }

    /// <summary>A click on the check box of an item (LVHT_ONITEMSTATEICON): toggles it, the selected items follow.</summary>
    private void NTClickCheckBox(int index)
    {
        ListViewItem clicked = NTItem(index);
        bool check = !clicked.Checked;
        NTSetFocused(index);
        clicked.Checked = check;

        // NM_CLICK: the other selected items follow when the clicked item is selected.
        if (!VirtualMode && NTIsSelected(index))
        {
            foreach (int selected in NTSelectedIndices)
            {
                if (selected != index)
                {
                    _listViewItems[selected].Checked = check;
                }
            }
        }
    }

    private void NTClickItem(int index, bool control, bool shift, bool rightButton)
    {
        if (!MultiSelect)
        {
            NTSelectOnly(index);
            _ntAnchorIndex = index;
        }
        else if (shift)
        {
            int anchor = _ntAnchorIndex >= 0 && _ntAnchorIndex < NTCount ? _ntAnchorIndex : index;
            NTSelectVisualRange(anchor, index, clearOthers: !control);
            _ntAnchorIndex = anchor;
        }
        else if (control)
        {
            NTSetSelected(index, !NTIsSelected(index));
            _ntAnchorIndex = index;
        }
        else if (NTIsSelected(index) && NTSelectedCount > 1)
        {
            // The selection is kept until the button goes up (the user may drag the selected items).
            _ntDeferredSelect = index;
            _ntAnchorIndex = index;
        }
        else
        {
            NTSelectOnly(index);
            _ntAnchorIndex = index;
        }

        NTSetFocused(index);
        NTEnsureVisible(index, partialOk: true);
    }

    private void NTStartPress(int index, Point location, MouseButtons button)
    {
        _ntPressIndex = index;
        _ntPressPoint = location;
        _ntPressButton = button;
    }

    private void NTGroupMouseDown(ListViewGroup group, Point location, int clicks)
    {
        NTSection? section = _ntSections.Find(s => s.Group == group);
        if (section is null)
        {
            return;
        }

        bool collapsible = group.CollapsedState != ListViewGroupCollapsedState.Default;
        if (collapsible && (NTGroupButtonRect(section).Contains(location) || clicks >= 2))
        {
            NTToggleGroup(group);
            return;
        }

        if (!string.IsNullOrEmpty(group.TaskLink) && NTGroupTaskRect(section, group).Contains(location))
        {
            OnGroupTaskLinkClick(new ListViewGroupEventArgs(Groups.IndexOf(group)));
            return;
        }

        // A click on the header selects the items of the group.
        if (section.Collapsed || section.Count == 0)
        {
            return;
        }

        bool control = (ModifierKeys & Keys.Control) != 0;
        if (!control || !MultiSelect)
        {
            NTClearSelection(-1);
        }

        int first = section.ItemAt(0);
        if (MultiSelect)
        {
            for (int k = 0; k < section.Count; k++)
            {
                NTSetSelected(section.ItemAt(k), true);
            }
        }
        else
        {
            NTSetSelected(first, true);
        }

        _ntAnchorIndex = first;
        NTSetFocused(first);
    }

    internal override void NTOnMouseMove(Point location)
    {
        if (_ntMoveOrigins is not null)
        {
            NTUpdateItemMove(location);
            base.NTOnMouseMove(location);
            return;
        }

        if (_ntMouseBar is not null && !_ntMouseBar.IsTracking)
        {
            _ntMouseBar.OnMouseLeave();
            _ntMouseBar = null;
        }

        // Upstream WM_MOUSEMOVE: a pending MouseUp is raised when the buttons were released elsewhere.
        if (_listViewState[LISTVIEWSTATE_expectingMouseUp] && !_listViewState[LISTVIEWSTATE_mouseUpFired] && MouseButtons == MouseButtons.None
            && _ntPressIndex < 0 && !_ntMarqueePending && !_ntMarqueeActive)
        {
            _listViewState[LISTVIEWSTATE_expectingMouseUp] = false;
        }

        if (NTHeaderMouseMove(location))
        {
            base.NTOnMouseMove(location);
            return;
        }

        Size drag = SystemInformation.DragSize;

        // LVN_BEGINDRAG / LVN_BEGINRDRAG when the mouse leaves the drag rectangle with a button down on an item.
        if (_ntPressIndex >= 0 && (MouseButtons & _ntPressButton) != 0)
        {
            if (Math.Abs(location.X - _ntPressPoint.X) > drag.Width / 2 || Math.Abs(location.Y - _ntPressPoint.Y) > drag.Height / 2)
            {
                int pressed = _ntPressIndex;
                MouseButtons dragButton = _ntPressButton;
                _ntPressIndex = -1;
                _ntDeferredSelect = -1;
                _ntEditOnMouseUp = false;
                _ntActivateOnMouseUp = false;
                if (!ItemCollectionChangedInMouseDown && pressed < NTCount
                    && !(dragButton == MouseButtons.Left && NTBeginItemMove(location)))
                {
                    OnItemDrag(new ItemDragEventArgs(dragButton, NTItem(pressed)));
                }
            }
        }

        // Marquee selection.
        if (_ntMarqueePending && (MouseButtons & MouseButtons.Left) != 0)
        {
            if (!_ntMarqueeActive && (Math.Abs(location.X - _ntPressPoint.X) > drag.Width / 2 || Math.Abs(location.Y - _ntPressPoint.Y) > drag.Height / 2))
            {
                _ntMarqueeActive = true;
                _ntMarqueeInitial = _ntMarqueeToggle ? [.. NTSelectedIndices] : null;
                _ntMarqueeSelected = [];
                _ntScrollTimer ??= new NTTimer(NTOnScrollTimer) { Interval = 50 };
                _ntScrollTimer.Start();
            }

            if (_ntMarqueeActive)
            {
                NTUpdateMarquee(location);
            }
        }

        NTUpdateHot(location);
        base.NTOnMouseMove(location);
    }

    private Rectangle NTMarqueeClientRect
    {
        get
        {
            Rectangle r = Rectangle.FromLTRB(
                Math.Min(_ntMarqueeStart.X, _ntMarqueeEnd.X),
                Math.Min(_ntMarqueeStart.Y, _ntMarqueeEnd.Y),
                Math.Max(_ntMarqueeStart.X, _ntMarqueeEnd.X),
                Math.Max(_ntMarqueeStart.Y, _ntMarqueeEnd.Y));
            r.Offset(-_ntScrollX, -_ntScrollY);
            return r;
        }
    }

    private void NTUpdateMarquee(Point location)
    {
        Rectangle oldRect = NTMarqueeClientRect;
        Size client = ClientSize;
        Point clamped = new(Math.Clamp(location.X, 0, client.Width), Math.Clamp(location.Y, NTItemsTop, client.Height));
        _ntMarqueeEnd = new Point(clamped.X + _ntScrollX, clamped.Y + _ntScrollY);
        Rectangle rect = NTMarqueeClientRect;
        Invalidate(Rectangle.Inflate(Rectangle.Union(oldRect, rect), 2, 2));

        HashSet<int> inside = [];
        if (rect.Width > 0 && rect.Height > 0)
        {
            foreach (int index in NTVisibleItems(rect))
            {
                NTItemParts parts = NTGetParts(index);
                Rectangle body = _viewStyle == View.Details ? parts.Highlight : parts.Bounds;
                if (body.IntersectsWith(rect))
                {
                    inside.Add(index);
                }
            }
        }

        // Items that left the marquee get their initial state back.
        foreach (int index in _ntMarqueeSelected)
        {
            if (!inside.Contains(index))
            {
                NTSetSelected(index, _ntMarqueeInitial?.Contains(index) == true);
            }
        }

        foreach (int index in inside)
        {
            bool initial = _ntMarqueeInitial?.Contains(index) == true;
            NTSetSelected(index, !initial);
        }

        _ntMarqueeSelected = inside;
        if (inside.Count > 0 && !inside.Contains(_ntFocusedIndex))
        {
            NTSetFocused(inside.Max());
        }
    }

    /// <summary>Scrolls while the marquee is dragged outside the client area.</summary>
    private void NTOnScrollTimer()
    {
        if (!_ntMarqueeActive || IsDisposed)
        {
            _ntScrollTimer?.Stop();
            return;
        }

        Point p = PointToClient(MousePosition);
        Size client = ClientSize;
        int dx = p.X < 0 ? -_ntCell.Width / 2 : p.X > client.Width ? _ntCell.Width / 2 : 0;
        int dy = p.Y < NTItemsTop ? -NTVerticalLine : p.Y > client.Height ? NTVerticalLine : 0;
        if (dx != 0 || dy != 0)
        {
            NTScrollTo(_ntScrollX + dx, _ntScrollY + dy);
            NTUpdateMarquee(p);
        }
    }

    private void NTEndMarquee()
    {
        if (_ntMarqueeActive)
        {
            Invalidate();
        }

        _ntMarqueePending = false;
        _ntMarqueeActive = false;
        _ntMarqueeInitial = null;
        _ntMarqueeSelected = [];
        _ntScrollTimer?.Stop();
    }

    private void NTUpdateHot(Point location)
    {
        ListViewHitTestLocations hit = ListViewHitTestLocations.None;
        int index = location.Y >= NTItemsTop ? NTHitTest(location, out _, out hit, out _) : -1;
        ListViewGroup? group = location.Y >= NTItemsTop && index < 0 ? NTGroupAt(location) : null;
        bool onItem = index >= 0 && (hit & (ListViewHitTestLocations.Image | ListViewHitTestLocations.Label | ListViewHitTestLocations.StateImage)) != 0;
        int hot = onItem && MouseButtons == MouseButtons.None ? index : -1;
        if (hot != _ntHotIndex)
        {
            int old = _ntHotIndex;
            _ntHotIndex = hot;
            if (old >= 0 && old < NTCount)
            {
                NTInvalidateItem(old);
            }

            if (hot >= 0)
            {
                NTInvalidateItem(hot);
            }
        }

        // Group header hot state.
        bool button = false;
        bool task = false;
        if (group is not null && _ntSections.Find(s => s.Group == group) is { } section)
        {
            button = group.CollapsedState != ListViewGroupCollapsedState.Default && NTGroupButtonRect(section).Contains(location);
            task = !string.IsNullOrEmpty(group.TaskLink) && NTGroupTaskRect(section, group).Contains(location);
        }

        if (group != _ntHotGroup || button != _ntHotGroupButton || task != _ntHotGroupTask)
        {
            _ntHotGroup = group;
            _ntHotGroupButton = button;
            _ntHotGroupTask = task;
            Invalidate();
        }

        // ItemMouseHover, HoverSelection and tooltips: the item under the mouse.
        int mouseIndex = onItem ? index : -1;
        if (mouseIndex != _ntMouseIndex)
        {
            _ntMouseIndex = mouseIndex;
            NTHideItemToolTip();
            _ntHoverTimer?.Stop();
            _ntToolTipTimer?.Stop();
            if (mouseIndex >= 0)
            {
                _ntHoverTimer ??= new NTTimer(NTOnHoverTimer);
                _ntHoverTimer.Interval = Math.Max(1, SystemInformation.MouseHoverTime);
                _ntHoverTimer.Start();
                if (ShowItemToolTips)
                {
                    _ntToolTipTimer ??= new NTTimer(NTOnToolTipTimer);
                    _ntToolTipTimer.Interval = Math.Max(1, SystemInformation.MouseHoverTime);
                    _ntToolTipTimer.Start();
                }
            }
        }
    }

    private ListViewGroup? NTGroupAt(Point location)
    {
        foreach (NTSection section in _ntSections)
        {
            if (section.Group is not null && NTGroupHeaderRect(section).Contains(location))
            {
                return section.Group;
            }
        }

        return null;
    }

    internal override void NTOnMouseUp(Point location, MouseButtons button)
    {
        if (_ntPressedHeaderColumn is not null || _ntResizeColumn is not null || _ntDragColumn is not null)
        {
            NTHeaderMouseUp(location, button);
            return;
        }

        NTEndItemMove(cancel: false);
        int pressed = _ntPressIndex;
        _ntPressIndex = -1;
        bool marquee = _ntMarqueeActive;
        NTEndMarquee();
        bool editOnUp = _ntEditOnMouseUp;
        _ntEditOnMouseUp = false;
        bool activate = _ntActivateOnMouseUp;
        _ntActivateOnMouseUp = false;

        if (_ntDeferredSelect >= 0 && pressed == _ntDeferredSelect && button == MouseButtons.Left)
        {
            NTSelectOnly(_ntDeferredSelect);
        }

        _ntDeferredSelect = -1;
        bool doubleClick = _listViewState[LISTVIEWSTATE_doubleclickFired];
        int index = NTHitTestItem(location, out _);

        if (pressed >= 0 && button == MouseButtons.Left && !ValidationCancelled && !doubleClick)
        {
            if (activate && index == pressed)
            {
                OnItemActivate(EventArgs.Empty);
            }

            if (editOnUp && index == pressed && pressed == _ntFocusedIndex)
            {
                // A click on the label of the selected item starts editing after the double click time.
                _ntEditTimerIndex = pressed;
                _ntEditTimer ??= new NTTimer(NTOnEditTimer);
                _ntEditTimer.Interval = Math.Max(1, SystemInformation.DoubleClickTime);
                _ntEditTimer.Stop();
                _ntEditTimer.Start();
            }
        }

        // NM_CLICK / NM_RCLICK: Click and MouseClick are raised for clicks on items only.
        if (!doubleClick && !marquee && index >= 0 && index == _ntMouseDownIndex && !ValidationCancelled)
        {
            OnClick(new MouseEventArgs(button, 1, location));
            OnMouseClick(new MouseEventArgs(button, 1, location));
        }

        if (doubleClick)
        {
            _listViewState[LISTVIEWSTATE_doubleclickFired] = false;
            _ntEditTimer?.Stop();
            if (!ValidationCancelled && index >= 0)
            {
                OnDoubleClick(new MouseEventArgs(_downButton, 2, location));
                OnMouseDoubleClick(new MouseEventArgs(_downButton, 2, location));
            }
        }

        if (!_listViewState[LISTVIEWSTATE_mouseUpFired] && !IsDisposed)
        {
            OnMouseUp(new MouseEventArgs(button, 1, location));
            _listViewState[LISTVIEWSTATE_expectingMouseUp] = false;
        }

        ItemCollectionChangedInMouseDown = false;
        _listViewState[LISTVIEWSTATE_mouseUpFired] = true;
        _ntMouseDownIndex = -1;
        SetState(States.DoubleClickFired, false);
        SetState(States.MousePressed, false);
        SetState(States.ValidationCancelled, false);
        Capture = false;

        // WM_CONTEXTMENU after a right click.
        if (button == MouseButtons.Right && !IsDisposed && ClientRectangle.Contains(location))
        {
            NTOnContextMenu(location, keyboardActivated: false);
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
        {
            NTEndItemMove(cancel: false);
            _ntPressIndex = -1;
            if (_ntMarqueeActive || _ntMarqueePending)
            {
                NTEndMarquee();
            }

            if (_ntMouseBar is { IsTracking: true } bar)
            {
                bar.Cancel();
            }

            if (_ntResizeColumn is not null || _ntDragColumn is not null || _ntPressedHeaderColumn is not null)
            {
                _ntResizeColumn = null;
                _ntDragColumn = null;
                _ntPressedHeaderColumn = null;
                _ntHeaderPressed = false;
                _ntHeaderTracking = false;
                NTInvalidateHeader();
            }
        }

        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hoveredAlready = false;
        _prevHoveredItem = null;
        _ntMouseIndex = -1;
        _ntHoverTimer?.Stop();
        _ntToolTipTimer?.Stop();
        NTHideItemToolTip();
        _ntMouseBar?.OnMouseLeave();
        _ntMouseBar = null;
        if (_ntHotIndex >= 0)
        {
            int old = _ntHotIndex;
            _ntHotIndex = -1;
            if (old < NTCount)
            {
                NTInvalidateItem(old);
            }
        }

        if (_ntHotHeader >= 0 || _ntHeaderDividerHot)
        {
            _ntHotHeader = -1;
            _ntHeaderDividerHot = false;
            NTInvalidateHeader();
        }

        if (_ntHotGroup is not null)
        {
            _ntHotGroup = null;
            _ntHotGroupButton = false;
            _ntHotGroupTask = false;
            Invalidate();
        }

        base.OnMouseLeave(e);
    }

    private void NTOnHoverTimer()
    {
        _ntHoverTimer?.Stop();
        if (IsDisposed || _ntMouseIndex < 0 || _ntMouseIndex >= NTCount)
        {
            return;
        }

        int index = _ntMouseIndex;

        // LVS_EX_TRACKSELECT: hovering selects the item.
        if (HoverSelection && MouseButtons == MouseButtons.None)
        {
            bool control = (ModifierKeys & Keys.Control) != 0;
            bool shift = (ModifierKeys & Keys.Shift) != 0;
            if (!NTIsSelected(index) || NTSelectedCount > 1)
            {
                NTClickItem(index, control, shift, rightButton: false);
            }
        }

        ListViewItem item = NTItem(index);
        if (item != _prevHoveredItem)
        {
            OnItemMouseHover(new ListViewItemMouseHoverEventArgs(item));
            _prevHoveredItem = item;
        }
    }

    private void NTOnEditTimer()
    {
        _ntEditTimer?.Stop();
        int index = _ntEditTimerIndex;
        _ntEditTimerIndex = -1;
        if (_blockLabelEdit)
        {
            // CancelPendingLabelEdit: the pending edit is cancelled.
            return;
        }

        if (index >= 0 && index == _ntFocusedIndex && LabelEdit && Focused && !IsDisposed && index < NTCount)
        {
            NTBeginEdit(index);
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Column header (HDN_BEGINTRACK, HDN_ITEMCHANGING, HDN_ENDTRACK, HDN_DIVIDERDBLCLICK, HDN_ENDDRAG, LVN_COLUMNCLICK)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The column whose divider is at a header x (the rightmost one for zero width columns), or null.</summary>
    private ColumnHeader? NTDividerAt(int x)
    {
        ColumnHeader? result = null;
        foreach (ColumnHeader column in _ntColumnOrder)
        {
            int right = _ntColumnLeft[column.Index] + Math.Max(0, column._width) - _ntScrollX;
            if (x >= right - 5 && x <= right + 4)
            {
                result = column;
            }
        }

        return result;
    }

    private void NTHeaderMouseDown(Point location, MouseButtons button, int clicks)
    {
        if (CanFocus && !Focused)
        {
            Focus();
        }

        if (button != MouseButtons.Left || !Enabled)
        {
            return;
        }

        ColumnHeader? divider = NTDividerAt(location.X);
        if (divider is not null)
        {
            if (clicks >= 2)
            {
                // HDN_DIVIDERDBLCLICK: the column is sized to its content.
                int width = NTAutoSizeColumnWidth(divider.Index, useHeader: false);
                ColumnWidthChangingEventArgs changing = new(divider.Index, width);
                OnColumnWidthChanging(changing);
                if (!changing.Cancel)
                {
                    SetColumnWidth(divider.Index, ColumnHeaderAutoResizeStyle.ColumnContent);
                }
                else if (changing.NewWidth != divider._width)
                {
                    divider.Width = changing.NewWidth;
                }

                return;
            }

            // HDN_BEGINTRACK
            _ntResizeColumn = divider;
            _ntResizeStartX = location.X;
            _ntResizeStartWidth = Math.Max(0, divider._width);
            _ntResizeCancelledWidth = -1;
            _ntHeaderTracking = true;
            _listViewState[LISTVIEWSTATE_headerControlTracking] = true;
            Capture = true;
            return;
        }

        int columnIndex = NTColumnAt(location.X);
        if (columnIndex < 0)
        {
            return;
        }

        _ntPressedHeaderColumn = _columnHeaders![columnIndex];
        _ntHeaderPressed = _headerStyle == ColumnHeaderStyle.Clickable;
        _ntHeaderPressPoint = location;
        _ntDragOffset = location.X - (_ntColumnLeft[columnIndex] - _ntScrollX);
        Capture = true;
        NTInvalidateHeader();
    }

    /// <summary>Header mouse move; returns true when the header handled it (tracking, dragging or hovering).</summary>
    private bool NTHeaderMouseMove(Point location)
    {
        if (_ntResizeColumn is { } resized)
        {
            int width = Math.Max(0, _ntResizeStartWidth + (location.X - _ntResizeStartX));
            if (width != resized._width)
            {
                // HDN_ITEMCHANGING: ColumnWidthChanging can refuse the new width.
                ColumnWidthChangingEventArgs changing = new(resized.Index, width);
                OnColumnWidthChanging(changing);
                if (changing.Cancel)
                {
                    _ntResizeCancelledWidth = changing.NewWidth;
                }
                else
                {
                    _ntResizeCancelledWidth = -1;
                    resized._width = width;
                    _ntColumnWidthsApplied[resized] = width;
                    NTInvalidateLayout();
                    Update();
                }
            }

            return true;
        }

        if (_ntPressedHeaderColumn is { } pressedColumn)
        {
            Size drag = SystemInformation.DragSize;
            if (_ntDragColumn is null && AllowColumnReorder && Math.Abs(location.X - _ntHeaderPressPoint.X) > drag.Width)
            {
                _ntDragColumn = pressedColumn;
            }

            if (_ntDragColumn is not null)
            {
                _ntDragColumnX = location.X - _ntDragOffset;
                NTInvalidateHeader();
            }
            else
            {
                bool inside = NTColumnAt(location.X) == pressedColumn.Index && location.Y >= 0 && location.Y < _ntHeaderHeight;
                if (inside != _ntHeaderPressed && _headerStyle == ColumnHeaderStyle.Clickable)
                {
                    _ntHeaderPressed = inside;
                    NTInvalidateHeader();
                }
            }

            return true;
        }

        // Hover over the header.
        bool inHeader = location.Y >= 0 && location.Y < _ntHeaderHeight;
        bool dividerHot = inHeader && NTDividerAt(location.X) is not null;
        int hot = inHeader && !dividerHot ? NTColumnAt(location.X) : -1;
        if (hot != _ntHotHeader || dividerHot != _ntHeaderDividerHot)
        {
            _ntHotHeader = hot;
            _ntHeaderDividerHot = dividerHot;
            NTInvalidateHeader();
        }

        if (inHeader)
        {
            // The items are not hot while the mouse is over the header.
            if (_ntHotIndex >= 0)
            {
                int old = _ntHotIndex;
                _ntHotIndex = -1;
                NTInvalidateItem(old);
            }

            return true;
        }

        return false;
    }

    private void NTHeaderMouseUp(Point location, MouseButtons button)
    {
        try
        {
            if (_ntResizeColumn is { } resized)
            {
                // HDN_ENDTRACK
                _ntResizeColumn = null;
                _ntHeaderTracking = false;
                _listViewState[LISTVIEWSTATE_headerControlTracking] = false;
                if (_ntResizeCancelledWidth >= 0)
                {
                    resized.Width = _ntResizeCancelledWidth;
                }
                else if (resized._width != _ntResizeStartWidth)
                {
                    OnColumnWidthChanged(new ColumnWidthChangedEventArgs(resized.Index));
                }

                return;
            }

            if (_ntDragColumn is { } dragged)
            {
                _ntDragColumn = null;
                NTDropColumn(dragged, location.X);
                return;
            }

            if (_ntPressedHeaderColumn is { } pressedColumn)
            {
                bool clicked = _headerStyle == ColumnHeaderStyle.Clickable && NTColumnAt(location.X) == pressedColumn.Index
                    && location.Y >= 0 && location.Y < _ntHeaderHeight;
                _ntPressedHeaderColumn = null;
                _ntHeaderPressed = false;
                if (clicked)
                {
                    // LVN_COLUMNCLICK (raised on NM_RELEASEDCAPTURE).
                    _columnIndex = pressedColumn.Index;
                    OnColumnClick(new ColumnClickEventArgs(_columnIndex));
                }
            }
        }
        finally
        {
            _ntPressedHeaderColumn = null;
            _ntHeaderPressed = false;
            Capture = false;
            NTInvalidateHeader();
        }
    }

    /// <summary>The display index where a dragged column would be dropped.</summary>
    private int NTDropDisplayIndex(int x)
    {
        int index = 0;
        foreach (ColumnHeader column in _ntColumnOrder)
        {
            int left = _ntColumnLeft[column.Index] - _ntScrollX;
            int center = left + (Math.Max(0, column._width) / 2);
            if (x > center)
            {
                index++;
            }
        }

        return index;
    }

    /// <summary>The x of the drop mark of a dragged column.</summary>
    private int NTDropMarkX()
    {
        int target = NTDropDisplayIndex(_ntDragColumnX + _ntDragOffset);
        if (target < _ntColumnOrder.Length)
        {
            return _ntColumnLeft[_ntColumnOrder[target].Index] - _ntScrollX;
        }

        return _ntColumnsWidth - _ntScrollX;
    }

    /// <summary>HDN_ENDDRAG: ColumnReordered (cancelable), then the display indices change.</summary>
    private void NTDropColumn(ColumnHeader dragged, int x)
    {
        int from = dragged.DisplayIndex;
        int to = NTDropDisplayIndex(x);
        if (to > from)
        {
            to--;
        }

        to = Math.Clamp(to, 0, Columns.Count - 1);
        if (from == to)
        {
            return;
        }

        ColumnReorderedEventArgs chrevent = new(from, to, dragged);
        OnColumnReordered(chrevent);
        if (chrevent.Cancel)
        {
            return;
        }

        int lowDI = Math.Min(from, to);
        int hiDI = Math.Max(from, to);
        bool hdrMovedForward = to > from;
        ColumnHeader? movedHdr = null;
        int[] indices = new int[Columns.Count];
        for (int i = 0; i < Columns.Count; i++)
        {
            ColumnHeader hdr = Columns[i];
            if (hdr.DisplayIndex == from)
            {
                movedHdr = hdr;
            }
            else if (hdr.DisplayIndex >= lowDI && hdr.DisplayIndex <= hiDI)
            {
                hdr.DisplayIndexInternal -= hdrMovedForward ? 1 : -1;
            }

            indices[i] = hdr.DisplayIndexInternal;
        }

        movedHdr!.DisplayIndexInternal = to;
        indices[movedHdr.Index] = movedHdr.DisplayIndexInternal;
        SetDisplayIndices(indices);
    }

    /// <summary>LVSCW_AUTOSIZE / LVSCW_AUTOSIZE_USEHEADER: the width that fits the column content (and header).</summary>
    private int NTAutoSizeColumnWidth(int columnIndex, bool useHeader)
    {
        ColumnHeader column = _columnHeaders![columnIndex];
        int width = 0;
        int count = NTCount;
        IEnumerable<int> indices;
        if (VirtualMode)
        {
            // Only the items on screen are measured in virtual mode.
            NTEnsureLayout();
            indices = NTVisibleItems(new Rectangle(0, NTItemsTop, Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height)));
        }
        else
        {
            indices = Enumerable.Range(0, count);
        }

        int smallWidth = _imageListSmall?.ImageSize.Width ?? 0;
        foreach (int index in indices)
        {
            ListViewItem item = NTItem(index);
            int w;
            if (columnIndex == 0)
            {
                w = 2 + (NTHasStateImages ? StateImageSize + 4 : 0) + (item.IndentCount * Math.Max(1, smallWidth))
                    + (_imageListSmall is not null ? smallWidth + 2 : 0) + NTTextWidth(item) + (2 * LabelMargin) + 6;
            }
            else if (columnIndex < item.SubItems.Count)
            {
                ListViewItem.ListViewSubItem subItem = item.SubItems[columnIndex];
                Font font = item.UseItemStyleForSubItems ? item.Font : subItem.Font;
                w = TextRenderer.MeasureText(subItem.Text, font, new Size(int.MaxValue, int.MaxValue), NTSingleLine).Width + 12;
            }
            else
            {
                continue;
            }

            width = Math.Max(width, w);
        }

        if (useHeader || count == 0)
        {
            int header = TextRenderer.MeasureText(column.Text, Font, new Size(int.MaxValue, int.MaxValue), NTSingleLine).Width + 12;
            if (column.ActualImageIndex_Internal >= 0 && _imageListSmall is not null)
            {
                header += smallWidth + 4;
            }

            width = Math.Max(width, header);
            ColumnHeader[] order = [.. _columnHeaders.OrderBy(c => c.DisplayIndexInternal)];
            if (useHeader && order[^1] == column && IsHandleCreated)
            {
                // The last column fills the client area.
                int left = 0;
                foreach (ColumnHeader c in order)
                {
                    if (c == column)
                    {
                        break;
                    }

                    left += Math.Max(0, c._width);
                }

                width = Math.Max(width, ClientSize.Width - left);
            }
        }

        return width;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Item tooltips (LVS_EX_INFOTIP)
    // ------------------------------------------------------------------------------------------------------------

    private string? NTToolTipTextFor(int index)
    {
        if (!ShowItemToolTips || index < 0 || index >= NTCount)
        {
            return null;
        }

        ListViewItem item = NTItem(index);
        if (!string.IsNullOrEmpty(item.ToolTipText))
        {
            return item.ToolTipText;
        }

        // The full label when it is truncated.
        NTItemParts parts = NTGetParts(index, item);
        return NTTextWidth(item) > parts.Text.Width && _viewStyle != View.LargeIcon && !string.IsNullOrEmpty(item.Text) ? item.Text : null;
    }

    private void NTOnToolTipTimer()
    {
        _ntToolTipTimer?.Stop();
        if (IsDisposed || !IsHandleCreated || _ntMouseIndex < 0 || NTToolTipTextFor(_ntMouseIndex) is not { } text)
        {
            return;
        }

        _ntItemToolTip ??= new ToolTip();
        _ntToolTipIndex = _ntMouseIndex;
        NotifyAboutLostFocus(FocusedItem);
        Point p = PointToClient(Cursor.Position);
        _ntItemToolTip.Show(text, this, p.X, p.Y + 20);
    }

    private void NTHideItemToolTip()
    {
        if (_ntToolTipIndex < 0)
        {
            return;
        }

        _ntToolTipIndex = -1;
        _ntItemToolTip?.Hide(this);
    }

    /// <summary>The item whose tooltip is shown (for tests).</summary>
    internal int NTToolTipIndex => _ntToolTipIndex;

    /// <summary>The tooltip of the items (for tests).</summary>
    internal ToolTip? NTItemToolTip => _ntItemToolTip;

    // ------------------------------------------------------------------------------------------------------------
    // Label editing (LVM_EDITLABEL, LVN_BEGINLABELEDIT, LVN_ENDLABELEDIT)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The TextBox shown over the label being edited (LVM_GETEDITCONTROL).</summary>
    internal TextBox? NTEditBox => _ntEditBox;

    internal void NTBeginEdit(int index)
    {
        if (!IsHandleCreated || index < 0 || index >= NTCount)
        {
            return;
        }

        if (_ntEditBox is not null)
        {
            NTEndEdit(cancel: false);
        }

        NTEnsureVisible(index, partialOk: false);

        // LVN_BEGINLABELEDIT
        if (_blockLabelEdit)
        {
            return;
        }

        LabelEditEventArgs e = new(index);
        OnBeforeLabelEdit(e);
        if (e.CancelEdit || IsDisposed || index >= NTCount)
        {
            return;
        }

        ListViewItem item = NTItem(index);
        _listViewState[LISTVIEWSTATE_inLabelEdit] = true;
        _ntEditIndex = index;
        NTLabelEditBox box = new(this)
        {
            Font = item.Font,
            Text = item.Text,
        };

        _ntEditBox = box;
        NTPlaceEditBox();
        Controls.Add(box);
        box.Focus();
        box.SelectAll();
        NTInvalidateItem(index);
    }

    private void NTPlaceEditBox()
    {
        if (_ntEditBox is not { } box || _ntEditIndex < 0 || _ntEditIndex >= NTCount)
        {
            return;
        }

        NTItemParts parts = NTGetParts(_ntEditIndex);
        Rectangle label = parts.Label;
        int textWidth = TextRenderer.MeasureText(box.Text + "W", box.Font, new Size(int.MaxValue, int.MaxValue), NTSingleLine).Width + 6;
        int height = Math.Max(label.Height, box.Font.Height + 4);
        Rectangle bounds;
        if (_viewStyle is View.LargeIcon)
        {
            int width = Math.Max(parts.Cell.Width - 4, Math.Min(textWidth, ClientSize.Width));
            bounds = new Rectangle(parts.Cell.Left + ((parts.Cell.Width - width) / 2), label.Top, width, box.Font.Height + 4);
        }
        else if (_viewStyle == View.Details)
        {
            int width = Math.Max(label.Width, Math.Min(textWidth, ClientSize.Width - label.Left));
            bounds = new Rectangle(label.Left, label.Top, width, height);
        }
        else
        {
            int width = Math.Max(Math.Max(label.Width, 30), Math.Min(textWidth, ClientSize.Width - label.Left));
            bounds = new Rectangle(label.Left, label.Top + ((label.Height - height) / 2), width, height);
        }

        box.Bounds = bounds;
    }

    internal void NTEndEdit(bool cancel)
    {
        if (_ntEditBox is not { } box || _ntEndingEdit)
        {
            return;
        }

        int index = _ntEditIndex;
        _ntEndingEdit = true;
        try
        {
            bool hadFocus = box.ContainsFocus;
            string? newText = cancel ? null : box.Text;
            _ntEditBox = null;
            _ntEditIndex = -1;
            _listViewState[LISTVIEWSTATE_inLabelEdit] = false;
            Controls.Remove(box);
            box.Dispose();
            if (hadFocus && CanFocus)
            {
                Focus();
            }

            if (index < 0 || index >= NTCount)
            {
                return;
            }

            // LVN_ENDLABELEDIT
            LabelEditEventArgs e = new(index, newText);
            OnAfterLabelEdit(e);
            if (!e.CancelEdit && newText is not null && index < NTCount)
            {
                NTItem(index).Text = newText;
            }

            NTInvalidateItem(Math.Min(index, NTCount - 1));
        }
        finally
        {
            _ntEndingEdit = false;
        }
    }

    /// <summary>The edit control of the label: Enter commits, Escape cancels, losing the focus commits.</summary>
    private sealed class NTLabelEditBox : TextBox
    {
        private readonly ListView _owner;

        internal NTLabelEditBox(ListView owner)
        {
            _owner = owner;
            AutoSize = false;
            BorderStyle = BorderStyle.FixedSingle;
        }

        protected override bool IsInputKey(Keys keyData)
            => (keyData & ~Keys.Shift) is Keys.Return or Keys.Escape || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled)
            {
                return;
            }

            if (e.KeyCode is Keys.Return or Keys.Escape)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                _owner.NTEndEdit(cancel: e.KeyCode == Keys.Escape);
            }
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            _owner.NTPlaceEditBox();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            if (!IsDisposed && _owner._ntEditBox == this)
            {
                _owner.NTEndEdit(cancel: false);
            }
        }
    }
}
