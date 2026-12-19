// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Text.Json.Nodes;
using System.Windows.Forms.Automation;
using System.Windows.Forms.Mcp;
using WinFormsNT.Mcp;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The automation of the standard controls (docs/MCP.md, "Actions", "Reading data"): check boxes, radio buttons, track
///  bars, scroll bars, progress bars, the date controls, tool strips and menus, the property grid, split containers,
///  splitters and link labels. Through their interfaces and through the MCP tools, on the headless platform; the test
///  thread is the UI thread.
/// </summary>
public class StandardControlsAutomationTests : HeadlessTest
{
    public StandardControlsAutomationTests() => NTSyntheticInput.Reset();

    private sealed class Fixture : IDisposable
    {
        public Form Form { get; } = new() { Name = "MainForm", Text = "Standard controls", FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(800, 600), StartPosition = FormStartPosition.Manual, Location = new Point(40, 30) };

        public Fixture(params Control[] controls)
        {
            Form.Controls.AddRange(controls);
            Form.Show();
            DoEvents();
        }

        public void Dispose() => Form.Dispose();
    }

    private static Dictionary<string, object?> Args(params (string Name, object? Value)[] arguments)
        => arguments.ToDictionary(a => a.Name, a => a.Value);

    private static object? Invoke(object control, string action, params (string Name, object? Value)[] arguments)
    {
        object? result = ((IAutomationActions)control).Invoke(action, Args(arguments));
        DoEvents();
        return result;
    }

    private static AutomationDataPage Data(object control, int offset = 0, int limit = 100) => ((IAutomationData)control).GetData(offset, limit);

    /// <summary>The value of a column in a row of a page.</summary>
    private static object? Cell(AutomationDataPage page, int row, string column) => page.Rows[row][page.Columns.ToList().IndexOf(column)];

    private static JsonObject Json(string json) => (JsonObject)JsonNode.Parse(json)!;

    private static string[] ActionNames(object control) => [.. ((IAutomationActions)control).GetActions().Select(a => a.Name)];

    // ---------------------------------------------------------------------------------------------------------
    // Check boxes and radio buttons
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void CheckBox_CheckToggleAndData()
    {
        var box = new CheckBox { Name = "agree", Text = "I &agree", Bounds = new Rectangle(10, 10, 120, 24) };
        using var f = new Fixture(box);
        int changed = 0;
        box.CheckedChanged += (s, e) => changed++;

        Assert.Equal(["check", "toggle"], ActionNames(box));
        Invoke(box, "check");
        Assert.True(box.Checked);
        Assert.Equal(1, changed);
        Invoke(box, "toggle");
        Assert.False(box.Checked);
        Assert.Equal(2, changed);

        NTAutomationException twoStates = Assert.Throws<NTAutomationException>(() => Invoke(box, "check", ("state", "indeterminate")));
        Assert.Contains("ThreeState", twoStates.Message);

        box.ThreeState = true;
        Invoke(box, "check", ("state", "indeterminate"));
        Assert.Equal(CheckState.Indeterminate, box.CheckState);
        Invoke(box, "toggle");
        Assert.Equal(CheckState.Unchecked, box.CheckState);

        AutomationDataPage page = Data(box);
        Assert.Equal(["Text", "Checked", "CheckState"], page.Columns);
        Assert.Equal("I &agree", Cell(page, 0, "Text"));
        Assert.Equal(false, Cell(page, 0, "Checked"));
        Assert.Equal("Unchecked", Cell(page, 0, "CheckState"));
        Assert.Empty(Data(box, offset: 1).Rows);

        // Through the agent: the action is the control's, "value" is its first argument.
        JsonObject list = McpTools.Run("actions", Json("""{"target": "agree"}"""));
        Assert.Equal("control", list["actions"]!.AsArray().First(a => a!["name"]!.GetValue<string>() == "check")!["from"]!.GetValue<string>());
        McpTools.Run("invoke", Json("""{"target": "agree", "action": "check", "value": "checked"}"""));
        Assert.True(box.Checked);
        JsonObject data = McpTools.Run("data", Json("""{"target": "agree"}"""));
        Assert.Equal("I &agree", data["rows"]![0]![0]!.GetValue<string>());
        Assert.True(data["rows"]![0]![1]!.GetValue<bool>());

        box.Enabled = false;
        Assert.Contains("disabled", Assert.Throws<McpToolException>(() => McpTools.Run("invoke", Json("""{"target": "agree", "action": "toggle"}"""))).Message);
    }

