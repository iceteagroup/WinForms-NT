// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace AtSpiSmoke;

/// <summary>
///  A form with the common controls for the AT-SPI2 smoke test (tools/linux/atspi-smoke.sh): the client reads the tree,
///  presses the button, toggles the check box, sets and edits the text, moves the caret, sets the track bar and selects
///  a list item. The form closes itself after the timeout (seconds, first argument; default 120).
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        int timeout = args.Length > 0 && int.TryParse(args[0], out int seconds) ? seconds : 120;
        Form form = new() { Text = "AT-SPI smoke", ClientSize = new Size(640, 420), StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };

        Label nameLabel = new() { Text = "&Name:", Bounds = new Rectangle(12, 14, 60, 20), TabIndex = 0 };
        TextBox nameBox = new() { Name = "nameBox", Text = "Ada Lovelace", Bounds = new Rectangle(80, 12, 200, 23), TabIndex = 1 };
        Button okButton = new() { Name = "okButton", Text = "OK", Bounds = new Rectangle(300, 11, 80, 25), TabIndex = 2 };
        Label status = new() { Name = "status", Text = "Ready", Bounds = new Rectangle(12, 44, 300, 20), TabIndex = 3 };
        CheckBox remember = new() { Name = "remember", Text = "Remember", Bounds = new Rectangle(12, 70, 120, 22), TabIndex = 4 };
        ListBox colors = new() { Name = "colors", Bounds = new Rectangle(12, 100, 150, 80), TabIndex = 5 };
        colors.Items.AddRange(["Red", "Green", "Blue"]);
        TrackBar volume = new() { Name = "volume", Minimum = 0, Maximum = 10, Value = 4, Bounds = new Rectangle(180, 100, 200, 45), TabIndex = 6 };
        TextBox notes = new() { Name = "notes", Multiline = true, Text = "First line\r\nSecond line", Bounds = new Rectangle(12, 190, 300, 60), TabIndex = 7 };

        DataGridView people = new() { Name = "people", Bounds = new Rectangle(330, 150, 140, 100), AllowUserToAddRows = false, RowHeadersVisible = false, TabIndex = 8 };
        people.Columns.Add("name", "Name");
        people.Columns.Add("city", "City");
        people.Rows.Add("Ada", "London");
        people.Rows.Add("Grace", "New York");
        ComboBox fruit = new() { Name = "fruit", Text = "Apple pie", Bounds = new Rectangle(12, 260, 150, 23), TabIndex = 9 };
        fruit.Items.AddRange(["Apple pie", "Banana", "Cherry"]);

        RichTextBox rich = new() { Name = "rich", Text = "Plain bold red", Bounds = new Rectangle(180, 260, 280, 50), TabIndex = 10 };
        rich.Select(6, 4);
        rich.SelectionFont = new Font(rich.Font, FontStyle.Bold);
        rich.Select(11, 3);
        rich.SelectionColor = Color.Red;
        rich.Select(0, 0);
        TextBox emoji = new() { Name = "emoji", Text = "a\U0001F600b smile", Bounds = new Rectangle(12, 290, 150, 23), TabIndex = 11 };

        GroupBox size = new() { Name = "size", Text = "Size", Bounds = new Rectangle(480, 12, 150, 80), TabIndex = 12 };
        size.Controls.AddRange([
            new RadioButton { Name = "small", Text = "Small", Bounds = new Rectangle(10, 20, 120, 22), Checked = true },
            new RadioButton { Name = "large", Text = "Large", Bounds = new Rectangle(10, 46, 120, 22) },
        ]);
        Panel layout = new() { Name = "layout", Bounds = new Rectangle(480, 100, 150, 40), TabIndex = 13 };
        layout.Controls.Add(new Button { Name = "inside", Text = "Inside", Bounds = new Rectangle(5, 5, 80, 25) });

        ListView files = new() { Name = "files", View = View.Details, Bounds = new Rectangle(480, 150, 150, 100), TabIndex = 14, FullRowSelect = true };
        files.Columns.Add("File", 80);
        files.Columns.Add("Size", 60);
        files.Items.Add(new ListViewItem(["a.txt", "1 KB"]));
        files.Items.Add(new ListViewItem(["b.txt", "2 KB"]));
        DataGridView big = new() { Name = "big", Bounds = new Rectangle(480, 260, 150, 100), AllowUserToAddRows = false, RowHeadersVisible = false, TabIndex = 15 };
        big.Columns.Add("n", "N");
        for (int i = 0; i < 1000; i++)
        {
            big.Rows.Add($"Row {i}");
        }

        int clicks = 0;
        okButton.Click += (_, _) => status.Text = $"Clicked {++clicks}";
        Label extra = new() { Name = "extra", Text = "Extra options", Visible = false, Bounds = new Rectangle(140, 72, 150, 20) };
        remember.CheckedChanged += (_, _) =>
        {
            status.Text = remember.Checked ? "Remembered" : "Forgotten";
            extra.Visible = remember.Checked;
        };

        form.Controls.AddRange([nameLabel, nameBox, okButton, status, remember, extra, colors, volume, notes, people, fruit, rich, emoji, size, layout, files, big]);

        System.Windows.Forms.Timer timer = new() { Interval = timeout * 1000 };
        timer.Tick += (_, _) => form.Close();
        timer.Start();
        form.Shown += (_, _) => Console.WriteLine($"READY {Application.Platform.Name}");
        Application.Run(form);
        return 0;
    }
}
