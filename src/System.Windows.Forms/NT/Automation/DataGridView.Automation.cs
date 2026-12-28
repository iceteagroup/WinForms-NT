// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a grid and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class DataGridView : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_automationRow = NTAutomation.Parameter("row", typeof(int), "The row index.");
    private static readonly AutomationActionParameter s_automationColumn = NTAutomation.Parameter("column", typeof(string), "The column: its name, header text or index (default: the first visible).", required: false);

    private static readonly NTAutomationActions s_automationActions = new(
        NTAutomationActions.Action<DataGridView>("select", "Makes a row current (its first visible cell).", [s_automationRow], (g, a) => g.NTAutomationSelectCell(NTAutomation.Int(a, "row"), null)),
        NTAutomationActions.Action<DataGridView>("select_cell", "Makes a cell the current one (and scrolls to it).", [s_automationRow, s_automationColumn],
            (g, a) => g.NTAutomationSelectCell(NTAutomation.Int(a, "row"), NTAutomation.Text(a, "column"))),
        NTAutomationActions.Action<DataGridView>("select_rows", "Selects rows (and makes the first one's first cell current).",
            [NTAutomation.Parameter("rows", typeof(object[]), "The row indexes.")], (g, a) => g.NTAutomationSelectRows([.. NTAutomation.List(a, "rows").Select(r => Convert.ToInt32(r, CultureInfo.InvariantCulture))])),
        NTAutomationActions.Action<DataGridView>("sort", "Sorts by a column.",
            [NTAutomation.Parameter("column", typeof(string), "The column: its name, header text or index."), NTAutomation.Parameter("direction", typeof(string), "ascending (default) or descending.", required: false)],
            (g, a) =>
            {
                DataGridViewColumn column = g.NTAutomationColumn(NTAutomation.RequiredText(a, "column"));
                g.Sort(column, NTAutomation.Text(a, "direction")?.StartsWith("desc", StringComparison.OrdinalIgnoreCase) == true ? ListSortDirection.Descending : ListSortDirection.Ascending);
                return new Dictionary<string, object?> { ["sorted"] = column.Name, ["order"] = g.SortOrder.ToString() };
            }),
        NTAutomationActions.Action<DataGridView>("edit_cell", "Edits a cell as the user would: makes it current, types the value into its editor, ends the edit (validation runs).",
            [s_automationRow, s_automationColumn, NTAutomation.Parameter("value", typeof(object), "The new value (text, or true/false for a check box column).")],
            (g, a) => g.NTAutomationEditCell(NTAutomation.Int(a, "row"), NTAutomation.Text(a, "column"), NTAutomation.Required(a, "value"))),
        NTAutomationActions.Action<DataGridView>("click_cell", "A real click in a cell (scrolled into view first).",
            [s_automationRow, s_automationColumn, NTAutomation.Parameter("double", typeof(bool), "A double click.", required: false)],
            (g, a) => g.NTAutomationClickCell(NTAutomation.Int(a, "row"), NTAutomation.Text(a, "column"), NTAutomation.Bool(a, "double", false))),
        NTAutomationCellActionEntry(),
        NTAutomationActions.Action<DataGridView>("scroll_to", "Scrolls a row into view.", [s_automationRow], (g, a) =>
        {
            g.FirstDisplayedScrollingRowIndex = g.NTAutomationRow(NTAutomation.Int(a, "row")).Index;
            return null;
        }),
        NTAutomationActions.Action<DataGridView>("filter", "Filters by a column. The rows that don't pass are hidden, their indexes stay.",
            [
                NTAutomation.Parameter("column", typeof(string), "The column: its name, header text or index."),
                NTAutomation.Parameter("condition", typeof(string), "As in the filter row: berlin (contains; a number or date: equals), =x, <>x, !x, a*, *z, >10, 10..20, = (blank), <> (not blank).", required: false),
                NTAutomation.Parameter("values", typeof(object[]), "The texts of the values to show (filter_values lists them).", required: false),
            ],
            (g, a) => g.NTAutomationFilter(NTAutomation.RequiredText(a, "column"), NTAutomation.Text(a, "condition"), a.GetValueOrDefault("values") is null ? null : NTAutomation.List(a, "values"))),
        NTAutomationActions.Action<DataGridView>("clear_filter", "Removes the filter of a column, or all filters and the search.",
            [NTAutomation.Parameter("column", typeof(string), "The column: its name, header text or index (default: all).", required: false)],
            (g, a) =>
            {
                if (NTAutomation.Text(a, "column") is { Length: > 0 } name)
                {
                    g.NTSetFilter(g.NTAutomationColumn(name), "", null);
                }
                else
                {
                    g.ClearFilters();
                }

                return g.NTAutomationFiltered();
            }),
        NTAutomationActions.Action<DataGridView>("search", "Shows only the rows that contain each of the words in any column (empty: all rows).",
            [NTAutomation.Parameter("text", typeof(string), "The words.")],
            (g, a) =>
            {
                g.SearchText = NTAutomation.Text(a, "text") ?? "";
                return g.NTAutomationFiltered();
            }),
        NTAutomationActions.Action<DataGridView>("filter_values", "Lists the values of a column that the other filters let through, with their counts (the first 200).",
            [NTAutomation.Parameter("column", typeof(string), "The column: its name, header text or index.")],
            (g, a) =>
            {
                DataGridViewColumn column = g.NTAutomationFilterColumn(NTAutomation.RequiredText(a, "column"));
                List<FilterValue> values = g.NTFilterValues(column, new DataGridViewFilterReader(g, column));
                return new Dictionary<string, object?>
                {
                    ["column"] = column.Name,
                    ["total"] = values.Count,
                    ["values"] = values.Take(200).Select(v => new Dictionary<string, object?> { ["text"] = v.Text, ["count"] = v.Count, ["checked"] = v.IsChecked }).ToArray(),
                };
            }),
        NTAutomationActions.Action<DataGridView>("open_filter", "Opens the filter menu of a column (AllowUserToFilterRows).",
            [NTAutomation.Parameter("column", typeof(string), "The column: its name, header text or index.")],
            (g, a) => g.ShowFilterMenu(g.NTAutomationFilterColumn(NTAutomation.RequiredText(a, "column")))
                ? null : throw new NTAutomationException("the grid has no filter menus (AllowUserToFilterRows), or the column has none (CanUserFilter)")));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_automationActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_automationActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>The rows as shown: the visible columns in display order (or those asked for), the formatted values.</summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        List<DataGridViewColumn> shown = [.. Columns.Cast<DataGridViewColumn>()
            .Where(c => options.Columns is null ? c.Visible : NTAutomation.Wanted(options.Columns, c.Name, c.HeaderText, c.Index))
            .OrderBy(c => c.DisplayIndex)];
        int count = Rows.Count - (AllowUserToAddRows && NewRowIndex >= 0 ? 1 : 0);
        var rows = new List<IReadOnlyList<object?>>();
        var values = options.UnderlyingValues ? new List<IReadOnlyList<object?>>() : null;
        // Filtered: the rows that the user sees, with their indexes.
        List<int>? passing = Rows.NTHasFiltered ? [.. Enumerable.Range(0, count).Where(r => !Rows.NTIsFiltered(r))] : null;
        count = passing?.Count ?? count;
        for (int r = Math.Max(0, offset); r < Math.Min(count, offset + limit); r++)
        {
            DataGridViewRow row = Rows[passing?[r] ?? r];
            var cells = new object?[shown.Count];
            var raw = values is null ? null : new object?[shown.Count];
            for (int c = 0; c < shown.Count; c++)
            {
                DataGridViewCell cell = row.Cells[shown[c].Index];
                object? formatted;
                try
                {
                    // As drawn: a visual column's subtitle, meter text, sparkline values or action buttons too.
                    formatted = NTAutomationDisplayed(cell);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    formatted = cell.Value;
                }

                cells[c] = NTAutomation.Cell(formatted);
                if (raw is not null)
                {
                    raw[c] = NTAutomation.Cell(cell.Value);
                }
            }

            rows.Add(cells);
            values?.Add(raw!);
        }

        var details = new Dictionary<string, object?>
        {
            ["kind"] = "grid",
            ["columns"] = shown.Select(c =>
            {
                var column = new Dictionary<string, object?>
                {
                    ["index"] = c.Index,
                    ["name"] = c.Name,
                    ["header"] = c.HeaderText,
                    ["type"] = c.ValueType?.Name ?? c.GetType().Name.Replace("DataGridView", "", StringComparison.Ordinal),
                };
                if (!string.IsNullOrEmpty(c.DataPropertyName))
                {
                    column["property"] = c.DataPropertyName;
                }

                if (!c.Visible)
                {
                    column["visible"] = false;
                }

                if (SortedColumn == c)
                {
                    column["sort"] = SortOrder.ToString();
                }

                return column;
            }).ToArray(),
            ["selected_rows"] = SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index).Order().Take(100).ToArray(),
        };
        if (passing is not null)
        {
            details["row_indexes"] = passing.Skip(Math.Max(0, offset)).Take(Math.Max(0, limit)).ToArray();
            details["total_rows"] = Rows.Count - (AllowUserToAddRows && NewRowIndex >= 0 ? 1 : 0);
        }

        if (_searchText.Length > 0)
        {
            details["search"] = _searchText;
        }

        if (_filters is { Count: > 0 })
        {
            details["filters"] = _filters.Where(f => !f.IsEmpty).Select(f =>
            {
                var filter = new Dictionary<string, object?> { ["column"] = NTFilteredColumn(f.Member)?.Name ?? f.Member };
                if (f.Condition.Length > 0)
                {
                    filter["condition"] = f.Condition;
                }

                if (f.Values is not null)
                {
                    filter["values"] = f.Values.Take(100).Select(NTAutomation.Cell).ToArray();
                }

                return filter;
            }).ToArray();
        }

        if (CurrentCell is { } current)
        {
            details["current"] = new Dictionary<string, object?> { ["row"] = current.RowIndex, ["column"] = current.OwningColumn?.Name };
        }

        return new AutomationDataPage([.. shown.Select(c => c.HeaderText)], rows, count) { Values = values, Details = details };
    }

    private DataGridViewRow NTAutomationRow(int row)
        => row >= 0 && row < Rows.Count ? Rows[row] : throw new NTAutomationException($"row {row} is out of range ({Rows.Count} rows)");

    private DataGridViewColumn NTAutomationColumn(string spec)
        => Columns.Cast<DataGridViewColumn>().FirstOrDefault(c => c.Name.Equals(spec, StringComparison.OrdinalIgnoreCase))
            ?? Columns.Cast<DataGridViewColumn>().FirstOrDefault(c => NTAutomation.Plain(c.HeaderText).Equals(NTAutomation.Plain(spec), StringComparison.OrdinalIgnoreCase))
            ?? (int.TryParse(spec, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) && index >= 0 && index < Columns.Count ? Columns[index] : null)
            ?? throw new NTAutomationException($"the grid has no column '{spec}' (columns: {string.Join(", ", Columns.Cast<DataGridViewColumn>().Select(c => c.Name))})");

    private DataGridViewColumn NTAutomationFilterColumn(string spec)
        => NTAutomationColumn(spec) is var column && DataGridViewFilterReader.CanFilter(column) ? column
            : throw new NTAutomationException($"the column '{column.Name}' has no values to filter by");

    private Dictionary<string, object?> NTAutomationFiltered()
        => new() { ["rows"] = Rows.GetRowCount(DataGridViewElementStates.Visible) - (NewRowIndex >= 0 ? 1 : 0), ["total_rows"] = Rows.Count - (NewRowIndex >= 0 ? 1 : 0) };

    private Dictionary<string, object?> NTAutomationFilter(string spec, string? condition, IEnumerable<object?>? texts)
    {
        DataGridViewColumn column = NTAutomationFilterColumn(spec);
        object[]? values = null;
        if (texts is not null)
        {
            DataGridViewFilterReader reader = new(this, column);
            List<FilterValue> known = NTFilterValues(column, reader);
            values = [.. texts.Select(t => Convert.ToString(t, CultureInfo.CurrentCulture) ?? "").Select(t =>
                (known.Find(v => v.Text == t) ?? known.Find(v => v.Text.Equals(t, StringComparison.OrdinalIgnoreCase))
                    ?? throw new NTAutomationException($"no row has the value '{t}' in the column '{column.Name}' (filter_values lists them)")).Value)];
        }

        if (NTIsWrongCondition(column, condition ?? ""))
        {
            throw new NTAutomationException($"'{condition}' is not a condition for the column '{column.Name}'");
        }

        NTSetFilter(column, condition ?? "", values);
        return NTAutomationFiltered();
    }

    private DataGridViewCell NTAutomationCell(int row, string? column)
    {
        DataGridViewRow r = NTAutomationRow(row);
        DataGridViewColumn c = column is null
            ? Columns.GetFirstColumn(DataGridViewElementStates.Visible) ?? throw new NTAutomationException("the grid has no visible column")
            : NTAutomationColumn(column);
        return r.Cells[c.Index];
    }

    private Dictionary<string, object?> NTAutomationSelectCell(int row, string? column)
    {
        DataGridViewCell cell = NTAutomationCell(row, column);
        CurrentCell = cell;
        return new Dictionary<string, object?> { ["row"] = cell.RowIndex, ["column"] = cell.OwningColumn?.Name };
    }

    private Dictionary<string, object?> NTAutomationSelectRows(List<int> rows)
    {
        if (rows.Count == 0)
        {
            throw new NTAutomationException("no row was named");
        }

        CurrentCell = NTAutomationCell(rows[0], null);
        ClearSelection();
        foreach (int row in rows)
        {
            NTAutomationRow(row).Selected = true;
        }

        return new Dictionary<string, object?> { ["selected"] = SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index).Order().ToArray() };
    }

    private Dictionary<string, object?> NTAutomationEditCell(int row, string? column, object value)
    {
        DataGridViewCell cell = NTAutomationCell(row, column);
        if (cell.ReadOnly)
        {
            throw new NTAutomationException($"the cell {cell.OwningColumn?.Name} of row {cell.RowIndex} is read-only");
        }

        CurrentCell = cell;
        if (BeginEdit(selectAll: true) && EditingControl is IDataGridViewEditingControl editor and Control control)
        {
            if (control is CheckBox box)
            {
                box.Checked = value is bool b ? b : Convert.ToString(value, CultureInfo.InvariantCulture) is "true" or "1" or "checked";
            }
            else
            {
                control.Text = Convert.ToString(value, CultureInfo.InvariantCulture);
            }

            editor.EditingControlValueChanged = true;
            NotifyCurrentCellDirty(true);
        }
        else
        {
            cell.Value = value is string text && cell.ValueType is { } type && type != typeof(string)
                ? TypeDescriptor.GetConverter(type).ConvertFromInvariantString(text)
                : value;
        }

        EndEdit();
        return new Dictionary<string, object?> { ["row"] = cell.RowIndex, ["column"] = cell.OwningColumn?.Name, ["value"] = NTAutomation.Cell(cell.FormattedValue) };
    }

    private IReadOnlyDictionary<string, object?> NTAutomationClickCell(int row, string? column, bool twice)
    {
        DataGridViewCell cell = NTAutomationCell(row, column);
        if (!cell.Displayed)
        {
            FirstDisplayedScrollingRowIndex = cell.RowIndex;
            if (!cell.OwningColumn!.Frozen)
            {
                FirstDisplayedScrollingColumnIndex = cell.ColumnIndex;
            }

            PerformLayout();
        }

        return NTAutomation.Click(this, GetCellDisplayRectangle(cell.ColumnIndex, cell.RowIndex, cutOverflow: true), twice);
    }
}
