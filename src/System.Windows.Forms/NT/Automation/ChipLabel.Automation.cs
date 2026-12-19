// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a chip and read from it (docs/MCP.md, "Actions", "Reading data"). A click
// on the chip is the input action "click"; its close button is painted, so it has its own action.
public partial class ChipLabel : IAutomationActions, IAutomationData
{
    private static readonly NTAutomationActions s_chipLabelActions = new(
        NTAutomationActions.Action<ChipLabel>("select", "Selects the chip (or deselects it), as clicking a selectable chip does.",
            [NTAutomation.Parameter("selected", typeof(bool), "false deselects the chip (default: true).", required: false)], (c, a) =>
        {
            if (!c.Selectable)
            {
                throw new NTAutomationException($"the chip '{c.Text}' is not selectable (Selectable is false)");
            }

            if (!c.Enabled)
            {
                throw new NTAutomationException($"the chip '{c.Text}' is disabled");
            }

            c.Selected = NTAutomation.Bool(a, "selected", true);
            return new Dictionary<string, object?> { ["selected"] = c.Selected };
        }),
        NTAutomationActions.Action<ChipLabel>("close", "A real click on the chip's close button (raises CloseClick; Closable must be true).", [], (c, a) =>
        {
            if (!c.Closable)
            {
                throw new NTAutomationException($"the chip '{c.Text}' has no close button (Closable is false)");
            }

            return NTAutomation.Click(c, c.CloseBounds, twice: false);
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_chipLabelActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_chipLabelActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
        => NTAutomation.ListRows(["Text", "Selected", "Selectable", "Closable", "Tone", "Variant", "Enabled"], 1,
            _ => [Text, Selected, Selectable, Closable, Tone.ToString(), Variant.ToString(), Enabled], offset, limit, new Dictionary<string, object?> { ["kind"] = "chip" });
}
