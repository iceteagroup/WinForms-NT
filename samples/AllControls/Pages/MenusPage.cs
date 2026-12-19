// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace AllControls.Pages;

/// <summary>
///  Menus and toolbars: a ToolStripContainer with a MenuStrip and ToolStrips (every item type, overflow), a vertical
///  ToolStrip, a StatusStrip, a ContextMenuStrip and a ToolStripDropDown hosting a control; items added, removed,
///  enabled and checked at run time; renderers switched.
/// </summary>
public sealed class MenusPage : DemoPage
{
    private readonly ToolStripContainer _container = new() { Dock = DockStyle.Fill, Name = "ToolContainer" };
    private readonly MenuStrip _menu = new() { Name = "DemoMenu", Dock = DockStyle.None };
    private readonly ToolStrip _standard = new() { Name = "StandardStrip", Dock = DockStyle.None };
    private readonly ToolStrip _formatting = new() { Name = "FormattingStrip", Dock = DockStyle.None };
    private readonly ToolStrip _tools = new() { Name = "ToolsStrip", Dock = DockStyle.None, LayoutStyle = ToolStripLayoutStyle.VerticalStackWithOverflow };
    private readonly StatusStrip _status = new() { Name = "DemoStatus", Dock = DockStyle.None };
    private readonly ListBox _log = new() { Name = "ClickLog", Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly ContextMenuStrip _context = new() { Name = "LogMenu" };
    private readonly ToolStripStatusLabel _statusText = new("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripProgressBar _statusProgress = new() { Value = 40, Name = "StatusProgress" };
    private readonly ToolStripProgressBar _progress = new() { Value = 65, Width = 80, Name = "StripProgress" };
    private readonly ToolStripComboBox _fontSize = new() { Name = "FontSize", AutoSize = false, Width = 60, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly ToolStripTextBox _search = new() { Name = "StripSearch", AutoSize = false, Width = 120 };
    private readonly ToolStripButton _bold = new("B") { CheckOnClick = true, Name = "BoldButton", Font = new Font(Control.DefaultFont, FontStyle.Bold), ToolTipText = "Bold (Ctrl+B)" };
    private readonly ToolStripMenuItem _wordWrap = new("&Word wrap") { CheckOnClick = true, Checked = true, Name = "WordWrapItem" };
    private int _added;

    public MenusPage(DemoContext context) : base(context)
    {
        CreateMenu();
        CreateStandard();
        CreateFormatting();
        CreateTools();
        CreateStatus();
        CreateContent();

        // Two rows at the top (menu, then two tool strips side by side), a vertical strip on the left, the status at the bottom.
        _container.TopToolStripPanel.Join(_menu, 0);
        _container.TopToolStripPanel.Join(_formatting, 1);
        _container.TopToolStripPanel.Join(_standard, 1);
        _container.LeftToolStripPanel.Join(_tools);
        _container.BottomToolStripPanel.Join(_status);
        Controls.Add(_container);
    }

    public override string Counts => $"Tool strip items: {_standard.Items.Count} standard, {_formatting.Items.Count} formatting, {_tools.Items.Count} tools — menu items: {CountItems(_menu.Items)} — log: {_log.Items.Count}";

    private static int CountItems(ToolStripItemCollection items) => items.Cast<ToolStripItem>().Sum(i => 1 + (i is ToolStripDropDownItem d ? CountItems(d.DropDownItems) : 0));

    private void Log(string text)
    {
        _log.Items.Add(text);
        _log.TopIndex = Math.Max(0, _log.Items.Count - 1);
        _statusText.Text = text;
        NotifyCounts();
    }

    private ToolStripMenuItem Item(string text, string? image = null, Keys keys = Keys.None) =>
        new(text, image is null ? null : Icons.Small.Images[image], (s, e) => Log("Menu: " + text.Replace("&", string.Empty, StringComparison.Ordinal)), keys);

    private void CreateMenu()
    {
        ToolStripMenuItem file = new("&File");
        ToolStripMenuItem recent = new("&Recent files", Icons.Small.Images["folder"]);
        for (int i = 1; i <= 8; i++)
        {
            recent.DropDownItems.Add(Item($"&{i} report-{2018 + i}.docx", "doc"));
        }

        file.DropDownItems.AddRange([Item("&New", "file", Keys.Control | Keys.N), Item("&Open...", "folder-open", Keys.Control | Keys.O), recent, new ToolStripSeparator(), Item("&Save", "doc", Keys.Control | Keys.S), Item("Save &as..."), new ToolStripSeparator(), Item("&Print...", null, Keys.Control | Keys.P)]);
        ToolStripMenuItem edit = new("&Edit");
        ToolStripMenuItem disabled = Item("&Redo", null, Keys.Control | Keys.Y);
        disabled.Enabled = false;
        edit.DropDownItems.AddRange([Item("&Undo", null, Keys.Control | Keys.Z), disabled, new ToolStripSeparator(), Item("Cu&t", null, Keys.Control | Keys.X), Item("&Copy", null, Keys.Control | Keys.C), Item("&Paste", null, Keys.Control | Keys.V), new ToolStripSeparator(), Item("Select &all", null, Keys.Control | Keys.A)]);
        ToolStripMenuItem view = new("&View");
        ToolStripMenuItem zoom = new("&Zoom");
        foreach (int percent in new[] { 50, 75, 100, 125, 150, 200 })
        {
            ToolStripMenuItem z = new($"{percent} %") { Checked = percent == 100, CheckOnClick = false };
            z.Click += (s, e) =>
            {
                foreach (ToolStripMenuItem other in zoom.DropDownItems.OfType<ToolStripMenuItem>())
                {
                    other.Checked = other == z;
                }

                Log($"Zoom {percent} %");
            };
            zoom.DropDownItems.Add(z);
        }

        ToolStripMenuItem toolbars = new("&Toolbars");
        foreach (ToolStrip strip in new[] { _standard, _formatting, _tools })
        {
            ToolStripMenuItem toggle = new(strip.Name!) { Checked = true, CheckOnClick = true };
            toggle.CheckedChanged += (s, e) => strip.Visible = toggle.Checked;
            toolbars.DropDownItems.Add(toggle);
        }

        _wordWrap.CheckedChanged += (s, e) => Log("Word wrap: " + _wordWrap.Checked);
        view.DropDownItems.AddRange([zoom, toolbars, _wordWrap, new ToolStripSeparator(), new ToolStripMenuItem("Status bar", null, (s, e) => _status.Visible = !_status.Visible) { Checked = true, CheckOnClick = true }]);

        // A deep cascade of menus.
        ToolStripMenuItem deep = new("&Deep menu");
        ToolStripMenuItem level = deep;
        for (int i = 1; i <= 5; i++)
        {
            ToolStripMenuItem next = new($"Level {i + 1}", Icons.Small.Images[Icons.All[i].Key]);
            level.DropDownItems.Add(Item($"Item at level {i}"));
            level.DropDownItems.Add(next);
            level = next;
        }

        level.DropDownItems.Add(Item("The bottom"));
        ToolStripMenuItem help = new("&Help") { Alignment = ToolStripItemAlignment.Right };
        help.DropDownItems.Add(Item("&About", "star"));
        _menu.Items.AddRange([file, edit, view, deep, help]);
    }

    private void CreateStandard()
    {
        ToolStripSplitButton paste = new("Paste", Icons.Small.Images["doc"]) { Name = "PasteSplit", ToolTipText = "Paste (the arrow opens the options)" };
        paste.ButtonClick += (s, e) => Log("Paste");
        paste.DropDownItems.AddRange([Item("Paste as text"), Item("Paste as HTML"), Item("Paste special...")]);
        ToolStripDropDownButton color = new("Color", Icons.Small.Images["image"]) { Name = "ColorDrop" };
        foreach (KnownColor known in new[] { KnownColor.Black, KnownColor.Firebrick, KnownColor.SeaGreen, KnownColor.RoyalBlue, KnownColor.DarkOrange })
        {
            Bitmap swatch = new(16, 16);
            using (Graphics g = Graphics.FromImage(swatch))
            {
                g.Clear(Color.FromKnownColor(known));
            }

            color.DropDownItems.Add(new ToolStripMenuItem(known.ToString(), swatch, (s, e) => Log("Color: " + known)));
        }

        foreach (int size in new[] { 8, 9, 10, 11, 12, 14, 16, 18, 24, 36, 48, 72 })
        {
            _fontSize.Items.Add(size);
        }

        _fontSize.Text = "11";
        _fontSize.SelectedIndexChanged += (s, e) => Log("Font size " + _fontSize.Text);
        _search.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                Log("Search: " + _search.Text);
                e.SuppressKeyPress = true;
            }
        };

        // ToolStripControlHost: any control in a tool strip (a DateTimePicker and a TrackBar).
        ToolStripControlHost date = new(new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 110, Value = Context.Now }) { Name = "DateHost" };
        TrackBar zoom = new() { Minimum = 10, Maximum = 200, Value = 100, TickStyle = TickStyle.None, AutoSize = false, Height = 22, Width = 90 };
        zoom.ValueChanged += (s, e) => _statusText.Text = $"Zoom {zoom.Value} %";
        ToolStripControlHost zoomHost = new(zoom) { Name = "ZoomHost" };

        _standard.Items.AddRange(
        [
            new ToolStripButton("New", Icons.Small.Images["file"], (s, e) => Log("New")) { DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = "New" },
            new ToolStripButton("Open", Icons.Small.Images["folder-open"], (s, e) => Log("Open")) { DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = "Open" },
            new ToolStripButton("Save", Icons.Small.Images["doc"], (s, e) => Log("Save")) { ToolTipText = "Save" },
            new ToolStripSeparator(),
            paste, color,
            new ToolStripSeparator(),
            new ToolStripLabel("Size:"), _fontSize,
            new ToolStripLabel("Find:"), _search,
            new ToolStripSeparator(),
            _progress, date, zoomHost,
            new ToolStripLabel("A link label") { IsLink = true, Name = "LinkLabelItem" },
        ]);
        ((ToolStripLabel)_standard.Items["LinkLabelItem"]!).Click += (s, e) => Log("Link clicked");
    }

