// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace GalleryBrowser;

/// <summary>
///  ?a11ytest: a page of ordinary controls for tools/browser/scenarios/gallery-accessibility.js (docs/WASM.md,
///  Accessibility). What the user does with them is printed (WFNT-A11Y).
/// </summary>
internal sealed class AccessibilityTestForm : Form
{
    public AccessibilityTestForm()
    {
        Text = "Accessibility test";
        ClientSize = new Size(800, 700);

        static void Print(string text) => Console.WriteLine($"WFNT-A11Y {text}");

        int y = 40;
        T Add<T>(T control, string? label = null, int height = 24)
            where T : Control
        {
            if (label is not null)
            {
                Controls.Add(new Label { Text = label, Location = new Point(12, y + 3), Size = new Size(110, 20) });
                control.AccessibleName = label;
            }

            control.Location = new Point(130, y);
            control.Size = new Size(220, height);
            Controls.Add(control);
            y += height + 10;
            return control;
        }

        TextBox name = Add(new TextBox { AccessibleDescription = "First and last name" }, "Name");
        name.TextChanged += (_, _) => Print($"name={name.Text}");
        TextBox password = Add(new TextBox { UseSystemPasswordChar = true }, "Password");
        password.TextChanged += (_, _) => Print($"password={password.Text}");
        Add(new TextBox { Multiline = true, Text = "First line\r\nSecond line" }, "Notes", 60);
        CheckBox check = Add(new CheckBox { Text = "&Subscribe" });
        check.CheckedChanged += (_, _) => Print($"subscribe={check.Checked}");
        Add(new RadioButton { Text = "Small", Checked = true });
        RadioButton large = Add(new RadioButton { Text = "Large" });
        large.CheckedChanged += (_, _) => Print($"large={large.Checked}");
        ComboBox color = Add(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, "Color");
        color.Items.AddRange("Red", "Green", "Blue");
        color.SelectedIndex = 0;
        color.SelectedIndexChanged += (_, _) => Print($"color={color.Text}");
        ComboBox city = Add(new ComboBox(), "City");
        city.Items.AddRange("Rome", "Oslo");
        city.Text = "Oslo";
        Add(new NumericUpDown { Minimum = 1, Maximum = 9, Value = 3 }, "Quantity");
        TrackBar volume = Add(new TrackBar { Maximum = 100, Value = 40, TickFrequency = 10 }, "Volume", 40);
        volume.ValueChanged += (_, _) => Print($"volume={volume.Value}");
        Add(new ProgressBar { Value = 25 }, "Progress");
        Button dialog = Add(new Button { Text = "Open &dialog" }, null, 28);
        dialog.Click += async (_, _) =>
        {
            Print("dialog open");
            DialogResult result = await MessageBox.ShowAsync(this, "Save the changes?", "Question", MessageBoxButtons.YesNo);
            Print($"dialog={result}");
        };
        Button disabled = Add(new Button { Text = "Not available", Enabled = false }, null, 28);

        ListBox list = new() { AccessibleName = "Fruits", Location = new Point(380, 40), Size = new Size(180, 100) };
        for (int i = 1; i <= 30; i++)
        {
            list.Items.Add($"Fruit {i}");
        }

        list.SelectedIndexChanged += (_, _) => Print($"fruit={list.Text}");
        TreeView tree = new() { AccessibleName = "Folders", Location = new Point(580, 40), Size = new Size(200, 100) };
        tree.Nodes.Add("Documents").Nodes.Add("Letters");
        tree.Nodes.Add("Pictures");
        tree.AfterExpand += (_, e) => Print($"expanded={e.Node?.Text}");
        DataGridView grid = new() { AccessibleName = "Orders", AllowUserToAddRows = false, Location = new Point(380, 160), Size = new Size(400, 140) };
        grid.Columns.Add("customer", "Customer");
        grid.Columns.Add("total", "Total");
        grid.Rows.Add("Adams", "10");
        grid.Rows.Add("Baker", "20");
        TabControl tabs = new() { AccessibleName = "Sections", Location = new Point(380, 320), Size = new Size(400, 120) };
        tabs.TabPages.Add("General");
        tabs.TabPages.Add("Details");
        tabs.TabPages[0].Controls.Add(new Label { Text = "The general page", AutoSize = true });
        tabs.TabPages[1].Controls.Add(new Label { Text = "The details page", AutoSize = true });
        tabs.SelectedIndexChanged += (_, _) => Print($"tab={tabs.SelectedTab?.Text}");
        LinkLabel link = new() { Text = "More information", Location = new Point(380, 460), AutoSize = true };
        link.LinkClicked += (_, _) => Print("link");
        Label status = new() { Name = "status", Text = "Nothing saved", Location = new Point(380, 500), AutoSize = true };
        Button announce = new() { Text = "Save", Location = new Point(380, 530), Size = new Size(100, 28) };
        announce.Click += (_, _) =>
        {
            status.Text = "Saved";
            AccessibilityObject.RaiseAutomationNotification(System.Windows.Forms.Automation.AutomationNotificationKind.ActionCompleted,
                System.Windows.Forms.Automation.AutomationNotificationProcessing.All, "The document was saved");
        };
        Controls.AddRange(list, tree, grid, tabs, link, status, announce);

        MenuStrip menu = new();
        ToolStripMenuItem file = new("&File");
        file.DropDownItems.Add("&New", null, (_, _) => Print("menu=new"));
        file.DropDownItems.Add(new ToolStripMenuItem("&Read only") { Checked = true });
        menu.Items.Add(file);
        menu.Items.Add(new ToolStripMenuItem("&Help"));
        MainMenuStrip = menu;
        Controls.Add(menu);
        ActiveControl = name;
    }
}
