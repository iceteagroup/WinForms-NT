// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing;
using System.Windows.Forms.Layout;

namespace System.Windows.Forms;

// The view of the DataRepeater (wisej.web.DataRepeater.js in Wisej.NET: a virtual scroller of cells bound to item
// panels). Here the repeater is a scrolling container whose layout engine places an item per record in view: the
// scroll range is the size of all the records, the items are created from the template as records come into view and
// reused for other records as they leave it. The current item always exists, in view or not: it holds the focus.
public partial class DataRepeater
{
    // The widest scroll range: the positions of the items stay within the range of an int.
    private const int MaxExtent = int.MaxValue / 4;

    private bool _layingOut;
    private bool _viewDirty;
    private bool _inOnLayout;
    private bool _userSelecting;
    private bool _returnFocus;
    private Control _returnFocusControl;
    private DataRepeaterItem _returnFocusItem;
    private int _pendingScrollIndex = -1;
    private bool _pendingScrollAlign;

    // The scroll position ScrollItemIntoView asked for, in the coordinates of the whole list, and the position of the
    // scroll bar it was given: exact while the scroll bar stays there (see ToListOffset).
    private long _exactListOffset = -1;
    private int _exactScroll = -1;

    #region Appearance

    /// <summary>The width of the line that separates the items.</summary>
    internal static int ItemBorderWidth(BorderStyle style) => style switch
    {
        BorderStyle.FixedSingle => 1,
        BorderStyle.Fixed3D => 2,
        _ => 0,
    };

    // Theme palette names: "DataRepeater.HeaderBack", "DataRepeater.HeaderFore", "DataRepeater.HeaderSelectedBack",
    // "DataRepeater.HeaderSelectedFore" and "DataRepeater.ItemBorder".
    internal static Color HeaderBackColor => ModernTheme.Get("DataRepeater.HeaderBack", "#E5E7EB", "#3B3F45");

    internal static Color HeaderForeColor => ModernTheme.Get("DataRepeater.HeaderFore", "#6B7280", "#9CA3AF");

    internal static Color HeaderSelectedBackColor => ThemeColor("DataRepeater.HeaderSelectedBack", KnownColor.Highlight);

    internal static Color HeaderSelectedForeColor => ThemeColor("DataRepeater.HeaderSelectedFore", KnownColor.HighlightText);

    internal static Color ItemBorderColor => ModernTheme.Get("DataRepeater.ItemBorder", "#D1D5DB", "#4B5563");

    private static Color ThemeColor(string name, KnownColor fallback)
    {
        NTThemeDefinition theme = NTTheme.Current;
        return theme.HasColor(name) ? theme.GetColor(name, NTTheme.Get(fallback)) : NTTheme.Get(fallback);
    }

    internal override Padding NTBorderPadding => NTBorders.GetPadding(_borderStyle);

    internal override void NTPaintBorder(Graphics g) => NTBorders.Paint(g, new Rectangle(Point.Empty, Size), _borderStyle);

    // ScrollBarVisible = false: the list still scrolls (wheel, keyboard, touch), without its scroll bar.
    internal override Padding NTNonClientPadding => _scrollBarVisible ? base.NTNonClientPadding : NTBorderPadding;

    internal override void NTPaintNonClient(Graphics g)
    {
        if (_scrollBarVisible)
        {
            base.NTPaintNonClient(g);
        }
        else
        {
            NTPaintBorder(g);
        }
    }

    #endregion

    #region Design mode

    /// <inheritdoc/>
    public override ISite Site
    {
        get => base.Site;
        set
        {
            base.Site = value;
            UpdateDesignMode();
        }
    }

