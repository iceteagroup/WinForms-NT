// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace AllControls;

/// <summary>The windows launched from the sample: an MDI parent (windows or tabs), a custom title bar, a modal dialog.</summary>
public static class DemoForms
{
    /// <summary>An MDI parent with a Window menu (MdiWindowListItem), merged child menus and a few children.</summary>
    public static Form ShowMdi(IWin32Window? owner, bool tabs)
    {
        Form parent = new()
        {
            Text = tabs ? "MDI demo — tabs" : "MDI demo — windows",
            IsMdiContainer = true,
            ClientSize = new Size(820, 560),
            StartPosition = FormStartPosition.CenterParent,
            MdiDisplayMode = tabs ? MdiDisplayMode.Tabs : MdiDisplayMode.Windows,
            ShowMdiTabCloseButtons = true,
        };

        int count = 0;
        void NewChild(string kind)
        {
            count++;
            Form child = new() { Text = $"{kind} {count}", MdiParent = parent, ClientSize = new Size(360, 240) };
            if (kind == "Grid")
            {
                DataGridView grid = new() { Dock = DockStyle.Fill, DataSource = DemoData.People(200, seed: count), ReadOnly = true };
                child.Controls.Add(grid);
            }
            else
            {
                child.Controls.Add(new TextBox { Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Both, Text = string.Join(Environment.NewLine, Enumerable.Range(0, 40).Select(i => DemoData.Sentence(new Random(count * 100 + i)))) });
            }

            // A child menu merged into the parent's menu bar.
            MenuStrip childMenu = new() { Visible = false };
            ToolStripMenuItem format = new("F&ormat") { MergeAction = MergeAction.Insert, MergeIndex = 2 };
            format.DropDownItems.Add("&Word wrap", null, (s, e) => { if (child.Controls[0] is TextBox box) box.WordWrap = !box.WordWrap; });
            childMenu.Items.Add(format);
            child.MainMenuStrip = childMenu;
            child.Controls.Add(childMenu);
            child.Show();
        }

        MenuStrip menu = new();
        ToolStripMenuItem file = new("&File");
        file.DropDownItems.Add("New &document", null, (s, e) => NewChild("Document"));
        file.DropDownItems.Add("New &grid", null, (s, e) => NewChild("Grid"));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add("&Close", null, (s, e) => parent.Close());
        ToolStripMenuItem window = new("&Window");
        window.DropDownItems.Add("&Cascade", null, (s, e) => parent.LayoutMdi(MdiLayout.Cascade));
        window.DropDownItems.Add("Tile &horizontally", null, (s, e) => parent.LayoutMdi(MdiLayout.TileHorizontal));
        window.DropDownItems.Add("Tile &vertically", null, (s, e) => parent.LayoutMdi(MdiLayout.TileVertical));
        window.DropDownItems.Add("&Arrange icons", null, (s, e) => parent.LayoutMdi(MdiLayout.ArrangeIcons));
        window.DropDownItems.Add("&Tabs", null, (s, e) => parent.MdiDisplayMode = parent.MdiDisplayMode == MdiDisplayMode.Tabs ? MdiDisplayMode.Windows : MdiDisplayMode.Tabs);
        menu.Items.AddRange([file, window]);
        menu.MdiWindowListItem = window;
        parent.MainMenuStrip = menu;
        parent.Controls.Add(menu);
        parent.Shown += (s, e) =>
        {
            NewChild("Document");
            NewChild("Grid");
            NewChild("Document");
            parent.LayoutMdi(MdiLayout.Cascade);
        };
        parent.Show(owner);
        return parent;
    }

    /// <summary>A window with a custom title bar (WindowChrome): tabs and a search box in the caption.</summary>
    public static Form ShowWindowChrome(IWin32Window? owner)
    {
        Form form = new()
        {
            Text = "Custom title bar",
            ClientSize = new Size(760, 460),
            StartPosition = FormStartPosition.CenterParent,
            WindowChrome = new WindowChrome { CaptionHeight = 40, CaptionButtonForeColor = Color.White },
        };

        Panel titleBar = new() { Dock = DockStyle.Top, Height = 40, BackColor = Color.FromArgb(32, 36, 44) };
        Label title = new() { Text = "WinForms-NT", ForeColor = Color.White, AutoSize = true, Location = new Point(12, 12), Font = new Font(form.Font, FontStyle.Bold) };
        FlowLayoutPanel tabs = new() { Location = new Point(120, 6), AutoSize = true, BackColor = Color.Transparent, WrapContents = false };
        Label content = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = new Font(form.Font.FontFamily, 18f) };
        foreach (string name in new[] { "Home", "Reports", "Settings" })
        {
            Button tab = new() { Text = name, FlatStyle = FlatStyle.Flat, ForeColor = Color.White, AutoSize = true, Height = 28 };
            tab.FlatAppearance.BorderSize = 0;
            tab.Click += (s, e) => content.Text = name + " page";
            WindowChrome.SetIsHitTestVisibleInChrome(tab, true);
            tabs.Controls.Add(tab);
        }

        TextBox search = new() { PlaceholderText = "Search", Width = 180, Location = new Point(400, 9), Anchor = AnchorStyles.Top | AnchorStyles.Left };
        WindowChrome.SetIsHitTestVisibleInChrome(search, true);
        titleBar.Controls.AddRange([title, tabs, search]);
        content.Text = "Home page — drag the dark bar to move the window";
        form.Controls.Add(content);
        form.Controls.Add(titleBar);
        form.Show(owner);
        return form;
    }

    /// <summary>A modal dialog: AcceptButton, CancelButton, validation of the fields with an ErrorProvider.</summary>
    public sealed class ContactDialog : Form
    {
        private readonly TextBox _name = new() { Name = "NameBox", Dock = DockStyle.Fill };
        private readonly TextBox _email = new() { Name = "EmailBox", Dock = DockStyle.Fill };
        private readonly ErrorProvider _errors = new() { BlinkStyle = ErrorBlinkStyle.NeverBlink };

        public ContactDialog()
        {
            Text = "New contact";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(380, 150);
            AutoValidate = AutoValidate.EnableAllowFocusChange;
            TableLayoutPanel table = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(10) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            table.Controls.Add(new Label { Text = "Name:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            table.Controls.Add(_name, 1, 0);
            table.Controls.Add(new Label { Text = "E-mail:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
            table.Controls.Add(_email, 1, 1);
            FlowLayoutPanel buttons = new() { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true };
            Button ok = new() { Text = "OK", DialogResult = DialogResult.OK };
            Button cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, CausesValidation = false };
            buttons.Controls.AddRange([cancel, ok]);
            table.Controls.Add(buttons, 0, 2);
            table.SetColumnSpan(buttons, 2);
            Controls.Add(table);
            AcceptButton = ok;
            CancelButton = cancel;
            _name.Validating += (s, e) => _errors.SetError(_name, _name.Text.Trim().Length == 0 ? "A name is required." : string.Empty);
            _email.Validating += (s, e) => _errors.SetError(_email, _email.Text.Contains('@') ? string.Empty : "Not an e-mail address.");
            FormClosing += (s, e) =>
            {
                if (DialogResult == DialogResult.OK && !ValidateChildren())
                {
                    e.Cancel = true;
                }
            };
        }

        public string ContactName { get => _name.Text; set => _name.Text = value; }

        public string Email { get => _email.Text; set => _email.Text = value; }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _errors.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