    [Fact]
    public void RadioButton_CheckUnchecksTheGroup()
    {
        var panel = new Panel { Name = "group", Bounds = new Rectangle(10, 10, 200, 100) };
        var small = new RadioButton { Name = "small", Text = "Small", Bounds = new Rectangle(0, 0, 100, 24), Checked = true };
        var large = new RadioButton { Name = "large", Text = "Large", Bounds = new Rectangle(0, 30, 100, 24) };
        panel.Controls.AddRange([small, large]);
        using var f = new Fixture(panel);
        var changes = new List<string>();
        small.CheckedChanged += (s, e) => changes.Add("small " + small.Checked);
        large.CheckedChanged += (s, e) => changes.Add("large " + large.Checked);

        Invoke(large, "check");
        Assert.True(large.Checked);
        Assert.False(small.Checked);
        Assert.Contains("large True", changes);
        Assert.Contains("small False", changes);

        AutomationDataPage page = Data(small);
        Assert.Equal(["Text", "Checked"], page.Columns);
        Assert.Equal(false, Cell(page, 0, "Checked"));
        Assert.Equal("Large", page.Details!["group_checked"]);
        Assert.Equal(new[] { "Small", "Large" }, (string[])page.Details["group"]!);

        Assert.Throws<NTAutomationException>(() => Invoke(small, "check", ("state", "indeterminate")));
        Invoke(large, "toggle");
        Assert.False(large.Checked);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Ranges
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(Orientation.Horizontal)]
    [InlineData(Orientation.Vertical)]
    public void TrackBar_SetValueStepsAndData(Orientation orientation)
    {
        var track = new TrackBar { Name = "volume", Orientation = orientation, Bounds = new Rectangle(10, 10, 200, 200), Minimum = 0, Maximum = 20, SmallChange = 1, LargeChange = 5, Value = 10 };
        using var f = new Fixture(track);
        var events = new List<string>();
        track.Scroll += (s, e) => events.Add("scroll " + track.Value);
        track.ValueChanged += (s, e) => events.Add("value " + track.Value);

        Invoke(track, "set_value", ("value", 15));
        Assert.Equal(15, track.Value);
        Assert.Equal(["scroll 15", "value 15"], events);

        Invoke(track, "step_up");
        Assert.Equal(16, track.Value);
        Invoke(track, "step_down");
        Assert.Equal(15, track.Value);
        Invoke(track, "page_up");
        Assert.Equal(20, track.Value);
        Invoke(track, "page_up");
        Assert.Equal(20, track.Value);
        Invoke(track, "page_down");
        Assert.Equal(15, track.Value);

        NTAutomationException wrong = Assert.Throws<NTAutomationException>(() => Invoke(track, "set_value", ("value", 21)));
        Assert.Contains("out of range (0 to 20)", wrong.Message);
        Assert.Equal(15, track.Value);

        AutomationDataPage page = Data(track);
        Assert.Equal(["Value", "Minimum", "Maximum", "SmallChange", "LargeChange"], page.Columns);
        Assert.Equal([15, 0, 20, 1, 5], page.Rows[0]);
    }

    [Fact]
    public void ScrollBar_SetValueStepsAndData()
    {
        var bar = new HScrollBar { Name = "scroll", Bounds = new Rectangle(10, 10, 300, 20), Minimum = 0, Maximum = 100, SmallChange = 1, LargeChange = 10 };
        var vertical = new VScrollBar { Name = "vscroll", Bounds = new Rectangle(400, 10, 20, 200), Minimum = 0, Maximum = 50, LargeChange = 5 };
        using var f = new Fixture(bar, vertical);
        var scrolls = new List<ScrollEventType>();
        int changed = 0;
        bar.Scroll += (s, e) => scrolls.Add(e.Type);
        bar.ValueChanged += (s, e) => changed++;

        Invoke(bar, "set_value", ("value", 50));
        Assert.Equal(50, bar.Value);
        Assert.Equal([ScrollEventType.ThumbPosition, ScrollEventType.EndScroll], scrolls);
        Assert.Equal(1, changed);

        Invoke(bar, "step_up");
        Assert.Equal(51, bar.Value);
        Invoke(bar, "page_down");
        Assert.Equal(41, bar.Value);
        Assert.Equal(ScrollEventType.LargeDecrement, scrolls[^2]);

        // The user reaches Maximum - LargeChange + 1.
        Assert.Contains("0 to 91", Assert.Throws<NTAutomationException>(() => Invoke(bar, "set_value", ("value", 95))).Message);
        Invoke(bar, "set_value", ("value", 91));
        Invoke(bar, "page_up");
        Assert.Equal(91, bar.Value);

        // Right to left, the actions still name the value's direction.
        bar.RightToLeft = RightToLeft.Yes;
        Invoke(bar, "set_value", ("value", 30));
        Assert.Equal(30, bar.Value);
        Invoke(bar, "step_up");
        Assert.Equal(31, bar.Value);

        Invoke(vertical, "page_up");
        Assert.Equal(5, vertical.Value);
        AutomationDataPage page = Data(vertical);
        Assert.Equal("VScrollBar", page.Details!["kind"]);
        Assert.Equal([5, 0, 50, 1, 5], page.Rows[0]);
        Assert.Equal(46, page.Details["last_value"]);
    }

