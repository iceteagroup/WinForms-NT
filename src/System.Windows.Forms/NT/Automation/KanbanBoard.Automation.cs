// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a kanban board and read from it (docs/MCP.md, "Actions", "Reading data").
// The cards are the bound records of the columns, column by column in display order: a card is named by its index in
// that order (as data shows it) or by its title; a column by its text, its value or its index.
public partial class KanbanBoard : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_automationCard = NTAutomation.Parameter("card", typeof(object), "The card: its index (as data lists the cards), or its title.");

    private static readonly AutomationActionParameter s_automationColumn = NTAutomation.Parameter("column", typeof(object), "The column: its text, its value or its index.");

    private static readonly NTAutomationActions s_kanbanBoardActions = new(
        NTAutomationActions.Action<KanbanBoard>("select_card", "Makes a card the board's current card (focused, as clicking it makes it), scrolled into view.", [s_automationCard], (b, a) =>
        {
            (object record, KanbanColumn column, int position) = b.NTAutomationCard(NTAutomation.Required(a, "card"));
            b.NTAutomationShow(record, column);
            if (b.CanFocus)
            {
                b.Focus();
            }

            b.SetFocusCard(record);
            return new Dictionary<string, object?> { ["title"] = b.NTAutomationTitle(record), ["column"] = column.Text, ["position"] = position };
        }),
        NTAutomationActions.Action<KanbanBoard>("click_card", "A real click on a card (scrolled into view first): raises CardClick, or CardDoubleClick.",
            [s_automationCard, NTAutomation.Parameter("double", typeof(bool), "A double click.", required: false)], (b, a) =>
        {
            (object record, KanbanColumn column, _) = b.NTAutomationCard(NTAutomation.Required(a, "card"));
            b.NTAutomationShow(record, column);
            b.EnsureCardVisible(record);
            return new Dictionary<string, object?>(NTAutomation.Click(b, Rectangle.Intersect(b.GetCardBounds(record), b.NTAutomationLane(column)), NTAutomation.Bool(a, "double", false)))
            {
                ["title"] = b.NTAutomationTitle(record),
                ["column"] = column.Text,
            };
        }),
        NTAutomationActions.Action<KanbanBoard>("move_card", "Moves a card to a column (and a position in it), as dragging it does: CardMoving (which can cancel), the bound status and order, CardMoved.",
            [s_automationCard, s_automationColumn, NTAutomation.Parameter("index", typeof(int), "The position in the column (0: the top; default: the end).", required: false)], (b, a) =>
        {
            (object record, KanbanColumn from, _) = b.NTAutomationCard(NTAutomation.Required(a, "card"));
            KanbanColumn to = b.NTAutomationColumn(NTAutomation.Required(a, "column"));
            int index = a.TryGetValue("index", out object? given) && given is not null ? NTAutomation.Int(a, "index") : -1;
            return b.NTAutomationMove(record, from, to, index);
        }),
        NTAutomationActions.Action<KanbanBoard>("expand", "Shows all the cards of a column (its \"+ N more\" button).", [s_automationColumn], (b, a) =>
        {
            KanbanColumn column = b.NTAutomationColumn(NTAutomation.Required(a, "column"));
            if (b.expanded.Add(column))
            {
                b.InvalidateBoard();
            }

            return new Dictionary<string, object?> { ["column"] = column.Text, ["cards"] = b.Records(column).Count };
        }),
        NTAutomationActions.Action<KanbanBoard>("scroll_to", "Scrolls a card into view (its column is expanded if the card is behind \"+ N more\").", [s_automationCard], (b, a) =>
        {
            (object record, KanbanColumn column, int position) = b.NTAutomationCard(NTAutomation.Required(a, "card"));
            b.NTAutomationShow(record, column);
            b.EnsureCardVisible(record);
            return new Dictionary<string, object?> { ["title"] = b.NTAutomationTitle(record), ["column"] = column.Text, ["position"] = position, ["bounds"] = b.GetCardBounds(record) };
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_kanbanBoardActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_kanbanBoardActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
    {
        List<(object Record, KanbanColumn Column, int Position)> cards = NTAutomationCards();
        return NTAutomation.ListRows(["Title", "Column", "Status", "Position", "Tag", "Avatar", "Meta", "Progress", "Shown", "Current"], cards.Count, i =>
        {
            (object record, KanbanColumn column, int position) = cards[i];
            object? progress = ProgressMember.Length == 0 ? null : Read(record, ProgressMember);
            return
            [
                NTAutomationTitle(record), column.Text, column.Value, position, NTAutomationText(record, TagMember), NTAutomationText(record, AvatarMember),
                NTAutomationText(record, MetaMember), progress is null ? null : Convert.ToDouble(progress, CultureInfo.InvariantCulture),
                expanded.Contains(column) || position < MaxVisibleCards, ReferenceEquals(record, _focusRecord),
            ];
        }, offset, limit, new Dictionary<string, object?>
        {
            ["kind"] = "board",
            ["columns"] = Columns.Select((c, i) =>
            {
                int count = Records(c).Count;
                return new Dictionary<string, object?>
                {
                    ["index"] = i, ["text"] = c.Text, ["value"] = c.Value, ["cards"] = count, ["wip_limit"] = c.WipLimit, ["allow_drop"] = c.AllowDrop,
                    ["expanded"] = expanded.Contains(c), ["more"] = expanded.Contains(c) ? 0 : Math.Max(0, count - MaxVisibleCards),
                };
            }).ToArray(),
            ["allow_drag"] = AllowDrag,
            ["allow_reorder"] = AllowReorder,
            ["current"] = _focusRecord is null ? null : NTAutomationTitle(_focusRecord),
        });
    }

    /// <summary>The cards of the columns, in display order: the record, its column, its position in it.</summary>
    private List<(object Record, KanbanColumn Column, int Position)> NTAutomationCards()
    {
        var cards = new List<(object, KanbanColumn, int)>();
        if (boundList is null || Columns.Select(c => c.Value).Distinct(StringComparer.Ordinal).Count() != Columns.Count)
        {
            return cards;
        }

        foreach (KanbanColumn column in Columns)
        {
            List<object> records = Records(column);
            for (int i = 0; i < records.Count; i++)
            {
                cards.Add((records[i], column, i));
            }
        }

        return cards;
    }

    private (object Record, KanbanColumn Column, int Position) NTAutomationCard(object card)
    {
        List<(object Record, KanbanColumn Column, int Position)> cards = NTAutomationCards();
        return cards[NTAutomation.ListItem(cards.Count, i => NTAutomationTitle(cards[i].Record), card, "card")];
    }

    private KanbanColumn NTAutomationColumn(object column)
    {
        if (column is string text && Columns.FirstOrDefault(c => c.Value == text) is { } byValue && !Columns.Any(c => c.Text == text))
        {
            return byValue;
        }

        return Columns[NTAutomation.ListItem(Columns.Count, i => Columns[i].Text, column, "column")];
    }

    private string NTAutomationTitle(object record) => NTAutomationText(record, TitleMember) ?? "";

    private static string? NTAutomationText(object record, string member)
        => member.Length == 0 ? null : Convert.ToString(Read(record, member), CultureInfo.CurrentCulture);

    /// <summary>Expands the column of a card that is behind its "+ N more" button (as pressing it does).</summary>
    private void NTAutomationShow(object record, KanbanColumn column)
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the board '{Name}' is disabled");
        }

        EnsureLayout();
        if (FindCard(record).Card is null && expanded.Add(column))
        {
            InvalidateBoard();
            EnsureLayout();
        }
    }

    /// <summary>The body of a column's lane (what shows its cards) in client coordinates.</summary>
    private Rectangle NTAutomationLane(KanbanColumn column)
        => Rectangle.Intersect(_lanes.FirstOrDefault(l => l.Column == column)?.Body ?? Rectangle.Empty, ClientRectangle);

    private Dictionary<string, object?> NTAutomationMove(object record, KanbanColumn from, KanbanColumn to, int index)
    {
        int count = Records(to).Count(r => !ReferenceEquals(r, record));
        if (index < -1 || index > count)
        {
            throw new NTAutomationException($"position {index} is out of range in the column '{to.Text}' (0 to {count})");
        }

        string title = NTAutomationTitle(record);
        if (!Enabled)
        {
            throw new NTAutomationException($"the board '{Name}' is disabled");
        }

        if (!to.AllowDrop)
        {
            throw new NTAutomationException($"the column '{to.Text}' does not accept cards (AllowDrop is false)");
        }

        if (ReferenceEquals(from, to) && !AllowReorder)
        {
            throw new NTAutomationException($"the cards of the board cannot be reordered in a column (AllowReorder is false)");
        }

        bool wip = !ReferenceEquals(from, to) && to.WipLimit > 0 && count >= to.WipLimit;
        if (!MoveCard(record, to, index))
        {
            throw new NTAutomationException(wip
                ? $"the column '{to.Text}' is at its WIP limit ({to.WipLimit} cards): WipLimitExceeded was raised"
                : $"the move of '{title}' to '{to.Text}' was cancelled (CardMoving)");
        }

        int position = Records(to).FindIndex(r => ReferenceEquals(r, record));
        return new Dictionary<string, object?> { ["moved"] = true, ["title"] = title, ["from"] = from?.Text, ["column"] = to.Text, ["position"] = position };
    }
}
