// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// The layout of the managed list view: the five views (SysListView32 metrics at 96 DPI), groups, the item rectangles
// (LVM_GETITEMRECT, LVM_GETSUBITEMRECT), hit testing (LVM_HITTEST, LVM_SUBITEMHITTEST), scrolling and the managed
// scroll bars in the non-client area.
//
// The layout is arithmetic: the items of a section (a group, or all the items) sit in a grid of equal cells, so the
// rectangle of an item, the item at a point and the items in a rectangle are computed without walking the items
// (a virtual list view with millions of items lays out in constant time).
public partial class ListView
{
    // Margin on each side of a label text (g_cxLabelMargin).
    private const int LabelMargin = 2;

    // The size of the state image column (check boxes, StateImageList).
    private const int StateImageSize = 16;

    // Large icon spacing (SM_CXICONSPACING, SM_CYICONSPACING) and the default large icon size (SM_CXICON).
    private const int IconSpacing = 75;
    private const int DefaultLargeIcon = 32;

    // Tile view: space around the tiles and between the image and the text.
    private const int TileMargin = 4;

    private const TextFormatFlags NTSingleLine = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

    private sealed class NTSection
    {
        public ListViewGroup? Group;
        public int[]? Items;          // display indices in visual order (null: the range Start..Start+Count-1)
        public int Count;
        public int VisualStart;       // the visual position of the first item
        public int Top;               // content y of the section (the group header)
        public int HeaderHeight;
        public int ItemsTop;          // content y of the first row of items
        public int Rows;
        public int FooterHeight;
        public int Bottom;            // content y below the section
        public bool Collapsed;

        public int ItemAt(int ordinal) => Items is null ? ordinal : Items[ordinal];
    }

    private bool _ntLayoutDirty = true;
    private bool _ntInLayout;
    private bool _ntLayoutPosted;
    private int _ntScrollX;
    private int _ntScrollY;

    // View metrics.
    private int _ntRowHeight = 17;
    private int _ntHeaderHeight;
    private int _ntGroupHeaderHeight;
    private Size _ntCell = new(1, 1);
    private int _ntCols = 1;
    private int _ntRowsPerColumn = 1;
    private bool _ntColumnMajor;
    private bool _ntGrouped;
    private Size _ntImageSize;
    private int _ntStateWidth;
    private Size _ntContent;
    private readonly List<NTSection> _ntSections = [];
    private int[]? _ntVisualPos;      // display index -> visual position (-1: hidden in a collapsed group)
    private int[]? _ntItemSection;    // display index -> section
    private int[]? _ntVisualOrder;    // visual position -> display index
    private int _ntVisualCount;

    // Columns: the columns in display order and their content x / width.
    private ColumnHeader[] _ntColumnOrder = [];
    private int[] _ntColumnLeft = [];
    private int _ntColumnsWidth;

    // Scroll bars.
    private bool _ntVBarShown;
    private bool _ntHBarShown;
    private NTScrollBar? _ntVBar;
    private NTScrollBar? _ntHBar;
    private NTScrollBar? _ntMouseBar;

    // ------------------------------------------------------------------------------------------------------------
    // Layout
    // ------------------------------------------------------------------------------------------------------------

    internal void NTInvalidateLayout(bool invalidate = true)
    {
        _ntLayoutDirty = true;
        if (invalidate && IsHandleCreated)
        {
            Invalidate();
            if (!_ntLayoutPosted && _updateCounter == 0)
            {
                // Update the scroll bars even if the control is not painted.
                _ntLayoutPosted = true;
                NTDispatcher.Post(NTPostedLayout);
            }
        }
    }

    private void NTPostedLayout()
    {
        _ntLayoutPosted = false;
        if (!IsDisposed && IsHandleCreated && _updateCounter == 0)
        {
            NTEnsureLayout();
        }
    }

    /// <summary>The rows of items start below the column header (Details view).</summary>
    private int NTItemsTop => _ntHeaderHeight;

    private bool NTHasStateImages => CheckBoxes || _imageListState is { Images.Count: > 0 };

    internal void NTEnsureLayout()
    {
        ApplyUpdateCachedItems();
        if (!_ntLayoutDirty || _ntInLayout)
        {
            return;
        }

        _ntInLayout = true;
        try
        {
            _ntLayoutDirty = false;
            NTComputeMetrics();
            NTBuildSections();

            // The client area depends on the scroll bars and the layout (column-major views) on the client area.
            bool showV = false;
            bool showH = false;
            Padding border = NTBorderPadding;
            int width = Math.Max(0, Width - border.Horizontal);
            int height = Math.Max(0, Height - border.Vertical);
            int vWidth = SystemInformation.VerticalScrollBarWidth;
            int hHeight = SystemInformation.HorizontalScrollBarHeight;
            for (int pass = 0; pass < 3; pass++)
            {
                int clientWidth = Math.Max(0, width - (showV ? vWidth : 0));
                int clientHeight = Math.Max(0, height - (showH ? hHeight : 0));
                NTArrangeSections(clientWidth, clientHeight);
                if (!Scrollable || !IsHandleCreated)
                {
                    showV = showH = false;
                    break;
                }

                bool needV = _ntContent.Height > clientHeight - NTItemsTop;
                bool needH = _ntContent.Width > clientWidth;
                if (needV == showV && needH == showH)
                {
                    break;
                }

                showV = needV;
                showH = needH;
            }

            if (showV != _ntVBarShown || showH != _ntHBarShown)
            {
                _ntVBarShown = showV;
                _ntHBarShown = showH;
                NTUpdateNonClient();
                NTArrangeSections(ClientSize.Width, ClientSize.Height);
            }

            if (NTFreePositioning)
            {
                NTLayoutFreePositions(commit: true);
            }

            NTClampScroll();
            NTSyncScrollBars();
        }
        finally
        {
            _ntInLayout = false;
        }

        if (_ntEditBox is not null)
        {
            NTPlaceEditBox();
        }
    }

    private void NTComputeMetrics()
    {
        int fontHeight = FontHeight;
        _ntStateWidth = NTHasStateImages ? StateImageSize : 0;
        Size small = _imageListSmall?.ImageSize ?? Size.Empty;
        Size large = _imageListLarge?.ImageSize ?? Size.Empty;

        // The row height of the Details, List and SmallIcon views (comctl32: the label, the small icon, the state image).
        _ntRowHeight = Math.Max(fontHeight + 2, Math.Max(small.Height, _ntStateWidth) + 1);
        if (_viewStyle == View.Details && GridLines)
        {
            _ntRowHeight++;
        }

        _ntImageSize = _viewStyle switch
        {
            View.LargeIcon => _imageListLarge is null ? new Size(DefaultLargeIcon, DefaultLargeIcon) : large,
            View.Tile => large,
            _ => small,
        };

        _ntHeaderHeight = _viewStyle == View.Details && _headerStyle != ColumnHeaderStyle.None ? fontHeight + 9 : 0;
        _ntGroupHeaderHeight = fontHeight + 15;

        // Columns in display order.
        int columnCount = _columnHeaders?.Length ?? 0;
        if (_ntColumnOrder.Length != columnCount)
        {
            _ntColumnOrder = new ColumnHeader[columnCount];
            _ntColumnLeft = new int[columnCount];
        }

        for (int i = 0; i < columnCount; i++)
        {
            _ntColumnOrder[i] = _columnHeaders![i];
        }

        Array.Sort(_ntColumnOrder, (a, b) => a.DisplayIndexInternal.CompareTo(b.DisplayIndexInternal));
        int x = 0;
        foreach (ColumnHeader column in _ntColumnOrder)
        {
            _ntColumnLeft[column.Index] = x;
            x += Math.Max(0, column._width);
        }

        _ntColumnsWidth = x;
    }

