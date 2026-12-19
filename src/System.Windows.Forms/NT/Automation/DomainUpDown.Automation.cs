// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: a domain up-down adds choosing an item, and its items as data (docs/MCP.md, "Actions", "Reading data").
public partial class DomainUpDown : IAutomationData
{
    private static readonly NTAutomationActions s_domainUpDownActions = s_upDownActions.With(
        NTAutomationActions.Action<DomainUpDown>("select", "Selects an item.",
            [NTAutomation.Parameter("item", typeof(object), "The item: its index or its text.")], (d, a) =>
        {
            d.SelectedIndex = NTAutomation.ItemIndex(d.Items.Count, i => d.Items[i]?.ToString(), NTAutomation.Required(a, "item"));
            return new Dictionary<string, object?> { ["selected"] = d.SelectedIndex, ["text"] = d.Text };
        }));

    private protected override NTAutomationActions NTAutomationActionTable => s_domainUpDownActions;

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
    {
        var rows = new List<IReadOnlyList<object?>>();
        for (int i = Math.Max(0, offset); i < Math.Min(Items.Count, offset + limit); i++)
        {
            rows.Add([NTAutomation.Cell(Items[i]?.ToString()), i == SelectedIndex]);
        }

        return new AutomationDataPage(["Text", "Selected"], rows, Items.Count)
        {
            Details = new Dictionary<string, object?> { ["kind"] = "DomainUpDown", ["selected_index"] = SelectedIndex },
        };
    }
}
