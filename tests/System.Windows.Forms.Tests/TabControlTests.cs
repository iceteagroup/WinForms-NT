// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

public class TabControlTests : HeadlessTest
{
    private static Form CreateForm(int width = 460, int height = 320)
        => new()
        {
            FormBorderStyle = FormBorderStyle.None,
            ClientSize = new Size(width, height),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(100, 100),
        };

    private static TabControl CreateTabs(int count, string prefix = "tabPage")
    {
        TabControl tabs = new();
        for (int i = 0; i < count; i++)
        {
            tabs.TabPages.Add(new TabPage($"{prefix}{i + 1}") { Name = $"page{i + 1}" });
        }

        return tabs;
    }

    private sealed class EventLog
    {
        public List<string> Entries { get; } = [];
        public bool CancelDeselecting { get; set; }
        public bool CancelSelecting { get; set; }

        public EventLog(TabControl tabs)
        {
            tabs.Deselecting += (s, e) =>
            {
                Entries.Add($"Deselecting {e.TabPageIndex}");
                e.Cancel = CancelDeselecting;
            };
            tabs.Deselected += (s, e) => Entries.Add($"Deselected {e.TabPageIndex}");
            tabs.Selecting += (s, e) =>
            {
                Entries.Add($"Selecting {e.TabPageIndex}");
                e.Cancel = CancelSelecting;
            };
            tabs.Selected += (s, e) => Entries.Add($"Selected {e.TabPageIndex}");
            tabs.SelectedIndexChanged += (s, e) => Entries.Add($"SelectedIndexChanged {tabs.SelectedIndex}");
        }

        public string Text => string.Join(", ", Entries);
    }

    private static Point Center(TabControl tabs, int index)
    {
        Rectangle r = tabs.GetTabRect(index);
        Point p = tabs.PointToScreen(new Point(r.X + r.Width / 2, r.Y + r.Height / 2));
        Form form = (Form)tabs.TopLevelControl!;
        return form.PointToClient(p);
    }

    [Fact]
    public void Defaults_DisplayRectangle_AndTabRects_MatchWindows()
    {
        using Form form = CreateForm();
        TabControl tabs = CreateTabs(3);
        tabs.Location = new Point(10, 10);
        form.Controls.Add(tabs);
        form.Show();

        Assert.Equal(new Size(200, 100), tabs.Size);
        Assert.Equal(0, tabs.SelectedIndex);
        Assert.Equal(1, tabs.RowCount);

        // Segoe UI 9pt (15 px): 20 px tabs, the pages at (4, 24, 192, 72) as in .NET designer files.
        Assert.Equal(new Rectangle(4, 24, 192, 72), tabs.DisplayRectangle);
        Assert.Equal(new Rectangle(4, 24, 192, 72), tabs.TabPages[0].Bounds);
        Assert.True(tabs.TabPages[0].Visible);
        Assert.False(tabs.TabPages[1].Visible);

        Rectangle first = tabs.GetTabRect(0);
        Rectangle second = tabs.GetTabRect(1);
        Assert.Equal(new Point(2, 2), first.Location);
        Assert.Equal(20, first.Height);
        Assert.Equal(first.Right, second.Left);
        Assert.Equal(first.Size, tabs.ItemSize);

        // Wider padding, wider tabs.
        int width = first.Width;
        tabs.Padding = new Point(12, 3);
        Assert.Equal(width + 12, tabs.GetTabRect(0).Width);
    }

