// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with an action card and read from it (docs/MCP.md, "Actions", "Reading data").
// The card draws its texts and command buttons itself: this is how an agent sees and presses them.
public partial class ActionCard : IAutomationActions, IAutomationData
{
    internal static readonly string[] s_automationColumns = ["Title", "Description", "Meta", "Badge", "BadgeTone", "IconTone", "Selected", "Actions"];

    internal static readonly AutomationActionParameter s_automationCardAction = NTAutomation.Parameter("command", typeof(object), "The card's command (one of its action buttons): its name, its text or its index.");

    private static readonly NTAutomationActions s_actionCardActions = new(
        NTAutomationActions.Action<ActionCard>("select", "Selects the card (or deselects it), as clicking a selectable card does.",
            [NTAutomation.Parameter("selected", typeof(bool), "false deselects the card (default: true).", required: false)], (c, a) =>
        {
            c.NTAutomationSelect(NTAutomation.Bool(a, "selected", true));
            return new Dictionary<string, object?> { ["selected"] = c.Selected };
        }),
        NTAutomationActions.Action<ActionCard>("click_card", "A real click on the card's header: raises Click (and toggles Selected when the card is selectable).", [],
            (c, a) => c.NTAutomationClickCard()),
        NTAutomationActions.Action<ActionCard>("click_action", "A real click on one of the card's command buttons (raises ActionClick).", [s_automationCardAction],
            (c, a) => c.NTAutomationClickAction(NTAutomation.Required(a, "command"))));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_actionCardActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_actionCardActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
        => NTAutomation.ListRows(s_automationColumns, 1, _ => NTAutomationRow(), offset, limit, new Dictionary<string, object?>
        {
            ["kind"] = "card",
            ["selectable"] = Selectable,
            ["actions"] = NTAutomationActionList(),
        });

    /// <summary>The row of the card as automation reads it (also the row of its record in an ActionCardList).</summary>
    internal object?[] NTAutomationRow()
        => [Title, Description, Meta, Badge, BadgeTone.ToString(), IconTone.ToString(), Selected, Actions.Count == 0 ? "" : string.Join(", ", Actions.Select(a => a.Text))];

    /// <summary>The card's commands: name, text, whether enabled and primary.</summary>
    internal Dictionary<string, object?>[] NTAutomationActionList()
        => [.. Actions.Select((a, i) => new Dictionary<string, object?> { ["index"] = i, ["name"] = a.Name, ["text"] = a.Text, ["enabled"] = IsActionEnabled(a) && IsActionVisible(a), ["primary"] = a.Primary })];

    internal void NTAutomationSelect(bool value)
    {
        if (!Selectable)
        {
            throw new NTAutomationException($"the card '{Title}' is not selectable (Selectable is false)");
        }

        Selected = value;
    }

    internal IReadOnlyDictionary<string, object?> NTAutomationClickCard()
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the card '{Title}' is disabled");
        }

        return NTAutomation.Click(this, GetHeaderBounds(), twice: false);
    }

    internal IReadOnlyDictionary<string, object?> NTAutomationClickAction(object action)
    {
        int index = action is string text && Actions.Select((a, i) => (a, i)).FirstOrDefault(x => string.Equals(x.a.Name, text, StringComparison.OrdinalIgnoreCase)) is { a: not null } named
            ? named.i
            : NTAutomation.ListItem(Actions.Count, i => Actions[i].Text, action, "command");
        CardAction command = Actions[index];
        if (!IsActionEnabled(command) || !IsActionVisible(command) || !Enabled)
        {
            throw new NTAutomationException($"the action '{command.Text}' of the card '{Title}' is disabled");
        }

        var result = new Dictionary<string, object?>(NTAutomation.Click(this, GetActionBounds(index), twice: false))
        {
            ["action"] = command.Name.Length > 0 ? command.Name : command.Text,
        };
        return result;
    }
}
