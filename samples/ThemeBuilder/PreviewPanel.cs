// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using ThemeGallery;

namespace ThemeBuilder;

/// <summary>
///  The preview: pages of controls in the theme being edited (set on this panel with
///  <see cref="Application.SetTheme(Control, Stream)"/>: the rest of the builder keeps the application theme). The
///  windows and dialogs opened from here are shown for this panel, so they use the theme too. Controls, lists and data,
///  menus and containers, windows and dialogs (embedded forms show the caption and the borders; real windows,
///  message boxes and the common dialogs open from buttons) and WinForms-NT's modern controls.
/// </summary>
internal sealed class PreviewPanel : UserControl
{
    private static readonly DateTime s_today = new(2026, 11, 25);
    private readonly TabControl _tabs;
    private readonly List<Form> _embedded = [];

    internal PreviewPanel()
    {
        _tabs = new TabControl { Dock = DockStyle.Fill };
        _tabs.TabPages.Add(Page("Controls", ControlsPage()));
        _tabs.TabPages.Add(Page("Lists and data", DataPage()));
        _tabs.TabPages.Add(Page("Menus and containers", ContainersPage()));
        _tabs.TabPages.Add(Page("Windows and dialogs", WindowsPage()));
        _tabs.TabPages.Add(Page("Modern", ModernPage()));
        Controls.Add(_tabs);

        // A page opens at its top, even when the control that gets the focus is further down.
        _tabs.SelectedIndexChanged += (_, _) =>
        {
            if (_tabs.SelectedTab is { } page && IsHandleCreated)
            {
                BeginInvoke(() => page.AutoScrollPosition = Point.Empty);
            }
        };
    }

    /// <summary>The menu the screenshots show open.</summary>
    internal ToolStripMenuItem? FileMenu { get; private set; }

    internal TabControl Tabs => _tabs;

    private static TabPage Page(string text, Control content)
    {
        TabPage page = new(text) { AutoScroll = true, Padding = new Padding(0), UseVisualStyleBackColor = true };
        content.Location = Point.Empty;
        page.Controls.Add(content);
        return page;
    }

    // -------------------------------------------------------------------------------------------------------------
    // Pages
    // -------------------------------------------------------------------------------------------------------------

