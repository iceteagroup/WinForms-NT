// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Text.Json;
using System.Windows.Forms.Automation;
using System.Windows.Forms.Devices;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests.Modern;

/// <summary><see cref="ChatBox"/>.</summary>
public class ChatBoxTests : ModernChatTest
{
    private const string Answer = """
        Three beverages are below their reorder level. After the units already on order arrive, only **Outback Lager** is still short.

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

    private const string Copy = "<svg viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.8'><path d='M9 9h11v11H9zM5 15H4V4h11v1'/></svg>";

    private static readonly ChatBoxUser s_me = new("You", "me");
    private static readonly ChatBoxUser s_anna = new("Anna Weber");

    private static ChatBox CreateEmpty() => new() { User = s_me, TimeFormat = "HH:mm" };

    private static ChatBox Create(bool fill = true)
    {
        ChatBoxUser paul = new("Paul Novak");
        ChatBox chat = new() { User = s_me, Title = "Warehouse", Subtitle = "Anna, Paul and you", CanAttach = true, TimeFormat = "HH:mm" };
        chat.Tools.Add(new ChatBoxTool("New conversation") { Icon = "<svg viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.8'><path d='M4 20h4L19 9l-4-4L4 16zM13 7l4 4'/></svg>", Placement = ChatBoxToolPlacement.Header });
        chat.Tools.Add(new ChatBoxTool("Urgent") { Kind = ChatBoxToolKind.Toggle });
        chat.Tools.Add(new ChatBoxTool("Copy") { Icon = Copy, Placement = ChatBoxToolPlacement.Message });
        chat.Tools.Add(new ChatBoxTool("Pin") { Kind = ChatBoxToolKind.Toggle, Placement = ChatBoxToolPlacement.Message });
        chat.BlockTemplates["chart"] = block =>
        {
            ChartView chart = new()
            {
                Title = "Units after the orders",
                Height = 170,
                Animated = false,
                Dock = DockStyle.Top,
                DataSource = block.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(line => new ChartRow(line[..line.LastIndexOf(' ')], double.Parse(line[line.LastIndexOf(' ')..], Globalization.CultureInfo.InvariantCulture))).ToArray(),
            };
            chart.Series.Add(new ChartSeries { Name = "Units", ChartType = ChartType.Column, ValueMember = "Units", CategoryMember = "Product" });
            return chart;
        };
        chat.PartTemplates["approval"] = part =>
        {
            ActionCard card = new() { Title = "Order " + part.Data, Description = "24 x Outback Lager, $360.00", Size = new Size(330, 76) };
            card.Actions.Add(new CardAction { Text = "Approve" });
            card.Actions.Add(new CardAction { Text = "Decline" });
            return card;
        };
        if (fill)
        {
            DateTime day = new(2026, 12, 21, 9, 12, 0);
            chat.Messages.Add(new ChatBoxMessage(s_me, "Which beverages are running low?", ChatBoxTextFormat.PlainText) { Time = day, Status = ChatBoxMessageStatus.Read });
            chat.Messages.Add(new ChatBoxMessage(s_anna, Answer.ReplaceLineEndings("\n")) { Time = day.AddMinutes(2) });
            chat.Messages.Add(new ChatBoxMessage(s_me, "Paul, please order 24 Outback Lager.") { Time = day.AddMinutes(6), Status = ChatBoxMessageStatus.Failed });
            ChatBoxMessage last = new(paul, "Done. See [the order](https://example.com/2041).") { Time = day.AddMinutes(7) };
            last.Parts.Add(new ChatBoxPart("approval", "2041"));
            last.Parts.Add(new ChatBoxAttachmentPart("order-2041.pdf") { Length = 48213 });
            chat.Messages.Add(last);
            chat.TypingUsers.Add(s_anna);
            chat.Suggestions.Add("Thanks!");
            chat.Suggestions.Add("When will it arrive?");
            chat.Attachments.Add(new ChatBoxAttachmentPart("shelf-12.jpg") { Length = 1_843_200, Image = Shelf() });
            chat.Attachments.Add(new ChatBoxAttachmentPart("delivery-note.pdf") { Length = 96_310 });
            chat.Attachments.Add(new ChatBoxAttachmentPart("cold-storage.mp4") { Length = 48_000_000, Progress = 0.6 });
        }

        return chat;
    }

    public sealed record ChartRow(string Product, double Units);

    // A picture of two boxes on a shelf.
    private static Bitmap Shelf()
    {
        Bitmap bitmap = new(120, 90);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.FromArgb(0xDC, 0xE6, 0xEF));
        using SolidBrush large = new(Color.FromArgb(0xC8, 0x94, 0x5A)), small = new(Color.FromArgb(0xE0, 0xB4, 0x7C)), tape = new(Color.FromArgb(0xF3, 0xE3, 0xC8)), board = new(Color.FromArgb(0x5B, 0x6B, 0x7F));
        g.FillRectangle(large, 14, 22, 56, 52);
        g.FillRectangle(tape, 14, 40, 56, 9);
        g.FillRectangle(small, 74, 44, 34, 30);
        g.FillRectangle(board, 0, 74, 120, 8);
        return bitmap;
    }

    private static byte[] Encode(Image image, ImageFormat format)
    {
        using MemoryStream stream = new();
        image.Save(stream, format);
        return stream.ToArray();
    }

    private static string TempFile(string name, byte[] content)
    {
        string path = Path.Combine(Directory.CreateTempSubdirectory("winformsnt-chat").FullName, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    private static Form HostChat(ChatBox chat, int width = 480, int height = 400)
    {
        chat.Bounds = new Rectangle(0, 0, width, height);
        return Host(new Size(width, height), chat);
    }

    private static ChatBoxAttachmentChip Chip(ChatBox chat, int index) => chat.ChipOf(chat.Attachments[index])!;

    private static ChatBoxButton Button(ChatBox chat, string tool) => chat.ToolButton(chat.Tools[tool])!;

    private static void ClickOn(ChatBox chat, ChatBoxMessage message, string kind, object item)
    {
        ChatBoxMessageList list = chat.List;
        Rectangle bounds = list.ToClient(list.Parts.Find(new ChatBoxMessageList.RowPart(message, kind, item))!.Bounds);
        ClickAt(chat.FindForm()!, InWindow(list, new Point(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2))));
    }

    private static void Fill(ChatBox chat, int count)
    {
        for (int i = 0; i < count; i++)
        {
            chat.Messages.Add(new ChatBoxMessage(i % 3 == 0 ? s_me : s_anna, $"Message {i}\n\nwith a **second** paragraph.") { Id = "m" + i, Time = new DateTime(2026, 12, 21, 9, 0, 0).AddMinutes(i) });
        }
    }

    [Fact]
    public void AddButtonOpensTheFileDialog()
    {
        HeadlessDevice device = new();
        Platform.Device = device;
        ChatBox chat = CreateEmpty();
        using Form form = HostChat(chat);
        Assert.False(chat.AttachButton.Visible || chat.AllowDrop);
        chat.CanAttach = true;
        chat.AllowedExtensions = ["pdf", ".PNG"];
        DoEvents();
        Assert.True(chat.AttachButton.Visible);
        Assert.Equal("Attach files", chat.AttachButton.AccessibilityObject.Name);
        string pdf = TempFile("order.pdf", new byte[2048]), png = TempFile("shelf.png", Encode(Shelf(), ImageFormat.Png));
        device.FilePicker.OpenHandler = _ => Task.FromResult<IReadOnlyList<FileResult>?>([new FileResult(pdf), new FileResult(png)]);
        List<string> added = [];
        chat.AttachmentAdding += (s, e) => added.Add(e.Source + " " + e.Attachment.Name + " " + e.Cancel + " " + chat.Attachments.Count);
        ClickOn(chat.AttachButton);
        WaitFor(() => chat.Attachments.Count == 2 && chat.Attachments[1].Image is not null, "attached");
        Assert.True(device.FilePicker.OpenRequests[0].Multiple);
        Assert.Equal(["application/pdf", "image/png"], device.FilePicker.OpenRequests[0].ContentTypes);
        Assert.Equal(["Picker order.pdf False 0", "Picker shelf.png False 1"], added);
        Assert.Equal(2048L, chat.Attachments[0].Length);
        Assert.Equal(pdf, chat.Attachments[0].Source);
        using (Stream content = chat.Attachments[0].OpenRead())
        {
            Assert.Equal(2048L, content.Length);
        }

        Assert.Equal(120, chat.Attachments[1].Image.Width);
        Assert.True(!Chip(chat, 0).ShowsPicture && Chip(chat, 1).ShowsPicture);
        Assert.True(chat.Input.Focused);

        device.FilePicker.OpenHandler = _ => Task.FromResult<IReadOnlyList<FileResult>?>(null);
        ClickOn(chat.AttachButton);
        Assert.Equal(2, chat.Attachments.Count);
        chat.IsReadOnly = true;
        DoEvents();
        Assert.False(chat.AttachButton.Visible);
    }

    [Fact]
    public void DroppedFilesAreAttached()
    {
        ChatBox chat = CreateEmpty();
        chat.AllowedExtensions = [".pdf"];
        using Form form = HostChat(chat);
        string pdf = TempFile("a.pdf", new byte[10]), exe = TempFile("b.exe", new byte[10]);
        IPlatformDropTarget target = chat.NTTopLevel!;
        Point input = Center(chat.Input), list = Center(chat.List);
        DragDropEffects Over(Point p) => target.OnDragOver(p, new PlatformDataContent { Files = [pdf] }, 0, DragDropEffects.Copy);
        DragDropEffects Drop(Point p, params string[] files)
        {
            DragDropEffects effect = target.OnDragDrop(p, new PlatformDataContent { Files = files }, 0, DragDropEffects.Copy);
            DoEvents();
            return effect;
        }

        Assert.Equal(DragDropEffects.None, Over(list));
        target.OnDragLeave();
        chat.CanAttach = true;
        List<string> refused = [];
        chat.AttachmentAdding += (s, e) =>
        {
            Assert.Equal(ChatBoxAttachmentSource.Drop, e.Source);
            if (e.Cancel)
            {
                refused.Add(e.Attachment.Name);
            }
        };
        Assert.Equal(DragDropEffects.Copy, Over(list));
        Assert.Equal(DragDropEffects.Copy, Over(input));
        DoEvents();
        Assert.True(chat.ShowsDropHint);
        Snapshot(form, "modern-chatbox.drop");
        Assert.Equal(DragDropEffects.Copy, Over(input));
        Assert.True(chat.ShowsDropHint);
        target.OnDragLeave();
        DoEvents();
        Assert.False(chat.ShowsDropHint);
        Assert.Equal(DragDropEffects.Copy, Drop(input, pdf, exe, Path.GetDirectoryName(pdf)!));
        Assert.False(chat.ShowsDropHint);
        Assert.Equal("a.pdf", chat.Attachments.Single().Name);
        Assert.Equal(["b.exe"], refused);
        Assert.Equal(string.Empty, chat.InputText);
        ((IPlatformWindowSink)WindowOf(form).Sink).OnFilesDropped(list, [pdf]);
        DoEvents();
        Assert.Equal(2, chat.Attachments.Count);
    }

    [Fact]
    public void PastedPicturesAndFilesAreAttached()
    {
        ChatBox chat = CreateEmpty();
        using Form form = HostChat(chat);
        HeadlessWindow window = WindowOf(form);
        chat.FocusInput();
        Clipboard.SetImage(Shelf());
        window.KeyPress(Keys.Control | Keys.V);
        Assert.Empty(chat.Attachments);
        chat.CanAttach = true;
        window.KeyPress(Keys.Control | Keys.V);
        WaitFor(() => chat.Attachments.Count == 1 && chat.Attachments[0].Image is not null, "a pasted picture");
        Assert.Equal("Pasted image.png", chat.Attachments[0].Name);
        using (Stream content = chat.Attachments[0].OpenRead())
        {
            Assert.Equal(0x89, content.ReadByte());
        }

        Clipboard.SetFileDropList([TempFile("a.pdf", new byte[10])]);
        window.KeyPress(Keys.Control | Keys.V);
        Assert.Equal("a.pdf", chat.Attachments[1].Name);

        // Text with a picture of it, as a spreadsheet copies: the text.
        DataObject both = new();
        both.SetText("A1");
        both.SetImage(Shelf());
        Clipboard.SetDataObject(both);
        window.KeyPress(Keys.Control | Keys.V);
        Assert.Equal(2, chat.Attachments.Count);
        Assert.Equal("A1", chat.InputText);
        Clipboard.Clear();
    }

    [Fact]
    public void ProgressAndErrorsOfAttachments()
    {
        ChatBox chat = CreateEmpty();
        chat.CanAttach = true;
        chat.InputText = "See the file";
        using Form form = HostChat(chat);
        ChatBoxAttachmentPart file = ChatBoxAttachmentPart.FromBytes("a.pdf", new byte[3000]);
        file.Progress = 0;
        chat.Attachments.Add(file);
        DoEvents();
        ChatBoxAttachmentChip chip = Chip(chat, 0);
        Assert.False(chat.SendButton.Enabled);
        Assert.Null(chat.Send());
        Assert.Single(chat.Attachments);
        Task writing = Task.Run(() =>
        {
            for (int i = 1; i <= 10; i++)
            {
                file.Progress = i / 10.0;
            }
        });
        WaitFor(() => writing.IsCompleted, "written");
        Assert.Same(chip, Chip(chat, 0));
        Assert.True(chat.SendButton.Enabled);
        file.Error = "Too large";
        DoEvents();
        Assert.Equal("Too large", chip.Detail);
        Assert.False(chat.SendButton.Enabled);
        file.Error = null;
        DoEvents();
        Assert.Equal(ChatBoxMessageList.SizeText(3000), chip.Detail);
        Assert.Single(chat.Send().Parts.OfType<ChatBoxAttachmentPart>());
        Assert.Empty(chat.Attachments);
        file.Error = "Refused by the server";
        DoEvents();
        Assert.Throws<InvalidOperationException>(() => new ChatBoxAttachmentPart("x").OpenRead());
        file.Progress = 7;
        Assert.Equal(1.0, file.Progress);
    }

    [Fact]
    public void PicturesOfCamerasAreUpright()
    {
        byte[] jpeg = Encode(Shelf(), ImageFormat.Jpeg);

        // An EXIF segment with one entry: orientation 6, big-endian.
        byte[] exif = [0xFF, 0xE1, 0, 34, .. "Exif\0\0MM"u8, 0, 42, 0, 0, 0, 8, 0, 1, 1, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, 0, 0, 0, 0];
        byte[] turned = [.. jpeg[..2], .. exif, .. jpeg[2..]];
        Assert.Equal(new Size(120, 90), ChatBoxThumbnail.Load(ChatBoxAttachmentPart.FromBytes("a.jpg", jpeg)).Size);
        Assert.Equal(new Size(90, 120), ChatBoxThumbnail.Load(ChatBoxAttachmentPart.FromBytes("a.jpg", turned)).Size);
        Assert.Null(ChatBoxThumbnail.Load(ChatBoxAttachmentPart.FromBytes("a.jpg", [1, 2, 3])));
        for (int i = 0; i < turned.Length && i < 60; i++)
        {
            ChatBoxThumbnail.JpegRotation(turned.AsSpan(0, i));
        }
    }

    [Fact]
    public void EnterSendsAndShiftEnterStartsALine()
    {
        ChatBox chat = CreateEmpty();
        using Form form = HostChat(chat);
        HeadlessWindow window = WindowOf(form);
        List<string> log = [];
        int changes = 0;
        chat.MessageSending += (s, e) => log.Add("sending " + chat.Messages.Count);
        chat.MessageSent += (s, e) => log.Add("sent " + chat.Messages.Count);
        chat.InputTextChanged += (s, e) => changes++;
        Assert.False(chat.SendButton.Enabled);
        Assert.True(chat.FocusInput());
        int height = chat.Input.Height;
        window.Type("Hello");
        Assert.Equal(5, changes);
        window.KeyPress(Keys.Shift | Keys.Enter);
        window.Type("*there*");
        DoEvents();
        Assert.Equal("Hello\n*there*", chat.InputText);
        Assert.True(chat.Input.Height >= height * 2);
        Assert.True(chat.SendButton.Enabled);
        window.KeyPress(Keys.Enter);
        DoEvents();
        Assert.Single(chat.Messages);
        Assert.Equal(string.Empty, chat.InputText);
        Assert.Equal(string.Empty, chat.Input.Text);
        Assert.Equal("me", chat.Messages[0].Sender.Id);

        // What the user writes is plain text: the stars stay.
        Assert.Equal("Hello\n*there*", chat.GetPlainText(chat.Messages[0]));
        Assert.Equal(["sending 0", "sent 1"], log);
        window.KeyPress(Keys.Enter);
        window.Type("   ");
        window.KeyPress(Keys.Enter);
        Assert.Single(chat.Messages);

        chat.InputText = string.Empty;
        chat.SendOnEnter = false;
        window.Type("a");
        window.KeyPress(Keys.Enter);
        window.Type("b");
        Assert.Equal("a\nb", chat.InputText);
        window.KeyPress(Keys.Control | Keys.Enter);
        Assert.Equal(2, chat.Messages.Count);
    }

    [Fact]
    public void LongTextScrollsInTheInput()
    {
        ChatBox chat = CreateEmpty();
        using Form form = HostChat(chat, 480, 420);
        HeadlessWindow window = WindowOf(form);
        chat.FocusInput();
        for (int i = 0; i < 30; i++)
        {
            window.Type("line");
            window.KeyPress(Keys.Shift | Keys.Enter);
        }

        DoEvents();
        Assert.True(chat.Input.Focused);
        Assert.InRange(chat.Input.Height, 80, 160);
        Assert.Equal(ScrollBars.Vertical, chat.Input.ScrollBars);
        Assert.Equal(30, chat.InputText.Count(c => c == '\n'));
        Assert.True(chat.Input.Bottom < chat.SendButton.Bottom && chat.SendButton.Bottom < chat.Height && chat.List.Height > 100);
        Snapshot(form, "modern-chatbox.long");
        chat.InputText = "x";
        DoEvents();
        Assert.Equal(ScrollBars.None, chat.Input.ScrollBars);
        Assert.True(chat.Input.Focused);
    }

    [Fact]
    public void SendingCanBeChangedOrCanceled()
    {
        ChatBox chat = CreateEmpty();
        chat.InputFormat = ChatBoxTextFormat.Markdown;
        using Form form = HostChat(chat);
        bool cancel = true;
        chat.MessageSending += (s, e) =>
        {
            e.Cancel = cancel;
            e.Message.Id = "42";
            e.Message.Status = ChatBoxMessageStatus.Sending;
        };
        chat.InputText = "Order **24**";
        ClickOn(chat.SendButton);
        Assert.Empty(chat.Messages);
        Assert.Equal("Order **24**", chat.InputText);
        cancel = false;
        ClickOn(chat.SendButton);
        Assert.Equal("42", chat.Messages.Single().Id);
        Assert.Equal("Order 24", chat.GetPlainText(chat.Messages[0]));
        Assert.Equal(ChatBoxMessageStatus.Sending, chat.Messages[0].Status);
        Assert.True(chat.Input.Focused);
    }

    [Fact]
    public void BusyShowsAStopButton()
    {
        ChatBox chat = CreateEmpty();
        chat.IsBusy = true;
        using Form form = HostChat(chat);
        int stops = 0;
        chat.StopClick += (s, e) => { stops++; chat.IsBusy = false; };
        chat.InputText = "Next";
        Assert.Null(chat.Send());
        chat.FocusInput();
        WindowOf(form).KeyPress(Keys.Enter);
        Assert.Empty(chat.Messages);
        Assert.Equal("Next", chat.InputText);
        Assert.Equal("Stop", chat.SendButton.AccessibilityObject.Name);
        ClickOn(chat.SendButton);
        Assert.Equal(1, stops);
        Assert.Equal("Send", chat.SendButton.AccessibilityObject.Name);
        Assert.Empty(chat.Messages);
        Assert.NotNull(chat.Send());
    }

    [Fact]
    public void ToolsInTheHeaderAndTheInput()
    {
        ChatBox chat = Create();
        ChatBoxTool more = new("More") { Kind = ChatBoxToolKind.Menu, Placement = ChatBoxToolPlacement.Header, Items = { new ChatBoxTool("Import & export"), new ChatBoxTool("Mute") { Kind = ChatBoxToolKind.Toggle } } };
        chat.Tools.Add(more);
        chat.Tools.Insert(1, new ChatBoxTool("Translate") { Icon = Copy });
        using Form form = HostChat(chat, 520, 700);
        List<string> clicks = [];
        chat.ToolClick += (s, e) => clicks.Add(e.Tool.Name + (e.Message is null ? string.Empty : "!"));
        ClickOn(Button(chat, "New conversation"));
        ClickOn(Button(chat, "Translate"));
        ClickOn(Button(chat, "Urgent"));
        Assert.Equal(["New conversation", "Translate", "Urgent"], clicks);
        Assert.True(chat.Tools["Urgent"].IsChecked);
        Assert.True(Button(chat, "Urgent").AccessibilityObject.State.HasFlag(AccessibleStates.Checked));

        // A button stays while its tool changes.
        ChatBoxButton translate = Button(chat, "Translate");
        chat.Tools["Translate"].IsEnabled = false;
        chat.Tools["Urgent"].IsChecked = false;
        Assert.Same(translate, Button(chat, "Translate"));
        Assert.False(translate.Enabled);
        Assert.False(Button(chat, "Urgent").IsChecked);
        chat.Tools["Urgent"].IsVisible = false;
        Assert.Null(chat.ToolButton(chat.Tools["Urgent"]));

        clicks.Clear();
        ClickOn(Button(chat, "More"));
        Assert.True(chat.ToolMenu.Visible);
        Assert.Equal("Import && export", chat.ToolMenu.Items[0].Text);
        chat.ToolMenu.Items[0].PerformClick();
        chat.ToolMenu.Items[1].PerformClick();
        chat.ToolMenu.Close();
        Assert.Equal(["Import & export", "Mute"], clicks);
        Assert.True(more.Items[1].IsChecked);
    }

    [Fact]
    public void ToolsUnderMessages()
    {
        ChatBox chat = Create();
        chat.Tools.Add(new ChatBoxTool("Order") { Kind = ChatBoxToolKind.Menu, Placement = ChatBoxToolPlacement.Message, Items = { new ChatBoxTool("Again"), new ChatBoxTool("Watch") { Kind = ChatBoxToolKind.Toggle } } });
        using Form form = HostChat(chat, 520, 780);
        List<(ChatBoxTool Tool, ChatBoxMessage Message)> clicks = [];
        chat.ToolClick += (s, e) => clicks.Add((e.Tool, e.Message));
        ChatBoxMessage last = chat.Messages[3];
        ClickOn(chat, last, "tool", chat.Tools["Copy"]);
        ClickOn(chat, last, "tool", chat.Tools["Pin"]);
        Assert.Equal(2, clicks.Count);
        Assert.All(clicks, c => Assert.Same(last, c.Message));
        Assert.Equal("Pin", last.CheckedTools.Single());
        Assert.Empty(chat.Messages[1].CheckedTools);
        Assert.False(chat.Tools["Pin"].IsChecked);
        ClickOn(chat, last, "tool", chat.Tools["Pin"]);
        Assert.Empty(last.CheckedTools);

        // The user's own messages have none.
        Assert.Null(chat.List.Parts.Find(new ChatBoxMessageList.RowPart(chat.Messages[2], "tool", chat.Tools["Copy"])));

        ClickOn(chat, last, "tool", chat.Tools["Order"]);
        Assert.False(((ToolStripMenuItem)chat.ToolMenu.Items[1]).Checked);
        chat.ToolMenu.Items[1].PerformClick();
        chat.ToolMenu.Close();
        Assert.Equal("Watch", last.CheckedTools.Single());
        ClickOn(chat, last, "tool", chat.Tools["Order"]);
        Assert.True(((ToolStripMenuItem)chat.ToolMenu.Items[1]).Checked);
        chat.ToolMenu.Close();
    }

    [Fact]
    public void SuggestionsAndAttachments()
    {
        ChatBox chat = CreateEmpty();
        chat.Suggestions.Add("Yes & please");
        chat.Suggestions.Add("No");
        chat.InputText = "draft";
        using Form form = HostChat(chat);
        ClickOn(chat.SuggestionButtons[0]);
        Assert.Equal("Yes & please", chat.Messages.Single().Text);
        Assert.Equal("draft", chat.InputText);
        chat.MessageSent += (s, e) => chat.Suggestions.Clear();
        ClickOn(chat.SuggestionButtons[1]);
        Assert.Empty(chat.SuggestionButtons);

        chat.InputText = string.Empty;
        ChatBoxAttachmentPart a = new("a.pdf") { Length = 2048 };
        chat.Attachments.Add(a);
        chat.Attachments.Add(new ChatBoxAttachmentPart("b.pdf"));
        DoEvents();
        ClickOn(Chip(chat, 1).RemoveButton);
        Assert.Equal("a.pdf", chat.Attachments.Single().Name);
        ClickOn(chat.SendButton);
        Assert.Equal(3, chat.Messages.Count);
        Assert.Empty(chat.Attachments);
        ChatBoxMessage sent = chat.Messages[2];
        Assert.Same(a, sent.Parts.Single());
        ChatBoxAttachmentEventArgs? clicked = null;
        chat.AttachmentClick += (s, e) => clicked = e;
        ClickOn(chat, sent, "attachment", a);
        Assert.Same(a, clicked?.Attachment);
        Assert.Same(sent, clicked!.Message);
    }

    [Fact]
    public void TextArrivesFromOtherThreadsAndTheEndIsFollowed()
    {
        ChatBox chat = CreateEmpty();
        Fill(chat, 20);
        using Form form = HostChat(chat, 480, 420);
        ChatBoxMessageList list = chat.List;
        WorkflowScrollBar bar = list.ScrollBar;
        Assert.True(bar.MaxValue > 300);
        Assert.Equal(bar.MaxValue, bar.Value);
        ChatBoxMessage message = chat.Messages.Add(s_anna);
        int before = bar.MaxValue;
        Task Write(int count) => Task.Run(() => Parallel.For(0, count, i => message.AppendText("- **line** of text\n")));
        Task writing = Write(40);
        WaitFor(() => writing.IsCompleted, "written");
        Assert.Equal(40, message.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Single(message.Parts);
        Assert.True(bar.MaxValue > before + 200);
        Assert.Equal(bar.MaxValue, bar.Value);

        // Someone who reads further up is left there.
        Point at = Center(list);
        WindowOf(form).Wheel(at.X, at.Y, 360);
        DoEvents();
        int reading = bar.Value;
        Assert.True(reading < bar.MaxValue - 20);
        writing = Write(20);
        WaitFor(() => writing.IsCompleted, "written");
        Assert.Equal(reading, bar.Value);
        chat.Messages.Add(s_anna, "New");
        DoEvents();
        Assert.Equal(reading, bar.Value);

        // What the user sends is always shown.
        chat.Send("Mine");
        DoEvents();
        Assert.Equal(bar.MaxValue, bar.Value);
        chat.ScrollIntoView(chat.Messages[0]);
        DoEvents();
        Assert.True(bar.Value < 40);
        chat.ScrollToEnd();
        DoEvents();
        Assert.Equal(bar.MaxValue, bar.Value);

        // The end stays in view when the chat gets smaller.
        chat.Height = 300;
        DoEvents();
        Assert.Equal(bar.MaxValue, bar.Value);
    }

    [Fact]
    public void OlderMessagesKeepThePlace()
    {
        ChatBox chat = CreateEmpty();
        Fill(chat, 20);
        using Form form = HostChat(chat, 480, 420);
        ChatBoxMessageList list = chat.List;
        int asked = 0, topBefore = 0;
        ChatBoxMessage first = chat.Messages[0];
        int TopOf(ChatBoxMessage m) => list.AccessibilityObject.GetChild(chat.Messages.IndexOf(m))!.Bounds.Top;
        chat.LoadOlder += (s, e) =>
        {
            asked++;
            topBefore = TopOf(first);
            chat.Messages.InsertOlder(Enumerable.Range(0, 10).Select(i => new ChatBoxMessage(s_anna, "Older " + i) { Time = first.Time.AddMinutes(i - 10) }));
        };
        Point at = Center(list);
        for (int i = 0; i < 80 && asked == 0; i++)
        {
            WindowOf(form).Wheel(at.X, at.Y, 600);
            DoEvents();
        }

        DoEvents();
        Assert.Equal(1, asked);
        Assert.Equal(30, chat.Messages.Count);
        Assert.Equal("Older 0", chat.Messages[0].Text);

        // The heading of the day goes to the oldest message.
        Assert.InRange(TopOf(first), topBefore - 41, topBefore + 41);
        Assert.True(list.ScrollBar.Value > 200);
    }

    [Fact]
    public void ControlsOfTheApplication()
    {
        ChatBox chat = CreateEmpty();
        int approved = 0;
        chat.PartTemplates["approval"] = part =>
        {
            Button button = new() { Text = "Approve " + part.Data, Size = new Size(120, 32) };
            button.Click += (s, e) => approved++;
            return button;
        };
        chat.BlockTemplates["chart"] = block => new Panel { Height = 50, Tag = block.Text, Dock = DockStyle.Top };
        ChatBoxMessage message = new(s_anna, "Please check:\n\n```chart\n1 2 3\n```");
        ChatBoxPart approval = new("approval", 2041);
        message.Parts.Add(approval);
        message.Parts.Add(new ChatBoxPart("unknown"));
        chat.Messages.Add(message);
        using Form form = HostChat(chat, 480, 420);
        ChatBoxMessageList list = chat.List;
        Assert.Equal(2, list.Hosted.Count);
        Button approve = list.Hosted.OfType<Button>().Single();
        Panel chart = list.Hosted.OfType<Panel>().Single();
        Assert.Equal("1 2 3", ((string)chart.Tag!).Trim());
        ClickOn(approve);
        Assert.Equal(1, approved);

        // They stay while the message changes, and go with it.
        message.Parts.Add(new ChatBoxTextPart("Thanks"));
        DoEvents();
        Assert.True(list.Hosted.Contains(approve) && list.Hosted.Contains(chart));
        message.Parts.Remove(approval);
        DoEvents();
        Assert.True(!list.Hosted.Contains(approve) && approve.IsDisposed);
        chat.Messages.Clear();
        DoEvents();
        Assert.Empty(list.Hosted);
    }

    [Fact]
    public void HeaderInputAndEmptyViewCanBeReplaced()
    {
        ChatBox chat = CreateEmpty();
        Label header = new() { Text = "Own header", Height = 40 }, empty = new() { Text = "Ask us", AutoSize = true };
        Button record = new() { Text = "Record", Height = 44 };
        chat.Header = header;
        chat.EmptyView = empty;
        chat.InputArea = record;
        using Form form = HostChat(chat);
        Assert.True(header.Visible && empty.Visible && record.Visible);
        Assert.Equal(new Rectangle(1, 1, 478, 40), header.Bounds);
        Assert.Equal(new Rectangle(1, 355, 478, 44), record.Bounds);
        Assert.InRange(Center(empty).X, 239, 241);
        Assert.False(chat.Input.Visible || chat.SendButton.Visible);
        Assert.Throws<ArgumentException>(() => chat.EmptyView = header);
        header.Height = 60;
        Assert.Equal(61, chat.List.Top);
        chat.Send("From the application");
        DoEvents();
        Assert.False(empty.Visible);
        chat.Header = null;
        chat.InputArea = null;
        Assert.False(chat.Controls.Contains(header));
        chat.Title = "Warehouse";
        DoEvents();
        Assert.True(chat.Input.Visible && chat.List.Top >= 57);
        chat.IsReadOnly = true;
        DoEvents();
        Assert.False(chat.Input.Visible);
        Assert.True(chat.List.Bottom > chat.Height - 8);
        header.Dispose();
        record.Dispose();
    }

    [Fact]
    public void SavesAndLoadsJson()
    {
        ChatBox chat = Create();
        chat.Messages[1].Id = "a1";
        chat.Messages[3].CheckedTools.Add("Pin");
        chat.Messages[3].Parts.Add(new ChatBoxPart("order", new Dictionary<string, int> { ["amount"] = 24 }));
        chat.Messages.Add(new ChatBoxMessage(null, "<b>System</b>", ChatBoxTextFormat.Html));
        string json = chat.Messages.ToJson();
        ChatBoxMessageCollection loaded = [];
        loaded.LoadJson(json);
        Assert.Equal(json, loaded.ToJson());
        Assert.Equal(5, loaded.Count);
        Assert.Equal("a1", loaded[1].Id);
        Assert.Equal("Anna Weber", loaded[1].Sender.Name);
        Assert.Equal(chat.Messages[1].Time, loaded[1].Time);
        Assert.Equal(ChatBoxMessageStatus.Failed, loaded[2].Status);
        Assert.Equal("Pin", loaded[3].CheckedTools.Single());
        Assert.Equal(48213L, loaded[3].Parts.OfType<ChatBoxAttachmentPart>().Single().Length);
        Assert.Equal(24, loaded[3].Parts.Last().GetData<Dictionary<string, int>>()["amount"]);
        Assert.Null(loaded[4].Sender);
        Assert.Equal(ChatBoxTextFormat.Html, ((ChatBoxTextPart)loaded[4].Parts[0]).Format);
        chat.Messages = loaded;
        using Form form = HostChat(chat, 520, 700);
        Assert.Equal("System", chat.GetPlainText(loaded[4]));
        Assert.ThrowsAny<JsonException>(() => loaded.LoadJson("{}"));
        Assert.ThrowsAny<JsonException>(() => loaded.LoadJson("not json"));
        Assert.Equal(5, loaded.Count);
        chat.Messages = null!;
        Assert.Empty(chat.Messages);
    }

    [Fact]
    public void LinksImagesAndTheKeyboard()
    {
        ChatBox chat = Create();
        List<string> sources = [];
        chat.ImageLoading += (s, e) => sources.Add(e.Source);
        chat.Messages.Add(s_anna, "![Door](door.png) and [the log](https://example.com/log)");
        using Form form = HostChat(chat, 520, 780);
        HeadlessWindow window = WindowOf(form);
        Assert.Equal(["door.png"], sources);
        string? url = null;
        chat.LinkClick += (s, e) => url = e.Url;
        chat.FocusInput();
        for (int i = 0; i < 12 && !chat.List.Focused; i++)
        {
            window.KeyPress(Keys.Shift | Keys.Tab);
        }

        Assert.True(chat.List.Focused);
        for (int i = 0; i < 30 && url is null; i++)
        {
            window.KeyPress(Keys.Enter);
            window.KeyPress(Keys.Shift | Keys.Tab);
            DoEvents();
        }

        Assert.NotNull(url);
    }

    [Fact]
    public void ColorsOfTheTheme()
    {
        Application.SetTheme("windows11-light");
        ChatBox chat = CreateEmpty();
        chat.Messages.Add(s_me, "Hi");
        using Form form = HostChat(chat, 400, 300);
        int Count(string color)
        {
            DoEvents();
            int wanted = ModernTheme.Parse(color).ToArgb(), found = 0;
            Bitmap surface = WindowOf(form).Surface!;
            for (int y = 0; y < surface.Height; y++)
            {
                for (int x = 0; x < surface.Width; x++)
                {
                    found += surface.GetPixel(x, y).ToArgb() == wanted ? 1 : 0;
                }
            }

            return found;
        }

        Assert.True(Count("#E9EAFF") > 200, "bubble");
        chat.InputText = "Hi";
        Assert.True(Count("#4946EE") > 400, "send button");
        Application.SetTheme("windows11-dark");
        Assert.True(Count("#3A3D73") > 200, "dark bubble");
        Assert.True(Count("#23252B") > 20000, "dark background");
    }

    [Fact]
    public void AutomationSeesAndDrivesTheChat()
    {
        ChatBox chat = Create();
        using Form form = HostChat(chat, 520, 700);
        Assert.Equal("Warehouse", chat.AccessibilityObject.Name);
        AccessibleObject list = chat.List.AccessibilityObject;
        Assert.Equal(AccessibleRole.List, list.Role);
        Assert.Equal("Messages", list.Name);
        Assert.Equal(4, list.GetChildCount());
        AccessibleObject first = list.GetChild(0)!, last = list.GetChild(3)!;
        Assert.Equal(AccessibleRole.ListItem, first.Role);
        Assert.Equal("You, 09:12, read: Which beverages are running low?", first.Name);
        Assert.Contains(Enumerable.Range(0, last.GetChildCount()), i => last.GetChild(i)!.Name == "order-2041.pdf");

        List<string> log = [];
        chat.ToolClick += (s, e) => log.Add(e.Tool.Name);
        chat.LinkClick += (s, e) => log.Add(e.Url);
        chat.AttachmentClick += (s, e) => log.Add(e.Attachment.Name);
        chat.StopClick += (s, e) => log.Add("stop");
        Do(chat, "click_attachment", ("attachment", "order-2041.pdf"));
        Do(chat, "click_link", ("link", "the order"), ("message", "Done."));
        Do(chat, "click_tool", ("tool", "Pin"), ("message", 1));
        Do(chat, "click_tool", ("tool", "Urgent"));
        Assert.Equal(["order-2041.pdf", "https://example.com/2041", "Pin", "Urgent"], log);
        Assert.Equal("Pin", chat.Messages[1].CheckedTools.Single());
        Assert.Throws<NTAutomationException>(() => Do(chat, "send", ("text", "Not ready")));
        Do(chat, "remove_attachment", ("attachment", "cold-storage.mp4"));
        Do(chat, "attach_files", ("paths", new object[] { TempFile("list.csv", [65]) }));
        Assert.Equal(["shelf-12.jpg", "delivery-note.pdf", "list.csv"], chat.Attachments.Select(a => a.Name));
        Do(chat, "send", ("text", "From a tool\nwith two lines"));
        Assert.Equal("From a tool\nwith two lines", chat.Messages[^1].Text);
        Do(chat, "click_suggestion", ("suggestion", "Thanks!"));
        Assert.Equal("Thanks!", chat.Messages[^1].Text);
        Do(chat, "scroll_to_message", ("message", 0));
        Assert.True(chat.List.ScrollBar.Value < 40);
        chat.IsBusy = true;
        Do(chat, "stop");
        Assert.Equal("stop", log[^1]);
        AutomationDataPage data = ((IAutomationData)chat).GetData(0, 2);
        Assert.Equal(2, data.Rows.Count);
        Assert.Equal("You", data.Rows[0][0]);
        Assert.Equal("Which beverages are running low?", data.Rows[0][2]);
    }

    [Fact]
    public void ManyMessagesStayFast()
    {
        ChatBox chat = CreateEmpty();
        Fill(chat, 1000);
        var watch = Diagnostics.Stopwatch.StartNew();
        using Form form = HostChat(chat, 480, 420);
        long show = watch.ElapsedMilliseconds;
        ChatBoxMessage message = chat.Messages.Add(s_anna);
        DoEvents();
        watch.Restart();
        for (int i = 0; i < 50; i++)
        {
            message.AppendText("word ");
            DoEvents();
        }

        long each = watch.ElapsedMilliseconds / 50;
        Assert.True(show < 12000, $"shown in {show} ms");
        Assert.True(each < 150, $"{each} ms for each piece of text");
    }

    [Theory]
    [InlineData(RightToLeft.No, "Hello")]
    [InlineData(RightToLeft.Yes, "\u05e9\u05dc\u05d5\u05dd")]
    [InlineData(RightToLeft.Yes, "Hello")]
    public void BubblesAreAsNarrowAsTheirText(RightToLeft direction, string text)
    {
        ChatBox chat = CreateEmpty();
        chat.RightToLeft = direction;
        chat.Messages.Add(s_me, text);
        using Form form = HostChat(chat, 480, 300);
        (MarkupText shown, Point origin) = chat.List.Texts.Single();
        Assert.True(shown.Size.Width < 60, shown.Size.ToString());
        Assert.Equal(direction == RightToLeft.No, origin.X > 240);
    }

    [Fact]
    public void ThePartsLeaveNothingBehind()
    {
        ChatBoxMessageCollection messages = [];
        ChatBoxMessage message = messages.Add(s_anna, "Hi");
        using (Form form = HostChat(new ChatBox { Messages = messages }))
        {
        }

        // A disposed chat does not listen any more.
        message.AppendText(" there");
        messages.Add(s_anna, "Later");
        DoEvents();
        Assert.Equal("Hi there", message.Text);
    }

    [Fact]
    public void Snapshots()
    {
        SnapshotThemes("chatbox", new Size(536, 780), () => Create());
        SnapshotThemes("chatbox.empty", new Size(460, 320), () =>
        {
            ChatBox chat = Create(fill: false);
            chat.Attachments.Add(new ChatBoxAttachmentPart("order-2041.pdf") { Length = 48213, Error = "Larger than 25 MB" });
            chat.IsBusy = true;
            return chat;
        });
        SnapshotThemes("chatbox.rtl", new Size(460, 420), () =>
        {
            ChatBox chat = Create(fill: false);
            chat.RightToLeft = RightToLeft.Yes;
            chat.Title = "\u05de\u05d7\u05e1\u05df";
            chat.Messages.Add(new ChatBoxMessage(s_me, "\u05e9\u05dc\u05d5\u05dd") { Time = new DateTime(2026, 12, 21, 9, 0, 0) });
            ChatBoxMessage last = new(s_anna, "\u05e9\u05dc\u05d5\u05dd **\u05e2\u05d5\u05dc\u05dd**") { Time = new DateTime(2026, 12, 21, 9, 1, 0) };
            last.Parts.Add(new ChatBoxAttachmentPart("order-2041.pdf") { Length = 48213 });
            chat.Messages.Add(last);
            return chat;
        });
    }
}