    private void NTBuildSections()
    {
        _ntSections.Clear();
        int count = NTCount;
        _ntGrouped = GroupsDisplayed && !VirtualMode;
        if (!_ntGrouped)
        {
            _ntVisualPos = null;
            _ntItemSection = null;
            _ntVisualOrder = null;
            _ntVisualCount = count;
            _ntSections.Add(new NTSection { Count = count });
            return;
        }

        // Bucket the items by group: the default group first (comctl32 inserts it at index 0), then Groups.
        Dictionary<ListViewGroup, List<int>> buckets = [];
        List<ListViewItem> items = _listViewItems;
        for (int i = 0; i < items.Count; i++)
        {
            ListViewGroup group = NTGroupOf(items[i]);
            if (!buckets.TryGetValue(group, out List<int>? list))
            {
                buckets[group] = list = [];
            }

            list.Add(i);
        }

        _ntVisualPos = new int[count];
        _ntItemSection = new int[count];
        List<int> visual = new(count);
        IEnumerable<ListViewGroup> order = Groups.Cast<ListViewGroup>().Prepend(DefaultGroup);
        foreach (ListViewGroup group in order)
        {
            if (!buckets.TryGetValue(group, out List<int>? list) || list.Count == 0)
            {
                // comctl32 does not show empty groups.
                continue;
            }

            buckets.Remove(group);
            bool collapsed = group.CollapsedState == ListViewGroupCollapsedState.Collapsed;
            NTSection section = new()
            {
                Group = group,
                Items = [.. list],
                Count = list.Count,
                VisualStart = visual.Count,
                Collapsed = collapsed,
            };

            int sectionIndex = _ntSections.Count;
            _ntSections.Add(section);
            for (int k = 0; k < list.Count; k++)
            {
                int index = list[k];
                _ntItemSection[index] = sectionIndex;
                _ntVisualPos[index] = collapsed ? -1 : visual.Count + k;
            }

            if (!collapsed)
            {
                visual.AddRange(list);
            }
            else
            {
                section.VisualStart = visual.Count;
            }
        }

        _ntVisualOrder = [.. visual];
        _ntVisualCount = visual.Count;
    }

    /// <summary>Computes the cell size, the grid and the position of the sections for a client size.</summary>
    private void NTArrangeSections(int clientWidth, int clientHeight)
    {
        int fontHeight = FontHeight;
        int itemsHeight = Math.Max(0, clientHeight - NTItemsTop);
        _ntColumnMajor = false;
        switch (_viewStyle)
        {
            case View.Details:
                _ntCell = new Size(Math.Max(1, _ntColumnsWidth), _ntRowHeight);
                _ntCols = 1;
                break;
            case View.List:
                _ntCell = new Size(NTMeasureLabelColumnWidth(listView: true), _ntRowHeight);
                _ntColumnMajor = true;
                break;
            case View.SmallIcon:
                _ntCell = new Size(NTMeasureLabelColumnWidth(listView: false), _ntRowHeight);
                _ntCols = Math.Max(1, clientWidth / _ntCell.Width);
                break;
            case View.LargeIcon:
                {
                    int cellWidth = Math.Max(IconSpacing, _ntImageSize.Width + 16);
                    int cellHeight = Math.Max(IconSpacing, _ntImageSize.Height + (2 * fontHeight) + 14);
                    _ntCell = new Size(cellWidth, cellHeight);
                    _ntCols = Math.Max(1, clientWidth / cellWidth);
                    _ntColumnMajor = _alignStyle == ListViewAlignment.Left && !_ntGrouped;
                    break;
                }

            case View.Tile:
                {
                    Size tile = TileSize;
                    _ntCell = new Size(tile.Width + TileMargin, tile.Height + TileMargin);
                    _ntCols = Math.Max(1, (clientWidth - TileMargin) / _ntCell.Width);
                    break;
                }
        }

        if (_ntColumnMajor)
        {
            _ntRowsPerColumn = Math.Max(1, itemsHeight / _ntCell.Height);
        }

        int y = _viewStyle switch
        {
            View.LargeIcon => 2,
            View.Tile => TileMargin,
            _ => 0,
        };

        int maxColumns = 0;
        foreach (NTSection section in _ntSections)
        {
            section.Top = y;
            if (_ntGrouped)
            {
                section.HeaderHeight = _ntGroupHeaderHeight + (string.IsNullOrEmpty(section.Group!.Subtitle) ? 0 : fontHeight);
                section.FooterHeight = string.IsNullOrEmpty(section.Group.Footer) || section.Collapsed ? 0 : fontHeight + 6;
            }
            else
            {
                section.HeaderHeight = 0;
                section.FooterHeight = 0;
            }

            section.ItemsTop = y + section.HeaderHeight;
            int visibleCount = section.Collapsed ? 0 : section.Count;
            if (_ntColumnMajor)
            {
                section.Rows = Math.Min(visibleCount, _ntRowsPerColumn);
                maxColumns = Math.Max(maxColumns, (visibleCount + _ntRowsPerColumn - 1) / _ntRowsPerColumn);
            }
            else
            {
                section.Rows = (visibleCount + _ntCols - 1) / _ntCols;
                maxColumns = Math.Max(maxColumns, Math.Min(visibleCount, _ntCols));
            }

            section.Bottom = section.ItemsTop + (section.Rows * _ntCell.Height) + section.FooterHeight + (_ntGrouped ? 4 : 0);
            y = section.Bottom;
        }

        int contentWidth = _viewStyle == View.Details
            ? _ntColumnsWidth
            : (maxColumns * _ntCell.Width) + (_viewStyle == View.Tile ? TileMargin : 0);
        _ntContent = new Size(contentWidth, y);
        if (NTFreePositioning)
        {
            NTLayoutFreePositions(commit: false);
        }
        else if (_ntPositions.Count > 0)
        {
            _ntPositions.Clear();
        }
    }

    /// <summary>The width of the cells of the List and SmallIcon views (the widest label).</summary>
    private int NTMeasureLabelColumnWidth(bool listView)
    {
        int count = NTCount;
        int sample = VirtualMode ? Math.Min(count, 100) : count;
        int textWidth = 0;
        for (int i = 0; i < sample; i++)
        {
            textWidth = Math.Max(textWidth, NTTextWidth(NTItem(i)));
        }

        int width = textWidth + (2 * LabelMargin) + NTIconColumnWidth + 4;
        int min = listView ? 40 : 60;
        int max = listView ? 1000 : 250;
        return Math.Clamp(width + (listView ? 8 : 4), min, max);
    }

