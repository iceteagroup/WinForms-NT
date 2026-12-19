// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a text box (docs/MCP.md, "Actions").
public abstract partial class TextBoxBase : IAutomationActions
{
    private static readonly NTAutomationActions s_textBoxActions = new(
        NTAutomationActions.Action<TextBoxBase>("type", "Focuses it and types text at the caret, as keys (key events, autocomplete, validation run).",
            [NTAutomation.Parameter("text", typeof(string), "The text.")], (t, a) => NTAutomation.Type(t, NTAutomation.RequiredText(a, "text"))),
        NTAutomationActions.Action<TextBoxBase>("select_text", "Selects part of the text.",
            [NTAutomation.Parameter("start", typeof(int), "Where the selection starts."), NTAutomation.Parameter("length", typeof(int), "How many characters (default: to the end).", required: false)], (t, a) =>
        {
            int start = NTAutomation.Int(a, "start");
            t.Select(start, a.ContainsKey("length") && a["length"] is not null ? NTAutomation.Int(a, "length") : t.TextLength - start);
            return new Dictionary<string, object?> { ["selected"] = t.SelectedText };
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_textBoxActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_textBoxActions.Invoke(this, action, arguments);
}
