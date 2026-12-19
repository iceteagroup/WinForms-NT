// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a list view and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class ListView : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_listViewItem = NTAutomation.Parameter("item", typeof(object), "The item: its index, or its text.");

    private static readonly NTAutomationActions s_listViewActions = new(
        NTAutomationActions.Action<ListView>("select", "Selects an item (the others are deselected), focuses it and scrolls it into view.", [s_listViewItem],
            (v, a) => v.NTAutomationSelect([v.NTAutomationItem(NTAutomation.Required(a, "item"))])),
        NTAutomationActions.Action<ListView>("select_items", "Selects several items (the others are deselected).",
            [NTAutomation.Parameter("items", typeof(object[]), "The items: indexes or texts.")], (v, a) => v.NTAutomationSelect([.. NTAutomation.List(a, "items").Select(v.NTAutomationItem)])),
        NTAutomationActions.Action<ListView>("check", "Checks or unchecks an item (with CheckBoxes).",
            [s_listViewItem, NTAutomation.Parameter("state", typeof(string), "checked (default) or unchecked.", required: false)], (v, a) =>
        {
            if (!v.CheckBoxes)
            {
                throw new NTAutomationException("the list view has no check boxes");
            }

            int i = v.NTAutomationItem(NTAutomation.Required(a, "item"));
            v.Items[i].Checked = NTAutomation.State(NTAutomation.Text(a, "state")) != CheckState.Unchecked;
            return new Dictionary<string, object?> { ["item"] = i, ["checked"] = v.Items[i].Checked };
        }),
        NTAutomationActions.Action<ListView>("click_item", "A real click on an item's text (scrolled into view first).",
            [s_listViewItem, NTAutomation.Parameter("double", typeof(bool), "A double click (ItemActivate).", required: false)], (v, a) =>
        {
            int i = v.NTAutomationItem(NTAutomation.Required(a, "item"));
            v.EnsureVisible(i);
            return NTAutomation.Click(v, v.GetItemRect(i, ItemBoundsPortion.Label), NTAutomation.Bool(a, "double", false));
        }),
        NTAutomationActions.Action<ListView>("ensure_visible", "Scrolls an item into view.", [s_listViewItem], (v, a) =>
        {
            v.EnsureVisible(v.NTAutomationItem(NTAutomation.Required(a, "item")));
            return null;
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_listViewActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_listViewActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>One row per item: the text of each column (the item's, then its sub-items'), then selected, checked and group.</summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        int columnCount = Math.Max(1, Columns.Count);
        List<int> shown = [.. Enumerable.Range(0, columnCount).Where(c => c >= Columns.Count || NTAutomation.Wanted(options.Columns, Columns[c].Name, Columns[c].Text, c))];
        var names = shown.Select(c => c < Columns.Count ? Columns[c].Text : "Text").ToList();
        names.Add("Selected");
        if (CheckBoxes)
        {
            names.Add("Checked");
        }

        bool grouped = ShowGroups && Groups.Count > 0;
        if (grouped)
        {
            names.Add("Group");
        }

        int count = VirtualMode ? VirtualListSize : Items.Count;
        var rows = new List<IReadOnlyList<object?>>();
        for (int i = Math.Max(0, offset); i < Math.Min(count, offset + limit); i++)
        {
            ListViewItem item = Items[i];
            var row = shown.Select(c => NTAutomation.Cell(c == 0 ? item.Text : c < item.SubItems.Count ? item.SubItems[c].Text : null)).ToList();
            row.Add(item.Selected);
            if (CheckBoxes)
            {
                row.Add(item.Checked);
            }

            if (grouped)
            {
                row.Add(item.Group?.Header);
            }

            rows.Add(row);
        }

        return new AutomationDataPage(names, rows, count)
        {
            Details = new Dictionary<string, object?> { ["kind"] = "list-view", ["view"] = View.ToString(), ["virtual"] = VirtualMode },
        };
    }

    private Dictionary<string, object?> NTAutomationSelect(List<int> indexes)
    {
        SelectedIndices.Clear();
        foreach (int i in indexes)
        {
            SelectedIndices.Add(i);
        }

        FocusedItem = Items[indexes[0]];
        EnsureVisible(indexes[0]);
        return new Dictionary<string, object?> { ["selected"] = SelectedIndices.Cast<int>().ToArray() };
    }

    private int NTAutomationItem(object item)
        => NTAutomation.ItemIndex(VirtualMode ? VirtualListSize : Items.Count, i => Items[i].Text, item);
}
