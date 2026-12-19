// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// Free positioning of the items (LVS_ICON / LVS_SMALLICON without LVS_AUTOARRANGE): every item keeps a position in
// the content. An item gets the first free cell of the arranged grid when it is laid out the first time (as
// comctl32 places a new item in the first free slot), and keeps it when the control is resized; code moves it with
// ListViewItem.Position (LVM_SETITEMPOSITION) and the user by dragging it. Turning AutoArrange on, switching the view,
// showing groups and ArrangeIcons forget the positions (the items are arranged again).
public partial class ListView
{
    // The position of each item (the top-left corner of its cell, in content coordinates) while positioning is free.
    private readonly Dictionary<ListViewItem, Point> _ntPositions = [];
    private View _ntPositionsView;

    // A drag that moves the selected items (no ItemDrag handler took it).
    private Dictionary<ListViewItem, Point>? _ntMoveOrigins;
    private Point _ntMoveStart;

    /// <summary>Whether the items have free positions: icon views without AutoArrange and without groups.</summary>
    internal bool NTFreePositioning
        => !AutoArrange && !VirtualMode && !_ntGrouped && _viewStyle is View.LargeIcon or View.SmallIcon;

    /// <summary>
    ///  Computes the content size of freely positioned items, the items without a position taking the first free cells
    ///  of the grid. The layout calls it for each client size it tries, then with <paramref name="commit"/> to keep the
    ///  new positions.
    /// </summary>
    private void NTLayoutFreePositions(bool commit)
    {
        if (!NTFreePositioning)
        {
            _ntPositions.Clear();
            return;
        }

        if (_ntPositionsView != _viewStyle)
        {
            _ntPositions.Clear();
            _ntPositionsView = _viewStyle;
        }

        List<ListViewItem> items = _listViewItems;
        if (_ntPositions.Count > items.Count)
        {
            // Forget the items that were removed.
            HashSet<ListViewItem> present = [.. items];
            foreach (ListViewItem gone in _ntPositions.Keys.Where(i => !present.Contains(i)).ToArray())
            {
                _ntPositions.Remove(gone);
            }
        }

        // The cells of the arranged grid that a positioned item occupies exactly.
        NTSection section = _ntSections[0];
        int cellW = Math.Max(1, _ntCell.Width);
        int cellH = Math.Max(1, _ntCell.Height);
        HashSet<int> occupied = [];
        if (_ntPositions.Count > 0)
        {
            foreach (Point position in _ntPositions.Values)
            {
                int dy = position.Y - section.ItemsTop;
                if (position.X >= 0 && dy >= 0 && position.X % cellW == 0 && dy % cellH == 0)
                {
                    int col = position.X / cellW;
                    int row = dy / cellH;
                    occupied.Add(_ntColumnMajor ? (col * _ntRowsPerColumn) + row : col < _ntCols ? (row * _ntCols) + col : -1);
                }
            }
        }

        int slot = 0;
        int right = 0;
        int bottom = 0;
        foreach (ListViewItem item in items)
        {
            if (!_ntPositions.TryGetValue(item, out Point position))
            {
                while (occupied.Contains(slot))
                {
                    slot++;
                }

                int row = _ntColumnMajor ? slot % _ntRowsPerColumn : slot / _ntCols;
                int col = _ntColumnMajor ? slot / _ntRowsPerColumn : slot % _ntCols;
                position = new Point(col * cellW, section.ItemsTop + (row * cellH));
                occupied.Add(slot);
                if (commit)
                {
                    _ntPositions[item] = position;
                }
            }

            right = Math.Max(right, position.X + cellW);
            bottom = Math.Max(bottom, position.Y + cellH);
        }

        _ntContent = new Size(right, bottom);
    }

    /// <summary>Whether the layout uses the free positions.</summary>
    private bool NTUsesFreePositions => _ntPositions.Count > 0 && NTFreePositioning;

    /// <summary>The cell of a freely positioned item in client coordinates.</summary>
    private Rectangle NTFreeCellRect(int index)
    {
        Point position = _ntPositions.TryGetValue(_listViewItems[index], out Point p) ? p : Point.Empty;
        return new Rectangle(position.X - _ntScrollX, position.Y - _ntScrollY + NTItemsTop, _ntCell.Width, _ntCell.Height);
    }

    /// <summary>The freely positioned items whose cell intersects a client rectangle, in painting order.</summary>
    private IEnumerable<int> NTFreeVisibleItems(Rectangle clip)
    {
        int count = _listViewItems.Count;
        for (int i = 0; i < count; i++)
        {
            if (NTFreeCellRect(i).IntersectsWith(clip))
            {
                yield return i;
            }
        }
    }

