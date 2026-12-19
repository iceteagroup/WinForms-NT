// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a (docked) splitter and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class Splitter : IAutomationActions, IAutomationData
{
    private static readonly NTAutomationActions s_splitterActions = new(
        NTAutomationActions.Action<Splitter>("move_splitter", "Resizes the control the splitter is docked against, as a drag would end (SplitterMoved runs).",
            [NTAutomation.Parameter("distance", typeof(int), "The new size of that control (SplitPosition), in pixels.")], (s, a) =>
        {
            int distance = NTAutomation.Int(a, "distance");
            SplitData bounds = s.CalcSplitBounds();
            if (bounds._target is null)
            {
                throw new NTAutomationException("the splitter resizes no control (it must be docked next to one)");
            }

            s.SplitPosition = NTAutomation.InRange(distance, s._minSize, Math.Max(s._minSize, s._maxSize), "the distance");
            return new Dictionary<string, object?> { ["distance"] = s.SplitPosition };
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_splitterActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_splitterActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
        => NTAutomation.SingleRow(offset, limit, "Splitter", [("SplitPosition", SplitPosition), ("MinSize", MinSize), ("MinExtra", MinExtra), ("Dock", Dock.ToString())]);
}
