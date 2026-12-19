// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace ThemeGallery;

/// <summary>
///  One page of Windows Forms controls in the current theme, in two columns of sections: buttons, selection, input,
///  range and calendar on the left; menus and trees, tabs, lists, the data grid, containers, a tool strip and
///  WinForms-NT's modern controls on the right. The status bar picks another built-in theme; the page is rebuilt for
///  it, so that the fonts of the theme apply.
/// </summary>
internal sealed class ShowcaseForm : Form
{
    private static readonly DateTime s_today = new(2026, 11, 24);
    private FlowLayoutPanel? _page;
    private StatusStrip? _status;

    public ShowcaseForm()
    {
        Text = "WinForms-NT theme gallery";
        AutoScaleMode = AutoScaleMode.None;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        Build();
    }

    /// <summary>The button the pictures show hot (<see cref="Shots"/>).</summary>
    internal Button? HoverButton { get; private set; }

    /// <summary>The menu the pictures show open, in the room left for it under the menu bar.</summary>
    internal ToolStripMenuItem? FileMenu { get; private set; }

    private void Build()
    {
        SuspendLayout();
        foreach (Control control in Controls.Cast<Control>().ToArray())
        {
            control.Dispose();
        }

        Controls.Clear();
        _page = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Padding = new Padding(20, 12, 20, 16),
            Location = Point.Empty,
        };
        _page.Controls.Add(LeftColumn());
        _page.Controls.Add(RightColumn());
        _status = StatusBar();
        Controls.Add(_page);
        Controls.Add(_status);
        ResumeLayout(true);
        ClientSize = new Size(_page.PreferredSize.Width, _page.PreferredSize.Height + _status.Height);
    }

    private Control LeftColumn()
    {
        FlowLayoutPanel column = Column(440);
        column.Controls.Add(new Label { Text = "WinForms-NT", AutoSize = true, Font = new Font(Font.FontFamily, 20f), Margin = new Padding(0, 0, 0, 2) });
        column.Controls.Add(new Label { Text = $"Windows Forms controls in the {Application.ThemeName} theme.", AutoSize = true, ForeColor = SystemColors.GrayText });

        column.Controls.Add(Section("Buttons"));
        Button primary = new() { Text = "Default", AutoSize = true };
        AcceptButton = primary;
        HoverButton = new Button { Text = "Hovered", AutoSize = true };
        column.Controls.Add(Row(primary, new Button { Text = "Button", AutoSize = true }, HoverButton, new Button { Text = "Disabled", AutoSize = true, Enabled = false }));
        column.Controls.Add(Row(
            new CheckBox { Text = "Toggle", Appearance = Appearance.Button, AutoSize = true, TextAlign = ContentAlignment.MiddleCenter, MinimumSize = new Size(75, 0) },
            new CheckBox { Text = "Checked", Appearance = Appearance.Button, Checked = true, AutoSize = true, TextAlign = ContentAlignment.MiddleCenter, MinimumSize = new Size(75, 0) },
            new Button { Text = "Flat", FlatStyle = FlatStyle.Flat, AutoSize = true },
            new Button { Text = "Popup", FlatStyle = FlatStyle.Popup, AutoSize = true },
            new Button { Text = "Starred", Image = Icons.Star(), TextImageRelation = TextImageRelation.ImageBeforeText, AutoSize = true }));
        column.Controls.Add(Row(new LinkLabel { Text = "Link label", AutoSize = true }, new LinkLabel { Text = "Visited link", LinkVisited = true, AutoSize = true }));

        column.Controls.Add(Section("Selection"));
        column.Controls.Add(Row(
            new CheckBox { Text = "Unchecked", AutoSize = true },
            new CheckBox { Text = "Checked", Checked = true, AutoSize = true },
            new CheckBox { Text = "Mixed", ThreeState = true, CheckState = CheckState.Indeterminate, AutoSize = true },
            new CheckBox { Text = "Off", Checked = true, Enabled = false, AutoSize = true }));
        column.Controls.Add(Row(
            new RadioButton { Text = "Day", AutoSize = true },
            new RadioButton { Text = "Week", Checked = true, AutoSize = true },
            new RadioButton { Text = "Month", AutoSize = true, Enabled = false }));
        column.Controls.Add(Row(
            new CheckBox { Text = "Wi-Fi", Appearance = Appearance.ToggleSwitch, Checked = true, AutoSize = true },
            new CheckBox { Text = "Bluetooth", Appearance = Appearance.ToggleSwitch, AutoSize = true },
            new CheckBox { Text = "Locked", Appearance = Appearance.ToggleSwitch, Checked = true, Enabled = false, AutoSize = true },
            new CheckBox { Text = "Unavailable", Appearance = Appearance.ToggleSwitch, Enabled = false, AutoSize = true }));
        column.Controls.Add(Row(
            new CheckBox { Text = "Flat", FlatStyle = FlatStyle.Flat, Checked = true, AutoSize = true },
            new CheckBox { Text = "Popup", FlatStyle = FlatStyle.Popup, Checked = true, AutoSize = true },
            new RadioButton { Text = "Flat", FlatStyle = FlatStyle.Flat, Checked = true, AutoSize = true },
            new RadioButton { Text = "Popup", FlatStyle = FlatStyle.Popup, AutoSize = true },
            new CheckBox { Text = "Off", FlatStyle = FlatStyle.Flat, Checked = true, Enabled = false, AutoSize = true }));

        column.Controls.Add(Section("Input"));
        column.Controls.Add(Row(new TextBox { PlaceholderText = "Name", Width = 205 }, new TextBox { Text = "Filled", Width = 205 }));
        column.Controls.Add(Row(new TextBox { Text = "secret", UseSystemPasswordChar = true, Width = 205 }, new TextBox { Text = "Read only", ReadOnly = true, Width = 205 }));
        ComboBox coffee = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 205 };
        coffee.Items.AddRange(["Cappuccino", "Espresso", "Latte"]);
        coffee.SelectedIndex = 0;
        ComboBox city = new() { Width = 205 };
        city.Items.AddRange(["Lisbon", "Porto", "Faro"]);
        city.Text = "Lisbon";
        column.Controls.Add(Row(coffee, city));
        column.Controls.Add(Row(
            new DateTimePicker { Format = DateTimePickerFormat.Short, Value = new DateTime(2026, 11, 18), Width = 205 },
            new NumericUpDown { Value = 42, Width = 205 }));

        FlowLayoutPanel dates = Column(0);
        dates.Controls.Add(Section("Calendar"));
        MonthCalendar calendar = new() { TodayDate = s_today, MaxSelectionCount = 1, Margin = new Padding(3, 3, 16, 3) };
        calendar.SetDate(new DateTime(2026, 11, 18));
        dates.Controls.Add(calendar);
        FlowLayoutPanel range = Column(0);
        range.Controls.Add(Section("Range"));
        range.Controls.Add(new TrackBar { Maximum = 10, Value = 4, Width = 180, Margin = new Padding(0) });
        range.Controls.Add(new ProgressBar { Value = 60, Width = 180, Height = 14, Margin = new Padding(3, 4, 3, 12) });
        DomainUpDown size = new() { Width = 180 };
        size.Items.AddRange(new[] { "Large", "Medium", "Small" });
        size.SelectedIndex = 1;
        range.Controls.Add(size);
        column.Controls.Add(Row(dates, range));

        column.Controls.Add(Section("Containers"));
        GroupBox group = new() { Text = "Group box", Size = new Size(205, 72) };
        group.Controls.Add(new Label { Text = "A label in a group.", AutoSize = true, Location = new Point(12, 32) });
        Panel panel = new() { BorderStyle = BorderStyle.FixedSingle, Size = new Size(205, 63), Margin = new Padding(3, 9, 3, 3) };
        panel.Controls.Add(new Label { Text = "A panel with a border.", AutoSize = true, Location = new Point(12, 22) });
        column.Controls.Add(Row(group, panel));

        column.Controls.Add(Section("Tool strip"));
        ToolStrip strip = new() { Dock = DockStyle.None, GripStyle = ToolStripGripStyle.Hidden };
        strip.Items.AddRange(
        [
            new ToolStripButton("Bold") { Font = new Font(Font, FontStyle.Bold) },
            new ToolStripButton("Italic") { Checked = true, Font = new Font(Font, FontStyle.Italic) },
            new ToolStripSeparator(),
            new ToolStripButton("Share", Icons.Share()),
            new ToolStripButton(null, Icons.Mail()) { ToolTipText = "Mail" },
            new ToolStripButton(null, Icons.Save()) { Enabled = false },
            new ToolStripDropDownButton("More", null, new ToolStripMenuItem("Print"), new ToolStripMenuItem("Export")),
        ]);
        column.Controls.Add(strip);
        return column;
    }

    private Control RightColumn()
    {
        FlowLayoutPanel column = Column(470);
        column.Padding = new Padding(28, 0, 0, 0);

        column.Controls.Add(Section("Menus and trees", top: 4));
        Panel menuArea = new() { Size = new Size(228, 190), Margin = new Padding(0, 0, 12, 0) };
        MenuStrip menu = new() { Dock = DockStyle.None, Location = Point.Empty, GripStyle = ToolStripGripStyle.Hidden };
        FileMenu = new ToolStripMenuItem("File");
        FileMenu.DropDownItems.AddRange(
        [
            new ToolStripMenuItem("New", Icons.Document(), null, Keys.Control | Keys.N),
            new ToolStripMenuItem("Open...", Icons.Folder(), null, Keys.Control | Keys.O),
            new ToolStripMenuItem("Save", Icons.Save(), null, Keys.Control | Keys.S),
            new ToolStripMenuItem("Copy", Icons.Copy(), null, Keys.Control | Keys.C) { Enabled = false },
            new ToolStripSeparator(),
            new ToolStripMenuItem("Show grid") { Checked = true },
            new ToolStripMenuItem("Recent", null, new ToolStripMenuItem("ocean.json")),
        ]);
        menu.Items.AddRange([FileMenu, new ToolStripMenuItem("Edit"), new ToolStripMenuItem("View"), new ToolStripMenuItem("Help")]);
        menuArea.Controls.Add(menu);

        ImageList treeImages = new() { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
        treeImages.Images.AddRange([Icons.Folder(), Icons.Document(), Icons.Picture(), Icons.Music()]);
        TreeView tree = new() { Size = new Size(230, 190), ImageList = treeImages, HideSelection = false };
        TreeNode documents = tree.Nodes.Add("documents", "Documents", 0, 0);
        TreeNode invoices = documents.Nodes.Add("invoices", "Invoices", 1, 1);
        documents.Nodes.Add("reports", "Reports", 1, 1);
        tree.Nodes.Add("photos", "Photos", 2, 2).Nodes.Add("2026", "2026", 2, 2);
        tree.Nodes.Add("music", "Music", 3, 3);
        documents.Expand();
        tree.SelectedNode = invoices;
        column.Controls.Add(Row(menuArea, tree));

        column.Controls.Add(Section("Tabs"));
        ImageList tabImages = new() { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
        tabImages.Images.AddRange([Icons.Document(), Icons.Mail(), Icons.Picture()]);
        TabControl tabs = new() { Size = new Size(470, 86), ImageList = tabImages };
        foreach ((string text, int image) in new[] { ("Home", 0), ("Messages", 1), ("Gallery", 2) })
        {
            TabPage page = new(text) { ImageIndex = image };
            page.Controls.Add(new Label { Text = $"{text} content", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter });
            tabs.TabPages.Add(page);
        }

        tabs.SelectedIndex = 1;
        column.Controls.Add(tabs);

        column.Controls.Add(Section("Lists"));
        ListBox list = new() { Size = new Size(229, 100), IntegralHeight = false };
        list.Items.AddRange(["Inbox", "Outbox", "Drafts", "Sent", "Archive", "Spam"]);
        list.SelectedIndex = 1;
        ImageList listImages = new() { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
        listImages.Images.AddRange([Icons.Document(), Icons.Picture(), Icons.Music()]);
        ListView files = new() { Size = new Size(229, 100), View = View.Details, SmallImageList = listImages, FullRowSelect = true, HideSelection = false };
        files.Columns.Add("File", 130);
        files.Columns.Add("Size", 70, HorizontalAlignment.Right);
        files.Items.Add(new ListViewItem(["report.docx", "48 KB"], 0));
        files.Items.Add(new ListViewItem(["beach.jpg", "2.1 MB"], 1)).Selected = true;
        files.Items.Add(new ListViewItem(["song.mp3", "5.4 MB"], 2));
        column.Controls.Add(Row(list, files));

        column.Controls.Add(Section("Data grid"));
        DataGridView grid = new()
        {
            Size = new Size(470, 28 + (3 * 26) + 2),
            BackgroundColor = SystemColors.Window,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight = 28,
            AllowUserToAddRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            ReadOnly = true,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        };
        grid.RowTemplate.Height = 26;
        grid.Columns.Add("name", "Name");
        grid.Columns.Add("role", "Role");
        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "active", HeaderText = "Active", FillWeight = 50 });
        grid.Columns.Add("tasks", "Tasks");
        grid.Columns["role"]!.SortMode = DataGridViewColumnSortMode.Programmatic;
        grid.Columns["role"]!.HeaderCell.SortGlyphDirection = SortOrder.Ascending;
        grid.Rows.Add("Maya Chen", "Design", true, 12);
        grid.Rows.Add("Leo Rossi", "Engineering", true, 7);
        grid.Rows.Add("Ana Silva", "Research", false, 3);
        grid.HandleCreated += (_, _) => BeginInvoke(() =>
        {
            grid.ClearSelection();
            grid.CurrentCell = grid.Rows[1].Cells[0];
            grid.Rows[1].Selected = true;
        });
        column.Controls.Add(grid);

        column.Controls.Add(Section("Modern controls"));
        column.Controls.Add(Row(
            new ChipLabel { Text = "Primary", Tone = ChipTone.Primary, Size = new Size(84, 26) },
            new ChipLabel { Text = "Success", Tone = ChipTone.Success, ShowDot = true, Size = new Size(92, 26) },
            new ChipLabel { Text = "Warning", Tone = ChipTone.Warning, Size = new Size(88, 26) },
            new ChipLabel { Text = "Danger", Tone = ChipTone.Danger, Size = new Size(80, 26) },
            new ChipLabel { Text = "Neutral", Tone = ChipTone.Neutral, Size = new Size(84, 26) }));
        SegmentedButton period = new() { Size = new Size(240, 34) };
        foreach (string text in new[] { "Day", "Week", "Month" })
        {
            period.Items.Add(new Segment { Text = text, Value = text });
        }

        period.SelectedIndex = 1;
        Sparkline spark = new() { Size = new Size(210, 34), ChartType = SparklineChartType.Area, Smooth = true, ShowLastPoint = true, Values = [3, 5, 4, 7, 6, 9, 8, 11, 10, 13] };
        column.Controls.Add(Row(period, spark));
        MeterBar storage = new() { Label = "Storage", Maximum = 120, Value = 42, Format = "{0:N0} / {1:N0} GB", Size = new Size(470, 40) };
        column.Controls.Add(storage);
        Stepper steps = new() { Size = new Size(470, 58) };
        steps.Steps.Add(new Step { Text = "Cart", State = StepState.Completed });
        steps.Steps.Add(new Step { Text = "Shipping", State = StepState.Active });
        steps.Steps.Add(new Step { Text = "Payment", State = StepState.Pending });
        column.Controls.Add(steps);
        return column;
    }

    private StatusStrip StatusBar()
    {
        StatusStrip status = new() { SizingGrip = false };
        ToolStripDropDownButton picker = new($"Theme: {Application.ThemeName}") { Alignment = ToolStripItemAlignment.Right };
        foreach (string theme in Application.BuiltInThemes)
        {
            ToolStripMenuItem item = new(theme) { Checked = theme == Application.ThemeName };
            item.Click += (_, _) =>
            {
                Application.SetTheme(theme);
                Build();
            };
            picker.DropDownItems.Add(item);
        }

        status.Items.AddRange([new ToolStripStatusLabel("Ready"), new ToolStripStatusLabel { Spring = true }, picker]);
        return status;
    }

    private static FlowLayoutPanel Column(int width) => new()
    {
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        MinimumSize = new Size(width, 0),
        Margin = new Padding(0),
    };

    private Label Section(string text, int top = 14) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font(Font.FontFamily, Font.Size + 2.5f),
        Margin = new Padding(0, top, 0, 6),
    };

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        FlowLayoutPanel row = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0, 0, 0, 4) };
        row.Controls.AddRange(controls);
        return row;
    }
}
