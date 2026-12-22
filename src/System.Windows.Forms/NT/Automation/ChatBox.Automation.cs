// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: the messages as a list for assistive technology: each message is an item named by its sender, time and text,
// with its links, attachments and tools below it. The controls of the application are listed as themselves.
internal sealed partial class ChatBoxMessageList
{
    internal override AccessibleRole ContentRole => AccessibleRole.List;

    internal override string ContentName => ControlText.Get("ChatBoxMessages", null);

    internal override IReadOnlyList<AccessiblePart> GetAccessibleParts()
    {
        EnsureLayout();
        ILookup<object?, WorkflowParts.Part> parts = _parts.Parts.ToLookup(p => p.Key switch
        {
            TextPart text => text.Text.Tag,
            RowPart row => (object?)row.Message,
            _ => null,
        });
        return
        [
            .. _rows.Select(row => new AccessiblePart(AccessibleRole.ListItem, Describe(row), new Rectangle(_left, row.Top, _column, row.Height))
            {
                State = AccessibleStates.ReadOnly,
                Children = [.. parts[row.Message].Select(DescribePart).OfType<AccessiblePart>(), .. HostedParts(row.Parts.SelectMany(p => p.Element is { } e ? [e] : p.Text?.HostedControls ?? []))],
            }),
        ];
    }

    internal override AccessiblePart? DescribePart(WorkflowParts.Part part)
    {
        if (part.Key is RowPart { Item: ChatBoxTool tool } row)
        {
            bool toggle = tool.Kind == ChatBoxToolKind.Toggle;
            AccessiblePart described = PartOf(part, toggle ? AccessibleRole.CheckButton : tool.Kind == ChatBoxToolKind.Menu ? AccessibleRole.ButtonMenu : AccessibleRole.PushButton, tool.Text);
            return toggle && row.Message.CheckedTools.Contains(tool.Name) ? described with { State = described.State | AccessibleStates.Checked } : described;
        }

        return part.Key is RowPart { Item: ChatBoxAttachmentPart file } ? PartOf(part, AccessibleRole.Link, file.Name) : base.DescribePart(part);
    }

    private string Describe(Row row) => string.Join(", ", new[] { row.Message.Sender?.Name, row.TimeText }.Where(t => !string.IsNullOrEmpty(t))) + ": " + PlainText(row);

    // A screen reader says what others wrote. A message that is still empty is read when the user gets to it.
    private void Announce(ChatBoxMessage message)
    {
        if (!IsOwn(message) && IsHandleCreated && message.Text.Length > 0)
        {
            AccessibilityObject.RaiseAutomationNotification(AutomationNotificationKind.ItemAdded, AutomationNotificationProcessing.All, message.Sender?.Name + ": " + PlainText(message));
        }
    }

    /// <summary>A real click on a link, an attachment or a tool of a message.</summary>
    internal object ClickLinkOf(ChatBoxMessage message, object what)
    {
        EnsureLayout();
        MarkupText[] texts = [.. _rowOf[message].Parts.Select(p => p.Text).OfType<MarkupText>().Where(t => t.Links.Count > 0)];
        string? wanted = Convert.ToString(what, CultureInfo.InvariantCulture);
        return texts.Length == 0
            ? throw new NTAutomationException("the message has no links")
            : ClickLink(texts.FirstOrDefault(t => t.Links.Any(l => l.Text == wanted || l.Url == wanted)) ?? texts[0], what);
    }

    internal object ClickItemOf(ChatBoxMessage message, object item, string what)
        => ClickPart(new RowPart(message, item is ChatBoxTool ? "tool" : "attachment", item), what);
}

