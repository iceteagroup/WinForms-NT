// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// Minimal MSAA-style accessible objects of the DataGridView (the public nested types of Windows Forms). The UI
// Automation providers (fragments, patterns, runtime ids, structure/notification events) are not ported.
// NT-TODO(Accessibility): navigation, selection and the per-cell-type behaviors of the upstream objects.

public partial class DataGridView
{
    protected override AccessibleObject CreateAccessibilityInstance() => new DataGridViewAccessibleObject(this);

    protected override AccessibleObject? GetAccessibilityObjectById(int objectId)
    {
        // Decrement the objectId because in our implementation of AccessibilityClient notifications objectId's are 1 - based.
        // 0 == NativeMethods.CHILDID_SELF corresponds to the AccessibleObject itself
        return AccessibilityObject.GetChild(objectId - 1);
    }

    /// <summary>The accessible object of a <see cref="DataGridView"/>: its children are the top row and the rows.</summary>
    protected class DataGridViewAccessibleObject : ControlAccessibleObject
    {
        private readonly DataGridView _owner;
        private DataGridViewTopRowAccessibleObject? _topRow;
        private NTFilterRowAccessibleObject? _filterRow;

        public DataGridViewAccessibleObject(DataGridView owner) : base(owner) => _owner = owner;

        public override AccessibleRole Role => Owner?.AccessibleRole is { } role && role != AccessibleRole.Default ? role : AccessibleRole.Table;

        public override string? Name => Owner?.AccessibleName ?? "DataGridView";

        public override int GetChildCount()
        {
            int count = _owner.Rows.GetRowCount(DataGridViewElementStates.Visible);
            return (_owner.ColumnHeadersVisible ? count + 1 : count) + (_owner.NTFilterRowHeight > 0 ? 1 : 0);
        }

        public override AccessibleObject? GetChild(int index)
        {
            if (index < 0)
            {
                return null;
            }

            if (_owner.ColumnHeadersVisible)
            {
                if (index == 0)
                {
                    return _topRow ??= new DataGridViewTopRowAccessibleObject(_owner);
                }

                index--;
            }

            int rows = _owner.Rows.GetRowCount(DataGridViewElementStates.Visible);
            if (index >= rows)
            {
                return index == rows && _owner.NTFilterRowHeight > 0 ? _filterRow ??= new NTFilterRowAccessibleObject(_owner) : null;
            }

            int rowIndex = _owner.NTRowIndexOfVisible(index);
            return rowIndex < 0 ? null : _owner.Rows[rowIndex].AccessibilityObject;
        }

        public override AccessibleObject? GetFocused()
            => _owner.NTFilterBox is { Focused: true } box ? box.AccessibilityObject
                : _owner.Focused && _owner.CurrentCell is { } cell ? cell.AccessibilityObject : null;

        private NTSelectedCellsAccessibleObject? _selectedCells;

        /// <summary>An accessible object whose children are the selected cells.</summary>
        public override AccessibleObject GetSelected()
            => _selectedCells ??= new NTSelectedCellsAccessibleObject(this, () => _owner.SelectedCells.Cast<DataGridViewCell>());

        public override AccessibleObject? HitTest(int x, int y)
        {
            Point client = _owner.PointToClient(new Point(x, y));
            HitTestInfo hti = _owner.HitTest(client.X, client.Y);
            return hti.Type switch
            {
                DataGridViewHitTestType.Cell => _owner.Rows[hti.RowIndex].Cells[hti.ColumnIndex].AccessibilityObject,
                DataGridViewHitTestType.ColumnHeader => _owner.Columns[hti.ColumnIndex].HeaderCell.AccessibilityObject,
                DataGridViewHitTestType.RowHeader => _owner.Rows[hti.RowIndex].HeaderCell.AccessibilityObject,
                DataGridViewHitTestType.TopLeftHeader => _owner.TopLeftHeaderCell.AccessibilityObject,
                _ => base.HitTest(x, y),
            };
        }

        public override AccessibleObject? Navigate(AccessibleNavigation navigationDirection) => navigationDirection switch
        {
            AccessibleNavigation.FirstChild => GetChild(0),
            AccessibleNavigation.LastChild => GetChild(GetChildCount() - 1),
            _ => null,
        };

        // The grid is a table of its visible rows and columns (UI Automation's Grid and Table patterns).
        internal override (int Rows, int Columns) NTTableSize
            => (_owner.Rows.GetRowCount(DataGridViewElementStates.Visible), _owner.Columns.GetColumnCount(DataGridViewElementStates.Visible));

        // A large grid holds the frozen rows and the rows around the view in the snapshot; the others are realized
        // when an assistive technology asks for them (NTRealizeCell scrolls them into view).
        internal override IEnumerable<int>? NTRealizedChildren
        {
            get
            {
                int count = _owner.Rows.GetRowCount(DataGridViewElementStates.Visible);
                if (count <= PlatformAccessibilityTree.VirtualizationThreshold)
                {
                    return null;
                }

                int offset = _owner.ColumnHeadersVisible ? 1 : 0;
                int frozen = _owner.Rows.GetRowCount(DataGridViewElementStates.Visible | DataGridViewElementStates.Frozen);
                int first = _owner.FirstDisplayedScrollingRowIndex is int top and >= 0 ? _owner.NTVisibleIndexOfRow(top) : frozen;
                int last = first + Math.Max(1, _owner.DisplayedRowCount(includePartialRow: true));
                List<int> children = offset == 1 ? [0] : [];
                for (int i = 0; i < Math.Min(frozen, count); i++)
                {
                    children.Add(i + offset);
                }

                foreach (int i in NTRealizedRange(Math.Max(first, frozen), last, count))
                {
                    if (i >= frozen)
                    {
                        children.Add(i + offset);
                    }
                }

                if (_owner.NTFilterRowHeight > 0)
                {
                    children.Add(count + offset);
                }

                return children;
            }
        }