    private void CreateFormatting()
    {
        ToolStripButton italic = new("I") { CheckOnClick = true, Font = new Font(Control.DefaultFont, FontStyle.Italic) };
        ToolStripButton underline = new("U") { CheckOnClick = true, Font = new Font(Control.DefaultFont, FontStyle.Underline) };
        foreach (ToolStripButton toggle in new[] { _bold, italic, underline })
        {
            toggle.CheckedChanged += (s, e) => Log($"{toggle.ToolTipText ?? toggle.Text}: {(toggle.Checked ? "on" : "off")}");
        }

        _formatting.Items.AddRange([_bold, italic, underline, new ToolStripSeparator()]);
        foreach (string align in new[] { "Left", "Center", "Right" })
        {
            ToolStripButton button = new(align) { Checked = align == "Left" };
            button.Click += (s, e) =>
            {
                foreach (ToolStripButton other in _formatting.Items.OfType<ToolStripButton>().Where(b => b.Text is "Left" or "Center" or "Right"))
                {
                    other.Checked = other == button;
                }

                Log("Align " + align);
            };
            _formatting.Items.Add(button);
        }

        // Many items: the strip overflows into the ToolStripOverflowButton when the row is too narrow.
        _formatting.Items.Add(new ToolStripSeparator());
        for (int i = 1; i <= 8; i++)
        {
            int index = i;
            _formatting.Items.Add(new ToolStripButton($"Style {i}", null, (s, e) => Log($"Style {index}")) { Overflow = i > 5 ? ToolStripItemOverflow.Always : ToolStripItemOverflow.AsNeeded });
        }
    }

