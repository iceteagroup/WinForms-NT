// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Text.Json.Nodes;
using System.Windows.Forms.Automation;
using System.Windows.Forms.Mcp;
using WinFormsNT.Mcp;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The automation (IAutomationActions, IAutomationData; docs/MCP.md) of the modern lists and boards that draw their
///  items themselves: ActionCardList and ActionCard, KanbanBoard, ChipGroup and ChipLabel, SegmentedButton, Stepper,
///  Timeline, ApprovalTrail, AvatarGroup, EmptyState. The data, the actions (real input on the items' rectangles), the
///  events they raise and the errors, through the interfaces and through the MCP tools.
/// </summary>
public class ModernListsAutomationTests : HeadlessTest
{
    public ModernListsAutomationTests() => NTSyntheticInput.Reset();

    private static Form Host(Control control, Size size)
    {
        Form form = new()
        {
            Name = "MainForm",
            FormBorderStyle = FormBorderStyle.None,
            ClientSize = size,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(20, 20),
        };
        form.Controls.Add(control);
        form.Show();
        DoEvents();
        return form;
    }

    private static JsonObject Args(string json) => (JsonObject)JsonNode.Parse(json)!;

    private static Dictionary<string, object?> A(params (string Name, object? Value)[] arguments) => arguments.ToDictionary(a => a.Name, a => a.Value);

    private static object? Invoke(Control control, string action, params (string Name, object? Value)[] arguments)
    {
        object? result = ((IAutomationActions)control).Invoke(action, A(arguments));
        DoEvents();
        return result;
    }

    private static AutomationDataPage Data(Control control, int offset = 0, int limit = 100) => ((IAutomationData)control).GetData(offset, limit);

    private static string[] Actions(Control control) => [.. ((IAutomationActions)control).GetActions().Select(a => a.Name)];

    // ---------------------------------------------------------------------------------------------------------
    // ActionCardList, ActionCard
    // ---------------------------------------------------------------------------------------------------------

    public sealed class Ticket
    {
        public string Title { get; set; } = "";

        public string Description { get; set; } = "";

        public string Badge { get; set; } = "";

        public ActionCardTone BadgeTone { get; set; }
    }

    [Fact]
    public void ActionCardList_DataActionsAndEvents()
    {
        var list = new ActionCardList { Name = "cards", Bounds = new Rectangle(0, 0, 420, 300), ItemHeight = 64, ItemSpacing = 6, WindowSize = 8 };
        var actions = new List<string>();
        var clicks = new List<int>();
        list.CardCreated += (s, e) =>
        {
            e.Card.Selectable = true;
            e.Card.Actions.Add(new CardAction { Name = "open", Text = "Open" });
            e.Card.Actions.Add(new CardAction { Name = "done", Text = "Done", Primary = true });
            e.Card.ActionClick += (_, a) => actions.Add(a.Action.Name + ":" + ((Ticket)e.DataItem).Title);
        };
        list.ItemClick += (s, e) => clicks.Add(e.Index);
        list.DataSource = Enumerable.Range(0, 40).Select(i => new Ticket { Title = "Ticket " + i, Description = "About " + i, Badge = i % 2 == 0 ? "Even" : "Odd", BadgeTone = i % 2 == 0 ? ActionCardTone.Success : ActionCardTone.Warning }).ToList();
        using Form form = Host(list, new Size(420, 300));

        // Every record, also those without a card: the texts of the display members; the actions of the cards that exist.
        AutomationDataPage page = Data(list);
        Assert.Equal(40, page.Count);
        Assert.Equal(["Title", "Description", "Meta", "Badge", "BadgeTone", "IconTone", "Selected", "Actions"], page.Columns);
        Assert.Equal(["Ticket 0", "About 0", "", "Even", "Success", "Primary", false, "Open, Done"], page.Rows[0]);
        Assert.Equal(["Ticket 31", "About 31", "", "Odd", "Warning", "Primary", false, null], page.Rows[31]);
        Assert.Equal("cards", page.Details!["kind"]);

        JsonObject data = McpTools.Run("data", Args("""{"target": "cards", "offset": 30, "limit": 2}"""));
        Assert.Equal(40, data["count"]!.GetValue<int>());
        Assert.Equal("Ticket 30", data["rows"]![0]![0]!.GetValue<string>());

        // A real click on a card scrolled away: the list creates it, ItemClick runs; its command button.
        Invoke(list, "click_card", ("card", 25));
        Assert.Equal([25], clicks);
        Assert.NotNull(list.GetCard(25));
        Invoke(list, "click_action", ("card", "Ticket 30"), ("command", "done"));
        Invoke(list, "click_action", ("card", 30), ("command", "Open"));
        Assert.Equal(["done:Ticket 30", "open:Ticket 30"], actions);
        Assert.Equal("Open, Done", Data(list, 30, 1).Rows[0][7]);

        // Select (a selectable card), scroll to the last card.
        Invoke(list, "select", ("card", "Ticket 27"));
        Assert.True(list.GetCard(27)!.Selected);
        Assert.Equal(true, Data(list, 27, 1).Rows[0][6]);
        var scrolled = (IReadOnlyDictionary<string, object?>)Invoke(list, "scroll_to", ("card", 39))!;
        Assert.True((int)scrolled["first_visible"]! > 30);
        Assert.NotNull(list.GetCard(39));

        // Through the MCP tools: the actions are the control's, an unknown command fails with the reason.
        JsonObject listed = McpTools.Run("actions", Args("""{"target": "cards"}"""));
        Assert.Equal("control", listed["actions"]!.AsArray().First(a => a!["name"]!.GetValue<string>() == "click_action")!["from"]!.GetValue<string>());
        McpToolException unknown = Assert.Throws<McpToolException>(() => McpTools.Run("invoke", Args("""{"target": "cards", "action": "click_action", "arguments": {"card": 1, "command": "archive"}}""")));
        Assert.Contains("no command 'archive'", unknown.Message);
        Assert.Throws<McpToolException>(() => McpTools.Run("invoke", Args("""{"target": "cards", "action": "click_card", "value": 99}""")));
        Assert.Contains("no card 'Nothing'", Assert.Throws<McpToolException>(() => McpTools.Run("invoke", Args("""{"target": "cards", "action": "select", "value": "Nothing"}"""))).Message);
    }

