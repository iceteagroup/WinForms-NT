// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with an empty state and read from it (docs/MCP.md, "Actions", "Reading data"):
// what it says (the texts it shows, with the defaults of its Kind) and a real click on one of its action buttons.
public partial class EmptyState : IAutomationActions, IAutomationData
{
    private static readonly NTAutomationActions s_emptyStateActions = new(
        NTAutomationActions.Action<EmptyState>("click_action", "A real click on an action button: the primary one (ActionClick) or the secondary one (SecondaryActionClick).",
            [NTAutomation.Parameter("button", typeof(string), "primary (the default), secondary, or the button's text.", required: false)], (e, a) =>
        {
            string wanted = NTAutomation.Text(a, "button") ?? "primary";
            Button button = wanted.ToLowerInvariant() switch
            {
                "primary" or "action" or "0" => e.ActionButton,
                "secondary" or "1" => e.SecondaryActionButton,
                _ => new[] { e.ActionButton, e.SecondaryActionButton }.FirstOrDefault(b => b.Text.Length > 0 && NTAutomation.Plain(b.Text).Equals(NTAutomation.Plain(wanted), StringComparison.OrdinalIgnoreCase))
                    ?? throw new NTAutomationException($"no action '{wanted}' (the actions: {e.NTAutomationActionNames()})"),
            };

            if (button.Text.Length == 0)
            {
                throw new NTAutomationException($"the empty state '{e.Name}' has no {(ReferenceEquals(button, e.ActionButton) ? "primary" : "secondary")} action (the actions: {e.NTAutomationActionNames()})");
            }

            if (!button.Visible || !e.Enabled)
            {
                throw new NTAutomationException($"the action '{button.Text}' is not shown (the empty state is hidden or disabled)");
            }

            if (!button.Enabled)
            {
                throw new NTAutomationException($"the action '{button.Text}' is disabled (its command cannot be executed)");
            }

            return new Dictionary<string, object?>(NTAutomation.Click(button, button.ClientRectangle, twice: false)) { ["action"] = button.Text };
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_emptyStateActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_emptyStateActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
        => NTAutomation.ListRows(["Title", "Description", "Kind", "Action", "SecondaryAction", "Shown"], 1,
            _ => [ResolvedTitle, ResolvedDescription, Kind.ToString(), ActionText ?? "", SecondaryActionText ?? "", Visible], offset, limit,
            new Dictionary<string, object?> { ["kind"] = "empty_state", ["target"] = TargetControl?.Name });

    private string NTAutomationActionNames()
    {
        string[] names = [.. new[] { ActionText, SecondaryActionText }.Where(t => !string.IsNullOrEmpty(t)).Select(t => "'" + t + "'")];
        return names.Length == 0 ? "none" : string.Join(", ", names);
    }
}
