// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests.Modern;

/// <summary>What the tests of the MarkdownView, the HtmlView and the ChatBox share.</summary>
public abstract class ModernChatTest : HeadlessTest, IDisposable
{
    protected static readonly string[] SnapshotThemeNames = ["windows11-light", "windows11-dark"];

    public new void Dispose()
    {
        Application.ResetTheme();
        Platform.Device = null;
        base.Dispose();
    }

    protected static Form Host(Size clientSize, params Control[] controls)
    {
        Form form = new()
        {
            ClientSize = clientSize,
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(40, 40),
        };

        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        return form;
    }

    protected static void SnapshotThemes(string name, Size size, Func<Control> create)
    {
        foreach (string theme in SnapshotThemeNames)
        {
            Application.SetTheme(theme);
            Control control = create();
            control.Bounds = new Rectangle(8, 8, size.Width - 16, size.Height - 16);
            using Form form = Host(size, control);
            Snapshot(form, "modern-" + name + "." + theme);
        }
    }

    internal static Point InWindow(Control control, Point client)
    {
        Point screen = control.PointToScreen(client);
        Point origin = control.FindForm()!.PointToScreen(Point.Empty);
        return new Point(screen.X - origin.X, screen.Y - origin.Y);
    }

    internal static Point Center(Control control) => InWindow(control, new Point(control.ClientSize.Width / 2, control.ClientSize.Height / 2));

    internal static void ClickOn(Control control) => ClickAt(control.FindForm()!, Center(control));

    internal static void ClickAt(Form form, Point p)
    {
        HeadlessWindow window = WindowOf(form);
        window.MouseMove(p.X, p.Y);
        window.Click(p.X, p.Y);
        DoEvents();
    }

    internal static void Drag(Form form, Point from, Point to)
    {
        HeadlessWindow window = WindowOf(form);
        window.MouseMove(from.X, from.Y);
        window.MouseDown(from.X, from.Y);
        window.MouseMove((from.X + to.X) / 2, (from.Y + to.Y) / 2);
        window.MouseMove(to.X, to.Y);
        window.MouseUp(to.X, to.Y);
        DoEvents();
    }

    internal static void WaitFor(Func<bool> condition, string what)
    {
        var watch = Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.ElapsedMilliseconds < 20000, what);
            DoEvents();
            Thread.Sleep(5);
        }

        DoEvents();
    }

    internal static object? Do(Control target, string action, params (string Name, object Value)[] arguments)
    {
        object? result = ((IAutomationActions)target).Invoke(action, arguments.ToDictionary(a => a.Name, a => (object?)a.Value));
        DoEvents();
        return result;
    }
}

/// <summary><see cref="MarkdownView"/> and <see cref="HtmlView"/>.</summary>
public class MarkdownViewTests : ModernChatTest
{
    private const string Sample = """
        # Cold storage check

        Door 3 was **open** for *12 minutes*. See the [cooling log](https://example.com "Log of door 3").

        1. Check the seal
        2. Reset the alarm

        - [x] Seal replaced
        - [ ] Alarm reset

        > Keep the door closed until 14:00.

        | Room | Target | Now |
        |------|-------:|----:|
        | A    |   4 °C | 4 °C |
        | B    |   4 °C | 7 °C |

        ```csharp
        alarm.Reset(door: 3);
        log.Write("closed");
        ```
        """;

    private static MarkdownView Create(string? text = null, int width = 460, int height = 600)
        => new() { Text = (text ?? Sample).ReplaceLineEndings("\n"), Padding = new Padding(16), Size = new Size(width, height) };

    // The middle of the first place where a text is shown, in the window.
    private static Point PointOf(MarkupView view, string text, double at = 0.5)
    {
        Rectangle bounds = view.Content.BoundsOf(view.PlainText.IndexOf(text, StringComparison.Ordinal), text.Length)[0];
        bounds.Offset(view.Origin);
        return InWindow(view, new Point((int)(bounds.X + (bounds.Width * at)), bounds.Y + (bounds.Height / 2) - view.ScrollBar.Value));
    }