    /// <summary>The freely positioned item at a point (the top-most: the last painted), or -1.</summary>
    private int NTFreeHitTest(Point p, out ListViewHitTestLocations location)
    {
        location = ListViewHitTestLocations.None;
        for (int i = _listViewItems.Count - 1; i >= 0; i--)
        {
            Rectangle cell = NTFreeCellRect(i);
            if (!Rectangle.Inflate(cell, 0, 4 * FontHeight).Contains(p))
            {
                continue;
            }

            NTItemParts parts = NTGetParts(i);
            if (!parts.State.IsEmpty && parts.State.Contains(p))
            {
                location = ListViewHitTestLocations.StateImage;
                return i;
            }

            if (!parts.Icon.IsEmpty && Rectangle.Inflate(parts.Icon, 2, 2).Contains(p))
            {
                location = ListViewHitTestLocations.Image;
                return i;
            }

            if (parts.Label.Contains(p))
            {
                location = ListViewHitTestLocations.Label;
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    ///  An arrow key between freely positioned items: the nearest item whose cell lies in that direction (the distance
    ///  across the direction counts double), or the item itself.
    /// </summary>
    private int NTFreeStep(int from, Keys key)
    {
        Rectangle origin = NTFreeCellRect(from);
        Point center = new(origin.X + (origin.Width / 2), origin.Y + (origin.Height / 2));
        int best = from;
        long bestScore = long.MaxValue;
        for (int i = 0; i < _listViewItems.Count; i++)
        {
            if (i == from)
            {
                continue;
            }

            Rectangle cell = NTFreeCellRect(i);
            int dx = cell.X + (cell.Width / 2) - center.X;
            int dy = cell.Y + (cell.Height / 2) - center.Y;
            (int along, int across) = key switch
            {
                Keys.Left => (-dx, dy),
                Keys.Right => (dx, dy),
                Keys.Up => (-dy, dx),
                _ => (dy, dx),
            };

            if (along <= 0)
            {
                continue;
            }

            long score = (long)along + (2L * Math.Abs(across));
            if (score < bestScore)
            {
                bestScore = score;
                best = i;
            }
        }

        return best;
    }

    /// <summary>LVM_GETITEMPOSITION: the top-left corner of the item bounds, in client coordinates.</summary>
    internal Point GetItemPosition(int index)
    {
        Rectangle bounds = NTGetItemRect(index, ItemBoundsPortion.Entire);
        return bounds.Location;
    }

    /// <summary>
    ///  LVM_SETITEMPOSITION: moves an item (client coordinates) when the items are freely positioned; with AutoArrange
    ///  the items stay arranged, as with LVS_AUTOARRANGE.
    /// </summary>
    internal void SetItemPosition(int index, int x, int y)
    {
        if ((uint)index >= (uint)NTCount)
        {
            return;
        }

        NTEnsureLayout();
        if (!NTFreePositioning)
        {
            return;
        }

        // The position is the one LVM_GETITEMPOSITION returns: the top-left corner of the item bounds in its cell.
        Rectangle cell = NTCellRect(index);
        Rectangle bounds = NTGetItemRect(index, ItemBoundsPortion.Entire);
        int dx = bounds.X - cell.X;
        int dy = bounds.Y - cell.Y;
        _ntPositions[_listViewItems[index]] = new Point(x - dx + _ntScrollX, y - dy + _ntScrollY - NTItemsTop);
        NTInvalidateLayout();
    }

    /// <summary>LVM_ARRANGE: the items are arranged again (free positions are forgotten).</summary>
    private void NTArrange()
    {
        _ntPositions.Clear();
        NTInvalidateLayout();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Moving items with the mouse
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  LVN_BEGINDRAG that no ItemDrag handler took, with the left button and free positions: the selected items follow
    ///  the mouse until the button is released (Escape puts them back).
    /// </summary>
    private bool NTBeginItemMove(Point location)
    {
        if (!NTFreePositioning || _onItemDrag is not null)
        {
            return false;
        }

        Dictionary<ListViewItem, Point> origins = [];
        foreach (int index in NTSelectedIndices)
        {
            if (_ntPositions.TryGetValue(_listViewItems[index], out Point position))
            {
                origins[_listViewItems[index]] = position;
            }
        }

        if (origins.Count == 0)
        {
            return false;
        }

        _ntMoveOrigins = origins;
        _ntMoveStart = _ntPressPoint;
        Capture = true;
        NTUpdateItemMove(location);
        return true;
    }

    private void NTUpdateItemMove(Point location)
    {
        if (_ntMoveOrigins is null)
        {
            return;
        }

        int dx = location.X - _ntMoveStart.X;
        int dy = location.Y - _ntMoveStart.Y;
        foreach ((ListViewItem item, Point origin) in _ntMoveOrigins)
        {
            _ntPositions[item] = new Point(origin.X + dx, origin.Y + dy);
        }

        NTInvalidateLayout();
    }

    /// <summary>Ends a move of items; <paramref name="cancel"/> puts them back.</summary>
    private void NTEndItemMove(bool cancel)
    {
        if (_ntMoveOrigins is not { } origins)
        {
            return;
        }

        _ntMoveOrigins = null;
        if (cancel)
        {
            foreach ((ListViewItem item, Point origin) in origins)
            {
                _ntPositions[item] = origin;
            }
        }

        NTInvalidateLayout();
    }

    /// <summary>Whether items are being moved with the mouse (for tests).</summary>
    internal bool NTIsMovingItemsForTest => _ntMoveOrigins is not null;
}
