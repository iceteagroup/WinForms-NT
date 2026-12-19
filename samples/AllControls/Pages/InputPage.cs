// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace AllControls.Pages;

/// <summary>Buttons (every FlatStyle), check boxes, radio buttons, up-downs, track bars, progress bars, scroll bars, labels and links.</summary>
public sealed class InputPage : DemoPage
{
    private readonly Button _counter = new() { Text = "Click me", Name = "CounterButton", AutoSize = true };
    private readonly TrackBar _track = new() { Name = "VolumeTrack", Maximum = 100, TickFrequency = 10, LargeChange = 10, Value = 35, Dock = DockStyle.Top, TickStyle = TickStyle.Both };
    private readonly TrackBar _vertical = new() { Name = "VerticalTrack", Orientation = Orientation.Vertical, Maximum = 20, Value = 12, TickStyle = TickStyle.TopLeft, Dock = DockStyle.Right };
    private readonly ProgressBar _blocks = new() { Name = "BlocksProgress", Style = ProgressBarStyle.Blocks, Dock = DockStyle.Top, Height = 20 };
    private readonly ProgressBar _continuous = new() { Name = "ContinuousProgress", Style = ProgressBarStyle.Continuous, Dock = DockStyle.Top, Height = 14, Maximum = 20 };
    private readonly ProgressBar _marquee = new() { Name = "MarqueeProgress", Style = ProgressBarStyle.Marquee, Dock = DockStyle.Top, Height = 14, MarqueeAnimationSpeed = 40 };
    private readonly HScrollBar _red = new() { Maximum = 264, LargeChange = 10, Dock = DockStyle.Top, Name = "RedScroll" };
    private readonly HScrollBar _green = new() { Maximum = 264, LargeChange = 10, Dock = DockStyle.Top, Name = "GreenScroll" };
    private readonly VScrollBar _blue = new() { Maximum = 264, LargeChange = 10, Dock = DockStyle.Right, Name = "BlueScroll" };
    private readonly Panel _swatch = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, Name = "Swatch" };
    private readonly NumericUpDown _decimal = new() { Name = "PriceUpDown", DecimalPlaces = 2, Increment = 0.25m, Maximum = 10_000, Value = 19.99m, ThousandsSeparator = true, Width = 120 };
    private readonly NumericUpDown _hex = new() { Name = "HexUpDown", Hexadecimal = true, Maximum = 0xFFFF, Value = 0x2A, Width = 120 };
    private readonly NumericUpDown _quantity = new() { Name = "QuantityUpDown", Maximum = 1_000_000, Value = 1500, ThousandsSeparator = true, Width = 120, TextAlign = HorizontalAlignment.Right };
    private readonly DomainUpDown _size = new() { Name = "SizeUpDown", Wrap = true, ReadOnly = true, Width = 120 };
    private readonly GroupBox _stateTarget = Section("State target", DockStyle.Fill);
    private readonly ToolTip _tips = new() { AutoPopDelay = 8000, InitialDelay = 400, ShowAlways = true };
    private int _clicks;

    public InputPage(DemoContext context) : base(context)
    {
        TableLayoutPanel grid = new() { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 3, Name = "InputGrid" };
        for (int i = 0; i < 3; i++)
        {
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        }

        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 32));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 28));

        // Smaller than this, the page scrolls (the docked grid fills the larger display rectangle).
        AutoScroll = true;
        AutoScrollMinSize = new Size(840, 600);

        grid.Controls.Add(CreateButtons(), 0, 0);
        grid.Controls.Add(CreateChecks(), 1, 0);
        grid.Controls.Add(CreateNumbers(), 2, 0);
        grid.Controls.Add(CreateTracks(), 0, 1);
        grid.Controls.Add(CreateScrollBars(), 1, 1);
        grid.Controls.Add(CreateLabels(), 2, 1);
        Control state = CreateState();
        grid.Controls.Add(state, 0, 2);
        grid.SetColumnSpan(state, 3);
        Controls.Add(grid);
        UpdateSwatch();
    }

    public override string Counts => $"Clicks: {_clicks} — volume {_track.Value} — color {_swatch.BackColor.R},{_swatch.BackColor.G},{_swatch.BackColor.B}";

    private GroupBox CreateButtons()
    {
        GroupBox box = Section("Buttons", DockStyle.Fill);
        FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, AutoScroll = true };
        foreach (FlatStyle style in Enum.GetValues<FlatStyle>())
        {
            Button button = new() { Text = style.ToString(), FlatStyle = style, Width = 90 };
            button.Click += (s, e) => Context.Log($"{style} button clicked");
            _tips.SetToolTip(button, $"FlatStyle.{style}");
            flow.Controls.Add(button);
        }

        Button image = new() { Text = "Image above", Image = Icons.Large.Images["star"], TextImageRelation = TextImageRelation.ImageAboveText, Size = new Size(96, 64) };
        Button imageBefore = new() { Text = "Image before", Image = Icons.Small.Images["mail"], TextImageRelation = TextImageRelation.ImageBeforeText, AutoSize = true };
        Button disabled = new() { Text = "Disabled", Enabled = false, AutoSize = true };
        _counter.Click += (s, e) =>
        {
            _clicks++;
            _counter.Text = $"Clicked {_clicks} time{(_clicks == 1 ? string.Empty : "s")}";
            NotifyCounts();
        };
        Button flat = new() { Text = "Flat colors", FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0, 120, 212), ForeColor = Color.White, AutoSize = true };
        flat.FlatAppearance.BorderSize = 0;
        flat.FlatAppearance.MouseOverBackColor = Color.FromArgb(16, 110, 190);
        flow.Controls.AddRange([image, imageBefore, disabled, _counter, flat]);
        box.Controls.Add(flow);
        return box;
    }

    private GroupBox CreateChecks()
    {
        GroupBox box = Section("Check boxes and radio buttons", DockStyle.Fill);
        FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = true, AutoScroll = true };
        CheckBox normal = new() { Text = "Remember me", Checked = true, AutoSize = true, Name = "RememberCheck" };
        CheckBox three = new() { Text = "Three-state (indeterminate)", ThreeState = true, CheckState = CheckState.Indeterminate, AutoSize = true };
        CheckBox toggle = new() { Text = "Toggle button", Appearance = Appearance.Button, AutoSize = true };
        CheckBox right = new() { Text = "Check on the right", CheckAlign = ContentAlignment.MiddleRight, AutoSize = true };
        CheckBox flatCheck = new() { Text = "Flat style", FlatStyle = FlatStyle.Flat, AutoSize = true };
        foreach (CheckBox check in new[] { normal, three, toggle, right, flatCheck })
        {
            check.CheckStateChanged += (s, e) => Context.Log($"\"{check.Text}\": {check.CheckState}");
        }

        Panel group1 = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(3, 8, 3, 3) };
        string[] sizes = ["Small", "Medium", "Large"];
        for (int i = 0; i < sizes.Length; i++)
        {
            RadioButton radio = new() { Text = sizes[i], Checked = i == 1, AutoSize = true, Location = new Point(0, i * 24) };
            radio.CheckedChanged += (s, e) => { if (radio.Checked) Context.Log("Size: " + radio.Text); };
            group1.Controls.Add(radio);
        }

        FlowLayoutPanel group2 = new() { AutoSize = true, WrapContents = false, Margin = new Padding(3, 6, 3, 3) };
        foreach (string align in new[] { "Left", "Center", "Right" })
        {
            group2.Controls.Add(new RadioButton { Text = align, Appearance = Appearance.Button, AutoSize = true, Checked = align == "Left" });
        }

        flow.Controls.AddRange([normal, three, toggle, right, flatCheck, group1, group2]);
        box.Controls.Add(flow);
        return box;
    }

    private GroupBox CreateNumbers()
    {
        GroupBox box = Section("NumericUpDown and DomainUpDown", DockStyle.Fill);
        TableLayoutPanel table = new() { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (string size in new[] { "XS", "S", "M", "L", "XL", "XXL" })
        {
            _size.Items.Add(size);
        }

        _size.SelectedIndex = 2;
        _quantity.Accelerations.Add(new NumericUpDownAcceleration(2, 100));
        _quantity.Accelerations.Add(new NumericUpDownAcceleration(5, 1000));
        _decimal.ValueChanged += (s, e) => Context.Log($"Price: {_decimal.Value:C}");
        _size.SelectedItemChanged += (s, e) => Context.Log("Size: " + _size.Text);
        AddRow(table, "Price (2 decimals):", _decimal);
        AddRow(table, "Hexadecimal:", _hex);
        AddRow(table, "Quantity (accelerated):", _quantity);
        AddRow(table, "Size (wraps):", _size);
        DomainUpDown editable = new() { Width = 120, Sorted = true };
        editable.Items.AddRange(DemoData.Cities.Take(12).Select(c => c.Name).ToArray());
        editable.SelectedIndex = 0;
        AddRow(table, "City (sorted, editable):", editable);
        box.Controls.Add(table);
        return box;
    }

    private GroupBox CreateTracks()
    {
        GroupBox box = Section("TrackBar and ProgressBar", DockStyle.Fill);
        Label value = new() { Dock = DockStyle.Top, Height = 20, Name = "VolumeLabel" };
        _blocks.Value = _track.Value;
        _continuous.Value = _vertical.Value;
        _track.ValueChanged += (s, e) =>
        {
            _blocks.Value = _track.Value;
            value.Text = $"Volume: {_track.Value}%";
            NotifyCounts();
        };
        _vertical.ValueChanged += (s, e) => _continuous.Value = _vertical.Value;
        value.Text = $"Volume: {_track.Value}%";
        Panel stack = new() { Dock = DockStyle.Fill };
        stack.Controls.Add(_marquee);
        stack.Controls.Add(new Label { Text = "Marquee:", Dock = DockStyle.Top, Height = 18 });
        stack.Controls.Add(_continuous);
        stack.Controls.Add(new Label { Text = "Continuous (vertical track bar):", Dock = DockStyle.Top, Height = 18 });
        stack.Controls.Add(_blocks);
        stack.Controls.Add(value);
        stack.Controls.Add(_track);
        box.Controls.Add(stack);
        box.Controls.Add(_vertical);
        return box;
    }

    private GroupBox CreateScrollBars()
    {
        GroupBox box = Section("HScrollBar and VScrollBar (red, green, blue)", DockStyle.Fill);
        _red.Value = 30;
        _green.Value = 140;
        _blue.Value = 200;
        foreach (ScrollBar bar in new ScrollBar[] { _red, _green, _blue })
        {
            bar.ValueChanged += (s, e) => UpdateSwatch();
        }

        _swatch.Paint += (s, e) => TextRenderer.DrawText(e.Graphics, ColorTranslator.ToHtml(_swatch.BackColor), Font, _swatch.ClientRectangle,
            _swatch.BackColor.GetBrightness() > 0.5f ? Color.Black : Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        box.Controls.Add(_swatch);
        box.Controls.Add(_blue);
        box.Controls.Add(_green);
        box.Controls.Add(_red);
        return box;
    }

    private GroupBox CreateLabels()
    {
        GroupBox box = Section("Label and LinkLabel", DockStyle.Fill);
        FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        Label plain = new() { Text = "A plain label", AutoSize = true };
        Label bordered = new() { Text = "Fixed3D border, centered", BorderStyle = BorderStyle.Fixed3D, TextAlign = ContentAlignment.MiddleCenter, Size = new Size(220, 28) };
        Label ellipsis = new() { Text = "A long label that does not fit and ends with an ellipsis", AutoEllipsis = true, Size = new Size(200, 20), BorderStyle = BorderStyle.FixedSingle };
        Label image = new() { Text = "       With an image", Image = Icons.Small.Images["check"], ImageAlign = ContentAlignment.MiddleLeft, Size = new Size(200, 22) };
        _tips.SetToolTip(ellipsis, ellipsis.Text);
        LinkLabel links = new() { Text = "Visit the docs, the status page or the samples.", AutoSize = true, Name = "Links" };
        links.Links.Clear();
        links.Links.Add(10, 4, "docs");
        links.Links.Add(20, 11, "status");
        links.Links.Add(39, 7, "samples");
        links.LinkClicked += (s, e) =>
        {
            e.Link!.Visited = true;
            Context.Log($"Link clicked: {e.Link.LinkData}");
        };
        LinkLabel disabledLink = new() { Text = "A disabled link", AutoSize = true };
        disabledLink.Links[0].Enabled = false;
        flow.Controls.AddRange([plain, bordered, ellipsis, image, links, disabledLink]);
        box.Controls.Add(flow);
        return box;
    }

    private GroupBox CreateState()
    {
        GroupBox box = Section("Enabled, Visible and ToolTip toggles");
        box.Dock = DockStyle.Fill;
        FlowLayoutPanel target = new() { Dock = DockStyle.Fill, AutoScroll = true };
        target.Controls.AddRange(
        [
            new Button { Text = "Target button", AutoSize = true },
            new TextBox { Text = "Target text", Width = 140 },
            new CheckBox { Text = "Target check", AutoSize = true, Checked = true },
            new ComboBox { Items = { "One", "Two" }, SelectedIndex = 0, Width = 100, DropDownStyle = ComboBoxStyle.DropDownList },
            new TrackBar { Width = 140, Maximum = 10, Value = 4 },
        ]);
        _stateTarget.Controls.Add(target);
        CheckBox enabled = new() { Text = "Enabled", Checked = true, AutoSize = true, Name = "EnabledToggle" };
        CheckBox visible = new() { Text = "Visible", Checked = true, AutoSize = true, Name = "VisibleToggle" };
        CheckBox tips = new() { Text = "Tool tips", Checked = true, AutoSize = true };
        enabled.CheckedChanged += (s, e) => _stateTarget.Enabled = enabled.Checked;
        visible.CheckedChanged += (s, e) => _stateTarget.Visible = visible.Checked;
        tips.CheckedChanged += (s, e) => _tips.Active = tips.Checked;
        FlowLayoutPanel toggles = new() { Dock = DockStyle.Left, AutoSize = true, FlowDirection = FlowDirection.TopDown };
        toggles.Controls.AddRange([enabled, visible, tips]);
        box.Controls.Add(_stateTarget);
        box.Controls.Add(toggles);
        _tips.SetToolTip(enabled, "Enables or disables the controls on the right");
        return box;
    }

    private static void AddRow(TableLayoutPanel table, string text, Control control)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        table.Controls.Add(control, 1, row);
    }

    private void UpdateSwatch()
    {
        _swatch.BackColor = Color.FromArgb(Math.Min(255, _red.Value), Math.Min(255, _green.Value), Math.Min(255, _blue.Value));
        _swatch.Invalidate();
        NotifyCounts();
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("button clicks count", () =>
        {
            int before = _clicks;
            _counter.PerformClick();
            _counter.PerformClick();
            Smoke.Equal(before + 2, _clicks, "clicks");
            Smoke.Check(_counter.Text.Contains("Clicked", StringComparison.Ordinal), "the button text changed");
        });
        smoke.Step("track bar drives the progress bar", () =>
        {
            _track.Value = 80;
            Smoke.Equal(80, _blocks.Value, "progress value");
            _vertical.Value = 3;
            Smoke.Equal(3, _continuous.Value, "continuous progress value");
        });
        smoke.Step("scroll bars mix the color", () =>
        {
            _red.Value = 255;
            _green.Value = 0;
            _blue.Value = 10;
            Smoke.Equal(Color.FromArgb(255, 0, 10).ToArgb(), _swatch.BackColor.ToArgb(), "swatch");
        });
        smoke.Step("up-downs", () =>
        {
            _decimal.UpButton();
            Smoke.Equal(20.24m, _decimal.Value, "price after UpButton");
            _hex.Value = 255;
            Smoke.Equal("FF", _hex.Text, "hexadecimal text");
            _size.UpButton();
            _size.UpButton();
            _size.UpButton();
            _size.UpButton();
            Smoke.Equal("XL", _size.Text, "domain wraps (Up moves to the previous item)");
        });
        smoke.Step("enable and visible toggles", () =>
        {
            _stateTarget.Enabled = false;
            Smoke.Check(!_stateTarget.Controls[0].Controls[0].Enabled, "children disabled");
            _stateTarget.Enabled = true;
            _stateTarget.Visible = false;
            Smoke.Check(!_stateTarget.Controls[0].Visible, "children hidden");
            _stateTarget.Visible = true;
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tips.Dispose();
        }

        base.Dispose(disposing);
    }
}