    [Fact]
    public void Mouse_SelectsTabs_WithEventsInOrder_AndCancel()
    {
        using Form form = CreateForm();
        TabControl tabs = CreateTabs(4);
        tabs.Bounds = new Rectangle(10, 10, 400, 200);
        form.Controls.Add(tabs);
        form.Show();
        DoEvents();
        EventLog log = new(tabs);
        HeadlessWindow window = WindowOf(form);

        Point p = Center(tabs, 2);
        window.Click(p.X, p.Y);
        Assert.Equal(2, tabs.SelectedIndex);
        Assert.Equal("Deselecting 0, Deselected 0, Selecting 2, Selected 2, SelectedIndexChanged 2", log.Text);
        Assert.True(tabs.TabPages[2].Visible);
        Assert.False(tabs.TabPages[0].Visible);
        Assert.True(tabs.Focused);

        // Deselecting cancelled: nothing changes.
        log.Entries.Clear();
        log.CancelDeselecting = true;
        p = Center(tabs, 1);
        window.Click(p.X, p.Y);
        Assert.Equal(2, tabs.SelectedIndex);
        Assert.Equal("Deselecting 2", log.Text);

        // Selecting cancelled: the previous tab is selected again.
        log.Entries.Clear();
        log.CancelDeselecting = false;
        log.CancelSelecting = true;
        window.Click(p.X, p.Y);
        Assert.Equal(2, tabs.SelectedIndex);
        Assert.Equal("Deselecting 2, Deselected 2, Selecting 1", log.Text);
        Assert.True(tabs.TabPages[2].Visible);
        Assert.False(tabs.TabPages[1].Visible);

        // Setting SelectedIndex from code raises the same events.
        log.Entries.Clear();
        log.CancelSelecting = false;
        tabs.SelectedIndex = 3;
        Assert.Equal("Deselecting 2, Deselected 2, Selecting 3, Selected 3, SelectedIndexChanged 3", log.Text);
        Assert.Same(tabs.TabPages[3], tabs.SelectedTab);
    }

    [Fact]
    public void Mouse_HotTracking_AndToolTips()
    {
        using Form form = CreateForm();
        TabControl tabs = CreateTabs(3);
        tabs.ShowToolTips = true;
        tabs.TabPages[1].ToolTipText = "Second page";
        tabs.Bounds = new Rectangle(10, 10, 400, 200);
        form.Controls.Add(tabs);
        form.Show();
        DoEvents();
        HeadlessWindow window = WindowOf(form);

        Point p = Center(tabs, 1);
        window.MouseMove(p.X, p.Y);
        Assert.Equal(1, tabs.NTHotItem);

        Thread.Sleep(SystemInformation.MouseHoverTime + 50);
        DoEvents();
        Assert.Equal(1, tabs.NTToolTipItem);

        window.MouseMove(p.X, 150);
        Assert.Equal(-1, tabs.NTHotItem);
        Assert.Equal(-1, tabs.NTToolTipItem);
    }

    [Fact]
    public void Keyboard_ArrowsOnTheStrip_HomeEnd()
    {
        using Form form = CreateForm();
        TabControl tabs = CreateTabs(4);
        tabs.Bounds = new Rectangle(10, 10, 400, 200);
        form.Controls.Add(tabs);
        form.Show();
        tabs.Focus();
        DoEvents();
        EventLog log = new(tabs);
        HeadlessWindow window = WindowOf(form);

        window.KeyPress(Keys.Right);
        Assert.Equal(1, tabs.SelectedIndex);
        window.KeyPress(Keys.Right);
        window.KeyPress(Keys.Right);
        window.KeyPress(Keys.Right);
        Assert.Equal(3, tabs.SelectedIndex);
        window.KeyPress(Keys.Left);
        Assert.Equal(2, tabs.SelectedIndex);
        window.KeyPress(Keys.Home);
        Assert.Equal(0, tabs.SelectedIndex);
        window.KeyPress(Keys.End);
        Assert.Equal(3, tabs.SelectedIndex);
        Assert.True(tabs.Focused);
        Assert.Equal(6, log.Entries.Count(e => e.StartsWith("SelectedIndexChanged", StringComparison.Ordinal)));
    }

