// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a timeline and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class Timeline : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_automationItem = NTAutomation.Parameter("item", typeof(object), "The entry: its index, or its title.");

    private static readonly NTAutomationActions s_timelineActions = new(
        NTAutomationActions.Action<Timeline>("click_item", "A real click on an entry's header (scrolled into view first): raises ItemClick.", [s_automationItem], (t, a) =>
        {
            TimelineItem item = t.Items[t.NTAutomationItem(NTAutomation.Required(a, "item"))];
            t.NTAutomationLayout();
            return new Dictionary<string, object?>(NTAutomation.ClickListPart(t, t._parts, t._scrollBar, item, $"the entry '{item.Title}'")) { ["title"] = item.Title };
        }),
        NTAutomationActions.Action<Timeline>("load_more", "A real click on the \"Load more\" button: raises LoadMore (HasMoreItems must be true).", [], (t, a) =>
        {
            if (!t.HasMoreItems)
            {
                throw new NTAutomationException($"the timeline '{t.Name}' has no \"Load more\" button (HasMoreItems is false)");
            }

            t.NTAutomationLayout();
            return NTAutomation.ClickListPart(t, t._parts, t._scrollBar, s_loadMoreKey, "the \"Load more\" button");
        }),
        NTAutomationActions.Action<Timeline>("scroll_to", "Scrolls an entry into view.", [s_automationItem], (t, a) =>
        {
            TimelineItem item = t.Items[t.NTAutomationItem(NTAutomation.Required(a, "item"))];
            t.NTAutomationLayout();
            WorkflowParts.Part part = t._parts.Find(item) ?? throw new NTAutomationException($"the entry '{item.Title}' is not shown");
            t._scrollBar.EnsureVisible(part.Bounds);
            return new Dictionary<string, object?> { ["title"] = item.Title, ["scroll"] = t._scrollBar.Value };
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_timelineActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_timelineActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
        => NTAutomation.ListRows(["Time", "Title", "Description", "Tone", "Tag", "Shown"], Items.Count, i =>
        [
            Items[i].Time?.ToString(TimeFormat, CultureInfo.CurrentCulture), Items[i].Title, Items[i].Description, Items[i].Tone.ToString(), Items[i].Tag, i < MaxItems,
        ], offset, limit, new Dictionary<string, object?>
        {
            ["kind"] = "timeline",
            ["max_items"] = MaxItems,
            ["has_more_items"] = HasMoreItems,
        });

    private int NTAutomationItem(object item)
    {
        int index = NTAutomation.ListItem(Items.Count, i => Items[i].Title, item, "entry");
        if (index >= MaxItems)
        {
            throw new NTAutomationException($"the entry '{Items[index].Title}' is not shown (MaxItems is {MaxItems})");
        }

        return index;
    }

    private void NTAutomationLayout()
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the timeline '{Name}' is disabled");
        }

        EnsureLayout();
    }
}
