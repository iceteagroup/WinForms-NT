// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a scroll bar (HScrollBar, VScrollBar) and read from it (docs/MCP.md, "Actions", "Reading data").
public abstract partial class ScrollBar : IAutomationActions, IAutomationData
{
    private static readonly NTAutomationActions s_scrollBarActions = new(
        NTAutomationActions.Action<ScrollBar>("set_value", "Moves the thumb to a value, as a drag would (Scroll, ValueChanged run); the user reaches Minimum..Maximum - LargeChange + 1, out of it it fails.",
            [NTAutomation.Parameter("value", typeof(int), "The value.")], (s, a) =>
        {
            int value = NTAutomation.InRange(NTAutomation.Int(a, "value"), s.Minimum, s.NTAutomationLastValue, "the value");
            s.NTAutomationEnabled();
            s.NTScrollTo(s.RightToLeft == RightToLeft.Yes ? s.ReflectPosition(value) : value);
            return new Dictionary<string, object?> { ["value"] = s.Value };
        }),
        NTAutomationActions.Action<ScrollBar>("step_up", "Raises the value by SmallChange, as a click on an arrow would.", [], (s, a) => s.NTAutomationScroll(ScrollEventType.SmallIncrement)),
        NTAutomationActions.Action<ScrollBar>("step_down", "Lowers the value by SmallChange, as a click on an arrow would.", [], (s, a) => s.NTAutomationScroll(ScrollEventType.SmallDecrement)),
        NTAutomationActions.Action<ScrollBar>("page_up", "Raises the value by LargeChange, as a click in the track would.", [], (s, a) => s.NTAutomationScroll(ScrollEventType.LargeIncrement)),
        NTAutomationActions.Action<ScrollBar>("page_down", "Lowers the value by LargeChange, as a click in the track would.", [], (s, a) => s.NTAutomationScroll(ScrollEventType.LargeDecrement)));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_scrollBarActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_scrollBarActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
        => NTAutomation.SingleRow(offset, limit, GetType().Name,
            [("Value", Value), ("Minimum", Minimum), ("Maximum", Maximum), ("SmallChange", SmallChange), ("LargeChange", LargeChange)],
            new() { ["last_value"] = NTAutomationLastValue, ["enabled"] = Enabled });

    /// <summary>The largest value the user can scroll to: the thumb, LargeChange long, ends at Maximum.</summary>
    private int NTAutomationLastValue => Math.Max(Minimum, Maximum - LargeChange + 1);

    private void NTAutomationEnabled()
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the scroll bar '{Name}' is disabled");
        }
    }

    /// <summary>
    ///  Scrolls as the arrows and the track do (Scroll then ValueChanged, the scroll's end). The right to left layout
    ///  swaps the directions of the user's input (DoScroll), so they are swapped here first: the action names the value's direction.
    /// </summary>
    private Dictionary<string, object?> NTAutomationScroll(ScrollEventType type)
    {
        NTAutomationEnabled();
        if (RightToLeft == RightToLeft.Yes)
        {
            type = type switch
            {
                ScrollEventType.SmallIncrement => ScrollEventType.SmallDecrement,
                ScrollEventType.SmallDecrement => ScrollEventType.SmallIncrement,
                ScrollEventType.LargeIncrement => ScrollEventType.LargeDecrement,
                _ => ScrollEventType.LargeIncrement,
            };
        }

        DoScroll(type);
        DoScroll(ScrollEventType.EndScroll);
        return new Dictionary<string, object?> { ["value"] = Value };
    }
}