    [Fact]
    public void Keyboard_CtrlTab_CtrlPage_FromInsideAPage()
    {
        using Form form = CreateForm();
        TabControl tabs = CreateTabs(3);
        tabs.Bounds = new Rectangle(10, 10, 400, 200);
        TextBox[] boxes = new TextBox[3];
        for (int i = 0; i < 3; i++)
        {
            boxes[i] = new TextBox { Location = new Point(10, 10) };
            tabs.TabPages[i].Controls.Add(boxes[i]);
        }

        form.Controls.Add(tabs);
        form.Show();
        boxes[0].Focus();
        DoEvents();
        HeadlessWindow window = WindowOf(form);

        window.KeyPress(Keys.Tab | Keys.Control);
        Assert.Equal(1, tabs.SelectedIndex);
        Assert.True(boxes[1].Focused);

        window.KeyPress(Keys.Tab | Keys.Control | Keys.Shift);
        Assert.Equal(0, tabs.SelectedIndex);
        Assert.True(boxes[0].Focused);

        // Wraps around.
        window.KeyPress(Keys.Tab | Keys.Control | Keys.Shift);
        Assert.Equal(2, tabs.SelectedIndex);
        Assert.True(boxes[2].Focused);

        window.KeyPress(Keys.PageDown | Keys.Control);
        Assert.Equal(0, tabs.SelectedIndex);
        window.KeyPress(Keys.PageUp | Keys.Control);
        Assert.Equal(2, tabs.SelectedIndex);
    }

    [Fact]
    public void Overflow_ShowsTheScrollArrows_AndScrolls()
    {
        using Form form = CreateForm();
        TabControl tabs = CreateTabs(12, "Document ");
        tabs.Bounds = new Rectangle(10, 10, 300, 150);
        form.Controls.Add(tabs);
        form.Show();
        DoEvents();
        HeadlessWindow window = WindowOf(form);

        Assert.Equal(1, tabs.RowCount);
        Assert.True(tabs.NTScrollVisible);
        Rectangle arrows = tabs.NTScrollBounds;
        Assert.Equal(new Size(34, 17), arrows.Size);
        Assert.Equal(tabs.ClientSize.Width, arrows.Right);
        Assert.Equal(0, tabs.NTFirstVisibleItem);

        // The right arrow scrolls one tab.
        Point right = form.PointToClient(tabs.PointToScreen(new Point(arrows.Right - 5, arrows.Y + 8)));
        Point left = form.PointToClient(tabs.PointToScreen(new Point(arrows.X + 5, arrows.Y + 8)));
        int x1 = tabs.GetTabRect(1).X;
        window.Click(right.X, right.Y);
        Assert.Equal(1, tabs.NTFirstVisibleItem);
        Assert.Equal(2, tabs.GetTabRect(1).X);
        Assert.True(tabs.GetTabRect(0).Right <= 2);
        Assert.Equal(0, tabs.SelectedIndex);
        window.Click(left.X, left.Y);
        Assert.Equal(0, tabs.NTFirstVisibleItem);
        Assert.Equal(x1, tabs.GetTabRect(1).X);

        // Selecting the last tab by keyboard scrolls it into view.
        tabs.Focus();
        window.KeyPress(Keys.End);
        Assert.Equal(11, tabs.SelectedIndex);
        Assert.True(tabs.GetTabRect(11).Right <= arrows.X + 2, tabs.GetTabRect(11).ToString());
        Assert.True(tabs.NTFirstVisibleItem > 0);

        // A click on a hidden tab area under the arrows does not select a tab.
        Point under = form.PointToClient(tabs.PointToScreen(new Point(arrows.X + 2, arrows.Y + 2)));
        window.Click(under.X, under.Y);
        Assert.Equal(11, tabs.SelectedIndex);

        // Wide enough: no arrows.
        tabs.Width = 1200;
        Assert.False(tabs.NTScrollVisible);
        Assert.Equal(0, tabs.NTFirstVisibleItem);
    }

    [Fact]
    public void Multiline_WrapsRows_AndMovesTheSelectedRowNextToThePane()
    {
        using Form form = CreateForm();
        TabControl tabs = CreateTabs(9, "Page ");
        tabs.Multiline = true;
        tabs.Bounds = new Rectangle(10, 10, 300, 200);
        form.Controls.Add(tabs);
        form.Show();
        DoEvents();

        Assert.True(tabs.RowCount >= 2);
        int height = tabs.GetTabRect(0).Height;
        Assert.Equal(2 + tabs.RowCount * height + 2, tabs.DisplayRectangle.Top);

        // The first row is next to the pane (bottom row) while tab 0 is selected.
        int bottomRowY = 2 + (tabs.RowCount - 1) * height;
        Assert.Equal(bottomRowY, tabs.GetTabRect(0).Y);
        Assert.Equal(2, tabs.GetTabRect(8).Y);

        // Selecting a tab of the last row moves that row next to the pane.
        tabs.SelectedIndex = 8;
        Assert.Equal(bottomRowY, tabs.GetTabRect(8).Y);
        Assert.NotEqual(bottomRowY, tabs.GetTabRect(0).Y);

        // Buttons do not rotate.
        tabs.Appearance = TabAppearance.Buttons;
        Assert.Equal(0, tabs.GetTabRect(0).Y);

        // FillToRight stretches the rows to the width.
        tabs.Appearance = TabAppearance.Normal;
        tabs.SizeMode = TabSizeMode.FillToRight;
        for (int i = 0; i < tabs.TabCount; i++)
        {
            Rectangle r = tabs.GetTabRect(i);
            bool lastOfRow = i == tabs.TabCount - 1 || tabs.GetTabRect(i + 1).Y != r.Y;
            if (lastOfRow)
            {
                Assert.Equal(tabs.ClientSize.Width - 2, r.Right);
            }
        }
    }