    private static Color PixelAt(Form form, Point p)
    {
        DoEvents();
        return WindowOf(form).Surface!.GetPixel(p.X, p.Y);
    }

    private static void AssertColor(Color expected, Color actual) => Assert.Equal(expected.ToArgb(), actual.ToArgb());

    [Fact]
    public void ShowsTheTextWithoutMarkup()
    {
        MarkdownView view = Create();
        using Form form = Host(new Size(460, 600), view);
        Assert.StartsWith("Cold storage check\nDoor 3 was open for 12 minutes. See the cooling log.", view.PlainText);
        Assert.Contains("alarm.Reset(door: 3);\nlog.Write(\"closed\");", view.PlainText);
        int changes = 0;
        view.TextChanged += (s, e) => changes++;
        view.Text = null!;
        Assert.Equal(string.Empty, view.Text);
        Assert.Equal(string.Empty, view.PlainText);
        Assert.Equal(1, changes);
        Assert.Equal(string.Empty, new MarkdownView().PlainText);
    }

    [Fact]
    public void AutoSize_IsAsHighAsTheText()
    {
        MarkdownView view = new() { Text = "One line.", Width = 400, AutoSize = true };
        MarkdownView docked = new() { Text = Sample, AutoSize = true, Dock = DockStyle.Bottom };
        using Form form = Host(new Size(400, 800), view, docked);
        int line = view.Height;
        Assert.InRange(line, 14, 30);
        Assert.Equal(400, view.Width);
        Assert.True(docked.Height > 250 && !docked.ScrollBar.Visible, docked.Bounds.ToString());
        view.Text = "One line.\n\nAnother one.";
        DoEvents();
        Assert.True(view.Height > line * 1.8, view.Height.ToString());
        form.ClientSize = new Size(200, 800);
        int wide = docked.Height;
        DoEvents();
        Assert.Equal(200, docked.Width);
        Assert.False(docked.ScrollBar.Visible);
        Assert.True(docked.Height >= wide);
    }

    [Fact]
    public void LinksAndCopyButtons()
    {
        MarkdownView view = Create();
        using Form form = Host(new Size(460, 600), view);
        HeadlessWindow window = WindowOf(form);
        MarkupLinkEventArgs? clicked = null;
        view.LinkClick += (s, e) => clicked = e;
        Point link = PointOf(view, "cooling log");
        window.MouseMove(link.X, link.Y);
        Assert.Equal(Cursors.Hand, view.Cursor);
        ClickAt(form, link);
        Assert.Equal("https://example.com", clicked?.Url);
        Assert.Equal("cooling log", clicked!.Text);
        Assert.Equal("Log of door 3", clicked.Title);
        Point word = PointOf(view, "minutes");
        window.MouseMove(word.X, word.Y);
        Assert.Equal(Cursors.IBeam, view.Cursor);

        MarkupText.CodeArea code = view.Content.CodeBlocks.Single();
        Assert.Equal("alarm.Reset(door: 3);\nlog.Write(\"closed\");", code.Code);
        Point button = InWindow(view, new Point(16 + code.Button.X + 13, 16 + code.Button.Y + 13));
        ClickAt(form, button);
        Assert.Equal(code.Code, Clipboard.GetText().ReplaceLineEndings("\n"));
        view.ShowCopyButton = false;
        DoEvents();
        Assert.DoesNotContain(view.Parts.Parts, p => p.Bounds.Location == code.Button.Location + new Size(16, 16));
    }

    [Fact]
    public void KeyboardReachesLinks()
    {
        MarkdownView view = Create("See [one](a) and [two](b).");
        using Form form = Host(new Size(460, 600), view);
        List<string> urls = [];
        view.LinkClick += (s, e) => urls.Add(e.Url);
        view.Focus();
        HeadlessWindow window = WindowOf(form);
        window.KeyPress(Keys.Enter);
        window.KeyPress(Keys.Tab);
        window.KeyPress(Keys.Enter);
        DoEvents();
        Assert.Equal(["a", "b"], urls);
    }