        internal override bool NTRealizeCell(int row, int column)
        {
            int rowIndex = _owner.NTRowIndexOfVisible(row);
            if (rowIndex < 0)
            {
                return false;
            }

            if (!_owner.Rows[rowIndex].Displayed && !_owner.Rows[rowIndex].Frozen)
            {
                _owner.FirstDisplayedScrollingRowIndex = rowIndex;
            }

            return true;
        }

        // Whole rows are selected in the row modes, whole columns in the column modes; in a multiple selection the
        // cells of a row or a column are selected.
        internal override PlatformTableSelectionModes NTTableSelectionModes
        {
            get
            {
                PlatformTableSelectionModes modes = _owner.MultiSelect
                    ? PlatformTableSelectionModes.Multiple | PlatformTableSelectionModes.Rows | PlatformTableSelectionModes.Columns
                    : PlatformTableSelectionModes.None;
                return modes | _owner.SelectionMode switch
                {
                    DataGridViewSelectionMode.FullRowSelect or DataGridViewSelectionMode.RowHeaderSelect => PlatformTableSelectionModes.Rows,
                    DataGridViewSelectionMode.FullColumnSelect or DataGridViewSelectionMode.ColumnHeaderSelect => PlatformTableSelectionModes.Columns,
                    _ => PlatformTableSelectionModes.None,
                };
            }
        }

        internal override (IReadOnlyList<int> Rows, IReadOnlyList<int> Columns)? NTTableSelection
        {
            get
            {
                int visibleColumns = _owner.Columns.GetColumnCount(DataGridViewElementStates.Visible);
                int visibleRows = _owner.Rows.GetRowCount(DataGridViewElementStates.Visible);
                SortedSet<int> rows = [];
                SortedSet<int> columns = [];
                foreach (DataGridViewRow row in _owner.SelectedRows)
                {
                    if (row.Index >= 0 && row.Visible)
                    {
                        rows.Add(_owner.NTVisibleIndexOfRow(row.Index));
                    }
                }

                foreach (DataGridViewColumn column in _owner.SelectedColumns)
                {
                    if (column.Visible)
                    {
                        columns.Add(_owner.Columns.GetVisibleIndex(column));
                    }
                }

                // A row or a column whose visible cells are all selected (the cell selection mode).
                if (_owner.SelectionMode is DataGridViewSelectionMode.CellSelect && _owner.SelectedCells.Count > 0)
                {
                    Dictionary<int, int> cellsByRow = [];
                    Dictionary<int, int> cellsByColumn = [];
                    foreach (DataGridViewCell cell in _owner.SelectedCells)
                    {
                        if (cell.RowIndex >= 0 && cell.OwningColumn is { Visible: true } && cell.OwningRow is { Visible: true })
                        {
                            cellsByRow[cell.RowIndex] = cellsByRow.GetValueOrDefault(cell.RowIndex) + 1;
                            cellsByColumn[cell.ColumnIndex] = cellsByColumn.GetValueOrDefault(cell.ColumnIndex) + 1;
                        }
                    }

                    foreach ((int rowIndex, int count) in cellsByRow)
                    {
                        if (count == visibleColumns)
                        {
                            rows.Add(_owner.NTVisibleIndexOfRow(rowIndex));
                        }
                    }

                    foreach ((int columnIndex, int count) in cellsByColumn)
                    {
                        if (count == visibleRows)
                        {
                            columns.Add(_owner.Columns.GetVisibleIndex(_owner.Columns[columnIndex]));
                        }
                    }
                }

                return ([.. rows], [.. columns]);
            }
        }

        internal override bool NTSelectTableRow(int row, PlatformSelectionChange change)
        {
            int rowIndex = _owner.NTRowIndexOfVisible(row);
            if (rowIndex < 0 || (NTTableSelectionModes & PlatformTableSelectionModes.Rows) == 0)
            {
                return false;
            }

            bool select = change != PlatformSelectionChange.Remove;
            if (change == PlatformSelectionChange.Replace)
            {
                _owner.ClearSelection();
            }

            if (_owner.SelectionMode is DataGridViewSelectionMode.FullRowSelect or DataGridViewSelectionMode.RowHeaderSelect)
            {
                _owner.Rows[rowIndex].Selected = select;
            }
            else
            {
                foreach (DataGridViewCell cell in _owner.Rows[rowIndex].Cells)
                {
                    if (cell.OwningColumn is { Visible: true })
                    {
                        cell.Selected = select;
                    }
                }
            }

            return true;
        }

