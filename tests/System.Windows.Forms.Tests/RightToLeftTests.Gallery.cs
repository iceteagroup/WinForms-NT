// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;

namespace System.Windows.Forms.Tests;

/// <summary>Snapshots of a right-to-left form (RightToLeft = Yes, RightToLeftLayout = true) in several themes.</summary>
public partial class RightToLeftTests
{
    internal const string Hebrew = "שלום עולם";
    internal const string Arabic = "مرحبا بالعالم";

    private sealed class Gallery
    {
        public required Form Form { get; init; }

        public required ComboBox Combo { get; init; }

        public required MenuStrip Menu { get; init; }

        public required ToolStripMenuItem FileMenu { get; init; }

        public required ToolStripMenuItem RecentMenu { get; init; }
    }

    private static Gallery CreateGallery(bool layout)
    {
        Form form = new()
        {
            Text = "نموذج " + Hebrew,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(60, 20),
            Size = new Size(1000, 700),
            RightToLeft = RightToLeft.Yes,
            RightToLeftLayout = layout,
            Icon = SystemIcons.Application,
        };

        MenuStrip menu = new();
        ToolStripMenuItem file = new("ملف (&F)");
        ToolStripMenuItem recent = new("الأخيرة");
        recent.DropDownItems.Add("مستند 1.txt");
        recent.DropDownItems.Add("مستند 2.txt");
        file.DropDownItems.Add(new ToolStripMenuItem("جديد", null, null, Keys.Control | Keys.N));
        file.DropDownItems.Add(new ToolStripMenuItem("فتح...", null, null, Keys.Control | Keys.O));
        file.DropDownItems.Add(recent);
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("حفظ تلقائي") { Checked = true });
        file.DropDownItems.Add("خروج");
        menu.Items.Add(file);
        menu.Items.Add("עריכה");
        menu.Items.Add("Help");

        StatusStrip status = new();
        status.Items.Add(new ToolStripStatusLabel("جاهز") { Spring = true, TextAlign = ContentAlignment.MiddleLeft });
        status.Items.Add(new ToolStripStatusLabel("שורה 1"));
        status.Items.Add(new ToolStripProgressBar { Value = 40 });

        Label label = new() { Text = "Label: " + Hebrew, Location = new Point(10, 10), AutoSize = true };
        TextBox textBox = new() { Text = Arabic + " 123 abc", Location = new Point(10, 34), Width = 200 };
        TextBox hebrewBox = new() { Text = Hebrew + " (Hebrew)", Location = new Point(10, 62), Width = 200 };
        Button button = new() { Text = "زر " + "OK", Location = new Point(10, 90), Size = new Size(100, 26) };
        CheckBox check = new() { Text = "تحقق", Location = new Point(10, 122), Checked = true, AutoSize = true };
        RadioButton radio = new() { Text = "בחירה", Location = new Point(10, 146), Checked = true, AutoSize = true };
        ComboBox combo = new() { Location = new Point(10, 172), Width = 200 };
        combo.Items.AddRange(["تفاحة", "موز", "כרמל", "Cherry", "Grape"]);
        combo.SelectedIndex = 0;

        ListBox list = new() { Location = new Point(10, 204), Size = new Size(200, 90) };
        for (int i = 1; i <= 8; i++)
        {
            list.Items.Add($"عنصر {i} item");
        }

        TreeView tree = new() { Location = new Point(230, 10), Size = new Size(200, 140), RightToLeftLayout = layout };
        TreeNode root = tree.Nodes.Add("الجذر Root");
        root.Nodes.Add("طفل 1");
        root.Nodes.Add("ילד 2");
        TreeNode more = root.Nodes.Add("More");
        more.Nodes.Add("Leaf");
        tree.Nodes.Add("עץ");
        root.ExpandAll();

        ListView listView = new() { Location = new Point(230, 160), Size = new Size(260, 134), View = View.Details, RightToLeftLayout = layout, FullRowSelect = true };
        listView.Columns.Add("الاسم", 100);
        listView.Columns.Add("שם", 70);
        listView.Columns.Add("Size", 60);
        listView.Items.Add(new ListViewItem(["ملف أ", "א", "10 KB"]));
        listView.Items.Add(new ListViewItem(["ملف ب", "ב", "20 KB"]));
        listView.Items.Add(new ListViewItem(["File C", "ג", "30 KB"]));
        listView.Items[1].Selected = true;

        TabControl tabs = new() { Location = new Point(450, 10), Size = new Size(240, 140), RightToLeftLayout = layout };
        TabPage page1 = new("الأول");
        page1.Controls.Add(new Label { Text = "صفحة " + Hebrew, Location = new Point(6, 6), AutoSize = true });
        page1.Controls.Add(new Button { Text = "Page button", Location = new Point(6, 30), Width = 100 });
        tabs.TabPages.Add(page1);
        tabs.TabPages.Add(new TabPage("שני"));
        tabs.TabPages.Add(new TabPage("Third"));

        MonthCalendar calendar = new() { Location = new Point(710, 10), RightToLeftLayout = layout, TodayDate = new DateTime(2026, 11, 15) };
        calendar.SetDate(new DateTime(2026, 11, 15));
        DateTimePicker picker = new() { Location = new Point(710, 190), Width = 220, RightToLeftLayout = layout, Value = new DateTime(2026, 11, 15) };
        ProgressBar progress = new() { Location = new Point(710, 222), Width = 220, Value = 30, RightToLeftLayout = layout };
        TrackBar track = new() { Location = new Point(710, 252), Width = 220, Value = 3, RightToLeftLayout = layout };

