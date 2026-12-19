// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: a checked list box adds checking items to the list box's automation (docs/MCP.md, "Actions").
public partial class CheckedListBox
{
    private static readonly NTAutomationActions s_checkedListBoxActions = s_listBoxActions.With(
        NTAutomationActions.Action<CheckedListBox>("check", "Checks or unchecks an item.",
            [s_automationItem, NTAutomation.Parameter("state", typeof(string), "checked (default), unchecked or indeterminate.", required: false)], (l, a) =>
        {
            int i = l.NTAutomationItem(NTAutomation.Required(a, "item"));
            l.SetItemCheckState(i, NTAutomation.State(NTAutomation.Text(a, "state")));
            return new Dictionary<string, object?> { ["item"] = i, ["state"] = l.GetItemCheckState(i).ToString() };
        }));

    private protected override NTAutomationActions NTAutomationActionTable => s_checkedListBoxActions;

    private protected override AutomationDataPage NTAutomationData(int offset, int limit)
    {
        var rows = new List<IReadOnlyList<object?>>();
        for (int i = Math.Max(0, offset); i < Math.Min(Items.Count, offset + limit); i++)
        {
            rows.Add([NTAutomation.Cell(GetItemText(Items[i])), GetSelected(i), GetItemCheckState(i).ToString()]);
        }

        return new AutomationDataPage(["Text", "Selected", "Check"], rows, Items.Count)
        {
            Details = new Dictionary<string, object?> { ["kind"] = "CheckedListBox", ["selected_index"] = SelectedIndex },
        };
    }
}
