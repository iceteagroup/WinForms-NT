// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.Windows.Forms.Layout;
using System.Windows.Forms.Design;

namespace System.Windows.Forms;

// Filters and search of the rows (docs/MODERN.md, "DataGridView filters"). A row that does not pass is hidden, not removed:
// its index, its DataBoundItem and the data source stay as they are, and it works the same for bound, unbound and
// virtual rows. DataGridViewRowCollection.Filtered marks the rows that the filter hid, so that the rows hidden by the
// application are never shown by it.
public partial class DataGridView
{
    private static readonly object s_filterChangedEvent = new();
    private static readonly object s_filteringEvent = new();

    private DataGridViewColumnFilterCollection? _filters;
    private DataGridViewFilterSnapshot? _filterSnapshot;
    private string _searchText = "";
    private bool _allowUserToFilterRows;
    // The application filters the data itself (Filtering, Handled).
    private bool _filterHandled;
    // An edit that can't be committed keeps the rows as they are: they are filtered when it ends.
    private bool _filterWaits;
    private bool _applyingFilter;
    // The filter left no row that could be current.
    private bool _filterTookCurrentCell;

    /// <summary>
    ///  Gets or sets whether the user can filter the rows: a button in each column header opens a menu with a condition
    ///  and the values of the column. Ctrl+Shift+L opens it for the current column.
    /// </summary>
    [DefaultValue(false)]
    [SRCategory(nameof(SR.CatBehavior))]
    [Description("Whether the column headers have a filter button, whose menu filters the rows by a condition and by the values of the column.")]
    public bool AllowUserToFilterRows
    {
        get => _allowUserToFilterRows;
        set
        {
            if (_allowUserToFilterRows != value)
            {
                _allowUserToFilterRows = value;
                NTOnFilterPartsChanged();
            }
        }
    }