    private Control ControlsPage()
    {
        FlowLayoutPanel left = Column();
        left.Controls.Add(Section("Buttons", top: 0));
        left.Controls.Add(Row(new Button { Text = "Default", AutoSize = true }.Also(b => b.NotifyDefault(true)), new Button { Text = "Button", AutoSize = true }, new Button { Text = "Disabled", AutoSize = true, Enabled = false }));
        left.Controls.Add(Row(
            new CheckBox { Text = "Toggle", Appearance = Appearance.Button, AutoSize = true, TextAlign = ContentAlignment.MiddleCenter, MinimumSize = new Size(75, 0) },
            new CheckBox { Text = "Checked", Appearance = Appearance.Button, Checked = true, AutoSize = true, TextAlign = ContentAlignment.MiddleCenter, MinimumSize = new Size(75, 0) },
            new Button { Text = "Flat", FlatStyle = FlatStyle.Flat, AutoSize = true },
            new Button { Text = "Starred", Image = Icons.Star(), TextImageRelation = TextImageRelation.ImageBeforeText, AutoSize = true }));
        left.Controls.Add(Row(new LinkLabel { Text = "Link label", AutoSize = true }, new LinkLabel { Text = "Visited link", LinkVisited = true, AutoSize = true }, new Label { Text = "Disabled label", Enabled = false, AutoSize = true }));

        left.Controls.Add(Section("Selection"));
        left.Controls.Add(Row(
            new CheckBox { Text = "Unchecked", AutoSize = true },
            new CheckBox { Text = "Checked", Checked = true, AutoSize = true },
            new CheckBox { Text = "Mixed", ThreeState = true, CheckState = CheckState.Indeterminate, AutoSize = true },
            new CheckBox { Text = "Off", Checked = true, Enabled = false, AutoSize = true }));
        left.Controls.Add(Row(
            new RadioButton { Text = "Day", AutoSize = true },
            new RadioButton { Text = "Week", Checked = true, AutoSize = true },
            new RadioButton { Text = "Month", AutoSize = true, Enabled = false }));
        left.Controls.Add(Row(
            new CheckBox { Text = "Wi-Fi", Appearance = Appearance.ToggleSwitch, Checked = true, AutoSize = true },
            new CheckBox { Text = "Bluetooth", Appearance = Appearance.ToggleSwitch, AutoSize = true },
            new CheckBox { Text = "Locked", Appearance = Appearance.ToggleSwitch, Checked = true, Enabled = false, AutoSize = true }));

        left.Controls.Add(Section("Input"));
        left.Controls.Add(Row(new TextBox { PlaceholderText = "Name", Width = 180 }, new TextBox { Text = "Filled", Width = 180 }));
        left.Controls.Add(Row(new TextBox { Text = "secret", UseSystemPasswordChar = true, Width = 180 }, new TextBox { Text = "Read only", ReadOnly = true, Width = 180 }));
        left.Controls.Add(Row(new TextBox { Text = "Disabled", Enabled = false, Width = 180 }, new MaskedTextBox { Mask = "(999) 000-0000", Width = 180 }));
        ComboBox coffee = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
        coffee.Items.AddRange(["Cappuccino", "Espresso", "Latte"]);
        coffee.SelectedIndex = 0;
        ComboBox city = new() { Width = 180 };
        city.Items.AddRange(["Lisbon", "Porto", "Faro"]);
        city.Text = "Lisbon";
        left.Controls.Add(Row(coffee, city));
        left.Controls.Add(Row(
            new DateTimePicker { Format = DateTimePickerFormat.Short, Value = new DateTime(2026, 11, 18), Width = 180 },
            new NumericUpDown { Value = 42, Width = 180 }));
        left.Controls.Add(new RichTextBox { Text = "A rich text box.\nWith a second line, and a third one to show its scroll bar.\nThree.\nFour.\nFive.", Size = new Size(366, 70) });

        FlowLayoutPanel right = Column();
        right.Padding = new Padding(24, 0, 0, 0);
        right.Controls.Add(Section("Range", top: 0));
        right.Controls.Add(new TrackBar { Maximum = 10, Value = 4, Width = 220, Margin = new Padding(0) });
        right.Controls.Add(new ProgressBar { Value = 60, Width = 220, Height = 14, Margin = new Padding(3, 4, 3, 8) });
        right.Controls.Add(new ProgressBar { Style = ProgressBarStyle.Marquee, Width = 220, Height = 14, Margin = new Padding(3, 4, 3, 8) });
        DomainUpDown size = new() { Width = 220 };
        size.Items.AddRange(new[] { "Large", "Medium", "Small" });
        size.SelectedIndex = 1;
        right.Controls.Add(size);
        right.Controls.Add(Section("Calendar"));
        MonthCalendar calendar = new() { TodayDate = s_today, MaxSelectionCount = 1 };
        calendar.SetDate(new DateTime(2026, 11, 18));
        right.Controls.Add(calendar);
        right.Controls.Add(Section("Scroll bars"));
        right.Controls.Add(Row(new HScrollBar { Width = 180, Value = 30 }, new VScrollBar { Height = 60, Value = 50 }));

        return Row(Padded(left), right).Also(r => r.Padding = new Padding(16, 12, 16, 16));
    }