    [Fact]
    public void ProgressBar_DataOnly()
    {
        var progress = new ProgressBar { Name = "progress", Bounds = new Rectangle(10, 10, 200, 20), Minimum = 0, Maximum = 200, Value = 50 };
        using var f = new Fixture(progress);
        Assert.IsNotAssignableFrom<IAutomationActions>(progress);
        AutomationDataPage page = Data(progress);
        Assert.Equal(["Value", "Minimum", "Maximum"], page.Columns);
        Assert.Equal([50, 0, 200], page.Rows[0]);
        Assert.Equal(25.0, page.Details!["percent"]);

        JsonObject data = McpTools.Run("data", Json("""{"target": "progress"}"""));
        Assert.Equal("[[50,0,200]]", data["rows"]!.ToJsonString());
        Assert.Equal("ProgressBar", data["kind"]!.GetValue<string>());
    }

    // ---------------------------------------------------------------------------------------------------------
    // Dates
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void MonthCalendar_SelectRangeClickAndData()
    {
        var calendar = new MonthCalendar
        {
            Name = "calendar",
            Location = new Point(10, 10),
            MinDate = new DateTime(2020, 1, 1),
            MaxDate = new DateTime(2030, 12, 31),
            MaxSelectionCount = 7,
            BoldedDates = [new DateTime(2025, 6, 10)],
        };
        calendar.SetDate(new DateTime(2025, 6, 1));
        using var f = new Fixture(calendar);
        var changes = new List<string>();
        calendar.DateChanged += (s, e) => changes.Add($"changed {e.Start:yyyy-MM-dd}/{e.End:yyyy-MM-dd}");
        calendar.DateSelected += (s, e) => changes.Add($"selected {e.Start:yyyy-MM-dd}");

        Invoke(calendar, "select_date", ("date", "2025-06-12"));
        Assert.Equal(new DateTime(2025, 6, 12), calendar.SelectionStart);
        Assert.Contains("changed 2025-06-12/2025-06-12", changes);

        Invoke(calendar, "select_range", ("start", "2025-06-02"), ("end", "2025-06-06"));
        Assert.Equal((new DateTime(2025, 6, 2), new DateTime(2025, 6, 6)), (calendar.SelectionStart, calendar.SelectionEnd));
        Assert.Contains("at most 7", Assert.Throws<NTAutomationException>(() => Invoke(calendar, "select_range", ("start", "2025-06-01"), ("end", "2025-06-20"))).Message);
        Assert.Contains("out of range", Assert.Throws<NTAutomationException>(() => Invoke(calendar, "select_date", ("date", "2019-12-31"))).Message);
        Assert.Contains("yyyy-MM-dd", Assert.Throws<NTAutomationException>(() => Invoke(calendar, "select_date", ("date", "12/06/2025"))).Message);

        // A real click on a day of another month: the calendar shows it first.
        changes.Clear();
        Invoke(calendar, "click_date", ("date", "2025-09-17"));
        Assert.Equal(new DateTime(2025, 9, 17), calendar.SelectionStart);
        Assert.Equal(new DateTime(2025, 9, 17), calendar.SelectionEnd);
        Assert.Contains("selected 2025-09-17", changes);

        AutomationDataPage page = Data(calendar);
        Assert.Equal(["SelectionStart", "SelectionEnd", "MinDate", "MaxDate", "TodayDate"], page.Columns);
        Assert.Equal("2025-09-17", Cell(page, 0, "SelectionStart"));
        Assert.Equal("2020-01-01", Cell(page, 0, "MinDate"));
        Assert.Equal(new[] { "2025-06-10" }, (string[])page.Details!["bolded_dates"]!);
        Assert.Equal(7, page.Details["max_selection_count"]);
    }