    [Fact]
    public void Alignment_LeftRightBottom_DisplayRectangles()
    {
        using Form form = CreateForm();
        TabControl tabs = CreateTabs(3);
        tabs.Bounds = new Rectangle(10, 10, 300, 200);
        form.Controls.Add(tabs);
        form.Show();

        tabs.Alignment = TabAlignment.Bottom;
        Assert.Equal(new Rectangle(4, 4, 292, 172), tabs.DisplayRectangle);
        Assert.Equal(200 - 2 - 20, tabs.GetTabRect(0).Y);

        tabs.Alignment = TabAlignment.Left;
        Assert.True(tabs.Multiline);
        Assert.Equal(new Rectangle(24, 4, 272, 192), tabs.DisplayRectangle);
        Rectangle r = tabs.GetTabRect(0);
        Assert.Equal(new Point(2, 2), r.Location);
        Assert.Equal(20, r.Width);
        Assert.True(r.Height > 40);
        Assert.Equal(tabs.DisplayRectangle, tabs.TabPages[0].Bounds);

        tabs.Alignment = TabAlignment.Right;
        Assert.Equal(new Rectangle(4, 4, 272, 192), tabs.DisplayRectangle);
        Assert.Equal(300 - 2 - 20, tabs.GetTabRect(0).X);
    }

    [Fact]
    public void RightToLeftLayout_MirrorsTheTabs()
    {
        using Form form = CreateForm();
        TabControl tabs = CreateTabs(3);
        tabs.Bounds = new Rectangle(10, 10, 300, 200);
        form.Controls.Add(tabs);
        form.Show();

        tabs.RightToLeft = RightToLeft.Yes;
        tabs.RightToLeftLayout = true;
        Assert.True(tabs.IsMirrored);

        // TCM_GETITEMRECT is in the (mirrored) client coordinates: the first tab is at the logical left, which the
        // window mirroring (WS_EX_LAYOUTRTL) puts on the right.
        Rectangle first = tabs.GetTabRect(0);
        Assert.Equal(2, first.Left);
        Assert.Equal(first.Right, tabs.GetTabRect(1).Left);
        Rectangle screen = tabs.RectangleToScreen(first);
        Assert.Equal(tabs.RectangleToScreen(tabs.ClientRectangle).Right - 2, screen.Right);

        // The arrows follow the mirroring.
        tabs.Focus();
        WindowOf(form).KeyPress(Keys.Left);
        Assert.Equal(1, tabs.SelectedIndex);
        Snapshot(form, "tabcontrol-rtl");
    }

    [Fact]
    public void Accessibility_SimplifiedObjects()
    {
        using Form form = CreateForm();
        TabControl tabs = CreateTabs(2);
        form.Controls.Add(tabs);
        DateTimePicker picker = new() { Location = new Point(10, 150) };
        form.Controls.Add(picker);
        form.Show();

        Assert.Equal(AccessibleRole.PageTabList, tabs.AccessibilityObject.Role);
        Assert.Equal(AccessibleRole.ComboBox, picker.AccessibilityObject.Role);
        Assert.Equal(picker.Text, picker.AccessibilityObject.Value);
        picker.AccessibilityObject.DoDefaultAction();
        Assert.True(picker.NTDroppedDown);
        picker.AccessibilityObject.DoDefaultAction();
        Assert.False(picker.NTDroppedDown);
    }