    [Fact]
    public void ActionCard_DataActionsAndEvents()
    {
        var card = new ActionCard { Name = "card", Bounds = new Rectangle(0, 0, 460, 108), Title = "Rotate certificates", Description = "12 gateways", Badge = "Due", BadgeTone = ActionCardTone.Warning, Selectable = true };
        card.Actions.Add(new CardAction { Name = "snooze", Text = "Snooze" });
        card.Actions.Add(new CardAction { Name = "run", Text = "Run now", Enabled = false });
        var events = new List<string>();
        card.Click += (s, e) => events.Add("click");
        card.SelectedChanged += (s, e) => events.Add("selected " + card.Selected);
        card.ActionClick += (s, e) => events.Add("action " + e.Action.Name);
        using Form form = Host(card, new Size(460, 108));

        AutomationDataPage page = Data(card);
        Assert.Equal(["Rotate certificates", "12 gateways", "", "Due", "Warning", "Primary", false, "Snooze, Run now"], page.Rows.Single());
        Assert.Equal(2, ((Array)page.Details!["actions"]!).Length);

        Invoke(card, "click_card");
        Invoke(card, "click_action", ("command", "Snooze"));
        Invoke(card, "select", ("selected", false));
        Assert.Equal(["selected True", "click", "action snooze", "selected False"], events);

        NTAutomationException disabled = Assert.Throws<NTAutomationException>(() => Invoke(card, "click_action", ("command", "run")));
        Assert.Contains("disabled", disabled.Message);
        card.Selectable = false;
        Assert.Contains("not selectable", Assert.Throws<NTAutomationException>(() => Invoke(card, "select")).Message);
    }

    // ---------------------------------------------------------------------------------------------------------
    // KanbanBoard
    // ---------------------------------------------------------------------------------------------------------

    public sealed class Job
    {
        public string Title { get; set; } = "";

        public string Status { get; set; } = "";

        public string Owner { get; set; } = "";
    }

    private static (KanbanBoard Board, List<Job> Jobs) Board()
    {
        var board = new KanbanBoard { Name = "board", Bounds = new Rectangle(0, 0, 900, 420), MaxVisibleCards = 2, AvatarMember = "Owner" };
        board.Columns.Add(new KanbanColumn { Text = "To do", Value = "todo" });
        board.Columns.Add(new KanbanColumn { Text = "Doing", Value = "doing", WipLimit = 1 });
        board.Columns.Add(new KanbanColumn { Text = "Done", Value = "done" });
        List<Job> jobs =
        [
            new() { Title = "Job A", Status = "todo", Owner = "AB" },
            new() { Title = "Job B", Status = "todo" },
            new() { Title = "Job C", Status = "todo" },
            new() { Title = "Job D", Status = "doing" },
            new() { Title = "Job E", Status = "done" },
        ];
        board.DataSource = jobs;
        return (board, jobs);
    }