        internal override bool NTSelectTableColumn(int column, PlatformSelectionChange change)
        {
            if (column < 0 || column >= _owner.Columns.GetColumnCount(DataGridViewElementStates.Visible)
                || (NTTableSelectionModes & PlatformTableSelectionModes.Columns) == 0)
            {
                return false;
            }

            DataGridViewColumn? target = _owner.Columns.GetFirstColumn(DataGridViewElementStates.Visible);
            for (int i = 0; i < column && target is not null; i++)
            {
                target = _owner.Columns.GetNextColumn(target, DataGridViewElementStates.Visible, DataGridViewElementStates.None);
            }

            if (target is null)
            {
                return false;
            }

            bool select = change != PlatformSelectionChange.Remove;
            if (change == PlatformSelectionChange.Replace)
            {
                _owner.ClearSelection();
            }

            if (_owner.SelectionMode is DataGridViewSelectionMode.FullColumnSelect or DataGridViewSelectionMode.ColumnHeaderSelect)
            {
                target.Selected = select;
            }
            else
            {
                foreach (DataGridViewRow row in _owner.Rows)
                {
                    if (row.Index >= 0 && row.Visible)
                    {
                        row.Cells[target.Index].Selected = select;
                    }
                }
            }

            return true;
        }
    }

    /// <summary>The row of the n-th visible row (fast when every row is visible), or -1.</summary>
    internal int NTRowIndexOfVisible(int visibleIndex)
    {
        int visible = Rows.GetRowCount(DataGridViewElementStates.Visible);
        if (visibleIndex < 0 || visibleIndex >= visible)
        {
            return -1;
        }

        return visible == Rows.Count ? visibleIndex : Rows.DisplayIndexToRowIndex(visibleIndex);
    }

    /// <summary>The visible index of a row (fast when every row is visible), or -1.</summary>
    internal int NTVisibleIndexOfRow(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= Rows.Count)
        {
            return -1;
        }

        if (Rows.GetRowCount(DataGridViewElementStates.Visible) == Rows.Count)
        {
            return rowIndex;
        }

        int visible = 0;
        for (int i = 0; i < rowIndex; i++)
        {
            if ((Rows.GetRowState(i) & DataGridViewElementStates.Visible) != 0)
            {
                visible++;
            }
        }

        return visible;
    }

    /// <summary>The accessible object of the column header row.</summary>
    protected class DataGridViewTopRowAccessibleObject : AccessibleObject
    {
        private DataGridView? _owner;

        public DataGridViewTopRowAccessibleObject()
        {
        }

        public DataGridViewTopRowAccessibleObject(DataGridView owner) => _owner = owner;

        public DataGridView? Owner
        {
            get => _owner;
            set
            {
                if (_owner is not null)
                {
                    throw new InvalidOperationException(SR.DataGridViewTopRowAccessibleObject_OwnerAlreadySet);
                }

                _owner = value;
            }
        }

        private DataGridView OwnerOrThrow => _owner ?? throw new InvalidOperationException(SR.DataGridViewTopRowAccessibleObject_OwnerNotSet);

        public override Rectangle Bounds
        {
            get
            {
                DataGridView owner = OwnerOrThrow;
                if (!owner.ColumnHeadersVisible || !owner.IsHandleCreated)
                {
                    return Rectangle.Empty;
                }

                Rectangle rect = owner._layout.ColumnHeaders;
                if (owner.RowHeadersVisible)
                {
                    rect = Rectangle.Union(rect, owner._layout.TopLeftHeader);
                }

                return owner.RectangleToScreen(rect);
            }
        }

        public override string Name => SR.DataGridView_AccTopRow;

        public override AccessibleObject Parent => OwnerOrThrow.AccessibilityObject;

        public override AccessibleRole Role => AccessibleRole.Row;

        public override string Value => Name;

        public override AccessibleObject? GetChild(int index)
        {
            DataGridView owner = OwnerOrThrow;
            if (index < 0)
            {
                return null;
            }

            if (owner.RowHeadersVisible)
            {
                if (index == 0)
                {
                    return owner.TopLeftHeaderCell.AccessibilityObject;
                }

                index--;
            }

            if (index >= owner.Columns.GetColumnCount(DataGridViewElementStates.Visible))
            {
                return null;
            }

            int columnIndex = owner.Columns.ActualDisplayIndexToColumnIndex(index, DataGridViewElementStates.Visible);
            return owner.Columns[columnIndex].HeaderCell.AccessibilityObject;
        }

        public override int GetChildCount()
        {
            DataGridView owner = OwnerOrThrow;
            int count = owner.Columns.GetColumnCount(DataGridViewElementStates.Visible);
            return owner.RowHeadersVisible ? count + 1 : count;
        }

        public override AccessibleObject? Navigate(AccessibleNavigation navigationDirection) => navigationDirection switch
        {
            AccessibleNavigation.FirstChild => GetChild(0),
            AccessibleNavigation.LastChild => GetChild(GetChildCount() - 1),
            _ => null,
        };
    }
}

public partial class DataGridViewRow
{
    /// <summary>The accessible object of a row: its children are the row header cell and the cells.</summary>
    protected class DataGridViewRowAccessibleObject : AccessibleObject
    {
        private DataGridViewRow? _owner;

        public DataGridViewRowAccessibleObject()
        {
        }

        public DataGridViewRowAccessibleObject(DataGridViewRow owner) => _owner = owner;

        public DataGridViewRow? Owner
        {
            get => _owner;
            set
            {
                if (_owner is not null)
                {
                    throw new InvalidOperationException(SR.DataGridViewRowAccessibleObject_OwnerAlreadySet);
                }

                _owner = value;
            }
        }

