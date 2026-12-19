// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests.Modern;

/// <summary>
///  The workflow modern controls (Stepper, Timeline, ApprovalTrail, ActionCard, ActionCardList, CommandPalette,
///  DropZone, QueryBuilder, DiffViewer): behavior, mouse and keyboard interaction, and snapshots in light and dark
///  themes (artifacts/screenshots/modern-*.png).
/// </summary>
public class ModernWorkflowTests : HeadlessTest
{
    private static readonly string[] s_themes = ["windows11-light", "windows11-dark", "react-light"];

    private static Form Host(Control control, Size clientSize, int padding = 12)
    {
        Form form = new()
        {
            ClientSize = clientSize,
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(20, 20),
        };

        control.Bounds = new Rectangle(padding, padding, clientSize.Width - padding * 2, clientSize.Height - padding * 2);
        form.Controls.Add(control);
        form.Show();
        DoEvents();
        return form;
    }

    /// <summary>Saves a snapshot of the control built by <paramref name="create"/> in each theme.</summary>
    private static void SnapshotThemes(string name, Size clientSize, Func<Control> create, Action<Control>? prepare = null)
    {
        try
        {
            foreach (string theme in s_themes)
            {
                Application.SetTheme(theme);
                Control control = create();
                using Form form = Host(control, clientSize);
                prepare?.Invoke(control);
                DoEvents();
                using Bitmap _ = (Bitmap)Snapshot(form, $"modern-{name}-{theme}").Clone();
            }
        }
        finally
        {
            Application.ResetTheme();
        }
    }