    [Fact]
    public void KanbanBoard_DataActionsAndEvents()
    {
        (KanbanBoard board, List<Job> jobs) = Board();
        var events = new List<string>();
        board.CardClick += (s, e) => events.Add("click " + ((Job)e.Item).Title + " in " + e.Column.Text);
        board.CardDoubleClick += (s, e) => events.Add("double " + ((Job)e.Item).Title);
        board.CardMoving += (s, e) => events.Add("moving " + ((Job)e.Item).Title + " to " + e.Column.Text + " at " + e.Index);
        board.CardMoved += (s, e) => events.Add("moved " + ((Job)e.Item).Title);
        board.WipLimitExceeded += (s, e) => events.Add("wip " + e.Column.Text);
        using Form form = Host(board, new Size(900, 420));

        // The cards column by column (the first is current: the board has the focus); the third of "To do" is behind "+ 1 more".
        AutomationDataPage page = Data(board);
        Assert.Equal(5, page.Count);
        Assert.Equal(["Title", "Column", "Status", "Position", "Tag", "Avatar", "Meta", "Progress", "Shown", "Current"], page.Columns);
        Assert.Equal(["Job A", "To do", "todo", 0, null, "AB", null, null, true, true], page.Rows[0]);
        Assert.Equal(false, page.Rows[2][8]);
        Assert.Equal("Done", page.Rows[4][1]);
        var columns = (Dictionary<string, object?>[])page.Details!["columns"]!;
        Assert.Equal(1, columns[0]["more"]);

        // A real click on a card (one behind "+ 1 more" expands its column first), a double click.
        Invoke(board, "click_card", ("card", "Job C"));
        Invoke(board, "click_card", ("card", 0), ("double", true));
        Assert.Equal(["click Job C in To do", "click Job A in To do", "double Job A"], events);
        Assert.Equal(true, Data(board).Rows[2][8]);
        events.Clear();

        // A move through the board's own path: CardMoving, the bound status, CardMoved.
        var moved = (IReadOnlyDictionary<string, object?>)Invoke(board, "move_card", ("card", "Job A"), ("column", "Done"), ("index", 0))!;
        Assert.Equal("done", jobs[0].Status);
        Assert.Equal(0, moved["position"]);
        Assert.Equal(["moving Job A to Done at 0", "moved Job A"], events);
        Assert.Equal(["Job E", "Job A"], Data(board).Rows.Where(r => (string?)r[1] == "Done").OrderBy(r => r[3]).Select(r => r[0]).Reverse());
        events.Clear();

        // The WIP limit of "Doing" refuses a second card; a CardMoving handler that cancels.
        NTAutomationException wip = Assert.Throws<NTAutomationException>(() => Invoke(board, "move_card", ("card", "Job B"), ("column", "doing")));
        Assert.Contains("WIP limit", wip.Message);
        Assert.Equal(["wip Doing"], events);
        board.CardMoving += (s, e) => e.Cancel = true;
        Assert.Contains("cancelled", Assert.Throws<NTAutomationException>(() => Invoke(board, "move_card", ("card", "Job B"), ("column", 2))).Message);
        Assert.Equal("todo", jobs[1].Status);
        Assert.Contains("no column 'Later'", Assert.Throws<NTAutomationException>(() => Invoke(board, "move_card", ("card", "Job B"), ("column", "Later"))).Message);

        // Focus a card, expand a column, scroll to a card; through MCP.
        Invoke(board, "select_card", ("card", "Job D"));
        Assert.Equal("Job D", Data(board).Details!["current"]);
        Assert.Contains("expand", Actions(board));
        JsonObject done = McpTools.Run("invoke", Args("""{"target": "board", "action": "scroll_to", "value": "Job E"}"""));
        Assert.Equal("Done", done["column"]!.GetValue<string>());
    }