    [Fact]
    public void SelectsWithTheMouse()
    {
        MarkdownView view = Create();
        using Form form = Host(new Size(460, 600), view);
        HeadlessWindow window = WindowOf(form);
        int changes = 0;
        view.SelectionChanged += (s, e) => changes++;
        Drag(form, PointOf(view, "Door", 0.02), PointOf(view, "open", 0.98));
        Assert.Equal("Door 3 was open", view.SelectedText);
        Assert.True(changes > 0);
        Drag(form, PointOf(view, "Check", 0.02), PointOf(view, "alarm", 0.98));
        Assert.Equal("Check the seal\nReset the alarm", view.SelectedText);

        Point word = PointOf(view, "minutes");
        window.DoubleClick(word.X, word.Y);
        Assert.Equal("minutes", view.SelectedText);
        window.Click(word.X, word.Y);
        Assert.Equal("Door 3 was open for 12 minutes. See the cooling log.", view.SelectedText);
        window.KeyPress(Keys.Control | Keys.C);
        Assert.Equal("Door 3 was open for 12 minutes. See the cooling log.", Clipboard.GetText());
        ClickAt(form, PointOf(view, "Check"));
        Assert.Equal(string.Empty, view.SelectedText);

        view.IsTextSelectionEnabled = false;
        window.DoubleClick(word.X, word.Y);
        Assert.Equal(string.Empty, view.SelectedText);
    }

    [Fact]
    public void SelectsWithTheKeyboard()
    {
        MarkdownView view = Create("One two three\n\nfour");
        using Form form = Host(new Size(460, 600), view);
        HeadlessWindow window = WindowOf(form);
        view.Focus();
        view.Select(4, 0);
        window.KeyPress(Keys.Shift | Keys.Right);
        Assert.Equal("t", view.SelectedText);
        window.KeyPress(Keys.Shift | Keys.Control | Keys.Right);
        Assert.Equal("two ", view.SelectedText);
        window.KeyPress(Keys.Shift | Keys.Left);
        Assert.Equal("two", view.SelectedText);
        window.KeyPress(Keys.Shift | Keys.End);
        Assert.Equal("two three", view.SelectedText);
        window.KeyPress(Keys.Shift | Keys.Down);
        Assert.Equal("two three\nfour", view.SelectedText);
        window.KeyPress(Keys.Control | Keys.A);
        Assert.Equal("One two three\nfour", view.SelectedText);
        Assert.Throws<ArgumentOutOfRangeException>(() => view.Select(-1, 2));
    }

    [Fact]
    public void TheMenuOfTheText()
    {
        MarkdownView view = Create("One two three");
        using Form form = Host(new Size(460, 300), view);
        Point word = PointOf(view, "two");
        WindowOf(form).Click(word.X, word.Y, MouseButtons.Right);
        DoEvents();
        Assert.Equal("two", view.SelectedText);
        ContextMenuStrip menu = view.TextMenu;
        Assert.True(menu.Visible);
        menu.Items[0].PerformClick();
        Assert.Equal("two", Clipboard.GetText());
        menu.Items[1].PerformClick();
        Assert.Equal("One two three", view.SelectedText);
        menu.Close();
    }

    [Fact]
    public void SelectionIsDrawnAndScrolls()
    {
        MarkdownView view = Create(string.Join("\n\n", Enumerable.Range(1, 60).Select(i => "Paragraph " + i)), 400, 300);
        using Form form = Host(new Size(400, 400), view);
        HeadlessWindow window = WindowOf(form);
        Assert.True(view.ScrollBar.Visible);
        Point from = PointOf(view, "Paragraph 2", 0.02), probe = new(from.X + 3, from.Y - 6);
        Color before = PixelAt(form, probe);
        window.MouseMove(from.X, from.Y);
        window.MouseDown(from.X, from.Y);
        window.MouseMove(from.X + 40, 340);
        WaitFor(() => view.ScrollBar.Value > 50, "scrolls while the pointer is below the view");
        window.MouseUp(from.X + 40, 340);
        Assert.StartsWith("Paragraph 2\nParagraph 3", view.SelectedText);
        view.ScrollBar.SetValue(0);
        Assert.NotEqual(before.ToArgb(), PixelAt(form, probe).ToArgb());
        window.Wheel(100, 100, -120);
        Assert.True(view.ScrollBar.Value > 0);
    }