    /// <summary>The width of the state image and the icon before a label (List, SmallIcon).</summary>
    private int NTIconColumnWidth
        => 2 + (_ntStateWidth > 0 ? _ntStateWidth + 2 : 0) + (_imageListSmall is not null ? _ntImageSize.Width + 2 : 0);

    internal int NTTextWidth(ListViewItem item)
    {
        Font font = item.Font;
        if (item._ntTextWidth < 0 || item._ntTextWidthFont != font)
        {
            item._ntTextWidth = TextRenderer.MeasureText(item.Text, font, new Size(int.MaxValue, int.MaxValue), NTSingleLine).Width;
            item._ntTextWidthFont = font;
        }

        return item._ntTextWidth;
    }

    /// <summary>LVM_GETTILEVIEWINFO: the default tile size (the large image and the lines of text).</summary>
    private Size NTDefaultTileSize
    {
        get
        {
            Size image = _imageListLarge?.ImageSize ?? Size.Empty;
            int lines = 1 + Math.Min(2, Math.Max(0, (_columnHeaders?.Length ?? 0) - 1));
            int height = Math.Max(image.Height + 8, (lines * FontHeight) + 8);
            int width = image.Width + 12 + 160;
            return new Size(width, height);
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Item positions
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Whether an item has a place in the layout (not in a collapsed group).</summary>
    private bool NTIsItemVisibleInLayout(int index)
        => (uint)index < (uint)NTCount && (_ntVisualPos is null || (uint)index >= (uint)_ntVisualPos.Length || _ntVisualPos[index] >= 0);

    /// <summary>The visual position of an item (its place in the keyboard order), -1 when hidden.</summary>
    private int NTVisualPos(int index) => _ntVisualPos is null ? index : (uint)index < (uint)_ntVisualPos.Length ? _ntVisualPos[index] : -1;

    private int NTItemAtVisual(int visual) => _ntVisualOrder is null ? visual : _ntVisualOrder[visual];

    private NTSection NTSectionOf(int index) => _ntItemSection is null ? _ntSections[0] : _ntSections[_ntItemSection[index]];

    /// <summary>The cell of an item in client coordinates (empty when the item is hidden).</summary>
    private Rectangle NTCellRect(int index)
    {
        if (!NTIsItemVisibleInLayout(index) || _ntSections.Count == 0)
        {
            return Rectangle.Empty;
        }

        if (NTUsesFreePositions)
        {
            return NTFreeCellRect(index);
        }

        NTSection section = NTSectionOf(index);
        int ordinal = NTVisualPos(index) - section.VisualStart;
        return NTCellRect(section, ordinal);
    }

    private Rectangle NTCellRect(NTSection section, int ordinal)
    {
        int row;
        int col;
        if (_ntColumnMajor)
        {
            col = ordinal / _ntRowsPerColumn;
            row = ordinal % _ntRowsPerColumn;
        }
        else
        {
            row = ordinal / _ntCols;
            col = ordinal % _ntCols;
        }

        int x = (col * _ntCell.Width) + (_viewStyle == View.Tile ? TileMargin : 0) - _ntScrollX;
        int y = section.ItemsTop + (row * _ntCell.Height) - _ntScrollY + NTItemsTop;
        return new Rectangle(x, y, _ntCell.Width, _ntCell.Height);
    }

    /// <summary>The parts of an item in client coordinates.</summary>
    private struct NTItemParts
    {
        public Rectangle Cell;      // the cell (Details: the row over all the columns)
        public Rectangle State;     // the state image (check box)
        public Rectangle Icon;
        public Rectangle Label;     // the label area (LVIR_LABEL)
        public Rectangle Text;      // where the text is drawn
        public Rectangle Highlight; // the selection
        public Rectangle Bounds;    // LVIR_BOUNDS
        public int Lines;           // LargeIcon: the lines of the label
    }

    private NTItemParts NTGetParts(int index, ListViewItem? item = null)
    {
        NTItemParts p = default;
        Rectangle cell = NTCellRect(index);
        if (cell.IsEmpty)
        {
            return p;
        }

        p.Cell = cell;
        Size image = _ntImageSize;
        bool hasIcon = _viewStyle == View.LargeIcon || (_viewStyle == View.Tile ? _imageListLarge is not null : _imageListSmall is not null);
        switch (_viewStyle)
        {
            case View.Details:
                {
                    Rectangle col0 = NTColumnRect(0, cell);
                    int x = col0.Left + 2;
                    if (_ntStateWidth > 0)
                    {
                        p.State = new Rectangle(x, cell.Top + ((cell.Height - StateImageSize) / 2), StateImageSize, StateImageSize);
                        x += StateImageSize + 4;
                    }

                    item ??= NTItem(index);
                    x += item.IndentCount * Math.Max(1, image.Width);
                    if (hasIcon)
                    {
                        p.Icon = new Rectangle(x, cell.Top + ((cell.Height - image.Height) / 2), image.Width, image.Height);
                        x += image.Width + 2;
                    }

                    int right = Math.Max(x, col0.Right);
                    p.Label = new Rectangle(x, cell.Top, right - x, cell.Height);
                    p.Text = new Rectangle(x + LabelMargin + 2, cell.Top, Math.Max(0, right - x - (2 * LabelMargin) - 2), cell.Height);
                    int textWidth = Math.Min(p.Label.Width, NTTextWidth(item) + (2 * LabelMargin) + 4);
                    Rectangle labelHighlight = new(x, cell.Top, textWidth, cell.Height);
                    p.Highlight = FullRowSelect
                        ? new Rectangle(cell.Left, cell.Top, Math.Max(cell.Width, 1), cell.Height)
                        : NTThemed && hasIcon ? Rectangle.Union(p.Icon, labelHighlight) with { Y = cell.Top, Height = cell.Height } : labelHighlight;
                    p.Bounds = cell;
                    break;
                }

            case View.List:
            case View.SmallIcon:
                {
                    int x = cell.Left + 2;
                    if (_ntStateWidth > 0)
                    {
                        p.State = new Rectangle(x, cell.Top + ((cell.Height - StateImageSize) / 2), StateImageSize, StateImageSize);
                        x += StateImageSize + 2;
                    }

                    if (hasIcon)
                    {
                        p.Icon = new Rectangle(x, cell.Top + ((cell.Height - image.Height) / 2), image.Width, image.Height);
                        x += image.Width + 2;
                    }

                    item ??= NTItem(index);
                    int width = Math.Min(Math.Max(0, cell.Right - 2 - x), NTTextWidth(item) + (2 * LabelMargin) + 2);
                    p.Label = new Rectangle(x, cell.Top, width, cell.Height);
                    p.Text = new Rectangle(x + LabelMargin, cell.Top, Math.Max(0, width - (2 * LabelMargin)), cell.Height);
                    p.Highlight = NTThemed && hasIcon ? Rectangle.Union(p.Icon, p.Label) with { Y = cell.Top, Height = cell.Height } : p.Label;
                    p.Bounds = Rectangle.Union(hasIcon ? p.Icon : p.Label, p.Label) with { Y = cell.Top, Height = cell.Height };
                    break;
                }

            case View.LargeIcon:
                {
                    p.Icon = new Rectangle(cell.Left + ((cell.Width - image.Width) / 2), cell.Top + 2, image.Width, image.Height);
                    if (_ntStateWidth > 0)
                    {
                        p.State = new Rectangle(Math.Max(cell.Left, p.Icon.Left - StateImageSize - 2), p.Icon.Bottom - StateImageSize, StateImageSize, StateImageSize);
                    }

                    item ??= NTItem(index);
                    int maxWidth = cell.Width - 4;
                    bool full = index == _ntFocusedIndex && NTIsSelected(index) && Focused;
                    TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter
                        | (LabelWrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine);
                    Size measured = string.IsNullOrEmpty(item.Text)
                        ? new Size(0, FontHeight)
                        : TextRenderer.MeasureText(item.Text, item.Font, new Size(maxWidth - (2 * LabelMargin), int.MaxValue), flags);
                    int fontHeight = Math.Max(1, FontHeight);
                    int lines = Math.Max(1, (measured.Height + fontHeight - 1) / fontHeight);
                    if (!full)
                    {
                        lines = Math.Min(lines, LabelWrap ? 2 : 1);
                    }

                    int textWidth = Math.Min(maxWidth, measured.Width + (2 * LabelMargin));
                    p.Lines = lines;
                    p.Label = new Rectangle(cell.Left + ((cell.Width - textWidth) / 2), p.Icon.Bottom + 4, textWidth, (lines * fontHeight) + 2);
                    p.Text = Rectangle.Inflate(p.Label, -LabelMargin, -1);
                    p.Highlight = NTThemed ? Rectangle.Union(Rectangle.Inflate(p.Icon, 2, 2), p.Label) : p.Label;
                    p.Bounds = Rectangle.Union(p.Icon, p.Label);
                    break;
                }

            case View.Tile:
                {
                    Rectangle tile = new(cell.Left, cell.Top, cell.Width - TileMargin, cell.Height - TileMargin);
                    int x = tile.Left + 4;
                    if (hasIcon)
                    {
                        p.Icon = new Rectangle(x, tile.Top + ((tile.Height - image.Height) / 2), image.Width, image.Height);
                        x = p.Icon.Right + 6;
                    }

                    item ??= NTItem(index);
                    int lines = NTTileLines(item, tile.Height);
                    int height = lines * FontHeight;
                    p.Lines = lines;
                    p.Label = new Rectangle(x, tile.Top + ((tile.Height - height) / 2), Math.Max(0, tile.Right - 4 - x), height);
                    p.Text = p.Label;
                    p.Highlight = tile;
                    p.Bounds = tile;
                    break;
                }
        }

        return p;
    }

    /// <summary>The number of text lines of a tile: the item text and the sub items of the following columns.</summary>
    private int NTTileLines(ListViewItem item, int tileHeight)
    {
        int columns = _columnHeaders?.Length ?? 0;
        int lines = 1;
        for (int i = 1; i < columns && i < item.SubItems.Count; i++)
        {
            if ((lines + 1) * FontHeight > tileHeight - 4)
            {
                break;
            }

            lines++;
        }

        return lines;
    }

    /// <summary>The rectangle of the header of a column (client coordinates), empty without a header.</summary>
    internal Rectangle NTColumnHeaderRect(int columnIndex)
    {
        NTEnsureLayout();
        return _ntHeaderHeight > 0 ? NTColumnRect(columnIndex, new Rectangle(0, 0, ClientSize.Width, _ntHeaderHeight)) : Rectangle.Empty;
    }

    /// <summary>The first and last items in view (for the accessibility of a large list), (-1, -1) when none.</summary>
    internal (int First, int Last) NTItemsInView()
    {
        if (!IsHandleCreated)
        {
            return (-1, -1);
        }

        int first = -1;
        int last = -1;
        foreach (int index in NTVisibleItems(ClientRectangle))
        {
            first = first < 0 ? index : Math.Min(first, index);
            last = Math.Max(last, index);
        }

        return (first, last);
    }

    /// <summary>The rectangle of a column for a row (client coordinates).</summary>
    private Rectangle NTColumnRect(int columnIndex, Rectangle row)
    {
        if (_columnHeaders is null || (uint)columnIndex >= (uint)_columnHeaders.Length)
        {
            return Rectangle.Empty;
        }

        int left = _ntColumnLeft[columnIndex] - _ntScrollX;
        return new Rectangle(left, row.Top, Math.Max(0, _columnHeaders[columnIndex]._width), row.Height);
    }

    /// <summary>LVM_GETITEMRECT.</summary>
    internal Rectangle NTGetItemRect(int index, ItemBoundsPortion portion)
    {
        NTEnsureLayout();
        NTItemParts p = NTGetParts(index);
        if (p.Cell.IsEmpty)
        {
            return Rectangle.Empty;
        }

        Rectangle iconOrLabel = p.Icon.IsEmpty ? p.Label : p.Icon;
        return portion switch
        {
            ItemBoundsPortion.Icon => _viewStyle == View.Details && p.Icon.IsEmpty ? new Rectangle(p.Label.Left, p.Cell.Top, 0, p.Cell.Height) : iconOrLabel,
            ItemBoundsPortion.Label => p.Label,
            ItemBoundsPortion.ItemOnly => _viewStyle == View.Details
                ? Rectangle.Union(iconOrLabel, p.Label) with { Y = p.Cell.Top, Height = p.Cell.Height }
                : p.Bounds,
            _ => p.Bounds,
        };
    }

    public Rectangle GetItemRect(int index) => GetItemRect(index, 0);

    public Rectangle GetItemRect(int index, ItemBoundsPortion portion)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Items.Count);

        // Valid values are 0x0 to 0x3
        SourceGenerated.EnumValidator.Validate(portion, nameof(portion));

        if (View == View.Details && Columns.Count == 0)
        {
            return Rectangle.Empty;
        }

        // LVM_GETITEMRECT: the message creates the handle.
        if (!IsHandleCreated)
        {
            CreateHandle();
        }

        return IsHandleCreated ? NTGetItemRect(index, portion) : Rectangle.Empty;
    }