    [Fact]
    public void Pages_AddRemoveInsert_KeepTheSelection()
    {
        using Form form = CreateForm();
        TabControl tabs = CreateTabs(3);
        tabs.Bounds = new Rectangle(10, 10, 300, 200);
        form.Controls.Add(tabs);
        form.Show();

        tabs.SelectedIndex = 1;
        tabs.TabPages.Insert(0, new TabPage("new"));
        Assert.Equal(2, tabs.SelectedIndex);
        Assert.Equal("tabPage2", tabs.SelectedTab!.Text);

        // Removing the selected page selects the first one.
        tabs.TabPages.Remove(tabs.SelectedTab);
        Assert.Equal(0, tabs.SelectedIndex);
        Assert.True(tabs.TabPages[0].Visible);

        tabs.TabPages.Clear();
        Assert.Equal(-1, tabs.SelectedIndex);
        Assert.Null(tabs.SelectedTab);

        tabs.TabPages.Add("again");
        Assert.Equal(0, tabs.SelectedIndex);

        // Changing a tab text changes its width.
        int width = tabs.GetTabRect(0).Width;
        tabs.TabPages[0].Text = "a much longer text";
        Assert.True(tabs.GetTabRect(0).Width > width + 40);

        // Handle recreation keeps the pages and the selection.
        tabs.TabPages.Add("two");
        tabs.SelectedIndex = 1;
        tabs.HotTrack = true;
        Assert.Equal(2, tabs.TabCount);
        Assert.Equal(1, tabs.SelectedIndex);
    }

    [Fact]
    public void OwnerDraw_RaisesDrawItem_ForEachTab()
    {
        using Form form = CreateForm();
        TabControl tabs = CreateTabs(3);
        tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
        List<(int Index, DrawItemState State, Rectangle Bounds)> drawn = [];
        tabs.DrawItem += (s, e) => drawn.Add((e.Index, e.State, e.Bounds));
        tabs.Bounds = new Rectangle(10, 10, 300, 200);
        form.Controls.Add(tabs);
        form.Show();
        DoEvents();

        Assert.Equal([0, 1, 2], drawn.Select(d => d.Index).Distinct().Order());
        Assert.Contains(drawn, d => d.Index == 0 && (d.State & DrawItemState.Selected) != 0);
        Assert.Contains(drawn, d => d.Index == 1 && (d.State & DrawItemState.Selected) == 0);
        Rectangle tab = tabs.GetTabRect(1);
        Assert.True(tab.Contains(drawn.First(d => d.Index == 1).Bounds));
    }

    [Fact]
    public void Visual_Alignments()
    {
        using Form form = CreateForm(640, 420);
        TabAlignment[] alignments = [TabAlignment.Top, TabAlignment.Bottom, TabAlignment.Left, TabAlignment.Right];
        for (int i = 0; i < alignments.Length; i++)
        {
            TabControl tabs = CreateTabs(3);
            tabs.Alignment = alignments[i];
            tabs.Bounds = new Rectangle(10 + (i % 2) * 310, 10 + (i / 2) * 200, 300, 190);
            tabs.TabPages[0].Controls.Add(new Button { Text = alignments[i].ToString(), Location = new Point(10, 10) });
            form.Controls.Add(tabs);
        }

        form.Show();
        Snapshot(form, "tabcontrol-alignments");
    }

    internal static ImageList CreateImages()
    {
        ImageList images = new() { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
        Color[] colors = [Color.SteelBlue, Color.SeaGreen, Color.IndianRed, Color.Goldenrod, Color.MediumPurple, Color.DarkCyan];
        foreach (Color color in colors)
        {
            Bitmap bitmap = new(16, 16);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                using SolidBrush brush = new(color);
                g.FillEllipse(brush, 2, 2, 12, 12);
            }

            images.Images.Add(bitmap);
        }

        return images;
    }

