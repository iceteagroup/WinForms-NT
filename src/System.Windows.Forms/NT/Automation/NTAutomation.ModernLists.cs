// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// What the automation of the modern lists and boards shares (ActionCardList, KanbanBoard, ChipGroup, SegmentedButton,
// Stepper, Timeline, ApprovalTrail, AvatarGroup, EmptyState): pages of rows built from an item count, real clicks on a
// painted part (WorkflowParts) of a control that scrolls its content.
internal static partial class NTAutomation
{
    /// <summary>A page of rows built one item at a time: <paramref name="row"/> gives the cells of the item at an index.</summary>
    internal static AutomationDataPage ListRows(string[] columns, int count, Func<int, object?[]> row, int offset, int limit, Dictionary<string, object?> details)
    {
        var rows = new List<IReadOnlyList<object?>>();
        for (int i = Math.Max(0, offset); i < Math.Min(count, offset + limit); i++)
        {
            rows.Add([.. row(i).Select(Cell)]);
        }

        return new AutomationDataPage(columns, rows, count) { Details = details };
    }

    /// <summary>
    ///  A real click on a painted part of a control (its header, a button), after scrolling it into view.
    ///  The parts' bounds are content coordinates: the client area shows them from the parts' scroll offset.
    /// </summary>
    internal static IReadOnlyDictionary<string, object?> ClickListPart(Control control, WorkflowParts parts, WorkflowScrollBar? scrollBar, object key, string what, bool twice = false)
    {
        WorkflowParts.Part part = parts.Find(key) ?? throw new NTAutomationException($"{what} is not shown");
        if (!part.Enabled)
        {
            throw new NTAutomationException($"{what} is disabled");
        }

        scrollBar?.EnsureVisible(part.Bounds);
        Rectangle area = part.Bounds;
        area.Y -= parts.ScrollOffset;
        return Click(control, area, twice);
    }

    /// <summary>An item of a list by index (a number) or by its text (the mnemonic '&amp;' and case ignored when no exact match).</summary>
    internal static int ListItem(int count, Func<int, string?> text, object item, string kind)
    {
        try
        {
            return ItemIndex(count, text, item);
        }
        catch (NTAutomationException) when (item is string wanted)
        {
            for (int i = 0; i < count; i++)
            {
                if (string.Equals(Plain(text(i)), Plain(wanted), StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            throw new NTAutomationException($"no {kind} '{wanted}' ({count} {kind}s{(count == 0 ? "" : ": " + string.Join(", ", Enumerable.Range(0, Math.Min(count, 10)).Select(i => "'" + text(i) + "'")) + (count > 10 ? "..." : ""))})");
        }
    }
}