    [Fact]
    public void DateTimePicker_SelectDateClickDateAndData()
    {
        var picker = new DateTimePicker
        {
            Name = "due",
            Bounds = new Rectangle(10, 10, 200, 24),
            MinDate = new DateTime(2020, 1, 1),
            MaxDate = new DateTime(2030, 12, 31),
            Value = new DateTime(2025, 6, 1, 9, 30, 0),
        };
        var time = new DateTimePicker { Name = "at", Bounds = new Rectangle(10, 50, 200, 24), Format = DateTimePickerFormat.Time, ShowUpDown = true, Value = new DateTime(2025, 6, 1, 8, 0, 0) };
        using var f = new Fixture(picker, time);
        var values = new List<DateTime>();
        picker.ValueChanged += (s, e) => values.Add(picker.Value);

        // A day keeps the time of day, as the user's choice in the calendar does.
        Invoke(picker, "select_date", ("date", "2025-07-04"));
        Assert.Equal(new DateTime(2025, 7, 4, 9, 30, 0), picker.Value);
        Assert.Equal(new DateTime(2025, 7, 4, 9, 30, 0), Assert.Single(values));
        Invoke(picker, "select_date", ("date", "2025-07-05T18:15"));
        Assert.Equal(new DateTime(2025, 7, 5, 18, 15, 0), picker.Value);

        Invoke(time, "select_date", ("date", "14:45:10"));
        Assert.Equal(new DateTime(2025, 6, 1, 14, 45, 10), time.Value);
        Assert.Contains("ShowUpDown", Assert.Throws<NTAutomationException>(() => Invoke(time, "click_date", ("date", "2025-06-03"))).Message);

        Assert.Contains("out of range", Assert.Throws<NTAutomationException>(() => Invoke(picker, "select_date", ("date", "2031-01-01"))).Message);
        Assert.Contains("ShowCheckBox", Assert.Throws<NTAutomationException>(() => Invoke(picker, "check", ("state", "unchecked"))).Message);

        // The drop-down calendar, and a real click on a day in it.
        values.Clear();
        Invoke(picker, "click_date", ("date", "2025-07-21"));
        Assert.Equal(new DateTime(2025, 7, 21), picker.Value.Date);
        Assert.Equal(new TimeSpan(18, 15, 0), picker.Value.TimeOfDay);
        Assert.NotEmpty(values);
        Invoke(picker, "collapse");
        Assert.False(picker.NTDroppedDown);

        AutomationDataPage page = Data(picker);
        Assert.Equal(["Text", "Value", "MinDate", "MaxDate", "Checked"], page.Columns);
        Assert.Equal("2025-07-21", Cell(page, 0, "Value"));
        Assert.Equal(picker.Text, Cell(page, 0, "Text"));
        Assert.Null(Cell(page, 0, "Checked"));
        Assert.Equal("2025-06-01T14:45:10", Cell(Data(time), 0, "Value"));
        Assert.Equal(true, Data(time).Details!["shows_time"]);

        picker.ShowCheckBox = true;
        DoEvents();
        Invoke(picker, "check", ("state", "unchecked"));
        Assert.False(picker.Checked);
        Invoke(picker, "select_date", ("date", "2025-08-01"));
        Assert.True(picker.Checked);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Tool strips and menus
    // ---------------------------------------------------------------------------------------------------------

    private sealed class Menus
    {
        public MenuStrip Menu { get; } = new() { Name = "menu" };

        public ToolStrip Tools { get; } = new() { Name = "tools", Dock = DockStyle.Top };

        public StatusStrip Status { get; } = new() { Name = "status" };

        public ToolStripMenuItem Pdf { get; } = new("&PDF...") { Name = "pdfItem" };

        public ToolStripMenuItem WordWrap { get; } = new("&Word Wrap") { Name = "wordWrap", CheckOnClick = true };

        public ToolStripButton Save { get; } = new("Save") { Name = "saveButton" };

        public ToolStripButton Bold { get; } = new("Bold") { Name = "boldButton", CheckOnClick = true };

        public List<string> Clicks { get; } = [];

        public Menus()
        {
            var file = new ToolStripMenuItem("&File") { Name = "fileMenu" };
            var export = new ToolStripMenuItem("&Export") { Name = "exportMenu" };
            export.DropDownItems.Add(Pdf);
            export.DropDownItems.Add(new ToolStripMenuItem("&HTML") { Name = "htmlItem" });
            file.DropDownItems.Add(new ToolStripMenuItem("&Open...", null, (s, e) => Clicks.Add("open"), Keys.Control | Keys.O) { Name = "openItem" });
            file.DropDownItems.Add(export);
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(new ToolStripMenuItem("Disabled") { Name = "disabledItem", Enabled = false });
            var view = new ToolStripMenuItem("&View") { Name = "viewMenu" };
            view.DropDownItems.Add(WordWrap);
            var help = new ToolStripMenuItem("&Help") { Name = "helpMenu" };
            help.Click += (s, e) => Clicks.Add("help");
            Menu.Items.AddRange([file, view, help]);
            Pdf.Click += (s, e) => Clicks.Add("pdf");
            Menu.ItemClicked += (s, e) => Clicks.Add("menu:" + e.ClickedItem?.Name);
            export.DropDown.ItemClicked += (s, e) => Clicks.Add("export:" + e.ClickedItem?.Name);

            Tools.Items.AddRange([Save, Bold, new ToolStripLabel("Zoom")]);
            Save.Click += (s, e) => Clicks.Add("save");
            Tools.ItemClicked += (s, e) => Clicks.Add("tools:" + e.ClickedItem?.Name);
            Status.Items.Add(new ToolStripStatusLabel("Ready") { Name = "ready" });
        }
    }

    [Fact]
    public void ToolStrip_ClickItemThroughDropDownsAndCheck()
    {
        var m = new Menus();
        using var f = new Fixture(m.Tools, m.Status, m.Menu);
        f.Form.MainMenuStrip = m.Menu;
        DoEvents();

        Assert.Equal(["click_item", "check", "expand", "collapse"], ActionNames(m.Menu));

        // A menu path: the drop-downs open on the way, the last item takes a real click (it is shown).
        var result = (IReadOnlyDictionary<string, object?>)Invoke(m.Menu, "click_item", ("item", "File > Export > PDF"))!;
        Assert.Equal("click", result["input"]);
        Assert.Equal("File > Export > PDF", result["clicked"]);
        Assert.Contains("pdf", m.Clicks);
        Assert.Contains("export:pdfItem", m.Clicks);
        Assert.False(m.Pdf.Owner!.Visible);

        // Names work as well as texts; a top-level item without drop-down.
        m.Clicks.Clear();
        Invoke(m.Menu, "click_item", ("item", "fileMenu > openItem"));
        Assert.Equal(["open"], m.Clicks.Where(c => c == "open"));
        m.Clicks.Clear();
        Invoke(m.Menu, "click_item", ("item", "Help"));
        Assert.Contains("help", m.Clicks);
        Assert.Contains("menu:helpMenu", m.Clicks);

        // A tool strip button: a real click, ItemClicked; a check.
        m.Clicks.Clear();
        Assert.Equal("click", ((IReadOnlyDictionary<string, object?>)Invoke(m.Tools, "click_item", ("item", "Save"))!)["input"]);
        Assert.Contains("save", m.Clicks);
        Assert.Contains("tools:saveButton", m.Clicks);
        int checkedChanged = 0;
        m.Bold.CheckedChanged += (s, e) => checkedChanged++;
        Invoke(m.Tools, "check", ("item", "Bold"));
        Assert.True(m.Bold.Checked);
        Assert.Equal(1, checkedChanged);
        Invoke(m.Menu, "check", ("item", "View > Word Wrap"));
        Assert.True(m.WordWrap.Checked);
        Invoke(m.Menu, "check", ("item", "View > Word Wrap"), ("state", "unchecked"));
        Assert.False(m.WordWrap.Checked);

        // Expand and collapse.
        Invoke(m.Menu, "expand", ("item", "File > Export"));
        Assert.True(((ToolStripMenuItem)m.Pdf.OwnerItem!).DropDown.Visible);
        Invoke(m.Menu, "collapse");
        Assert.False(((ToolStripMenuItem)m.Menu.Items[0]).DropDown.Visible);

        // What cannot be done.
        Assert.Contains("disabled", Assert.Throws<NTAutomationException>(() => Invoke(m.Menu, "click_item", ("item", "File > Disabled"))).Message);
        Assert.Contains("no item 'Print'", Assert.Throws<NTAutomationException>(() => Invoke(m.Menu, "click_item", ("item", "File > Print"))).Message);
        Assert.Contains("has no drop-down", Assert.Throws<NTAutomationException>(() => Invoke(m.Menu, "click_item", ("item", "Help > About"))).Message);
        Assert.Contains("cannot be checked", Assert.Throws<NTAutomationException>(() => Invoke(m.Tools, "check", ("item", "Zoom"))).Message);
        Invoke(m.Menu, "collapse");

        // Through the agent.
        McpToolException missing = Assert.Throws<McpToolException>(() => McpTools.Run("invoke", Json("""{"target": "menu", "action": "click_item", "value": "Edit"}""")));
        Assert.Contains("no item 'Edit'", missing.Message);
    }

    [Fact]
    public void ToolStrip_ContextMenuNotShownIsClickedWithPerformClick()
    {
        var context = new ContextMenuStrip { Name = "context" };
        int copies = 0;
        context.Items.Add(new ToolStripMenuItem("&Copy", null, (s, e) => copies++) { Name = "copyItem" });
        var panel = new Panel { Name = "panel", Bounds = new Rectangle(10, 10, 100, 100), ContextMenuStrip = context };
        using var f = new Fixture(panel);
        string? clicked = null;
        context.ItemClicked += (s, e) => clicked = e.ClickedItem?.Name;

        var result = (IReadOnlyDictionary<string, object?>)Invoke(context, "click_item", ("item", "Copy"))!;
        Assert.Equal("perform_click", result["input"]);
        Assert.Equal(1, copies);
        Assert.Equal("copyItem", clicked);

        // Shown: a real click.
        context.Show(f.Form, new Point(20, 20));
        DoEvents();
        Assert.Equal("click", ((IReadOnlyDictionary<string, object?>)Invoke(context, "click_item", ("item", "0"))!)["input"]);
        Assert.Equal(2, copies);
        context.Dispose();
    }

    [Fact]
    public void ToolStrip_DataFlattensTheItems()
    {
        var m = new Menus();
        using var f = new Fixture(m.Tools, m.Status, m.Menu);

        AutomationDataPage page = Data(m.Menu);
        Assert.Equal(["Path", "Text", "Name", "Type", "Enabled", "Visible", "Checked", "ShortcutKeys", "HasDropDown"], page.Columns);
        string[] paths = [.. page.Rows.Select(r => (string)r[0]!)];
        Assert.Equal(["File", "File > Open", "File > Export", "File > Export > PDF", "File > Export > HTML", "File > 2", "File > Disabled", "View", "View > Word Wrap", "Help"], paths);
        int open = paths.ToList().IndexOf("File > Open");
        Assert.Equal("Ctrl+O", page.Rows[open][7]);
        Assert.Equal("ToolStripMenuItem", page.Rows[open][3]);
        Assert.Equal(false, page.Rows[paths.ToList().IndexOf("File > Disabled")][4]);
        Assert.Equal(true, page.Rows[paths.ToList().IndexOf("File > Export")][8]);
        Assert.Equal(false, page.Rows[paths.ToList().IndexOf("View > Word Wrap")][6]);
        Assert.Equal(10, page.Count);
        Assert.Equal(2, Data(m.Menu, offset: 1, limit: 2).Rows.Count);

        // The paths are what the actions take, separators by index.
        Assert.Equal("Bold", Cell(Data(m.Tools), 1, "Path"));
        Assert.Equal(false, Cell(Data(m.Tools), 1, "Checked"));
        Assert.Null(Cell(Data(m.Tools), 0, "Checked"));
        Assert.Equal("ToolStripStatusLabel", Cell(Data(m.Status), 0, "Type"));

        JsonObject data = McpTools.Run("data", Json("""{"target": "status"}"""));
        Assert.Equal("StatusStrip", data["kind"]!.GetValue<string>());
        Assert.Equal("Ready", data["rows"]![0]![0]!.GetValue<string>());
    }

    // ---------------------------------------------------------------------------------------------------------
    // Property grid
    // ---------------------------------------------------------------------------------------------------------

    private sealed class Settings
    {
        private int _count = 3;

        [Category("General")]
        [DisplayName("Display name")]
        public string Title { get; set; } = "Report";

        [Category("General")]
        public int Count
        {
            get => _count;
            set => _count = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value), "Count must not be negative.");
        }

