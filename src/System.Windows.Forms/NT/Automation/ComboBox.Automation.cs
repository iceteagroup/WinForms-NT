// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a combo box and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class ComboBox : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_comboItem = NTAutomation.Parameter("item", typeof(object), "The item: its index, or its text as displayed.");

    private static readonly NTAutomationActions s_comboBoxActions = new(
        NTAutomationActions.Action<ComboBox>("select", "Selects an item.", [s_comboItem], (c, a) => c.NTAutomationSelect(NTAutomation.Required(a, "item"))),
        NTAutomationActions.Action<ComboBox>("click_item", "Opens the list and chooses an item, as a click there would.", [s_comboItem], (c, a) =>
        {
            int i = c.NTAutomationItem(NTAutomation.Required(a, "item"));
            c.DroppedDown = true;
            c.SelectedIndex = i;
            c.DroppedDown = false;
            return new Dictionary<string, object?> { ["selected"] = i, ["text"] = c.Text };
        }),
        NTAutomationActions.Action<ComboBox>("expand", "Opens the drop-down list.", [], (c, a) =>
        {
            c.DroppedDown = true;
            return null;
        }),
        NTAutomationActions.Action<ComboBox>("collapse", "Closes the drop-down list.", [], (c, a) =>
        {
            c.DroppedDown = false;
            return null;
        }),
        NTAutomationActions.Action<ComboBox>("type", "Focuses it and types text, as keys (autocomplete runs); not in a drop-down list style.",
            [NTAutomation.Parameter("text", typeof(string), "The text.")], (c, a) =>
        {
            if (c.DropDownStyle == ComboBoxStyle.DropDownList)
            {
                throw new NTAutomationException("the combo box only chooses from its list (DropDownList): use select");
            }

            return NTAutomation.Type(c, NTAutomation.RequiredText(a, "text"));
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_comboBoxActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_comboBoxActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
    {
        var rows = new List<IReadOnlyList<object?>>();
        for (int i = Math.Max(0, offset); i < Math.Min(Items.Count, offset + limit); i++)
        {
            rows.Add([NTAutomation.Cell(GetItemText(Items[i])), i == SelectedIndex]);
        }

        return new AutomationDataPage(["Text", "Selected"], rows, Items.Count)
        {
            Details = new Dictionary<string, object?> { ["kind"] = "ComboBox", ["selected_index"] = SelectedIndex, ["text"] = Text, ["style"] = DropDownStyle.ToString() },
        };
    }

    private Dictionary<string, object?> NTAutomationSelect(object item)
    {
        SelectedIndex = NTAutomationItem(item);
        return new Dictionary<string, object?> { ["selected"] = SelectedIndex, ["text"] = Text };
    }

    private int NTAutomationItem(object item) => NTAutomation.ItemIndex(Items.Count, i => GetItemText(Items[i]), item);
}