    // ---------------------------------------------------------------------------------------------------------
    // ChipGroup, ChipLabel, SegmentedButton
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void ChipGroup_DataActionsAndEvents()
    {
        var chips = new ChipGroup { Name = "chips", Bounds = new Rectangle(0, 0, 400, 100), SelectionMode = SegmentSelectionMode.Multiple, Closable = true, ShowCounts = true };
        chips.Items.Add(new Segment { Text = "Open", Count = 3 });
        chips.Items.Add(new Segment { Text = "Closed", Count = 12 });
        chips.Items.Add(new Segment { Text = "Draft" });
        var events = new List<string>();
        chips.ItemClick += (s, e) => events.Add("click " + e.Item.Text);
        chips.ChipClosed += (s, e) => events.Add("closed " + e.Item.Text);
        chips.SelectionChanged += (s, e) => events.Add("selection " + string.Join("+", chips.SelectedIndices));
        using Form form = Host(chips, new Size(400, 100));

        AutomationDataPage page = Data(chips);
        Assert.Equal(["Text", "Value", "Count", "Selected", "Enabled"], page.Columns);
        Assert.Equal(["Open", null, 3, false, true], page.Rows[0]);
        Assert.Equal("chips", page.Details!["kind"]);
        Assert.Equal(["select", "select_items", "toggle", "click_chip", "remove"], Actions(chips));

        Invoke(chips, "select_items", ("items", new object[] { "Open", 2 }));
        Assert.Equal([0, 2], chips.SelectedIndices);
        Invoke(chips, "toggle", ("item", "Draft"));
        Assert.Equal([0], chips.SelectedIndices);
        Invoke(chips, "click_chip", ("item", "closed"));
        Assert.Equal([0, 1], chips.SelectedIndices);
        Invoke(chips, "remove", ("item", "Draft"));
        Assert.Equal(2, chips.Items.Count);
        Assert.Equal(["selection 0+2", "selection 0", "selection 0+1", "click Closed", "closed Draft"], events);

        chips.Closable = false;
        Assert.Contains("Closable is false", Assert.Throws<NTAutomationException>(() => Invoke(chips, "remove", ("item", 0))).Message);
        chips.Items[1].Enabled = false;
        Assert.Contains("disabled", Assert.Throws<NTAutomationException>(() => Invoke(chips, "click_chip", ("item", 1))).Message);
    }

    [Fact]
    public void SegmentedButton_DataActionsAndEvents()
    {
        var segments = new SegmentedButton { Name = "range", Bounds = new Rectangle(0, 0, 300, 48) };
        segments.Items.Add(new Segment { Text = "Day", Value = 1 });
        segments.Items.Add(new Segment { Text = "Week", Value = 7 });
        segments.Items.Add(new Segment { Text = "Month", Value = 30 });
        segments.Items.Add(new Segment { Text = "Year", Enabled = false });
        segments.SelectedIndex = 0;
        var events = new List<string>();
        segments.SelectedIndexChanged += (s, e) => events.Add("index " + segments.SelectedIndex);
        segments.ItemClick += (s, e) => events.Add("click " + e.Item.Text);
        using Form form = Host(segments, new Size(300, 48));

        JsonObject data = McpTools.Run("data", Args("""{"target": "range"}"""));
        Assert.Equal("""[["Day",1,true,true],["Week",7,false,true],["Month",30,false,true],["Year",null,false,false]]""", data["rows"]!.ToJsonString());
        Assert.Equal(["select", "select_items", "click_segment"], Actions(segments));

        McpTools.Run("invoke", Args("""{"target": "range", "action": "select", "value": "Week"}"""));
        Invoke(segments, "click_segment", ("item", "Month"));
        Assert.Equal(2, segments.SelectedIndex);
        Assert.Equal(["index 1", "index 2", "click Month"], events);

        Assert.Contains("one option at a time", Assert.Throws<NTAutomationException>(() => Invoke(segments, "select_items", ("items", new object[] { 0, 1 }))).Message);
        Assert.Contains("disabled", Assert.Throws<NTAutomationException>(() => Invoke(segments, "select", ("item", "Year"))).Message);
    }

