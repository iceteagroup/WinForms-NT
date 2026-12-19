// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a list box and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class ListBox : IAutomationActions, IAutomationData
{
    private protected static readonly AutomationActionParameter s_automationItem = NTAutomation.Parameter("item", typeof(object), "The item: its index, or its text as displayed.");

    private protected static readonly NTAutomationActions s_listBoxActions = new(
        NTAutomationActions.Action<ListBox>("select", "Selects an item (the others are deselected).", [s_automationItem], (l, a) =>
        {
            l.SelectedIndex = l.NTAutomationItem(NTAutomation.Required(a, "item"));
            return new Dictionary<string, object?> { ["selected"] = l.SelectedIndex, ["text"] = l.Text };
        }),
        NTAutomationActions.Action<ListBox>("select_items", "Selects several items (the others are deselected).",
            [NTAutomation.Parameter("items", typeof(object[]), "The items: indexes or texts.")], (l, a) =>
        {
            List<int> indexes = [.. NTAutomation.List(a, "items").Select(l.NTAutomationItem)];
            if (l.SelectionMode is SelectionMode.One or SelectionMode.None && indexes.Count > 1)
            {
                throw new NTAutomationException($"the list box selects one item at a time (SelectionMode {l.SelectionMode})");
            }

            l.ClearSelected();
            foreach (int i in indexes)
            {
                l.SetSelected(i, true);
            }

            return new Dictionary<string, object?> { ["selected"] = l.SelectedIndices.Cast<int>().ToArray() };
        }),
        NTAutomationActions.Action<ListBox>("click_item", "A real click on an item (scrolled into view first).",
            [s_automationItem, NTAutomation.Parameter("double", typeof(bool), "A double click.", required: false)], (l, a) =>
        {
            int i = l.NTAutomationItem(NTAutomation.Required(a, "item"));
            if (i < l.TopIndex || l.GetItemRectangle(i).Bottom > l.ClientSize.Height)
            {
                l.TopIndex = i;
            }

            return NTAutomation.Click(l, l.GetItemRectangle(i), NTAutomation.Bool(a, "double", false));
        }));

    /// <summary>The actions of this kind of list box (a checked list box adds its own).</summary>
    private protected virtual NTAutomationActions NTAutomationActionTable => s_listBoxActions;

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => NTAutomationActionTable.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => NTAutomationActionTable.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => NTAutomationData(offset, limit);

    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options) => NTAutomationData(offset, limit);

    /// <summary>The items as displayed (DisplayMember, formatting), whether each is selected (and checked, in a checked list box).</summary>
    private protected virtual AutomationDataPage NTAutomationData(int offset, int limit)
    {
        var rows = new List<IReadOnlyList<object?>>();
        for (int i = Math.Max(0, offset); i < Math.Min(Items.Count, offset + limit); i++)
        {
            rows.Add([NTAutomation.Cell(GetItemText(Items[i])), GetSelected(i)]);
        }

        return new AutomationDataPage(["Text", "Selected"], rows, Items.Count)
        {
            Details = new Dictionary<string, object?> { ["kind"] = GetType().Name, ["selected_index"] = SelectedIndex, ["selection_mode"] = SelectionMode.ToString() },
        };
    }

    private protected int NTAutomationItem(object item) => NTAutomation.ItemIndex(Items.Count, i => GetItemText(Items[i]), item);
}