    private void CreateTools()
    {
        foreach (string key in new[] { "chart", "globe", "calendar", "mail", "gear", "lock" })
        {
            _tools.Items.Add(new ToolStripButton(key, Icons.Small.Images[key], (s, e) => Log("Tool: " + key)) { DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = key });
        }
    }

    private void CreateStatus()
    {
        // A drop-down menu with a check margin and no image margin.
        ToolStripDropDownButton mode = new("Mode") { Name = "ModeDrop", DropDown = new ToolStripDropDownMenu { ShowCheckMargin = true, ShowImageMargin = false } };
        mode.DropDownItems.AddRange([Item("Insert"), Item("Overwrite")]);
        ToolStripSplitButton sync = new("Sync") { Name = "SyncSplit" };
        sync.ButtonClick += (s, e) => Log("Sync now");
        sync.DropDownItems.Add(Item("Sync settings..."));
        _status.Items.AddRange([_statusText, new ToolStripStatusLabel("Ln 1, Col 1") { BorderSides = ToolStripStatusLabelBorderSides.Left }, _statusProgress, mode, sync]);
    }

    private void CreateContent()
    {
        _context.Items.AddRange(
        [
            new ToolStripMenuItem("Copy", Icons.Small.Images["doc"], (s, e) => Log("Copy " + _log.SelectedItem)),
            new ToolStripMenuItem("Clear the log", null, (s, e) => { _log.Items.Clear(); NotifyCounts(); }),
            new ToolStripSeparator(),
            new ToolStripMenuItem("Insert", null, [Item("A line"), Item("A date"), Item("A separator")]),
            new ToolStripMenuItem("Pinned") { CheckOnClick = true },
        ]);
        _context.Opening += (s, e) => _context.Items[0].Enabled = _log.SelectedItem is not null;
        _log.ContextMenuStrip = _context;

        Panel commands = (Panel)CommandBar(
            Command("Add a tool strip item", (s, e) => AddItem(), "AddStripItem"),
            Command("Remove the last item", (s, e) => RemoveItem(), "RemoveStripItem"),
            Command("Disable / enable Save", (s, e) => ToggleSave(), "ToggleSave"),
            Command("Professional / System renderer", (s, e) => SwitchRenderer(), "SwitchRenderer"),
            Command("Show the context menu", (s, e) => _context.Show(_log, new Point(20, 20))),
            Command("Calendar drop-down...", (s, e) => ShowCalendarDropDown((Control)s!), "CalendarDropDown"));
        _container.ContentPanel.Controls.Add(_log);
        _container.ContentPanel.Controls.Add(commands);
        _container.ContentPanel.Controls.Add(new Label { Text = "Click items in the menus and the tool strips; right-click the log for its context menu; drag the strips between the panels.", Dock = DockStyle.Top, Height = 24, TextAlign = ContentAlignment.MiddleLeft });
    }

