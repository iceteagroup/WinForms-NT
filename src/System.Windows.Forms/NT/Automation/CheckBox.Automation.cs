// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a check box and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class CheckBox : IAutomationActions, IAutomationData
{
    private static readonly NTAutomationActions s_checkBoxActions = new(
        NTAutomationActions.Action<CheckBox>("check", "Checks or unchecks it (CheckedChanged, CheckStateChanged run); indeterminate needs ThreeState.",
            [NTAutomation.s_stateParameter], (c, a) => c.NTAutomationSetState(NTAutomation.State(NTAutomation.Text(a, "state")))),
        NTAutomationActions.Action<CheckBox>("toggle", "Moves to the next state as a click would: unchecked, checked, then indeterminate when ThreeState.", [], (c, a) =>
            c.NTAutomationSetState(c.CheckState switch
            {
                CheckState.Unchecked => CheckState.Checked,
                CheckState.Checked => c.ThreeState ? CheckState.Indeterminate : CheckState.Unchecked,
                _ => CheckState.Unchecked,
            })));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_checkBoxActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_checkBoxActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
        => NTAutomation.SingleRow(offset, limit, "CheckBox", [("Text", Text), ("Checked", Checked), ("CheckState", CheckState.ToString())],
            new() { ["three_state"] = ThreeState, ["auto_check"] = AutoCheck, ["enabled"] = Enabled });

    /// <summary>Sets the state as the user's click ends up (the events run); what the user could not do fails.</summary>
    private Dictionary<string, object?> NTAutomationSetState(CheckState state)
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the check box '{NTAutomation.Plain(Text)}' is disabled");
        }

        if (state == CheckState.Indeterminate && !ThreeState)
        {
            throw new NTAutomationException($"the check box '{NTAutomation.Plain(Text)}' has two states (ThreeState is false): checked or unchecked");
        }

        CheckState = state;
        return new Dictionary<string, object?> { ["checked"] = Checked, ["state"] = CheckState.ToString() };
    }
}
