// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The native mobile themes (android-light/dark: Material Design 3; ios-light/dark: iOS 26/UIKit): a form with the
///  common controls rendered at desktop and phone size, an open menu, a dialog and a message box, and the theme family
///  selection ("android", "ios") that follows the color mode.
/// </summary>
public class NativeThemeTests : HeadlessTest
{
    internal static readonly string[] NativeThemes = ["android-light", "android-dark", "ios-light", "ios-dark"];

    public static IEnumerable<object[]> ThemeNames => NativeThemes.Select(t => new object[] { t });

    private sealed class Showcase
    {
        public required Form Form { get; init; }

        public required ToolStripMenuItem FileMenu { get; init; }

        public required Button DefaultButton { get; init; }

        public required TrackBar TrackBar { get; init; }

        public required TextBox TextBox { get; init; }
    }

    /// <summary>The common controls, in two columns (desktop) or one (a 390 x 844 phone screen, borderless).</summary>
    private static Showcase CreateShowcase(bool phone)
    {
        Form form = new()
        {
            Text = "Native themes",
            StartPosition = FormStartPosition.Manual,
            Location = phone ? Point.Empty : new Point(40, 30),
        };

        if (phone)
        {
            form.FormBorderStyle = FormBorderStyle.None;
            form.Size = new Size(390, 844);
        }
        else
        {
            form.ClientSize = new Size(760, 500);
        }

        MenuStrip menu = new();
        ToolStripMenuItem file = new("&File");
        ToolStripMenuItem recent = new("Recent");
        recent.DropDownItems.Add("Report.docx");
        file.DropDownItems.Add(new ToolStripMenuItem("New", null, null, Keys.Control | Keys.N));
        file.DropDownItems.Add(new ToolStripMenuItem("Open...", null, null, Keys.Control | Keys.O));
        file.DropDownItems.Add(recent);
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("Auto save") { Checked = true });
        file.DropDownItems.Add(new ToolStripMenuItem("Print") { Enabled = false });
        file.DropDownItems.Add("Exit");
        menu.Items.Add(file);
        menu.Items.Add("Edit");
        menu.Items.Add("View");

        Label nameLabel = new() { Text = "Name", AutoSize = true };
        TextBox name = new() { Text = "Ada Lovelace" };
        TextBox disabled = new() { Text = "Disabled", Enabled = false };
        ComboBox list = new() { DropDownStyle = ComboBoxStyle.DropDownList };
        list.Items.AddRange(["Small", "Medium", "Large"]);
        list.SelectedIndex = 1;
        ComboBox city = new() { Text = "Paris" };
        city.Items.AddRange(["London", "Paris", "Tokyo"]);
        NumericUpDown number = new() { Value = 42 };
        LinkLabel link = new() { Text = "A link label", AutoSize = true };
        Button ok = new() { Text = "OK" };
        Button cancel = new() { Text = "Cancel" };
        Button off = new() { Text = "Disabled", Enabled = false };
        form.AcceptButton = ok;
        form.CancelButton = cancel;

        GroupBox options = new() { Text = "Options" };
        options.Controls.Add(new CheckBox { Text = "Unchecked", Location = new Point(12, 22), AutoSize = true });
        options.Controls.Add(new CheckBox { Text = "Checked", Checked = true, Location = new Point(12, 46), AutoSize = true });
        options.Controls.Add(new CheckBox { Text = "Mixed", CheckState = CheckState.Indeterminate, Location = new Point(12, 70), AutoSize = true });
        options.Controls.Add(new CheckBox { Text = "Disabled", Checked = true, Enabled = false, Location = new Point(12, 94), AutoSize = true });
        options.Controls.Add(new RadioButton { Text = "Option A", Checked = true, Location = new Point(180, 22), AutoSize = true });
        options.Controls.Add(new RadioButton { Text = "Option B", Location = new Point(180, 46), AutoSize = true });
        options.Controls.Add(new RadioButton { Text = "Disabled", Checked = true, Enabled = false, Location = new Point(180, 70), AutoSize = true });

        ProgressBar progress = new() { Value = 60 };
        TrackBar slider = new() { Maximum = 100, Value = 40, TickStyle = TickStyle.None };

