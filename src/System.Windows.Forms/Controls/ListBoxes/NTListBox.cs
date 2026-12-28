// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  The managed replacement of the native LISTBOX control (and of the list of a COMBOBOX): the strings, the
///  selection state, the caret and anchor items, the item heights, the scroll position, the scroll bars, keyboard
///  and mouse handling (selection modes, extended selection with Shift/Ctrl, type-ahead search, drag selection,
///  wheel) and the layout of the items (single or multiple columns, fixed or variable heights).
/// </summary>
/// <remarks>
///  <para>
///   The engine works in "list coordinates": (0, 0) is the top-left corner of the area inside the border. The
///   client area (where items are drawn) starts at (0, 0); the vertical scroll bar is on its right and the horizontal
///   one below it. The host (<see cref="ListBox"/>, the combo box dropdown) translates its coordinates, paints the
///   border, forwards the input and paints the items through <see cref="Paint"/>.
///  </para>
///  <para>
///   Like the native control, the engine reports user changes through notifications (<see cref="SelChange"/> =
///   LBN_SELCHANGE, <see cref="DblClk"/> = LBN_DBLCLK); changes made through its methods do not notify.
///  </para>
/// </remarks>
internal sealed class NTListBox
{
    /// <summary>The default column width of a multi-column list (no LB_SETCOLUMNWIDTH).</summary>
    internal const int DefaultColumnWidth = 120;

    private sealed class Entry(string text, int height)
    {
        internal string Text = text;
        internal int Height = height;
        internal bool Selected;
    }

    private readonly List<Entry> _items = [];
    private int _itemHeight = 13;
    private int _caret = -1;
    private int _anchor = -1;
    private int _top;
    private int _horizontalOffset;
    private int _horizontalExtent;
    private int _columnWidth;
    private Size _size;
    private Size _clientSize;
    private bool _vScrollShown;
    private bool _hScrollShown;
    private bool _captured;
    private Point _lastMouse;
    private NTTimer? _dragTimer;
    private NTScrollBar? _vBar;
    private NTScrollBar? _hBar;
    private NTScrollBar? _mouseBar;
    private string _search = string.Empty;
    private long _searchTime;

    /// <summary>The control or dropdown that hosts the list (used for the focus and enabled states).</summary>
    internal NTListBox()
    {
    }

    // ------------------------------------------------------------------------------------------------------------
    // Notifications
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>An area of the client (list coordinates) must be repainted; <see langword="null"/> for everything.</summary>
    internal event Action<Rectangle?>? Invalidated;

    /// <summary>The scroll bars changed (visibility, position): the non-client area must be repainted.</summary>
    internal event Action? ScrollBarsChanged;

    /// <summary>The visibility of a scroll bar changed: the client size changes.</summary>
    internal event Action? ScrollBarVisibilityChanged;

    /// <summary>LBN_SELCHANGE: the user changed the selection (or clicked an item).</summary>
    internal event Action? SelChange;

    /// <summary>LBN_DBLCLK: the user double-clicked an item.</summary>
    internal event Action? DblClk;

    /// <summary>The top index changed (scrolling).</summary>
    internal event Action? TopIndexChanged;

    /// <summary>WM_MEASUREITEM for variable height lists: returns the height of an item being added.</summary>
    internal Func<int, int>? MeasureItem { get; set; }

    /// <summary>
    ///  WM_VKEYTOITEM (LBS_WANTKEYBOARDINPUT): called before a navigation key is processed; returns
    ///  <see langword="true"/> when the key was handled by the owner (-2).
    /// </summary>
    internal Func<Keys, bool>? VKeyToItem { get; set; }

    // ------------------------------------------------------------------------------------------------------------
    // Styles (CreateParams of the native control)
    // ------------------------------------------------------------------------------------------------------------

    internal SelectionMode SelectionMode { get; set; } = SelectionMode.One;

    /// <summary>LBS_MULTICOLUMN: items flow in columns, scrolled horizontally.</summary>
    internal bool MultiColumn { get; set; }

    /// <summary>LBS_OWNERDRAWVARIABLE: each item has its own height.</summary>
    internal bool VariableHeight { get; set; }

    /// <summary>WS_VSCROLL.</summary>
    internal bool VerticalScrollBar { get; set; } = true;

    /// <summary>WS_HSCROLL (horizontal extent of a single-column list, or the columns of a multi-column one).</summary>
    internal bool HorizontalScrollBar { get; set; }

    /// <summary>LBS_DISABLENOSCROLL: the scroll bars are always shown (disabled when not needed).</summary>
    internal bool DisableNoScroll { get; set; }

    /// <summary>Whether the hosting window has the keyboard focus (the caret item shows a focus rectangle).</summary>
    internal bool Focused { get; set; }

    /// <summary>Whether the hosting window is enabled.</summary>
    internal bool Enabled { get; set; } = true;

    /// <summary>Whether mouse moves select the item under the mouse even when no button is pressed (combo dropdown).</summary>
    internal bool HotTracking { get; set; }

    /// <summary>LB_SETITEMHEIGHT / LB_GETITEMHEIGHT for fixed height lists.</summary>
    internal int ItemHeight
    {
        get => _itemHeight;
        set
        {
            value = Math.Max(1, value);
            if (_itemHeight != value)
            {
                _itemHeight = value;
                OnLayoutChanged();
            }
        }
    }

    /// <summary>LB_SETCOLUMNWIDTH (0 = default width).</summary>
    internal int ColumnWidth
    {
        get => _columnWidth;
        set
        {
            if (_columnWidth != value)
            {
                _columnWidth = value;
                OnLayoutChanged();
            }
        }
    }