        private DataGridViewRow OwnerOrThrow => _owner ?? throw new InvalidOperationException(SR.DataGridViewRowAccessibleObject_OwnerNotSet);

        // A row of a large grid that is not in view is realized by scrolling it into view.
        internal override bool NTScrollIntoView()
        {
            if (_owner is not { Index: >= 0, DataGridView: { } grid } row)
            {
                return false;
            }

            if (!row.Displayed && !row.Frozen && row.Visible)
            {
                grid.FirstDisplayedScrollingRowIndex = row.Index;
            }

            return true;
        }

        public override Rectangle Bounds
        {
            get
            {
                DataGridViewRow owner = OwnerOrThrow;
                if (owner.DataGridView is not { IsHandleCreated: true } grid || owner.Index < 0)
                {
                    return Rectangle.Empty;
                }

                Rectangle rect = grid.GetRowDisplayRectangle(owner.Index, cutOverflow: false);
                return grid.RectangleToScreen(rect);
            }
        }

        public override string Name
        {
            get
            {
                DataGridViewRow owner = OwnerOrThrow;
                int index = owner.DataGridView is null ? owner.Index : owner.DataGridView.NTVisibleIndexOfRow(owner.Index);
                return string.Format(SR.DataGridView_AccRowName, index + 1);
            }
        }

        public override AccessibleObject? Parent => OwnerOrThrow.DataGridView?.AccessibilityObject;

        public override AccessibleRole Role => AccessibleRole.Row;

        public override AccessibleStates State
        {
            get
            {
                DataGridViewRow owner = OwnerOrThrow;
                AccessibleStates state = AccessibleStates.Selectable;
                if (owner.Index >= 0 && owner.Selected)
                {
                    state |= AccessibleStates.Selected;
                }

                return state;
            }
        }

        public override string Value
        {
            get
            {
                DataGridViewRow owner = OwnerOrThrow;
                if (owner.DataGridView is null || owner.Index < 0)
                {
                    return string.Empty;
                }

                System.Text.StringBuilder sb = new();
                foreach (DataGridViewCell cell in owner.Cells)
                {
                    if (cell.OwningColumn?.Visible == true)
                    {
                        if (sb.Length > 0)
                        {
                            sb.Append(';');
                        }

                        sb.Append(cell.AccessibilityObject.Value);
                    }
                }

                return sb.ToString();
            }
        }

        public override AccessibleObject? GetChild(int index)
        {
            DataGridViewRow owner = OwnerOrThrow;
            if (index < 0 || owner.DataGridView is not { } grid)
            {
                return null;
            }

            if (grid.RowHeadersVisible)
            {
                if (index == 0)
                {
                    return owner.HeaderCell.AccessibilityObject;
                }

                index--;
            }

            if (index >= grid.Columns.GetColumnCount(DataGridViewElementStates.Visible))
            {
                return null;
            }

            int columnIndex = grid.Columns.ActualDisplayIndexToColumnIndex(index, DataGridViewElementStates.Visible);
            return owner.Cells[columnIndex].AccessibilityObject;
        }

        public override int GetChildCount()
        {
            DataGridViewRow owner = OwnerOrThrow;
            if (owner.DataGridView is not { } grid)
            {
                return 0;
            }

            int count = grid.Columns.GetColumnCount(DataGridViewElementStates.Visible);
            return grid.RowHeadersVisible ? count + 1 : count;
        }

        public override AccessibleObject? GetFocused()
            => _owner?.DataGridView is { Focused: true, CurrentCell: { } cell } && cell.RowIndex == _owner.Index ? cell.AccessibilityObject : null;

        private NTSelectedCellsAccessibleObject? _selectedCells;

        /// <summary>An accessible object whose children are the selected cells of the row.</summary>
        public override AccessibleObject GetSelected()
            => _selectedCells ??= new NTSelectedCellsAccessibleObject(this, () => _owner is null ? [] : _owner.Cells.Cast<DataGridViewCell>().Where(c => c.Selected));

        public override AccessibleObject? Navigate(AccessibleNavigation navigationDirection) => navigationDirection switch
        {
            AccessibleNavigation.FirstChild => GetChild(0),
            AccessibleNavigation.LastChild => GetChild(GetChildCount() - 1),
            _ => null,
        };

        public override void Select(AccessibleSelection flags)
        {
            DataGridViewRow owner = OwnerOrThrow;
            if (owner.DataGridView is null || owner.Index < 0)
            {
                return;
            }

            if ((flags & AccessibleSelection.TakeFocus) != 0)
            {
                owner.DataGridView.Focus();
            }

            if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) != 0)
            {
                owner.Selected = true;
            }
            else if ((flags & AccessibleSelection.RemoveSelection) != 0)
            {
                owner.Selected = false;
            }
        }
    }
}

public abstract partial class DataGridViewCell
{
    /// <summary>The accessible object of a cell.</summary>
    protected class DataGridViewCellAccessibleObject : AccessibleObject
    {
        private DataGridViewCell? _owner;

        public DataGridViewCellAccessibleObject()
        {
        }

        public DataGridViewCellAccessibleObject(DataGridViewCell? owner) => _owner = owner;