        TabControl tabs = new();
        TabPage general = new("General");
        tabs.TabPages.Add(general);
        tabs.TabPages.Add(new TabPage("Display"));
        tabs.TabPages.Add(new TabPage("Network"));
        ListView view = new() { View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill, HideSelection = false };
        view.Columns.Add("Name", 120);
        view.Columns.Add("Size", 70);
        view.Columns.Add("Kind", 110);
        string[][] rows = [["Documents", "—", "Folder"], ["Report.docx", "24 KB", "Document"], ["Budget.xlsx", "31 KB", "Spreadsheet"], ["Photo.jpg", "2.1 MB", "Image"], ["Notes.txt", "1 KB", "Text"]];
        foreach (string[] row in rows)
        {
            view.Items.Add(new ListViewItem(row));
        }

        view.Items[1].Selected = true;
        general.Controls.Add(view);

        TreeView tree = new() { HideSelection = false };
        TreeNode root = tree.Nodes.Add("Workspace");
        TreeNode src = root.Nodes.Add("src");
        src.Nodes.Add("Program.cs");
        src.Nodes.Add("MainForm.cs");
        root.Nodes.Add("docs");
        root.Nodes.Add("tests");
        root.ExpandAll();
        tree.SelectedNode = src.Nodes[1];

        if (phone)
        {
            const int x = 12, w = 366;
            int y = menu.PreferredSize.Height + 8;
            nameLabel.Location = new Point(x, y);
            name.Bounds = new Rectangle(x, y += 20, w, 23);
            disabled.Bounds = new Rectangle(x, y += 31, w, 23);
            list.Bounds = new Rectangle(x, y += 31, 178, 23);
            city.Bounds = new Rectangle(x + 188, y, 178, 23);
            number.Bounds = new Rectangle(x, y += 31, 90, 23);
            link.Location = new Point(x + 100, y + 4);
            ok.Bounds = new Rectangle(x, y += 33, 116, 30);
            cancel.Bounds = new Rectangle(x + 125, y, 116, 30);
            off.Bounds = new Rectangle(x + 250, y, 116, 30);
            options.Bounds = new Rectangle(x, y += 40, w, 124);
            progress.Bounds = new Rectangle(x, y += 134, w, 12);
            slider.Bounds = new Rectangle(x, y += 20, w, 45);
            tabs.Bounds = new Rectangle(x, y += 50, w, 190);
            tree.Bounds = new Rectangle(x, y += 200, w, 120);
        }
        else
        {
            int y = menu.PreferredSize.Height + 10;
            nameLabel.Location = new Point(12, y);
            name.Bounds = new Rectangle(12, y + 20, 200, 23);
            disabled.Bounds = new Rectangle(220, y + 20, 132, 23);
            list.Bounds = new Rectangle(12, y + 52, 160, 23);
            city.Bounds = new Rectangle(180, y + 52, 172, 23);
            number.Bounds = new Rectangle(12, y + 84, 80, 23);
            link.Location = new Point(100, y + 88);
            ok.Bounds = new Rectangle(12, y + 118, 100, 28);
            cancel.Bounds = new Rectangle(120, y + 118, 100, 28);
            off.Bounds = new Rectangle(228, y + 118, 100, 28);
            options.Bounds = new Rectangle(12, y + 158, 340, 124);
            progress.Bounds = new Rectangle(12, y + 294, 340, 12);
            slider.Bounds = new Rectangle(12, y + 316, 340, 45);
            tabs.Bounds = new Rectangle(372, y, 376, 250);
            tree.Bounds = new Rectangle(372, y + 262, 376, 150);
        }