    private int EffectiveColumnWidth => _columnWidth > 0 ? _columnWidth : DefaultColumnWidth;

    /// <summary>LB_SETHORIZONTALEXTENT.</summary>
    internal int HorizontalExtent
    {
        get => _horizontalExtent;
        set
        {
            value = Math.Max(0, value);
            if (_horizontalExtent != value)
            {
                _horizontalExtent = value;
                OnLayoutChanged();
            }
        }
    }

    /// <summary>The size of the list window inside the border (client area plus scroll bars).</summary>
    internal Size Size
    {
        get => _size;
        set
        {
            if (_size != value)
            {
                _size = value;
                OnLayoutChanged();
            }
        }
    }

    /// <summary>The client area (where the items are drawn), in list coordinates.</summary>
    internal Rectangle ClientRectangle => new(Point.Empty, _clientSize);

    internal bool VScrollShown => _vScrollShown;

    internal bool HScrollShown => _hScrollShown;

    // ------------------------------------------------------------------------------------------------------------
    // Items (LB_ADDSTRING, LB_INSERTSTRING, LB_DELETESTRING, LB_RESETCONTENT, LB_GETTEXT)
    // ------------------------------------------------------------------------------------------------------------

    internal int Count => _items.Count;

    internal int Add(string? text) => Insert(_items.Count, text);

    internal int Insert(int index, string? text)
    {
        if (index < 0 || index > _items.Count)
        {
            index = _items.Count;
        }

        Entry entry = new(text ?? string.Empty, _itemHeight);
        _items.Insert(index, entry);
        if (VariableHeight && MeasureItem is { } measure)
        {
            entry.Height = Math.Max(1, measure(index));
        }

        if (_caret >= index)
        {
            _caret++;
        }

        if (_anchor >= index)
        {
            _anchor++;
        }

        if (_items.Count == 1)
        {
            // The first item gets the caret.
            _caret = 0;
        }

        OnLayoutChanged();
        return index;
    }

    internal void RemoveAt(int index)
    {
        if (index < 0 || index >= _items.Count)
        {
            return;
        }

        _items.RemoveAt(index);
        if (_caret > index)
        {
            _caret--;
        }

        _caret = Math.Min(_caret, _items.Count - 1);
        if (_anchor > index)
        {
            _anchor--;
        }

        _anchor = Math.Min(_anchor, _items.Count - 1);

        if (_items.Count == 0)
        {
            _caret = -1;
            _anchor = -1;
        }

        OnLayoutChanged();
    }

    internal void Clear()
    {
        _items.Clear();
        _caret = -1;
        _anchor = -1;
        _top = 0;
        _horizontalOffset = 0;
        OnLayoutChanged();
    }

    internal string GetText(int index) => index >= 0 && index < _items.Count ? _items[index].Text : string.Empty;

    internal void SetText(int index, string? text)
    {
        if (index >= 0 && index < _items.Count)
        {
            _items[index].Text = text ?? string.Empty;
            InvalidateItem(index);
        }
    }

    /// <summary>LB_GETITEMHEIGHT.</summary>
    internal int GetItemHeight(int index)
        => VariableHeight && index >= 0 && index < _items.Count ? _items[index].Height : _itemHeight;

    /// <summary>LB_SETITEMHEIGHT for one item of a variable height list.</summary>
    internal void SetItemHeight(int index, int height)
    {
        if (VariableHeight && index >= 0 && index < _items.Count)
        {
            _items[index].Height = Math.Max(1, height);
            OnLayoutChanged();
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Selection (LB_SETCURSEL, LB_GETCURSEL, LB_SETSEL, LB_GETSEL, LB_GETSELCOUNT, LB_GETSELITEMS, LB_*CARETINDEX)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>LB_GETCURSEL: the selected item of a single selection list (the caret item of a multiple one).</summary>
    internal int CurrentSelection
    {
        get
        {
            if (SelectionMode is SelectionMode.MultiSimple or SelectionMode.MultiExtended)
            {
                return _caret >= 0 && _caret < _items.Count && _items[_caret].Selected ? _caret : FirstSelected();
            }

            return FirstSelected();
        }
    }

    private int FirstSelected()
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].Selected)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>LB_SETCURSEL: selects one item (-1 = none) and scrolls it into view.</summary>
    internal void SetCurrentSelection(int index)
    {
        if (index >= _items.Count)
        {
            index = -1;
        }

        for (int i = 0; i < _items.Count; i++)
        {
            SetSelectedCore(i, i == index);
        }

        if (index >= 0)
        {
            _caret = index;
            _anchor = index;
            EnsureVisible(index);
        }
    }

    /// <summary>LB_GETSEL.</summary>
    /// <summary>Deselects all the items. The list doesn't scroll.</summary>
    internal void ClearSelection()
    {
        for (int i = 0; i < _items.Count; i++)
        {
            SetSelectedCore(i, false);
        }
    }

    internal bool GetSelected(int index) => index >= 0 && index < _items.Count && _items[index].Selected;

    /// <summary>LB_SETSEL (multiple selection lists): -1 changes every item.</summary>
    internal void SetSelected(int index, bool selected)
    {
        if (SelectionMode == SelectionMode.None)
        {
            return;
        }

        if (index == -1)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                SetSelectedCore(i, selected);
            }