    // While the repeater is designed its only child is the template, where the controls are dropped; while the
    // application runs the template is not shown: its clones are.
    private void UpdateDesignMode()
    {
        bool design = DesignMode;
        if (design == (ItemTemplate.Parent == this))
        {
            return;
        }

        if (design)
        {
            ResetItems(initial: false);
        }

        UpdatingItems = true;
        try
        {
            if (design)
            {
                ((Control)ItemTemplate).Visible = true;
                Controls.Add(ItemTemplate);
            }
            else
            {
                Controls.Remove(ItemTemplate);
            }
        }
        finally
        {
            UpdatingItems = false;
        }

        UpdateItemTemplate();
        UpdateView();
    }

    /// <summary>
    ///  The template was given a size (the designer resizes the template and writes its size): it is the size of the
    ///  items along the list.
    /// </summary>
    internal void OnTemplateSizeSet(Size size)
    {
        if (_initializing)
        {
            // InitializeComponent sets the template's size before LayoutStyle: applied in EndInit.
            _pendingTemplateSize = size;
            return;
        }

        ApplyTemplateSize(size);
    }

    private void ApplyTemplateSize(Size size)
    {
        Size itemSize = _itemSize;
        if (IsHorizontal)
        {
            itemSize.Width = Math.Max(0, size.Width);
        }
        else
        {
            itemSize.Height = Math.Max(0, size.Height);
        }

        SetItemSize(itemSize);
        UpdateItemTemplate();
    }

    // While the repeater is designed, the size of its template is in the source (ItemTemplate.Size, written when the
    // template is resized on the design surface). ItemSize and LayoutStyle change that size too: the designer is told
    // through the change service, as for any property a control changes itself, and writes the new size.
    private void NotifyTemplateSizeChanged(Size oldSize)
    {
        DataRepeaterItem template = ItemTemplate;
        if (!DesignMode || _initializing || template.Parent != this || template.Size == oldSize)
        {
            return;
        }

        if (Site?.GetService(typeof(IComponentChangeService)) is IComponentChangeService service
            && TypeDescriptor.GetProperties(template)[nameof(Size)] is { } property)
        {
            service.OnComponentChanged(template, property, oldSize, template.Size);
        }
    }

    // Gives the template the size and the frame (header, border) of the items.
    private void UpdateItemTemplate()
    {
        DataRepeaterItem template = ItemTemplate;
        if (template is null || template.IsDisposed)
        {
            return;
        }

        bool updating = UpdatingItems;
        UpdatingItems = true;
        try
        {
            template.Size = ItemDisplaySize;
            template.UpdateFrame();
        }
        finally
        {
            UpdatingItems = updating;
        }
    }

    #endregion

    #region Layout

    /// <inheritdoc/>
    public override LayoutEngine LayoutEngine => DataRepeaterLayout.Instance;

    // The layout engine of the repeater: its extent is the scroll range, its items are placed by the repeater.
    private sealed class DataRepeaterLayout : LayoutEngine
    {
        internal static readonly DataRepeaterLayout Instance = new();

        private protected override bool LayoutCore(IArrangedElement container, LayoutEventArgs layoutEventArgs)
        {
            if (container is DataRepeater repeater)
            {
                repeater.PerformItemLayout();
            }

            // The size of the repeater does not follow its content unless AutoSize is on.
            return container is DataRepeater { AutoSize: true };
        }

        internal override Size GetPreferredSize(IArrangedElement container, Size proposedConstraints)
            => container is DataRepeater repeater ? repeater.PreferredContentSize() : Size.Empty;
    }

    /// <inheritdoc/>
    protected override void AdjustFormScrollbars(bool displayScrollbars)
    {
        // A container brings its active control back into view each time it is laid out, until the user scrolls. The
        // active control of the repeater is in the current item, which may be far from the items in view (the wheel,
        // ScrollItemIntoView): the list stays where it is. A control that takes the focus is still scrolled into view.
        bool userHasScrolled = GetScrollState(ScrollStateUserHasScrolled);
        SetScrollState(ScrollStateUserHasScrolled, true);
        try
        {
            base.AdjustFormScrollbars(displayScrollbars);
        }
        finally
        {
            SetScrollState(ScrollStateUserHasScrolled, userHasScrolled);
        }
    }

