// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace AllControls.Pages;

/// <summary>
///  The workflow modern controls: Stepper (a wizard with validation), ApprovalTrail, Timeline (hundreds of events, load
///  more), ActionCard, ActionCardList (thousands of cards, virtualized), QueryBuilder (filtering thousands of deals),
///  DiffViewer (edits of a deal with revert), DropZone and a CommandPalette.
/// </summary>
public sealed class ModernWorkflowPage : DemoPage
{
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Alignment = TabAlignment.Right, Multiline = true, Name = "WorkflowTabs" };
    private readonly Stepper _stepper = new() { Name = "Wizard", Dock = DockStyle.Top, Height = 84, AllowStepClick = true };
    private readonly Label _stepContent = new() { Name = "StepContent", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = new Font(Control.DefaultFont.FontFamily, 13f) };
    private readonly CheckBox _accept = new() { Text = "I accept the terms (required to leave step 2)", AutoSize = true, Name = "AcceptTerms" };
    private readonly ApprovalTrail _trail = new() { Name = "Approvals", Dock = DockStyle.Fill };
    private readonly Timeline _timeline = new() { Name = "Activity", Dock = DockStyle.Fill, Grouping = TimelineGrouping.ByDay, HasMoreItems = true };
    private readonly ActionCardList _cards = new() { Name = "CardList", Dock = DockStyle.Fill, ItemHeight = 96, WindowSize = 12 };
    private readonly ActionCard _card = new() { Name = "FeaturedCard", Dock = DockStyle.Top, Height = 116, Selectable = true, Elevation = ActionCardElevation.Raised };
    private readonly QueryBuilder _query = new() { Name = "Query", Dock = DockStyle.Fill };
    private readonly ListView _deals = new() { Name = "Deals", Dock = DockStyle.Fill, View = View.Details, VirtualMode = true, FullRowSelect = true, GridLines = true };
    private readonly Label _queryText = new() { Name = "QueryText", Dock = DockStyle.Top, Height = 40, Font = new Font(FontFamily.GenericMonospace, 9f) };
    private readonly DiffViewer _diff = new() { Name = "Diff", Dock = DockStyle.Fill, AllowRevert = true, Text = "Changes of the deal", ShowUnchanged = true };
    private readonly DropZone _drop = new() { Name = "Files", Dock = DockStyle.Fill, AllowedExtensions = [".csv", ".txt", ".json"], MaxFileSize = 1_000_000, SubHintText = "CSV, TXT or JSON up to 1 MB" };
    private readonly CommandPalette _palette = new() { PlaceholderText = "Search the deal commands" };
    private readonly List<Deal> _allDeals;
    private List<Deal> _shown;
    private Deal? _edited;
    private Deal? _original;
    private int _timelineLoaded;
    private int _dropFiles;

    /// <summary>A sales opportunity (the QueryBuilder and DiffViewer data).</summary>
    public sealed class Deal
    {
        public string Name { get; set; } = string.Empty;

        public string Owner { get; set; } = string.Empty;

        public string Stage { get; set; } = string.Empty;

        public decimal Amount { get; set; }

        public DateTime Closing { get; set; }

        public string City { get; set; } = string.Empty;

        public Deal Clone() => (Deal)MemberwiseClone();
    }

    public ModernWorkflowPage(DemoContext context) : base(context)
    {
        Random random = new(31);
        string[] stages = ["Lead", "Qualified", "Proposal", "Negotiation", "Won", "Lost"];
        _allDeals = [.. Enumerable.Range(0, Context.Count(5000, 100)).Select(i => new Deal
        {
            Name = $"{DemoData.Company(random)} — {DemoData.Pick(random, DemoData.Products)}",
            Owner = $"{DemoData.Pick(random, DemoData.FirstNames)} {DemoData.Pick(random, DemoData.LastNames)}",
            Stage = DemoData.Pick(random, stages),
            Amount = random.Next(5, 2000) * 100,
            Closing = Context.Now.Date.AddDays(random.Next(-120, 240)),
            City = DemoData.Pick(random, DemoData.Cities).Name,
        })];
        _shown = _allDeals;

        AddTab("Stepper and approvals", CreateWizard());
        AddTab("Timeline and cards", CreateTimeline());
        AddTab("QueryBuilder and DiffViewer", CreateQuery());
        AddTab("DropZone and CommandPalette", CreateFiles());
        Controls.Add(_tabs);
    }

    public override string Counts => $"Step {_stepper.ActiveIndex + 1}/{_stepper.Steps.Count} — timeline: {_timeline.Items.Count} events — cards: {_cards.ItemCount:N0} ({_cards.MaterializedCount} materialized) — deals: {_shown.Count:N0} of {_allDeals.Count:N0} — files: {_dropFiles}";

    private void AddTab(string text, Control content)
    {
        TabPage page = new(text) { Padding = new Padding(6) };
        page.Controls.Add(content);
        _tabs.TabPages.Add(page);
    }

    // Wizard and approvals ----------------------------------------------------------------------------------------------

    private Control CreateWizard()
    {
        SplitContainer split = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Name = "WizardSplit" };
        string[] titles = ["Account", "Terms", "Billing", "Delivery", "Review"];
        string[] descriptions = ["Company and contacts", "Read and accept", "Payment method", "Choose a date", "Sign and submit"];
        for (int i = 0; i < titles.Length; i++)
        {
            _stepper.Steps.Add(new Step { Text = titles[i], Description = descriptions[i], Optional = i == 3 });
        }

        _stepper.ActiveIndex = 0;
        _stepper.Validating += (s, e) =>
        {
            // Leaving the terms step forward needs the check box.
            if (e.Index == 1 && e.TargetIndex > 1 && !_accept.Checked)
            {
                e.Cancel = true;
                _stepper.Steps[1].State = StepState.Error;
                Context.Log("Accept the terms first");
            }
        };
        _stepper.ActiveIndexChanged += (s, e) => UpdateStep();
        Panel wizard = new() { Dock = DockStyle.Fill };
        FlowLayoutPanel buttons = new() { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.AddRange([Command("Next", (s, e) => _stepper.Next(), "WizardNext"), Command("Back", (s, e) => _stepper.Previous(), "WizardBack"), _accept]);
        CheckBox vertical = new() { Text = "Vertical", AutoSize = true };
        vertical.CheckedChanged += (s, e) =>
        {
            _stepper.Orientation = vertical.Checked ? Orientation.Vertical : Orientation.Horizontal;
            _stepper.Dock = vertical.Checked ? DockStyle.Left : DockStyle.Top;
            _stepper.Width = 220;
        };
        ComboBox appearance = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
        appearance.Items.AddRange([.. Enum.GetNames<StepperAppearance>()]);
        appearance.SelectedIndex = 0;
        appearance.SelectedIndexChanged += (s, e) => _stepper.Appearance = Enum.Parse<StepperAppearance>((string)appearance.SelectedItem!);
        buttons.Controls.AddRange([vertical, appearance]);
        wizard.Controls.Add(_stepContent);
        wizard.Controls.Add(_stepper);
        wizard.Controls.Add(buttons);
        split.Panel1.Controls.Add(wizard);

        DateTime day = Context.Now.AddDays(-3);
        _trail.Steps.Add(new ApprovalStep { Text = "Maria Lopez", SubText = "Team lead", State = ApprovalState.Approved, Date = day.AddHours(2), Comment = "Fits the quarter budget." });
        _trail.Steps.Add(new ApprovalStep { Text = "Ken Adams", SubText = "Finance", State = ApprovalState.Pending });
        _trail.Steps.Add(new ApprovalStep { Text = "Sofia Rossi", SubText = "Director", State = ApprovalState.Waiting });
        _trail.Steps.Add(new ApprovalStep { Text = "Legal", SubText = "Contract review", State = ApprovalState.Waiting });
        _trail.Approved += (s, e) => Decide(e.Index, approve: true);
        _trail.Rejected += (s, e) => Decide(e.Index, approve: false);
        _trail.CommentClick += (s, e) => Context.Log("Comment: " + e.Step.Comment);
        Panel trail = new() { Dock = DockStyle.Fill };
        trail.Controls.Add(_trail);
        trail.Controls.Add(CommandBar(Command("Reset approvals", (s, e) => ResetApprovals(), "ResetApprovals")));
        split.Panel2.Controls.Add(trail);
        SplitAt(split, 0.45);
        UpdateStep();
        return split;
    }

    private void UpdateStep()
    {
        for (int i = 0; i < _stepper.Steps.Count; i++)
        {
            _stepper.Steps[i].State = i < _stepper.ActiveIndex ? StepState.Completed : i == _stepper.ActiveIndex ? StepState.Active : StepState.Pending;
        }

        Step step = _stepper.Steps[_stepper.ActiveIndex];
        _stepContent.Text = $"Step {_stepper.ActiveIndex + 1}: {step.Text}\n{step.Description}";
        NotifyCounts();
    }

    /// <summary>Approves or rejects the pending step: the next one becomes pending.</summary>
    public void Decide(int index, bool approve)
    {
        ApprovalStep step = _trail.Steps[index];
        step.State = approve ? ApprovalState.Approved : ApprovalState.Rejected;
        step.Date = Context.Now;
        step.Comment = approve ? "Approved from the sample." : "Rejected from the sample.";
        if (approve && index + 1 < _trail.Steps.Count)
        {
            _trail.Steps[index + 1].State = ApprovalState.Pending;
        }

        Context.Log($"{step.Text}: {step.State}");
    }

    private void ResetApprovals()
    {
        for (int i = 1; i < _trail.Steps.Count; i++)
        {
            _trail.Steps[i].State = i == 1 ? ApprovalState.Pending : ApprovalState.Waiting;
            _trail.Steps[i].Comment = string.Empty;
            _trail.Steps[i].Date = null;
        }
    }

    // Timeline and cards ------------------------------------------------------------------------------------------------

    private Control CreateTimeline()
    {
        SplitContainer split = new() { Dock = DockStyle.Fill, Name = "TimelineSplit" };
        LoadTimeline(Context.Count(200, 40));
        _timeline.LoadMore += (s, e) => LoadTimeline(Context.Count(100, 20));
        _timeline.ItemClick += (s, e) => Context.Log("Event: " + e.Item.Title);
        Panel left = new() { Dock = DockStyle.Fill };
        left.Controls.Add(_timeline);
        left.Controls.Add(CommandBar(
            Command("Add event", (s, e) => AddTimelineEvent(), "AddEvent"),
            Command("Load more", (s, e) => LoadTimeline(Context.Count(100, 20))),
            Command("Clear", (s, e) => { _timeline.Items.Clear(); _timelineLoaded = 0; NotifyCounts(); })));
        split.Panel1.Controls.Add(left);

        _card.Title = "Quarterly planning";
        _card.Description = "Review the roadmap and approve the next milestone.";
        _card.Meta = "Product · Updated today";
        _card.Icon = "icon-calendar";
        _card.Badge = "In review";
        _card.BadgeTone = ActionCardTone.Warning;
        _card.IconTone = ActionCardTone.Primary;
        _card.Actions.Add(new CardAction { Text = "Approve", Primary = true, Name = "approve" });
        _card.Actions.Add(new CardAction { Text = "Later", Name = "later" });
        _card.ActionClick += (s, e) => Context.Log("Card action: " + e.Action.Name);
        _card.SelectedChanged += (s, e) => Context.Log("Card selected: " + _card.Selected);
        Random random = new(40);
        string[] tones = ["Primary", "Success", "Warning", "Danger", "Neutral"];
        _cards.DataSource = Enumerable.Range(0, Context.Count(2000, 50)).Select(i => new ActionCardItem
        {
            Title = $"Milestone {i + 1}: {DemoData.Pick(random, DemoData.Words)} {DemoData.Pick(random, DemoData.Words)}",
            Description = DemoData.Sentence(random, 8, 14),
            Meta = $"{DemoData.Pick(random, DemoData.Departments)} · due {Context.Now.AddDays(random.Next(1, 200)):d}",
            Badge = random.Next(4) == 0 ? "Blocked" : string.Empty,
            BadgeTone = "Danger",
            IconTone = DemoData.Pick(random, tones),
            Icon = "icon-calendar",
        }).ToList();
        _cards.ItemClick += (s, e) => Context.Log($"Card {e.Index + 1} clicked");
        Panel right = new() { Dock = DockStyle.Fill };
        right.Controls.Add(_cards);
        right.Controls.Add(new Label { Text = "ActionCardList: thousands of cards, only a window of them exists", Dock = DockStyle.Top, Height = 24, TextAlign = ContentAlignment.BottomLeft });
        right.Controls.Add(_card);
        split.Panel2.Controls.Add(right);
        SplitAt(split, 0.45);
        return split;
    }

    private void LoadTimeline(int count)
    {
        Random random = new(100 + _timelineLoaded);
        string[] titles = ["Order placed", "Payment captured", "Shipment delayed", "Address check failed", "Ticket opened", "Contract signed", "Invoice sent", "Deployment finished"];
        TimelineTone[] tones = [TimelineTone.Primary, TimelineTone.Success, TimelineTone.Warning, TimelineTone.Danger, TimelineTone.Primary, TimelineTone.Success, TimelineTone.Primary, TimelineTone.Success];
        DateTime start = Context.Now.AddHours(-_timelineLoaded * 5);
        for (int i = 0; i < count; i++)
        {
            int kind = random.Next(titles.Length);
            _timeline.Items.Add(new TimelineItem(start.AddHours(-i * 5 - random.Next(0, 4)), titles[kind]) { Description = $"#{4500 + _timelineLoaded + i} — {DemoData.Sentence(random, 4, 9)}", Tone = tones[kind] });
        }

        _timelineLoaded += count;
        _timeline.HasMoreItems = _timelineLoaded < Context.Count(600, 100);
        NotifyCounts();
    }

    public void AddTimelineEvent()
    {
        _timeline.Prepend(new TimelineItem(Context.Now.AddMinutes(_timeline.Items.Count), "Manual note") { Description = "Added from the sample", Tone = TimelineTone.Primary });
        NotifyCounts();
    }

    /// <summary>The record shape of the ActionCardList data.</summary>
    public sealed class ActionCardItem
    {
        public string Title { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public string Meta { get; set; } = string.Empty;

        public string Badge { get; set; } = string.Empty;

        public string BadgeTone { get; set; } = string.Empty;

        public string IconTone { get; set; } = string.Empty;

        public string Icon { get; set; } = string.Empty;
    }

    // QueryBuilder and DiffViewer ---------------------------------------------------------------------------------------

    private Control CreateQuery()
    {
        SplitContainer outer = new() { Dock = DockStyle.Fill, Name = "QuerySplit" };
        _query.Fields.Add(new FilterField(nameof(Deal.Name), "Name"));
        _query.Fields.Add(new FilterField(nameof(Deal.Owner), "Owner"));
        _query.Fields.Add(new FilterField(nameof(Deal.Stage), "Stage", FilterFieldType.Choice, ["Lead", "Qualified", "Proposal", "Negotiation", "Won", "Lost"]));
        _query.Fields.Add(new FilterField(nameof(Deal.Amount), "Amount", FilterFieldType.Number));
        _query.Fields.Add(new FilterField(nameof(Deal.Closing), "Closing", FilterFieldType.Date));
        _query.Fields.Add(new FilterField(nameof(Deal.City), "City"));
        QueryGroup root = new() { Logic = QueryLogic.And };
        root.Rules.Add(new QueryRule(nameof(Deal.Amount), QueryOperator.GreaterThanOrEqual, "50000"));
        QueryGroup stages = new() { Logic = QueryLogic.Or };
        stages.Rules.Add(new QueryRule(nameof(Deal.Stage), QueryOperator.Equal, "Proposal"));
        stages.Rules.Add(new QueryRule(nameof(Deal.Stage), QueryOperator.Equal, "Negotiation"));
        root.Groups.Add(stages);
        _query.Root = root;
        _query.QueryChanged += (s, e) => ApplyQuery();
        Panel left = new() { Dock = DockStyle.Fill };
        left.Controls.Add(_query);
        left.Controls.Add(_queryText);
        outer.Panel1.Controls.Add(left);

        SplitContainer right = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Name = "DealSplit" };
        _deals.Columns.Add("Deal", 260);
        _deals.Columns.Add("Owner", 130);
        _deals.Columns.Add("Stage", 90);
        _deals.Columns.Add("Amount", 90, HorizontalAlignment.Right);
        _deals.Columns.Add("Closing", 90);
        _deals.RetrieveVirtualItem += (s, e) =>
        {
            Deal deal = _shown[e.ItemIndex];
            e.Item = new ListViewItem([deal.Name, deal.Owner, deal.Stage, deal.Amount.ToString("N0", CultureInfo.CurrentCulture), deal.Closing.ToString("d", CultureInfo.CurrentCulture)]);
        };
        _deals.SelectedIndexChanged += (s, e) =>
        {
            if (_deals.SelectedIndices.Count == 1)
            {
                SelectDeal(_shown[_deals.SelectedIndices[0]]);
            }
        };
        right.Panel1.Controls.Add(_deals);
        _diff.Fields.Add(new DiffField { Name = nameof(Deal.Stage) });
        _diff.Fields.Add(new DiffField { Name = nameof(Deal.Amount), Format = "N0" });
        _diff.Fields.Add(new DiffField { Name = nameof(Deal.Closing), Format = "d" });
        _diff.Fields.Add(new DiffField { Name = nameof(Deal.Owner) });
        _diff.Fields.Add(new DiffField { Name = nameof(Deal.City), AllowRevert = false });
        _diff.RevertClick += (s, e) => Revert(e.Field.Name);
        Panel diff = new() { Dock = DockStyle.Fill };
        diff.Controls.Add(_diff);
        diff.Controls.Add(CommandBar(Command("Edit the selected deal", (s, e) => EditDeal(), "EditDeal"), Command("Revert all", (s, e) => RevertAll())));
        right.Panel2.Controls.Add(diff);
        outer.Panel2.Controls.Add(right);
        SplitAt(outer, 0.42);
        SplitAt(right, 0.5);
        ApplyQuery();
        if (_shown.Count > 0)
        {
            SelectDeal(_shown[0]);
        }

        return outer;
    }

    /// <summary>Filters the deals with the query tree (an evaluator of the QueryBuilder model).</summary>
    public void ApplyQuery()
    {
        _shown = [.. _allDeals.Where(d => Matches(d, _query.Root))];
        _queryText.Text = _query.ToExpression();
        _deals.VirtualListSize = _shown.Count;
        _deals.Invalidate();
        NotifyCounts();
    }

    private static bool Matches(Deal deal, QueryGroup group)
    {
        IEnumerable<bool> results = group.Rules.Select(r => Matches(deal, r)).Concat(group.Groups.Where(g => g.Rules.Count + g.Groups.Count > 0).Select(g => Matches(deal, g)));
        bool[] all = [.. results];
        return all.Length == 0 || (group.Logic == QueryLogic.And ? all.All(b => b) : all.Any(b => b));
    }

    private static bool Matches(Deal deal, QueryRule rule)
    {
        object? value = typeof(Deal).GetProperty(rule.Field)?.GetValue(deal);
        if (rule.Operator is QueryOperator.IsNull or QueryOperator.IsNotNull)
        {
            bool empty = value is null || value is string { Length: 0 };
            return rule.Operator == QueryOperator.IsNull ? empty : !empty;
        }

        int compare;
        switch (value)
        {
            case decimal number when decimal.TryParse(rule.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal literal):
                compare = number.CompareTo(literal);
                break;
            case DateTime date when DateTime.TryParse(rule.Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime literal):
                compare = date.Date.CompareTo(literal.Date);
                break;
            default:
                string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
                switch (rule.Operator)
                {
                    case QueryOperator.Contains: return text.Contains(rule.Value, StringComparison.CurrentCultureIgnoreCase);
                    case QueryOperator.StartsWith: return text.StartsWith(rule.Value, StringComparison.CurrentCultureIgnoreCase);
                }

                compare = string.Compare(text, rule.Value, StringComparison.CurrentCultureIgnoreCase);
                break;
        }

        return rule.Operator switch
        {
            QueryOperator.Equal => compare == 0,
            QueryOperator.NotEqual => compare != 0,
            QueryOperator.GreaterThan => compare > 0,
            QueryOperator.GreaterThanOrEqual => compare >= 0,
            QueryOperator.LessThan => compare < 0,
            QueryOperator.LessThanOrEqual => compare <= 0,
            _ => false,
        };
    }

    private void SelectDeal(Deal deal)
    {
        _edited = deal;
        _original = deal.Clone();
        _diff.Caption = deal.Name;
        _diff.OldValue = _original;
        _diff.NewValue = _edited;
        _diff.RefreshComparison();
    }

    /// <summary>Changes the selected deal (stage, amount, date, owner): the DiffViewer shows the changes.</summary>
    public void EditDeal()
    {
        if (_edited is null)
        {
            return;
        }

        string[] stages = ["Lead", "Qualified", "Proposal", "Negotiation", "Won", "Lost"];
        _edited.Stage = stages[(Array.IndexOf(stages, _edited.Stage) + 1) % stages.Length];
        _edited.Amount += 2500;
        _edited.Closing = _edited.Closing.AddDays(14);
        _edited.Owner = "Grace Hopper";
        _diff.RefreshComparison();
        _deals.Invalidate();
        Context.Log("Edited " + _edited.Name);
    }

    private void Revert(string field)
    {
        if (_edited is null || _original is null)
        {
            return;
        }

        System.Reflection.PropertyInfo property = typeof(Deal).GetProperty(field)!;
        property.SetValue(_edited, property.GetValue(_original));
        _diff.RefreshComparison();
        _deals.Invalidate();
    }

    private void RevertAll()
    {
        foreach (DiffField field in _diff.Fields)
        {
            Revert(field.Name);
        }
    }

    // DropZone and CommandPalette ---------------------------------------------------------------------------------------

    private Control CreateFiles()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        _drop.Browse += (s, e) =>
        {
            // The sample has no file system to browse in headless mode: it creates files instead.
            foreach (string file in CreateSampleFiles(3))
            {
                e.FileNames.Add(file);
            }
        };
        _drop.FilesAdded += (s, e) => { _dropFiles++; NotifyCounts(); Context.Log("File added: " + e.File.Name); };
        _drop.ValidationFailed += (s, e) => Context.Log("Rejected: " + e.File.Name);
        _drop.UploadCompleted += (s, e) => Context.Log("Uploaded: " + e.File.Name);
        _drop.FileRemoved += (s, e) => { _dropFiles--; NotifyCounts(); };

        foreach ((string text, string category, string shortcut) in new[]
        {
            ("New deal", "Deals", "Ctrl+N"), ("Import deals from CSV", "Deals", string.Empty), ("Export the filtered deals", "Deals", "Ctrl+E"),
            ("Assign to me", "Deals", string.Empty), ("Approve the pending step", "Approvals", string.Empty), ("Reject the pending step", "Approvals", string.Empty),
            ("Next wizard step", "Wizard", "Alt+Right"), ("Previous wizard step", "Wizard", "Alt+Left"), ("Add a timeline event", "Timeline", string.Empty),
        })
        {
            _palette.Commands.Add(new PaletteCommand { Text = text, Category = category, Shortcut = shortcut, Description = $"{category}: {text.ToLowerInvariant()}" });
        }

        _palette.Commands.Add(new PaletteCommand { Text = "Delete everything", Category = "Danger zone", Enabled = false });
        _palette.CommandExecuted += (s, e) => RunPaletteCommand(e.Command.Text);
        Label help = new() { Text = "Drop files on the zone (or Browse: the sample creates files), then Upload. The palette lists the commands of this page.", Dock = DockStyle.Top, Height = 24 };
        panel.Controls.Add(_drop);
        panel.Controls.Add(CommandBar(
            Command("Add sample files", (s, e) => _drop.AddFiles(CreateSampleFiles(2)), "AddFiles"),
            Command("Add an invalid file", (s, e) => _drop.AddFiles(CreateFile("picture.png", 10))),
            Command("Upload", (s, e) => _drop.Upload(), "Upload"),
            Command("Clear", (s, e) => { _drop.Clear(); _dropFiles = 0; NotifyCounts(); }),
            Command("Open the command palette...", (s, e) => _palette.Show(), "OpenPalette")));
        panel.Controls.Add(help);
        return panel;
    }

    private string[] CreateSampleFiles(int count) => [.. Enumerable.Range(0, count).Select(i => CreateFile($"deals-{_dropFiles + i + 1}.csv", 200 + i * 50))];

    private static string CreateFile(string name, int lines)
    {
        string directory = Path.Combine(Path.GetTempPath(), "allcontrols-dropzone");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, name);
        File.WriteAllLines(path, Enumerable.Range(0, lines).Select(i => $"{i},deal {i},{i * 100}"));
        return path;
    }

    /// <summary>Runs a command of the palette.</summary>
    public void RunPaletteCommand(string text)
    {
        switch (text)
        {
            case "Next wizard step": _stepper.Next(); break;
            case "Previous wizard step": _stepper.Previous(); break;
            case "Add a timeline event": AddTimelineEvent(); break;
            case "Approve the pending step": ApprovePending(true); break;
            case "Reject the pending step": ApprovePending(false); break;
        }

        Context.Log("Palette: " + text);
    }

    private void ApprovePending(bool approve)
    {
        for (int i = 0; i < _trail.Steps.Count; i++)
        {
            if (_trail.Steps[i].State == ApprovalState.Pending)
            {
                Decide(i, approve);
                return;
            }
        }
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("wizard: validation blocks, then next and back", () =>
        {
            _stepper.ActiveIndex = 0;
            _accept.Checked = false;
            Smoke.Check(_stepper.Next(), "to step 2");
            Smoke.Check(!_stepper.Next(), "blocked without the terms");
            Smoke.Equal(1, _stepper.ActiveIndex, "still step 2");
            _accept.Checked = true;
            Smoke.Check(_stepper.Next(), "to step 3");
            Smoke.Check(_stepContent.Text.Contains("Billing", StringComparison.Ordinal), "the content follows");
            _stepper.Previous();
            Smoke.Equal(1, _stepper.ActiveIndex, "back");
        });
        smoke.Step("approvals", () =>
        {
            ResetApprovals();
            ApprovePending(true);
            Smoke.Equal(ApprovalState.Approved, _trail.Steps[1].State, "approved");
            Smoke.Equal(ApprovalState.Pending, _trail.Steps[2].State, "the next one is pending");
            ApprovePending(false);
            Smoke.Equal(ApprovalState.Rejected, _trail.Steps[2].State, "rejected");
            ResetApprovals();
        });
        smoke.Step("timeline: add and load more", () =>
        {
            _tabs.SelectedIndex = 1;
            Application.DoEvents();
            int count = _timeline.Items.Count;
            AddTimelineEvent();
            Smoke.Equal(count + 1, _timeline.Items.Count, "added");
            Smoke.Equal("Manual note", _timeline.Items[0].Title, "prepended");
            LoadTimeline(10);
            Smoke.Equal(count + 11, _timeline.Items.Count, "loaded more");
        });
        smoke.Step("card list is virtualized", () =>
        {
            Smoke.Check(_cards.ItemCount >= 50, "many cards");
            Smoke.Check(_cards.MaterializedCount <= 30, $"only a window exists ({_cards.MaterializedCount})");
        });
        smoke.Step("query builder filters the deals", () =>
        {
            _tabs.SelectedIndex = 2;
            Application.DoEvents();
            ApplyQuery();
            Smoke.Check(_shown.All(d => d.Amount >= 50000 && d.Stage is "Proposal" or "Negotiation"), "the query holds");
            Smoke.Check(_shown.Count < _allDeals.Count, "filtered");
            _query.Root = new QueryGroup();
            ApplyQuery();
            Smoke.Equal(_allDeals.Count, _shown.Count, "no rules: all deals");
            QueryGroup root = new() { Logic = QueryLogic.Or };
            root.Rules.Add(new QueryRule(nameof(Deal.City), QueryOperator.StartsWith, "San"));
            root.Rules.Add(new QueryRule(nameof(Deal.Stage), QueryOperator.Equal, "Won"));
            _query.Root = root;
            ApplyQuery();
            Smoke.Check(_shown.All(d => d.City.StartsWith("San", StringComparison.Ordinal) || d.Stage == "Won"), "or query");
            Smoke.Check(_queryText.Text.Contains("OR", StringComparison.Ordinal), "the expression");
        });
        smoke.Step("diff viewer edit and revert", () =>
        {
            Deal deal = _shown[0];
            SelectDeal(deal);
            string stage = deal.Stage;
            EditDeal();
            Smoke.Check(deal.Stage != stage, "edited");
            Revert(nameof(Deal.Stage));
            Smoke.Equal(stage, deal.Stage, "reverted");
            RevertAll();
            Smoke.Equal(_original!.Amount, deal.Amount, "all reverted");
        });
        smoke.Step("drop zone and palette", () =>
        {
            _tabs.SelectedIndex = 3;
            Application.DoEvents();
            _drop.Clear();
            _dropFiles = 0;
            _drop.AddFiles(CreateSampleFiles(2));
            Smoke.Equal(2, _dropFiles, "files added");
            _drop.Upload();
            Application.DoEvents();
            _palette.Show("wizard");
            Application.DoEvents();
            Smoke.Check(_palette.IsOpen, "palette open");
            _palette.Hide();
            int step = _stepper.ActiveIndex;
            RunPaletteCommand("Next wizard step");
            Smoke.Check(_stepper.ActiveIndex >= step, "palette command ran");
            _tabs.SelectedIndex = 0;
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _palette.Dispose();
        }

        base.Dispose(disposing);
    }
}