    [Fact]
    public void Visual_Modes()
    {
        using Form form = CreateForm(640, 520);
        ImageList images = CreateImages();

        TabControl multiline = CreateTabs(9, "Page ");
        multiline.Multiline = true;
        multiline.Bounds = new Rectangle(10, 10, 300, 160);
        multiline.SelectedIndex = 1;
        form.Controls.Add(multiline);

        TabControl fill = CreateTabs(9, "Page ");
        fill.Multiline = true;
        fill.SizeMode = TabSizeMode.FillToRight;
        fill.Bounds = new Rectangle(320, 10, 300, 160);
        form.Controls.Add(fill);

        TabControl buttons = CreateTabs(4);
        buttons.Appearance = TabAppearance.Buttons;
        buttons.Bounds = new Rectangle(10, 180, 300, 110);
        form.Controls.Add(buttons);

        TabControl flat = CreateTabs(4);
        flat.Appearance = TabAppearance.FlatButtons;
        flat.Bounds = new Rectangle(320, 180, 300, 110);
        form.Controls.Add(flat);

        TabControl overflow = CreateTabs(12, "Document ");
        overflow.ImageList = images;
        for (int i = 0; i < overflow.TabCount; i++)
        {
            overflow.TabPages[i].ImageIndex = i % 6;
        }

        overflow.Bounds = new Rectangle(10, 300, 300, 100);
        form.Controls.Add(overflow);

        TabControl fixedSize = CreateTabs(3);
        fixedSize.SizeMode = TabSizeMode.Fixed;
        fixedSize.ItemSize = new Size(80, 30);
        fixedSize.Bounds = new Rectangle(320, 300, 300, 100);
        form.Controls.Add(fixedSize);

        TabControl ownerDraw = CreateTabs(3);
        ownerDraw.DrawMode = TabDrawMode.OwnerDrawFixed;
        ownerDraw.DrawItem += (s, e) =>
        {
            Color back = e.Index switch { 0 => Color.LightSkyBlue, 1 => Color.LightGreen, _ => Color.LightPink };
            using SolidBrush brush = new(back);
            e.Graphics.FillRectangle(brush, e.Bounds);
            TextRenderer.DrawText(e.Graphics, ownerDraw.TabPages[e.Index].Text, e.Font, e.Bounds, Color.Black);
        };
        ownerDraw.Bounds = new Rectangle(10, 410, 300, 100);
        form.Controls.Add(ownerDraw);

        TabControl disabled = CreateTabs(3);
        disabled.Enabled = false;
        disabled.Bounds = new Rectangle(320, 410, 300, 100);
        form.Controls.Add(disabled);

        form.Show();
        foreach (string theme in new[] { "windows11-light", "windows11-dark", "classic", "macos-light" })
        {
            Application.SetTheme(theme);
            DoEvents();
            Snapshot(form, $"tabcontrol-modes-{theme}");
        }

        Application.ResetTheme();
    }

    /// <summary>A point of a control in the coordinates of its top-level window.</summary>
    private static Point ToWindow(Control control, Point client)
    {
        Control top = control.TopLevelControl ?? control;
        Point screen = control.PointToScreen(client);
        return new Point(screen.X - top.Bounds.X, screen.Y - top.Bounds.Y);
    }

    private static void ClickAt(Control control, Point client)
    {
        Point p = ToWindow(control, client);
        WindowOf(control.TopLevelControl ?? control).Click(p.X, p.Y);
    }

    private static void ClickTab(TabControl tabs, int index)
    {
        Rectangle r = tabs.GetTabRect(index);
        ClickAt(tabs, new Point(r.X + r.Width / 2, r.Y + r.Height / 2));
    }