        public DataGridViewCell? Owner
        {
            get => _owner;
            set
            {
                if (_owner is not null)
                {
                    throw new InvalidOperationException(SR.DataGridViewCellAccessibleObject_OwnerAlreadySet);
                }

                _owner = value;
            }
        }

        private protected DataGridViewCell OwnerOrThrow
            => _owner ?? throw new InvalidOperationException(SR.DataGridViewCellAccessibleObject_OwnerNotSet);

        public override Rectangle Bounds
        {
            get
            {
                DataGridViewCell owner = OwnerOrThrow;
                if (owner.DataGridView is not { IsHandleCreated: true } grid)
                {
                    return Rectangle.Empty;
                }

                int column = owner.OwningColumn?.Index ?? -1;
                int row = owner.OwningRow?.Index ?? -1;
                Rectangle rect = grid.GetCellDisplayRectangle(column, row, cutOverflow: false);
                return rect.IsEmpty ? Rectangle.Empty : grid.RectangleToScreen(rect);
            }
        }

        public override string DefaultAction => !OwnerOrThrow.ReadOnly ? SR.DataGridView_AccCellDefaultAction : string.Empty;

        public override string? Name
        {
            get
            {
                DataGridViewCell owner = OwnerOrThrow;
                if (owner.OwningColumn is null || owner.OwningRow is null)
                {
                    return string.Empty;
                }

                int rowIndex = owner.DataGridView is null || owner.OwningRow is null ? -1 : owner.DataGridView.NTVisibleIndexOfRow(owner.OwningRow.Index) + 1;
                return string.Format(SR.DataGridView_AccDataGridViewCellName, owner.OwningColumn.HeaderText, rowIndex).Trim();
            }
        }

        public override AccessibleObject? Parent => OwnerOrThrow.OwningRow?.AccessibilityObject;

        public override AccessibleRole Role => AccessibleRole.Cell;

        public override AccessibleStates State
        {
            get
            {
                DataGridViewCell owner = OwnerOrThrow;
                AccessibleStates state = AccessibleStates.Selectable | AccessibleStates.Focusable;
                if (owner.DataGridView is not null && owner == owner.DataGridView.CurrentCell)
                {
                    state |= AccessibleStates.Focused;
                }

                if (owner.RowIndex >= 0 && owner.Selected)
                {
                    state |= AccessibleStates.Selected;
                }

                if (owner.RowIndex >= 0 && owner.ReadOnly)
                {
                    state |= AccessibleStates.ReadOnly;
                }

                return state;
            }
        }

        public override string? Value
        {
            get
            {
                DataGridViewCell owner = OwnerOrThrow;
                object? formattedValue = owner.RowIndex >= 0 || owner is DataGridViewHeaderCell ? owner.FormattedValue : null;
                return formattedValue switch
                {
                    null => SR.DataGridView_AccNullValue,
                    string s when s.Length == 0 => SR.DataGridView_AccNullValue,
                    string s => s,
                    _ => Convert.ToString(formattedValue, Globalization.CultureInfo.CurrentCulture),
                };
            }
            set
            {
                DataGridViewCell owner = OwnerOrThrow;
                if (owner is DataGridViewHeaderCell || owner.ReadOnly || owner.OwningRow is null || owner.DataGridView is not { } grid)
                {
                    return;
                }

                if (owner.RowIndex < 0)
                {
                    throw new InvalidOperationException(SR.DataGridViewCellAccessibleObject_OwnerNotSet);
                }

                grid.CurrentCell = owner;
                if (grid.BeginEdit(selectAll: false))
                {
                    grid.EditingControl?.Text = value;
                    grid.EndEdit();
                }
                else
                {
                    owner.Value = value;
                }
            }
        }

        public override void DoDefaultAction()
        {
            DataGridViewCell owner = OwnerOrThrow;
            if (owner is DataGridViewHeaderCell || owner.DataGridView is not { } grid || owner.RowIndex < 0)
            {
                return;
            }

            if (grid.IsHandleCreated && !owner.ReadOnly)
            {
                grid.CurrentCell = owner;
                grid.BeginEdit(selectAll: false);
            }
        }

        public override int GetChildCount()
            => _owner is { DataGridView: { EditingControl: not null } grid } && grid.CurrentCell == _owner && grid.IsCurrentCellInEditMode ? 1 : 0;

        public override AccessibleObject? GetChild(int index)
            => index == 0 && GetChildCount() == 1 ? _owner!.DataGridView!.EditingControl!.AccessibilityObject : null;

        public override AccessibleObject? GetFocused() => null;

        public override AccessibleObject? GetSelected() => null;

        public override AccessibleObject? Navigate(AccessibleNavigation navigationDirection) => navigationDirection switch
        {
            AccessibleNavigation.FirstChild or AccessibleNavigation.LastChild => GetChild(0),
            AccessibleNavigation.Up or AccessibleNavigation.Down or AccessibleNavigation.Left or AccessibleNavigation.Right
                or AccessibleNavigation.Next or AccessibleNavigation.Previous => NavigateSibling(navigationDirection),
            _ => null,
        };

