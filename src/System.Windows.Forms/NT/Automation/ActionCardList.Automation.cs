// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with an action card list and read from it (docs/MCP.md, "Actions", "Reading
// data"). Only a window of cards exists at a time: the data reads every record through the display members, and the
// actions scroll a card into view (which creates it) before they act on it.
public partial class ActionCardList : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_automationCard = NTAutomation.Parameter("card", typeof(object), "The card: its index, or its title.");

    private static readonly NTAutomationActions s_actionCardListActions = new(
        NTAutomationActions.Action<ActionCardList>("select", "Scrolls a card into view and focuses it; a selectable card is selected (or deselected).",
            [s_automationCard, NTAutomation.Parameter("selected", typeof(bool), "false deselects a selectable card (default: true).", required: false)], (l, a) =>
        {
            int index = l.NTAutomationCardIndex(NTAutomation.Required(a, "card"));
            ActionCard card = l.NTAutomationShowCard(index);
            if (card.Selectable)
            {
                card.Selected = NTAutomation.Bool(a, "selected", true);
            }

            card.Focus();
            return new Dictionary<string, object?> { ["index"] = index, ["title"] = card.Title, ["selected"] = card.Selected, ["selectable"] = card.Selectable };
        }),
        NTAutomationActions.Action<ActionCardList>("click_card", "A real click on a card's header (scrolled into view first): raises ItemClick and the card's Click.", [s_automationCard], (l, a) =>
        {
            int index = l.NTAutomationCardIndex(NTAutomation.Required(a, "card"));
            return new Dictionary<string, object?>(l.NTAutomationShowCard(index).NTAutomationClickCard()) { ["index"] = index };
        }),
        NTAutomationActions.Action<ActionCardList>("click_action", "A real click on a command button of a card (scrolled into view first): raises the card's ActionClick.",
            [s_automationCard, ActionCard.s_automationCardAction], (l, a) =>
        {
            int index = l.NTAutomationCardIndex(NTAutomation.Required(a, "card"));
            ActionCard card = l.NTAutomationShowCard(index);
            if (card.Actions.Count == 0)
            {
                throw new NTAutomationException($"the card '{card.Title}' has no actions");
            }

            return new Dictionary<string, object?>(card.NTAutomationClickAction(NTAutomation.Required(a, "command"))) { ["index"] = index };
        }),
        NTAutomationActions.Action<ActionCardList>("scroll_to", "Scrolls a card into view.", [s_automationCard], (l, a) =>
        {
            int index = l.NTAutomationCardIndex(NTAutomation.Required(a, "card"));
            l.NTAutomationShowCard(index);
            return new Dictionary<string, object?> { ["index"] = index, ["first_visible"] = l.ScrollOffset / l.Stride };
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_actionCardListActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_actionCardListActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
    {
        int visible = Stride <= 0 ? 0 : Math.Max(1, (ClientSize.Height + ItemSpacing) / Stride);
        return NTAutomation.ListRows(ActionCard.s_automationColumns, ItemCount, i => GetCard(i)?.NTAutomationRow() ?? NTAutomationRecordRow(i), offset, limit, new Dictionary<string, object?>
        {
            ["kind"] = "cards",
            ["item_count"] = ItemCount,
            ["first_visible"] = Stride <= 0 ? 0 : ScrollOffset / Stride,
            ["visible"] = Math.Min(visible, ItemCount),
            ["materialized"] = cards.Count == 0 ? null : new Dictionary<string, object?> { ["first"] = cards.Keys.Min(), ["last"] = cards.Keys.Max() },
            ["note"] = "Actions are known for the cards that exist (those near the visible ones); a card's actions appear once it is scrolled to.",
        });
    }

    /// <summary>What the card of a record that has no card now would show (the display members, as MapCard maps them).</summary>
    private object?[] NTAutomationRecordRow(int index)
    {
        object? record = boundList[index];
        if (record is null)
        {
            return [null, null, null, null, null, null, false, null];
        }

        PropertyDescriptorCollection properties = TypeDescriptor.GetProperties(record);
        string? Read(string name, string conventional)
        {
            object? value = properties.Find(string.IsNullOrEmpty(name) ? conventional : name, true)?.GetValue(record);
            return value is null or DBNull ? null : Convert.ToString(value, CultureInfo.CurrentCulture);
        }

        return
        [
            Read(DisplayMembers.Title, "Title") ?? "", Read(DisplayMembers.Description, "Description") ?? "", Read(DisplayMembers.Meta, "Meta") ?? "",
            Read(DisplayMembers.Badge, "Badge") ?? "", Read(DisplayMembers.BadgeTone, "BadgeTone") ?? nameof(ActionCardTone.Neutral),
            Read(DisplayMembers.IconTone, "IconTone") ?? nameof(ActionCardTone.Primary), false, null,
        ];
    }

    private int NTAutomationCardIndex(object card)
        => NTAutomation.ListItem(ItemCount, i => GetCard(i)?.Title ?? (string?)NTAutomationRecordRow(i)[0], card, "card");

    /// <summary>Scrolls the card of a record into view (the list creates it) and returns it.</summary>
    private ActionCard NTAutomationShowCard(int index)
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the list '{Name}' is disabled");
        }

        _scrollBar.EnsureVisible(new Rectangle(0, index * Stride, 1, ItemHeight));
        RequestRange();
        PositionCards();
        return GetCard(index) ?? throw new NTAutomationException($"the card {index} could not be shown (the list is too small or hidden)");
    }
}
