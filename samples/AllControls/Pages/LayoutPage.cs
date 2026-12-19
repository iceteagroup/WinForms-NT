// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace AllControls.Pages;

/// <summary>
///  Containers and layout: FlowLayoutPanel (both directions, wrapping), TableLayoutPanel (percent, absolute and auto-size
///  rows and columns, spans), nested SplitContainers and a Splitter, Panel (AutoScroll, borders, Anchor, minimum and
///  maximum sizes), GroupBox, nested TabControls (every alignment and appearance) and a UserControl.
/// </summary>
public sealed class LayoutPage : DemoPage
{
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Name = "LayoutTabs", ImageList = Icons.Small, HotTrack = true };
    private readonly FlowLayoutPanel _horizontal = new() { Name = "HorizontalFlow", Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true, BorderStyle = BorderStyle.FixedSingle };
    private readonly FlowLayoutPanel _vertical = new() { Name = "VerticalFlow", Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true, FlowDirection = FlowDirection.TopDown, BorderStyle = BorderStyle.FixedSingle };
    private readonly TableLayoutPanel _table = new() { Name = "SpanTable", Dock = DockStyle.Fill, CellBorderStyle = TableLayoutPanelCellBorderStyle.Single, GrowStyle = TableLayoutPanelGrowStyle.AddRows };
    private readonly SplitContainer _outerSplit = new() { Name = "OuterSplit", Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle };
    private readonly SplitContainer _innerSplit = new() { Name = "InnerSplit", Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, BorderStyle = BorderStyle.FixedSingle };
    private readonly Panel _anchorHost = new() { Name = "AnchorHost", BorderStyle = BorderStyle.Fixed3D, Size = new Size(360, 220), Location = new Point(10, 40) };
    private readonly TabControl _nested = new() { Name = "NestedTabs", Dock = DockStyle.Fill, ImageList = Icons.Small };
    private readonly FlowLayoutPanel _cards = new() { Name = "Cards", Dock = DockStyle.Fill, AutoScroll = true };
    private int _tiles;
    private int _tableRows;

    public LayoutPage(DemoContext context) : base(context)
    {
        AddTab("FlowLayoutPanel", "box", CreateFlow());
        AddTab("TableLayoutPanel", "sheet", CreateTable());
        AddTab("SplitContainer and Splitter", "gear", CreateSplits());
        AddTab("Panel, GroupBox, Anchor", "image", CreatePanels());
        AddTab("Nested TabControl", "folder", CreateNestedTabs());
        AddTab("UserControl", "user", CreateUserControls());
        Controls.Add(_tabs);
    }

    public override string Counts => $"Tiles: {_horizontal.Controls.Count} + {_vertical.Controls.Count} — table rows: {_table.RowCount} — nested tabs: {_nested.TabCount} ({_nested.Alignment}, {_nested.Appearance}) — cards: {_cards.Controls.Count}";

    private void AddTab(string text, string image, Control content)
    {
        TabPage page = new(text) { ImageKey = image, Padding = new Padding(6) };
        page.Controls.Add(content);
        _tabs.TabPages.Add(page);
    }

    // FlowLayoutPanel ---------------------------------------------------------------------------------------------------

    private Control CreateFlow()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        SplitContainer split = new() { Dock = DockStyle.Fill };
        GroupBox left = Section("LeftToRight, wrapping, AutoScroll", DockStyle.Fill);
        GroupBox right = Section("TopDown, wrapping", DockStyle.Fill);
        left.Controls.Add(_horizontal);
        right.Controls.Add(_vertical);
        split.Panel1.Controls.Add(left);
        split.Panel2.Controls.Add(right);
        SplitAt(split, 0.6);
        for (int i = 0; i < 24; i++)
        {
            AddTile();
        }

        CheckBox wrap = new() { Text = "WrapContents", Checked = true, AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        wrap.CheckedChanged += (s, e) => _horizontal.WrapContents = _vertical.WrapContents = wrap.Checked;
        CheckBox reverse = new() { Text = "Reverse (RightToLeft / BottomUp)", AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        reverse.CheckedChanged += (s, e) =>
        {
            _horizontal.FlowDirection = reverse.Checked ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            _vertical.FlowDirection = reverse.Checked ? FlowDirection.BottomUp : FlowDirection.TopDown;
        };
        panel.Controls.Add(split);
        panel.Controls.Add(CommandBar(
            Command("Add tile", (s, e) => AddTile(), "AddTile"),
            Command("Remove tile", (s, e) => RemoveTile(), "RemoveTile"),
            Command("Clear", (s, e) => { _horizontal.Controls.Clear(); _vertical.Controls.Clear(); NotifyCounts(); }, "ClearTiles"),
            wrap, reverse));
        return panel;
    }

    public void AddTile()
    {
        _tiles++;
        Random random = new(_tiles);
        Color color = Color.FromArgb(60 + random.Next(160), 60 + random.Next(160), 60 + random.Next(160));
        Label tile = new()
        {
            Text = $"Tile {_tiles}",
            Size = new Size(70 + random.Next(4) * 20, 40 + random.Next(3) * 12),
            BackColor = color,
            ForeColor = Color.White,
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(4 + _tiles % 3 * 2),
        };
        tile.Click += (s, e) => Context.Log($"{tile.Text}: {tile.Bounds}");
        (_tiles % 2 == 0 ? _vertical : _horizontal).Controls.Add(tile);
        NotifyCounts();
    }

    public void RemoveTile()
    {
        FlowLayoutPanel from = _horizontal.Controls.Count >= _vertical.Controls.Count ? _horizontal : _vertical;
        if (from.Controls.Count > 0)
        {
            Control last = from.Controls[^1];
            from.Controls.Remove(last);
            last.Dispose();
        }

        NotifyCounts();
    }

    // TableLayoutPanel --------------------------------------------------------------------------------------------------

    private Control CreateTable()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        _table.ColumnCount = 4;
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        _table.RowCount = 4;
        _table.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        _table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _table.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        Label header = new() { Text = "Header: spans the 4 columns (row 0, Absolute 44 px)", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, BackColor = Color.SteelBlue, ForeColor = Color.White };
        _table.Controls.Add(header, 0, 0);
        _table.SetColumnSpan(header, 4);
        _table.Controls.Add(new Label { Text = "Absolute 110 px", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        _table.Controls.Add(new TextBox { Text = "Percent 60 % (Dock Fill)", Dock = DockStyle.Fill }, 1, 1);
        _table.Controls.Add(new Button { Text = "AutoSize column", AutoSize = true }, 2, 1);
        _table.Controls.Add(new TextBox { Text = "Percent 40 %", Dock = DockStyle.Fill }, 3, 1);
        Label side = new() { Text = "Spans 2 rows", Dock = DockStyle.Fill, BackColor = Color.SeaGreen, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleCenter };
        _table.Controls.Add(side, 0, 2);
        _table.SetRowSpan(side, 2);
        TextBox body = new() { Multiline = true, Dock = DockStyle.Fill, Text = "Row 2: Percent 100 %; this cell spans 3 columns.\r\nResize the window: absolute sizes stay, percent sizes share the rest." };
        _table.Controls.Add(body, 1, 2);
        _table.SetColumnSpan(body, 3);
        FlowLayoutPanel footer = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        footer.Controls.AddRange([new Button { Text = "OK" }, new Button { Text = "Cancel" }]);
        _table.Controls.Add(footer, 1, 3);
        _table.SetColumnSpan(footer, 3);
        _tableRows = _table.RowCount;

        ComboBox border = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        border.Items.AddRange([.. Enum.GetNames<TableLayoutPanelCellBorderStyle>()]);
        border.SelectedItem = nameof(TableLayoutPanelCellBorderStyle.Single);
        border.SelectedIndexChanged += (s, e) => _table.CellBorderStyle = Enum.Parse<TableLayoutPanelCellBorderStyle>((string)border.SelectedItem!);
        panel.Controls.Add(_table);
        panel.Controls.Add(CommandBar(
            Command("Add row", (s, e) => AddTableRow(), "AddRow"),
            Command("Remove row", (s, e) => RemoveTableRow(), "RemoveRow"),
            Caption("Cell borders:"), border));
        return panel;
    }

    public void AddTableRow()
    {
        int row = _table.RowCount++;
        _table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _table.Controls.Add(new Label { Text = $"Added row {row}", AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        TextBox box = new() { Text = $"Value {row}", Dock = DockStyle.Fill };
        _table.Controls.Add(box, 1, row);
        _table.SetColumnSpan(box, 3);
        NotifyCounts();
    }

    public void RemoveTableRow()
    {
        if (_table.RowCount <= _tableRows)
        {
            return;
        }

        int row = _table.RowCount - 1;
        foreach (Control control in _table.Controls.Cast<Control>().Where(c => _table.GetRow(c) == row).ToArray())
        {
            _table.Controls.Remove(control);
            control.Dispose();
        }

        _table.RowStyles.RemoveAt(row);
        _table.RowCount--;
        NotifyCounts();
    }

    // SplitContainer and Splitter -------------------------------------------------------------------------------------

    private Control CreateSplits()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        static Label Fill(string text, Color color) => new() { Text = text, Dock = DockStyle.Fill, BackColor = color, ForeColor = Color.Black, TextAlign = ContentAlignment.MiddleCenter };
        _innerSplit.Panel1.Controls.Add(Fill("Inner Panel1 (horizontal split)", Color.FromArgb(225, 236, 250)));
        _innerSplit.Panel2.Controls.Add(Fill("Inner Panel2", Color.FromArgb(232, 245, 233)));
        _outerSplit.Panel1.Controls.Add(Fill("Outer Panel1 (FixedPanel = Panel1)", Color.FromArgb(253, 236, 226)));
        _outerSplit.Panel2.Controls.Add(_innerSplit);
        _outerSplit.FixedPanel = FixedPanel.Panel1;
        SplitAt(_outerSplit, 0.3);

        // A classic Splitter between docked panels at the bottom.
        Panel classic = new() { Dock = DockStyle.Bottom, Height = 110, BorderStyle = BorderStyle.FixedSingle };
        Label left = Fill("Docked Left", Color.FromArgb(243, 229, 245));
        left.Dock = DockStyle.Left;
        left.Width = 180;
        Splitter splitter = new() { Dock = DockStyle.Left, Width = 6, BackColor = Color.Gray, MinSize = 60, MinExtra = 80 };
        splitter.SplitterMoved += (s, e) => Context.Log($"Splitter moved to {e.SplitX}");
        classic.Controls.Add(Fill("Fill (drag the gray Splitter)", Color.FromArgb(255, 249, 219)));
        classic.Controls.Add(splitter);
        classic.Controls.Add(left);

        CheckBox orientation = new() { Text = "Outer horizontal", AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        orientation.CheckedChanged += (s, e) => _outerSplit.Orientation = orientation.Checked ? Orientation.Horizontal : Orientation.Vertical;
        CheckBox collapse = new() { Text = "Collapse outer Panel1", AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        collapse.CheckedChanged += (s, e) => _outerSplit.Panel1Collapsed = collapse.Checked;
        CheckBox fixedSplit = new() { Text = "IsSplitterFixed", AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        fixedSplit.CheckedChanged += (s, e) => _outerSplit.IsSplitterFixed = _innerSplit.IsSplitterFixed = fixedSplit.Checked;
        panel.Controls.Add(_outerSplit);
        panel.Controls.Add(classic);
        panel.Controls.Add(CommandBar(orientation, collapse, fixedSplit, Command("Swap inner orientation", (s, e) => _innerSplit.Orientation = _innerSplit.Orientation == Orientation.Horizontal ? Orientation.Vertical : Orientation.Horizontal)));
        return panel;
    }

    // Panels, GroupBox, Anchor ------------------------------------------------------------------------------------------

    private Control CreatePanels()
    {
        TableLayoutPanel grid = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 45));

        // Anchor: the host is resized with a track bar; the children follow their anchors.
        GroupBox anchors = Section("Anchor (resize the inner panel)", DockStyle.Fill);
        TrackBar size = new() { Minimum = 200, Maximum = 520, Value = 360, Dock = DockStyle.Top, TickFrequency = 40, Name = "AnchorSize" };
        size.ValueChanged += (s, e) => _anchorHost.Size = new Size(size.Value, 120 + (size.Value - 200) / 3);
        (string Text, AnchorStyles Anchor, Point Location)[] anchored =
        [
            ("Top, Left", AnchorStyles.Top | AnchorStyles.Left, new Point(6, 6)),
            ("Top, Right", AnchorStyles.Top | AnchorStyles.Right, new Point(250, 6)),
            ("Bottom, Left", AnchorStyles.Bottom | AnchorStyles.Left, new Point(6, 180)),
            ("Bottom, Right", AnchorStyles.Bottom | AnchorStyles.Right, new Point(250, 180)),
        ];
        foreach ((string text, AnchorStyles anchor, Point location) in anchored)
        {
            _anchorHost.Controls.Add(new Button { Text = text, Anchor = anchor, Location = location, Size = new Size(100, 26) });
        }

        _anchorHost.Controls.Add(new TextBox { Text = "Left, Right: stretches", Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, Location = new Point(6, 50), Width = 344 });
        _anchorHost.Controls.Add(new ListBox { Items = { "All four anchors", "grow both ways" }, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, Location = new Point(6, 82), Size = new Size(344, 90), IntegralHeight = false });
        Panel anchorScroll = new() { Dock = DockStyle.Fill, AutoScroll = true };
        anchorScroll.Controls.Add(_anchorHost);
        _anchorHost.Location = new Point(4, 4);
        anchors.Controls.Add(anchorScroll);
        anchors.Controls.Add(size);
        grid.Controls.Add(anchors, 0, 0);

        // AutoScroll: a large canvas in a small panel.
        GroupBox scroll = Section("Panel with AutoScroll (a 1600 × 1200 canvas)", DockStyle.Fill);
        Panel viewport = new() { Dock = DockStyle.Fill, AutoScroll = true, BorderStyle = BorderStyle.FixedSingle, Name = "Canvas" };
        Panel canvas = new() { Size = new Size(1600, 1200), BackColor = Color.White };
        canvas.Paint += (s, e) =>
        {
            using Pen grid = new(Color.Gainsboro);
            for (int x = 0; x < canvas.Width; x += 50)
            {
                e.Graphics.DrawLine(grid, x, 0, x, canvas.Height);
            }

            for (int y = 0; y < canvas.Height; y += 50)
            {
                e.Graphics.DrawLine(grid, 0, y, canvas.Width, y);
            }

            for (int i = 0; i < 30; i++)
            {
                Random random = new(i);
                using SolidBrush brush = new(Color.FromArgb(120, random.Next(256), random.Next(256), random.Next(256)));
                e.Graphics.FillEllipse(brush, random.Next(1500), random.Next(1100), 40 + random.Next(80), 40 + random.Next(80));
            }
        };
        viewport.Controls.Add(canvas);
        scroll.Controls.Add(viewport);
        grid.Controls.Add(scroll, 1, 0);

        // Borders, padding and margin.
        GroupBox borders = Section("BorderStyle, Padding, Margin", DockStyle.Fill);
        FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, AutoScroll = true };
        foreach (BorderStyle style in Enum.GetValues<BorderStyle>())
        {
            Panel p = new() { BorderStyle = style, Size = new Size(110, 60), Padding = new Padding(8), Margin = new Padding(10), BackColor = Color.FromArgb(240, 244, 250) };
            p.Controls.Add(new Label { Text = style.ToString(), Dock = DockStyle.Fill, BackColor = Color.FromArgb(200, 220, 245), ForeColor = Color.Black, TextAlign = ContentAlignment.MiddleCenter });
            flow.Controls.Add(p);
        }

        GroupBox auto = new() { Text = "AutoSize GroupBox", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(6) };
        auto.Controls.Add(new CheckBox { Text = "Grows with its content", AutoSize = true, Location = new Point(8, 22) });
        flow.Controls.Add(auto);
        borders.Controls.Add(flow);
        grid.Controls.Add(borders, 0, 1);

        // MinimumSize and MaximumSize.
        GroupBox limits = Section("MinimumSize and MaximumSize", DockStyle.Fill);
        Button limited = new() { Text = "Min 120 × 30, max 260 × 60 (Dock Fill)", Dock = DockStyle.Fill, MinimumSize = new Size(120, 30), MaximumSize = new Size(260, 60), Name = "LimitedButton" };
        Label limitedLabel = new() { Dock = DockStyle.Bottom, Height = 20 };
        limited.SizeChanged += (s, e) => limitedLabel.Text = "Size: " + limited.Size;
        limits.Controls.Add(limited);
        limits.Controls.Add(limitedLabel);
        grid.Controls.Add(limits, 1, 1);
        return grid;
    }

    // Nested TabControl -------------------------------------------------------------------------------------------------

    private Control CreateNestedTabs()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        for (int i = 0; i < 4; i++)
        {
            AddNestedTab();
        }

        ComboBox alignment = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90, Name = "TabAlignment" };
        alignment.Items.AddRange([.. Enum.GetNames<TabAlignment>()]);
        alignment.SelectedItem = nameof(TabAlignment.Top);
        alignment.SelectedIndexChanged += (s, e) => { _nested.Alignment = Enum.Parse<TabAlignment>((string)alignment.SelectedItem!); NotifyCounts(); };
        ComboBox appearance = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
        appearance.Items.AddRange([.. Enum.GetNames<TabAppearance>()]);
        appearance.SelectedItem = nameof(TabAppearance.Normal);
        appearance.SelectedIndexChanged += (s, e) => { _nested.Appearance = Enum.Parse<TabAppearance>((string)appearance.SelectedItem!); NotifyCounts(); };
        CheckBox multiline = new() { Text = "Multiline", AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        multiline.CheckedChanged += (s, e) => _nested.Multiline = multiline.Checked;
        panel.Controls.Add(_nested);
        panel.Controls.Add(CommandBar(
            Command("Add tab", (s, e) => AddNestedTab(), "AddTab"),
            Command("Remove tab", (s, e) => RemoveNestedTab(), "RemoveTab"),
            Command("Move left", (s, e) => MoveNestedTab(-1), "MoveTabLeft"),
            Caption("Alignment:"), alignment, Caption("Appearance:"), appearance, multiline));
        return panel;
    }

    public void AddNestedTab()
    {
        int number = _nested.TabCount + 1;
        TabPage page = new($"Tab {number}") { ImageIndex = number % Icons.All.Length, ToolTipText = $"Nested page {number}", Padding = new Padding(4) };

        // A second level of tabs inside each page, with the alignment opposite to the outer one.
        TabControl inner = new() { Dock = DockStyle.Fill, Alignment = number % 2 == 0 ? TabAlignment.Bottom : TabAlignment.Top, Appearance = number % 3 == 0 ? TabAppearance.FlatButtons : TabAppearance.Normal };
        for (int i = 1; i <= 3; i++)
        {
            TabPage innerPage = new($"Inner {number}.{i}");
            innerPage.Controls.Add(new Label { Text = $"Level 2 page {number}.{i}\nTabControl inside a TabPage inside a TabControl.", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter });
            inner.TabPages.Add(innerPage);
        }

        page.Controls.Add(inner);
        _nested.TabPages.Add(page);
        _nested.SelectedTab = page;
        NotifyCounts();
    }

    public void RemoveNestedTab()
    {
        if (_nested.SelectedTab is TabPage page)
        {
            _nested.TabPages.Remove(page);
            page.Dispose();
        }

        NotifyCounts();
    }

    public void MoveNestedTab(int delta)
    {
        if (_nested.SelectedTab is not TabPage page)
        {
            return;
        }

        int index = _nested.SelectedIndex + delta;
        if (index < 0 || index >= _nested.TabCount)
        {
            return;
        }

        _nested.TabPages.Remove(page);
        _nested.TabPages.Insert(index, page);
        _nested.SelectedTab = page;
    }

    // UserControl -------------------------------------------------------------------------------------------------------

    private Control CreateUserControls()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        foreach (Person person in DemoData.People(Context.Count(24, 6), seed: 12))
        {
            AddCard(person);
        }

        panel.Controls.Add(_cards);
        panel.Controls.Add(CommandBar(
            Caption("ContactCard is a UserControl (composite: avatar, labels, a button, its own event):"),
            Command("Add card", (s, e) => AddCard(DemoData.People(1, seed: 900 + _cards.Controls.Count)[0]), "AddCard"),
            Command("Remove card", (s, e) => { if (_cards.Controls.Count > 0) _cards.Controls[^1].Dispose(); NotifyCounts(); }, "RemoveCard")));
        return panel;
    }

    private void AddCard(Person person)
    {
        ContactCard card = new(person);
        card.Contact += (s, e) => Context.Log($"Contact {person.Name} at {person.Email}");
        _cards.Controls.Add(card);
        NotifyCounts();
    }

    /// <summary>A composite UserControl: an avatar, the name, the role and a button raising its own event.</summary>
    public sealed class ContactCard : UserControl
    {
        public ContactCard(Person person)
        {
            Person = person;
            Size = new Size(250, 86);
            Margin = new Padding(6);
            BorderStyle = BorderStyle.FixedSingle;
            Padding = new Padding(6);
            Avatar avatar = new() { Text = person.Name, AvatarSize = 48, Presence = person.Active ? AvatarPresence.Online : AvatarPresence.Offline, Bounds = new Rectangle(8, 8, 48, 48) };
            Label name = new() { Text = person.Name, Font = new Font(Font, FontStyle.Bold), AutoSize = true, Location = new Point(64, 8) };
            Label role = new() { Text = $"{person.Title}, {person.Department}", AutoEllipsis = true, Location = new Point(64, 28), Size = new Size(176, 18), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            Button contact = new() { Text = "Contact", Location = new Point(64, 50), AutoSize = true, Height = 26 };
            contact.Click += (s, e) => Contact?.Invoke(this, EventArgs.Empty);
            Controls.AddRange([avatar, name, role, contact]);
        }

        public Person Person { get; }

        public event EventHandler? Contact;
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("visit every layout tab", () =>
        {
            for (int i = 0; i < _tabs.TabCount; i++)
            {
                _tabs.SelectedIndex = i;
                Application.DoEvents();
            }

            _tabs.SelectedIndex = 0;
        });
        smoke.Step("flow: add, remove, wrap, reverse", () =>
        {
            int count = _horizontal.Controls.Count + _vertical.Controls.Count;
            AddTile();
            AddTile();
            Smoke.Equal(count + 2, _horizontal.Controls.Count + _vertical.Controls.Count, "added");
            RemoveTile();
            Smoke.Equal(count + 1, _horizontal.Controls.Count + _vertical.Controls.Count, "removed");
            _horizontal.PerformLayout();
            Control first = _horizontal.Controls[0], second = _horizontal.Controls[1];
            Smoke.Check(second.Left > first.Left || second.Top > first.Top, "left to right flow");
            _horizontal.FlowDirection = FlowDirection.RightToLeft;
            _horizontal.PerformLayout();
            Smoke.Check(_horizontal.Controls[1].Left < _horizontal.Controls[0].Left || _horizontal.Controls[1].Top > _horizontal.Controls[0].Top, "right to left flow");
            _horizontal.FlowDirection = FlowDirection.LeftToRight;
        });
        smoke.Step("table: add and remove rows, spans", () =>
        {
            _tabs.SelectedIndex = 1;
            Application.DoEvents();
            int rows = _table.RowCount;
            AddTableRow();
            AddTableRow();
            Smoke.Equal(rows + 2, _table.RowCount, "rows added");
            RemoveTableRow();
            RemoveTableRow();
            Smoke.Equal(rows, _table.RowCount, "rows removed");
            Control header = _table.GetControlFromPosition(0, 0)!;
            Smoke.Equal(4, _table.GetColumnSpan(header), "header span");
            Smoke.Check(header.Width > _table.GetColumnWidths()[0], "the header covers more than one column");
        });
        smoke.Step("splits: orientation, collapse", () =>
        {
            _tabs.SelectedIndex = 2;
            Application.DoEvents();
            SplitterPanel first = _outerSplit.Panel1;
            Smoke.Check(first.Parent == _outerSplit && _outerSplit.Panel2.Controls.Contains(_innerSplit), "the splitter panels");
            _outerSplit.Orientation = Orientation.Horizontal;
            _outerSplit.Orientation = Orientation.Vertical;
            _outerSplit.Panel1Collapsed = true;
            Smoke.Check(!_outerSplit.Panel1.Visible || _outerSplit.Panel1Collapsed, "collapsed");
            _outerSplit.Panel1Collapsed = false;
            _innerSplit.SplitterDistance = Math.Max(_innerSplit.Panel1MinSize, _innerSplit.Height / 3);
        });
        smoke.Step("anchors follow the host size", () =>
        {
            _tabs.SelectedIndex = 3;
            Application.DoEvents();
            Control topRight = _anchorHost.Controls[1];
            int right = _anchorHost.ClientSize.Width - topRight.Right;
            _anchorHost.Width += 80;
            Smoke.Equal(right, _anchorHost.ClientSize.Width - topRight.Right, "distance to the right edge");
            _anchorHost.Width -= 80;
        });
        smoke.Step("nested tabs: add, move, remove, every alignment and appearance", () =>
        {
            _tabs.SelectedIndex = 4;
            int count = _nested.TabCount;
            AddNestedTab();
            Smoke.Equal(count + 1, _nested.TabCount, "added");
            MoveNestedTab(-1);
            Smoke.Equal(count - 1, _nested.SelectedIndex, "moved left");
            RemoveNestedTab();
            Smoke.Equal(count, _nested.TabCount, "removed");
            foreach (TabAlignment alignment in Enum.GetValues<TabAlignment>())
            {
                _nested.Alignment = alignment;
                foreach (TabAppearance appearance in Enum.GetValues<TabAppearance>())
                {
                    _nested.Appearance = appearance;
                    Application.DoEvents();
                }
            }

            _nested.Alignment = TabAlignment.Top;
            _nested.Appearance = TabAppearance.Normal;
        });
        smoke.Step("user controls: add, raise the event, remove", () =>
        {
            _tabs.SelectedIndex = 5;
            int count = _cards.Controls.Count;
            AddCard(DemoData.People(1, seed: 77)[0]);
            Smoke.Equal(count + 1, _cards.Controls.Count, "added");
            ContactCard card = (ContactCard)_cards.Controls[^1];
            card.Controls.OfType<Button>().Single().PerformClick();
            card.Dispose();
            Smoke.Equal(count, _cards.Controls.Count, "removed");
            _tabs.SelectedIndex = 0;
        });
    }
}