    internal Rectangle GetSubItemRect(int itemIndex, int subItemIndex) => GetSubItemRect(itemIndex, subItemIndex, 0);

    internal Rectangle GetSubItemRect(int itemIndex, int subItemIndex, ItemBoundsPortion portion)
    {
        if (!SupportsListViewSubItems)
        {
            return Rectangle.Empty;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(itemIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(itemIndex, Items.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(subItemIndex);

        if (View == View.Tile)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(subItemIndex, Items[itemIndex].SubItems.Count);
        }

        if (View == View.Details)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(subItemIndex, Columns.Count);
        }

        // valid values are 0x0 to 0x3
        SourceGenerated.EnumValidator.Validate(portion, nameof(portion));

        if (Columns.Count == 0 || !IsHandleCreated)
        {
            return Rectangle.Empty;
        }

        NTEnsureLayout();
        NTItemParts p = NTGetParts(itemIndex);
        if (p.Cell.IsEmpty)
        {
            return Rectangle.Empty;
        }

        if (View == View.Tile)
        {
            // The lines of the tile.
            return subItemIndex < p.Lines
                ? new Rectangle(p.Label.Left, p.Label.Top + (subItemIndex * FontHeight), p.Label.Width, FontHeight)
                : Rectangle.Empty;
        }

        if (subItemIndex == 0)
        {
            // LVM_GETSUBITEMRECT returns the whole row for the first column (LVIR_BOUNDS).
            return portion switch
            {
                ItemBoundsPortion.Icon => NTGetItemRect(itemIndex, ItemBoundsPortion.Icon),
                ItemBoundsPortion.Label => p.Label,
                _ => p.Cell,
            };
        }

        return NTColumnRect(subItemIndex, p.Cell);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Visible items
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The items whose cell intersects a client rectangle, in visual order.</summary>
    private IEnumerable<int> NTVisibleItems(Rectangle clip)
    {
        NTEnsureLayout();
        return NTUsesFreePositions ? NTFreeVisibleItems(clip) : NTGridVisibleItems(clip);
    }

    private IEnumerable<int> NTGridVisibleItems(Rectangle clip)
    {
        int cellW = Math.Max(1, _ntCell.Width);
        int cellH = Math.Max(1, _ntCell.Height);
        int xOrigin = (_viewStyle == View.Tile ? TileMargin : 0) - _ntScrollX;
        foreach (NTSection section in _ntSections)
        {
            if (section.Collapsed || section.Count == 0)
            {
                continue;
            }

            int top = section.ItemsTop - _ntScrollY + NTItemsTop;
            int bottom = top + (section.Rows * cellH);
            if (bottom <= clip.Top || top >= clip.Bottom)
            {
                continue;
            }

            int firstRow = Math.Max(0, (clip.Top - top) / cellH);
            int lastRow = Math.Min(section.Rows - 1, (clip.Bottom - 1 - top) / cellH);
            int columns = _ntColumnMajor ? (section.Count + _ntRowsPerColumn - 1) / _ntRowsPerColumn : _ntCols;
            int firstCol = Math.Max(0, (clip.Left - xOrigin) / cellW);
            int lastCol = Math.Min(columns - 1, Math.Max(0, clip.Right - 1 - xOrigin) / cellW);
            if (clip.Right - 1 < xOrigin)
            {
                continue;
            }

            for (int row = firstRow; row <= lastRow; row++)
            {
                for (int col = firstCol; col <= lastCol; col++)
                {
                    int ordinal = _ntColumnMajor ? (col * _ntRowsPerColumn) + row : (row * _ntCols) + col;
                    if (ordinal < section.Count)
                    {
                        yield return section.ItemAt(ordinal);
                    }
                }
            }
        }
    }

    /// <summary>The visible sections (groups) whose header or footer intersects a rectangle.</summary>
    private Rectangle NTGroupHeaderRect(NTSection section)
        => new(0, section.Top - _ntScrollY + NTItemsTop, Math.Max(ClientSize.Width, _ntContent.Width), section.HeaderHeight);

    /// <summary>The collapse button of a group header (collapsible groups).</summary>
    private Rectangle NTGroupButtonRect(NTSection section)
    {
        Rectangle header = NTGroupHeaderRect(section);
        int size = 16;
        return new Rectangle(ClientSize.Width - size - 8, header.Top + 4 + ((_ntGroupHeaderHeight - 8 - size) / 2), size, size);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Hit testing
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The item at a point and the part hit (LVHT_*); -1 when no item is hit.</summary>
    private int NTHitTest(Point p, out int subItem, out ListViewHitTestLocations location, out ListViewGroup? group)
    {
        subItem = -1;
        group = null;
        location = ListViewHitTestLocations.None;
        NTEnsureLayout();
        Size client = ClientSize;
        if (p.Y < 0)
        {
            location = ListViewHitTestLocations.AboveClientArea;
            return -1;
        }

        if (p.Y >= client.Height)
        {
            location = ListViewHitTestLocations.BelowClientArea;
            return -1;
        }

        if (p.X < 0)
        {
            location = ListViewHitTestLocations.LeftOfClientArea;
            return -1;
        }

        if (p.X >= client.Width)
        {
            location = ListViewHitTestLocations.RightOfClientArea;
            return -1;
        }

        if (p.Y < NTItemsTop)
        {
            return -1;
        }

        if (NTUsesFreePositions)
        {
            return NTFreeHitTest(p, out location);
        }

        int cellW = Math.Max(1, _ntCell.Width);
        int cellH = Math.Max(1, _ntCell.Height);
        int xOrigin = (_viewStyle == View.Tile ? TileMargin : 0) - _ntScrollX;
        foreach (NTSection section in _ntSections)
        {
            int sectionTop = section.Top - _ntScrollY + NTItemsTop;
            int sectionBottom = section.Bottom - _ntScrollY + NTItemsTop;
            if (p.Y < sectionTop || p.Y >= sectionBottom)
            {
                continue;
            }

            if (p.Y < sectionTop + section.HeaderHeight)
            {
                group = section.Group;
                return -1;
            }

            int itemsTop = section.ItemsTop - _ntScrollY + NTItemsTop;
            if (section.Collapsed || p.Y >= itemsTop + (section.Rows * cellH) || p.X < xOrigin)
            {
                return -1;
            }

            int row = (p.Y - itemsTop) / cellH;
            int col = (p.X - xOrigin) / cellW;
            int ordinal;
            if (_ntColumnMajor)
            {
                ordinal = (col * _ntRowsPerColumn) + row;
            }
            else
            {
                if (col >= _ntCols)
                {
                    return -1;
                }

                ordinal = (row * _ntCols) + col;
            }

            if (ordinal >= section.Count)
            {
                return -1;
            }

            int index = section.ItemAt(ordinal);
            NTItemParts parts = NTGetParts(index);
            if (_viewStyle == View.Details)
            {
                // The column under the point (LVM_SUBITEMHITTEST).
                subItem = NTColumnAt(p.X);
                if (!parts.State.IsEmpty && parts.State.Contains(p))
                {
                    location = ListViewHitTestLocations.StateImage;
                }
                else if (!parts.Icon.IsEmpty && parts.Icon.Contains(p))
                {
                    location = ListViewHitTestLocations.Image;
                }
                else if (subItem == 0 || (subItem > 0 && FullRowSelect))
                {
                    location = ListViewHitTestLocations.Label;
                }
                else if (subItem > 0)
                {
                    // Sub items are reported (LVM_SUBITEMHITTEST) but are not part of the item (LVM_HITTEST).
                    location = ListViewHitTestLocations.None;
                }
                else
                {
                    return -1;
                }

                return index;
            }

            if (!parts.State.IsEmpty && parts.State.Contains(p))
            {
                location = ListViewHitTestLocations.StateImage;
                return index;
            }

            if (!parts.Icon.IsEmpty && Rectangle.Inflate(parts.Icon, 2, 2).Contains(p))
            {
                location = ListViewHitTestLocations.Image;
                return index;
            }

            if (parts.Label.Contains(p) || (_viewStyle == View.Tile && parts.Highlight.Contains(p)))
            {
                location = ListViewHitTestLocations.Label;
                if (_viewStyle == View.Tile)
                {
                    subItem = Math.Clamp((p.Y - parts.Label.Top) / Math.Max(1, FontHeight), 0, Math.Max(0, parts.Lines - 1));
                }

                return index;
            }

            return -1;
        }

        return -1;
    }

    /// <summary>The item at a point when the point is on the item itself (LVHT_ONITEM), else -1.</summary>
    private int NTHitTestItem(Point p, out ListViewHitTestLocations location)
    {
        int index = NTHitTest(p, out _, out location, out _);
        return index >= 0 && (location & (ListViewHitTestLocations.Image | ListViewHitTestLocations.Label | ListViewHitTestLocations.StateImage)) != 0
            ? index
            : -1;
    }

    /// <summary>The column (index in Columns) at a client x, -1 if none.</summary>
    private int NTColumnAt(int x)
    {
        foreach (ColumnHeader column in _ntColumnOrder)
        {
            int left = _ntColumnLeft[column.Index] - _ntScrollX;
            if (x >= left && x < left + Math.Max(0, column._width))
            {
                return column.Index;
            }
        }

        return -1;
    }

    public ListViewItem? GetItemAt(int x, int y)
    {
        if (!IsHandleCreated)
        {
            return null;
        }

        int index = NTHitTestItem(new Point(x, y), out _);
        return index >= 0 ? Items[index] : null;
    }

    public ListViewHitTestInfo HitTest(Point point) => HitTest(point.X, point.Y);

    public ListViewHitTestInfo HitTest(int x, int y)
    {
        if (!ClientRectangle.Contains(x, y) || !IsHandleCreated)
        {
            return new ListViewHitTestInfo(hitItem: null, hitSubItem: null, hitLocation: ListViewHitTestLocations.None);
        }

        int index = NTHitTest(new Point(x, y), out int subItem, out ListViewHitTestLocations location, out _);
        ListViewItem? item = index >= 0 ? Items[index] : null;
        if (item is null)
        {
            return new ListViewHitTestInfo(null, null, ListViewHitTestLocations.None);
        }

        if (location == ListViewHitTestLocations.None)
        {
            // A sub item of an item without full row select.
            location = ListViewHitTestLocations.None;
        }

        if (SupportsListViewSubItems && subItem >= 0 && subItem < item.SubItems.Count)
        {
            _listViewSubItem = item.SubItems[subItem];
            return new ListViewHitTestInfo(item, _listViewSubItem, location);
        }

        return new ListViewHitTestInfo(item, null, location);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Top item, ensure visible, arrange
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>LVM_GETTOPINDEX: the first visible item (Details and List views; 0 in the icon views).</summary>
    private int NTTopIndex
    {
        get
        {
            if (!IsHandleCreated)
            {
                return 0;
            }

            NTEnsureLayout();
            if (_viewStyle is not (View.Details or View.List))
            {
                return 0;
            }

            if (NTCount == 0)
            {
                return 0;
            }

            Rectangle area = new(0, NTItemsTop, Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height - NTItemsTop));
            if (_viewStyle == View.Details)
            {
                area.Width = int.MaxValue / 2;
                area.X = -_ntScrollX - 1;
            }

            foreach (int index in NTVisibleItems(area))
            {
                Rectangle cell = NTCellRect(index);
                if (_viewStyle == View.Details ? cell.Bottom > NTItemsTop : cell.Right > 0)
                {
                    return index;
                }
            }

            return 0;
        }
    }

    /// <summary>TopItem setter: scrolls so that an item is the first visible one.</summary>
    private void NTSetTopIndex(int index)
    {
        if (!IsHandleCreated || index < 0 || index >= NTCount)
        {
            return;
        }

        NTEnsureLayout();
        Rectangle cell = NTCellRect(index);
        if (cell.IsEmpty || !Scrollable)
        {
            return;
        }

        if (_viewStyle == View.List)
        {
            NTScrollTo(_ntScrollX + cell.Left, _ntScrollY);
        }
        else
        {
            NTScrollTo(_ntScrollX, _ntScrollY + (cell.Top - NTItemsTop));
        }
    }

    /// <summary>LVM_ENSUREVISIBLE.</summary>
    internal void NTEnsureVisible(int index, bool partialOk)
    {
        if (!IsHandleCreated || index < 0 || index >= NTCount)
        {
            return;
        }

        NTEnsureLayout();
        if (_ntGrouped && !NTIsItemVisibleInLayout(index))
        {
            // The item is in a collapsed group: show the group.
            NTSection hidden = NTSectionOf(index);
            if (hidden.Group is { } group)
            {
                NTToggleGroup(group);
                NTEnsureLayout();
            }
        }

        Rectangle cell = NTCellRect(index);
        if (cell.IsEmpty)
        {
            return;
        }

        Size client = ClientSize;
        int x = _ntScrollX;
        int y = _ntScrollY;
        int top = NTItemsTop;
        int visibleHeight = client.Height - top;
        bool vertical = !_ntColumnMajor || NTUsesFreePositions;
        if (vertical)
        {
            if (partialOk && cell.Bottom > top && cell.Top < client.Height)
            {
                return;
            }

            if (cell.Top < top)
            {
                y += cell.Top - top;

                // The group header of the first item of a group is shown too.
                if (_ntGrouped && NTSectionOf(index) is { } section && NTVisualPos(index) - section.VisualStart < Math.Max(1, _ntCols))
                {
                    y -= section.HeaderHeight;
                }
            }
            else if (cell.Bottom > client.Height)
            {
                y += Math.Min(cell.Bottom - client.Height, cell.Top - top);
                if (_viewStyle == View.Details && !_ntGrouped)
                {
                    // Whole rows: round up so that the item is entirely visible.
                    int row = Math.Max(1, _ntRowHeight);
                    y = (y + row - 1) / row * row;
                }
            }

            if (_viewStyle != View.Details)
            {
                if (cell.Left < 0)
                {
                    x += cell.Left;
                }
                else if (cell.Right > client.Width)
                {
                    x += Math.Min(cell.Right - client.Width, cell.Left);
                }
            }
        }
        else
        {
            if (partialOk && cell.Right > 0 && cell.Left < client.Width)
            {
                return;
            }

            if (cell.Left < 0)
            {
                x += cell.Left;
            }
            else if (cell.Right > client.Width)
            {
                x += Math.Min(cell.Right - client.Width, cell.Left);
            }
        }

        _ = visibleHeight;
        NTScrollTo(x, y);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Scrolling
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The vertical scroll unit: a row in the Details view without groups (comctl32 scrolls by items).</summary>
    private int NTVerticalLine => _viewStyle switch
    {
        View.Details => _ntRowHeight,
        View.SmallIcon => _ntRowHeight,
        _ => Math.Max(1, FontHeight),
    };

    private int NTMaxScrollX => Math.Max(0, _ntContent.Width - ClientSize.Width);

    private int NTMaxScrollY => Math.Max(0, _ntContent.Height - Math.Max(0, ClientSize.Height - NTItemsTop));

    private void NTClampScroll()
    {
        _ntScrollX = Math.Clamp(_ntScrollX, 0, NTMaxScrollX);
        _ntScrollY = Math.Clamp(_ntScrollY, 0, NTMaxScrollY);
    }

    internal void NTScrollTo(int x, int y)
    {
        NTEnsureLayout();
        if (!Scrollable)
        {
            x = 0;
            y = 0;
        }

        x = Math.Clamp(x, 0, NTMaxScrollX);
        y = Math.Clamp(y, 0, NTMaxScrollY);
        if (_viewStyle == View.Details && !_ntGrouped && y != NTMaxScrollY)
        {
            // Whole rows (the last position shows the last row entirely).
            y -= y % Math.Max(1, _ntRowHeight);
        }

        if (_viewStyle == View.List)
        {
            x -= x % Math.Max(1, _ntCell.Width);
        }

        if (x == _ntScrollX && y == _ntScrollY)
        {
            return;
        }

        if (_ntEditBox is not null)
        {
            NTEndEdit(cancel: false);
        }

        NTHideItemToolTip();
        _ntScrollX = x;
        _ntScrollY = y;
        Invalidate();
        NTSyncScrollBars();
    }

    private Padding NTBorderPadding => NTBorders.GetPadding(_borderStyle);

    /// <summary>The horizontal scroll position (for tests).</summary>
    internal int NTScrollXForTest => _ntScrollX;

    /// <summary>The height of the column header (for tests).</summary>
    internal int NTHeaderHeightForTest => _ntHeaderHeight;

    /// <summary>Whether the vertical scroll bar is shown (for tests).</summary>
    internal bool NTVScrollBarShownForTest => _ntVBarShown;

    internal override Padding NTNonClientPadding
    {
        get
        {
            Padding padding = NTBorderPadding;
            if (_ntVBarShown)
            {
                padding = NTAddVerticalScrollBar(padding, SystemInformation.VerticalScrollBarWidth);
            }

            if (_ntHBarShown)
            {
                padding.Bottom += SystemInformation.HorizontalScrollBarHeight;
            }

            return padding;
        }
    }

    private void NTSyncScrollBars()
    {
        Size client = ClientSize;
        if (_ntVBarShown)
        {
            NTScrollBar bar = NTVBar;
            bar.Minimum = 0;
            bar.Maximum = Math.Max(0, _ntContent.Height - 1);
            bar.PageSize = Math.Max(1, client.Height - NTItemsTop);
            bar.Enabled = Enabled;
            if (!bar.IsTracking)
            {
                bar.Value = _ntScrollY;
            }
        }

        if (_ntHBarShown)
        {
            NTScrollBar bar = NTHBar;
            bar.Minimum = 0;
            bar.Maximum = Math.Max(0, _ntContent.Width - 1);
            bar.PageSize = Math.Max(1, client.Width);
            bar.Enabled = Enabled;
            if (!bar.IsTracking)
            {
                bar.Value = _ntScrollX;
            }
        }

        if (_ntVBarShown || _ntHBarShown)
        {
            NTInvalidateNonClient();
        }
    }

    internal override NTScrollBar? NTAccessibleScrollBar(bool vertical) => vertical ? _ntVBar : _ntHBar;

    internal override IEnumerable<(NTScrollBar Bar, Point Origin)> NTDragBars
    {
        get
        {
            Point origin = NTWindowOriginOnSurface;
            if ((_ntVBarShown ? _ntVBar : null) is { } vertical)
            {
                yield return (vertical, origin);
            }

            if ((_ntHBarShown ? _ntHBar : null) is { } horizontal)
            {
                yield return (horizontal, origin);
            }
        }
    }

    private NTScrollBar NTVBar => _ntVBar ??= NTCreateBar(vertical: true);

    private NTScrollBar NTHBar => _ntHBar ??= NTCreateBar(vertical: false);

    private NTScrollBar NTCreateBar(bool vertical)
    {
        NTScrollBar bar = new(vertical, _ => NTInvalidateNonClient());
        bar.AttachOverlay(this, vertical ? () => _ntVBarShown : () => _ntHBarShown);
        bar.Scroll += (type, position) => NTOnScroll(vertical, type, position);
        return bar;
    }

    private void NTLayoutScrollBars()
    {
        Padding border = NTBorderPadding;
        Rectangle inner = new(border.Left, border.Top, Width - border.Horizontal, Height - border.Vertical);
        int vWidth = SystemInformation.VerticalScrollBarWidth;
        int hHeight = SystemInformation.HorizontalScrollBarHeight;
        if (_ntVBarShown)
        {
            NTVBar.Bounds = NTVerticalScrollBarBounds(inner, vWidth, Math.Max(0, inner.Height - (_ntHBarShown ? hHeight : 0)));
        }

        if (_ntHBarShown)
        {
            NTHBar.Bounds = new Rectangle(inner.Left + (_ntVBarShown && NTLeftScrollBar ? vWidth : 0), inner.Bottom - hHeight, Math.Max(0, inner.Width - (_ntVBarShown ? vWidth : 0)), hHeight);
        }
    }

    /// <summary>WM_VSCROLL / WM_HSCROLL.</summary>
    private void NTOnScroll(bool vertical, ScrollEventType type, int position)
    {
        Size client = ClientSize;
        if (vertical)
        {
            int page = Math.Max(1, client.Height - NTItemsTop);
            int line = NTVerticalLine;
            int y = _ntScrollY;
            int target = type switch
            {
                ScrollEventType.SmallDecrement => y - line,
                ScrollEventType.SmallIncrement => y + line,
                ScrollEventType.LargeDecrement => y - page,
                ScrollEventType.LargeIncrement => y + page,
                ScrollEventType.ThumbTrack or ScrollEventType.ThumbPosition => position,
                ScrollEventType.First => 0,
                ScrollEventType.Last => int.MaxValue,
                _ => y,
            };

            NTScrollTo(_ntScrollX, target);
        }
        else
        {
            int page = Math.Max(1, client.Width);
            int line = _viewStyle == View.List ? Math.Max(1, _ntCell.Width) : Math.Max(1, FontHeight);
            int x = _ntScrollX;
            int target = type switch
            {
                ScrollEventType.SmallDecrement => x - line,
                ScrollEventType.SmallIncrement => x + line,
                ScrollEventType.LargeDecrement => x - page,
                ScrollEventType.LargeIncrement => x + page,
                ScrollEventType.ThumbTrack or ScrollEventType.ThumbPosition => position,
                ScrollEventType.First => 0,
                ScrollEventType.Last => int.MaxValue,
                _ => x,
            };

            NTScrollTo(target, _ntScrollY);
        }
    }

    private NTScrollBar? NTBarAt(Point windowLocation)
    {
        NTLayoutScrollBars();
        if (_ntVBarShown && NTVBar.Bounds.Contains(windowLocation))
        {
            return NTVBar;
        }

        if (_ntHBarShown && NTHBar.Bounds.Contains(windowLocation))
        {
            return NTHBar;
        }

        return null;
    }

    internal override void NTOnNonClientMouseMove(Point windowLocation)
    {
        if (_ntMouseBar is { IsTracking: true } tracking)
        {
            tracking.OnMouseMove(windowLocation);
            return;
        }

        NTScrollBar? bar = NTBarAt(windowLocation);
        if (bar != _ntMouseBar)
        {
            _ntMouseBar?.OnMouseLeave();
            _ntMouseBar = bar;
        }

        bar?.OnMouseMove(windowLocation);
    }

    internal override void NTOnNonClientMouseDown(Point windowLocation, MouseButtons button, int clicks)
    {
        NTScrollBar? bar = NTBarAt(windowLocation);
        if (bar is null)
        {
            base.NTOnNonClientMouseDown(windowLocation, button, clicks);
            return;
        }

        if (_ntEditBox is not null)
        {
            NTEndEdit(cancel: false);
        }

        if (CanFocus && !Focused)
        {
            Focus();
        }

        _ntMouseBar = bar;
        Capture = true;
        bar.OnMouseDown(windowLocation, button);
    }

    internal override void NTOnNonClientMouseUp(Point windowLocation, MouseButtons button)
    {
        _ntMouseBar?.OnMouseUp(windowLocation, button);
        Capture = false;
    }

    internal override bool NTHandlesMouseWheel => true;

    internal override bool? NTCanScrollFurther(bool vertical, bool forward)
    {
        NTEnsureLayout();
        if (!Scrollable)
        {
            return false;
        }

        if (vertical && _ntColumnMajor && !_ntVBarShown)
        {
            // The list view (and icons aligned to the left): the wheel scrolls the columns.
            return null;
        }

        return vertical
            ? (forward ? _ntScrollY < NTMaxScrollY : _ntScrollY > 0)
            : (forward ? _ntScrollX < NTMaxScrollX : _ntScrollX > 0);
    }

    internal override int NTTouchLineHeight(bool vertical)
        => vertical && NTScrollsByRows ? NTVerticalLine : 0;

    /// <summary>Details without groups scrolls by whole rows (<see cref="NTScrollTo"/>); the other views by pixels.</summary>
    private bool NTScrollsByRows => _viewStyle == View.Details && !_ntGrouped;

    private int NTWheelLine => _viewStyle is View.LargeIcon or View.Tile ? Math.Max(NTVerticalLine, _ntCell.Height / 2) : NTVerticalLine;

    internal override NTScrollArea? NTScrollArea
    {
        get
        {
            NTEnsureLayout();
            Point max = new(NTMaxScrollX, NTMaxScrollY);
            if (!Scrollable || max == Point.Empty || _ntEditBox is not null || (_ntColumnMajor && !_ntVBarShown))
            {
                // The list view (and icons aligned to the left): the wheel scrolls the columns.
                return null;
            }

            Rectangle client = ClientRectangle;
            int top = NTItemsTop;
            int lines = SystemInformation.MouseWheelScrollLines;
            int page = Math.Max(1, client.Height - top);
            NTScrollArea area = new(client, new Point(_ntScrollX, _ntScrollY), max, 0)
            {
                Wheel = lines < 0 ? page : Math.Max(1, lines) * NTWheelLine,
                WheelX = FontHeight,
                Parts = top == 0 ? [] :
                [
                    (new Rectangle(0, 0, client.Width, top), true, false),
                    (new Rectangle(0, top, client.Width, page), true, true),
                ],
            };
            // The keys of a report without groups: a row an item.
            int rowHeight = Math.Max(1, _ntRowHeight);
            if (Focused && View == View.Details && !(ShowGroups && Groups.Count > 0) && _ntFocusedIndex >= 0)
            {
                // The first row entirely in view.
                int firstRow = (_ntScrollY + rowHeight - 1) / rowHeight;
                int unit = NTScrollsByRows ? 1 : rowHeight;
                area = area with { Keys = NTScrollKeys.Of(_ntFocusedIndex, firstRow, Math.Max(1, page / rowHeight), unit, NTScrollEnds.Alone) };
            }

            if (!NTScrollsByRows)
            {
                return area;
            }

            // The last position shows the last row entirely: the step to it may be shorter than a row.
            int height = Math.Max(1, _ntRowHeight);
            int RowOf(int y) => (y + height - 1) / height;
            int left = RowOf(max.Y) - RowOf(_ntScrollY);
            return area with
            {
                Line = height,
                Position = new Point(_ntScrollX, RowOf(_ntScrollY)),
                Max = new Point(max.X, RowOf(max.Y)),
                Wheel = lines < 0 ? Math.Max(1, page / height) : Math.Max(1, lines),
                Before = _ntScrollY % height == 0 ? [] : [_ntScrollY % height],
                After = max.Y % height == 0 || left is 0 or > NTScrollArea.KnownRows ? []
                    : [.. Enumerable.Range(1, left).Select(n => Math.Min(_ntScrollY + (n * height), max.Y) - _ntScrollY)],
            };
        }
    }

    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        bool handled = base.NTOnMouseWheel(location, deltaX, deltaY);
        NTEnsureLayout();
        if (!Scrollable)
        {
            return handled;
        }

        if (deltaY != 0)
        {
            int lines = SystemInformation.MouseWheelScrollLines;
            if (_ntColumnMajor && !_ntVBarShown)
            {
                // List view (and icons aligned to the left): the wheel scrolls the columns.
                int columns = Math.Max(1, Math.Abs(deltaY) / 120);
                NTScrollTo(_ntScrollX - (Math.Sign(deltaY) * columns * _ntCell.Width), _ntScrollY);
                return true;
            }

            int page = Math.Max(1, ClientSize.Height - NTItemsTop);
            int line = NTWheelLine;
            int delta = NTTopLevelWindow.IsTouchMovement && !NTScrollsByRows ? -deltaY   // a finger: its own pixels
                : lines < 0 ? -page * Math.Sign(deltaY) : -deltaY * lines * line / 120;
            if (delta == 0)
            {
                delta = -Math.Sign(deltaY) * line;
            }

            NTScrollTo(_ntScrollX, _ntScrollY + delta);
            return true;
        }

        if (deltaX != 0)
        {
            NTScrollTo(_ntScrollX + (NTTopLevelWindow.IsTouchMovement ? deltaX : deltaX * FontHeight / 120), _ntScrollY);
            return true;
        }

        return handled;
    }
}
