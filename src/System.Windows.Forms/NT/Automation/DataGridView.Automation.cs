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
        }));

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
        for (int r = Math.Max(0, offset); r < Math.Min(count, offset + limit); r++)
        {
            DataGridViewRow row = Rows[r];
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