    [Fact]
    public void ChipLabel_SelectAndClose()
    {
        var chip = new ChipLabel { Name = "chip", Bounds = new Rectangle(0, 0, 120, 32), Text = "Urgent", Selectable = true, Closable = true };
        var events = new List<string>();
        chip.SelectedChanged += (s, e) => events.Add("selected " + chip.Selected);
        chip.CloseClick += (s, e) => events.Add("close");
        using Form form = Host(chip, new Size(200, 40));

        Assert.Equal(["Urgent", false, true, true], Data(chip).Rows.Single().Take(4));
        Invoke(chip, "select");
        Invoke(chip, "close");
        Assert.Equal(["selected True", "close"], events);
        chip.Closable = false;
        Assert.Contains("no close button", Assert.Throws<NTAutomationException>(() => Invoke(chip, "close")).Message);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Stepper
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Stepper_DataActionsAndEvents()
    {
        var stepper = new Stepper { Name = "wizard", Bounds = new Rectangle(0, 0, 600, 90), AllowStepClick = true };
        stepper.Steps.Add(new Step { Text = "Account" });
        stepper.Steps.Add(new Step { Text = "Billing" });
        stepper.Steps.Add(new Step { Text = "Review", Optional = true });
        stepper.ActiveIndex = 0;
        var events = new List<string>();
        stepper.StepClick += (s, e) => events.Add("click " + e.Step.Text);
        stepper.Validating += (s, e) => events.Add($"validating {e.Index}>{e.TargetIndex}");
        stepper.ActiveIndexChanged += (s, e) => events.Add("active " + stepper.ActiveIndex);
        using Form form = Host(stepper, new Size(600, 90));

        AutomationDataPage page = Data(stepper);
        Assert.Equal(["Account", "", "Active", false, true, false], page.Rows[0]);
        Assert.Equal(["Review", "", "Pending", true, false, false], page.Rows[2]);

        // Linear: "Review" waits for "Billing".
        Assert.Contains("'Billing' is not completed", Assert.Throws<NTAutomationException>(() => Invoke(stepper, "select_step", ("step", "Review"))).Message);
        Invoke(stepper, "next");
        Assert.Equal(StepState.Completed, stepper.Steps[0].State);
        Invoke(stepper, "click_step", ("step", 2));
        Invoke(stepper, "previous");
        Invoke(stepper, "select_step", ("step", "Account"));
        Assert.Equal(["validating 0>1", "active 1", "click Review", "validating 1>2", "active 2", "validating 2>1", "active 1", "validating 1>0", "active 0"], events);

        stepper.Validating += (s, e) => e.Cancel = true;
        Assert.Contains("cancelled", Assert.Throws<NTAutomationException>(() => Invoke(stepper, "next")).Message);
        Assert.Contains("no previous step", Assert.Throws<NTAutomationException>(() => Invoke(stepper, "previous")).Message);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Timeline, ApprovalTrail
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Timeline_DataActionsAndEvents()
    {
        var timeline = new Timeline { Name = "activity", Bounds = new Rectangle(0, 0, 400, 200), TimeFormat = "HH:mm" };
        for (int i = 0; i < 12; i++)
        {
            timeline.Items.Add(new TimelineItem(new DateTime(2026, 11, 27, 8 + i, 0, 0), "Event " + i) { Description = "Details " + i, Tone = i == 3 ? TimelineTone.Danger : TimelineTone.Neutral });
        }

        var events = new List<string>();
        timeline.ItemClick += (s, e) => events.Add("click " + e.Index);
        timeline.LoadMore += (s, e) => events.Add("more");
        using Form form = Host(timeline, new Size(400, 200));

        AutomationDataPage page = Data(timeline, 3, 1);
        Assert.Equal(["Time", "Title", "Description", "Tone", "Tag", "Shown"], page.Columns);
        Assert.Equal(["11:00", "Event 3", "Details 3", "Danger", null, true], page.Rows.Single());
        Assert.Equal(12, page.Count);

        Invoke(timeline, "click_item", ("item", "Event 10"));
        Invoke(timeline, "load_more");
        Assert.Equal(["click 10", "more"], events);
        timeline.HasMoreItems = false;
        Assert.Contains("HasMoreItems is false", Assert.Throws<NTAutomationException>(() => Invoke(timeline, "load_more")).Message);
        Assert.Contains("no entry 'Nothing'", Assert.Throws<NTAutomationException>(() => Invoke(timeline, "click_item", ("item", "Nothing"))).Message);
    }

    [Fact]
    public void ApprovalTrail_DataActionsAndEvents()
    {
        var trail = new ApprovalTrail { Name = "approvals", Bounds = new Rectangle(0, 0, 560, 260) };
        trail.Steps.Add(new ApprovalStep { Text = "Ana Lima", SubText = "Manager", State = ApprovalState.Approved, Comment = "Fine by me" });
        trail.Steps.Add(new ApprovalStep { Text = "Ben Ode", SubText = "Finance", State = ApprovalState.Pending });
        trail.Steps.Add(new ApprovalStep { Text = "Cy Park", SubText = "Legal", State = ApprovalState.Waiting });
        var events = new List<string>();
        trail.Approved += (s, e) => events.Add("approved " + e.Step.Text);
        trail.Rejected += (s, e) => events.Add("rejected " + e.Step.Text);
        trail.StepClick += (s, e) => events.Add("step " + e.Index);
        trail.CommentClick += (s, e) => events.Add("comment " + e.Step.Text);
        using Form form = Host(trail, new Size(560, 260));

        AutomationDataPage page = Data(trail);
        Assert.Equal(["Text", "SubText", "State", "Date", "Comment", "Status"], page.Columns);
        Assert.Equal(["Ben Ode", "Finance", "Pending", null, ""], page.Rows[1].Take(5));
        Assert.Equal(1, page.Details!["pending_index"]);

        Invoke(trail, "click_item", ("item", "Cy Park"));
        Invoke(trail, "click_comment", ("item", 0));
        Invoke(trail, "reject");
        Invoke(trail, "approve");
        Assert.Equal(["step 2", "comment Ana Lima", "rejected Ben Ode", "approved Ben Ode"], events);

        Assert.Contains("shows no comment", Assert.Throws<NTAutomationException>(() => Invoke(trail, "click_comment", ("item", "Ben Ode"))).Message);
        trail.Steps[1].State = ApprovalState.Approved;
        Assert.Contains("no step is pending", Assert.Throws<NTAutomationException>(() => Invoke(trail, "approve")).Message);
    }

    // ---------------------------------------------------------------------------------------------------------
    // AvatarGroup, EmptyState
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void AvatarGroup_DataActionsAndEvents()
    {
        var group = new AvatarGroup { Name = "team", Bounds = new Rectangle(0, 0, 300, 40), MaxVisible = 3 };
        foreach (string name in new[] { "Ada Lovelace", "Bea Arthur", "Carl Sagan", "Dee Snider", "Eve Online" })
        {
            group.Items.Add(new AvatarItem { Text = name, Label = name.Split(' ')[0], Presence = AvatarPresence.Online });
        }

        var events = new List<string>();
        group.ItemClick += (s, e) => events.Add("click " + e.Index);
        group.OverflowClick += (s, e) => events.Add("overflow");
        using Form form = Host(group, new Size(300, 40));

        AutomationDataPage page = Data(group);
        Assert.Equal(["Ada Lovelace", "AL", "Ada", "", "Online", true], page.Rows[0]);
        Assert.Equal(false, page.Rows[4][5]);
        Assert.Equal(2, page.Details!["overflow"]);

        Invoke(group, "click_item", ("item", "Bea"));
        Invoke(group, "click_item", ("item", 0));
        Invoke(group, "click_item", ("item", "Carl Sagan"));
        Invoke(group, "click_overflow");
        Assert.Equal(["click 1", "click 0", "click 2", "overflow"], events);
        Assert.Contains("click_overflow", Assert.Throws<NTAutomationException>(() => Invoke(group, "click_item", ("item", 4))).Message);
    }

    [Fact]
    public void EmptyState_DataActionsAndEvents()
    {
        var empty = new EmptyState { Name = "empty", Bounds = new Rectangle(0, 0, 400, 300), Title = "No orders", Description = "Nothing matches the filters.", ActionText = "Clear filters", SecondaryActionText = "Import" };
        var events = new List<string>();
        empty.ActionClick += (s, e) => events.Add("primary");
        empty.SecondaryActionClick += (s, e) => events.Add("secondary");
        using Form form = Host(empty, new Size(400, 300));

        Assert.Equal(["No orders", "Nothing matches the filters.", "Empty", "Clear filters", "Import", true], Data(empty).Rows.Single());
        Invoke(empty, "click_action");
        Invoke(empty, "click_action", ("button", "import"));
        JsonObject done = McpTools.Run("invoke", Args("""{"target": "empty", "action": "click_action", "value": "secondary"}"""));
        Assert.Equal("Import", done["action"]!.GetValue<string>());
        Assert.Equal(["primary", "secondary", "secondary"], events);

        empty.SecondaryActionText = null!;
        Assert.Contains("no secondary action", Assert.Throws<NTAutomationException>(() => Invoke(empty, "click_action", ("button", "secondary"))).Message);
        Assert.Contains("no action 'Export'", Assert.Throws<NTAutomationException>(() => Invoke(empty, "click_action", ("button", "Export"))).Message);
    }
}