        DataGridView grid = new() { Location = new Point(10, 304), Size = new Size(420, 150) };
        grid.Columns.Add("name", "الاسم");
        grid.Columns.Add("qty", "כמות");
        grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "OK" });
        grid.Rows.Add("قلم", "3", true);
        grid.Rows.Add("Book", "12", false);
        grid.Rows.Add("מחברת", "7", true);

        PropertyGrid properties = new() { Location = new Point(450, 304), Size = new Size(240, 220), SelectedObject = new Button { Text = "زر" }, HelpVisible = false, ToolbarVisible = true };

        ChipLabel chip = new() { Text = "شريحة", Tone = ChipTone.Primary, ShowDot = true, Closable = true, Bounds = new Rectangle(710, 300, 120, 28) };
        Stepper stepper = new() { Bounds = new Rectangle(10, 464, 420, 70) };
        stepper.Steps.Add(new Step { Text = "حساب", Description = "خطوة 1", State = StepState.Completed });
        stepper.Steps.Add(new Step { Text = "דיור", Description = "שלב 2" });
        stepper.Steps.Add(new Step { Text = "Review", Description = "Step 3" });
        stepper.ActiveIndex = 1;
        KpiPanel kpi = new()
        {
            Title = "الإيرادات", Value = "$284k", Caption = "منذ بداية العام", Trend = 12.8m, AccentPosition = KpiAccentPosition.Top,
            Visual = KpiVisual.Sparkline, SparklineValues = [12, 14, 13, 18, 17, 20, 22, 21, 26, 28], Bounds = new Rectangle(710, 336, 240, 130),
        };
        ChartView chart = new()
        {
            Title = "מכירות",
            Bounds = new Rectangle(450, 530, 500, 70),
            DataSource = new[]
            {
                new { Month = "Apr", Current = 52d },
                new { Month = "May", Current = 68d },
                new { Month = "Jun", Current = 63d },
            },
        };
        chart.Series.Add(new ChartSeries { Name = "Current", ChartType = ChartType.Bar, ValueMember = "Current", CategoryMember = "Month" });

        // Direct children of the form: with RightToLeftLayout their locations are mirrored (the children of a Panel
        // would not be: mirroring is not inherited, as on Windows).
        Control[] controls = [label, textBox, hebrewBox, button, check, radio, combo, list, tree, listView, tabs, calendar, picker, progress, track, grid, properties, chip, stepper, kpi, chart];
        foreach (Control control in controls)
        {
            control.Top += 26;
        }

        form.Controls.AddRange(controls);
        form.Controls.Add(status);
        form.Controls.Add(menu);
        form.MainMenuStrip = menu;
        form.Show();
        DoEvents();
        return new Gallery { Form = form, Combo = combo, Menu = menu, FileMenu = file, RecentMenu = recent };
    }

    /// <summary>Saves the form with its open popups, composed at their screen positions.</summary>
    internal static Bitmap SnapshotWithPopups(Form form, string name, params Control[] popups)
    {
        DoEvents();
        Rectangle area = form.Bounds;
        foreach (Control popup in popups)
        {
            area = Rectangle.Union(area, popup.Bounds);
        }

        Bitmap bitmap = new(area.Width, area.Height);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Gray);
            foreach (Control c in (Control[])[form, .. popups])
            {
                Bitmap surface = WindowOf(c).Surface!;
                g.DrawImageUnscaled(surface, c.Left - area.Left, c.Top - area.Top);
            }
        }

        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        bitmap.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
        return bitmap;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Snapshot_Gallery(bool layout)
    {
        Gallery gallery = CreateGallery(layout);
        using Form form = gallery.Form;
        foreach (string theme in new[] { "windows11-light", "windows11-dark", "classic" })
        {
            Application.SetTheme(theme);
            DoEvents();
            string suffix = (layout ? "rtl-layout-" : "rtl-") + theme;
            SnapshotWithPopups(form, "gallery-" + suffix);

            gallery.Combo.DroppedDown = true;
            DoEvents();
            SnapshotWithPopups(form, "gallery-combo-" + suffix, gallery.Combo.NTDropDownPopup!);
            gallery.Combo.DroppedDown = false;

            gallery.FileMenu.ShowDropDown();
            DoEvents();
            gallery.RecentMenu.ShowDropDown();
            DoEvents();
            SnapshotWithPopups(form, "gallery-menu-" + suffix, gallery.FileMenu.DropDown, gallery.RecentMenu.DropDown);
            gallery.FileMenu.DropDown.Close();
            DoEvents();
        }

        Application.ResetTheme();
    }

    [Fact]
    public void Snapshot_Chrome()
    {
        using Form form = new()
        {
            Text = "نموذج " + Hebrew,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(60, 20),
            Size = new Size(420, 160),
            RightToLeft = RightToLeft.Yes,
            RightToLeftLayout = true,
            Icon = SystemIcons.Application,
            HelpButton = true,
            MaximizeBox = false,
            MinimizeBox = false,
        };

        form.Controls.Add(new Button { Text = "زر", Location = new Point(10, 10) });
        form.Controls.Add(new CheckBox { Text = "תיבה", Location = new Point(10, 44), AutoSize = true });
        form.Show();
        foreach (string theme in new[] { "windows11-light", "classic", "macos-light", "gnome-light", "react-dark" })
        {
            Application.SetTheme(theme);
            form.FormBorderStyle = FormBorderStyle.Sizable;
            form.MaximizeBox = true;
            form.MinimizeBox = true;
            DoEvents();
            Snapshot(form, "chrome-rtl-layout-" + theme);
        }

        Application.ResetTheme();
    }
}
