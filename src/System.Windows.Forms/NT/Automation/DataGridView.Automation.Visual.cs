// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: the action of automation on the visual cells of a grid (Modern/DataGridViewColumns; docs/MCP.md,
// "Actions"): a button of an actions column by name, a chip or its close button, an avatar. The cell's column runs
// it as a click or a key on the cell does (ActionClick, ChipClick, ChipClosed, AvatarClick), after making the cell
// current as the click would. The entry joins the grid's table (s_automationActions, DataGridView.Automation.cs).
public partial class DataGridView
{
    /// <summary>The click_cell_action entry of the grid's actions (a method: the static fields of the other part may not be set yet).</summary>
    internal static NTAutomationActions.Entry NTAutomationCellActionEntry() => NTAutomationActions.Action<DataGridView>(
        "click_cell_action",
        "Runs an action of a visual cell, as clicking it does: a button of an actions column (by name, text or index), 'chip' or 'close' of a chip column, 'avatar' of an avatar column.",
        [
            NTAutomation.Parameter("row", typeof(int), "The row index."),
            NTAutomation.Parameter("column", typeof(string), "The column: its name, header text or index."),
            NTAutomation.Parameter("action", typeof(object), "The action: a button's name, text or index; chip, close, avatar; default (the first enabled).", required: false),
        ],
        (g, a) => g.NTAutomationCellAction(NTAutomation.Int(a, "row"), NTAutomation.RequiredText(a, "column"), NTAutomation.Text(a, "action")));

    /// <summary>
    ///  What a cell shows, for the grid's data: a visual cell's text as it paints it (a subtitle or avatar with its
    ///  second line, a meter's text, a sparkline's values, the buttons of an actions column), any other cell's formatted
    ///  value. GetData (DataGridView.Automation.cs) can read the cells through it.
    /// </summary>
    internal static object? NTAutomationDisplayed(DataGridViewCell cell)
    {
        object? formatted;
        try
        {
            formatted = cell.FormattedValue;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            formatted = cell.Value;
        }

        if (cell is not DataGridViewVisualCell visual || cell.RowIndex < 0)
        {
            return formatted;
        }

        string text = formatted as string ?? "";
        int row = cell.RowIndex;
        string Member(string path) => GridVisualData.Text(GridVisualData.Member(visual, row, path));
        static string Lines(string first, string second) => second.Length == 0 ? first : first.Length == 0 ? second : first + " · " + second;
        try
        {
            switch (cell.OwningColumn)
            {
                case DataGridViewSubtitleColumn subtitle:
                    return Lines(text, Member(subtitle.SubtitleMember));

                case DataGridViewAvatarColumn avatar:
                    return Lines(avatar.TextMember.Length == 0 ? text : Member(avatar.TextMember), Member(avatar.SubTextMember));

                case DataGridViewMeterColumn meter:
                {
                    double value = GridVisualData.Number(cell.Value);
                    double max = GridVisualData.Number(GridVisualData.Member(visual, row, meter.MaximumMember), meter.Maximum);
                    return !meter.ShowText ? text
                        : meter.TextMember.Length > 0 ? Member(meter.TextMember)
                        : string.Format(CultureInfo.CurrentCulture, "{0:N1} / {1:N1}", value, max > 0 ? max : meter.Maximum);
                }

                case DataGridViewSparklineColumn sparkline:
                {
                    DataGridViewCellStyle style = cell.InheritedStyle;
                    (double[] values, _, _) = sparkline.Data(new GridVisualContext(visual, row, Rectangle.Empty, style, false, text, cell.Value, null!));
                    return string.Join(", ", values.Select(v => v.ToString(CultureInfo.CurrentCulture)));
                }

                case DataGridViewActionsColumn actions:
                    return string.Join(", ", actions.RowActions(row).Where(a => actions.IsActionEnabled(a, row)).Select(a => a.Text.Length > 0 ? a.Text : a.Name));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A member path that does not resolve: what the cell formats.
        }

        return formatted;
    }

    private Dictionary<string, object?> NTAutomationCellAction(int row, string column, string? action)
    {
        DataGridViewCell cell = NTAutomationCell(row, column);
        if (cell is not DataGridViewVisualCell visual || visual.VisualColumn is not IGridVisualColumn owner
            || cell.OwningColumn is DataGridViewMeterColumn or DataGridViewSparklineColumn or DataGridViewSubtitleColumn)
        {
            throw new NTAutomationException($"the column '{cell.OwningColumn?.Name}' has no cell actions (it is a {cell.OwningColumn?.GetType().Name})");
        }

        if (!Enabled)
        {
            throw new NTAutomationException($"the grid '{Name}' is disabled");
        }

        if (row == NewRowIndex)
        {
            throw new NTAutomationException("the new row has no cell actions");
        }

        string role;
        string? name = null;
        if (cell.OwningColumn is DataGridViewActionsColumn actions)
        {
            List<CardAction> all = actions.RowActions(row);
            if (all.Count == 0)
            {
                throw new NTAutomationException($"the column '{actions.Name}' has no actions" + (actions.Actions.Count > 0 ? $" in row {row}" : ""));
            }

            CardAction chosen = action is null or "default"
                ? all.FirstOrDefault(c => actions.IsActionEnabled(c, row)) ?? throw new NTAutomationException($"no action of the column '{actions.Name}' is enabled")
                : all.FirstOrDefault(c => c.Name.Length > 0 && c.Name.Equals(action, StringComparison.OrdinalIgnoreCase))
                    ?? all.FirstOrDefault(c => c.Text.Length > 0 && NTAutomation.Plain(c.Text).Equals(NTAutomation.Plain(action), StringComparison.OrdinalIgnoreCase))
                    ?? (int.TryParse(action, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) && index >= 0 && index < all.Count ? all[index] : null)
                    ?? throw new NTAutomationException($"the column '{actions.Name}' has no action '{action}' ({string.Join(", ", all.Select(c => c.Name.Length > 0 ? c.Name : c.Text))})");
            if (!actions.IsActionEnabled(chosen, row))
            {
                throw new NTAutomationException($"the action '{(chosen.Name.Length > 0 ? chosen.Name : chosen.Text)}' is disabled");
            }

            role = chosen.Key;
            name = chosen.Name.Length > 0 ? chosen.Name : chosen.Text;
        }
        else
        {
            role = (action ?? "default").ToLowerInvariant();
            name = role;
        }

        // A click makes the cell current first (the handler may read the current row).
        if (CurrentCell != cell && cell.Visible)
        {
            CurrentCell = cell;
        }

        if (!owner.Activate(visual, cell.RowIndex, role))
        {
            throw new NTAutomationException($"the cell {cell.OwningColumn?.Name} of row {cell.RowIndex} has no action '{name}'"
                + (cell.OwningColumn is DataGridViewChipColumn ? " (chip, or close when the chips are closable)" : cell.OwningColumn is DataGridViewAvatarColumn ? " (avatar)" : ""));
        }

        return new Dictionary<string, object?> { ["row"] = cell.RowIndex, ["column"] = cell.OwningColumn?.Name, ["action"] = name };
    }
}