    /// <summary>The size of an item along the list (at least 1).</summary>
    private int ItemExtent => Math.Max(1, IsHorizontal ? _itemSize.Width : _itemSize.Height);

    private Size PreferredContentSize()
    {
        Size size = ClientSize;
        if (!DesignMode)
        {
            int total = (int)Math.Min((long)ItemCount * ItemExtent, MaxExtent);
            if (IsHorizontal)
            {
                size.Width = total;
            }
            else
            {
                size.Height = total;
            }
        }

        return size;
    }

    internal override Size GetPreferredSizeCore(Size proposedSize)
    {
        if (DesignMode)
        {
            return Size;
        }

        Size border = new(NTBorderPadding.Horizontal, NTBorderPadding.Vertical);
        Size size = Size;
        int total = (int)Math.Min((long)ItemCount * ItemExtent, MaxExtent);
        if (IsHorizontal)
        {
            size.Width = total + border.Width;
        }
        else
        {
            size.Height = total + border.Height;
        }

        return size;
    }

    /// <summary>The list changed (count, sizes, state): the items are laid out again.</summary>
    private void UpdateView()
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (_layingOut)
        {
            _viewDirty = true;
            return;
        }

        PerformLayout(this, nameof(ItemCount));
        if (AutoSize)
        {
            Parent?.PerformLayout(this, nameof(PreferredSize));
        }
    }

    internal override void NTOnDisplayScrolled()
    {
        // The children moved with the content: the items that left the view are reused for the records that entered it.
        PerformItemLayout();
    }

    /// <summary>Places an item on every record in view (and on the current record), creating and reusing items.</summary>
    internal void PerformItemLayout()
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (_layingOut)
        {
            // Asked for while the items are laid out (an event handler scrolled, or changed the data): once more.
            _viewDirty = true;
            return;
        }

        _layingOut = true;
        bool updating = UpdatingItems;
        UpdatingItems = true;
        SuspendLayout();
        try
        {
            int passes = 0;
            do
            {
                _viewDirty = false;
                LayoutItems();
            }
            while (_viewDirty && ++passes < 3);
        }
        finally
        {
            ResumeLayout(false);
            UpdatingItems = updating;
            _layingOut = false;
        }

        if (!_inOnLayout)
        {
            ApplyPendingScroll();
        }
    }

    // The items exist once the repeater is created and initialized: its template is complete by then, and the handlers
    // of its events are attached. Not while it is designed.
    private bool CanRealizeItems => Created && !_initializing && !DesignMode;

    // The scroll range is limited (MaxExtent); a longer list is scrolled proportionally: the position of the scroll bar
    // gives the position in the whole list, and ScrollItemIntoView places its item exactly.
    private long ToListOffset(int scroll, long full, int total, int viewport)
    {
        if (full <= total)
        {
            return scroll;
        }

        long maxOffset = Math.Max(0, full - viewport);
        if (scroll == _exactScroll && _exactListOffset >= 0)
        {
            return Math.Min(_exactListOffset, maxOffset);
        }

        long maxScroll = Math.Max(1, (long)total - viewport);
        return Math.Clamp((long)Math.Round((double)scroll * maxOffset / maxScroll), 0, maxOffset);
    }

    private static int ToScroll(long offset, long full, int total, int viewport)
    {
        if (full <= total)
        {
            return (int)Math.Clamp(offset, 0, total);
        }

        long maxOffset = Math.Max(1, full - viewport);
        long maxScroll = Math.Max(0, (long)total - viewport);
        return (int)Math.Clamp((long)Math.Round((double)offset * maxScroll / maxOffset), 0, maxScroll);
    }

    // The item that holds the focus goes away: the focus stays in the repeater, on the repeater itself, and returns to
    // the current item when it has one, where it was: on the item or on the same control of it (the keys of the list
    // keep working in between: Insert in an empty list).
    private void TakeFocus()
    {
        if (ContainsFocus && !Focused && CanFocus)
        {
            FocusedPart(out _returnFocusItem, out _returnFocusControl);
            ActiveControl = null;
            Focus();
            _returnFocus = Focused;
        }
    }

    // The item that contains the focus, and the control that has it (the item itself, or one of its controls).
    private bool FocusedPart(out DataRepeaterItem focusedItem, out Control focused)
    {
        focusedItem = null;
        focused = null;
        if (!ContainsFocus)
        {
            return false;
        }

        foreach (DataRepeaterItem item in _items)
        {
            if (item.ContainsFocus)
            {
                focusedItem = item;
                focused = item.Focused ? item : FocusedChild(item) ?? item;
                return true;
            }
        }

        return false;

        static Control FocusedChild(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (child.Focused)
                {
                    return child;
                }

                if (child.ContainsFocus)
                {
                    return FocusedChild(child);
                }
            }

            return null;
        }
    }

    /// <inheritdoc/>
    protected override void OnLayout(LayoutEventArgs levent)
    {
        bool nested = _inOnLayout;
        _inOnLayout = true;
        try
        {
            base.OnLayout(levent);
        }
        finally
        {
            _inOnLayout = nested;
        }

        if (!nested)
        {
            ApplyPendingScroll();
        }
    }

    // ScrollItemIntoView asked for while the items were laid out (from an event of an item): the scroll range is the
    // one of the list now.
    private void ApplyPendingScroll()
    {
        int index = _pendingScrollIndex;
        _pendingScrollIndex = -1;
        if (index > -1 && index < ItemCount && !_layingOut && !IsDisposed)
        {
            ScrollToItem(index, _pendingScrollAlign);
        }
    }

    private void LayoutItems()
    {
        Size display = ItemDisplaySize;

        if (DesignMode)
        {
            CommonProperties.SetLayoutBounds(this, Size.Empty);
            if (ItemTemplate.Parent == this)
            {
                ItemTemplate.SetBounds(0, 0, display.Width, display.Height);
            }

            return;
        }

        bool horizontal = IsHorizontal;
        int count = ItemCount;
        int extent = ItemExtent;
        long full = (long)count * extent;
        int total = (int)Math.Min(full, MaxExtent);
        CommonProperties.SetLayoutBounds(this, horizontal ? new Size(total, 0) : new Size(0, total));

        if (!CanRealizeItems)
        {
            return;
        }

        Point origin = AutoScrollPosition;
        Size client = ClientSize;
        int viewport = Math.Max(1, horizontal ? client.Width : client.Height);
        long scroll = ToListOffset(Math.Max(0, horizontal ? -origin.X : -origin.Y), full, total, viewport);

        int first = count == 0 ? 0 : (int)Math.Clamp(scroll / extent, 0, count - 1);
        int last = count == 0 ? -1 : (int)Math.Clamp((scroll + viewport - 1) / extent, first, count - 1);
        FirstDisplayedItemIndex = first;

        int from = Math.Max(0, first - _prefetchItems);
        int to = Math.Min(count - 1, last + _prefetchItems);
        int current = CurrentItemIndex;
        if (current >= count)
        {
            current = -1;
        }

        // The items that display a record that is not needed anymore become available. The item that holds the focus
        // stays where it is until the focus moves on.
        foreach (DataRepeaterItem item in _items)
        {
            int index = item.ItemIndex;
            if (index > -1 && (index >= count || ((index < from || index > to) && index != current && !item.ContainsFocus)))
            {
                Unbind(item);
            }
        }

        IExtenderProvider[] extenders = null;
        bool extendersRead = false;
        Dictionary<int, DataRepeaterItem> bound = [];
        List<DataRepeaterItem> available = [];
        foreach (DataRepeaterItem item in _items)
        {
            if (item.ItemIndex > -1 && bound.TryAdd(item.ItemIndex, item))
            {
                continue;
            }

            Unbind(item);
            available.Add(item);
        }

        // An available item for a record. The item that holds the focus without a record (its record was deleted) is
        // for the current record: the focus stays on the current item. The other records leave it alone.
        DataRepeaterItem Take(int index)
        {
            int at = -1;
            for (int i = 0; i < available.Count; i++)
            {
                bool focus = available[i].ContainsFocus;
                if (index == current && focus)
                {
                    at = i;
                    break;
                }

                if (at < 0 && !focus)
                {
                    at = i;
                    if (index != current)
                    {
                        break;
                    }
                }
            }

            if (at < 0)
            {
                if (!extendersRead)
                {
                    extendersRead = true;
                    extenders = EnumExtenders();
                }

                return CreateRepeaterItem(extenders);
            }

            DataRepeaterItem item = available[at];
            available.RemoveAt(at);
            return item;
        }

        Rectangle BoundsOf(int index)
        {
            int along = (int)Math.Clamp((long)index * extent - scroll, int.MinValue / 2, int.MaxValue / 2);
            return horizontal ? new Rectangle(along, 0, extent, display.Height) : new Rectangle(0, along, display.Width, extent);
        }

        for (int pass = 0; pass < 2; pass++)
        {
            // The current record first (it gets the item that holds the focus), then the records in view.
            int start = pass == 0 ? current : from;
            int end = pass == 0 ? current : to;
            if (pass == 0 && current < 0)
            {
                continue;
            }

            for (int index = start; index <= end; index++)
            {
                if (pass == 1 && index == current)
                {
                    continue;
                }

                bool rebind = !bound.TryGetValue(index, out DataRepeaterItem item);
                if (rebind)
                {
                    item = Take(index);
                    bound[index] = item;
                }

                Rectangle bounds = BoundsOf(index);
                if (item.Bounds != bounds)
                {
                    item.Bounds = bounds;
                }

                ((Control)item).TabIndex = Math.Max(0, index - from + 1);
                ((Control)item).TabStop = ItemHeaderVisible;

                if (rebind)
                {
                    BindItem(item, index);
                    if (_viewDirty || IsDisposed)
                    {
                        // A handler of ItemUpdate, ItemCloned or ItemSelected scrolled or changed the data: again.
                        return;
                    }
                }

                if (!((Control)item).Visible)
                {
                    ((Control)item).Visible = true;
                }
            }
        }

        // The items that are not used wait for the next records; a few only. One of them may hold the focus (the list
        // is empty, or its record went away while the current item had another): the focus goes to the current item.
        DataRepeaterItem currentItem = current > -1 ? bound.GetValueOrDefault(current) : null;
        int kept = 0;
        foreach (DataRepeaterItem free in available)
        {
            if (free.ContainsFocus)
            {
                TakeFocus();
            }

            if (++kept <= 2)
            {
                if (((Control)free).Visible)
                {
                    ((Control)free).Visible = false;
                }

                continue;
            }

            _items.Remove(free);
            Controls.Remove(free);
            free.Dispose();
        }

        // The other records with an item (the one that holds the focus) follow the scroll position too.
        foreach (DataRepeaterItem item in _items)
        {
            int index = item.ItemIndex;
            if (index > -1 && (index < from || index > to) && index != current)
            {
                Rectangle bounds = BoundsOf(index);
                if (item.Bounds != bounds)
                {
                    item.Bounds = bounds;
                }
            }
        }

        if (_returnFocus && currentItem is not null)
        {
            _returnFocus = false;
            Control control = _returnFocusControl;
            DataRepeaterItem previous = _returnFocusItem;
            _returnFocusControl = null;
            _returnFocusItem = null;
            if (Focused)
            {
                FocusItem(currentItem, control ?? previous, previous, forward: true);
            }
        }
    }

    // The item now displays the record at index: its controls read their values.
    private void BindItem(DataRepeaterItem item, int index)
    {
        item.ItemIndex = index;
        item.Record = (_dataManager as DataDataManager)?.GetRowOrNull(index);
        ApplyItemState(item);
        PushDataIntoRepeaterItem(item);
        OnItemUpdate(new DataRepeaterItemEventArgs(item));

        if (index == CurrentItemIndex && item.ItemIndex == index)
        {
            NotifyCurrentItemChanged();
        }
    }

    private void ApplyItemState(DataRepeaterItem item)
    {
        bool current = item.ItemIndex > -1 && item.ItemIndex == CurrentItemIndex;
        item.SetSelectionColors(current ? _selectedBackColor : Color.Empty, current ? _selectedForeColor : Color.Empty);
        item.NTInvalidateNonClient();
    }

    // The current item or the selection colors changed.
    private void UpdateItemStates()
    {
        foreach (DataRepeaterItem item in _items.ToArray())
        {
            if (!item.IsDisposed)
            {
                ApplyItemState(item);
            }
        }
    }

    // The colors of the template changed after items were cloned: the items follow. (The colors an application gives
    // an item in ItemUpdate are its own until then.)
    private void UpdateItemColors()
    {
        DataRepeaterItem template = ItemTemplate;
        Color back = ShouldSerialize(template, nameof(BackColor)) ? template.BackColor : Color.Empty;
        Color fore = ShouldSerialize(template, nameof(ForeColor)) ? template.ForeColor : Color.Empty;
        foreach (DataRepeaterItem item in _items.ToArray())
        {
            if (!item.IsDisposed)
            {
                item.SetTemplateColors(back, fore);
            }
        }

        static bool ShouldSerialize(DataRepeaterItem item, string property)
            => TypeDescriptor.GetProperties(item)[property]?.ShouldSerializeValue(item) ?? false;
    }

    // The header, the border or the orientation of the items changed.
    private void UpdateItemFrames()
    {
        UpdateItemTemplate();
        foreach (DataRepeaterItem item in _items.ToArray())
        {
            if (!item.IsDisposed)
            {
                item.UpdateFrame();
            }
        }

        UpdateView();
    }

    private void ResetScrollPosition()
    {
        _exactScroll = -1;
        if (Created && !DesignMode)
        {
            AutoScrollPosition = Point.Empty;
        }
    }

    /// <summary>
    ///  The item size, the item header and the template scale with the repeater (the AutoScaleMode of the form): the
    ///  template is not a child of the repeater while the application runs, so it is scaled here; the items are.
    /// </summary>
    /// <inheritdoc/>
    protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
    {
        base.ScaleControl(factor, specified);

        if (factor.Width == 1F && factor.Height == 1F)
        {
            return;
        }

        if (ItemTemplate.Parent != this)
        {
            bool updating = UpdatingItems;
            UpdatingItems = true;
            try
            {
                ItemTemplate.Scale(factor);
            }
            finally
            {
                UpdatingItems = updating;
            }
        }

        if (_itemHeaderSize is { } header)
        {
            _itemHeaderSize = Math.Clamp((int)Math.Round(header * (IsHorizontal ? factor.Height : factor.Width)), 0, 500);
        }

        _pendingTemplateSize = null;
        SetItemSize(new Size((int)Math.Round(_itemSize.Width * factor.Width), (int)Math.Round(_itemSize.Height * factor.Height)));
        UpdateItemFrames();
    }

    /// <inheritdoc/>
    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        UpdateItemFrames();
    }

    #endregion

    #region Current item and scrolling

    private void ScrollToItem(int index, bool alignStart)
    {
        if (!CanRealizeItems)
        {
            return;
        }

        if (_layingOut || _inOnLayout)
        {
            // Asked for by an event of an item while the items are laid out: done when they are.
            _pendingScrollIndex = index;
            _pendingScrollAlign = alignStart;
            return;
        }

        bool horizontal = IsHorizontal;
        int extent = ItemExtent;
        long full = (long)ItemCount * extent;
        int total = (int)Math.Min(full, MaxExtent);
        Size client = ClientSize;
        int viewport = Math.Max(1, horizontal ? client.Width : client.Height);
        Point origin = AutoScrollPosition;
        int scroll = Math.Max(0, horizontal ? -origin.X : -origin.Y);
        long offset = ToListOffset(scroll, full, total, viewport);

        long start = (long)index * extent;
        long target = offset;
        if (alignStart || start < offset || extent >= viewport)
        {
            target = start;
        }
        else if (start + extent > offset + viewport)
        {
            target = start + extent - viewport;
        }

        target = Math.Clamp(target, 0, Math.Max(0, full - viewport));
        if (target == offset)
        {
            return;
        }

        int newScroll = ToScroll(target, full, total, viewport);
        _exactListOffset = target;
        _exactScroll = newScroll;
        if (newScroll != scroll)
        {
            AutoScrollPosition = horizontal ? new Point(newScroll, 0) : new Point(0, newScroll);
        }
        else
        {
            // A long list: the scroll bar is where it was, the items are not.
            PerformItemLayout();
        }
    }

    // The position in the data changed (the user, the application or the data source moved it).
    private void OnCurrentPositionChanged()
    {
        if (DesignMode)
        {
            return;
        }

        int index = CurrentItemIndex;

        // Where the focus is, to keep it on the same control of the new current item.
        FocusedPart(out DataRepeaterItem focusedItem, out Control focused);

        if (index > -1 && index < ItemCount)
        {
            ScrollToItem(index, alignStart: false);
        }

        if (CurrentItem is null)
        {
            UpdateView();
        }

        UpdateItemStates();

        DataRepeaterItem current = CurrentItem;
        if (_userSelecting)
        {
            // The user is entering an item: the focus is where it goes.
        }
        else if (current is not null && focusedItem is not null && focusedItem != current)
        {
            FocusItem(current, focused, focusedItem, forward: true);

            // The item that held the focus is released.
            UpdateView();
        }
        else if (current is not null && Focused)
        {
            // The repeater itself had the focus (its list was empty): the current item takes it.
            current.Focus();
        }

        NotifyCurrentItemChanged();
    }

    // Moves the focus to an item: to the control that had it in another item, to its first (or last) control, or to
    // the item itself.
    private static void FocusItem(DataRepeaterItem item, Control focused, DataRepeaterItem focusedItem, bool forward)
    {
        if (focused is not null && focused != focusedItem && !string.IsNullOrEmpty(focused.Name))
        {
            foreach (Control match in item.Controls.Find(focused.Name, searchAllChildren: true))
            {
                if (match.GetType() == focused.GetType() && match.CanFocus)
                {
                    match.Focus();
                    return;
                }
            }
        }

        if (focused is not null && focused == focusedItem || !item.SelectNextControl(null, forward, tabStopOnly: true, nested: true, wrap: false))
        {
            item.Focus();
        }
    }

    /// <summary>
    ///  The user entered or clicked an item: it becomes the current one, once what was entered in the current item is
    ///  written to its record. False when that is refused: the current item stays.
    /// </summary>
    internal bool SelectItemFromUser(DataRepeaterItem item)
    {
        if (item.ItemIndex < 0 || item.ItemIndex == CurrentItemIndex)
        {
            return item.ItemIndex > -1;
        }

        if (ResettingItemTemplate)
        {
            return false;
        }

        bool selecting = _userSelecting;
        _userSelecting = true;
        try
        {
            if (!EndCurrentItemEdit())
            {
                return false;
            }

            // Committing the edit can move the records (a sorted or filtered data source): the index of the item is
            // the one it has now.
            int index = item.ItemIndex;
            if (index > -1 && index < ItemCount && index != _dataManager.Position)
            {
                _dataManager.Position = index;
            }

            return item.ItemIndex > -1 && item.ItemIndex == CurrentItemIndex;
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            OnDataError(new DataRepeaterDataErrorEventArgs(null, null, null, ex));
            return false;
        }
        finally
        {
            _userSelecting = selecting;
        }
    }

    #endregion

    #region Keyboard

    /// <inheritdoc/>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Escape cancels what was entered in the current item (also what the data source refused).
        if (!DesignMode && keyData == Keys.Escape && CurrentItem is { Modified: true } modified && modified.ContainsFocus)
        {
            CancelEdit();
            return true;
        }

        // The keys of the list, when the list or an item has the focus rather than one of the controls of an item.
        if (!DesignMode && Enabled && (keyData & Keys.Modifiers) == Keys.None && ItemHasFocus())
        {
            int count = ItemCount;
            int current = CurrentItemIndex;
            Size client = ClientSize;
            int page = Math.Max(1, (IsHorizontal ? client.Width : client.Height) / ItemExtent);
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up when !IsHorizontal:
                case Keys.Left when IsHorizontal:
                    return MoveCurrent(current - 1, count);

                case Keys.Down when !IsHorizontal:
                case Keys.Right when IsHorizontal:
                    return MoveCurrent(current + 1, count);

                case Keys.PageUp:
                    return MoveCurrent(current - page, count);

                case Keys.PageDown:
                    return MoveCurrent(current + page, count);

                case Keys.Home:
                    return MoveCurrent(0, count);

                case Keys.End:
                    return MoveCurrent(count - 1, count);

                case Keys.Insert:
                    if (_allowUserToAddItems)
                    {
                        UserAddItem();
                    }

                    return true;

                case Keys.Delete:
                    if (_allowUserToDeleteItems)
                    {
                        UserDeleteItem();
                    }

                    return true;
            }
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private bool ItemHasFocus()
    {
        if (Focused)
        {
            return true;
        }

        foreach (DataRepeaterItem item in _items)
        {
            if (item.Focused)
            {
                return true;
            }
        }

        return false;
    }

    private bool MoveCurrent(int index, int count)
    {
        if (count > 0)
        {
            index = Math.Clamp(index, 0, count - 1);
            if (index != CurrentItemIndex)
            {
                CurrentItemIndex = index;
            }
            else
            {
                ScrollToItem(index, alignStart: false);
            }
        }

        return true;
    }

    /// <summary>
    ///  Tab moves through the controls of the current item, then to the next record; after the last record the focus
    ///  leaves the repeater.
    /// </summary>
    /// <inheritdoc/>
    protected override bool ProcessTabKey(bool forward)
    {
        DataRepeaterItem current = CurrentItem;
        Control active = ActiveControl;
        if (DesignMode || current is null || active is null || (active != current && !current.Contains(active)))
        {
            return base.ProcessTabKey(forward);
        }

        if (current.SelectNextControl(active, forward, tabStopOnly: true, nested: true, wrap: false))
        {
            return true;
        }

        // Past the last (or first) control of the item: the next (or previous) record.
        int index = current.ItemIndex + (forward ? 1 : -1);
        if (index < 0 || index >= ItemCount)
        {
            return false;
        }

        CurrentItemIndex = index;
        DataRepeaterItem next = CurrentItem;
        if (next is null || next == current)
        {
            // What was entered is not accepted: the focus stays in the item.
            return true;
        }

        FocusItem(next, null, null, forward);
        return true;
    }

    /// <summary>The focus enters the repeater with the keyboard: it goes to the current item.</summary>
    /// <inheritdoc/>
    protected override void Select(bool directed, bool forward)
    {
        if (directed && !DesignMode && CurrentItem is { } current && current.CanFocus)
        {
            ScrollToItem(current.ItemIndex, alignStart: false);
            FocusItem(current, null, null, forward);
            return;
        }

        base.Select(directed, forward);
    }

    #endregion
}
