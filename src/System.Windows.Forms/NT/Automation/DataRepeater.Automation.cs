// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a data repeater and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class DataRepeater : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_repeaterIndex = NTAutomation.Parameter("index", typeof(int), "The item's index.");

    private static readonly NTAutomationActions s_dataRepeaterActions = new(
        NTAutomationActions.Action<DataRepeater>("select_item", "Makes an item the current one (and scrolls to it).", [s_repeaterIndex], (r, a) =>
        {
            r.CurrentItemIndex = NTAutomation.Int(a, "index");
            return new Dictionary<string, object?> { ["current"] = r.CurrentItemIndex };
        }),
        NTAutomationActions.Action<DataRepeater>("scroll_to", "Scrolls an item into view (it becomes the current one).", [s_repeaterIndex], (r, a) =>
        {
            r.CurrentItemIndex = NTAutomation.Int(a, "index");
            return new Dictionary<string, object?> { ["first_displayed"] = r.FirstDisplayedItemIndex };
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_dataRepeaterActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_dataRepeaterActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>
    ///  The rows of the data source (bound mode), and the items on screen with what each of their named controls shows
    ///  (in Details, "displayed"; the only data of virtual mode).
    /// </summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        CurrencyManager? manager = VirtualMode ? null : NTAutomation.Manager(this, DataSource, DataMember);
        AutomationDataPage page = manager is not null
            ? NTAutomation.ListPage(manager.List, manager.GetItemProperties(), offset, limit, options, "repeater")
            : new AutomationDataPage([], [], ItemCount) { Details = new Dictionary<string, object?> { ["kind"] = "repeater" } };

        var details = new Dictionary<string, object?>(page.Details ?? new Dictionary<string, object?>())
        {
            ["item_count"] = ItemCount,
            ["current_index"] = CurrentItemIndex,
            ["first_displayed"] = FirstDisplayedItemIndex,
            ["virtual"] = VirtualMode,
            ["displayed"] = DisplayedItems.Select(item =>
            {
                var controls = new Dictionary<string, object?>();
                Collect(item, controls);
                return new Dictionary<string, object?> { ["index"] = item.ItemIndex, ["current"] = item.IsCurrent, ["controls"] = controls };
            }).ToArray(),
        };

        return page with { Details = details };

        static void Collect(Control parent, Dictionary<string, object?> controls)
        {
            foreach (Control child in parent.Controls)
            {
                if (child.Controls.Count > 0)
                {
                    Collect(child, controls);
                }
                else if (child.Name.Length > 0 && !controls.ContainsKey(child.Name))
                {
                    controls[child.Name] = child is CheckBox box ? box.Checked : NTAutomation.Cell(child.Text);
                }
            }
        }
    }
}
