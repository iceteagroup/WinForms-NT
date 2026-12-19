// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a radio button and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class RadioButton : IAutomationActions, IAutomationData
{
    private static readonly NTAutomationActions s_radioButtonActions = new(
        NTAutomationActions.Action<RadioButton>("check", "Checks it (with AutoCheck, the others of its group are unchecked), or unchecks it.",
            [NTAutomation.Parameter("state", typeof(string), "checked (default) or unchecked.", required: false)], (r, a) =>
            r.NTAutomationSetChecked(NTAutomation.State(NTAutomation.Text(a, "state")) switch
            {
                CheckState.Checked => true,
                CheckState.Unchecked => false,
                _ => throw new NTAutomationException("a radio button is checked or unchecked, never indeterminate"),
            })),
        NTAutomationActions.Action<RadioButton>("toggle", "Checks it if it is unchecked, else unchecks it.", [], (r, a) => r.NTAutomationSetChecked(!r.Checked)));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_radioButtonActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_radioButtonActions.Invoke(this, action, arguments);

    /// <summary>The radio button; the details name the radio buttons of its group (its container) and the one checked, as the user sees them together.</summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit)
        => NTAutomation.SingleRow(offset, limit, "RadioButton", [("Text", Text), ("Checked", Checked)], new()
        {
            ["auto_check"] = AutoCheck,
            ["enabled"] = Enabled,
            ["group"] = Parent?.Controls.OfType<RadioButton>().Select(r => NTAutomation.Plain(r.Text)).ToArray(),
            ["group_checked"] = Parent?.Controls.OfType<RadioButton>().FirstOrDefault(r => r.Checked) is { } on ? NTAutomation.Plain(on.Text) : null,
        });

    private Dictionary<string, object?> NTAutomationSetChecked(bool value)
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the radio button '{NTAutomation.Plain(Text)}' is disabled");
        }

        Checked = value;
        return new Dictionary<string, object?> { ["checked"] = Checked };
    }
}