    private static Point Center(Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    /// <summary>A point of <paramref name="control"/> (client coordinates) in its window.</summary>
    private static Point InWindow(Control control, Point client)
    {
        Point screen = control.PointToScreen(client);
        Form form = control.FindForm()!;
        Point origin = form.PointToScreen(Point.Empty);
        return new Point(screen.X - origin.X, screen.Y - origin.Y);
    }

    private static void ClickAt(Control control, Point client)
    {
        Point p = InWindow(control, client);
        HeadlessWindow window = WindowOf(control.FindForm()!);
        window.MouseMove(p.X, p.Y);
        window.Click(p.X, p.Y);
        DoEvents();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Stepper
    // ---------------------------------------------------------------------------------------------------------

    private static Stepper CreateStepper(StepperAppearance appearance = StepperAppearance.Numbers, Orientation orientation = Orientation.Horizontal)
    {
        Stepper stepper = new() { Appearance = appearance, Orientation = orientation, AllowStepClick = true };
        stepper.Steps.Add(new Step { Text = "Account", Description = "Company and contacts", State = StepState.Completed });
        stepper.Steps.Add(new Step { Text = "Billing", Description = "Payment method" });
        stepper.Steps.Add(new Step { Text = "Delivery", Description = "Choose a date", Optional = true });
        stepper.Steps.Add(new Step { Text = "Review", Description = "Sign and submit", State = StepState.Error });
        stepper.ActiveIndex = 1;
        return stepper;
    }

    [Fact]
    public void Stepper_NextPrevious_ValidateAndComplete()
    {
        Stepper stepper = CreateStepper();
        stepper.Steps[3].State = StepState.Pending;
        List<(int From, int To)> validations = [];
        int changes = 0;
        stepper.Validating += (s, e) => validations.Add((e.Index, e.TargetIndex));
        stepper.ActiveIndexChanged += (s, e) => changes++;

        Assert.True(stepper.Next());
        Assert.Equal(2, stepper.ActiveIndex);
        Assert.Equal(StepState.Completed, stepper.Steps[1].State);
        Assert.True(stepper.Previous());
        Assert.Equal(1, stepper.ActiveIndex);
        Assert.Equal([(1, 2), (2, 1)], validations);
        Assert.Equal(2, changes);

        stepper.Validating += (s, e) => e.Cancel = true;
        Assert.False(stepper.Next());
        Assert.Equal(1, stepper.ActiveIndex);
        Assert.Equal(-1, new Stepper().ActiveIndex);
        Assert.Throws<ArgumentOutOfRangeException>(() => stepper.ActiveIndex = 9);
    }

    [Fact]
    public void Stepper_ClickAndKeyboard_NavigateReachableSteps()
    {
        Stepper stepper = CreateStepper();
        stepper.Steps[3].State = StepState.Pending;
        stepper.Steps[2].Optional = false;
        using Form form = Host(stepper, new Size(640, 120));
        List<int> clicks = [];
        stepper.StepClick += (s, e) => clicks.Add(e.Index);

        // Linear: step 3 is not reachable from step 1 (step 2 is required and pending).
        Rectangle review = stepper.GetStepBounds(3);
        ClickAt(stepper, Center(review));
        Assert.Empty(clicks);
        Assert.Equal(1, stepper.ActiveIndex);

        ClickAt(stepper, Center(stepper.GetStepBounds(2)));
        Assert.Equal([2], clicks);
        Assert.Equal(2, stepper.ActiveIndex);
        Assert.Equal(StepState.Completed, stepper.Steps[1].State);
        Assert.True(stepper.Focused);

        // Keyboard: Left moves the focus cue to the previous step, Enter activates it.
        WindowOf(form).KeyPress(Keys.Left);
        WindowOf(form).KeyPress(Keys.Enter);
        DoEvents();
        Assert.Equal([2, 1], clicks);
        Assert.Equal(1, stepper.ActiveIndex);
    }

    [Fact]
    public void Stepper_Snapshots()
    {
        SnapshotThemes("stepper", new Size(680, 330), () =>
        {
            Panel panel = new();
            Stepper numbers = CreateStepper();
            numbers.Bounds = new Rectangle(0, 0, 656, 80);
            Stepper bars = CreateStepper(StepperAppearance.Bars);
            bars.Bounds = new Rectangle(0, 90, 656, 70);
            Stepper vertical = CreateStepper(StepperAppearance.Dots, Orientation.Vertical);
            vertical.Bounds = new Rectangle(0, 170, 300, 136);
            panel.Controls.AddRange([numbers, bars, vertical]);
            return panel;
        });
    }

    // ---------------------------------------------------------------------------------------------------------
    // Timeline
    // ---------------------------------------------------------------------------------------------------------

    private static Timeline CreateTimeline()
    {
        Timeline timeline = new() { Grouping = TimelineGrouping.ByDay };
        DateTime day = new(2026, 3, 9, 9, 15, 0);
        timeline.Items.Add(new TimelineItem(day, "Order placed") { Description = "Customer submitted order #4512", Tone = TimelineTone.Primary });
        timeline.Items.Add(new TimelineItem(day.AddHours(2), "Payment captured") { Description = "Visa ending 4242", Tone = TimelineTone.Success });
        timeline.Items.Add(new TimelineItem(day.AddDays(1), "Shipment delayed") { Description = "Carrier reported weather delays", Tone = TimelineTone.Warning });
        timeline.Items.Add(new TimelineItem(day.AddDays(1).AddHours(3), "Address check failed") { Tone = TimelineTone.Danger });
        return timeline;
    }

    [Fact]
    public void Timeline_ItemClick_LoadMore_AndBinding()
    {
        Timeline timeline = CreateTimeline();
        using Form form = Host(timeline, new Size(460, 420));
        List<string> clicked = [];
        int loads = 0;
        timeline.ItemClick += (s, e) => clicked.Add(e.Item.Title);
        timeline.LoadMore += (s, e) => loads++;

        ClickAt(timeline, Center(timeline.GetItemBounds(1)));
        Assert.Equal(["Payment captured"], clicked);

        Rectangle more = timeline.GetLoadMoreBounds();
        Assert.False(more.IsEmpty);
        ClickAt(timeline, Center(more));
        Assert.Equal(1, loads);

        timeline.HasMoreItems = false;
        DoEvents();
        Assert.True(timeline.GetLoadMoreBounds().IsEmpty);

        // Data binding: items follow the list.
        BindingList<Activity> list = [new() { Title = "First", Time = DateTime.Today }];
        timeline.DataSource = list;
        Assert.Single(timeline.Items);
        list.Add(new Activity { Title = "Second", Tone = "Danger" });
        Assert.Equal(2, timeline.Items.Count);
        Assert.Equal(TimelineTone.Danger, timeline.Items[1].Tone);
        Assert.Throws<InvalidOperationException>(() => timeline.Items.Clear());
    }

    [Fact]
    public void Timeline_WheelDeltasSmallerThanANotch_Scroll()
    {
        // The browser on a high density phone screen (a notch is 100 CSS pixels / the device pixel ratio) and touchpads
        // send less than 120 units per event: each must scroll, not round to nothing.
        Timeline timeline = CreateTimeline();
        using Form form = Host(timeline, new Size(460, 160));
        int top = timeline.GetItemBounds(0).Y;
        Point center = form.PointToClient(timeline.PointToScreen(new Point(timeline.Width / 2, timeline.Height / 2)));
        for (int i = 0; i < 3; i++)
        {
            WindowOf(form).Wheel(center.X, center.Y, -40);
        }

        DoEvents();
        Assert.Equal(top - 48, timeline.GetItemBounds(0).Y);
    }

    public sealed class Activity
    {
        public string Title { get; set; } = "";

        public DateTime? Time { get; set; }

        public string? Tone { get; set; }
    }

    [Fact]
    public void Timeline_HostsContentControls()
    {
        Timeline timeline = CreateTimeline();
        Button button = new() { Text = "Track", Size = new Size(90, 26) };
        timeline.Items[1].Content = button;
        using Form form = Host(timeline, new Size(460, 420));
        Assert.Same(timeline, button.Parent);
        Rectangle item = timeline.GetItemBounds(1);
        Assert.True(button.Top > item.Top && button.Left > 80, $"{button.Bounds} {item}");
        timeline.Items[1].Content = null;
        Assert.Null(button.Parent);
    }

    [Fact]
    public void Timeline_Snapshots()
    {
        SnapshotThemes("timeline", new Size(460, 420), () =>
        {
            Timeline timeline = CreateTimeline();
            timeline.Items[0].Content = new Button { Text = "Open order", Size = new Size(100, 26) };
            return timeline;
        });
    }

    // ---------------------------------------------------------------------------------------------------------
    // ApprovalTrail
    // ---------------------------------------------------------------------------------------------------------

    private static ApprovalTrail CreateApprovalTrail(Orientation orientation = Orientation.Horizontal)
    {
        ApprovalTrail trail = new() { Orientation = orientation };
        trail.Steps.Add(new ApprovalStep { Text = "Maria Lopez", SubText = "Team lead", State = ApprovalState.Approved, Date = new DateTime(2026, 3, 2, 10, 30, 0), Comment = "Budget fits the quarter." });
        trail.Steps.Add(new ApprovalStep { Text = "Ken Adams", SubText = "Finance", State = ApprovalState.Pending });
        trail.Steps.Add(new ApprovalStep { Text = "Sofia Rossi", SubText = "Director", State = ApprovalState.Waiting });
        return trail;
    }

    [Fact]
    public void ApprovalTrail_ActionsTargetFirstPendingStep()
    {
        ApprovalTrail trail = CreateApprovalTrail();
        using Form form = Host(trail, new Size(620, 300));
        List<string> events = [];
        trail.Approved += (s, e) => events.Add("approved:" + e.Step.Text);
        trail.Rejected += (s, e) => events.Add("rejected:" + e.Step.Text);
        trail.StepClick += (s, e) => events.Add("step:" + e.Index);
        trail.CommentClick += (s, e) => events.Add("comment:" + e.Step.Text);

        ClickAt(trail, Center(trail.GetActionBounds(approve: true)));
        ClickAt(trail, Center(trail.GetActionBounds(approve: false)));
        ClickAt(trail, Center(trail.GetPortraitBounds(2)));
        ClickAt(trail, Center(trail.GetCommentBounds(0)));
        Assert.Equal(["approved:Ken Adams", "rejected:Ken Adams", "step:2", "comment:Maria Lopez"], events);

        trail.ShowActions = false;
        DoEvents();
        Assert.True(trail.GetActionBounds(approve: true).IsEmpty);
    }

    [Fact]
    public void ApprovalTrail_Snapshots()
    {
        SnapshotThemes("approvaltrail", new Size(640, 560), () =>
        {
            Panel panel = new();
            ApprovalTrail horizontal = CreateApprovalTrail();
            horizontal.Bounds = new Rectangle(0, 0, 616, 270);
            ApprovalTrail vertical = CreateApprovalTrail(Orientation.Vertical);
            vertical.ShowComments = false;
            vertical.Bounds = new Rectangle(0, 280, 360, 256);
            panel.Controls.AddRange([horizontal, vertical]);
            return panel;
        });
    }

    // ---------------------------------------------------------------------------------------------------------
    // ActionCard / ActionCardList
    // ---------------------------------------------------------------------------------------------------------

    private static ActionCard CreateCard(string title, ActionCardTone tone, string badge, ActionCardTone badgeTone, bool primary)
    {
        ActionCard card = new()
        {
            Title = title,
            Description = "Review the roadmap and approve the next milestone.",
            Meta = "Product · Updated today",
            Icon = "icon-calendar",
            IconTone = tone,
            Badge = badge,
            BadgeTone = badgeTone,
            Elevation = ActionCardElevation.Raised,
        };
        card.Actions.Add(new CardAction { Text = primary ? "Review" : "Open", Primary = primary, Name = "open" });
        return card;
    }

    [Fact]
    public void ActionCard_HeaderTogglesSelection_AndActionsRaiseEvents()
    {
        ActionCard card = CreateCard("Quarterly planning", ActionCardTone.Primary, "In review", ActionCardTone.Warning, primary: true);
        card.Selectable = true;
        card.Actions.Add(new CardAction { Text = "Later", Enabled = false });
        using Form form = Host(card, new Size(520, 130));
        int clicks = 0, selectionChanges = 0;
        List<string> actions = [];
        card.Click += (s, e) => clicks++;
        card.SelectedChanged += (s, e) => selectionChanges++;
        card.ActionClick += (s, e) => actions.Add(e.Action.Name + e.Index);

        ClickAt(card, new Point(card.GetHeaderBounds().X + 60, card.GetHeaderBounds().Y + 10));
        Assert.True(card.Selected);
        Assert.Equal(1, clicks);
        Assert.Equal(1, selectionChanges);

        ClickAt(card, Center(card.GetActionBounds(0)));
        ClickAt(card, Center(card.GetActionBounds(1))); // disabled
        Assert.Equal(["open0"], actions);
        Assert.Equal(1, clicks);

        // Keyboard: the header has the focus cue; Enter toggles again, Tab moves to the action.
        Assert.True(card.Focused);
        WindowOf(form).KeyPress(Keys.Home);
        WindowOf(form).KeyPress(Keys.Enter);
        Assert.False(card.Selected);
        WindowOf(form).KeyPress(Keys.Tab);
        WindowOf(form).KeyPress(Keys.Space);
        Assert.Equal(["open0", "open0"], actions);
    }

    [Fact]
    public void ActionCardList_MaterializesAWindow_AndFollowsScrolling()
    {
        ActionCardList list = new() { WindowSize = 8 };
        List<Milestone> records = Enumerable.Range(1, 50).Select(i => new Milestone { Title = "Milestone " + i, Description = "Step " + i, Meta = "Roadmap" }).ToList();
        int created = 0;
        list.CardCreated += (s, e) => created++;
        list.DataSource = records;
        using Form form = Host(list, new Size(520, 400));
        Assert.Equal(50, list.ItemCount);
        Assert.Equal(8, list.MaterializedCount);
        Assert.Equal("Milestone 1", list.GetCard(0)!.Title);

        List<int> clicked = [];
        list.ItemClick += (s, e) => clicked.Add(e.Index);
        ActionCard first = list.GetCard(0)!;
        ClickAt(first, new Point(40, 20));
        Assert.Equal([0], clicked);

        list.ScrollOffset = 30 * (108 + 8);
        DoEvents();
        Assert.Null(list.GetCard(0));
        Assert.NotNull(list.GetCard(30));
        Assert.Equal(8, list.MaterializedCount);
        Assert.Equal(0, list.GetCard(30)!.Top);
        Assert.True(created > 8);
    }

    public sealed class Milestone
    {
        public string Title { get; set; } = "";

        public string Description { get; set; } = "";

        public string Meta { get; set; } = "";
    }

    [Fact]
    public void ActionCard_Snapshots()
    {
        SnapshotThemes("actioncard", new Size(620, 400), () =>
        {
            Panel panel = new();
            ActionCard a = CreateCard("Quarterly planning", ActionCardTone.Primary, "In review", ActionCardTone.Warning, primary: true);
            a.Bounds = new Rectangle(0, 0, 596, 112);
            ActionCard b = CreateCard("Design handoff", ActionCardTone.Success, "Ready", ActionCardTone.Success, primary: false);
            b.Description = "The new customer workspace is ready for development.";
            b.Meta = "Design · 8 screens";
            b.Selectable = true;
            b.Selected = true;
            b.Bounds = new Rectangle(0, 124, 596, 112);
            ActionCardList list = new() { ItemHeight = 92, DataSource = new[] { new Milestone { Title = "Build", Description = "Milestone 1", Meta = "Roadmap" }, new Milestone { Title = "Review", Description = "Milestone 2", Meta = "Roadmap" } } };
            list.Bounds = new Rectangle(0, 248, 596, 128);
            panel.Controls.AddRange([a, b, list]);
            return panel;
        });
    }

    // ---------------------------------------------------------------------------------------------------------
    // DiffViewer
    // ---------------------------------------------------------------------------------------------------------

    public sealed class Customer
    {
        public string Company { get; set; } = "";

        public string Status { get; set; } = "";

        public string Owner { get; set; } = "";

        public string Region { get; set; } = "";
    }

    private static DiffViewer CreateDiffViewer()
    {
        DiffViewer viewer = new()
        {
            Text = "Customer changes",
            Caption = "Edited today by Maya Chen",
            AllowRevert = true,
            OldValue = new Customer { Company = "Northwind", Status = "Prospect", Owner = "Maya Chen", Region = "East" },
            NewValue = new Customer { Company = "Northwind Labs", Status = "Customer", Owner = "Maya Chen", Region = "West" },
        };
        viewer.Fields.Add(new DiffField { Name = "Company" });
        viewer.Fields.Add(new DiffField { Name = "Status" });
        viewer.Fields.Add(new DiffField { Name = "Owner" });
        viewer.Fields.Add(new DiffField { Name = "Region", AllowRevert = false });
        return viewer;
    }

    [Fact]
    public void DiffViewer_ComparesFields_ClickRevertAndToggle()
    {
        DiffViewer viewer = CreateDiffViewer();
        using Form form = Host(viewer, new Size(620, 320));
        List<string> events = [];
        viewer.FieldClick += (s, e) => events.Add("field:" + e.Field.Name + ":" + e.IsChanged);
        viewer.RevertClick += (s, e) => events.Add("revert:" + e.Field.Name + ":" + e.OldValue);
        Assert.Equal(4, viewer.DisplayedRowCount);
        Assert.True(viewer.GetRevertBounds(2).IsEmpty); // unchanged
        Assert.True(viewer.GetRevertBounds(3).IsEmpty); // AllowRevert = false

        ClickAt(viewer, Center(viewer.GetFieldBounds(2)));
        ClickAt(viewer, Center(viewer.GetRevertBounds(0)));
        Assert.Equal(["field:Owner:False", "revert:Company:Northwind"], events);

        ClickAt(viewer, Center(viewer.GetToggleBounds()));
        Assert.False(viewer.ShowUnchanged);
        Assert.Equal(3, viewer.DisplayedRowCount);

        // Without Fields: every readable property, sorted; IgnoreFields filters.
        viewer.Fields.Clear();
        viewer.IgnoreFields = ["Owner"];
        viewer.ShowUnchanged = true;
        Assert.Equal(3, viewer.DisplayedRowCount);
    }

    [Fact]
    public void DiffViewer_Snapshots()
    {
        SnapshotThemes("diffviewer", new Size(640, 470), () =>
        {
            Panel panel = new();
            DiffViewer side = CreateDiffViewer();
            side.Bounds = new Rectangle(0, 0, 616, 250);
            DiffViewer inline = CreateDiffViewer();
            inline.Mode = DiffViewerMode.Inline;
            inline.ShowUnchanged = false;
            inline.Bounds = new Rectangle(0, 260, 380, 186);
            panel.Controls.AddRange([side, inline]);
            return panel;
        });
    }

    // ---------------------------------------------------------------------------------------------------------
    // DropZone
    // ---------------------------------------------------------------------------------------------------------

    private static string TempFile(string name, string content)
    {
        string directory = Path.Combine(Path.GetTempPath(), "wfnt-dropzone-" + Environment.ProcessId);
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void DropZone_ValidatesQueuesAndUploadsDroppedFiles()
    {
        DropZone zone = new() { AllowedExtensions = ["csv", ".txt"], MaxFileSize = 100 };
        using Form form = Host(zone, new Size(520, 360));
        List<string> events = [];
        string? content = null;
        zone.FilesAdded += (s, e) => events.Add("added:" + e.File.Name);
        zone.ValidationFailed += (s, e) => events.Add("invalid:" + e.File.Name + ":" + e.Message);
        zone.UploadCompleted += (s, e) =>
        {
            using StreamReader reader = new(e.UploadedFile.InputStream);
            content = reader.ReadToEnd();
            events.Add("completed:" + e.File.Name + ":" + e.UploadedFile.ContentType);
        };

        string csv = TempFile("orders.csv", "a,b,c");
        string image = TempFile("photo.png", "png");
        string large = TempFile("big.txt", new string('x', 200));

        // A platform file drop (the SDL backend calls OnFilesDropped) on the zone.
        Point p = InWindow(zone, new Point(40, 40));
        ((Platform.IPlatformWindowSink)WindowOf(form).Sink).OnFilesDropped(p, [csv, image, large]);
        DoEvents();
        Assert.Equal(["added:orders.csv", "invalid:photo.png:File type not allowed.", "invalid:big.txt:File exceeds the maximum size.", "completed:orders.csv:text/csv"], events);
        Assert.Equal("a,b,c", content);
        Assert.Equal([("orders.csv", "Completed"), ("photo.png", "Invalid"), ("big.txt", "Invalid")], zone.Entries);

        // Remove a row with its × button.
        List<string> removed = [];
        zone.FileRemoved += (s, e) => removed.Add(e.File.Name);
        ClickAt(zone, Center(zone.GetEntryBounds(0).Remove));
        Assert.Equal(["orders.csv"], removed);
        Assert.Equal(2, zone.Entries.Count);
        zone.Clear();
        Assert.Empty(zone.Entries);
    }

    [Fact]
    public void DropZone_Browse_ManualUpload_AndSingleFile()
    {
        DropZone zone = new() { UploadMode = DropZoneUploadMode.Manual, Multiple = false };
        using Form form = Host(zone, new Size(520, 360));
        string a = TempFile("a.txt", "A");
        string b = TempFile("b.txt", "B");
        zone.Browse += (s, e) =>
        {
            Assert.False(e.Multiple);
            e.FileNames.Add(a);
        };

        int completed = 0;
        zone.UploadCompleted += (s, e) => completed++;
        ClickAt(zone, Center(zone.GetBrowseBounds()));
        Assert.Equal([("a.txt", "Queued")], zone.Entries);
        Assert.Equal(0, completed);

        // Multiple = false: a second file is rejected.
        zone.AddFiles(b);
        Assert.Equal("Invalid", zone.Entries[1].Status);

        zone.Upload();
        DoEvents();
        Assert.Equal(1, completed);
        Assert.Equal("Completed", zone.Entries[0].Status);

        List<string> clicked = [];
        zone.FileClick += (s, e) => clicked.Add(e.File.Name);
        ClickAt(zone, new Point(zone.GetEntryBounds(0).Action.X + 60, zone.GetEntryBounds(0).Action.Y + 10));
        Assert.Equal(["a.txt"], clicked);
    }

    [Fact]
    public void DropZone_Snapshots()
    {
        string csv = TempFile("quarterly-report.csv", new string('x', 4200));
        string png = TempFile("diagram.png", "x");
        SnapshotThemes("dropzone", new Size(560, 420), () =>
        {
            Panel panel = new();
            DropZone zone = new() { SubHintText = "CSV or Excel files up to 10 MB", AllowedExtensions = [".csv", ".xlsx"], Bounds = new Rectangle(0, 0, 536, 300) };
            DropZone compact = new() { Compact = true, SubHintText = "Attach a signed contract", UploadMode = DropZoneUploadMode.Manual, Bounds = new Rectangle(0, 310, 536, 86) };
            panel.Controls.AddRange([zone, compact]);
            return panel;
        }, panel =>
        {
            DropZone zone = (DropZone)panel.Controls[0];
            zone.AddFiles(csv, png);
            DoEvents();
        });
    }

    // ---------------------------------------------------------------------------------------------------------
    // CommandPalette
    // ---------------------------------------------------------------------------------------------------------

    private static CommandPalette CreatePalette()
    {
        CommandPalette palette = new();
        palette.Commands.Add(new PaletteCommand { Text = "New project", Description = "Create an empty workspace", Category = "Projects", Shortcut = "Ctrl+N", Icon = "icon-new" });
        palette.Commands.Add(new PaletteCommand { Text = "Open recent", Description = "Reopen a recent project", Category = "Projects" });
        palette.Commands.Add(new PaletteCommand { Text = "Invite member", Description = "Send an invitation by email", Category = "Team", Keywords = "people user" });
        palette.Commands.Add(new PaletteCommand { Text = "Archive project", Category = "Projects", Enabled = false });
        palette.Commands.Add(new PaletteCommand { Text = "Toggle dark mode", Category = "Settings", Shortcut = "Ctrl+Shift+L" });
        return palette;
    }

    private static Form PaletteHost()
    {
        Form form = new() { ClientSize = new Size(760, 520), FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(20, 20) };
        form.Controls.Add(new TextBox { Bounds = new Rectangle(10, 10, 200, 23) });
        form.Show();
        DoEvents();
        return form;
    }

    [Fact]
    public void CommandPalette_ShortcutOpens_FiltersAndExecutesWithKeyboard()
    {
        using Form form = PaletteHost();
        using CommandPalette palette = CreatePalette();
        List<string> events = [];
        palette.Opened += (s, e) => events.Add("opened");
        palette.Closed += (s, e) => events.Add("closed");
        palette.QueryChanged += (s, e) => events.Add("query:" + e.Query);
        palette.CommandExecuted += (s, e) => events.Add("executed:" + e.Command.Text + ":" + e.Query);
        TextBox editor = (TextBox)form.Controls[0];
        editor.Focus();

        WindowOf(form).KeyPress(Keys.Control | Keys.K);
        DoEvents();
        Assert.True(palette.IsOpen);
        Assert.NotNull(palette.PopupControl);
        Assert.True(palette.SearchBox!.Focused);
        Assert.Equal(["New project", "Open recent", "Archive project", "Invite member", "Toggle dark mode"], palette.VisibleRows.Select(r => r.Text));
        Assert.Equal(["PROJECTS", "PROJECTS", "PROJECTS", "TEAM", "SETTINGS"], palette.VisibleRows.Select(r => r.Group));
        Assert.True(palette.VisibleRows[0].Selected);

        // Typing filters (every word must match text, description, category or keywords).
        WindowOf(form).Type("people");
        DoEvents();
        Assert.Equal(["Invite member"], palette.VisibleRows.Select(r => r.Text));
        Assert.Contains("query:people", events);

        WindowOf(form).KeyPress(Keys.Enter);
        DoEvents();
        Assert.False(palette.IsOpen);
        Assert.Null(palette.PopupControl);
        Assert.Equal("executed:Invite member:people", events[^1]);
        Assert.Equal("closed", events[^2]);
        Assert.True(editor.Focused);

        // Reopen: the executed command is listed under Recent; Down skips the disabled command.
        palette.Show();
        DoEvents();
        Assert.Equal(("RECENT", "Invite member", true), palette.VisibleRows[0]);
        WindowOf(form).KeyPress(Keys.Down);
        WindowOf(form).KeyPress(Keys.Down);
        WindowOf(form).KeyPress(Keys.Down);
        Assert.Equal("Toggle dark mode", palette.VisibleRows.Single(r => r.Selected).Text);

        // Escape closes.
        WindowOf(form).KeyPress(Keys.Escape);
        DoEvents();
        Assert.False(palette.IsOpen);
    }

    [Fact]
    public void CommandPalette_PopupWindow_IsSizedToThePalette()
    {
        using Form form = PaletteHost();
        using CommandPalette palette = CreatePalette();
        palette.Show("zzzz");
        DoEvents();
        Control popup = palette.PopupControl!;
        HeadlessWindow window = WindowOf(popup);

        // The window has exactly the palette's bounds, and its rounded corners are see-through.
        Assert.Equal(popup.Bounds, window.Bounds);
        Assert.True(window.Options.Transparent);
        Assert.Equal(0, window.Surface!.GetPixel(0, 0).A);
        int shortHeight = popup.Height;

        // Growing (the query matches more commands) and shrinking again resize the window with the palette.
        palette.SearchBox!.Text = string.Empty;
        DoEvents();
        Assert.True(popup.Height > shortHeight);
        Assert.Equal(popup.Bounds, window.Bounds);
        Assert.Equal(popup.Size, window.Surface!.Size);
        palette.SearchBox.Text = "zzzz";
        DoEvents();
        Assert.Equal(shortHeight, popup.Height);
        Assert.Equal(popup.Bounds, window.Bounds);
        Assert.Equal(popup.Size, window.Surface!.Size);
    }

    [Fact]
    public void CommandPalette_MouseExecute_AndServerFilter()
    {
        using Form form = PaletteHost();
        using CommandPalette palette = CreatePalette();
        palette.FilterMode = CommandFilterMode.Server;
        palette.QueryChanged += (s, e) => e.Results = palette.Commands.Where(c => c.Text.StartsWith(e.Query, StringComparison.OrdinalIgnoreCase));
        PaletteCommand? executed = null;
        palette.CommandExecuted += (s, e) => executed = e.Command;
        palette.Show("tog");
        DoEvents();
        Assert.Equal(["Toggle dark mode"], palette.VisibleRows.Select(r => r.Text));
        Control popup = palette.PopupControl!;
        Rectangle row = palette.GetRowBounds(0);
        WindowOf(popup).Click(row.X + 30, row.Y + 10);
        DoEvents();
        Assert.Equal("Toggle dark mode", executed?.Text);
        Assert.False(palette.IsOpen);

        // A click outside closes the palette.
        palette.Show();
        DoEvents();
        WindowOf(form).Click(700, 500);
        DoEvents();
        Assert.False(palette.IsOpen);
    }

    [Fact]
    public void CommandPalette_Snapshots()
    {
        try
        {
            foreach (string theme in s_themes)
            {
                Application.SetTheme(theme);
                using Form form = PaletteHost();
                using CommandPalette palette = CreatePalette();
                palette.Show();
                DoEvents();
                using Bitmap _ = (Bitmap)Snapshot(palette.PopupControl!, $"modern-commandpalette-{theme}").Clone();
                palette.Hide();
            }
        }
        finally
        {
            Application.ResetTheme();
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // QueryBuilder
    // ---------------------------------------------------------------------------------------------------------

    private static QueryBuilder CreateQueryBuilder()
    {
        QueryBuilder builder = new();
        builder.Fields.Add(new FilterField("Name", "Name"));
        builder.Fields.Add(new FilterField("Amount", "Amount", FilterFieldType.Number));
        builder.Fields.Add(new FilterField("Status", "Status", FilterFieldType.Choice, ["Open", "Won", "Lost"]));
        builder.Fields.Add(new FilterField("Closed", "Closed", FilterFieldType.Date));
        QueryGroup root = new() { Logic = QueryLogic.And };
        root.Rules.Add(new QueryRule("Status", QueryOperator.Equal, "Open"));
        root.Rules.Add(new QueryRule("Amount", QueryOperator.GreaterThan, "1000"));
        QueryGroup nested = new() { Logic = QueryLogic.Or };
        nested.Rules.Add(new QueryRule("Name", QueryOperator.Contains, "Corp"));
        nested.Rules.Add(new QueryRule("Closed", QueryOperator.IsNull));
        root.Groups.Add(nested);
        builder.Root = root;
        return builder;
    }

    [Fact]
    public void QueryBuilder_ModelExpressionAndJson()
    {
        QueryBuilder builder = CreateQueryBuilder();
        Assert.Equal("([Status] = 'Open' AND [Amount] > 1000 AND ([Name] CONTAINS 'Corp' OR [Closed] IS NULL))", builder.ToExpression());
        string json = builder.ToJson();
        QueryBuilder copy = CreateQueryBuilder();
        copy.Root = new QueryGroup();
        copy.FromJson(json);
        Assert.Equal(builder.ToExpression(), copy.ToExpression());
        Assert.Throws<ArgumentException>(() => builder.Root.Rules.Add(new QueryRule("Amount", QueryOperator.Contains, "x")));
        Assert.Throws<ArgumentException>(() => builder.Root.Rules[1].Value = "abc");
        Assert.Equal("1000", builder.Root.Rules[1].Value);
    }

    [Fact]
    public void QueryBuilder_EditorsEditTheModel()
    {
        QueryBuilder builder = CreateQueryBuilder();
        using Form form = Host(builder, new Size(620, 520));
        int changes = 0;
        List<string> added = [], removed = [];
        builder.QueryChanged += (s, e) => changes++;
        builder.RuleAdded += (s, e) => added.Add(e.Rule.Field);
        builder.RuleRemoved += (s, e) => removed.Add(e.Rule.Field);

        // ANY on the root group.
        Control any = builder.GetEditor("logic::Or")!;
        ClickAt(any, new Point(5, 5));
        DoEvents();
        Assert.Equal(QueryLogic.Or, builder.Root.Logic);

        // + Rule adds a rule on the first field; × removes it.
        ClickAt(builder.GetEditor("addRule:")!, new Point(5, 5));
        DoEvents();
        Assert.Equal(["Name"], added);
        Assert.Equal(3, builder.Root.Rules.Count);
        ClickAt(builder.GetEditor("rule::2:remove")!, new Point(5, 5));
        DoEvents();
        Assert.Equal(["Name"], removed);

        // The amount literal: invalid text is not committed; a valid number is committed on Enter.
        TextBox amount = (TextBox)builder.GetEditor("rule::1:value")!;
        amount.Focus();
        amount.Text = "12x";
        WindowOf(form).KeyPress(Keys.Enter);
        DoEvents();
        Assert.Equal("1000", builder.Root.Rules[1].Value);
        amount = (TextBox)builder.GetEditor("rule::1:value")!;
        amount.Text = "2500";
        amount.Focus();
        WindowOf(form).KeyPress(Keys.Enter);
        DoEvents();
        Assert.Equal("2500", builder.Root.Rules[1].Value);
        Assert.True(builder.GetEditor("rule::1:value")!.Focused); // focus survives the rebuild

        // The status choice through its ComboBox.
        ComboBox status = (ComboBox)builder.GetEditor("rule::0:value")!;
        status.SelectedIndex = 1;
        DoEvents();
        Assert.Equal("Won", builder.Root.Rules[0].Value);

        // Changing the comparison of the nested text rule.
        ComboBox comparison = (ComboBox)builder.GetEditor("rule:0:0:operator")!;
        comparison.SelectedIndex = comparison.Items.IndexOf("starts with");
        DoEvents();
        Assert.Equal(QueryOperator.StartsWith, builder.Root.Groups[0].Rules[0].Operator);

        // + Group is disabled at MaxDepth.
        builder.MaxDepth = 1;
        DoEvents();
        Assert.False(builder.GetEditor("addGroup:0")!.Enabled);
        Assert.True(builder.GetEditor("addGroup:")!.Enabled);
        Assert.True(changes >= 6);
    }

    [Fact]
    public void QueryBuilder_Snapshots()
    {
        SnapshotThemes("querybuilder", new Size(640, 470), CreateQueryBuilder, control =>
        {
            DoEvents();
            ((TextBox)((QueryBuilder)control).GetEditor("rule::1:value")!).Text = "12x";
            DoEvents();
        });
    }
}
