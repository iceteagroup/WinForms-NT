// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace GalleryBrowser;

/// <summary>
///  ?scrolltest: a page of nested scrollable controls and dialogs for tools/browser/scenarios/gallery-scroll.js
///  (docs/WASM.md, touch and scrolling, dialogs on a phone). An AutoScroll panel (the page's content) holds a list box,
///  a multiline text box, a grid, a nested AutoScroll panel, a strip that scrolls only horizontally, a tree, a list
///  view, a checked list, a rich text box and a list box too short to scroll. A timer prints the scroll positions
///  (WFNT-SCROLLS) and the open forms other than the page (WFNT-FORMS) when they change.
///  ?dialog=custom|message|task|owned opens a dialog when the page is shown: a 900x700 custom form (CenterParent), a
///  message box, a task dialog, an owned form shown with Show (WindowsDefaultLocation).
/// </summary>
internal sealed class ScrollTestForm : Form
{
    private readonly Dictionary<string, Func<int>> _positions = [];
    private string _lastScrolls = string.Empty;
    private string _lastForms = string.Empty;

    public ScrollTestForm(string[] args)
    {
        Text = "Scroll test";
        ClientSize = new Size(400, 700);
        Panel outer = new() { Name = "outer", Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.FromArgb(245, 245, 250) };
        int y = 8;
        T Add<T>(T control, int height, string? label = null)
            where T : Control
        {
            Label caption = new() { Text = label ?? control.Name, Location = new Point(8, y), AutoSize = true };
            outer.Controls.Add(caption);
            y += 20;
            control.Location = new Point(8, y);
            control.Size = new Size(300, height);
            outer.Controls.Add(control);
            y += height + 24;
            return control;
        }

        ListBox list = Add(new ListBox { Name = "list", IntegralHeight = false }, 150);
        for (int i = 0; i < 60; i++)
        {
            list.Items.Add($"List item {i + 1}");
        }

        TextBox text = Add(new TextBox { Name = "text", Multiline = true, ScrollBars = ScrollBars.Vertical, WordWrap = false }, 140);
        text.Text = string.Join(Environment.NewLine, Enumerable.Range(1, 60).Select(i => $"Text line {i}"));

        DataGridView grid = Add(new DataGridView { Name = "grid", AllowUserToAddRows = false, RowHeadersVisible = false }, 160);
        grid.Columns.Add("a", "A");
        grid.Columns.Add("b", "B");
        for (int i = 0; i < 50; i++)
        {
            grid.Rows.Add($"Row {i + 1}", i * i);
        }

        Panel inner = Add(new Panel { Name = "inner", AutoScroll = true, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White }, 160);
        for (int i = 0; i < 12; i++)
        {
            inner.Controls.Add(new Label { Text = $"Inner label {i + 1}", Location = new Point(8, 8 + i * 40), AutoSize = true });
        }

        Panel hstrip = Add(new Panel { Name = "hstrip", AutoScroll = true, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White }, 70);
        for (int i = 0; i < 12; i++)
        {
            hstrip.Controls.Add(new Label { Text = $"Wide {i + 1}", Location = new Point(8 + i * 110, 10), Size = new Size(100, 30), BackColor = Color.FromArgb(220, 230, 250) });
        }

        TreeView tree = Add(new TreeView { Name = "tree" }, 150);
        for (int i = 0; i < 50; i++)
        {
            tree.Nodes.Add($"Node {i + 1}");
        }

        ListView view = Add(new ListView { Name = "view", View = View.Details, FullRowSelect = true }, 150);
        view.Columns.Add("Item", 200);
        for (int i = 0; i < 50; i++)
        {
            view.Items.Add($"View item {i + 1}");
        }

        CheckedListBox checks = Add(new CheckedListBox { Name = "checks", IntegralHeight = false }, 130);
        for (int i = 0; i < 50; i++)
        {
            checks.Items.Add($"Check {i + 1}");
        }

        RichTextBox rich = Add(new RichTextBox { Name = "rich", WordWrap = false }, 130);
        rich.Text = string.Join("\n", Enumerable.Range(1, 60).Select(i => $"Rich line {i}"));

        ListBox shortList = Add(new ListBox { Name = "short", IntegralHeight = false }, 90);
        shortList.Items.AddRange(["One", "Two", "Three"]);

        outer.Controls.Add(new Label { Text = "End of the page", Location = new Point(8, y), AutoSize = true });
        Controls.Add(outer);

        static int TextTop(TextBoxBase box) => box.GetLineFromCharIndex(box.GetCharIndexFromPosition(new Point(4, 4)));
        _positions["outer"] = () => outer.VerticalScroll.Value;
        _positions["list"] = () => list.TopIndex;
        _positions["text"] = () => TextTop(text);
        _positions["grid"] = () => Math.Max(0, grid.FirstDisplayedScrollingRowIndex);
        _positions["inner"] = () => inner.VerticalScroll.Value;
        _positions["hstrip"] = () => hstrip.HorizontalScroll.Value;
        _positions["tree"] = () => tree.TopNode?.Index ?? 0;
        _positions["view"] = () => view.TopItem?.Index ?? 0;
        _positions["checks"] = () => checks.TopIndex;
        _positions["rich"] = () => TextTop(rich);

        // Where each scroller is on the page (the scenario's touch points): WFNT-RECT name x,y,w,h in page pixels.
        Shown += (s, e) => BeginInvoke(() =>
        {
            foreach (Control c in outer.Controls)
            {
                if (!string.IsNullOrEmpty(c.Name))
                {
                    Rectangle r = c.RectangleToScreen(c.ClientRectangle);
                    Console.WriteLine($"WFNT-RECT {c.Name} {r.X},{r.Y},{r.Width},{r.Height}");
                }
            }

            switch (Program.Option(args, "--dialog"))
            {
                case "custom":
                    _ = ShowCustomDialogAsync();
                    break;
                case "message":
                    _ = MessageBox.ShowAsync(this, "A message box over the page, centered on any screen. " + string.Concat(Enumerable.Repeat("Some more text to make it wide. ", 6)), "Message");
                    break;
                case "task":
                    _ = TaskDialog.ShowDialogAsync(this, new TaskDialogPage { Caption = "Task", Heading = "A task dialog", Text = "Centered and inside the page.", Buttons = { TaskDialogButton.OK, TaskDialogButton.Cancel } });
                    break;
                case "owned":
                    Form owned = new() { Name = "owned", Text = "Owned form", ClientSize = new Size(640, 360), Owner = this };
                    owned.Controls.Add(new Label { Text = "An owned form shown with Show", AutoSize = true, Location = new Point(10, 10) });
                    owned.Show(this);
                    break;
            }
        });

        System.Windows.Forms.Timer timer = new() { Interval = 100 };
        timer.Tick += (s, e) => Report();
        timer.Start();
    }