        [Category("Layout")]
        public Size Size { get; set; } = new(100, 50);

        [Category("Layout")]
        public string Id { get; } = "R-1";
    }

    [Fact]
    public void PropertyGrid_SelectEditExpandAndData()
    {
        var settings = new Settings();
        var grid = new PropertyGrid { Name = "props", Bounds = new Rectangle(10, 10, 360, 500), SelectedObject = settings, PropertySort = PropertySort.Categorized };
        using var f = new Fixture(grid);
        var changes = new List<string>();
        grid.PropertyValueChanged += (s, e) => changes.Add($"{e.ChangedItem?.Label}: {e.OldValue}");

        Invoke(grid, "select_property", ("property", "Count"));
        Assert.Equal("Count", grid.SelectedGridItem?.Label);
        Invoke(grid, "select_property", ("property", "Display name"), ("category", "General"));
        Assert.Equal("Display name", grid.SelectedGridItem?.Label);

        // Edits go through the grid's commit: PropertyValueChanged with the old value.
        Invoke(grid, "edit_property", ("property", "Count"), ("value", "7"));
        Assert.Equal(7, settings.Count);
        Assert.Equal(["Count: 3"], changes);
        Invoke(grid, "edit_property", ("property", "Title"), ("value", "Sales"));
        Assert.Equal("Sales", settings.Title);
        Invoke(grid, "edit_property", ("property", "Count"), ("value", 9));
        Assert.Equal(9, settings.Count);

        // Nested properties through the parent's path; a category or a property expanded and collapsed.
        Invoke(grid, "edit_property", ("property", "Size.Width"), ("value", "120"));
        Assert.Equal(new Size(120, 50), settings.Size);
        Invoke(grid, "expand", ("item", "Size"));
        Assert.True(grid.SelectedGridItem!.Expanded);
        Assert.Equal(false, ((IReadOnlyDictionary<string, object?>)Invoke(grid, "collapse", ("item", "Layout"))!)["expanded"]);
        var layout = ((Dictionary<string, object?>[])Data(grid).Details!["categories"]!).Single(c => (string?)c["name"] == "Layout");
        Assert.Equal(false, layout["expanded"]);
        Invoke(grid, "expand", ("item", "Layout"));

        // What cannot be done fails with the reason, without the grid's error dialog.
        Assert.Contains("not a valid value", Assert.Throws<NTAutomationException>(() => Invoke(grid, "edit_property", ("property", "Count"), ("value", "many"))).Message);
        Assert.Contains("read-only", Assert.Throws<NTAutomationException>(() => Invoke(grid, "edit_property", ("property", "Id"), ("value", "X"))).Message);
        changes.Clear();
        Assert.Contains("Count must not be negative", Assert.Throws<NTAutomationException>(() => Invoke(grid, "edit_property", ("property", "Count"), ("value", "-1"))).Message);
        Assert.Empty(changes);
        Assert.Equal(0, Application.NTModalDepth);
        Assert.DoesNotContain(Application.OpenForms.Cast<Form>(), o => o.Modal);
        Invoke(grid, "edit_property", ("property", "Count"), ("value", "9"));
        Assert.Contains("no property 'Colour'", Assert.Throws<NTAutomationException>(() => Invoke(grid, "select_property", ("property", "Colour"))).Message);
        Assert.Contains("no category", Assert.Throws<NTAutomationException>(() => Invoke(grid, "select_property", ("property", "Count"), ("category", "Misc"))).Message);
        Assert.Equal(9, settings.Count);

        Invoke(grid, "select_property", ("property", "Count"));
        AutomationDataPage page = Data(grid);
        Assert.Equal(["Category", "Name", "Label", "Value", "Type", "ReadOnly", "Selected", "Expanded"], page.Columns);
        List<string> names = [.. page.Rows.Select(r => (string)r[1]!)];
        Assert.Contains("Count", names);
        Assert.Contains("Size.Width", names);
        object?[] count = [.. page.Rows[names.IndexOf("Count")]];
        Assert.Equal(["General", "Count", "Count", "9", "Int32", false, true, null], count);
        Assert.Equal("Display name", page.Rows[names.IndexOf("Title")][2]);
        Assert.Equal(true, page.Rows[names.IndexOf("Id")][5]);
        Assert.Equal("120, 50", page.Rows[names.IndexOf("Size")][3]);
        Assert.Equal("Count", page.Details!["selected"]);

        JsonObject done = McpTools.Run("invoke", Json("""{"target": "props", "action": "edit_property", "arguments": {"property": "Count", "value": "11"}}"""));
        Assert.Equal("11", done["value"]!.GetValue<string>());
        Assert.Equal(11, settings.Count);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Splitters and links
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void SplitContainer_MoveCollapseAndData()
    {
        var split = new SplitContainer { Name = "split", Bounds = new Rectangle(10, 10, 400, 300), SplitterDistance = 100, Panel1MinSize = 50, Panel2MinSize = 60 };
        using var f = new Fixture(split);
        int moved = 0;
        split.SplitterMoved += (s, e) => moved++;

        Invoke(split, "move_splitter", ("distance", 180));
        Assert.Equal(180, split.SplitterDistance);
        Assert.Equal(1, moved);
        int maximum = 400 - 60 - split.SplitterWidth;
        Assert.Contains($"out of range (50 to {maximum})", Assert.Throws<NTAutomationException>(() => Invoke(split, "move_splitter", ("distance", 390))).Message);
        Assert.Throws<NTAutomationException>(() => Invoke(split, "move_splitter", ("distance", 10)));

        Invoke(split, "collapse", ("panel", "1"));
        Assert.True(split.Panel1Collapsed);
        Assert.Contains("collapsed", Assert.Throws<NTAutomationException>(() => Invoke(split, "move_splitter", ("distance", 120))).Message);
        Assert.Contains("no panel", Assert.Throws<NTAutomationException>(() => Invoke(split, "collapse", ("panel", "3"))).Message);
        AutomationDataPage page = Data(split);
        Assert.Equal(["SplitterDistance", "Orientation", "Panel1Collapsed", "Panel2Collapsed", "IsSplitterFixed"], page.Columns);
        Assert.Equal(true, Cell(page, 0, "Panel1Collapsed"));
        Assert.Equal("Vertical", Cell(page, 0, "Orientation"));
        Invoke(split, "expand");
        Assert.False(split.Panel1Collapsed);

        split.IsSplitterFixed = true;
        Assert.Contains("fixed", Assert.Throws<NTAutomationException>(() => Invoke(split, "move_splitter", ("distance", 120))).Message);
    }

    [Fact]
    public void Splitter_MovesTheDockedControl()
    {
        var left = new Panel { Name = "left", Dock = DockStyle.Left, Width = 100 };
        var splitter = new Splitter { Name = "splitter", Dock = DockStyle.Left, MinSize = 40 };
        var fill = new Panel { Name = "fill", Dock = DockStyle.Fill };
        using var f = new Fixture(fill, splitter, left);
        int moved = 0;
        splitter.SplitterMoved += (s, e) => moved++;

        Invoke(splitter, "move_splitter", ("distance", 160));
        Assert.Equal(160, left.Width);
        Assert.Equal(1, moved);
        Assert.Contains("out of range", Assert.Throws<NTAutomationException>(() => Invoke(splitter, "move_splitter", ("distance", 10))).Message);
        Assert.Equal(160, Cell(Data(splitter), 0, "SplitPosition"));
    }

    [Fact]
    public void LinkLabel_ClickLinkAndData()
    {
        var label = new LinkLabel { Name = "links", Text = "Read the docs or the FAQ", Bounds = new Rectangle(10, 10, 300, 24) };
        label.Links.Clear();
        label.Links.Add(9, 4, "https://example.com/docs");
        label.Links.Add(new LinkLabel.Link(21, 3, "faq") { Name = "faqLink" });
        label.Links.Add(0, 4).Enabled = false;
        using var f = new Fixture(label);
        var clicked = new List<object?>();
        label.LinkClicked += (s, e) =>
        {
            clicked.Add(e.Link?.LinkData);
            e.Link!.Visited = true;
        };

        Invoke(label, "click_link", ("link", "docs"));
        Assert.Equal(["https://example.com/docs"], clicked);
        Invoke(label, "click_link", ("link", "faqLink"));
        Invoke(label, "click_link", ("link", 2)); // By index: the links are in the order of the text.
        Assert.Equal(["https://example.com/docs", "faq", "faq"], clicked);

        Assert.Contains("disabled", Assert.Throws<NTAutomationException>(() => Invoke(label, "click_link", ("link", "Read"))).Message);
        Assert.Contains("no item 'blog'", Assert.Throws<NTAutomationException>(() => Invoke(label, "click_link", ("link", "blog"))).Message);

        AutomationDataPage page = Data(label);
        Assert.Equal(["Text", "Name", "Enabled", "Visited", "LinkData", "Start", "Length"], page.Columns);
        string?[] texts = [.. page.Rows.Select(r => (string?)r[0])];
        int docs = Array.IndexOf(texts, "docs");
        Assert.Equal(true, page.Rows[docs][3]);
        Assert.Equal("https://example.com/docs", page.Rows[docs][4]);
        Assert.Equal(false, page.Rows[Array.IndexOf(texts, "Read")][2]);
        Assert.Equal(3, page.Count);

        JsonObject done = McpTools.Run("invoke", Json("""{"target": "links", "action": "click_link", "value": "FAQ"}"""));
        Assert.Equal("click_link", done["done"]!.GetValue<string>());
        Assert.Equal(4, clicked.Count);
    }

    [Fact]
    public void Actions_AreInheritedByDerivedControls()
    {
        var numeric = new NumericUpDown { Name = "numeric", Bounds = new Rectangle(10, 10, 100, 24) };
        var context = new ContextMenuStrip();
        using var f = new Fixture(numeric);
        Assert.Contains("click_item", ActionNames(context));
        Assert.Contains("click_item", ActionNames(new StatusStrip()));
        Assert.Contains("check", ActionNames(new DerivedCheckBox()));
        Assert.Contains("up", ActionNames(numeric));
        context.Dispose();
    }

    private sealed class DerivedCheckBox : CheckBox
    {
    }
}