    public ToolStripItem AddItem()
    {
        _added++;
        ToolStripButton button = new($"Added {_added}", Icons.Small.Images[Icons.All[_added % Icons.All.Length].Key], (s, e) => Log($"Added item clicked")) { Name = "Added" + _added };
        _standard.Items.Add(button);
        NotifyCounts();
        return button;
    }

    public void RemoveItem()
    {
        if (_standard.Items.Count > 0 && _standard.Items[^1].Name?.StartsWith("Added", StringComparison.Ordinal) == true)
        {
            ToolStripItem item = _standard.Items[^1];
            _standard.Items.Remove(item);
            item.Dispose();
        }

        NotifyCounts();
    }

    public void ToggleSave()
    {
        ToolStripItem save = _standard.Items[2];
        save.Enabled = !save.Enabled;
        Log("Save " + (save.Enabled ? "enabled" : "disabled"));
    }

    public void SwitchRenderer()
    {
        ToolStripRenderMode mode = _standard.RenderMode == ToolStripRenderMode.System ? ToolStripRenderMode.ManagerRenderMode : ToolStripRenderMode.System;
        foreach (ToolStrip strip in new ToolStrip[] { _menu, _standard, _formatting, _tools, _status })
        {
            strip.RenderMode = mode;
        }

        Log("Render mode " + mode);
    }