        private AccessibleObject? NavigateSibling(AccessibleNavigation direction)
        {
            DataGridViewCell owner = OwnerOrThrow;
            if (owner.DataGridView is not { } grid || owner.OwningColumn is null || owner.OwningRow is null || owner.RowIndex < 0)
            {
                return null;
            }

            int column = owner.ColumnIndex;
            int row = owner.RowIndex;
            switch (direction)
            {
                case AccessibleNavigation.Right or AccessibleNavigation.Next:
                    DataGridViewColumn? next = grid.Columns.GetNextColumn(owner.OwningColumn, DataGridViewElementStates.Visible, DataGridViewElementStates.None);
                    return next is null ? null : grid.Rows[row].Cells[next.Index].AccessibilityObject;
                case AccessibleNavigation.Left or AccessibleNavigation.Previous:
                    DataGridViewColumn? previous = grid.Columns.GetPreviousColumn(owner.OwningColumn, DataGridViewElementStates.Visible, DataGridViewElementStates.None);
                    return previous is null ? null : grid.Rows[row].Cells[previous.Index].AccessibilityObject;
                case AccessibleNavigation.Down:
                    int below = grid.Rows.GetNextRow(row, DataGridViewElementStates.Visible);
                    return below < 0 ? null : grid.Rows[below].Cells[column].AccessibilityObject;
                default:
                    int above = grid.Rows.GetPreviousRow(row, DataGridViewElementStates.Visible);
                    return above < 0 ? null : grid.Rows[above].Cells[column].AccessibilityObject;
            }
        }

        public override void Select(AccessibleSelection flags)
        {
            DataGridViewCell owner = OwnerOrThrow;
            if (owner.DataGridView is not { } grid || owner.RowIndex < 0)
            {
                return;
            }

            if ((flags & AccessibleSelection.TakeFocus) != 0)
            {
                grid.Focus();
            }

            if ((flags & AccessibleSelection.TakeSelection) != 0)
            {
                grid.CurrentCell = owner;
            }

            if ((flags & AccessibleSelection.AddSelection) != 0)
            {
                owner.Selected = true;
            }

            if ((flags & AccessibleSelection.RemoveSelection) != 0)
            {
                owner.Selected = false;
            }
        }

        /// <summary>
        ///  The visible row and column of the cell: (row, column) for a data cell, (-1, column) for a column header,
        ///  (row, -1) for a row header (see PlatformAccessibilityTable).
        /// </summary>
        internal override (int Row, int Column) NTCellPosition
        {
            get
            {
                if (_owner is not { DataGridView: { } grid } owner)
                {
                    return (-1, -1);
                }

                int row = owner.OwningRow is { } owningRow && owner.RowIndex >= 0 ? grid.NTVisibleIndexOfRow(owningRow.Index) : -1;
                int column = owner.OwningColumn is { Visible: true } owningColumn ? grid.Columns.GetVisibleIndex(owningColumn) : -1;
                return owner switch
                {
                    DataGridViewTopLeftHeaderCell => (-1, -1),
                    DataGridViewColumnHeaderCell => (-1, column),
                    DataGridViewRowHeaderCell => (owner.OwningRow is { } headerRow && headerRow.Index >= 0 ? grid.NTVisibleIndexOfRow(headerRow.Index) : -1, -1),
                    _ => row >= 0 && column >= 0 ? (row, column) : (-1, -1),
                };
            }
        }

        internal override PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
        {
            PlatformAccessibleActions actions = base.NTGetActions(role, states, defaultAction);
            if (_owner is not { DataGridView: not null } owner || owner.RowIndex < 0 && owner is not DataGridViewHeaderCell)
            {
                return actions;
            }

            actions |= PlatformAccessibleActions.ScrollIntoView;
            if (owner is not (DataGridViewHeaderCell or DataGridViewCheckBoxCell or DataGridViewButtonCell or DataGridViewImageCell or DataGridViewLinkCell)
                && !owner.ReadOnly)
            {
                actions |= PlatformAccessibleActions.SetValue;
            }

            if (owner is DataGridViewCheckBoxCell && !owner.ReadOnly)
            {
                actions = (actions | PlatformAccessibleActions.Toggle) & ~PlatformAccessibleActions.Invoke;
            }

            return actions;
        }

        internal override bool NTPerform(PlatformAccessibleAction action, string? text, double value)
        {
            if (action == PlatformAccessibleAction.SetValue)
            {
                Value = text;
                return true;
            }

            return base.NTPerform(action, text, value);
        }

        internal override bool NTScrollIntoView()
        {
            if (_owner is not { DataGridView: { IsHandleCreated: true } grid } owner)
            {
                return false;
            }

            if (owner.OwningRow is { Index: >= 0, Displayed: false, Frozen: false } row)
            {
                grid.FirstDisplayedScrollingRowIndex = row.Index;
            }

            if (owner.OwningColumn is { Index: >= 0, Displayed: false, Frozen: false, Visible: true } column)
            {
                grid.FirstDisplayedScrollingColumnIndex = column.Index;
            }

            return true;
        }
    }
}

public partial class DataGridViewButtonCell
{
    protected class DataGridViewButtonCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewButtonCellAccessibleObject(DataGridViewCell? owner) : base(owner)
        {
        }

        public override AccessibleStates State
            => OwnerOrThrow.NTIsCommandEnabled(OwnerOrThrow.RowIndex) ? base.State : base.State | AccessibleStates.Unavailable;

        public override string DefaultAction => SR.DataGridView_AccButtonCellDefaultAction;

