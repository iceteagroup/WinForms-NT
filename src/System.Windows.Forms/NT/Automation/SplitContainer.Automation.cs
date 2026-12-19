// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a split container and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class SplitContainer : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_automationPanel = NTAutomation.Parameter("panel", typeof(string), "The panel: 1 (Panel1) or 2 (Panel2).");

    private static readonly NTAutomationActions s_splitContainerActions = new(
        NTAutomationActions.Action<SplitContainer>("move_splitter", "Moves the splitter to a distance from the left (or top) edge, as a drag would end (SplitterMoved runs).",
            [NTAutomation.Parameter("distance", typeof(int), "The new SplitterDistance, in pixels.")], (s, a) =>
        {
            if (s.IsSplitterFixed)
            {
                throw new NTAutomationException("the splitter is fixed (IsSplitterFixed)");
            }

            if (s.Panel1Collapsed || s.Panel2Collapsed)
            {
                throw new NTAutomationException($"panel {(s.Panel1Collapsed ? 1 : 2)} is collapsed: there is no splitter to move (expand it first)");
            }

            s.SplitterDistance = NTAutomation.InRange(NTAutomation.Int(a, "distance"), s.Panel1MinSize, s.NTAutomationMaximumDistance, "the distance");
            return new Dictionary<string, object?> { ["distance"] = s.SplitterDistance };
        }),
        NTAutomationActions.Action<SplitContainer>("collapse", "Collapses a panel (the other one fills the container).", [s_automationPanel], (s, a) =>
        {
            bool first = NTAutomationPanel(NTAutomation.RequiredText(a, "panel"));
            if (first)
            {
                s.Panel1Collapsed = true;
            }
            else
            {
                s.Panel2Collapsed = true;
            }

            return s.NTAutomationState();
        }),
        NTAutomationActions.Action<SplitContainer>("expand", "Shows a collapsed panel again (none: both).",
            [NTAutomation.Parameter("panel", typeof(string), "The panel: 1 or 2 (none: both).", required: false)], (s, a) =>
        {
            string? panel = NTAutomation.Text(a, "panel");
            if (panel is null || NTAutomationPanel(panel))
            {
                s.Panel1Collapsed = false;
            }

            if (panel is null || !NTAutomationPanel(panel))
            {
                s.Panel2Collapsed = false;
            }

            return s.NTAutomationState();
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_splitContainerActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_splitContainerActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
        => NTAutomation.SingleRow(offset, limit, "SplitContainer",
            [
                ("SplitterDistance", SplitterDistance), ("Orientation", Orientation.ToString()), ("Panel1Collapsed", Panel1Collapsed),
                ("Panel2Collapsed", Panel2Collapsed), ("IsSplitterFixed", IsSplitterFixed),
            ],
            new()
            {
                ["panel1_min_size"] = Panel1MinSize,
                ["panel2_min_size"] = Panel2MinSize,
                ["splitter_width"] = SplitterWidth,
                ["maximum_distance"] = NTAutomationMaximumDistance,
            });

    /// <summary>The largest distance the user can drag the splitter to: Panel2 keeps its minimum size.</summary>
    private int NTAutomationMaximumDistance
        => (Orientation == Orientation.Vertical ? Width : Height) - Panel2MinSize - SplitterWidthInternal;

    /// <summary>Whether a panel argument names Panel1 (else Panel2).</summary>
    private static bool NTAutomationPanel(string panel) => panel.Trim().ToLowerInvariant() switch
    {
        "1" or "panel1" or "first" or "left" or "top" => true,
        "2" or "panel2" or "second" or "right" or "bottom" => false,
        _ => throw new NTAutomationException($"no panel '{panel}': 1 (Panel1) or 2 (Panel2)"),
    };

    private Dictionary<string, object?> NTAutomationState() => new()
    {
        ["panel1_collapsed"] = Panel1Collapsed,
        ["panel2_collapsed"] = Panel2Collapsed,
        ["distance"] = SplitterDistance,
    };
}