    /// <summary>A ToolStripDropDown hosting a MonthCalendar (a custom popup).</summary>
    public ToolStripDropDown ShowCalendarDropDown(Control anchor)
    {
        MonthCalendar calendar = new() { MaxSelectionCount = 1 };
        calendar.SetDate(Context.Now);
        ToolStripDropDown dropDown = new() { Padding = Padding.Empty, AutoClose = true };
        dropDown.Items.Add(new ToolStripControlHost(calendar) { Padding = Padding.Empty, Margin = Padding.Empty });
        calendar.DateSelected += (s, e) =>
        {
            Log("Picked " + e.Start.ToShortDateString());
            dropDown.Close();
        };
        dropDown.Closed += (s, e) => BeginInvoke(dropDown.Dispose);
        dropDown.Show(anchor, new Point(0, anchor.Height));
        return dropDown;
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("menu items click", () =>
        {
            int count = _log.Items.Count;
            ToolStripMenuItem file = (ToolStripMenuItem)_menu.Items[0];
            file.DropDownItems[0].PerformClick();
            Smoke.Equal(count + 1, _log.Items.Count, "logged");
            file.ShowDropDown();
            Application.DoEvents();
            Smoke.Check(file.DropDown.Visible, "the drop-down is open");
            file.HideDropDown();
            _wordWrap.PerformClick();
            Smoke.Check(!_wordWrap.Checked, "check on click");
        });
        smoke.Step("tool strip items of every type", () =>
        {
            Smoke.Check(_standard.Items.OfType<ToolStripSplitButton>().Any() && _standard.Items.OfType<ToolStripDropDownButton>().Any()
                && _standard.Items.OfType<ToolStripComboBox>().Any() && _standard.Items.OfType<ToolStripTextBox>().Any()
                && _standard.Items.OfType<ToolStripProgressBar>().Any() && _standard.Items.OfType<ToolStripControlHost>().Count() >= 5
                && _standard.Items.OfType<ToolStripLabel>().Any() && _standard.Items.OfType<ToolStripSeparator>().Any(), "every item type");
            _bold.PerformClick();
            Smoke.Check(_bold.Checked, "bold toggled");
            _fontSize.SelectedIndex = 3;
            Smoke.Equal("11", _fontSize.Text, "font size");
            ((ToolStripSplitButton)_standard.Items["PasteSplit"]!).PerformButtonClick();
            Smoke.Equal("Paste", (string)_log.Items[^1], "split button");
        });
        smoke.Step("add, remove, disable items", () =>
        {
            int count = _standard.Items.Count;
            AddItem();
            AddItem();
            Smoke.Equal(count + 2, _standard.Items.Count, "added");
            RemoveItem();
            RemoveItem();
            Smoke.Equal(count, _standard.Items.Count, "removed");
            ToggleSave();
            Smoke.Check(!_standard.Items[2].Enabled, "disabled");
            ToggleSave();
        });
        smoke.Step("overflow and renderers", () =>
        {
            Smoke.Check(_formatting.OverflowButton.HasDropDownItems || _formatting.Items.Cast<ToolStripItem>().Any(i => i.Placement == ToolStripItemPlacement.Overflow), "items in the overflow");
            SwitchRenderer();
            Application.DoEvents();
            SwitchRenderer();
        });
        smoke.Step("context menu and custom drop-down", () =>
        {
            _context.Show(_log, new Point(10, 10));
            Application.DoEvents();
            Smoke.Check(_context.Visible, "context menu shown");
            _context.Close();
            Application.DoEvents();
            ToolStripDropDown dropDown = ShowCalendarDropDown(_log);
            Smoke.Check(dropDown.Visible, "drop-down shown");
            Application.DoEvents();
            Smoke.Check(dropDown.Visible, "drop-down still shown");
            dropDown.Close();
            Application.DoEvents();
        });
        smoke.Step("status strip and container panels", () =>
        {
            _statusProgress.Value = 90;
            Smoke.Equal(90, _statusProgress.Value, "status progress");
            ToolStripPanel top = _container.TopToolStripPanel;
            ToolStripPanelRow[] rows = top.Rows;
            Smoke.Check(rows.Length >= 2, $"two rows at the top ({rows.Length})");
            Smoke.Check(_container.LeftToolStripPanel.Controls.Contains(_tools), "vertical strip on the left");
            ToolStripContentPanel content = _container.ContentPanel;
            Smoke.Check(content.Controls.Contains(_log), "the content panel");
            Smoke.Check(_formatting.OverflowButton.DropDown is ToolStripOverflow, "the overflow drop-down");
            Smoke.Check(((ToolStripDropDownButton)_status.Items["ModeDrop"]!).DropDown is ToolStripDropDownMenu { ShowCheckMargin: true }, "the drop-down menu");
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _context.Dispose();
        }

        base.Dispose(disposing);
    }
}