    private async Task ShowCustomDialogAsync()
    {
        using Form dialog = new()
        {
            Name = "custom",
            Text = "Custom dialog",
            ClientSize = new Size(900, 700),
            MinimumSize = new Size(200, 150),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.Sizable,
        };
        Button ok = new() { Text = "OK", DialogResult = DialogResult.OK, Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
        ok.Location = new Point(dialog.ClientSize.Width - ok.Width - 10, dialog.ClientSize.Height - ok.Height - 10);
        dialog.Controls.Add(new Label { Text = "A dialog larger than a phone", AutoSize = true, Location = new Point(10, 10) });
        dialog.Controls.Add(ok);
        dialog.AcceptButton = ok;
        await dialog.ShowDialogAsync(this);
    }

    private void Report()
    {
        string scrolls = string.Join(' ', _positions.Select(p => $"{p.Key}={p.Value()}"));
        if (scrolls != _lastScrolls)
        {
            _lastScrolls = scrolls;
            Console.WriteLine($"WFNT-SCROLLS {scrolls}");
        }

        List<string> forms = [];
        foreach (Form form in Application.OpenForms)
        {
            if (form != this && form.Visible)
            {
                Rectangle client = form.RectangleToScreen(form.ClientRectangle);
                forms.Add($"{form.GetType().Name}:{form.Name} bounds={form.Left},{form.Top},{form.Width}x{form.Height} client={client.X},{client.Y},{client.Width}x{client.Height} state={form.WindowState}");
            }
        }

        string formsText = $"page={Width}x{Height} " + string.Join(" | ", forms);
        if (formsText != _lastForms)
        {
            _lastForms = formsText;
            Console.WriteLine($"WFNT-FORMS {formsText}");
        }
    }
}