    private Control DataPage()
    {
        FlowLayoutPanel page = Column();
        page.Padding = new Padding(16, 12, 16, 16);

        ImageList images = new() { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
        images.Images.AddRange([Icons.Folder(), Icons.Document(), Icons.Picture(), Icons.Music(), Icons.Mail()]);

        page.Controls.Add(Section("Trees and lists", top: 0));
        TreeView tree = new() { Size = new Size(200, 170), ImageList = images, HideSelection = false, CheckBoxes = false };
        TreeNode documents = tree.Nodes.Add("documents", "Documents", 0, 0);
        TreeNode invoices = documents.Nodes.Add("invoices", "Invoices", 1, 1);
        documents.Nodes.Add("reports", "Reports", 1, 1);
        tree.Nodes.Add("photos", "Photos", 2, 2).Nodes.Add("2026", "2026", 2, 2);
        tree.Nodes.Add("music", "Music", 3, 3);
        documents.Expand();
        tree.SelectedNode = invoices;

        ListBox list = new() { Size = new Size(150, 170), IntegralHeight = false };
        list.Items.AddRange(["Inbox", "Outbox", "Drafts", "Sent", "Archive", "Spam", "Trash", "Notes", "Later", "Read"]);
        list.SelectedIndex = 1;
        CheckedListBox checks = new() { Size = new Size(150, 170), IntegralHeight = false, CheckOnClick = true };
        checks.Items.AddRange(["Email", "Phone", "Letter", "Fax"]);
        checks.SetItemChecked(0, true);
        checks.SetItemChecked(2, true);
        page.Controls.Add(Row(tree, list, checks));

        page.Controls.Add(Section("List view"));
        ListView files = new() { Size = new Size(520, 130), View = View.Details, SmallImageList = images, FullRowSelect = true, HideSelection = false, CheckBoxes = true, GridLines = false };
        files.Columns.Add("File", 220);
        files.Columns.Add("Type", 130);
        files.Columns.Add("Size", 100, HorizontalAlignment.Right);
        ListViewGroup docs = new("Documents");
        ListViewGroup media = new("Media");
        files.Groups.AddRange([docs, media]);
        files.Items.Add(new ListViewItem(["report.docx", "Document", "48 KB"], 1, docs) { Checked = true });
        files.Items.Add(new ListViewItem(["mail.eml", "Message", "6 KB"], 4, docs));
        files.Items.Add(new ListViewItem(["beach.jpg", "Picture", "2.1 MB"], 2, media)).Selected = true;
        files.Items.Add(new ListViewItem(["song.mp3", "Music", "5.4 MB"], 3, media));
        page.Controls.Add(files);

        page.Controls.Add(Section("Data grid"));
        DataGridView grid = new()
        {
            Size = new Size(520, 150),
            BackgroundColor = SystemColors.Window,
            AllowUserToAddRows = true,
            AllowUserToResizeRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        };
        grid.Columns.Add("name", "Name");
        grid.Columns.Add("role", "Role");
        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "active", HeaderText = "Active", FillWeight = 50 });
        DataGridViewComboBoxColumn level = new() { Name = "level", HeaderText = "Level", FillWeight = 70 };
        level.Items.AddRange("Junior", "Senior", "Lead");
        grid.Columns.Add(level);
        grid.Columns.Add(new DataGridViewButtonColumn { Name = "open", HeaderText = "", Text = "Open", UseColumnTextForButtonValue = true, FillWeight = 50 });
        grid.Rows.Add("Maya Chen", "Design", true, "Lead");
        grid.Rows.Add("Leo Rossi", "Engineering", true, "Senior");
        grid.Rows.Add("Ana Silva", "Research", false, "Junior");
        grid.Rows.Add("Sam Okafor", "Support", true, "Senior");
        page.Controls.Add(grid);