    /// <summary>The form with its open popups drawn at their place.</summary>
    private static Bitmap Composite(Form form, string name, params Control[] popups)
    {
        Bitmap shot = new(Snapshot(form, name + "-form"));
        using (Graphics g = Graphics.FromImage(shot))
        {
            foreach (Control popup in popups)
            {
                if (popup.NTIsPopupOpen)
                {
                    Bitmap surface = Snapshot(popup, name + "-popup");
                    g.DrawImage(surface, popup.Bounds.X - form.Bounds.X, popup.Bounds.Y - form.Bounds.Y);
                }
            }
        }

        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        shot.Save(Path.Combine(directory, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        return shot;
    }

    [Fact]
    public void Scenario_TwelveTabs_KeyboardMouse_AndDateTimePickerDropDown()
    {
        System.Globalization.CultureInfo saved = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("en-US");
        try
        {
            using Form form = new()
            {
                Text = "Project settings",
                ClientSize = new Size(640, 470),
                StartPosition = FormStartPosition.Manual,
                Location = new Point(60, 40),
            };

            string[] names = ["General", "Display", "Network", "Security", "Accounts", "Schedule", "Reports", "Storage", "Updates", "Logging", "Plugins", "About"];
            TabControl tabs = new() { Location = new Point(10, 10), Size = new Size(620, 400), ImageList = CreateImages() };
            DateTimePicker? start = null;
            DateTimePicker? end = null;
            for (int i = 0; i < names.Length; i++)
            {
                TabPage page = new(names[i]) { ImageIndex = i % 6, UseVisualStyleBackColor = true, Padding = new Padding(3) };
                page.Controls.Add(new Label { Text = $"{names[i]} options", Location = new Point(12, 12), AutoSize = true, Font = new Font(form.Font, FontStyle.Bold) });
                page.Controls.Add(new Label { Text = "Name:", Location = new Point(12, 46), AutoSize = true });
                page.Controls.Add(new TextBox { Text = names[i].ToLowerInvariant(), Location = new Point(110, 42), Width = 200 });
                page.Controls.Add(new CheckBox { Text = $"Enable {names[i].ToLowerInvariant()}", Location = new Point(110, 72), AutoSize = true, Checked = i % 2 == 0 });
                if (names[i] == "Schedule")
                {
                    page.Controls.Add(new Label { Text = "Starts:", Location = new Point(12, 110), AutoSize = true });
                    start = new DateTimePicker { Location = new Point(110, 106), Width = 220, Value = new DateTime(2026, 11, 20, 9, 0, 0) };
                    page.Controls.Add(start);
                    page.Controls.Add(new Label { Text = "Ends:", Location = new Point(12, 142), AutoSize = true });
                    end = new DateTimePicker
                    {
                        Location = new Point(110, 138),
                        Width = 220,
                        Format = DateTimePickerFormat.Custom,
                        CustomFormat = "MMM d, yyyy  HH:mm",
                        ShowCheckBox = true,
                        Value = new DateTime(2026, 12, 4, 18, 30, 0),
                    };
                    page.Controls.Add(end);
                    MonthCalendar overview = new() { Location = new Point(350, 12), TodayDate = new DateTime(2026, 11, 15) };
                    overview.SetDate(new DateTime(2026, 11, 20));
                    page.Controls.Add(overview);
                }

                tabs.TabPages.Add(page);
            }

            Button ok = new() { Text = "OK", Location = new Point(470, 425), DialogResult = DialogResult.OK };
            Button cancel = new() { Text = "Cancel", Location = new Point(555, 425), DialogResult = DialogResult.Cancel };
            form.Controls.AddRange([tabs, ok, cancel]);
            form.Show();
            DoEvents();
            HeadlessWindow window = WindowOf(form);
            List<string> selections = [];
            tabs.Selected += (s, e) => selections.Add(e.TabPage!.Text);

            // The tabs overflow: the up-down control is shown.
            Assert.True(tabs.NTScrollVisible);
            Assert.Equal(1, tabs.RowCount);
            Snapshot(form, "tabcontrol-complex-initial");

            // Mouse: Network.
            ClickTab(tabs, 2);
            Assert.Equal("Network", tabs.SelectedTab!.Text);
            Assert.True(tabs.Focused);

            // Keyboard: Ctrl+Tab three times to Schedule, then the arrows to the last tab (scrolled into view).
            window.KeyPress(Keys.Tab | Keys.Control);
            window.KeyPress(Keys.Tab | Keys.Control);
            window.KeyPress(Keys.Tab | Keys.Control);
            Assert.Equal("Schedule", tabs.SelectedTab!.Text);
            for (int i = 0; i < 6; i++)
            {
                window.KeyPress(Keys.Right);
            }

            Assert.Equal("About", tabs.SelectedTab!.Text);
            Assert.True(tabs.NTFirstVisibleItem > 0);
            Assert.True(tabs.GetTabRect(11).Right <= tabs.NTScrollBounds.Left + 2);
            Snapshot(form, "tabcontrol-complex-scrolled");

            // The left arrow of the up-down control until Schedule shows, then a click on it.
            Rectangle arrows = tabs.NTScrollBounds;
            while (tabs.GetTabRect(5).Left < 2)
            {
                ClickAt(tabs, new Point(arrows.X + 6, arrows.Y + arrows.Height / 2));
            }

            ClickTab(tabs, 5);
            Assert.Equal("Schedule", tabs.SelectedTab!.Text);
            Assert.True(start!.Visible);

            // Ctrl+Shift+Tab and Ctrl+PageDown from a control of the page.
            start.Focus();
            window.KeyPress(Keys.Tab | Keys.Control | Keys.Shift);
            Assert.Equal("Accounts", tabs.SelectedTab!.Text);
            window.KeyPress(Keys.PageDown | Keys.Control);
            Assert.Equal("Schedule", tabs.SelectedTab!.Text);
            Assert.Contains("Accounts", selections);

            // The DateTimePicker dropdown: two months forward, then the 8th of January.
            List<string> pickerEvents = [];
            start.DropDown += (s, e) => pickerEvents.Add("DropDown");
            start.CloseUp += (s, e) => pickerEvents.Add("CloseUp");
            ClickAt(start, new Point(start.NTButtonRectangle.X + 8, start.Height / 2));
            Assert.True(start.NTDroppedDown);
            MonthCalendar calendar = start.NTMonthCalendar!;
            calendar.TodayDate = new DateTime(2026, 11, 15);
            HeadlessWindow popup = WindowOf(calendar);
            Rectangle next = calendar.NTButtonBounds(1);
            popup.Click(next.X + next.Width / 2, next.Y + next.Height / 2);
            popup.Click(next.X + next.Width / 2, next.Y + next.Height / 2);
            Assert.Equal(new DateTime(2027, 1, 1), calendar.GetDisplayRange(visible: true).Start);
            Point day = Point.Empty;
            for (int cell = 0; cell < 42 && day.IsEmpty; cell++)
            {
                Rectangle r = calendar.NTCellBounds(0, cell);
                MonthCalendar.HitTestInfo hit = calendar.HitTest(r.X + r.Width / 2, r.Y + r.Height / 2);
                if (hit.HitArea == MonthCalendar.HitArea.Date && hit.Time == new DateTime(2027, 1, 8))
                {
                    day = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
                }
            }

            popup.Click(day.X, day.Y);
            Assert.False(start.NTDroppedDown);
            Assert.Equal(new DateTime(2027, 1, 8, 9, 0, 0), start.Value);
            Assert.Equal(["DropDown", "CloseUp"], pickerEvents);
            Assert.Equal("Schedule", tabs.SelectedTab!.Text);

            // The other picker: typing in its fields.
            end!.Focus();
            window.KeyPress(Keys.Right);
            window.Type("24");
            Assert.Equal(new DateTime(2026, 12, 24, 18, 30, 0), end.Value);

            // Snapshots in several themes, with the dropdown open.
            start.Focus();
            foreach (string theme in new[] { "windows11-light", "windows11-dark", "classic", "macos-light" })
            {
                Application.SetTheme(theme);
                start.NTDropDown();
                start.NTMonthCalendar!.TodayDate = new DateTime(2026, 11, 15);
                DoEvents();
                Composite(form, $"tabcontrol-complex-{theme}", start.NTMonthCalendar!);
                start.NTCloseUp();
            }

            Application.ResetTheme();
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void TabPage_RefusedByAnotherParent_DoesNotStayInItsControls()
    {
        using Panel panel = new();
        using Button button = new();
        using TabPage page = new();
        panel.Controls.Add(button);

        Assert.Throws<ArgumentException>(() => panel.Controls.Add(page));

        Assert.Same(button, Assert.Single(panel.Controls.Cast<Control>()));
        Assert.Null(page.Parent);

        // It never ended while the refused page was in the collection.
        panel.Controls.Clear();
        Assert.Empty(panel.Controls);

        using TabControl tabs = new();
        tabs.TabPages.Add(page);
        Assert.Same(tabs, page.Parent);
    }
}
