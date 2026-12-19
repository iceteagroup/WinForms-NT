// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a segmented button and read from it (docs/MCP.md, "Actions", "Reading
// data"). A chip group is a segmented button too: it adds its own actions (toggle, remove) and the chips' counts.
public partial class SegmentedButton : IAutomationActions, IAutomationData
{
    private protected static readonly AutomationActionParameter s_automationSegment = NTAutomation.Parameter("item", typeof(object), "The option: its index, or its text.");

    private protected static readonly NTAutomationActions.Entry s_automationSelect = NTAutomationActions.Action<SegmentedButton>("select",
        "Selects an option (the others are deselected).", [s_automationSegment], (s, a) =>
    {
        int index = s.NTAutomationSegment(NTAutomation.Required(a, "item"), enabled: true);
        s.SelectedIndex = index;
        return s.NTAutomationSelection();
    });

    private protected static readonly NTAutomationActions.Entry s_automationSelectItems = NTAutomationActions.Action<SegmentedButton>("select_items",
        "Selects several options (the others are deselected); SelectionMode must be Multiple for more than one.",
        [NTAutomation.Parameter("items", typeof(object[]), "The options: indexes or texts.")], (s, a) =>
    {
        List<int> indexes = [.. NTAutomation.List(a, "items").Select(i => s.NTAutomationSegment(i, enabled: true)).Distinct()];
        if (s.SelectionMode == SegmentSelectionMode.One && indexes.Count > 1)
        {
            throw new NTAutomationException($"{s.GetType().Name} '{s.Name}' selects one option at a time (SelectionMode One)");
        }

        s.ReplaceSelection(indexes.Select(i => s.Items[i]));
        return s.NTAutomationSelection();
    });

    private static readonly NTAutomationActions s_segmentedButtonActions = new(
        s_automationSelect,
        s_automationSelectItems,
        NTAutomationActions.Action<SegmentedButton>("click_segment", "A real click on an option: selects it (or toggles it) as the user does, and raises ItemClick.",
            [s_automationSegment], (s, a) => s.NTAutomationClickOption(NTAutomation.Required(a, "item"))));

    /// <summary>The actions of this kind of segmented button (a chip group has its own).</summary>
    private protected virtual NTAutomationActions NTAutomationActionTable => s_segmentedButtonActions;

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => NTAutomationActionTable.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => NTAutomationActionTable.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => NTAutomationData(offset, limit);

    /// <summary>The options: text, value, whether selected and enabled (a chip group adds the counts).</summary>
    private protected virtual AutomationDataPage NTAutomationData(int offset, int limit)
        => NTAutomation.ListRows(["Text", "Value", "Selected", "Enabled"], Items.Count, i => [Items[i].Text, Items[i].Value, IsSelected(Items[i]), Items[i].Enabled], offset, limit,
            NTAutomationDetails("segments"));

    private protected Dictionary<string, object?> NTAutomationDetails(string kind) => new()
    {
        ["kind"] = kind,
        ["selected_index"] = SelectedIndex,
        ["selected_indices"] = SelectedIndices,
        ["selection_mode"] = SelectionMode.ToString(),
        ["allow_deselect"] = AllowDeselect,
    };

    private protected Dictionary<string, object?> NTAutomationSelection() => new()
    {
        ["selected"] = SelectedIndices,
        ["text"] = SelectedItems.Select(s => s.Text).ToArray(),
    };

    private protected int NTAutomationSegment(object item, bool enabled)
    {
        int index = NTAutomation.ListItem(Items.Count, i => Items[i].Text, item, "option");
        if (enabled && !Items[index].Enabled)
        {
            throw new NTAutomationException($"the option '{Items[index].Text}' is disabled");
        }

        return index;
    }

    private protected IReadOnlyDictionary<string, object?> NTAutomationClickOption(object item)
    {
        Segment segment = Items[NTAutomationSegment(item, enabled: true)];
        if (!Enabled)
        {
            throw new NTAutomationException($"{GetType().Name} '{Name}' is disabled");
        }

        Control option = GetOptionControl(segment) ?? throw new NTAutomationException($"the option '{segment.Text}' is not shown");
        return new Dictionary<string, object?>(NTAutomation.Click(option, NTAutomationOptionArea(option), twice: false))
        {
            ["selected"] = SelectedIndices,
        };
    }

    /// <summary>Where a click on an option lands (a chip leaves out its close button).</summary>
    private protected virtual Rectangle NTAutomationOptionArea(Control option) => Rectangle.Intersect(option.ClientRectangle, ClientRectangle with { Location = new Point(-option.Left, -option.Top) });
}