        form.Controls.AddRange([nameLabel, name, disabled, list, city, number, link, ok, cancel, off, options, progress, slider, tabs, tree, menu]);
        form.MainMenuStrip = menu;
        return new Showcase { Form = form, FileMenu = file, DefaultButton = ok, TrackBar = slider, TextBox = name };
    }

    /// <summary>The form with its open popups drawn at their place (all at the window scale).</summary>
    private static Bitmap Composite(Form form, string name, params Control[] popups)
    {
        float scale = Platform.WindowScale;
        Bitmap shot = new(Snapshot(form, name + "-form"));
        using (Graphics g = Graphics.FromImage(shot))
        {
            foreach (Control popup in popups)
            {
                if (popup.NTIsPopupOpen)
                {
                    Bitmap surface = Snapshot(popup, name + "-popup");
                    g.DrawImage(surface, (popup.Bounds.X - form.Bounds.X) * scale, (popup.Bounds.Y - form.Bounds.Y) * scale);
                }
            }
        }

        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        File.Delete(Path.Combine(directory, name + "-form.png"));
        File.Delete(Path.Combine(directory, name + "-popup.png"));
        shot.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
        return shot;
    }

    private static Point InWindow(Control control, Point point)
    {
        Form form = control.FindForm()!;
        Point screen = control.PointToScreen(point);
        return new Point(screen.X - form.Left, screen.Y - form.Top);
    }

    private static int Distance(Color a, Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void Showcase_Desktop_RendersTheNativeLook(string theme)
    {
        using (Form reference = CreateShowcase(phone: false).Form)
        {
            // The same layout as the default theme (all built-in themes have the same metrics).
            reference.Show();
            DoEvents();
            Size clientSize = reference.ClientSize;
            Application.SetTheme(theme);
            DoEvents();
            Assert.Equal(clientSize, reference.ClientSize);

            // The client size is kept when the non-client metrics of the theme differ (the size follows them).
            Assert.Equal(clientSize + NTFormChrome.GetPadding(reference).Size, reference.Size);
        }

        Showcase showcase = CreateShowcase(phone: false);
        using Form form = showcase.Form;
        form.Show();
        showcase.TextBox.Focus();
        DoEvents();
        Bitmap shot = new(Snapshot(form, $"native-{theme}-desktop"));

        // The default button is filled with the accent color (M3 primary, systemBlue).
        Color accent = NTTheme.Get("Button.DefaultFace");
        Button ok = showcase.DefaultButton;
        Point inside = InWindow(ok, new Point(ok.Width / 2, 4));
        Assert.True(Distance(accent, shot.GetPixel(inside.X, inside.Y)) < 24, $"Default button: {shot.GetPixel(inside.X, inside.Y)}");
        int expected = theme switch
        {
            "android-light" => 0x6750A4,
            "android-dark" => 0xD0BCFF,
            "ios-light" => 0x007AFF,
            _ => 0x0A84FF,
        };
        Assert.Equal(expected, accent.ToArgb() & 0xFFFFFF);

        // The slider fills its track up to the thumb with the accent color (the active track).
        TrackBar slider = showcase.TrackBar;
        Rectangle thumb = slider.NTThumbRectangle;
        Rectangle channel = slider.NTChannelRectangle;
        Point active = InWindow(slider, new Point(channel.X + (thumb.X - channel.X) / 2, channel.Y + channel.Height / 2));
        Assert.True(Distance(NTTheme.Get("TrackBar.Active"), shot.GetPixel(active.X, active.Y)) < 24, $"Active track: {shot.GetPixel(active.X, active.Y)}");

        // Chrome: Material (title on the left, round buttons on the right, close last) or the iPadOS window controls.
        (NTFormChrome.Part part, Rectangle bounds) = NTFormChrome.GetButtons(form)[0];
        Assert.Equal(NTFormChrome.Part.Close, part);
        Assert.Equal(theme.StartsWith("android", StringComparison.Ordinal), NTFormChrome.IsMaterial);
        Assert.Equal(theme.StartsWith("ios", StringComparison.Ordinal), NTFormChrome.IsMac);
        Assert.True(theme.StartsWith("android", StringComparison.Ordinal) ? bounds.Right > form.Width - 20 : bounds.X < 40);
        Assert.True(NTFormChrome.GetIconRectangle(form).IsEmpty);

        // Rounded window corners.
        Rectangle frame = NTFormChrome.GetFrame(form);
        Assert.Equal(0, shot.GetPixel(frame.X + 1, frame.Y + 1).A);

        // The File menu: a rounded dropdown (transparent corners).
        showcase.FileMenu.ShowDropDown();
        DoEvents();
        ToolStripDropDown dropDown = showcase.FileMenu.DropDown;
        Assert.True(dropDown.NTOwnWindow!.IsTransparent);
        Bitmap menu = Composite(form, $"native-{theme}-desktop-menu", dropDown);
        Bitmap popup = WindowOf(dropDown).Surface!;
        Assert.Equal(0, popup.GetPixel(0, 0).A);
        Assert.Equal(255, popup.GetPixel(popup.Width / 2, popup.Height / 2).A);
        menu.Dispose();
        dropDown.Close();
        shot.Dispose();
    }

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void Showcase_Phone_RendersTheNativeLook(string theme)
    {
        IReadOnlyList<PlatformScreen> screens = Platform.Screens;
        Platform.Screens = [new PlatformScreen("PHONE", new Rectangle(0, 0, 390, 844), new Rectangle(0, 0, 390, 844), true, Scale: 3f)];
        Platform.WindowScale = 2f;
        Platform.PrefersOverlayScrollBars = true;
        try
        {
            Application.SetTheme(theme);
            Showcase showcase = CreateShowcase(phone: true);
            using Form form = showcase.Form;
            form.Show();
            DoEvents();
            Snapshot(form, $"native-{theme}-phone");

            showcase.FileMenu.ShowDropDown();
            DoEvents();
            Composite(form, $"native-{theme}-phone-menu", showcase.FileMenu.DropDown).Dispose();
            showcase.FileMenu.DropDown.Close();
            DoEvents();

            // A message box on the phone (a card over a scrim; iOS centers it like an alert).
            void Handler(object? sender, NTMessageBoxForm box)
                => box.Shown += (s, e) => box.BeginInvoke(() =>
                {
                    Snapshot(box, $"native-{theme}-phone-messagebox");
                    box.DialogResult = DialogResult.Cancel;
                });

            MessageBox.NTShowing += Handler;
            try
            {
                MessageBox.Show(form, "Do you want to save the changes to Report.docx before closing it?", "Unsaved changes", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
            }
            finally
            {
                MessageBox.NTShowing -= Handler;
            }
        }
        finally
        {
            Platform.Screens = screens;
        }
    }

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void Dialog_WithChrome_AndMessageBox(string theme)
    {
        Application.SetTheme(theme);
        using Form owner = new() { Text = "Owner", StartPosition = FormStartPosition.Manual, Location = new Point(40, 30), ClientSize = new Size(600, 400) };
        owner.Show();
        using Form dialog = new()
        {
            Text = "Settings",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(100, 80),
            ClientSize = new Size(360, 170),
        };

        dialog.Controls.Add(new Label { Text = "Server", Location = new Point(16, 18), AutoSize = true });
        dialog.Controls.Add(new TextBox { Text = "https://example.com", Bounds = new Rectangle(16, 38, 328, 23) });
        dialog.Controls.Add(new CheckBox { Text = "Remember me", Checked = true, Location = new Point(16, 72), AutoSize = true });
        Button ok = new() { Text = "Save", Bounds = new Rectangle(160, 124, 88, 28) };
        Button cancel = new() { Text = "Cancel", Bounds = new Rectangle(256, 124, 88, 28) };
        dialog.Controls.AddRange([ok, cancel]);
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        dialog.Show(owner);
        DoEvents();
        Snapshot(dialog, $"native-{theme}-dialog");

        void Handler(object? sender, NTMessageBoxForm box)
            => box.Shown += (s, e) => box.BeginInvoke(() =>
            {
                Snapshot(box, $"native-{theme}-messagebox");
                box.DialogResult = DialogResult.Cancel;
            });

        MessageBox.NTShowing += Handler;
        try
        {
            MessageBox.Show(dialog, "Do you want to save the changes to Report.docx before closing it?", "Unsaved changes", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
        }
        finally
        {
            MessageBox.NTShowing -= Handler;
        }

        Assert.Equal(theme.StartsWith("ios", StringComparison.Ordinal) ? NTDialogStyle.Gnome : NTDialogStyle.Mac, NTDialogs.Style);
    }

    [Fact]
    public void ThemeFamily_FollowsTheColorMode()
    {
        Application.SetTheme("android");
        Assert.Equal("android-light", Application.ThemeName);
        Application.SetColorMode(SystemColorMode.Dark);
        Assert.Equal("android-dark", Application.ThemeName);
        Application.SetTheme("ios");
        Assert.Equal("ios-dark", Application.ThemeName);
        Application.SetColorMode(SystemColorMode.Classic);
        Assert.Equal("ios-light", Application.ThemeName);
        Application.ResetTheme();
        Assert.Equal("windows11-light", Application.ThemeName);
        Assert.Throws<FileNotFoundException>(() => Application.SetTheme("no-such-family"));
    }

    [Fact]
    public void MobilePlatforms_DefaultToTheirNativeTheme()
    {
        try
        {
            NTTheme.OnPlatformSet("Android");
            Assert.Equal("android", NTTheme.DefaultFamily);
            Assert.Equal("android-light", Application.ThemeName);
            Application.SetColorMode(SystemColorMode.Dark);
            Assert.Equal("android-dark", Application.ThemeName);

            // A theme set by the application wins; resetting goes back to the platform default.
            Application.SetTheme("windows11-light");
            Assert.Equal("windows11-light", Application.ThemeName);
            Application.ResetTheme();
            Assert.Equal("android-dark", Application.ThemeName);

            NTTheme.OnPlatformSet("iOS");
            Assert.Equal("ios-dark", Application.ThemeName);

            NTTheme.OnPlatformSet("Headless");
            Assert.Equal("ios", NTTheme.DefaultFamily);
        }
        finally
        {
            NTTheme.SetDefaultFamily("windows11");
        }

        Assert.Equal("windows11", NTTheme.DefaultFamily);
    }
}