            return;
        }

        if (index < 0 || index >= _items.Count)
        {
            return;
        }

        if (SelectionMode == SelectionMode.One)
        {
            SetCurrentSelection(selected ? index : (GetSelected(index) ? -1 : CurrentSelection));
            return;
        }

        SetSelectedCore(index, selected);
        if (selected)
        {
            _caret = index;
            _anchor = index;
        }
    }

    /// <summary>LB_GETSELCOUNT.</summary>
    internal int SelectedCount
    {
        get
        {
            int count = 0;
            foreach (Entry entry in _items)
            {
                if (entry.Selected)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>LB_GETSELITEMS.</summary>
    internal int[] GetSelectedIndices()
    {
        List<int> result = [];
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].Selected)
            {
                result.Add(i);
            }
        }

        return [.. result];
    }

    /// <summary>LB_GETCARETINDEX / LB_SETCARETINDEX.</summary>
    internal int CaretIndex
    {
        get => _caret;
        set
        {
            if (value < -1 || value >= _items.Count || value == _caret)
            {
                return;
            }

            int old = _caret;
            _caret = value;
            InvalidateItem(old);
            InvalidateItem(value);
            if (value >= 0)
            {
                EnsureVisible(value);
            }
        }
    }

    internal int AnchorIndex => _anchor;

    private bool SetSelectedCore(int index, bool selected)
    {
        Entry entry = _items[index];
        if (entry.Selected == selected)
        {
            return false;
        }

        entry.Selected = selected;
        InvalidateItem(index);
        return true;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Layout and scrolling
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The number of items per column of a multi-column list.</summary>
    private int ItemsPerColumn => Math.Max(1, _clientSize.Height / _itemHeight);

    /// <summary>The number of whole items visible from the top (fixed heights), at least 1.</summary>
    internal int PageSize
    {
        get
        {
            if (MultiColumn)
            {
                return ItemsPerColumn * VisibleColumns;
            }

            if (!VariableHeight)
            {
                return Math.Max(1, _clientSize.Height / _itemHeight);
            }

            int height = 0;
            int count = 0;
            for (int i = _top; i < _items.Count; i++)
            {
                height += _items[i].Height;
                if (height > _clientSize.Height && count > 0)
                {
                    break;
                }

                count++;
            }

            return Math.Max(1, count);
        }
    }

    private int VisibleColumns => Math.Max(1, _clientSize.Width / EffectiveColumnWidth);

    private int ColumnCount => (_items.Count + ItemsPerColumn - 1) / ItemsPerColumn;

    /// <summary>The largest top index (the last page shows the last items).</summary>
    internal int MaxTopIndex
    {
        get
        {
            if (_items.Count == 0)
            {
                return 0;
            }

            if (MultiColumn)
            {
                return Math.Max(0, ColumnCount - VisibleColumns) * ItemsPerColumn;
            }

            if (!VariableHeight)
            {
                return Math.Max(0, _items.Count - Math.Max(1, _clientSize.Height / _itemHeight));
            }

            int height = 0;
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                height += _items[i].Height;
                if (height > _clientSize.Height)
                {
                    return Math.Min(i + 1, _items.Count - 1);
                }
            }

            return 0;
        }
    }

    /// <summary>
    ///  How the list scrolls (<see cref="Control.NTScrollArea"/>), its client area at <paramref name="origin"/>; a
    ///  multi-column list does not say.
    /// </summary>
    internal NTScrollArea? ScrollArea(Point origin = default)
    {
        if (MultiColumn || MaxTopIndex == 0)
        {
            return null;
        }

        int line = GetItemHeight(_top);
        (int[] before, int[] after) = VariableHeight
            ? NTScrollArea.Distances(line, n => _top + n >= 0 && _top + n < _items.Count ? _items[_top + n].Height : null)
            : ([], []);
        int lines = SystemInformation.MouseWheelScrollLines;
        return new NTScrollArea(new Rectangle(origin, _clientSize), new Point(0, _top), new Point(0, MaxTopIndex), line)
        {
            Wheel = lines < 0 ? PageSize : Math.Max(1, lines),
            Before = before,
            After = after,
            Keys = NTScrollKeys.Of(_caret, _top, PageSize, 1, NTScrollEnds.Alone),
        };
    }

    /// <summary>LB_GETTOPINDEX / LB_SETTOPINDEX.</summary>
    internal int TopIndex
    {
        get => _top;
        set => SetTopIndex(value);
    }

    private void SetTopIndex(int value)
    {
        if (MultiColumn)
        {
            value = value / ItemsPerColumn * ItemsPerColumn;
        }

        value = Math.Clamp(value, 0, MaxTopIndex);
        if (value != _top)
        {
            _top = value;
            Invalidate(null);
            UpdateScrollBars();
            TopIndexChanged?.Invoke();
        }
    }

    /// <summary>The horizontal scroll offset of a single-column list, in pixels.</summary>
    internal int HorizontalOffset
    {
        get => _horizontalOffset;
        set
        {
            value = Math.Clamp(value, 0, Math.Max(0, _horizontalExtent - _clientSize.Width));
            if (value != _horizontalOffset)
            {
                _horizontalOffset = value;
                Invalidate(null);
                UpdateScrollBars();
            }
        }
    }

    /// <summary>Scrolls so that the item is entirely visible (like LISTBOX_MakeItemVisible).</summary>
    internal void EnsureVisible(int index)
    {
        if (index < 0 || index >= _items.Count)
        {
            return;
        }

        if (MultiColumn)
        {
            int perColumn = ItemsPerColumn;
            int column = index / perColumn;
            int topColumn = _top / perColumn;
            if (column < topColumn)
            {
                SetTopIndex(column * perColumn);
            }
            else if (column >= topColumn + VisibleColumns)
            {
                SetTopIndex((column - VisibleColumns + 1) * perColumn);
            }

            return;
        }

        if (index < _top)
        {
            SetTopIndex(index);
            return;
        }

        if (!VariableHeight)
        {
            int page = Math.Max(1, _clientSize.Height / _itemHeight);
            if (index >= _top + page)
            {
                SetTopIndex(index - page + 1);
            }

            return;
        }

        // Variable heights: move the top down until the item's bottom is visible.
        int top = _top;
        while (top < index)
        {
            int bottom = 0;
            for (int i = top; i <= index; i++)
            {
                bottom += _items[i].Height;
            }

            if (bottom <= _clientSize.Height)
            {
                break;
            }

            top++;
        }

        SetTopIndex(top);
    }

    /// <summary>LB_GETITEMRECT: the rectangle of an item in client coordinates (it may be outside the client).</summary>
    internal Rectangle GetItemRectangle(int index)
    {
        int width = Math.Max(_clientSize.Width, _horizontalExtent);
        if (index < 0)
        {
            return new Rectangle(-_horizontalOffset, 0, width, _itemHeight);
        }

        if (MultiColumn)
        {
            int perColumn = ItemsPerColumn;
            int columnWidth = EffectiveColumnWidth;
            int column = index / perColumn - _top / perColumn;
            return new Rectangle(column * columnWidth, index % perColumn * _itemHeight, columnWidth, _itemHeight);
        }

        if (!VariableHeight)
        {
            return new Rectangle(-_horizontalOffset, (index - _top) * _itemHeight, width, _itemHeight);
        }

        int y = 0;
        if (index >= _top)
        {
            for (int i = _top; i < index; i++)
            {
                y += _items[i].Height;
            }
        }
        else
        {
            for (int i = index; i < _top; i++)
            {
                y -= _items[i].Height;
            }
        }

        return new Rectangle(-_horizontalOffset, y, width, GetItemHeight(index));
    }

    /// <summary>
    ///  LB_ITEMFROMPOINT: the nearest item to a client point; <paramref name="outside"/> is set when the point is not
    ///  on an item (outside the client area or below the last item).
    /// </summary>
    internal int ItemFromPoint(Point point, out bool outside)
    {
        outside = !ClientRectangle.Contains(point);
        if (_items.Count == 0)
        {
            outside = true;
            return 0;
        }

        int index;
        if (MultiColumn)
        {
            int perColumn = ItemsPerColumn;
            int column = Math.Max(0, point.X) / EffectiveColumnWidth;
            int row = Math.Clamp(point.Y / _itemHeight, 0, perColumn - 1);
            if (point.Y >= perColumn * _itemHeight)
            {
                outside = true;
            }

            index = _top + column * perColumn + row;
        }
        else if (!VariableHeight)
        {
            index = point.Y < 0 ? _top - 1 + (point.Y + 1) / _itemHeight : _top + point.Y / _itemHeight;
        }
        else
        {
            index = _top;
            int y = 0;
            if (point.Y < 0)
            {
                while (index > 0 && y > point.Y)
                {
                    index--;
                    y -= _items[index].Height;
                }
            }
            else
            {
                while (index < _items.Count && y + _items[index].Height <= point.Y)
                {
                    y += _items[index].Height;
                    index++;
                }
            }
        }

        if (index >= _items.Count)
        {
            outside = true;
            index = _items.Count - 1;
        }

        if (index < 0)
        {
            outside = true;
            index = 0;
        }

        return index;
    }

    /// <summary>Recomputes the client size and the scroll bars after a change of size, items or styles.</summary>
    private void OnLayoutChanged()
    {
        bool oldV = _vScrollShown;
        bool oldH = _hScrollShown;
        ComputeScrollBars();
        if (_top > MaxTopIndex)
        {
            _top = MaxTopIndex;
        }

        _horizontalOffset = Math.Clamp(_horizontalOffset, 0, Math.Max(0, _horizontalExtent - _clientSize.Width));
        Invalidate(null);
        UpdateScrollBars();
        if (oldV != _vScrollShown || oldH != _hScrollShown)
        {
            ScrollBarVisibilityChanged?.Invoke();
        }
    }

    /// <summary>Applies the style changes made through the properties (what recreating the window did).</summary>
    internal void Refresh() => OnLayoutChanged();

    private void ComputeScrollBars()
    {
        int barWidth = SystemInformation.VerticalScrollBarWidth;
        int barHeight = SystemInformation.HorizontalScrollBarHeight;
        bool v = false;
        bool h = false;
        for (int pass = 0; pass < 3; pass++)
        {
            _clientSize = new Size(Math.Max(0, _size.Width - (v ? barWidth : 0)), Math.Max(0, _size.Height - (h ? barHeight : 0)));
            bool newV;
            bool newH;
            if (MultiColumn)
            {
                newV = false;
                newH = ColumnCount > VisibleColumns || DisableNoScroll;
            }
            else
            {
                newV = VerticalScrollBar && (DisableNoScroll || MaxTopIndexFor(_clientSize.Height) > 0);
                newH = HorizontalScrollBar && (DisableNoScroll || _horizontalExtent > _clientSize.Width);
            }

            if (newV == v && newH == h)
            {
                break;
            }

            v = newV;
            h = newH;
        }

        _clientSize = new Size(Math.Max(0, _size.Width - (v ? barWidth : 0)), Math.Max(0, _size.Height - (h ? barHeight : 0)));
        _vScrollShown = v;
        _hScrollShown = h;
    }

    private int MaxTopIndexFor(int clientHeight)
    {
        if (!VariableHeight)
        {
            return Math.Max(0, _items.Count - Math.Max(1, clientHeight / _itemHeight));
        }

        int height = 0;
        foreach (Entry entry in _items)
        {
            height += entry.Height;
        }

        return height > clientHeight ? 1 : 0;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Scroll bars
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The scroll bar of an axis, if created (accessibility).</summary>
    internal NTScrollBar? AccessibleScrollBar(bool vertical) => vertical ? _vBar : _hBar;

    private NTScrollBar VBar => _vBar ??= CreateBar(vertical: true);

    private NTScrollBar HBar => _hBar ??= CreateBar(vertical: false);

    private Control? _overlayHost;
    private Func<Point>? _overlayOrigin;

    /// <summary>
    ///  Sets the control over which the overlay scroll indicators of the list are drawn (overlay scroll bars), and the
    ///  position of the list's (0,0) in that control's client area (<see langword="null"/>: the same origin).
    /// </summary>
    /// <summary>
    ///  Whether the vertical scroll bar goes left of the client area when the host has WS_EX_LEFTSCROLLBAR (the host
    ///  then adds the bar to the left of its non-client area: ListBox and the dropdown list).
    /// </summary>
    internal bool FollowsHostScrollBarSide { get; set; }

    internal void SetOverlayHost(Control? host, Func<Point>? origin = null)
    {
        _overlayHost = host;
        _overlayOrigin = origin;
        AttachOverlay(_vBar, vertical: true);
        AttachOverlay(_hBar, vertical: false);
    }

    private void AttachOverlay(NTScrollBar? bar, bool vertical)
        => bar?.AttachOverlay(
            _overlayHost,
            vertical ? () => _vScrollShown : () => _hScrollShown,
            () =>
            {
                // In overlay mode the list client area is the whole list.
                Rectangle client = ClientRectangle;
                Point origin = _overlayOrigin?.Invoke() ?? Point.Empty;
                client.Offset(origin);
                return client;
            });

    private NTScrollBar CreateBar(bool vertical)
    {
        NTScrollBar bar = new(vertical, _ => ScrollBarsChanged?.Invoke());
        AttachOverlay(bar, vertical);
        bar.Scroll += (type, position) => OnScroll(vertical, type, position);
        return bar;
    }

    private void LayoutScrollBars()
    {
        // WS_EX_LEFTSCROLLBAR (RightToLeft.Yes): the vertical bar is left of the client area.
        bool left = FollowsHostScrollBarSide && _overlayHost?.NTLeftScrollBar == true;
        int barWidth = _size.Width - _clientSize.Width;
        if (_vScrollShown)
        {
            VBar.Bounds = new Rectangle(left ? 0 : _clientSize.Width, 0, barWidth, _clientSize.Height);
        }

        if (_hScrollShown)
        {
            HBar.Bounds = new Rectangle(left && _vScrollShown ? barWidth : 0, _clientSize.Height, _clientSize.Width, _size.Height - _clientSize.Height);
        }
    }

    private void UpdateScrollBars()
    {
        LayoutScrollBars();
        if (_vScrollShown)
        {
            NTScrollBar bar = VBar;
            int max = Math.Max(0, _items.Count - 1);
            bar.Minimum = 0;
            bar.Maximum = max;
            bar.PageSize = Math.Max(1, _items.Count - MaxTopIndex);
            bar.Enabled = Enabled && MaxTopIndex > 0;
            if (!bar.IsTracking)
            {
                bar.Value = _top;
            }
        }

        if (_hScrollShown)
        {
            NTScrollBar bar = HBar;
            if (MultiColumn)
            {
                int columns = Math.Max(1, ColumnCount);
                bar.Minimum = 0;
                bar.Maximum = columns - 1;
                bar.PageSize = Math.Max(1, VisibleColumns);
                bar.Enabled = Enabled && columns > VisibleColumns;
                if (!bar.IsTracking)
                {
                    bar.Value = _top / ItemsPerColumn;
                }
            }
            else
            {
                bar.Minimum = 0;
                bar.Maximum = Math.Max(0, Math.Max(_horizontalExtent, _clientSize.Width) - 1);
                bar.PageSize = Math.Max(1, _clientSize.Width);
                bar.Enabled = Enabled && _horizontalExtent > _clientSize.Width;
                if (!bar.IsTracking)
                {
                    bar.Value = _horizontalOffset;
                }
            }
        }

        ScrollBarsChanged?.Invoke();
    }

    /// <summary>WM_VSCROLL / WM_HSCROLL of LISTBOX.</summary>
    private void OnScroll(bool vertical, ScrollEventType type, int position)
    {
        if (vertical || MultiColumn)
        {
            int unit = MultiColumn ? ItemsPerColumn : 1;
            int page = MultiColumn ? VisibleColumns * unit : Math.Max(1, PageSize - 1);
            int target = type switch
            {
                ScrollEventType.SmallDecrement => _top - unit,
                ScrollEventType.SmallIncrement => _top + unit,
                ScrollEventType.LargeDecrement => _top - page,
                ScrollEventType.LargeIncrement => _top + page,
                ScrollEventType.ThumbTrack or ScrollEventType.ThumbPosition => position * unit,
                ScrollEventType.First => 0,
                ScrollEventType.Last => MaxTopIndex,
                _ => _top,
            };

            SetTopIndex(target);
        }
        else
        {
            int small = Math.Max(1, _itemHeight);
            int target = type switch
            {
                ScrollEventType.SmallDecrement => _horizontalOffset - small,
                ScrollEventType.SmallIncrement => _horizontalOffset + small,
                ScrollEventType.LargeDecrement => _horizontalOffset - _clientSize.Width,
                ScrollEventType.LargeIncrement => _horizontalOffset + _clientSize.Width,
                ScrollEventType.ThumbTrack or ScrollEventType.ThumbPosition => position,
                ScrollEventType.First => 0,
                ScrollEventType.Last => _horizontalExtent,
                _ => _horizontalOffset,
            };

            HorizontalOffset = target;
        }

        UpdateScrollBars();
    }

    /// <summary>Paints the scroll bars (list coordinates).</summary>
    internal void PaintScrollBars(Graphics g)
    {
        if (!_vScrollShown && !_hScrollShown)
        {
            return;
        }

        LayoutScrollBars();
        if (_vScrollShown)
        {
            VBar.Paint(g);
        }

        if (_hScrollShown)
        {
            HBar.Paint(g);
        }

        if (_vScrollShown && _hScrollShown)
        {
            Rectangle corner = new(_clientSize.Width, _clientSize.Height, _size.Width - _clientSize.Width, _size.Height - _clientSize.Height);
            NTScrollBar.PaintCorner(g, corner);
        }
    }

    private NTScrollBar? BarAt(Point point)
    {
        LayoutScrollBars();
        if (_vScrollShown && VBar.Bounds.Contains(point))
        {
            return VBar;
        }

        if (_hScrollShown && HBar.Bounds.Contains(point))
        {
            return HBar;
        }

        return null;
    }

    /// <summary>Whether a point (list coordinates) is on a scroll bar.</summary>
    internal bool IsOnScrollBar(Point point) => BarAt(point) is not null;

    /// <summary>Whether a scroll bar is being dragged or pressed.</summary>
    internal bool IsScrollBarTracking => _mouseBar is { IsTracking: true };

    internal void ScrollBarMouseMove(Point point)
    {
        if (_mouseBar is { IsTracking: true } tracking)
        {
            tracking.OnMouseMove(point);
            return;
        }

        NTScrollBar? bar = BarAt(point);
        if (bar != _mouseBar)
        {
            _mouseBar?.OnMouseLeave();
            _mouseBar = bar;
        }

        bar?.OnMouseMove(point);
    }

    /// <summary>A button went down on the scroll bars; returns whether a bar was hit.</summary>
    internal bool ScrollBarMouseDown(Point point, MouseButtons button)
    {
        NTScrollBar? bar = BarAt(point);
        if (bar is null)
        {
            return false;
        }

        _mouseBar = bar;
        bar.OnMouseDown(point, button);
        return true;
    }

    internal void ScrollBarMouseUp(Point point, MouseButtons button) => _mouseBar?.OnMouseUp(point, button);

    internal void ScrollBarMouseLeave()
    {
        if (_mouseBar is { IsTracking: false })
        {
            _mouseBar.OnMouseLeave();
            _mouseBar = null;
        }
    }

    internal void CancelScrollBar()
    {
        if (_mouseBar is { IsTracking: true } bar)
        {
            bar.Cancel();
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Painting
    // ------------------------------------------------------------------------------------------------------------

    private void Invalidate(Rectangle? rect) => Invalidated?.Invoke(rect);

    internal void InvalidateItem(int index)
    {
        if (index < -1 || index >= _items.Count)
        {
            return;
        }

        Rectangle rect = GetItemRectangle(index);
        if (rect.IntersectsWith(ClientRectangle))
        {
            Invalidate(rect);
        }
    }

    /// <summary>The state an item is drawn with (ODS_SELECTED, ODS_FOCUS, ODS_DISABLED).</summary>
    internal DrawItemState GetItemState(int index)
    {
        DrawItemState state = DrawItemState.None;
        if (GetSelected(index))
        {
            state |= DrawItemState.Selected;
        }

        if (Focused && (_items.Count == 0 ? index == -1 : index == _caret))
        {
            state |= DrawItemState.Focus;
        }

        if (!Enabled)
        {
            state |= DrawItemState.Disabled;
        }

        return state;
    }

    /// <summary>
    ///  Paints the visible items (client coordinates) with <paramref name="drawItem"/> (WM_DRAWITEM) and fills the
    ///  rest of the client area with <paramref name="background"/>. An empty focused list draws item -1 (the focus
    ///  rectangle of the first line), like the native control.
    /// </summary>
    internal void Paint(Graphics g, Rectangle clip, Color background, Action<Graphics, int, Rectangle, DrawItemState> drawItem)
    {
        Rectangle client = ClientRectangle;
        clip.Intersect(client);
        if (clip.IsEmpty)
        {
            return;
        }

        g.FillRectangle(NTThemeBrushes.Brush(background), clip);
        if (_items.Count == 0)
        {
            if (Focused)
            {
                drawItem(g, -1, GetItemRectangle(-1), GetItemState(-1));
            }

            return;
        }

        int last = LastVisibleIndex();
        for (int i = _top; i <= last; i++)
        {
            Rectangle rect = GetItemRectangle(i);
            if (!rect.IntersectsWith(clip))
            {
                continue;
            }

            drawItem(g, i, rect, GetItemState(i));
        }
    }

    private int LastVisibleIndex()
    {
        if (MultiColumn)
        {
            return Math.Min(_items.Count - 1, _top + ItemsPerColumn * (VisibleColumns + 1) - 1);
        }

        int y = 0;
        int i = _top;
        for (; i < _items.Count; i++)
        {
            y += GetItemHeight(i);
            if (y >= _clientSize.Height)
            {
                break;
            }
        }

        return Math.Min(i, _items.Count - 1);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Keyboard (WM_KEYDOWN, WM_CHAR)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>WM_KEYDOWN. Returns whether the key was used.</summary>
    internal bool HandleKeyDown(Keys keyData)
    {
        Keys key = keyData & Keys.KeyCode;
        bool shift = (keyData & Keys.Shift) != 0;
        bool control = (keyData & Keys.Control) != 0;
        if ((keyData & Keys.Alt) != 0)
        {
            return false;
        }

        if (key is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End or Keys.Space
            && VKeyToItem is { } vkey && vkey(key))
        {
            return true;
        }

        int count = _items.Count;
        int caret = _caret;
        int target;
        switch (key)
        {
            case Keys.Up:
                target = caret <= 0 ? 0 : caret - 1;
                break;
            case Keys.Down:
                target = caret < 0 ? 0 : caret + 1;
                break;
            case Keys.Left:
                if (!MultiColumn)
                {
                    OnScroll(vertical: false, ScrollEventType.SmallDecrement, 0);
                    return true;
                }

                target = caret - ItemsPerColumn;
                if (target < 0)
                {
                    target = caret < 0 ? 0 : caret;
                }

                break;
            case Keys.Right:
                if (!MultiColumn)
                {
                    OnScroll(vertical: false, ScrollEventType.SmallIncrement, 0);
                    return true;
                }

                target = caret < 0 ? 0 : caret + ItemsPerColumn;
                if (target >= count)
                {
                    target = count - 1;
                }

                break;
            case Keys.PageUp:
                target = MultiColumn ? caret - ItemsPerColumn * VisibleColumns : (caret == _top ? caret - PageSize + 1 : _top);
                target = Math.Max(0, target);
                break;
            case Keys.PageDown:
            {
                int lastFull = _top + PageSize - 1;
                target = MultiColumn ? caret + ItemsPerColumn * VisibleColumns : (caret == lastFull ? caret + PageSize - 1 : lastFull);
                break;
            }

            case Keys.Home:
                target = 0;
                break;
            case Keys.End:
                target = count - 1;
                break;
            case Keys.Space:
                if (count == 0 || _caret < 0)
                {
                    return SelectionMode is SelectionMode.MultiSimple or SelectionMode.MultiExtended;
                }

                if (SelectionMode == SelectionMode.MultiSimple || (SelectionMode == SelectionMode.MultiExtended && control))
                {
                    SetSelectedCore(_caret, !_items[_caret].Selected);
                    _anchor = _caret;
                    SelChange?.Invoke();
                    return true;
                }

                if (SelectionMode == SelectionMode.MultiExtended)
                {
                    bool changed = SelectRangeExclusive(shift && _anchor >= 0 ? _anchor : _caret, _caret);
                    if (!shift)
                    {
                        _anchor = _caret;
                    }

                    if (changed)
                    {
                        SelChange?.Invoke();
                    }

                    return true;
                }

                return false;
            default:
                return false;
        }

        if (count == 0)
        {
            return true;
        }

        target = Math.Clamp(target, 0, count - 1);
        MoveCaret(target, shift, control, notify: true);
        return true;
    }

    /// <summary>Moves the caret like the keyboard does, updating the selection according to the selection mode.</summary>
    private void MoveCaret(int index, bool shift, bool control, bool notify)
    {
        bool changed = false;
        switch (SelectionMode)
        {
            case SelectionMode.One:
                changed = !GetSelected(index) || SelectedCount != 1;
                SetCurrentSelection(index);
                break;
            case SelectionMode.MultiExtended:
                if (shift)
                {
                    if (_anchor < 0)
                    {
                        _anchor = Math.Max(0, _caret);
                    }

                    changed = control ? SelectRange(_anchor, index) : SelectRangeExclusive(_anchor, index);
                }
                else if (!control)
                {
                    _anchor = index;
                    changed = SelectRangeExclusive(index, index);
                }

                break;
        }

        CaretIndex = index;
        EnsureVisible(index);
        if (changed && notify)
        {
            SelChange?.Invoke();
        }
    }

    /// <summary>Selects the items between two indices (inclusive) and deselects the others.</summary>
    private bool SelectRangeExclusive(int from, int to)
    {
        int first = Math.Min(from, to);
        int last = Math.Max(from, to);
        bool changed = false;
        for (int i = 0; i < _items.Count; i++)
        {
            changed |= SetSelectedCore(i, i >= first && i <= last);
        }

        return changed;
    }

    private bool SelectRange(int from, int to)
    {
        int first = Math.Max(0, Math.Min(from, to));
        int last = Math.Min(_items.Count - 1, Math.Max(from, to));
        bool changed = false;
        for (int i = first; i <= last; i++)
        {
            changed |= SetSelectedCore(i, true);
        }

        return changed;
    }

    /// <summary>
    ///  WM_CHAR: type-ahead search. Characters typed in quick succession search for an item starting with all of
    ///  them; repeating the same character cycles through the items starting with it.
    /// </summary>
    internal bool HandleChar(char c)
    {
        if (c < ' ' || _items.Count == 0)
        {
            return false;
        }

        long now = Environment.TickCount64;
        if (now - _searchTime > SearchTimeout)
        {
            _search = string.Empty;
        }

        _searchTime = now;
        string search = _search + c;
        bool repeated = search.Length > 1 && search.AsSpan().Trim(c).IsEmpty;
        _search = search;

        int index;
        if (repeated || search.Length == 1)
        {
            index = FindPrefix(c.ToString(), Math.Max(_caret, -1) + 1);
        }
        else
        {
            index = FindPrefix(search, Math.Max(_caret, 0));
        }

        if (index < 0)
        {
            return true;
        }

        if (SelectionMode == SelectionMode.MultiExtended)
        {
            _anchor = index;
        }

        MoveCaret(index, shift: false, control: false, notify: false);
        SelChange?.Invoke();
        return true;
    }

    /// <summary>Forgets the characters typed so far: the next character starts a new search.</summary>
    internal void ResetSearch() => _search = string.Empty;

    /// <summary>The delay after which the type-ahead search starts again (milliseconds).</summary>
    internal static int SearchTimeout => Math.Max(1000, SystemInformation.DoubleClickTime * 4);

    /// <summary>LB_FINDSTRING: the first item (from <paramref name="start"/>, wrapping) starting with the prefix.</summary>
    internal int FindPrefix(string prefix, int start)
    {
        int count = _items.Count;
        if (count == 0)
        {
            return -1;
        }

        start = ((start % count) + count) % count;
        for (int n = 0; n < count; n++)
        {
            int i = (start + n) % count;
            if (_items[i].Text.StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Mouse
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>WM_LBUTTONDOWN / WM_LBUTTONDBLCLK on the client area (client coordinates).</summary>
    internal void MouseDown(Point point, int clicks, Keys modifiers)
    {
        _lastMouse = point;
        if (_items.Count == 0)
        {
            return;
        }

        int index = ItemFromPoint(point, out bool outside);
        if (outside && !ClientRectangle.Contains(point))
        {
            return;
        }

        if (outside && !MultiColumn && point.Y >= 0)
        {
            // Below the last item: nothing is selected.
            _captured = true;
            return;
        }

        bool shift = (modifiers & Keys.Shift) != 0;
        bool control = (modifiers & Keys.Control) != 0;
        switch (SelectionMode)
        {
            case SelectionMode.MultiSimple:
                SetSelectedCore(index, !_items[index].Selected);
                _anchor = index;
                CaretIndex = index;
                break;
            case SelectionMode.MultiExtended:
                if (control && !shift)
                {
                    SetSelectedCore(index, !_items[index].Selected);
                    _anchor = index;
                    CaretIndex = index;
                }
                else
                {
                    MoveCaret(index, shift, control, notify: false);
                }

                break;
            case SelectionMode.One:
                MoveCaret(index, shift: false, control: false, notify: false);
                break;
            default:
                CaretIndex = index;
                break;
        }

        _captured = true;
        if (clicks >= 2)
        {
            DblClk?.Invoke();
        }
    }

    /// <summary>WM_MOUSEMOVE (client coordinates): drag selection, or hot tracking in a combo box dropdown.</summary>
    internal void MouseMove(Point point, bool buttonDown)
    {
        _lastMouse = point;
        if (_items.Count == 0 || !(_captured && buttonDown) && !HotTracking)
        {
            return;
        }

        if (SelectionMode == SelectionMode.MultiSimple)
        {
            return;
        }

        Rectangle client = ClientRectangle;
        if (!client.Contains(point))
        {
            if (HotTracking && !(_captured && buttonDown))
            {
                return;
            }

            StartDragTimer();
            return;
        }

        int index = ItemFromPoint(point, out bool outside);
        if (outside && !MultiColumn)
        {
            return;
        }

        if (index != _caret || (SelectionMode == SelectionMode.One && !GetSelected(index)))
        {
            MoveCaret(index, shift: SelectionMode == SelectionMode.MultiExtended, control: false, notify: false);
        }
    }

    private void StartDragTimer()
    {
        _dragTimer ??= new NTTimer(OnDragTimer) { Interval = 50 };
        if (!_dragTimer.Enabled)
        {
            _dragTimer.Start();
        }
    }

    private void OnDragTimer()
    {
        if (!_captured || _items.Count == 0 || ClientRectangle.Contains(_lastMouse))
        {
            _dragTimer?.Stop();
            return;
        }

        int index;
        if (MultiColumn)
        {
            index = _lastMouse.X < 0 ? _caret - ItemsPerColumn : _lastMouse.X >= _clientSize.Width ? _caret + ItemsPerColumn : _caret;
        }
        else
        {
            index = _lastMouse.Y < 0 ? _caret - 1 : _lastMouse.Y >= _clientSize.Height ? _caret + 1 : _caret;
        }

        index = Math.Clamp(index, 0, _items.Count - 1);
        if (index != _caret)
        {
            MoveCaret(index, shift: SelectionMode == SelectionMode.MultiExtended, control: false, notify: false);
        }
    }

    /// <summary>WM_LBUTTONUP: ends a drag; LBN_SELCHANGE is sent like the native control does.</summary>
    internal void MouseUp()
    {
        _dragTimer?.Stop();
        if (_captured)
        {
            _captured = false;
            if (_items.Count > 0)
            {
                SelChange?.Invoke();
            }
        }
    }

    /// <summary>The capture was lost: ends a drag without notification.</summary>
    internal void CancelMouse()
    {
        _dragTimer?.Stop();
        _captured = false;
    }

    internal bool IsCaptured => _captured;

    /// <summary>WM_MOUSEWHEEL: scrolls by <see cref="SystemInformation.MouseWheelScrollLines"/> items per notch.</summary>
    internal bool MouseWheel(int delta)
    {
        if (_items.Count == 0 || delta == 0)
        {
            return false;
        }

        int lines = SystemInformation.MouseWheelScrollLines;
        if (MultiColumn)
        {
            SetTopIndex(_top - Math.Sign(delta) * ItemsPerColumn);
            return true;
        }

        int amount = lines < 0 ? PageSize : Math.Max(1, lines * Math.Abs(delta) / 120);
        SetTopIndex(_top - Math.Sign(delta) * amount);
        return true;
    }

    internal void Dispose()
    {
        _dragTimer?.Stop();
        SetOverlayHost(null);
    }
}