    [Fact]
    public void TextThatArrivesInParts()
    {
        string sample = Sample.ReplaceLineEndings("\n");
        List<string> pieces = [.. sample.Chunk(7).Select(c => new string(c))];
        MarkdownView whole = Create(), parts = Create(string.Empty);
        parts.Left = 460;
        using Form form = Host(new Size(920, 600), whole, parts);
        foreach (string piece in pieces)
        {
            parts.AppendText(piece);
            parts.EnsureLayout();
        }

        Assert.Equal(sample, parts.Text);
        Assert.Equal(whole.PlainText, parts.PlainText);
        Assert.Equal(whole.Content.Size, parts.Content.Size);

        // From another thread, in order.
        parts.Text = string.Empty;
        Task writer = Task.Run(() => pieces.ForEach(parts.AppendText));
        WaitFor(() => writer.IsCompleted, "written");
        Assert.Equal(sample, parts.Text);
        Assert.Equal(whole.PlainText, parts.PlainText);
    }

    [Fact]
    public void ControlsInTheText()
    {
        MarkdownView view = Create("Before\n\n```chart sales\n1,2\n```\n\nAfter\n\n```other\ncode\n```", 400, 400);
        List<MarkupBlock> made = [];
        view.BlockTemplates["Chart"] = block =>
        {
            made.Add(block);
            return new Button { Text = block.Text, Height = 80, Dock = DockStyle.Top };
        };
        using Form form = Host(new Size(400, 400), view);
        Assert.Single(made);
        Assert.Equal("sales", made[0].Info);
        Assert.Equal("1,2", made[0].Text.Trim());
        var button = (Button)view.Hosted.Single();
        Assert.Equal(new Size(368, 80), button.Size);
        int clicks = 0;
        button.Click += (s, e) => clicks++;
        ClickOn(button);
        Assert.Equal(1, clicks);
        Assert.InRange(Center(button).Y, PointOf(view, "Before").Y, PointOf(view, "After").Y);
        Assert.Single(view.Content.CodeBlocks);

        // The control stays when text is added, and moves when text above it changes.
        view.AppendText("\n\nMore");
        DoEvents();
        Assert.Same(button, view.Hosted.Single());
        int top = button.Top;
        view.Text = "First\n\n" + view.Text;
        DoEvents();
        Assert.Same(button, view.Hosted.Single());
        Assert.True(button.Top > top);
        Assert.Single(made);
        button.Height = 120;
        DoEvents();
        Assert.True(PointOf(view, "After").Y > InWindow(button, new Point(0, 119)).Y);

        // A block that still arrives has no control yet; one that is gone is disposed.
        view.Text = "x";
        DoEvents();
        Assert.Empty(view.Hosted);
        Assert.True(button.IsDisposed);
        view.AppendText("\n\n```chart\n1,");
        DoEvents();
        Assert.Empty(view.Hosted);
        view.AppendText("2\n```\n");
        DoEvents();
        Assert.Single(view.Hosted);
        Assert.Equal("1,2", made[^1].Text.Trim());
        view.BlockTemplates["chart"] = null;
        DoEvents();
        Assert.Empty(view.Hosted);
        Assert.Single(view.Content.CodeBlocks);
    }