        public override void DoDefaultAction()
        {
            DataGridViewButtonCell owner = (DataGridViewButtonCell)OwnerOrThrow;
            if (owner.DataGridView is { } grid && owner.RowIndex >= 0 && owner.OwningColumn is not null)
            {
                grid.OnCellClickInternal(new DataGridViewCellEventArgs(owner.ColumnIndex, owner.RowIndex));
                grid.OnCellContentClickInternal(new DataGridViewCellEventArgs(owner.ColumnIndex, owner.RowIndex));
            }
        }

        public override int GetChildCount() => 0;
    }
}

public partial class DataGridViewCheckBoxCell
{
    protected class DataGridViewCheckBoxCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewCheckBoxCellAccessibleObject(DataGridViewCell? owner) : base(owner)
        {
        }

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates state = base.State;
                if (OwnerOrThrow is DataGridViewCheckBoxCell cell && cell.RowIndex >= 0
                    && cell.FormattedValue is CheckState.Checked or true)
                {
                    state |= AccessibleStates.Checked;
                }

                return state;
            }
        }

        public override string DefaultAction => SR.DataGridView_AccCheckBoxCellDefaultActionCheck;

        public override void DoDefaultAction()
        {
            DataGridViewCheckBoxCell owner = (DataGridViewCheckBoxCell)OwnerOrThrow;
            if (owner.DataGridView is not { } grid || owner.RowIndex < 0 || owner.ReadOnly || owner.OwningColumn is null)
            {
                return;
            }

            // As upstream: the cell becomes current, enters edit mode, switches its value and leaves edit mode.
            grid.CurrentCell = owner;
            bool endEdit = false;
            if (!grid.IsCurrentCellInEditMode)
            {
                endEdit = true;
                grid.BeginEdit(selectAll: false);
            }

            if (grid.IsCurrentCellInEditMode)
            {
                if (owner.SwitchFormattedValue())
                {
                    owner.NotifyDataGridViewOfValueChange();
                    grid.InvalidateCell(owner.ColumnIndex, owner.RowIndex);
                }

                // (A check box cell is in edit mode as soon as it is current: the new value is committed at once, so
                // that the screen reader reads it back.)
                if (endEdit)
                {
                    grid.EndEdit();
                }
                else
                {
                    grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
                }
            }
        }

        public override int GetChildCount() => 0;
    }
}

public partial class DataGridViewComboBoxCell
{
    protected class DataGridViewComboBoxCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewComboBoxCellAccessibleObject(DataGridViewCell? owner) : base(owner)
        {
        }
    }
}

public partial class DataGridViewImageCell
{
    protected class DataGridViewImageCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewImageCellAccessibleObject(DataGridViewCell? owner) : base(owner)
        {
        }

        public override string DefaultAction => string.Empty;

        public override string? Description => OwnerOrThrow is DataGridViewImageCell imageCell ? imageCell.Description : null;

        public override string? Value
        {
            get => base.Value;
            set
            {
                // Image cells are not editable through accessibility.
            }
        }

        public override void DoDefaultAction()
        {
        }

        public override int GetChildCount() => 0;
    }
}

public partial class DataGridViewLinkCell
{
    protected class DataGridViewLinkCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewLinkCellAccessibleObject(DataGridViewCell? owner) : base(owner)
        {
        }

        public override AccessibleStates State
            => OwnerOrThrow.NTIsCommandEnabled(OwnerOrThrow.RowIndex) ? base.State : base.State | AccessibleStates.Unavailable;

        public override string DefaultAction => SR.DataGridView_AccLinkCellDefaultAction;

        public override void DoDefaultAction()
        {
            DataGridViewLinkCell owner = (DataGridViewLinkCell)OwnerOrThrow;
            if (owner.DataGridView is { } grid && owner.RowIndex >= 0 && owner.OwningColumn is not null)
            {
                grid.OnCellContentClickInternal(new DataGridViewCellEventArgs(owner.ColumnIndex, owner.RowIndex));
            }
        }

        public override int GetChildCount() => 0;
    }
}

public partial class DataGridViewTextBoxCell
{
    protected class DataGridViewTextBoxCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewTextBoxCellAccessibleObject(DataGridViewCell? owner) : base(owner)
        {
        }
    }
}

public partial class DataGridViewColumnHeaderCell
{
    /// <summary>The filter button of a header, while it has one.</summary>
    private struct NTFilterButtonAccessibleObjectHolder
    {
        private DataGridView.NTFilterButtonAccessibleObject? _button;
        private DataGridView? _grid;

        public AccessibleObject? Get(AccessibleObject header, DataGridViewCell owner)
        {
            if (owner.DataGridView is not { } grid || owner.OwningColumn is not { } column || !grid.NTShowsFilterButton(column))
            {
                return null;
            }

            if (_button is null || _grid != grid)
            {
                _grid = grid;
                _button = new DataGridView.NTFilterButtonAccessibleObject(grid, column, header);
            }

            return _button;
        }
    }

    protected class DataGridViewColumnHeaderCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewColumnHeaderCellAccessibleObject(DataGridViewColumnHeaderCell? owner) : base(owner)
        {
        }

        public override string DefaultAction
            => OwnerOrThrow.OwningColumn?.SortMode == DataGridViewColumnSortMode.Automatic ? SR.DataGridView_AccColumnHeaderCellDefaultAction : string.Empty;

        public override Rectangle Bounds => base.Bounds;