// WinForms-NT: what automation can do with a chat and read from it (docs/MCP.md, "Actions", "Reading data"). Everything goes
// through the input the user has: typing, and real clicks.
public partial class ChatBox : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_messageParameter = NTAutomation.Parameter("message", typeof(object), "The message: its index (from 0, negative from the end) or a part of its text. The last one when left out.", required: false);

    private static readonly NTAutomationActions s_chatActions = new(
        NTAutomationActions.Action<ChatBox>("send", "Types a message in the input and sends it with a real click on the send button (MessageSending, MessageSent).",
            [NTAutomation.Parameter("text", typeof(string), "The text of the message.")], (c, a) =>
        {
            string text = NTAutomation.RequiredText(a, "text");
            if (!c._input.Visible)
            {
                throw new NTAutomationException("the chat has no input (IsReadOnly, or an InputArea of the application)");
            }

            if (!c.AttachmentsReady)
            {
                throw new NTAutomationException("an attachment is not ready (Progress) or has an error");
            }

            if (c.IsBusy)
            {
                throw new NTAutomationException("the chat is busy (IsBusy): nothing can be sent before it is done or stopped");
            }

            // The lines of the text without Enter, which can send.
            c._input.Focus();
            c.InputText = string.Empty;
            string[] lines = text.ReplaceLineEndings("\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    c._input.SelectedText = "\r\n";
                }

                NTAutomation.Type(c._input, lines[i]);
            }

            int before = c.Messages.Count;
            c.ClickButton(c._send);
            return new Dictionary<string, object?> { ["sent"] = c.Messages.Count > before, ["messages"] = c.Messages.Count };
        }),
        NTAutomationActions.Action<ChatBox>("attach_files", "Attaches local files to the next message as a drop of them does (AttachmentAdding, which can refuse them).",
            [NTAutomation.Parameter("paths", typeof(string[]), "The full paths of the files.")], (c, a) =>
        {
            if (!c.AcceptsFiles)
            {
                throw new NTAutomationException("the chat takes no files (CanAttach, IsReadOnly)");
            }

            string[] paths = [.. NTAutomation.List(a, "paths").Select(p => Convert.ToString(p, CultureInfo.InvariantCulture)).OfType<string>().Where(p => p.Length > 0)];
            return paths.Length == 0
                ? throw new NTAutomationException("no file paths were given")
                : new Dictionary<string, object?> { ["added"] = c.AttachFiles(paths, ChatBoxAttachmentSource.Drop), ["attachments"] = c.Attachments.Count };
        }),
        NTAutomationActions.Action<ChatBox>("remove_attachment", "A real click on the remove button of a file of the next message.",
            [NTAutomation.Parameter("attachment", typeof(object), "The file: its index or its name.")], (c, a) =>
        {
            ChatBoxAttachmentPart file = c.Attachments[NTAutomation.ItemIndex(c.Attachments.Count, i => c.Attachments[i].Name, NTAutomation.Required(a, "attachment"))];
            return c.ChipOf(file) is { } chip ? c.ClickButton(chip.RemoveButton) : throw new NTAutomationException("the attachment is not shown");
        }),
        NTAutomationActions.Action<ChatBox>("stop", "A real click on the stop button (StopClick; IsBusy).", [], (c, _) =>
            c.IsBusy ? c.ClickButton(c._send) : throw new NTAutomationException("the chat is not busy")),
        NTAutomationActions.Action<ChatBox>("click_suggestion", "A real click on a suggestion, which sends it.",
            [NTAutomation.Parameter("suggestion", typeof(object), "The suggestion: its index or its text.")],
            (c, a) => c.ClickButton(c._suggestionButtons[NTAutomation.ItemIndex(c._suggestionButtons.Count, i => c._suggestionButtons[i].Text, NTAutomation.Required(a, "suggestion"))])),
        NTAutomationActions.Action<ChatBox>("click_tool", "A real click on a tool of the header, the input or a message (ToolClick).",
            [NTAutomation.Parameter("tool", typeof(object), "The tool: its index in Tools, its text or its name."), s_messageParameter], (c, a) =>
        {
            object what = NTAutomation.Required(a, "tool");
            string? wanted = Convert.ToString(what, CultureInfo.InvariantCulture);
            ChatBoxTool tool = c.Tools[NTAutomation.ItemIndex(c.Tools.Count, i => string.Equals(c.Tools[i].Name, wanted, StringComparison.OrdinalIgnoreCase) ? wanted : c.Tools[i].Text, what)];
            if (tool.Placement == ChatBoxToolPlacement.Message)
            {
                return c._list.ClickItemOf(c.MessageOf(a), tool, "the tool " + tool.Text);
            }

            return c.ToolButton(tool) is { } button ? c.ClickButton(button) : throw new NTAutomationException("the tool is not shown");
        }),
        NTAutomationActions.Action<ChatBox>("click_link", "A real click on a link in a message (LinkClick; the application decides what opens).",
            [NTAutomation.Parameter("link", typeof(object), "The link: its index in the message, its text or its address."), s_messageParameter],
            (c, a) => c._list.ClickLinkOf(c.MessageOf(a), NTAutomation.Required(a, "link"))),
        NTAutomationActions.Action<ChatBox>("click_attachment", "A real click on an attachment of a message (AttachmentClick).",
            [NTAutomation.Parameter("attachment", typeof(object), "The attachment: its index in the message or its name."), s_messageParameter], (c, a) =>
        {
            ChatBoxMessage message = c.MessageOf(a);
            ChatBoxAttachmentPart[] files = [.. message.Parts.OfType<ChatBoxAttachmentPart>()];
            ChatBoxAttachmentPart file = files[NTAutomation.ItemIndex(files.Length, i => files[i].Name, NTAutomation.Required(a, "attachment"))];
            return c._list.ClickItemOf(message, file, "the attachment " + file.Name);
        }),
        NTAutomationActions.Action<ChatBox>("scroll_to_message", "Scrolls a message into view.", [s_messageParameter], (c, a) =>
        {
            ChatBoxMessage message = c.MessageOf(a);
            c.ScrollIntoView(message);
            return new Dictionary<string, object?> { ["message"] = c.Messages.IndexOf(message) };
        }));

    private IReadOnlyDictionary<string, object?> ClickButton(ChatBoxButton button)
    {
        if (!button.Visible || !button.Enabled)
        {
            throw new NTAutomationException($"the button '{button.Text}' is {(button.Visible ? "disabled" : "not shown")}");
        }

        return NTAutomation.Click(button, button.ClientRectangle, twice: false);
    }

    private ChatBoxMessage MessageOf(IReadOnlyDictionary<string, object?> arguments)
    {
        if (Messages.Count == 0)
        {
            throw new NTAutomationException("the chat has no messages");
        }

        if (NTAutomation.Text(arguments, "message") is not { } text)
        {
            return Messages[^1];
        }

        if (int.TryParse(text, CultureInfo.InvariantCulture, out int index))
        {
            index = index < 0 ? Messages.Count + index : index;
            return index >= 0 && index < Messages.Count ? Messages[index] : throw new NTAutomationException($"there is no message {text}: the chat has {Messages.Count}");
        }

        return Messages.LastOrDefault(m => GetPlainText(m).Contains(text, StringComparison.OrdinalIgnoreCase)) ?? throw new NTAutomationException($"no message contains '{text}'");
    }

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_chatActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_chatActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        List<object?[]> shown = [.. Messages.Select(m => new object?[] { m.Sender?.Name, m.Time.ToString(TimeFormat ?? "t", CultureInfo.CurrentCulture), GetPlainText(m), m.Status.ToString() })];
        List<object?[]> values = [.. Messages.Select(m => new object?[] { m.Sender?.Id, m.Time, m.Text, m.Status.ToString() })];
        return NTAutomation.ValuesPage("chat", ["Sender", "Time", "Text", "Status"], shown, values, offset, limit, options, new Dictionary<string, object?>
        {
            ["title"] = Title,
            ["user"] = User?.Name,
            ["input"] = InputText,
            ["busy"] = IsBusy,
            ["can_attach"] = CanAttach,
            ["attachments"] = Attachments.Select(a => a.Name).ToArray(),
            ["suggestions"] = Suggestions.ToArray(),
            ["typing"] = TypingUsers.Select(u => u.Name).ToArray(),
            ["tools"] = Tools.Where(t => t.IsVisible).Select(t => t.Text).ToArray(),
        });
    }

    /// <inheritdoc/>
    protected override AccessibleObject CreateAccessibilityInstance() => new ChatBoxAccessibleObject(this);

    private sealed class ChatBoxAccessibleObject(ChatBox owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => owner.AccessibleRole is not AccessibleRole.Default and var role ? role : AccessibleRole.Grouping;

        public override string? Name { get => owner.AccessibleName ?? (owner.Title.Length > 0 ? owner.Title : ControlText.Get("ChatBoxDefaultAccessibleText", null)); set => base.Name = value; }
    }
}
