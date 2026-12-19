// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

// The managed replacement of the native SysListView32 control behind ListView (the item store and item state, the
// selection, the notifications that upstream ListView turned into events). The layout of the five views, hit testing
// and scrolling are in ListView.NT.Layout.cs, painting in ListView.NT.Paint.cs, keyboard, mouse, the column header,
// label editing and tooltips in ListView.NT.Input.cs.
public partial class ListView
{
    // LVM_GETNEXTITEM(LVNI_FOCUSED), the selection mark (anchor of Shift selections), the hot item.
    internal int _ntFocusedIndex = -1;
    private int _ntAnchorIndex = -1;
    private int _ntHotIndex = -1;
    private int _ntDropHighlightIndex = -1;

    // Selection of virtual items (ranges of indices); the selection of normal items is ListViewItem.StateSelected.
    private readonly NTIndexRanges _ntVirtualSelection = new();
    private List<int>? _ntSelectedCache;

    // A sort is needed before the item order is read again (items were added to a sorted list view).
    internal bool _ntSortPending;

    // Virtual items retrieved since the last paint (RetrieveVirtualItem is raised once per item and paint).
    private readonly Dictionary<int, ListViewItem> _ntVirtualCache = [];

    // ------------------------------------------------------------------------------------------------------------
    // Members kept for source compatibility
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Not used: kept for source compatibility (the list-view control is managed).</summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams
    {
        get
        {
            // RightToLeftLayout: WS_EX_LAYOUTRTL (mirrored, see Control.IsMirrored).
            CreateParams cp = base.CreateParams;
            cp.ExStyle = NTApplyRightToLeftLayout(cp.ExStyle, RightToLeftLayout);
            return cp;
        }
    }

    /// <summary>Not supported: kept for source compatibility. Window messages do not exist.</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

    protected override void CreateHandle() => base.CreateHandle();

    // WinForms-NT: the items are exposed by ListViewAccessibleObject (Accessibility/NTItemAccessibleObjects.cs).
    // In the details view the items are rows of sub-item cells under a row of column headers (a table).
    protected override AccessibleObject CreateAccessibilityInstance() => new ListViewAccessibleObject(this);

    /// <summary>
    ///  Announces the column header of the column under <paramref name="point"/> (client coordinates, below the header)
    ///  in details view, as upstream does when a screen reader user moves between the sub-items of a row.
    /// </summary>
    internal void AnnounceColumnHeader(Point point)
    {
        if (!IsHandleCreated || View != View.Details || _columnHeaders is null || _columnHeaders.Length == 0)
        {
            return;
        }

        NTEnsureLayout();
        if (point.Y < _ntHeaderHeight || !ClientRectangle.Contains(point))
        {
            return;
        }

        int column = NTColumnAt(point.X);
        if (column < 0 || column >= Columns.Count)
        {
            return;
        }

        AccessibilityObject.InternalRaiseAutomationNotification(
            Automation.AutomationNotificationKind.Other,
            Automation.AutomationNotificationProcessing.MostRecent,
            Columns[column].Text);
    }

    /// <summary>The default action of a column header for accessibility clients: a click (ColumnClick, which sorts).</summary>
    internal void NTClickColumnForAccessibility(int column)
    {
        if (column >= 0 && column < Columns.Count)
        {
            _columnIndex = column;
            OnColumnClick(new ColumnClickEventArgs(column));
        }
    }

