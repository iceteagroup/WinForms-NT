// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with an up-down control (docs/MCP.md, "Actions").
public abstract partial class UpDownBase : IAutomationActions
{
    private protected static readonly NTAutomationActions s_upDownActions = new(
        NTAutomationActions.Action<UpDownBase>("type", "Focuses it and types text, as keys (the value is validated when it loses the focus).",
            [NTAutomation.Parameter("text", typeof(string), "The text.")], (u, a) => NTAutomation.Type(u, NTAutomation.RequiredText(a, "text"))),
        NTAutomationActions.Action<UpDownBase>("up", "The up button, as a click on it.", [], (u, a) =>
        {
            u.UpButton();
            return new Dictionary<string, object?> { ["text"] = u.Text };
        }),
        NTAutomationActions.Action<UpDownBase>("down", "The down button, as a click on it.", [], (u, a) =>
        {
            u.DownButton();
            return new Dictionary<string, object?> { ["text"] = u.Text };
        }));

    private protected virtual NTAutomationActions NTAutomationActionTable => s_upDownActions;

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => NTAutomationActionTable.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => NTAutomationActionTable.Invoke(this, action, arguments);
}
