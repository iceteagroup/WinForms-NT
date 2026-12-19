// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a chip group and read from it (docs/MCP.md, "Actions", "Reading data"):
// the actions of a segmented button (select, select_items), toggle, a real click on a chip or on its close button.
public partial class ChipGroup
{
    private static readonly NTAutomationActions s_chipGroupActions = new(
        s_automationSelect,
        s_automationSelectItems,
        NTAutomationActions.Action<ChipGroup>("toggle", "Selects a chip, or deselects it when it is selected (the others stay as they are with SelectionMode Multiple).",
            [s_automationSegment], (g, a) =>
        {
            int index = g.NTAutomationSegment(NTAutomation.Required(a, "item"), enabled: true);
            g.SetSelected(index, !g.IsSelected(g.Items[index]));
            return g.NTAutomationSelection();
        }),
        NTAutomationActions.Action<ChipGroup>("click_chip", "A real click on a chip: selects it (or toggles it) as the user does, and raises ItemClick.",
            [s_automationSegment], (g, a) => g.NTAutomationClickOption(NTAutomation.Required(a, "item"))),
        NTAutomationActions.Action<ChipGroup>("remove", "A real click on a chip's close button: removes the chip and raises ChipClosed (Closable must be true).",
            [s_automationSegment], (g, a) =>
        {
            Segment segment = g.Items[g.NTAutomationSegment(NTAutomation.Required(a, "item"), enabled: true)];
            if (!g.Closable)
            {
                throw new NTAutomationException($"the chips of '{g.Name}' cannot be removed (Closable is false)");
            }

            if (g.GetOptionControl(segment) is not ChipLabel chip)
            {
                throw new NTAutomationException($"the chip '{segment.Text}' is not shown");
            }

            NTAutomation.Click(chip, chip.CloseBounds, twice: false);
            return new Dictionary<string, object?> { ["removed"] = !g.Items.Contains(segment), ["text"] = segment.Text, ["count"] = g.Items.Count };
        }));

    private protected override NTAutomationActions NTAutomationActionTable => s_chipGroupActions;

    private protected override AutomationDataPage NTAutomationData(int offset, int limit)
    {
        Dictionary<string, object?> details = NTAutomationDetails("chips");
        details["closable"] = Closable;
        details["show_counts"] = ShowCounts;
        return NTAutomation.ListRows(["Text", "Value", "Count", "Selected", "Enabled"], Items.Count,
            i => [Items[i].Text, Items[i].Value, Items[i].Count, IsSelected(Items[i]), Items[i].Enabled], offset, limit, details);
    }

    private protected override Rectangle NTAutomationOptionArea(Control option)
    {
        Rectangle area = base.NTAutomationOptionArea(option);
        if (option is ChipLabel { CloseBounds: { IsEmpty: false } close })
        {
            area = RightToLeft == RightToLeft.Yes
                ? Rectangle.FromLTRB(Math.Max(area.Left, close.Right), area.Top, area.Right, area.Bottom)
                : Rectangle.FromLTRB(area.Left, area.Top, Math.Min(area.Right, close.Left), area.Bottom);
        }

        return area;
    }
}