    /// <summary>
    ///  Gets the filters of the columns. A row is shown when it passes all of them.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   The rows that don't pass are hidden (<see cref="DataGridViewRow.Visible"/>): their indexes and the data source stay as
    ///   they are. A row that the user edits stays until the filters change.
    ///  </para>
    /// </remarks>
    [SRCategory(nameof(SR.CatData))]
    [Description("The filters of the columns. A row is shown when it passes all of them.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [MergableProperty(false)]
    public DataGridViewColumnFilterCollection Filters => _filters ??= new DataGridViewColumnFilterCollection(ApplyFilters);

    /// <summary>
    ///  Gets or sets the words to search for: only rows with each of the words in any visible column are shown.
    ///  <c>"Quoted words"</c> belong together.
    /// </summary>
    [DefaultValue("")]
    [SRCategory(nameof(SR.CatData))]
    [Description("Shows only the rows that contain each of these words in any column.")]
    [AllowNull]
    public string SearchText
    {
        get => _searchText;
        set
        {
            value ??= "";
            if (_searchText != value)
            {
                _searchText = value;
                ApplyFilters();
            }
        }
    }

    /// <summary>
    ///  Occurs before the rows are filtered. Set <see cref="HandledEventArgs.Handled"/> to filter in the source of the data,
    ///  such as a database: the grid then shows all the rows it is given.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [Description("Occurs before the rows are filtered. Set Handled to filter the data yourself, for example in a database.")]
    public event HandledEventHandler? Filtering
    {
        add => Events.AddHandler(s_filteringEvent, value);
        remove => Events.RemoveHandler(s_filteringEvent, value);
    }

    /// <summary>Occurs when <see cref="Filters"/> or <see cref="SearchText"/> changed, after the rows were filtered.</summary>
    [SRCategory(nameof(SR.CatPropertyChanged))]
    [Description("Occurs when the filters or the searched text changed, after the rows were filtered.")]
    public event EventHandler? FilterChanged
    {
        add => Events.AddHandler(s_filterChangedEvent, value);
        remove => Events.RemoveHandler(s_filterChangedEvent, value);
    }

    /// <summary>Raises the <see cref="Filtering"/> event.</summary>
    /// <param name="e">Tells whether the application filters the data.</param>
    protected virtual void OnFiltering(HandledEventArgs e) => GetEvent<HandledEventHandler>(s_filteringEvent)?.Invoke(this, e);

    /// <summary>Raises the <see cref="FilterChanged"/> event.</summary>
    /// <param name="e">No data.</param>
    protected virtual void OnFilterChanged(EventArgs e) => GetEvent<EventHandler>(s_filterChangedEvent)?.Invoke(this, e);

    /// <summary>Removes the filters of all columns and the search.</summary>
    public void ClearFilters()
    {
        if (_searchText.Length == 0 && _filters is not { Count: > 0 })
        {
            return;
        }

        _searchText = "";
        if (_filters is { Count: > 0 })
        {
            _filters.Clear();
        }
        else
        {
            ApplyFilters();
        }
    }

    /// <summary>Filters the rows again, after changes of the values that the filters read.</summary>
    public void ApplyFilters()
    {
        if (_dataGridViewOper[OperationInDispose] || Disposing || IsDisposed)
        {
            return;
        }

        _filterSnapshot = null;
        if (_applyingFilter)
        {
            // A Filtering handler changed the filters: they are applied as soon as it returns.
            return;
        }

        HandledEventArgs e = new();
        _applyingFilter = true;
        try
        {
            OnFiltering(e);
        }
        finally
        {
            _applyingFilter = false;
        }

        _filterHandled = e.Handled;
        if (!NTFilterRows())
        {
            return;
        }

        NTUpdateFilterParts();
        OnFilterChanged(EventArgs.Empty);
    }

    /// <summary>Whether the rows are filtered by the grid.</summary>
    private bool NTIsFiltered => !_filterHandled && (_searchText.Length > 0 || _filters is { Count: > 0 }) && !NTFilterSnapshot.IsEmpty;

    private DataGridViewFilterSnapshot NTFilterSnapshot => _filterSnapshot ??= new DataGridViewFilterSnapshot(this);

    /// <summary>The column of a filter: by the property that it is bound to, or by its name.</summary>
    internal DataGridViewColumn? NTFilteredColumn(string member)
    {
        if (member.Length == 0)
        {
            return null;
        }

        DataGridViewColumn? named = null;
        foreach (DataGridViewColumn column in Columns)
        {
            if (string.Equals(column.DataPropertyName, member, StringComparison.OrdinalIgnoreCase) && DataGridViewFilterReader.CanFilter(column))
            {
                return column;
            }

            named ??= string.Equals(column.Name, member, StringComparison.OrdinalIgnoreCase) && DataGridViewFilterReader.CanFilter(column) ? column : null;
        }

        return named;
    }

    /// <summary>The filter of a column, or null.</summary>
    internal DataGridViewColumnFilter? NTFilterOf(DataGridViewColumn column)
    {
        if (_filters is not null)
        {
            foreach (DataGridViewColumnFilter filter in _filters)
            {
                if (!filter.IsEmpty && NTFilteredColumn(filter.Member) == column)
                {
                    return filter;
                }
            }
        }

        return null;
    }

    /// <summary>Sets the filter of a column, under the name that it has or that the column gives it.</summary>
    internal void NTSetFilter(DataGridViewColumn column, string condition, IReadOnlyList<object>? values)
    {
        string member = NTFilterOf(column)?.Member ?? (column.DataPropertyName.Length > 0 && NTFilteredColumn(column.DataPropertyName) == column ? column.DataPropertyName : column.Name);
        if (member.Length > 0)
        {
            Filters.Set(member, condition, values!);
        }
    }

    /// <summary>What a bound column reads from the items of the list; null for one that is not bound.</summary>
    internal (PropertyDescriptor Property, IList List)? NTBoundProperty(DataGridViewColumn column)
        => DataConnection is { CurrencyManager.List: { } list } connection && column.IsDataBound && column.BoundColumnIndex >= 0
            ? (connection.NTGetProperty(column.BoundColumnIndex), list) : null;

    /// <summary>Whether the application may format the cells itself.</summary>
    internal bool NTFormatsCells => GetEvent<DataGridViewCellFormattingEventHandler>(s_cellFormattingEvent) is not null
        || (GetType() != typeof(DataGridView) && new Action<DataGridViewCellFormattingEventArgs>(OnCellFormatting).Method.DeclaringType != typeof(DataGridView));

    /// <summary>The values of a column in the rows that the other columns' filters let through, sorted.</summary>
    internal List<FilterValue> NTFilterValues(DataGridViewColumn column, DataGridViewFilterReader reader)
    {
        DataGridViewFilterSnapshot? others = _filterHandled ? null : new DataGridViewFilterSnapshot(this, except: column);
        if (others is { IsEmpty: true })
        {
            others = null;
        }

        var values = new Dictionary<object, FilterValue>();
        FilterValue? blank = null;
        for (int row = 0; row < Rows.Count; row++)
        {
            if (row == NewRowIndex || Rows.NTIsHiddenByApplication(row) || others?.Matches(row) == false)
            {
                continue;
            }

            object? value = reader.Value(row);
            object? key = FilterValues.Key(value);
            FilterValue? entry;
            if (key is null)
            {
                entry = blank ??= new FilterValue(null, null, NTFilterText("BlanksText"));
            }
            else if (!values.TryGetValue(key, out entry))
            {
                object? shown = value switch { DateTime date => date.Date, DateTimeOffset date => date.Date, _ => value };
                values.Add(key, entry = new FilterValue(key, shown, reader.DisplayKey(key, value, row)));
            }

            entry.Count++;
        }

        List<FilterValue> result = [.. values.Values];
        bool byText = reader.Kind == FilterKind.Text;
        result.Sort((a, b) => byText ? string.Compare(a.Text, b.Text, StringComparison.CurrentCultureIgnoreCase) : FilterValues.CompareKeys(a.Key, b.Key, a.Text, b.Text));
        if (blank is not null)
        {
            result.Add(blank);
        }

        if (NTFilterOf(column)?.Values is { } chosen)
        {
            var keys = new HashSet<object>(chosen.Select(FilterValues.Key).Where(k => k is not null));
            bool blanks = chosen.Any(v => FilterValues.Key(v) is null);
            foreach (FilterValue value in result)
            {
                value.IsChecked = value.Key is null ? blanks : keys.Contains(value.Key);
            }
        }

        return result;
    }

    internal static string NTFilterText(string name) => ControlText.Get("DataGridViewFilter" + name, null);

    // ---------------------------------------------------------------------------------------------------------------
    // Hiding the rows
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>Hides the rows that don't pass and shows the others again. False: an edit has to end first.</summary>
    private bool NTFilterRows()
    {
        if (!NTIsFiltered && !Rows.NTHasFiltered)
        {
            _filterWaits = false;
            return true;
        }

        if (_ptCurrentCell.X >= 0 && (IsCurrentCellInEditMode || IsCurrentCellDirty || IsCurrentRowDirty)
            && !CommitEditForOperation(_ptCurrentCell.X, _ptCurrentCell.Y, forCurrentCellChange: true))
        {
            _filterWaits = true;
            return false;
        }

        _filterWaits = false;
        bool[]? hidden = null;
        if (NTIsFiltered)
        {
            DataGridViewFilterSnapshot snapshot = NTFilterSnapshot;
            hidden = new bool[Rows.Count];
            for (int row = 0; row < hidden.Length; row++)
            {
                hidden[row] = row != NewRowIndex && !Rows.NTIsHiddenByApplication(row) && !snapshot.Matches(row);
            }

            // Reading the values may have run code of the application.
            if (hidden.Length != Rows.Count)
            {
                Array.Resize(ref hidden, Rows.Count);
            }
        }

        NTHideRows(hidden);
        return true;
    }

    private void NTHideRows(bool[]? hidden)
    {
        if (!Rows.NTFilterDiffers(hidden))
        {
            return;
        }

        bool paints = Visible;
        if (paints)
        {
            BeginUpdateInternal();
        }

        try
        {
            // The displayed rows are found again below: what is between them changes.
            UpdateRowsDisplayedState(displayed: false);
            Rows.NTShowFiltered(hidden);
            NTLeaveHiddenRows(hidden);
            Rows.NTHideFiltered(hidden);
            NTAfterRowsHidden();
            NTGiveCurrentCellBack();
            if (_ptCurrentCell.Y >= 0 && IsHandleCreated)
            {
                ScrollIntoView(_ptCurrentCell.X, _ptCurrentCell.Y, forCurrentCellChange: false);
            }
        }
        finally
        {
            if (paints)
            {
                EndUpdateInternal(false);
                Invalidate(true);
            }
        }
    }

    private void NTAfterRowsHidden()
    {
        DisplayedBandsInfo.EnsureDirtyState();
        PerformLayoutPrivate(useRowShortcut: false, computeVisibleRows: true, invalidInAdjustFillingColumns: true, repositionEditingControl: true);
        // Without a change of the displayed range, the layout does not set the states that were taken off.
        UpdateRowsDisplayedState(displayed: Visible);
        // Rows that were never on screen: columns as wide as what is displayed.
        AutoResizeAllVisibleColumnsInternal(DataGridViewAutoSizeColumnCriteriaInternal.DisplayedRows, fixedHeight: true);
        if (AutoSize)
        {
            LayoutTransaction.DoLayout(ParentInternal, this, PropertyNames.Rows);
        }

        Invalidate();
        InvalidateScrollBars();
    }

    /// <summary>The current cell and the selection leave the rows that are about to be hidden.</summary>
    private void NTLeaveHiddenRows(bool[]? hidden)
    {
        if (hidden is null)
        {
            return;
        }

        int current = _ptCurrentCell.Y;
        if (current >= 0 && hidden[current])
        {
            int column = _ptCurrentCell.X;
            int next = NTNearestRow(current, hidden);
            bool moved = next < 0
                ? SetCurrentCellAddressCore(-1, -1, setAnchorCellAddress: true, validateCurrentCell: true, throughMouseClick: false)
                : SetAndSelectCurrentCellAddress(column, next, setAnchorCellAddress: true, validateCurrentCell: true, throughMouseClick: false, clearSelection: false, forceCurrentCellSelection: true);
            if (!moved && _ptCurrentCell.Y >= 0 && _ptCurrentCell.Y < hidden.Length)
            {
                // The application refused to leave the row: it stays in view.
                hidden[_ptCurrentCell.Y] = false;
            }

            _filterTookCurrentCell = _ptCurrentCell.X == -1;
        }

        if (_ptAnchorCell.Y >= 0 && _ptAnchorCell.Y < hidden.Length && hidden[_ptAnchorCell.Y])
        {
            _ptAnchorCell = _ptCurrentCell;
        }

        _trackRow = _trackRowEdge = -1;

        NTDeselectRows(hidden);
    }

    /// <summary>What the user no longer sees must not be deleted or copied with the rest.</summary>
    private void NTDeselectRows(bool[] hidden)
    {
        _noSelectionChangeCount++;
        try
        {
            if (SelectionMode is DataGridViewSelectionMode.FullRowSelect or DataGridViewSelectionMode.RowHeaderSelect)
            {
                foreach (int row in _selectedBandIndexes.Cast<int>().Where(r => r < hidden.Length && hidden[r]).ToArray())
                {
                    SetSelectedRowCore(row, false);
                }
            }

            foreach (DataGridViewCell cell in _individualSelectedCells.Cast<DataGridViewCell>().Where(c => c.RowIndex >= 0 && c.RowIndex < hidden.Length && hidden[c.RowIndex]).ToArray())
            {
                SetSelectedCellCore(cell.ColumnIndex, cell.RowIndex, false);
            }
        }
        finally
        {
            _noSelectionChangeCount--;
            FlushSelectionChanged();
        }
    }

    private void NTGiveCurrentCellBack()
    {
        if (!_filterTookCurrentCell || _ptCurrentCell.X != -1)
        {
            _filterTookCurrentCell = false;
            return;
        }

        int row = Rows.GetFirstRow(DataGridViewElementStates.Visible);
        if (row < 0 || row == NewRowIndex || Columns.GetFirstColumn(DataGridViewElementStates.Visible) is not { } column)
        {
            return;
        }

        _filterTookCurrentCell = false;
        if (DataConnection?.CurrencyManager is { Position: >= 0 })
        {
            DataConnection.MatchCurrencyManagerPosition(scrollIntoView: false, clearSelection: true);
        }
        else
        {
            SetAndSelectCurrentCellAddress(column.Index, row, setAnchorCellAddress: true, validateCurrentCell: false, throughMouseClick: false, clearSelection: true, forceCurrentCellSelection: false);
        }
    }

    // The next row that stays, else the one before; -1: none.
    private int NTNearestRow(int from, bool[] hidden)
    {
        for (int row = from + 1; row < hidden.Length; row++)
        {
            if (!hidden[row] && row != NewRowIndex && Rows.NTIsShown(row))
            {
                return row;
            }
        }

        for (int row = from - 1; row >= 0; row--)
        {
            if (!hidden[row] && Rows.NTIsShown(row))
            {
                return row;
            }
        }

        return -1;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Changes of the rows and columns
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>Rows were added: those that don't pass are hidden.</summary>
    private void NTFilterAddedRows(int first, int count)
    {
        if (_searchText.Length == 0 && _filters is not { Count: > 0 } || _filterHandled)
        {
            return;
        }

        if (_filterSnapshot?.IsGuess == true)
        {
            _filterSnapshot = null;
        }

        if (!NTIsFiltered)
        {
            return;
        }

        DataGridViewFilterSnapshot snapshot = NTFilterSnapshot;
        bool any = false;
        for (int row = first; row < first + count && row < Rows.Count; row++)
        {
            if (Rows.NTIsHiddenByApplication(row))
            {
                continue;
            }

            // Not the row that the user is adding, and not an empty one that the application is about to fill.
            bool hide = row != NewRowIndex && row != _ptCurrentCell.Y && !snapshot.Matches(row) && (DataConnection is not null || VirtualMode || !NTIsEmptyRow(row));
            if (hide != Rows.NTIsFiltered(row))
            {
                if (!any)
                {
                    any = true;
                    UpdateRowsDisplayedState(displayed: false);
                }

                Rows.NTSetFiltered(row, hide);
            }
        }

        if (any)
        {
            Rows.InvalidateCachedRowCounts();
            Rows.InvalidateCachedRowsHeights();
            NTAfterRowsHidden();
        }
    }

    private bool NTIsEmptyRow(int row)
    {
        foreach (DataGridViewCell cell in Rows.SharedRow(row).Cells)
        {
            if (cell.GetValueInternal(row) is not (null or DBNull or ""))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>An item of the list moved. The rows stay where they are, so what the filter hid moves with the item.</summary>
    internal void NTMoveFiltered(int from, int to)
    {
        if (!Rows.NTHasFiltered || from == to || Math.Max(from, to) >= Rows.Count)
        {
            return;
        }

        UpdateRowsDisplayedState(displayed: false);
        bool moved = Rows.NTIsFiltered(from);
        int step = from < to ? 1 : -1;
        for (int row = from; row != to; row += step)
        {
            Rows.NTSetFiltered(row, Rows.NTIsFiltered(row + step));
        }

        Rows.NTSetFiltered(to, moved);
        Rows.InvalidateCachedRowCounts();
        Rows.InvalidateCachedRowsHeights();

        // The selection stays at its place, where a hidden row can be now.
        bool[] hidden = new bool[Rows.Count];
        for (int row = Math.Min(from, to); row <= Math.Max(from, to); row++)
        {
            hidden[row] = Rows.NTIsFiltered(row);
        }

        NTDeselectRows(hidden);
        NTAfterRowsHidden();
    }

    /// <summary>
    ///  The position of the data source is at a row that the filter hides. After a change of the list the position goes to
    ///  the nearest row that is shown; when the application moved it there, the grid has no current cell.
    /// </summary>
    internal bool NTLeavesHiddenPosition(int position, bool movedByApplication)
    {
        if (!Rows.NTIsFiltered(position))
        {
            return false;
        }

        int shown = movedByApplication ? -1 : Rows.GetNextRow(position, DataGridViewElementStates.Visible);
        if (!movedByApplication && (shown < 0 || shown == NewRowIndex))
        {
            shown = Rows.GetPreviousRow(position, DataGridViewElementStates.Visible);
        }

        if (shown >= 0)
        {
            // Comes back to MatchCurrencyManagerPosition with a row that can be current.
            DataConnection!.CurrencyManager!.Position = shown;
            if (_ptCurrentCell.Y == shown)
            {
                return true;
            }
        }

        SetCurrentCellAddressCore(-1, -1, setAnchorCellAddress: true, validateCurrentCell: false, throughMouseClick: false);
        ClearSelection();
        _filterTookCurrentCell = true;
        return true;
    }

    /// <summary>Where the current cell goes after a sort when the filter hides the row that is at its place now.</summary>
    private Point NTShownAfterSort(Point cell)
    {
        if (cell.X == -1 || cell.Y < 0 || cell.Y >= Rows.Count || !Rows.NTIsFiltered(cell.Y))
        {
            return cell;
        }

        if (_ptCurrentCell.X != -1)
        {
            return _ptCurrentCell;
        }

        int shown = Rows.GetNextRow(cell.Y, DataGridViewElementStates.Visible);
        if (shown < 0 || shown == NewRowIndex)
        {
            int before = Rows.GetPreviousRow(cell.Y, DataGridViewElementStates.Visible);
            shown = before < 0 ? shown : before;
        }

        _filterTookCurrentCell = shown < 0;
        return shown < 0 ? new Point(-1, -1) : new Point(cell.X, shown);
    }

    /// <summary>The columns, their types or their formats changed: the filters read them again when they are needed.</summary>
    private void NTResetFilterSnapshot() => _filterSnapshot = null;

    /// <summary>The edit ended that the filter waited for.</summary>
    private void NTFilterAfterEdit()
    {
        if (_filterWaits && IsHandleCreated)
        {
            _filterWaits = false;
            BeginInvoke(ApplyFilters);
        }
    }
}

public partial class DataGridViewRowCollection
{
    // A state of our own next to those of DataGridViewElementStates: it moves with the row when rows are inserted,
    // removed or sorted. GetRowState and State don't give it out.
    internal const DataGridViewElementStates Filtered = (DataGridViewElementStates)0x4000_0000;

    /// <summary>Whether a filter hid rows (they may be gone since).</summary>
    internal bool NTHasFiltered { get; private set; }

    private DataGridViewElementStates NTState(int row)
    {
        DataGridViewRow shared = SharedRow(row);
        return shared.Index == -1 ? _rowStates[row] : shared.NTState;
    }

    // A copy of a row that a filter hides starts out shown: the filters look at it when it is in the grid.
    private static DataGridViewElementStates NTCopiedState(DataGridViewElementStates state)
        => (state & Filtered) != 0 ? (state & ~Filtered) | DataGridViewElementStates.Visible : state;

    internal bool NTIsFiltered(int row) => NTHasFiltered && row >= 0 && row < Count && (NTState(row) & (Filtered | DataGridViewElementStates.Visible)) == Filtered;

    internal bool NTIsShown(int row) => (NTState(row) & DataGridViewElementStates.Visible) != 0;

    internal bool NTIsHiddenByApplication(int row) => (NTState(row) & (Filtered | DataGridViewElementStates.Visible)) == 0;

    internal bool NTFilterDiffers(bool[]? hidden)
    {
        if (hidden is null && !NTHasFiltered)
        {
            return false;
        }

        for (int row = 0; row < Count; row++)
        {
            if (NTIsFiltered(row) != (hidden is not null && hidden[row]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Hides or shows a row without its events and layout: the caller does those once for all rows.</summary>
    internal void NTSetFiltered(int row, bool filtered)
    {
        DataGridViewRow shared = SharedRow(row);
        DataGridViewElementStates state = shared.Index == -1 ? _rowStates[row] : shared.NTState;
        DataGridViewElementStates changed = filtered ? (state | Filtered) & ~(DataGridViewElementStates.Visible | DataGridViewElementStates.Displayed)
            : (state & Filtered) != 0 ? (state & ~Filtered) | DataGridViewElementStates.Visible : state;
        if (changed == state)
        {
            return;
        }

        NTHasFiltered |= filtered;
        if (shared.Index == -1)
        {
            _rowStates[row] = changed;
        }
        else
        {
            shared.NTState = changed;
        }
    }

    internal void NTShowFiltered(bool[]? hidden) => NTSetFiltered(hidden, filtered: false);

    internal void NTHideFiltered(bool[]? hidden) => NTSetFiltered(hidden, filtered: true);

    private void NTSetFiltered(bool[]? hidden, bool filtered)
    {
        for (int row = 0; row < Count; row++)
        {
            if ((hidden is not null && hidden[row]) == filtered)
            {
                NTSetFiltered(row, filtered);
            }
        }

        InvalidateCachedRowCounts();
        InvalidateCachedRowsHeights();
        if (!filtered && hidden is null)
        {
            NTHasFiltered = false;
        }
    }
}

public partial class DataGridViewRow
{
    /// <summary>The state with <see cref="DataGridViewRowCollection.Filtered"/>.</summary>
    internal DataGridViewElementStates NTState
    {
        get => base.State;
        set => base.State = value;
    }

    /// <summary>Leaves the grid whose filters hid it.</summary>
    internal void NTShowFiltered()
    {
        if ((NTState & DataGridViewRowCollection.Filtered) != 0)
        {
            NTState = (NTState & ~DataGridViewRowCollection.Filtered) | DataGridViewElementStates.Visible;
        }
    }

    // The filter's mark outlives the changes of the other states, until the row is shown.
    private DataGridViewElementStates NTKeepFiltered(DataGridViewElementStates state)
        => (state & DataGridViewElementStates.Visible) != 0 ? state & ~DataGridViewRowCollection.Filtered : state | (base.State & DataGridViewRowCollection.Filtered);
}
