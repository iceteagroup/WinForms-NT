// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace AllControls.Pages;

/// <summary>
///  The modern controls for formatted text: a ChatBox (a scripted conversation with tools, attachments, suggestions,
///  controls of the application in the messages, replies that arrive piece by piece, older messages on demand), a
///  MarkdownView that follows an editor, and an HtmlView with a style sheet.
/// </summary>
public sealed class ModernChatPage : DemoPage
{
    private const string EditIcon = "<svg viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.8'><path d='M4 20h4L19 9l-4-4L4 16zM13 7l4 4'/></svg>";
    private const string CopyIcon = "<svg viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.8'><path d='M9 9h11v11H9zM5 15H4V4h11v1'/></svg>";

    private const string StockAnswer = """
        Three beverages are below their reorder level. Only **Outback Lager** is still short after the units on order arrive:

        | Product | Stock | On order | Reorder at |
        |---|--:|--:|--:|
        | Chang | 17 | 40 | 25 |
        | Ipoh Coffee | 17 | 10 | 25 |
        | **Outback Lager** | 15 | 10 | 30 |

        ```chart
        Chang 57
        Ipoh Coffee 27
        Outback Lager 25
        ```
        """;

    private const string MarkdownSample = """
        # Release checklist

        Edit the text above: this view follows it. **Bold**, *italic*, ~~struck~~, `code` and [links](https://example.com/release).

        - [x] Update the change log
        - [ ] Run the tests on every platform
            1. Windows
            2. Linux
            3. macOS

        > The build number comes from the pipeline.

        | Step | Owner | Days |
        |---|---|--:|
        | Test | Quality | 2 |
        | Publish | Release | 1 |

        ```csharp
        await release.PublishAsync("1.4");
        ```

        ![Landscape](landscape.png)
        """;

    private const string HtmlSample = """
        <h1>Invoice 10248</h1>
        <p class="to">Alpine Foods<br>12 Harbor Street, Bergen</p>
        <table>
          <tr><th>Product</th><th class="n">Units</th><th class="n">Amount</th></tr>
          <tr><td>Chang</td><td class="n">12</td><td class="n">$228.00</td></tr>
          <tr><td>Ipoh Coffee</td><td class="n">5</td><td class="n">$230.00</td></tr>
          <tr class="sum"><td>Total</td><td></td><td class="n">$458.00</td></tr>
        </table>
        <p>Questions? <a href="https://example.com/invoices/10248">Open the invoice online</a>.</p>
        """;

    private const string HtmlStyle = """
        h1 { font-size: 22px; color: #4946EE }
        .to { margin-bottom: 16px }
        table { width: 100%; border-collapse: collapse }
        th, td { padding: 6px 8px; text-align: left; border-bottom: 1px solid #A3AEC6 }
        .n { text-align: right }
        .sum td { font-weight: bold }
        """;

    private static readonly string[] s_replies =
    [
        "I checked the shelf: **24 bottles** are left. That is enough until Thursday.",
        "The supplier confirmed two dates:\n\n1. *Wednesday* for the coffee\n2. *Friday* for everything else",
        "Done. The order is in [the list](https://example.com/orders/2041), with the note you asked for.",
    ];

    private readonly ChatBoxUser _me = new("You", "me");
    private readonly ChatBoxUser _anna = new("Anna Weber");
    private readonly ChatBoxUser _paul = new("Paul Novak");
    private readonly ChatBox _chat = new() { Name = "Chat", Dock = DockStyle.Fill, Title = "Warehouse", Subtitle = "Anna, Paul and you", CanAttach = true };
    private readonly TabControl _tabs = new() { Name = "TextTabs", Dock = DockStyle.Fill };
    private readonly TextBox _source = new() { Name = "MarkdownSource", Dock = DockStyle.Fill, Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical };
    private readonly MarkdownView _markdown = new() { Name = "Markdown", Dock = DockStyle.Fill, BackColor = SystemColors.Window, Padding = new Padding(8) };
    private readonly HtmlView _html = new() { Name = "Html", Dock = DockStyle.Fill, BackColor = SystemColors.Window, Padding = new Padding(8) };
    private readonly System.Windows.Forms.Timer _replyTimer = new() { Interval = 60 };
    private readonly Bitmap _landscape = Icons.Landscape(240, 100);
    private ChatBoxMessage? _reply;
    private string _pending = string.Empty;
    private int _replies;
    private int _older;