    [Fact]
    public void CodeColorsAndTagsOfTheApplication()
    {
        const string text = "Hi <mention id=\"5\">Ann</mention>, <pick id=\"7\"/> now\n\n```cs\n██████ x\n```\n\nend <b>x</b>";
        MarkdownView view = Create(text, 400, 300);
        string plain = view.PlainText;
        using Form form = Host(new Size(400, 300), view);
        Assert.Contains("<mention id=\"5\">Ann</mention>", view.PlainText);
        view.CodeHighlighter = (language, code) => language == "cs" ? [new System.Drawing.Markup.MarkupHighlight(0, 6, Color.Red)] : null;
        view.TagHandlers["Mention"] = tag => System.Drawing.Markup.MarkupTagContent.FromText("@" + tag.Text + tag.Attributes["id"], "color: blue");
        view.TagHandlers["pick"] = tag => System.Drawing.Markup.MarkupTagContent.FromObject(new SizeF(30, 20), tag.Attributes["id"]);
        List<MarkupBlock> made = [];
        DoEvents();
        Assert.Empty(view.Hosted);
        Assert.Equal(new SizeF(30, 20), view.Content.ObjectSizes.Single());
        view.BlockTemplates["pick"] = block =>
        {
            made.Add(block);
            return new Button { Text = (string)block.Data, Size = new Size(50, 24) };
        };
        DoEvents();
        Assert.Equal("Hi @Ann5,  now\n██████ x\nend <b>x</b>", view.PlainText.TrimEnd().Replace("\n\n", "\n"));
        AssertColor(Color.Red, PixelAt(form, PointOf(view, "██████")));
        var button = (Button)view.Hosted.Single();
        Assert.Equal(("7", new Size(50, 24)), (button.Text, button.Size));
        Assert.Equal(("pick", "7"), (made.Single().Name, made[0].Data));

        // The button of the code copies all of it, also after a control, which has a position in the text.
        Assert.Equal("██████ x", view.Content.CodeBlocks.Single().Code);
        Assert.Equal(view.Content.Length, view.Content.CaretText.Length);

        // The same control while the text grows, and another one for other data.
        view.AppendText(" more");
        DoEvents();
        Assert.Same(button, view.Hosted.Single());
        view.Text = text.Replace("7", "8");
        DoEvents();
        Assert.Equal("8", view.Hosted.Single().Text);
        Assert.True(button.IsDisposed);

        view.TagHandlers.Clear();
        view.CodeHighlighter = null;
        view.Text = text;
        DoEvents();
        Assert.Empty(view.Hosted);
        Assert.Equal(plain, view.PlainText);

        using var chat = new ChatBox { CodeHighlighter = (_, _) => null };
        Assert.NotNull(chat.CodeHighlighter);
        Assert.Empty(chat.TagHandlers);
    }

    [Fact]
    public void Images()
    {
        MarkdownView view = Create("![The logo](logo.png)\n\n![Later](later.png)", 300, 200);
        List<string> asked = [];
        using Bitmap red = new(40, 30);
        using (Graphics g = Graphics.FromImage(red))
        {
            g.Clear(Color.Red);
        }

        view.ImageLoading += (s, e) =>
        {
            asked.Add(e.Source);
            e.Image = e.Source == "logo.png" ? red : null;
        };
        using Form form = Host(new Size(300, 200), view);
        Assert.Equal(["logo.png", "later.png"], asked);
        AssertColor(Color.Red, PixelAt(form, new Point(25, 25)));
        int height = view.Content.Size.Height;
        view.SetImage("later.png", red);
        DoEvents();
        Assert.True(view.Content.Size.Height > height);
        view.AppendText(" more");
        DoEvents();
        Assert.Equal(2, asked.Count);
    }

    [Fact]
    public void ColorsOfTheThemeAndTheApplication()
    {
        Application.SetTheme("windows11-light");
        MarkdownView view = Create("██████", 300, 100);
        using Form form = Host(new Size(300, 100), view);
        Point at = PointOf(view, "██");
        AssertColor(ModernTheme.Parse("#13213B"), PixelAt(form, at));
        Application.SetTheme("windows11-dark");
        AssertColor(ModernTheme.Parse("#E5E9F2"), PixelAt(form, at));
        view.ForeColor = Color.Blue;
        AssertColor(Color.Blue, PixelAt(form, at));
        view.StyleSheet = "p { color: #ff0000 }";
        AssertColor(Color.Red, PixelAt(form, at));
    }

    [Fact]
    public void RightToLeft()
    {
        MarkdownView view = Create("שלום עולם [קישור](a)\n\n```\ncode\n```", 400, 160);
        view.RightToLeft = System.Windows.Forms.RightToLeft.Yes;
        using Form form = Host(new Size(400, 160), view);
        string? url = null;
        view.LinkClick += (s, e) => url = e.Url;
        Point link = PointOf(view, "קישור"), first = PointOf(view, "שלום");
        Assert.True(first.X > link.X && first.X > 300, "from the right edge");
        ClickAt(form, link);
        WindowOf(form).DoubleClick(first.X, first.Y);
        DoEvents();
        Assert.Equal("a", url);
        Assert.Equal("שלום", view.SelectedText);
        Snapshot(form, "modern-markdownview.rtl");
    }