    /// <summary>The default action of an item for accessibility clients: select it and raise ItemActivate (a double click).</summary>
    internal void NTActivateItemForAccessibility(int index)
    {
        if (index < 0 || index >= Items.Count)
        {
            return;
        }

        ListViewItem item = Items[index];
        if (!item.Selected)
        {
            SelectedIndices.Clear();
            item.Selected = true;
        }

        item.Focused = true;
        OnItemActivate(EventArgs.Empty);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Handle creation
    // ------------------------------------------------------------------------------------------------------------

    protected override void OnHandleCreated(EventArgs e)
    {
        FlipViewToLargeIconAndSmallIcon = false;
        base.OnHandleCreated(e);
        ListViewHandleDestroyed = false;

        if (_columnHeaders is { Length: > 0 })
        {
            UpdateColumnWidths(ColumnHeaderAutoResizeStyle.None);
        }

        if (!VirtualMode)
        {
            NTSort();
        }

        _savedCheckedItems = null;
        NTInvalidateLayout();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        NTEndEdit(cancel: true);
        NTHideItemToolTip();
        _ntHotIndex = -1;
        _ntHotHeader = -1;
        _ntVirtualCache.Clear();
        ListViewHandleDestroyed = !Disposing;
        base.OnHandleDestroyed(e);
    }

    private void NTDispose()
    {
        NTEndEdit(cancel: true);
        _ntItemToolTip?.Dispose();
        _ntItemToolTip = null;
        _ntHoverTimer?.Stop();
        _ntToolTipTimer?.Stop();
        _ntEditTimer?.Stop();
        _ntScrollTimer?.Stop();
    }

    /// <summary>The window styles changed (UpdateStyles): relayout and repaint.</summary>
    internal override void UpdateStylesCore()
    {
        NTInvalidateLayout(invalidate: false);
        base.UpdateStylesCore();
    }

    /// <summary>LVM_SETEXTENDEDLISTVIEWSTYLE: the extended styles changed.</summary>
    protected void UpdateExtendedStyles()
    {
        if (!HotTracking && !HoverSelection && Activation == ItemActivation.Standard)
        {
            _ntHotIndex = -1;
        }

        NTInvalidateLayout();
    }

    /// <summary>
    ///  Upstream recreated the native window when a style that it cannot change was modified; the managed list view
    ///  only lays out and repaints (and sorts, LVS_SORTASCENDING/LVS_SORTDESCENDING).
    /// </summary>
    internal void RecreateHandleInternal()
    {
        if (!VirtualMode && (_sorting != SortOrder.None || _listItemSorter is not null))
        {
            NTSort();
        }

        NTInvalidateLayout();
        NTRefreshRightToLeftStyles();
        NTUpdateNonClient();
    }

    private void NTOnViewChanged()
    {
        NTEndEdit(cancel: false);
        _ntScrollX = 0;
        _ntScrollY = 0;
        _ntHotIndex = -1;
        NTInvalidateLayout();
    }

    private void NTOnVirtualListSizeChanged()
    {
        _ntVirtualCache.Clear();
        int count = _virtualListSize;
        _ntVirtualSelection.RemoveRange(count, int.MaxValue - 1);
        _ntSelectedCache = null;
        if (_ntFocusedIndex >= count)
        {
            _ntFocusedIndex = -1;
        }

        if (_ntAnchorIndex >= count)
        {
            _ntAnchorIndex = -1;
        }

        _ntHotIndex = -1;
        NTInvalidateLayout();
    }

    private void NTOnImagesChanged()
    {
        if (IsHandleCreated)
        {
            NTInvalidateLayout();
        }
    }

    // ImageList.ChangeHandle of the small and state image lists (the large one is handled upstream).
    private void UpdateListViewItemsLocations()
    {
        if (IsHandleCreated)
        {
            NTInvalidateLayout();
        }
    }

    internal override void NTOnMetricsChanged() => NTInvalidateLayout();

    private void GroupImageListRecreateHandle(object? sender, EventArgs e) => NTOnImagesChanged();

    protected override void OnClientSizeChanged(EventArgs e)
    {
        if (!_ntInLayout)
        {
            NTInvalidateLayout();
        }

        base.OnClientSizeChanged(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        NTSyncScrollBars();
        Invalidate();
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        Invalidate();
    }

    /// <summary>
    ///  Called by ToolTip to poke in that Tooltip into this ComCtl so that the Native ChildToolTip is not exposed.
    /// </summary>
    internal override void SetToolTip(ToolTip toolTip)
    {
        if (toolTip is null || !ShowItemToolTips)
        {
            return;
        }

        _toolTipCaption = toolTip.GetToolTip(this);
    }

    internal override bool NTShowsToolTipAt(Point screenPoint)
    {
        // The control's tooltip is not shown over items that show their own tip.
        if (ShowItemToolTips && IsHandleCreated)
        {
            int index = NTHitTestItem(PointToClient(screenPoint), out _);
            if (index >= 0 && !string.IsNullOrEmpty(NTItem(index).ToolTipText))
            {
                return false;
            }
        }

        return base.NTShowsToolTipAt(screenPoint);
    }

    // ------------------------------------------------------------------------------------------------------------
    // The item store
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The number of items (the virtual list size in virtual mode).</summary>
    internal int NTCount
    {
        get
        {
            ApplyUpdateCachedItems();
            return VirtualMode ? _virtualListSize : _listViewItems.Count;
        }
    }

    /// <summary>The item at a display index (a virtual item is retrieved once per paint).</summary>
    internal ListViewItem NTItem(int index)
    {
        if (!VirtualMode)
        {
            return _listViewItems[index];
        }

        if (_ntVirtualCache.TryGetValue(index, out ListViewItem? cached))
        {
            return cached;
        }

        RetrieveVirtualItemEventArgs e = new(index);
        OnRetrieveVirtualItem(e);
        ListViewItem item = e.Item ?? throw new InvalidOperationException(SR.ListViewVirtualItemRequired);
        item.SetItemIndex(this, index);
        if (_ntVirtualCache.Count > 4096)
        {
            _ntVirtualCache.Clear();
        }

        _ntVirtualCache[index] = item;
        return item;
    }

    /// <summary>A pending sort (items added to a sorted list view) is done before the order is read.</summary>
    private void ApplyUpdateCachedItems()
    {
        if (_ntSortPending)
        {
            _ntSortPending = false;
            NTSort();
        }
    }

    internal int GetDisplayIndex(ListViewItem item, int lastIndex)
    {
        Debug.Assert(item._listView == this, "Can't GetDisplayIndex if the list item doesn't belong to us");
        ApplyUpdateCachedItems();
        List<ListViewItem> items = _listViewItems;
        if ((uint)lastIndex < (uint)items.Count && items[lastIndex] == item)
        {
            return lastIndex;
        }

        int index = items.IndexOf(item);
        if (index >= 0)
        {
            item.NTSetIndexHint(index);
        }

        return index;
    }

    private void NTStampIndices(int from)
    {
        List<ListViewItem> items = _listViewItems;
        for (int i = Math.Max(0, from); i < items.Count; i++)
        {
            items[i].NTSetIndexHint(i);
        }
    }

    internal void NTOnItemsInserted(int displayIndex, int count)
    {
        NTStampIndices(displayIndex);
        _ntSelectedCache = null;
        if (_ntFocusedIndex >= displayIndex)
        {
            _ntFocusedIndex += count;
        }

        if (_ntAnchorIndex >= displayIndex)
        {
            _ntAnchorIndex += count;
        }

        _ntHotIndex = -1;
        NTInvalidateLayout();
    }

    internal void NTOnItemRemoving(int index)
    {
        if (_ntEditIndex == index)
        {
            NTEndEdit(cancel: true);
        }

        if (_ntToolTipIndex == index)
        {
            NTHideItemToolTip();
        }
    }

    internal void NTOnItemRemoved(int index, bool wasSelected)
    {
        NTStampIndices(index);
        _ntSelectedCache = null;
        _ntFocusedIndex = _ntFocusedIndex == index ? -1 : _ntFocusedIndex > index ? _ntFocusedIndex - 1 : _ntFocusedIndex;
        _ntAnchorIndex = _ntAnchorIndex == index ? -1 : _ntAnchorIndex > index ? _ntAnchorIndex - 1 : _ntAnchorIndex;
        _ntHotIndex = -1;
        _ntPressIndex = -1;
        NTInvalidateLayout();
    }

    internal void NTOnItemsCleared()
    {
        NTEndEdit(cancel: true);
        NTHideItemToolTip();
        _ntSelectedCache = null;
        _ntFocusedIndex = -1;
        _ntAnchorIndex = -1;
        _ntHotIndex = -1;
        _ntPressIndex = -1;
        _ntScrollX = 0;
        _ntScrollY = 0;
        NTInvalidateLayout();
    }

    /// <summary>LVM_SETITEMTEXT / LVM_SETITEM: an item's texts or styles changed.</summary>
    internal void NTOnItemChanged(ListViewItem item, bool layout)
    {
        if (VirtualMode)
        {
            Invalidate();
            return;
        }

        if (layout && _viewStyle is View.List or View.SmallIcon)
        {
            // The width of the columns of these views depends on the labels.
            NTInvalidateLayout();
            return;
        }

        int index = item.Index;
        if (index >= 0)
        {
            NTInvalidateItem(index);
        }
    }

    // Stubs for the native item calls kept in the upstream code.
    internal void SetItemImage(int itemIndex, int imageIndex) => NTInvalidateItem(itemIndex);

    internal void SetItemIndentCount(int index, int indentCount) => NTInvalidateLayout();

    internal void ListViewItemToolTipChanged(ListViewItem item)
    {
        if (_ntToolTipIndex >= 0 && _ntToolTipIndex == item.Index)
        {
            NTHideItemToolTip();
        }
    }

    internal void CacheSelectedStateForItem(ListViewItem lvi, bool selected)
    {
    }

    internal void GetSubItemAt(int x, int y, out int iItem, out int iSubItem)
    {
        iItem = NTHitTest(new Point(x, y), out iSubItem, out _, out _);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Item state (LVM_GETITEMSTATE, LVM_SETITEMSTATE, LVN_ITEMCHANGING/LVN_ITEMCHANGED)
    // ------------------------------------------------------------------------------------------------------------

    internal LIST_VIEW_ITEM_STATE_FLAGS GetItemState(int index, LIST_VIEW_ITEM_STATE_FLAGS mask)
    {
        LIST_VIEW_ITEM_STATE_FLAGS state = 0;
        if (index < 0 || index >= NTCount)
        {
            return 0;
        }

        if (mask.HasFlag(LIST_VIEW_ITEM_STATE_FLAGS.LVIS_FOCUSED) && index == _ntFocusedIndex)
        {
            state |= LIST_VIEW_ITEM_STATE_FLAGS.LVIS_FOCUSED;
        }

        if (mask.HasFlag(LIST_VIEW_ITEM_STATE_FLAGS.LVIS_SELECTED) && NTIsSelected(index))
        {
            state |= LIST_VIEW_ITEM_STATE_FLAGS.LVIS_SELECTED;
        }

        if (mask.HasFlag(LIST_VIEW_ITEM_STATE_FLAGS.LVIS_DROPHILITED) && index == _ntDropHighlightIndex)
        {
            state |= LIST_VIEW_ITEM_STATE_FLAGS.LVIS_DROPHILITED;
        }

        if ((mask & LIST_VIEW_ITEM_STATE_FLAGS.LVIS_STATEIMAGEMASK) != 0)
        {
            int stateImage = NTStateImageOf(NTItem(index));
            if (stateImage >= 0)
            {
                state |= (LIST_VIEW_ITEM_STATE_FLAGS)((stateImage + 1) << 12);
            }
        }

        return state;
    }

    /// <summary>The state image of an item; with check boxes an item without one shows the unchecked box (0).</summary>
    private int NTStateImageOf(ListViewItem item)
    {
        int index = item.NTStateImageIndex;
        return index < 0 && CheckBoxes ? 0 : index;
    }

    internal void SetItemState(int index, LIST_VIEW_ITEM_STATE_FLAGS state, LIST_VIEW_ITEM_STATE_FLAGS mask)
    {
        int count = NTCount;
        if (index < -1 || index >= count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, string.Format(SR.InvalidArgument, nameof(index), index));
        }

        if (mask.HasFlag(LIST_VIEW_ITEM_STATE_FLAGS.LVIS_SELECTED))
        {
            bool select = state.HasFlag(LIST_VIEW_ITEM_STATE_FLAGS.LVIS_SELECTED);
            if (index == -1)
            {
                if (select)
                {
                    NTSelectRange(0, count - 1, true);
                }
                else
                {
                    NTClearSelection(-1);
                }
            }
            else
            {
                bool wasSelected = GetItemState(index, LIST_VIEW_ITEM_STATE_FLAGS.LVIS_SELECTED) != 0;
                NTSetSelected(index, select);

                // The focused item became selected: screen readers announce it (upstream's LVN_ITEMCHANGED).
                if (select && !wasSelected && index == _ntFocusedIndex && IsAccessibilityObjectCreated
                    && GetItemState(index, LIST_VIEW_ITEM_STATE_FLAGS.LVIS_SELECTED) != 0)
                {
                    Items[index].AccessibilityObject.RaiseAutomationEvent(global::Windows.Win32.UI.Accessibility.UIA_EVENT_ID.UIA_SelectionItem_ElementSelectedEventId);
                }
            }
        }

        if (mask.HasFlag(LIST_VIEW_ITEM_STATE_FLAGS.LVIS_FOCUSED))
        {
            if (state.HasFlag(LIST_VIEW_ITEM_STATE_FLAGS.LVIS_FOCUSED))
            {
                NTSetFocused(index);
            }
            else if (index == -1 || index == _ntFocusedIndex)
            {
                NTSetFocused(-1);
            }
        }

        if ((mask & LIST_VIEW_ITEM_STATE_FLAGS.LVIS_STATEIMAGEMASK) != 0 && index >= 0)
        {
            int stateImage = ((int)(state & LIST_VIEW_ITEM_STATE_FLAGS.LVIS_STATEIMAGEMASK) >> 12) - 1;
            NTSetStateImage(NTItem(index), index, stateImage);
        }
    }

    internal void SetSelectionMark(int index) => _ntAnchorIndex = index;

    /// <summary>
    ///  Changes the state image of an item: LVN_ITEMCHANGING (ItemCheck, which can refuse the change) and
    ///  LVN_ITEMCHANGED (ItemChecked) when the check state changes.
    /// </summary>
    internal void NTSetStateImage(ListViewItem item, int index, int value)
    {
        int old = item.NTStateImageIndex;
        if (old == value)
        {
            return;
        }

        bool oldChecked = old > 0;
        bool newChecked = value > 0;
        if (oldChecked != newChecked && index >= 0)
        {
            CheckState oldState = oldChecked ? CheckState.Checked : CheckState.Unchecked;
            CheckState newState = newChecked ? CheckState.Checked : CheckState.Unchecked;
            ItemCheckEventArgs e = new(index, newState, oldState);
            OnItemCheck(e);
            if (e.NewValue == oldState)
            {
                return;
            }
        }

        item.NTStateImageIndex = value;
        if (index >= 0)
        {
            NTInvalidateItem(index);
            if (oldChecked != newChecked)
            {
                OnItemChecked(new ItemCheckedEventArgs(item));
            }
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Selection and focus
    // ------------------------------------------------------------------------------------------------------------

    internal bool NTIsSelected(int index)
    {
        if (VirtualMode)
        {
            return _ntVirtualSelection.Contains(index);
        }

        return (uint)index < (uint)_listViewItems.Count && _listViewItems[index].StateSelected;
    }

    /// <summary>The selected indices in ascending order (a copy; LVM_GETNEXTITEM(LVNI_SELECTED) walks).</summary>
    internal int[] NTSelectedIndices => VirtualMode ? _ntVirtualSelection.ToArray() : [.. NTSelectedList];

    /// <summary>The selected normal items, sorted; kept up to date while the selection changes.</summary>
    private List<int> NTSelectedList
    {
        get
        {
            ApplyUpdateCachedItems();
            if (_ntSelectedCache is { } cached)
            {
                return cached;
            }

            List<int> list = [];
            List<ListViewItem> items = _listViewItems;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].StateSelected)
                {
                    list.Add(i);
                }
            }

            _ntSelectedCache = list;
            return list;
        }
    }

    /// <summary>The number of selected items (LVM_GETSELECTEDCOUNT).</summary>
    internal int NTSelectedCount => VirtualMode ? _ntVirtualSelection.Count : NTSelectedList.Count;

    /// <summary>The index of the k-th selected item.</summary>
    internal int NTSelectedAt(int k) => VirtualMode ? _ntVirtualSelection.ElementAt(k) : NTSelectedList[k];

    /// <summary>Selects or deselects an item (LVM_SETITEMSTATE), raising the notifications of LVN_ITEMCHANGED.</summary>
    internal void NTSetSelected(int index, bool selected)
    {
        if (VirtualMode)
        {
            if (_ntVirtualSelection.Contains(index) == selected)
            {
                return;
            }

            if (selected)
            {
                _ntVirtualSelection.Add(index, index);
            }
            else
            {
                _ntVirtualSelection.RemoveRange(index, index);
            }
        }
        else
        {
            ListViewItem item = _listViewItems[index];
            if (item.StateSelected == selected)
            {
                return;
            }

            item.StateSelected = selected;
            if (_ntSelectedCache is { } cache)
            {
                int position = cache.BinarySearch(index);
                if (selected && position < 0)
                {
                    cache.Insert(~position, index);
                }
                else if (!selected && position >= 0)
                {
                    cache.RemoveAt(position);
                }
            }
        }
        NTInvalidateItem(index);
        if (!IsHandleCreated)
        {
            return;
        }

        OnItemSelectionChanged(new ListViewItemSelectionChangedEventArgs(NTItem(index), index, selected));
        OnSelectedIndexChanged(EventArgs.Empty);
    }

    /// <summary>Selects or deselects a range of items (LVN_ODSTATECHANGED in virtual mode).</summary>
    internal void NTSelectRange(int from, int to, bool selected)
    {
        if (from > to)
        {
            (from, to) = (to, from);
        }

        from = Math.Max(0, from);
        to = Math.Min(NTCount - 1, to);
        if (from > to)
        {
            return;
        }

        if (!VirtualMode)
        {
            for (int i = from; i <= to; i++)
            {
                NTSetSelected(i, selected);
            }

            return;
        }

        if (from == to)
        {
            NTSetSelected(from, selected);
            return;
        }

        if (selected)
        {
            _ntVirtualSelection.Add(from, to);
        }
        else
        {
            _ntVirtualSelection.RemoveRange(from, to);
        }

        _ntSelectedCache = null;
        Invalidate();
        if (IsHandleCreated)
        {
            OnVirtualItemsSelectionRangeChanged(new ListViewVirtualItemsSelectionRangeChangedEventArgs(from, to, selected));
        }
    }

    /// <summary>Deselects every item but one (LVM_SETITEMSTATE(-1, 0, LVIS_SELECTED)).</summary>
    internal void NTClearSelection(int except)
    {
        if (VirtualMode)
        {
            bool keep = except >= 0 && _ntVirtualSelection.Contains(except);
            int selectedCount = _ntVirtualSelection.Count;
            if (selectedCount == 0 || (keep && selectedCount == 1))
            {
                return;
            }

            _ntVirtualSelection.Clear();
            if (keep)
            {
                _ntVirtualSelection.Add(except, except);
            }

            _ntSelectedCache = null;
            Invalidate();
            if (IsHandleCreated && _virtualListSize > 0)
            {
                // LVN_ITEMCHANGED with iItem == -1.
                OnVirtualItemsSelectionRangeChanged(new ListViewVirtualItemsSelectionRangeChangedEventArgs(0, _virtualListSize - 1, false));
                OnSelectedIndexChanged(EventArgs.Empty);
            }

            return;
        }

        foreach (int index in NTSelectedIndices)
        {
            if (index != except)
            {
                NTSetSelected(index, false);
            }
        }
    }

    /// <summary>LVM_SETITEMSTATE(LVIS_FOCUSED): moves the focus rectangle.</summary>
    internal void NTSetFocused(int index)
    {
        if (index == _ntFocusedIndex)
        {
            return;
        }

        int old = _ntFocusedIndex;
        _ntFocusedIndex = index;
        if (old >= 0)
        {
            NTInvalidateItem(old);
        }

        if (index >= 0)
        {
            NTInvalidateItem(index);
            if (ShowItemToolTips && !VirtualMode && Focused)
            {
                NotifyAboutGotFocus(NTItem(index));
            }
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Sorting (LVS_SORTASCENDING, LVS_SORTDESCENDING, LVM_SORTITEMS)
    // ------------------------------------------------------------------------------------------------------------

    private void NTSort()
    {
        if (VirtualMode || _listViewItems.Count < 2)
        {
            return;
        }

        IComparer? comparer = _listItemSorter ?? (_sorting != SortOrder.None ? new IconComparer(_sorting) : null);
        if (comparer is null)
        {
            return;
        }

        ListViewItem? focused = _ntFocusedIndex >= 0 && _ntFocusedIndex < _listViewItems.Count ? _listViewItems[_ntFocusedIndex] : null;
        ListViewItem? anchor = _ntAnchorIndex >= 0 && _ntAnchorIndex < _listViewItems.Count ? _listViewItems[_ntAnchorIndex] : null;

        // A stable sort: equal items keep their order.
        ListViewItem[] items = [.. _listViewItems];
        int[] order = new int[items.Length];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        Array.Sort(order, (a, b) =>
        {
            int result = comparer.Compare(items[a], items[b]);
            return result != 0 ? result : a.CompareTo(b);
        });

        bool changed = false;
        for (int i = 0; i < order.Length; i++)
        {
            if (order[i] != i)
            {
                changed = true;
            }

            _listViewItems[i] = items[order[i]];
        }

        if (!changed)
        {
            return;
        }

        NTStampIndices(0);
        _ntSelectedCache = null;
        _ntFocusedIndex = focused?._lastIndexHint ?? -1;
        _ntAnchorIndex = anchor?._lastIndexHint ?? -1;
        _ntHotIndex = -1;
        NTInvalidateLayout();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Searching (LVM_FINDITEM)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>LVM_FINDITEM(LVFI_STRING | LVFI_PARTIAL): the first item at or after startIndex whose text matches.</summary>
    private int NTFindText(string text, bool isPrefixSearch, int startIndex)
    {
        int count = NTCount;
        for (int i = Math.Max(0, startIndex); i < count; i++)
        {
            string itemText = NTItem(i).Text;
            if (isPrefixSearch
                ? itemText.StartsWith(text, StringComparison.CurrentCultureIgnoreCase)
                : string.Equals(itemText, text, StringComparison.CurrentCultureIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>LVM_FINDITEM(LVFI_NEARESTXY): the item nearest to a point in a direction (icon views).</summary>
    private int NTFindNearest(Point pt, SearchDirectionHint dir)
    {
        NTEnsureLayout();
        int best = -1;
        long bestDistance = long.MaxValue;
        int count = NTCount;
        for (int i = 0; i < count; i++)
        {
            if (!NTIsItemVisibleInLayout(i))
            {
                continue;
            }

            Rectangle r = NTGetItemRect(i, ItemBoundsPortion.Icon);
            Point p = r.Location;
            int dx = p.X - pt.X;
            int dy = p.Y - pt.Y;
            bool inDirection = dir switch
            {
                SearchDirectionHint.Up => dy < 0,
                SearchDirectionHint.Down => dy > 0,
                SearchDirectionHint.Left => dx < 0,
                SearchDirectionHint.Right => dx > 0,
                _ => false,
            };

            if (!inDirection)
            {
                continue;
            }

            // The main axis counts more than the other one (like comctl32).
            long distance = dir is SearchDirectionHint.Up or SearchDirectionHint.Down
                ? ((long)dy * dy) + (4L * dx * dx)
                : ((long)dx * dx) + (4L * dy * dy);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }

        return best;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Columns (LVM_INSERTCOLUMN, LVM_SETCOLUMN, LVM_SETCOLUMNWIDTH, LVM_SETCOLUMNORDERARRAY)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The LVCF_* parts of a column that changed (LVM_SETCOLUMN).</summary>
    [Flags]
    internal enum ColumnInfo
    {
        Format = 1,
        Width = 2,
        Text = 4,
        Image = 0x10,
    }

    internal void SetColumnInfo(ColumnInfo mask, ColumnHeader ch)
    {
        if (IsHandleCreated)
        {
            NTInvalidateHeader();
            if (mask.HasFlag(ColumnInfo.Format))
            {
                Invalidate();
            }
        }
    }

    internal void NTOnColumnsChanged()
    {
        if (_ntHotHeader >= Columns.Count)
        {
            _ntHotHeader = -1;
        }

        NTInvalidateLayout();
    }

    internal void NTOnColumnOrderChanged() => NTInvalidateLayout();

    private void InvalidateColumnHeaders() => NTInvalidateHeader();

    internal ColumnHeader InsertColumn(int index, ColumnHeader ch, bool refreshSubItems = true)
    {
        ArgumentNullException.ThrowIfNull(ch);

        if (ch.OwnerListview is not null)
        {
            throw new ArgumentException(string.Format(SR.OnlyOneControl, ch.Text), nameof(ch));
        }

        int idx = index;

        // Add the column to our internal array
        int columnCount = _columnHeaders is null ? 0 : _columnHeaders.Length;
        if (columnCount > 0)
        {
            ColumnHeader[] newHeaders = new ColumnHeader[columnCount + 1];
            Array.Copy(_columnHeaders!, 0, newHeaders, 0, columnCount);
            _columnHeaders = newHeaders;
        }
        else
        {
            _columnHeaders = new ColumnHeader[1];
        }

        if (idx < columnCount)
        {
            Array.Copy(_columnHeaders, idx, _columnHeaders, idx + 1, columnCount - idx);
        }

        _columnHeaders[idx] = ch;
        ch.OwnerListview = this;

        // update the DisplayIndex for each column
        int[] indices = new int[Columns.Count];
        for (int i = 0; i < Columns.Count; i++)
        {
            ColumnHeader hdr = Columns[i];
            if (hdr == ch)
            {
                // the newly added column
                hdr.DisplayIndexInternal = index;
            }
            else if (hdr.DisplayIndex >= index)
            {
                hdr.DisplayIndexInternal++;
            }

            indices[i] = hdr.DisplayIndexInternal;
        }

        SetDisplayIndices(indices);
        UpdateColumnHeaderCorrespondingListViewSubItemIndex();

        if (IsHandleCreated && (ch.WidthInternal is -1 or -2))
        {
            SetColumnWidth(idx, ColumnHeaderAutoResizeStyle.None);
        }

        NTOnColumnsChanged();
        return ch;
    }

    /// <summary>
    ///  LVM_SETCOLUMNWIDTH: sets the width of a column; -1 (LVSCW_AUTOSIZE) fits the content, -2
    ///  (LVSCW_AUTOSIZE_USEHEADER) fits the content and the header text (the last column fills the client area).
    /// </summary>
    internal void SetColumnWidth(int columnIndex, ColumnHeaderAutoResizeStyle headerAutoResize)
    {
        ColumnHeader columnHeader = GetColumnHeader(columnIndex);

        // valid values are 0x0 to 0x2
        SourceGenerated.EnumValidator.Validate(headerAutoResize, nameof(headerAutoResize));

        int width = columnHeader.WidthInternal;
        if (headerAutoResize == ColumnHeaderAutoResizeStyle.None)
        {
            if (width == -2)
            {
                headerAutoResize = ColumnHeaderAutoResizeStyle.HeaderSize;
            }
            else if (width == -1)
            {
                headerAutoResize = ColumnHeaderAutoResizeStyle.ColumnContent;
            }
        }

        if (!IsHandleCreated)
        {
            if (headerAutoResize == ColumnHeaderAutoResizeStyle.HeaderSize)
            {
                columnHeader._width = -2;
            }
            else if (headerAutoResize == ColumnHeaderAutoResizeStyle.ColumnContent)
            {
                columnHeader._width = -1;
            }

            return;
        }

        int oldWidth = _ntColumnWidthsApplied.TryGetValue(columnHeader, out int applied) ? applied : int.MinValue;
        if (headerAutoResize == ColumnHeaderAutoResizeStyle.HeaderSize)
        {
            width = NTAutoSizeColumnWidth(columnIndex, useHeader: true);
        }
        else if (headerAutoResize == ColumnHeaderAutoResizeStyle.ColumnContent)
        {
            width = NTAutoSizeColumnWidth(columnIndex, useHeader: false);
        }

        width = Math.Max(0, width);
        columnHeader._width = width;
        _ntColumnWidthsApplied[columnHeader] = width;
        NTInvalidateLayout();
        if (oldWidth != int.MinValue && oldWidth != width && !_ntHeaderTracking)
        {
            // HDN_ITEMCHANGED
            OnColumnWidthChanged(new ColumnWidthChangedEventArgs(columnIndex));
        }
    }

    // The widths last applied to the columns (to raise ColumnWidthChanged only when a width changes).
    private readonly Dictionary<ColumnHeader, int> _ntColumnWidthsApplied = [];

    // ------------------------------------------------------------------------------------------------------------
    // Groups (LVM_INSERTGROUP, LVM_REMOVEGROUP, LVM_SETGROUPINFO, LVM_ENABLEGROUPVIEW)
    // ------------------------------------------------------------------------------------------------------------

    internal void InsertGroupInListView(int index, ListViewGroup group) => NTOnGroupsChanged();

    internal void RemoveGroupFromListView(ListViewGroup group) => NTOnGroupsChanged();

    internal void UpdateGroupNative(ListViewGroup group) => NTOnGroupsChanged();

    internal void UpdateGroupView() => NTOnGroupsChanged();

    private void EnsureDefaultGroup()
    {
    }

    internal void NTOnGroupsChanged()
    {
        if (IsHandleCreated)
        {
            NTInvalidateLayout();
        }
    }

    /// <summary>The group an item is shown in: its group if it belongs to this list view, else the default group.</summary>
    internal ListViewGroup NTGroupOf(ListViewItem item)
    {
        item.UpdateGroupFromName();
        ListViewGroup? group = item.Group;
        return group is not null && group.ListView == this && _groups is not null && _groups.Contains(group) ? group : DefaultGroup;
    }

    /// <summary>Collapses or expands a collapsible group (LVGS_COLLAPSED), raising GroupCollapsedStateChanged.</summary>
    internal void NTToggleGroup(ListViewGroup group)
    {
        if (group.CollapsedState == ListViewGroupCollapsedState.Default)
        {
            return;
        }

        group.SetCollapsedStateInternal(group.CollapsedState == ListViewGroupCollapsedState.Collapsed
            ? ListViewGroupCollapsedState.Expanded
            : ListViewGroupCollapsedState.Collapsed);
        NTInvalidateLayout();
        int groupIndex = Groups.IndexOf(group);
        OnGroupCollapsedStateChanged(new ListViewGroupEventArgs(groupIndex));
    }

    // ------------------------------------------------------------------------------------------------------------
    // Insertion mark (LVM_SETINSERTMARK, LVM_GETINSERTMARKRECT, LVM_INSERTMARKHITTEST)
    // ------------------------------------------------------------------------------------------------------------

    internal void NTOnInsertionMarkChanged() => Invalidate();

    internal Rectangle NTGetInsertionMarkBounds(int index, bool after)
    {
        if (index < 0 || index >= NTCount)
        {
            return Rectangle.Empty;
        }

        NTEnsureLayout();
        if (!NTIsItemVisibleInLayout(index))
        {
            return Rectangle.Empty;
        }

        Rectangle cell = NTCellRect(index);
        if (_viewStyle is View.Details or View.List)
        {
            int y = after ? cell.Bottom - 1 : cell.Top - 1;
            return new Rectangle(cell.Left, y, _viewStyle == View.Details ? Math.Max(cell.Width, ClientSize.Width) : cell.Width, 2);
        }

        int x = after ? cell.Right - 1 : cell.Left - 1;
        return new Rectangle(x, cell.Top, 2, cell.Height);
    }

    internal int NTInsertionMarkNearestIndex(Point pt)
    {
        NTEnsureLayout();
        int best = -1;
        long bestDistance = long.MaxValue;
        foreach (int index in NTVisibleItems(ClientRectangle))
        {
            Rectangle r = NTCellRect(index);
            long dx = Math.Max(0, Math.Max(r.Left - pt.X, pt.X - r.Right));
            long dy = Math.Max(0, Math.Max(r.Top - pt.Y, pt.Y - r.Bottom));
            long distance = (dx * dx) + (dy * dy);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = index;
            }
        }

        return best;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Misc
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>LVM_REDRAWITEMS.</summary>
    private void NTRedrawItems(int startIndex, int endIndex)
    {
        for (int i = startIndex; i <= endIndex; i++)
        {
            _ntVirtualCache.Remove(i);
        }

        if (endIndex - startIndex > 256)
        {
            Invalidate();
            return;
        }

        for (int i = startIndex; i <= endIndex; i++)
        {
            NTInvalidateItem(i);
        }
    }

    /// <summary>The selected item indices as ranges (virtual mode selection).</summary>
    private sealed class NTIndexRanges
    {
        // Sorted, disjoint, non-adjacent inclusive ranges.
        private readonly List<(int Start, int End)> _ranges = [];

        internal int Count
        {
            get
            {
                long count = 0;
                foreach ((int start, int end) in _ranges)
                {
                    count += (long)end - start + 1;
                }

                return (int)Math.Min(int.MaxValue, count);
            }
        }

        internal void Clear() => _ranges.Clear();

        private int Find(int index)
        {
            // The first range whose end is >= index.
            int lo = 0;
            int hi = _ranges.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (_ranges[mid].End < index)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }

            return lo;
        }

        internal bool Contains(int index)
        {
            int i = Find(index);
            return i < _ranges.Count && _ranges[i].Start <= index;
        }

        internal void Add(int start, int end)
        {
            RemoveRange(start, end);
            int i = Find(start);
            _ranges.Insert(i, (start, end));

            // Merge with adjacent ranges.
            if (i + 1 < _ranges.Count && _ranges[i + 1].Start == end + 1)
            {
                _ranges[i] = (start, _ranges[i + 1].End);
                _ranges.RemoveAt(i + 1);
            }

            if (i > 0 && _ranges[i - 1].End + 1 == _ranges[i].Start)
            {
                _ranges[i - 1] = (_ranges[i - 1].Start, _ranges[i].End);
                _ranges.RemoveAt(i);
            }
        }

        internal void RemoveRange(int start, int end)
        {
            int i = Find(start);
            while (i < _ranges.Count && _ranges[i].Start <= end)
            {
                (int s, int e) = _ranges[i];
                _ranges.RemoveAt(i);
                if (s < start)
                {
                    _ranges.Insert(i, (s, start - 1));
                    i++;
                }

                if (e > end)
                {
                    _ranges.Insert(i, (end + 1, e));
                    i++;
                }
            }
        }

        internal int ElementAt(int k)
        {
            foreach ((int start, int end) in _ranges)
            {
                int length = end - start + 1;
                if (k < length)
                {
                    return start + k;
                }

                k -= length;
            }

            throw new ArgumentOutOfRangeException(nameof(k));
        }

        internal int[] ToArray()
        {
            int[] result = new int[Count];
            int k = 0;
            foreach ((int start, int end) in _ranges)
            {
                for (int i = start; i <= end; i++)
                {
                    result[k++] = i;
                }
            }

            return result;
        }
    }
}
