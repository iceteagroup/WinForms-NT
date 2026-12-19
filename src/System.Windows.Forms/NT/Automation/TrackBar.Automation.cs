// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a track bar and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class TrackBar : IAutomationActions, IAutomationData
{
    private static readonly NTAutomationActions s_trackBarActions = new(
        NTAutomationActions.Action<TrackBar>("set_value", "Moves the thumb to a value, as a drag would (Scroll, ValueChanged run); out of Minimum..Maximum it fails.",
            [NTAutomation.Parameter("value", typeof(int), "The value.")],
            (t, a) => t.NTAutomationMoveTo(NTAutomation.InRange(NTAutomation.Int(a, "value"), t.Minimum, t.Maximum, "the value"), TB_THUMBTRACK)),
        NTAutomationActions.Action<TrackBar>("step_up", "Raises the value by SmallChange (at most Maximum), as an arrow key would.", [],
            (t, a) => t.NTAutomationMoveTo(Math.Min(t.Value + t.SmallChange, t.Maximum), TB_LINEDOWN)),
        NTAutomationActions.Action<TrackBar>("step_down", "Lowers the value by SmallChange (at least Minimum), as an arrow key would.", [],
            (t, a) => t.NTAutomationMoveTo(Math.Max(t.Value - t.SmallChange, t.Minimum), TB_LINEUP)),
        NTAutomationActions.Action<TrackBar>("page_up", "Raises the value by LargeChange (at most Maximum), as Page Down or a click in the channel would.", [],
            (t, a) => t.NTAutomationMoveTo(Math.Min(t.Value + t.LargeChange, t.Maximum), TB_PAGEDOWN)),
        NTAutomationActions.Action<TrackBar>("page_down", "Lowers the value by LargeChange (at least Minimum), as Page Up or a click in the channel would.", [],
            (t, a) => t.NTAutomationMoveTo(Math.Max(t.Value - t.LargeChange, t.Minimum), TB_PAGEUP)));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_trackBarActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_trackBarActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
        => NTAutomation.SingleRow(offset, limit, "TrackBar",
            [("Value", Value), ("Minimum", Minimum), ("Maximum", Maximum), ("SmallChange", SmallChange), ("LargeChange", LargeChange)],
            new() { ["orientation"] = Orientation.ToString(), ["tick_frequency"] = TickFrequency, ["enabled"] = Enabled });

    /// <summary>
    ///  Moves the thumb through the path of the user's input (the position of the native control, reflected when it is
    ///  vertical or right to left, then its notification), so that Scroll runs before ValueChanged as it does for the user.
    /// </summary>
    private Dictionary<string, object?> NTAutomationMoveTo(int value, int code)
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the track bar '{Name}' is disabled");
        }

        if (!IsHandleCreated)
        {
            if (value != Value)
            {
                Value = value;
                OnScroll(EventArgs.Empty);
            }
        }
        else
        {
            bool reflected = _orientation == Orientation.Vertical || (_orientation == Orientation.Horizontal && RightToLeft == RightToLeft.Yes && !IsMirrored);
            NTMoveTo(reflected ? Minimum + Maximum - value : value, code);
            NTNotifyScroll(TB_ENDTRACK);
        }

        return new Dictionary<string, object?> { ["value"] = Value };
    }
}