    /// <summary>A row of the chart in a message.</summary>
    public sealed record StockRow(string Product, double Units);

    public ModernChatPage(DemoContext context) : base(context)
    {
        SplitContainer split = new() { Name = "ChatSplit", Dock = DockStyle.Fill };
        split.Panel1.Controls.Add(CreateChat());
        AddTab("MarkdownView", CreateMarkdown());
        AddTab("HtmlView", CreateHtml());
        split.Panel2.Controls.Add(_tabs);
        Controls.Add(split);
        SplitAt(split, 0.48);
    }

    public override string Counts => $"Messages: {_chat.Messages.Count:N0} — attachments waiting: {_chat.Attachments.Count} — Markdown: {_source.TextLength:N0} characters";

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _replyTimer.Dispose();
            _landscape.Dispose();
        }

        base.Dispose(disposing);
    }

    private void AddTab(string text, Control content)
    {
        TabPage page = new(text) { Padding = new Padding(4) };
        page.Controls.Add(content);
        _tabs.TabPages.Add(page);
    }

    // ChatBox -----------------------------------------------------------------------------------------------------------

    private Control CreateChat()
    {
        _chat.User = _me;
        _chat.Tools.Add(new ChatBoxTool("New conversation") { Icon = EditIcon, Placement = ChatBoxToolPlacement.Header });
        _chat.Tools.Add(new ChatBoxTool("Urgent") { Kind = ChatBoxToolKind.Toggle });
        _chat.Tools.Add(new ChatBoxTool("Copy") { Icon = CopyIcon, Placement = ChatBoxToolPlacement.Message });
        _chat.Tools.Add(new ChatBoxTool("Pin") { Kind = ChatBoxToolKind.Toggle, Placement = ChatBoxToolPlacement.Message });
        _chat.BlockTemplates["chart"] = CreateStockChart;
        _chat.PartTemplates["approval"] = CreateApproval;

        _chat.MessageSending += (s, e) =>
        {
            e.Message.Time = Context.Now;
            if (_chat.Tools["Urgent"].IsChecked)
            {
                e.Message.Text = "Urgent: " + e.Message.Text;
                _chat.Tools["Urgent"].IsChecked = false;
            }
        };
        _chat.MessageSent += (s, e) =>
        {
            Context.Log("Sent: " + e.Message.Text);
            _chat.Suggestions.Clear();
            Receive(s_replies[_replies++ % s_replies.Length]);
        };
        _chat.StopClick += (s, e) => EndReply();
        _chat.ToolClick += (s, e) => RunTool(e.Tool, e.Message);
        _chat.LinkClick += (s, e) => Context.Log("Link: " + e.Url);
        _chat.AttachmentAdding += (s, e) =>
        {
            if (e.Attachment.Length > 5_000_000)
            {
                e.Cancel = true;
                Context.Log("Larger than 5 MB: " + e.Attachment.Name);
            }
        };
        _chat.AttachmentClick += (s, e) => Context.Log("Attachment: " + e.Attachment.Name);
        _chat.Attachments.CollectionChanged += (s, e) => NotifyCounts();
        _chat.LoadOlder += (s, e) => LoadOlder();
        _replyTimer.Tick += (s, e) => ContinueReply();
        StartConversation();

        CheckBox avatars = new() { Text = "Avatars", AutoSize = true, Checked = true, Name = "ShowAvatars" };
        avatars.CheckedChanged += (s, e) => _chat.ShowAvatars = avatars.Checked;
        CheckBox readOnly = new() { Text = "Read only", AutoSize = true, Name = "ReadOnlyChat" };
        readOnly.CheckedChanged += (s, e) => _chat.IsReadOnly = readOnly.Checked;
        Panel panel = new() { Dock = DockStyle.Fill };
        panel.Controls.Add(_chat);
        panel.Controls.Add(CommandBar(
            Command("Receive a message", (s, e) => Receive(s_replies[_replies++ % s_replies.Length]), "ReceiveMessage"),
            Command("Attach a file", (s, e) => AttachFile(), "AttachFile"),
            Command("Save and load as JSON", (s, e) => SaveAndLoad(), "SaveAndLoad"),
            avatars,
            readOnly));
        return panel;
    }

    private void StartConversation()
    {
        EndReply();
        _older = 0;
        _chat.Messages.Clear();
        _chat.Attachments.Clear();
        DateTime time = Context.Now.AddMinutes(-20);
        _chat.Messages.Add(new ChatBoxMessage(_me, "Which beverages are running low?", ChatBoxTextFormat.PlainText) { Time = time, Status = ChatBoxMessageStatus.Read });
        _chat.Messages.Add(new ChatBoxMessage(_anna, StockAnswer.ReplaceLineEndings("\n")) { Time = time.AddMinutes(2) });
        ChatBoxMessage order = new(_paul, "I prepared the order. Please approve it.") { Time = time.AddMinutes(6) };
        order.Parts.Add(new ChatBoxPart("approval", "2041"));
        order.Parts.Add(ChatBoxAttachmentPart.FromBytes("order-2041.csv", "Outback Lager,24,360.00"u8.ToArray()));
        _chat.Messages.Add(order);
        _chat.Suggestions.Clear();
        _chat.Suggestions.Add("Thanks!");
        _chat.Suggestions.Add("When will it arrive?");
        NotifyCounts();
    }

    private static Control CreateStockChart(MarkupBlock block)
    {
        ChartView chart = new()
        {
            Title = "Units after the orders",
            Height = 170,
            Animated = false,
            Dock = DockStyle.Top,
            DataSource = block.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(line => new StockRow(line[..line.LastIndexOf(' ')], double.Parse(line[(line.LastIndexOf(' ') + 1)..], CultureInfo.InvariantCulture))).ToArray(),
        };
        chart.Series.Add(new ChartSeries { Name = "Units", ChartType = ChartType.Column, ValueMember = nameof(StockRow.Units), CategoryMember = nameof(StockRow.Product) });
        return chart;
    }

    private Control CreateApproval(ChatBoxPart part)
    {
        ActionCard card = new() { Title = "Order " + part.Data, Description = "24 x Outback Lager, $360.00", Size = new Size(330, 76) };
        card.Actions.Add(new CardAction { Text = "Approve", Name = "approve", Primary = true });
        card.Actions.Add(new CardAction { Text = "Decline", Name = "decline" });
        card.ActionClick += (s, e) => Context.Log($"Order {part.Data}: {e.Action.Name}");
        return card;
    }

    private void RunTool(ChatBoxTool tool, ChatBoxMessage? message)
    {
        switch (tool.Name)
        {
            case "New conversation": StartConversation(); break;
            case "Copy" when message is { Text.Length: > 0 }: Clipboard.SetText(message.Text); break;
        }

        Context.Log("Tool: " + tool.Name);
    }

    /// <summary>A message of Anna: it grows piece by piece (at once in pictures and tests).</summary>
    public void Receive(string text)
    {
        EndReply();
        _reply = _chat.Messages.Add(_anna);
        _reply.Time = Context.Now;
        _pending = text;
        if (Context.Live)
        {
            _chat.IsBusy = true;
            _chat.TypingUsers.Add(_anna);
            _replyTimer.Start();
        }
        else
        {
            _reply.AppendText(_pending);
            EndReply();
        }
    }

    private void ContinueReply()
    {
        int length = Math.Min(6, _pending.Length);
        _reply?.AppendText(_pending[..length]);
        _pending = _pending[length..];
        if (_pending.Length == 0)
        {
            EndReply();
        }
    }

    private void EndReply()
    {
        _replyTimer.Stop();
        _pending = string.Empty;
        _reply = null;
        _chat.IsBusy = false;
        _chat.TypingUsers.Clear();
        NotifyCounts();
    }

    /// <summary>Adds earlier messages above the first one: the view stays where it is.</summary>
    public void LoadOlder()
    {
        int count = Context.Count(40, 10);
        if (_older >= Context.Count(400, 20))
        {
            return;
        }

        Random random = new(60 + _older);
        DateTime first = Context.Now.AddDays(-1).AddMinutes(-_older * 25);
        ChatBoxUser[] users = [_me, _anna, _paul];
        _chat.Messages.InsertOlder([.. Enumerable.Range(1, count).Select(i => new ChatBoxMessage(DemoData.Pick(random, users), DemoData.Sentence(random)) { Time = first.AddMinutes((i - count) * 25) })]);
        _older += count;
        Context.Log($"Loaded {count} older messages");
        NotifyCounts();
    }

    private void AttachFile()
        => _chat.Attachments.Add(ChatBoxAttachmentPart.FromBytes($"delivery-note-{_chat.Attachments.Count + 1}.txt", "Delivered to the back door."u8.ToArray()));

    /// <summary>Keeps the conversation as JSON and reads it back.</summary>
    public void SaveAndLoad()
    {
        EndReply();
        string json = _chat.Messages.ToJson();
        _chat.Messages.LoadJson(json);
        Context.Log($"Conversation: {json.Length:N0} characters of JSON");
        NotifyCounts();
    }

    // MarkdownView and HtmlView -----------------------------------------------------------------------------------------

    private Control CreateMarkdown()
    {
        SplitContainer split = new() { Name = "MarkdownSplit", Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        _markdown.ImageLoading += (s, e) => e.Image = e.Source == "landscape.png" ? _landscape : null;
        _markdown.LinkClick += (s, e) => Context.Log("Link: " + e.Url);
        _source.TextChanged += (s, e) =>
        {
            _markdown.Text = _source.Text;
            NotifyCounts();
        };
        _source.Text = MarkdownSample.ReplaceLineEndings();
        split.Panel1.Controls.Add(_source);
        split.Panel2.Controls.Add(_markdown);
        SplitAt(split, 0.3);
        return split;
    }

    private Control CreateHtml()
    {
        _html.StyleSheet = HtmlStyle;
        _html.Html = HtmlSample;
        _html.LinkClick += (s, e) => Context.Log("Link: " + e.Url);
        CheckBox style = new() { Text = "Style sheet", AutoSize = true, Checked = true, Name = "UseStyleSheet" };
        style.CheckedChanged += (s, e) => _html.StyleSheet = style.Checked ? HtmlStyle : string.Empty;
        Panel panel = new() { Dock = DockStyle.Fill };
        panel.Controls.Add(_html);
        panel.Controls.Add(CommandBar(style));
        return panel;
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("chat: send, and a reply arrives", () =>
        {
            int count = _chat.Messages.Count;
            _chat.Tools["Urgent"].IsChecked = true;
            _chat.Send("Please check the shelf");
            Smoke.Equal(count + 2, _chat.Messages.Count, "the message and its reply");
            Smoke.Equal("Urgent: Please check the shelf", _chat.Messages[count].Text, "changed before it was sent");
            Smoke.Check(!_chat.Tools["Urgent"].IsChecked, "the toggle is off again");
            Smoke.Check(_chat.Messages[count + 1].Text.Length > 0, "the reply has a text");
        });
        smoke.Step("chat: a reply grows while the send button stops it", () =>
        {
            Receive(string.Empty);
            _reply = _chat.Messages[^1];
            _chat.IsBusy = true;
            _pending = "One two three";
            ContinueReply();
            Smoke.Equal("One tw", _chat.Messages[^1].Text, "the first piece");
            Smoke.Check(_chat.IsBusy, "still busy");
            EndReply();
            Smoke.Equal("One tw", _chat.Messages[^1].Text, "stopped");
            Smoke.Check(!_chat.IsBusy, "not busy any more");
        });
        smoke.Step("chat: attachments go with the message", () =>
        {
            AttachFile();
            Smoke.Equal(1, _chat.Attachments.Count, "waiting");
            int count = _chat.Messages.Count;
            _chat.InputText = "The note";
            _chat.Send();
            Smoke.Equal(0, _chat.Attachments.Count, "sent");
            Smoke.Equal(1, _chat.Messages[count].Parts.OfType<ChatBoxAttachmentPart>().Count(), "in the message");
        });
        smoke.Step("chat: older messages and JSON", () =>
        {
            int count = _chat.Messages.Count;
            LoadOlder();
            Smoke.Check(_chat.Messages.Count > count, "added");
            count = _chat.Messages.Count;
            string last = _chat.Messages[^1].Text;
            SaveAndLoad();
            Application.DoEvents();
            Smoke.Equal(count, _chat.Messages.Count, "messages read back");
            Smoke.Equal(last, _chat.Messages[^1].Text, "the last text");
            StartConversation();
        });
        smoke.Step("Markdown follows the editor", () =>
        {
            string before = _source.Text;
            _source.Text = "# Title";
            Smoke.Equal("# Title", _markdown.Text, "the text");
            _source.Text = before;
        });
        smoke.Step("HTML with and without the style sheet", () =>
        {
            _tabs.SelectedIndex = 1;
            Application.DoEvents();
            _html.StyleSheet = string.Empty;
            Application.DoEvents();
            _html.StyleSheet = HtmlStyle;
            Application.DoEvents();
            _tabs.SelectedIndex = 0;
        });
    }
}