        page.Controls.Add(Section("Property grid"));
        page.Controls.Add(new PropertyGrid { Size = new Size(520, 200), SelectedObject = new Button { Text = "Sample" }, HelpVisible = false, ToolbarVisible = true });
        return page;
    }

    private Control ContainersPage()
    {
        FlowLayoutPanel page = Column();
        page.Padding = new Padding(16, 12, 16, 16);
        page.Controls.Add(Section("Menu, tool and status strips", top: 0));

        Panel app = new() { Size = new Size(520, 250), BorderStyle = BorderStyle.FixedSingle };
        MenuStrip menu = new();
        FileMenu = new ToolStripMenuItem("File");
        FileMenu.DropDownItems.AddRange(
        [
            new ToolStripMenuItem("New", Icons.Document(), null, Keys.Control | Keys.N),
            new ToolStripMenuItem("Open...", Icons.Folder(), null, Keys.Control | Keys.O),
            new ToolStripMenuItem("Save", Icons.Save(), null, Keys.Control | Keys.S),
            new ToolStripMenuItem("Copy", Icons.Copy(), null, Keys.Control | Keys.C) { Enabled = false },
            new ToolStripSeparator(),
            new ToolStripMenuItem("Show grid") { Checked = true },
            new ToolStripMenuItem("Recent", null, new ToolStripMenuItem("ocean.json"), new ToolStripMenuItem("forest.json")),
        ]);
        ToolStripMenuItem edit = new("Edit", null, new ToolStripMenuItem("Undo"), new ToolStripMenuItem("Redo"));
        menu.Items.AddRange([FileMenu, edit, new ToolStripMenuItem("View"), new ToolStripMenuItem("Help")]);
        ToolStrip tools = new();
        tools.Items.AddRange(
        [
            new ToolStripButton(null, Icons.Document()) { ToolTipText = "New" },
            new ToolStripButton(null, Icons.Folder()) { ToolTipText = "Open" },
            new ToolStripButton(null, Icons.Save()) { ToolTipText = "Save" },
            new ToolStripSeparator(),
            new ToolStripButton("Bold") { Checked = true },
            new ToolStripButton("Share", Icons.Share()),
            new ToolStripComboBox { Items = { "100 %", "150 %" }, Text = "100 %", Width = 70 },
            new ToolStripDropDownButton("More", null, new ToolStripMenuItem("Print"), new ToolStripMenuItem("Export")),
            new ToolStripSplitButton("Send", Icons.Mail(), new ToolStripMenuItem("Send later")),
        ]);
        StatusStrip status = new();
        status.Items.AddRange([new ToolStripStatusLabel("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft }, new ToolStripProgressBar { Value = 40 }, new ToolStripStatusLabel("Ln 12, Col 4")]);
        SplitContainer split = new() { Dock = DockStyle.Fill, SplitterDistance = 150 };
        ImageList images = new() { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
        images.Images.AddRange([Icons.Folder(), Icons.Document()]);
        TreeView tree = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, ImageList = images };
        tree.Nodes.Add("Projects", "Projects", 0, 0).Nodes.Add("Readme", "readme.md", 1, 1);
        tree.ExpandAll();
        split.Panel1.Controls.Add(tree);
        split.Panel2.Controls.Add(new TextBox { Multiline = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, Text = "Right-click for a context menu." });
        ContextMenuStrip context = new();
        context.Items.AddRange([new ToolStripMenuItem("Cut"), new ToolStripMenuItem("Copy"), new ToolStripMenuItem("Paste"), new ToolStripSeparator(), new ToolStripMenuItem("Select all")]);
        split.Panel2.Controls[0].ContextMenuStrip = context;
        app.Controls.AddRange([split, status, tools, menu]);
        page.Controls.Add(app);

        page.Controls.Add(Section("Tabs"));
        ImageList tabImages = new() { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
        tabImages.Images.AddRange([Icons.Document(), Icons.Mail(), Icons.Picture()]);
        TabControl tabs = new() { Size = new Size(520, 90), ImageList = tabImages };
        foreach ((string text, int image) in new[] { ("Home", 0), ("Messages", 1), ("Gallery", 2) })
        {
            TabPage tab = new(text) { ImageIndex = image, UseVisualStyleBackColor = true };
            tab.Controls.Add(new Label { Text = $"{text} content", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter });
            tabs.TabPages.Add(tab);
        }

        tabs.SelectedIndex = 1;
        page.Controls.Add(tabs);

        page.Controls.Add(Section("Group box and panels"));
        GroupBox group = new() { Text = "Group box", Size = new Size(250, 80) };
        group.Controls.Add(new RadioButton { Text = "Option one", AutoSize = true, Location = new Point(12, 24), Checked = true });
        group.Controls.Add(new RadioButton { Text = "Option two", AutoSize = true, Location = new Point(12, 48) });
        Panel panel = new() { BorderStyle = BorderStyle.FixedSingle, Size = new Size(120, 72), Margin = new Padding(3, 9, 3, 3) };
        panel.Controls.Add(new Label { Text = "Single border", AutoSize = true, Location = new Point(10, 26) });
        Panel sunken = new() { BorderStyle = BorderStyle.Fixed3D, Size = new Size(120, 72), Margin = new Padding(3, 9, 3, 3) };
        sunken.Controls.Add(new Label { Text = "3D border", AutoSize = true, Location = new Point(10, 26) });
        page.Controls.Add(Row(group, panel, sunken));
        return page;
    }

    private Control WindowsPage()
    {
        FlowLayoutPanel page = Column();
        page.Padding = new Padding(16, 12, 16, 16);
        page.Controls.Add(Section("Window chrome", top: 0));
        page.Controls.Add(new Label { Text = "Embedded forms: a sizable window, a tool window and a fixed dialog.", AutoSize = true, ForeColor = SystemColors.GrayText });

        Panel desk = new() { Size = new Size(540, 240), BackColor = SystemColors.AppWorkspace, Margin = new Padding(0, 6, 0, 0) };
        desk.Controls.Add(Embedded("Document", FormBorderStyle.Sizable, new Rectangle(12, 12, 280, 150), form =>
        {
            form.Controls.Add(new TextBox { Multiline = true, Dock = DockStyle.Fill, Text = "A sizable form.", BorderStyle = BorderStyle.None });
        }));
        desk.Controls.Add(Embedded("Tools", FormBorderStyle.SizableToolWindow, new Rectangle(306, 12, 220, 100), form =>
        {
            form.Controls.Add(new CheckBox { Text = "Snap to grid", Checked = true, AutoSize = true, Location = new Point(10, 10) });
            form.Controls.Add(new TrackBar { Width = 180, Location = new Point(6, 32), Value = 3 });
        }));
        desk.Controls.Add(Embedded("Confirm", FormBorderStyle.FixedDialog, new Rectangle(220, 120, 300, 110), form =>
        {
            form.Controls.Add(new Label { Text = "Save the changes?", AutoSize = true, Location = new Point(12, 14) });
            form.Controls.Add(new Button { Text = "Save", Location = new Point(118, 42) }.Also(b => b.NotifyDefault(true)));
            form.Controls.Add(new Button { Text = "Cancel", Location = new Point(200, 42) });
        }));
        page.Controls.Add(desk);

        page.Controls.Add(Section("Real windows and dialogs"));
        page.Controls.Add(Row(
            Action("Window...", () => SampleWindow().Show(this)),
            Action("Dialog...", () =>
            {
                using Form dialog = SampleWindow();
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = dialog.MinimizeBox = false;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.ShowDialog(this);
            }),
            Action("Tool window...", () =>
            {
                Form tool = SampleWindow();
                tool.FormBorderStyle = FormBorderStyle.SizableToolWindow;
                tool.Size = new Size(260, 200);
                tool.Show(this);
            })));
        page.Controls.Add(Row(
            Action("Message box...", () => MessageBox.Show(this, "The theme was saved.", "Theme builder", MessageBoxButtons.OK, MessageBoxIcon.Information)),
            Action("Question...", () => MessageBox.Show(this, "Replace the existing theme file?", "Theme builder", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning)),
            Action("Error...", () => MessageBox.Show(this, "The file could not be read.", "Theme builder", MessageBoxButtons.AbortRetryIgnore, MessageBoxIcon.Error))));
        page.Controls.Add(Row(
            Action("Open file...", () =>
            {
                using OpenFileDialog dialog = new() { Filter = "Theme files (*.json)|*.json|All files (*.*)|*.*" };
                dialog.ShowDialog(this);
            }),
            Action("Color...", () =>
            {
                using ColorDialog dialog = new() { FullOpen = true };
                dialog.ShowDialog(this);
            }),
            Action("Font...", () =>
            {
                using FontDialog dialog = new();
                dialog.ShowDialog(this);
            }),
            Action("Folder...", () =>
            {
                using FolderBrowserDialog dialog = new();
                dialog.ShowDialog(this);
            })));

        page.Controls.Add(Section("Tooltips"));
        Button hover = new() { Text = "Hover me", AutoSize = true };
        ToolTip tip = new();
        tip.SetToolTip(hover, "A tooltip in the theme's Info colors.");
        Button balloon = new() { Text = "Balloon", AutoSize = true };
        ToolTip balloonTip = new() { IsBalloon = true, ToolTipTitle = "Balloon", ToolTipIcon = ToolTipIcon.Info };
        balloonTip.SetToolTip(balloon, "A balloon tooltip.");
        page.Controls.Add(Row(hover, balloon));
        return page;
    }

    private Control ModernPage()
    {
        FlowLayoutPanel page = Column();
        page.Padding = new Padding(16, 12, 16, 16);
        page.Controls.Add(Section("Chips", top: 0));
        page.Controls.Add(Row(
            new ChipLabel { Text = "Primary", Tone = ChipTone.Primary, Size = new Size(84, 26) },
            new ChipLabel { Text = "Success", Tone = ChipTone.Success, ShowDot = true, Size = new Size(92, 26) },
            new ChipLabel { Text = "Warning", Tone = ChipTone.Warning, Size = new Size(88, 26) },
            new ChipLabel { Text = "Danger", Tone = ChipTone.Danger, Size = new Size(80, 26) },
            new ChipLabel { Text = "Neutral", Tone = ChipTone.Neutral, Size = new Size(84, 26) }));
        page.Controls.Add(Section("Segmented button and sparkline"));
        SegmentedButton period = new() { Size = new Size(240, 34) };
        foreach (string text in new[] { "Day", "Week", "Month" })
        {
            period.Items.Add(new Segment { Text = text, Value = text });
        }

        period.SelectedIndex = 1;
        Sparkline spark = new() { Size = new Size(240, 34), ChartType = SparklineChartType.Area, Smooth = true, ShowLastPoint = true, Values = [3, 5, 4, 7, 6, 9, 8, 11, 10, 13] };
        page.Controls.Add(Row(period, spark));
        page.Controls.Add(Section("Meter bar and stepper"));
        page.Controls.Add(new MeterBar { Label = "Storage", Maximum = 120, Value = 42, Format = "{0:N0} / {1:N0} GB", Size = new Size(500, 40) });
        Stepper steps = new() { Size = new Size(500, 58) };
        steps.Steps.Add(new Step { Text = "Cart", State = StepState.Completed });
        steps.Steps.Add(new Step { Text = "Shipping", State = StepState.Active });
        steps.Steps.Add(new Step { Text = "Payment", State = StepState.Pending });
        page.Controls.Add(steps);
        return page;
    }

    // -------------------------------------------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------------------------------------------

    private Form Embedded(string title, FormBorderStyle border, Rectangle bounds, Action<Form> fill)
    {
        Form form = new()
        {
            TopLevel = false,
            Text = title,
            FormBorderStyle = border,
            Bounds = bounds,
            ShowInTaskbar = false,
            Icon = null,
        };
        fill(form);
        form.Show();
        _embedded.Add(form);
        return form;
    }

    private static Form SampleWindow()
    {
        Form form = new() { Text = "Sample window", Size = new Size(380, 260), StartPosition = FormStartPosition.CenterParent };
        FlowLayoutPanel content = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, Padding = new Padding(12) };
        content.Controls.Add(new Label { Text = "A window in the theme being edited.", AutoSize = true });
        content.Controls.Add(new TextBox { Width = 300, PlaceholderText = "Type here" });
        content.Controls.Add(new CheckBox { Text = "Remember me", AutoSize = true, Checked = true });
        Button close = new() { Text = "Close", AutoSize = true };
        close.Click += (_, _) => form.Close();
        content.Controls.Add(close);
        form.Controls.Add(content);
        form.AcceptButton = close;
        return form;
    }

    private static Button Action(string text, Action action)
    {
        Button button = new() { Text = text, AutoSize = true, MinimumSize = new Size(100, 0) };
        button.Click += (_, _) => action();
        return button;
    }

    private static FlowLayoutPanel Column() => new()
    {
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Margin = new Padding(0),
    };

    private static Control Padded(Control control)
    {
        control.Margin = new Padding(0);
        return control;
    }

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

internal static class ControlExtensions
{
    /// <summary>Runs <paramref name="action"/> on <paramref name="value"/> and returns it (object initializers that need a call).</summary>
    internal static T Also<T>(this T value, Action<T> action)
    {
        action(value);
        return value;
    }
}