        public override string Name => OwnerOrThrow.OwningColumn?.HeaderText ?? string.Empty;

        public override AccessibleObject? Parent => OwnerOrThrow.DataGridView?.AccessibilityObject.GetChild(0);

        public override AccessibleRole Role => AccessibleRole.ColumnHeader;

        public override AccessibleStates State => AccessibleStates.Selectable;

        public override string Value => Name;

        private NTFilterButtonAccessibleObjectHolder _filterButton;

        public override int GetChildCount() => _filterButton.Get(this, OwnerOrThrow) is null ? 0 : 1;

        public override AccessibleObject? GetChild(int index) => index == 0 ? _filterButton.Get(this, OwnerOrThrow) : null;

        public override void DoDefaultAction()
        {
            DataGridViewColumnHeaderCell owner = (DataGridViewColumnHeaderCell)OwnerOrThrow;
            if (owner.DataGridView is { } grid && owner.OwningColumn is { SortMode: DataGridViewColumnSortMode.Automatic } column)
            {
                System.ComponentModel.ListSortDirection direction = grid.SortedColumn == column && grid.SortOrder == SortOrder.Ascending
                    ? System.ComponentModel.ListSortDirection.Descending
                    : System.ComponentModel.ListSortDirection.Ascending;
                grid.Sort(column, direction);
            }
        }

        public override AccessibleObject? Navigate(AccessibleNavigation navigationDirection) => null;

        public override void Select(AccessibleSelection flags)
        {
        }
    }
}

public partial class DataGridViewRowHeaderCell
{
    protected class DataGridViewRowHeaderCellAccessibleObject : DataGridViewCellAccessibleObject
    {
        public DataGridViewRowHeaderCellAccessibleObject(DataGridViewRowHeaderCell? owner) : base(owner)
        {
        }

        public override string DefaultAction => SR.DataGridView_RowHeaderCellAccDefaultAction;

        public override Rectangle Bounds => base.Bounds;

        public override string? Name => OwnerOrThrow.OwningRow?.AccessibilityObject.Name ?? string.Empty;

        public override AccessibleObject? Parent => OwnerOrThrow.OwningRow?.AccessibilityObject;

        public override AccessibleRole Role => AccessibleRole.RowHeader;

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates state = AccessibleStates.Selectable | AccessibleStates.Focusable;
                if (OwnerOrThrow.OwningRow is { Selected: true })
                {
                    state |= AccessibleStates.Selected;
                }

                return state;
            }
        }

        public override void Select(AccessibleSelection flags)
        {
            if (OwnerOrThrow.OwningRow is { } row && (flags & (AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) != 0)
            {
                row.Selected = true;
            }
            else if (OwnerOrThrow.OwningRow is { } removed && (flags & AccessibleSelection.RemoveSelection) != 0)
            {
                removed.Selected = false;
            }
        }

        public override string Value => string.Empty;

        public override void DoDefaultAction()
        {
            if (OwnerOrThrow.OwningRow is { } row)
            {
                row.Selected = true;
            }
        }

        public override AccessibleObject? Navigate(AccessibleNavigation navigationDirection) => null;
    }
}

public partial class DataGridViewTopLeftHeaderCell
{
    protected class DataGridViewTopLeftHeaderCellAccessibleObject : DataGridViewColumnHeaderCellAccessibleObject
    {
        public DataGridViewTopLeftHeaderCellAccessibleObject(DataGridViewTopLeftHeaderCell owner) : base(owner)
        {
        }

        public override string DefaultAction => SR.DataGridView_AccTopLeftColumnHeaderCellDefaultAction;

        public override Rectangle Bounds => base.Bounds;

        public override string Name => SR.DataGridView_AccTopLeftColumnHeaderCellName;

        public override AccessibleObject? Navigate(AccessibleNavigation navigationDirection) => null;

        public override void Select(AccessibleSelection flags)
        {
            if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) != 0)
            {
                OwnerOrThrow.DataGridView?.SelectAll();
            }
            else if ((flags & AccessibleSelection.RemoveSelection) != 0)
            {
                OwnerOrThrow.DataGridView?.ClearSelection();
            }
        }

        public override AccessibleStates State => AccessibleStates.Selectable;

        public override string Value => Name;

        public override void DoDefaultAction() => OwnerOrThrow.DataGridView?.SelectAll();
    }
}

/// <summary>The accessible object that lists the selected cells of a grid or a row (GetSelected).</summary>
internal sealed class NTSelectedCellsAccessibleObject : AccessibleObject
{
    private readonly AccessibleObject _parent;
    private readonly Func<IEnumerable<DataGridViewCell>> _cells;

    internal NTSelectedCellsAccessibleObject(AccessibleObject parent, Func<IEnumerable<DataGridViewCell>> cells)
    {
        _parent = parent;
        _cells = cells;
    }

    public override string Name => SR.DataGridView_AccSelectedCellsName;

    public override AccessibleObject Parent => _parent;

    public override AccessibleRole Role => AccessibleRole.Grouping;

    public override AccessibleStates State => AccessibleStates.Selected | AccessibleStates.Selectable;

    public override string Value => Name;

    public override int GetChildCount() => _cells().Count();

    public override AccessibleObject? GetChild(int index) => _cells().ElementAtOrDefault(index)?.AccessibilityObject;

    public override AccessibleObject GetSelected() => this;
}