    [Fact]
    public void AutomationPartsAndActions()
    {
        MarkdownView view = Create();
        using Form form = Host(new Size(460, 600), view);
        AccessibleObject root = view.AccessibilityObject;
        Assert.Equal(AccessibleRole.Document, root.Role);
        List<AccessibleObject> parts = [.. Enumerable.Range(0, root.GetChildCount()).Select(i => root.GetChild(i)!)];
        string[] names = [.. parts.Select(p => p.Role + ":" + p.Name)];
        Assert.Equal("StaticText:Cold storage check", names[0]);
        Assert.Equal("Link:cooling log", names[2]);
        Assert.Contains("PushButton:Copy code", names);
        Assert.Contains("StaticText:A 4 °C 4 °C", names);
        List<string> urls = [];
        view.LinkClick += (s, e) => urls.Add(e.Url);
        parts[2].DoDefaultAction();
        Assert.True(view.RectangleToScreen(view.ClientRectangle).Contains(parts[2].Bounds));
        Do(view, "click_link", ("link", "cooling log"));
        Assert.Equal(["https://example.com", "https://example.com"], urls);
        Do(view, "select_text", ("text", "until 14:00"));
        Assert.Equal("until 14:00", view.SelectedText);
        Assert.Equal("Cold storage check", ((IAutomationData)view).GetData(0, 3).Rows[0][0]);
    }

    [Fact]
    public void HtmlViewShowsHtml()
    {
        HtmlView view = new()
        {
            Size = new Size(400, 300),
            Padding = new Padding(16),
            Html = "<style>.big { font-size: 24px }</style><p class=big>Invoice <b>2041</b></p><p><a href='x'>Open</a></p><object name=pay title=now></object>",
        };
        MarkupBlock? block = null;
        view.BlockTemplates["pay"] = b =>
        {
            block = b;
            return new Button { Text = "Pay", Size = new Size(90, 30) };
        };
        using Form form = Host(new Size(400, 300), view);
        Assert.Equal("now", block?.Info);
        Assert.Equal(new Size(90, 30), view.Hosted[0].Size);
        Assert.StartsWith("Invoice 2041\nOpen", view.PlainText);
        string? url = null;
        view.LinkClick += (s, e) => url = e.Url;
        ClickAt(form, PointOf(view, "Open"));
        Assert.Equal("x", url);
        int changes = 0;
        view.HtmlChanged += (s, e) => changes++;
        view.Html = "<p>Other</p>";
        Assert.Equal("Other", view.PlainText);
        Assert.Equal(1, changes);
        DoEvents();
        Assert.Empty(view.Hosted);
    }

    [Fact]
    public void RedrawnWhenTheScaleChanges()
    {
        MarkdownView view = Create();
        using Form form = Host(new Size(460, 600), view);
        WindowOf(form).SetScale(2);
        DoEvents();
        Assert.Equal(920, WindowOf(form).Surface!.Width);
        Snapshot(form, "modern-markdownview.scale2");
    }

    [Fact]
    public void Snapshots()
    {
        SnapshotThemes("markdownview", new Size(476, 600), () => Create());
        SnapshotThemes("htmlview", new Size(476, 340), () => new HtmlView
        {
            Padding = new Padding(16),
            Html = "<h2>Invoice 2041</h2><p>Pavlova, Ltd.<br><small>Due on <b>15 January</b></small></p>"
                + "<table style='border-collapse:collapse;width:100%'><tr><th align=left>Product</th><th align=right>Quantity</th><th align=right>Total</th></tr>"
                + "<tr><td>Outback Lager</td><td align=right>24</td><td align=right>$360.00</td></tr></table>"
                + "<p style='background:#dcfce7;color:#166534;padding:8px 12px;border-radius:6px'>Approved</p><p><a href='https://example.com'>Open the order</a></p>",
        });
    }
}
