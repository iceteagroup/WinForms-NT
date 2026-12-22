// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections.Specialized;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;

namespace System.Windows.Forms
{

    /// <summary>
    /// The messages of a <see cref="ChatBox"/>: a list of rows of different heights that draws itself, follows new text
    /// at its end, and keeps its place when messages are added above.
    /// </summary>
    internal sealed partial class ChatBoxMessageList : MarkupControl
    {
        private const int Margin16 = 16;
        private const int MaxColumn = 760;
        private const int AvatarSize = 32;
        private const int AvatarGap = 10;
        private const int MessageGap = 22;
        private const int PartGap = 8;
        private const int ToolSize = 28;

        private readonly ChatBox _chat;
        private readonly List<Row> _rows = new();
        private readonly Dictionary<ChatBoxMessage, Row> _rowOf = new(ReferenceEqualityComparer.Instance);
        private MarkupLook _look;
        private MarkupLook _ownLook;
        private bool _follow = true;
        private bool _atTop = true;
        private bool _positioned;
        private (Row Row, int Offset) _anchor;
        private int _column;
        private int _left;
        private int _width;
        private int _toolsVersion;
        private int _typingTop;
        private string _typingText;

        internal ChatBoxMessageList(ChatBox chat)
        {
            _chat = chat;
            TabStop = true;
        }

        /// <summary>The list is a part of the chat, which has the texts of the application.</summary>
        protected override Size DefaultSize => new(480, 320);

        // A message with what is drawn for it. The coordinates are relative to its top.
        private sealed class Row
        {
            internal ChatBoxMessage Message { get; init; }

            internal List<PartRow> Parts { get; } = new();

            internal int Index { get; set; }

            internal int Top { get; set; }

            internal int Height { get; set; }

            internal bool IsOwn { get; set; }

            internal object LayoutKey { get; set; }

            internal string Day { get; set; }

            internal int DayTop { get; set; }

            internal Rectangle Avatar { get; set; }

            internal Rectangle Name { get; set; }

            internal Rectangle Time { get; set; }

            internal string TimeText { get; set; }

            internal int ToolsTop { get; set; }

            internal List<(ChatBoxTool Tool, Rectangle Bounds)> Tools { get; } = new();
                    }

        private sealed class PartRow
        {
            internal ChatBoxPart Part { get; init; }

            internal MarkupText Text { get; set; }

            internal Control Element { get; set; }

            internal ChatBoxPartTemplate Template { get; set; }

            internal Rectangle Bounds { get; set; }

            internal Rectangle Bubble { get; set; }

            internal string Label { get; set; }
        }

        internal readonly record struct RowPart(ChatBoxMessage Message, string Kind, object Item);

        // -----------------------------------------------------------------------------------------------------
        // Messages
        // -----------------------------------------------------------------------------------------------------

        internal void Attach(ChatBoxMessageCollection old, ChatBoxMessageCollection messages)
        {
            if (old is not null)
            {
                old.CollectionChanged -= MessagesChanged;
            }

            if (messages is not null)
            {
                messages.CollectionChanged += MessagesChanged;
            }

            _follow = true;
            _positioned = false;
            Sync();
        }

        /// <summary>The chat is gone: the messages can live longer.</summary>
        internal void Detach()
        {
            _chat.Messages.CollectionChanged -= MessagesChanged;
            foreach (Row row in _rows)
            {
                row.Message.PropertyChanged -= MessageChanged;
            }
        }

        private void MessagesChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            Sync();
            if (e.Action == NotifyCollectionChangedAction.Add && e.NewStartingIndex + e.NewItems.Count == _chat.Messages.Count)
            {
                var message = (ChatBoxMessage)e.NewItems[^1];
                if (IsOwn(message))
                {
                    // What the user sends is always shown.
                    _follow = true;
                }

                Announce(message);
            }
        }

        private void Sync()
        {
            var kept = new HashSet<ChatBoxMessage>(ReferenceEqualityComparer.Instance);
            var previous = new Dictionary<ChatBoxMessage, Row>(_rowOf, ReferenceEqualityComparer.Instance);
            _rows.Clear();
            _rowOf.Clear();
            foreach (ChatBoxMessage message in _chat.Messages)
            {
                if (!kept.Add(message))
                {
                    // The same message twice is shown once.
                    continue;
                }

                if (!previous.Remove(message, out Row row))
                {
                    row = new Row { Message = message };
                    message.PropertyChanged += MessageChanged;
                }

                row.Index = _rows.Count;
                _rows.Add(row);
                _rowOf[message] = row;
            }

            foreach (Row row in previous.Values)
            {
                row.Message.PropertyChanged -= MessageChanged;
                foreach (PartRow part in row.Parts)
                {
                    Release(part);
                }
            }

            _atTop = false;
            UpdateView();
        }

        // On any thread: the changes of a burst are shown together.
        private void MessageChanged(object sender, PropertyChangedEventArgs e) => UpdateView();

        internal void ToolsChanged()
        {
            _toolsVersion++;
            UpdateView();
        }

        /// <summary>The templates of parts changed: their elements are made again.</summary>
        internal void TemplatesChanged()
        {
            foreach (Row row in _rows)
            {
                foreach (PartRow part in row.Parts)
                {
                    Release(part);
                }

                row.Parts.Clear();
                row.LayoutKey = null;
            }

            UpdateView();
        }

        private void Release(PartRow part)
        {
            part.Text?.Release();
            if (part.Element is not null)
            {
                Unhost(part.Element);
                part.Element = null;
            }
        }

        private bool IsOwn(ChatBoxMessage message) => ChatBoxUser.Same(message.Sender, _chat.User);

        // -----------------------------------------------------------------------------------------------------
        // Layout
        // -----------------------------------------------------------------------------------------------------

        internal override bool SelectsNearestText => false;

        private protected override Color TextColor => _chat.TextColor;

        private Color MutedColor => Fade(WorkflowDraw.C("ChatBox.MutedText", "#5D6A85", "#A3AEC6"));

        private Color OwnTextColor => WorkflowDraw.C("ChatBox.OwnBubble.Text", "#1D1B5E", "#EDEEFF");

        private MarkupLook OwnLook(MarkupLook look)
        {
            Color text = Fade(OwnTextColor);
            Color bubble = WorkflowDraw.C("ChatBox.OwnBubble", "#E9EAFF", "#3A3D73");
            return look with
            {
                ForeColor = text,
                LinkColor = text,
                MutedColor = text,
                CodeBackColor = WorkflowDraw.Mix(bubble, text, 0.08f),
                TableHeaderColor = WorkflowDraw.Mix(bubble, text, 0.08f),
                BorderColor = WorkflowDraw.Mix(bubble, text, 0.25f),
                SelectionColor = WorkflowDraw.Mix(bubble, text, 0.25f),
            };
        }

        internal override IEnumerable<(MarkupText Text, Point Origin)> Texts
        {
            get
            {
                foreach (Row row in _rows)
                {
                    foreach (PartRow part in row.Parts)
                    {
                        if (part.Text is not null)
                        {
                            yield return (part.Text, new Point(part.Bounds.X, part.Bounds.Y + row.Top));
                        }
                    }
                }
            }
        }

        internal override int LayoutContent(int width)
        {
            _width = width;
            _look = CreateLook();
            _ownLook = OwnLook(_look);
            _column = Math.Max(1, Math.Min(MaxColumn, width - (2 * Margin16)));
            _left = Math.Max(Margin16, (width - _column) / 2);
            ChatBoxTool[] tools = _chat.Tools.Where(t => t.Placement == ChatBoxToolPlacement.Message && t.IsVisible).ToArray();
            DateTime day = default;
            int y = 20;
            foreach (Row row in _rows)
            {
                DateTime own = row.Message.Time.Date;
                string heading = own != day && _chat.ShowDays ? DayText(own) : null;
                day = own;
                LayoutRow(row, heading, tools);
                row.Top = y;
                y += row.Height + (row.Tools.Count > 0 ? 6 : MessageGap);
                AddRowParts(row);
            }

            _typingText = TypingText();
            if (_typingText is not null)
            {
                _typingTop = y;
                y += 20 + MessageGap;
            }

            return _rows.Count == 0 && _typingText is null ? 0 : y - MessageGap + 20;
        }

        private void LayoutRow(Row row, string heading, ChatBoxTool[] tools)
        {
            ChatBoxMessage message = row.Message;
            int version = message.Version;
            bool isOwn = IsOwn(message);
            var key = (version, isOwn, heading, _column, _width, (_look, _ownLook), _toolsVersion, (message.Sender?.Name, _chat.TimeFormat, _chat.ShowAvatars, _chat.BubbleRadius));
            bool hosted = row.Parts.Exists(p => p.Element is not null || p.Text is { HasHosted: true });
            if (!hosted && key.Equals(row.LayoutKey))
            {
                return;
            }

            row.LayoutKey = key;
            row.IsOwn = isOwn;
            row.Day = heading;
            row.Tools.Clear();
            SyncParts(row, message.Snapshot());
            int y = 0;
            if (heading is not null)
            {
                row.DayTop = 0;
                y = 18 + MessageGap;
            }

            Font font = SmallFont;
            string time = message.Time.ToString(_chat.TimeFormat ?? "t", CultureInfo.CurrentCulture);
            row.TimeText = StatusText(message.Status) is { } status ? time + ", " + status : time;
            Size timeSize = MeasureText(row.TimeText, font);
            if (isOwn)
            {
                int right = _left + _column;
                int widest = (int)(_column * 0.84);
                foreach (PartRow part in row.Parts)
                {
                    if (part.Text is not null)
                    {
                        if (part.Text.Source.Length == 0)
                        {
                            part.Bubble = Rectangle.Empty;
                            part.Bounds = new Rectangle(right, y, 0, 0);
                            continue;
                        }

                        Size size = part.Text.Layout(widest - 28, _ownLook, shrink: true);
                        part.Bubble = new Rectangle(right - size.Width - 28, y, size.Width + 28, size.Height + 18);
                        part.Bounds = new Rectangle(part.Bubble.X + 14, y + 9, size.Width, size.Height);
                        y = part.Bubble.Bottom + 6;
                    }
                    else
                    {
                        Size size = MeasurePart(part, widest);
                        part.Bounds = new Rectangle(right - size.Width, y, size.Width, size.Height);
                        y = part.Bounds.Bottom + 6;
                    }
                }

                row.Avatar = Rectangle.Empty;
                row.Name = Rectangle.Empty;
                row.Time = new Rectangle(right - timeSize.Width, y, timeSize.Width, timeSize.Height);
                row.Height = row.Time.Bottom;
                Mirror(row);
                return;
            }

            int x = _left;
            if (_chat.ShowAvatars)
            {
                row.Avatar = new Rectangle(x, y, AvatarSize, AvatarSize);
                x += AvatarSize + AvatarGap;
            }
            else
            {
                row.Avatar = Rectangle.Empty;
            }

            int width = Math.Max(1, _left + _column - x);
            Size name = MeasureText(message.Sender?.Name, NameFont);
            int nameWidth = Math.Min(name.Width, Math.Max(0, width - timeSize.Width - 8));
            row.Name = new Rectangle(x, y, nameWidth, name.Height);
            row.Time = new Rectangle(x + nameWidth + (nameWidth > 0 ? 8 : 0), y + name.Height - timeSize.Height - 1, timeSize.Width, timeSize.Height);
            y += name.Height + 5;
            foreach (PartRow part in row.Parts)
            {
                Size size;
                if (part.Text is not null)
                {
                    if (part.Text.Source.Length == 0)
                    {
                        part.Bounds = new Rectangle(x, y, 0, 0);
                        continue;
                    }

                    size = part.Text.Layout(width, _look);
                }
                else
                {
                    size = MeasurePart(part, width);
                }

                part.Bubble = Rectangle.Empty;
                part.Bounds = new Rectangle(x, y, size.Width, size.Height);
                y += size.Height + PartGap;
            }

            y = Math.Max(y - PartGap, row.Avatar.IsEmpty ? 0 : row.Avatar.Bottom);
            if (tools.Length > 0)
            {
                y += 4;
                row.ToolsTop = y;
                int at = x - 6;
                foreach (ChatBoxTool tool in tools)
                {
                    int w = ChatBoxIcon.Exists(tool.Icon) ? ToolSize : MeasureText(tool.Text, font).Width + 16;
                    row.Tools.Add((tool, new Rectangle(at, y, w, ToolSize)));
                    at += w + 2;
                }

                y += ToolSize;
            }

            row.Height = y;
            Mirror(row);
        }

        // Everything above is laid out from the left; in a right-to-left list the row is turned around.
        private void Mirror(Row row)
        {
            if (!IsMirroredText)
            {
                return;
            }

            Rectangle Flip(Rectangle r) => r.IsEmpty ? r : new Rectangle(_width - r.Right, r.Y, r.Width, r.Height);
            row.Avatar = Flip(row.Avatar);
            row.Name = Flip(row.Name);
            row.Time = Flip(row.Time);
            foreach (PartRow part in row.Parts)
            {
                part.Bounds = Flip(part.Bounds);
                part.Bubble = Flip(part.Bubble);
            }

            for (int i = 0; i < row.Tools.Count; i++)
            {
                row.Tools[i] = (row.Tools[i].Tool, Flip(row.Tools[i].Bounds));
            }
        }

        // One pixel more than measured: rounding must not cut the last character.
        private static Size MeasureText(string text, Font font)
        {
            Size size = WorkflowDraw.Measure(text, font);
            return size.Width > 0 ? size + new Size(1, 0) : size;
        }

        private Font SmallFont => ChatBox.SmallFont(Font);

        private Font NameFont => VisualPaint.Resize(Font, VisualPaint.Pixels(Font), FontStyle.Bold);

        private Font LabelFont => VisualPaint.Resize(Font, Math.Max(11, VisualPaint.Pixels(Font) - 1), FontStyle.Regular);

        private void SyncParts(Row row, ChatBoxPart[] parts)
        {
            var previous = new List<PartRow>(row.Parts);
            row.Parts.Clear();
            foreach (ChatBoxPart part in parts)
            {
                ChatBoxPartTemplate template = _chat.PartTemplates.Find(part.Type);
                MarkupTextFormat? format = template is null && part is ChatBoxTextPart text ? text.Format switch
                {
                    ChatBoxTextFormat.PlainText => MarkupTextFormat.PlainText,
                    ChatBoxTextFormat.Html => MarkupTextFormat.Html,
                    _ => MarkupTextFormat.Markdown,
                } : null;
                PartRow same = previous.Find(p => ReferenceEquals(p.Part, part) && ReferenceEquals(p.Template, template) && p.Text?.Format == format);
                if (same is not null)
                {
                    previous.Remove(same);
                }
                else
                {
                    same = new PartRow { Part = part, Template = template };
                    if (format is { } f)
                    {
                        same.Text = new MarkupText(this, f) { Tag = row.Message };
                    }
                    else if (template is not null)
                    {
                        same.Element = template.Create?.Invoke(part);
                        if (same.Element is not null)
                        {
                            Host(same.Element);
                        }
                    }
                }

                same.Text?.SetSource(((ChatBoxTextPart)part).Text);
                row.Parts.Add(same);
            }

            foreach (PartRow part in previous)
            {
                Release(part);
            }
        }

        private Size MeasurePart(PartRow part, int width)
        {
            if (part.Element is not null)
            {
                return MeasureHosted(part.Element, width);
            }

            if (part.Template is not null)
            {
                // The template shows nothing for this part.
                return default;
            }

            if (part.Part is ChatBoxAttachmentPart { Image: { } image })
            {
                double scale = Math.Min(1, Math.Min(Math.Min(width, 320) / (double)Math.Max(1, image.Width), 240 / (double)Math.Max(1, image.Height)));
                return new Size(Math.Max(16, (int)Math.Round(image.Width * scale)), Math.Max(16, (int)Math.Round(image.Height * scale)));
            }

            part.Label = part.Part is ChatBoxAttachmentPart file
                ? file.Error is { } error ? file.Name + "  " + error
                    : file.Length is long length ? file.Name + "  " + SizeText(length) : file.Name
                : part.Part.Type;
            Size text = MeasureText(part.Label, LabelFont);
            return new Size(Math.Min(width, text.Width + 42), text.Height + 14);
        }

        internal static string SizeText(long bytes) => bytes switch
        {
            < 1024 => string.Format(CultureInfo.CurrentCulture, "{0:0} B", bytes),
            < 1024 * 1024 => string.Format(CultureInfo.CurrentCulture, "{0:0} KB", bytes / 1024.0),
            < 1024L * 1024 * 1024 => string.Format(CultureInfo.CurrentCulture, "{0:0.#} MB", bytes / (1024.0 * 1024)),
            _ => string.Format(CultureInfo.CurrentCulture, "{0:0.#} GB", bytes / (1024.0 * 1024 * 1024)),
        };

        private static string DayText(DateTime day)
        {
            int ago = (DateTime.Today - day).Days;
            return ago == 0 ? ControlText.Get("ChatBoxToday", null)
                : ago == 1 ? ControlText.Get("ChatBoxYesterday", null)
                : day.ToString("D", CultureInfo.CurrentCulture);
        }

        private static string StatusText(ChatBoxMessageStatus status) => status == ChatBoxMessageStatus.None ? null : ControlText.Get("ChatBoxStatus" + status, null);

        private string TypingText()
        {
            string[] names = _chat.TypingUsers.Where(u => u is not null && !ChatBoxUser.Same(u, _chat.User)).Select(u => u.Name).Distinct().ToArray();
            return names.Length switch
            {
                0 => null,
                1 => string.Format(CultureInfo.CurrentCulture, ControlText.Get("ChatBoxTypingOne", null), names[0]),
                2 => string.Format(CultureInfo.CurrentCulture, ControlText.Get("ChatBoxTypingTwo", null), names[0], names[1]),
                _ => ControlText.Get("ChatBoxTypingMany", null),
            };
        }

        private void AddRowParts(Row row)
        {
            // Tab goes through the parts of a message from top to bottom.
            foreach (PartRow part in row.Parts)
            {
                var origin = new Point(part.Bounds.X, part.Bounds.Y + row.Top);
                if (part.Text is not null)
                {
                    if (part.Bounds.Height > 0)
                    {
                        AddTextParts(part.Text, origin);
                    }
                }
                else if (part.Element is null && part.Part is ChatBoxAttachmentPart attachment && part.Bounds.Height > 0)
                {
                    _parts.Add(new RowPart(row.Message, "attachment", attachment), new Rectangle(origin, part.Bounds.Size), () => _chat.ClickAttachment(attachment, row.Message), radius: 6);
                }
            }

            foreach ((ChatBoxTool tool, Rectangle bounds) in row.Tools)
            {
                Rectangle at = bounds;
                at.Offset(0, row.Top);
                _parts.Add(new RowPart(row.Message, "tool", tool), at, () => ClickTool(tool, row.Message, at), tool.IsEnabled, toolTip: ChatBoxIcon.Exists(tool.Icon) ? tool.Text : null, radius: 5);
            }
        }

        private void ClickTool(ChatBoxTool tool, ChatBoxMessage message, Rectangle bounds)
        {
            if (tool.Kind == ChatBoxToolKind.Menu)
            {
                Rectangle at = ToClient(bounds);
                _chat.ShowMenu(tool, message, this, new Point(IsMirroredText ? at.Right : at.X, at.Bottom));
                return;
            }

            if (tool.Kind == ChatBoxToolKind.Toggle && !message.CheckedTools.Remove(tool.Name))
            {
                message.CheckedTools.Add(tool.Name);
            }

            _chat.ClickTool(tool, message);
        }

        // -----------------------------------------------------------------------------------------------------
        // Scrolling
        // -----------------------------------------------------------------------------------------------------

        /// <summary>Whether the list follows new text at its end.</summary>
        internal bool Follows => _follow;

        internal void ScrollToEnd()
        {
            EnsureLayout();
            _follow = true;
            _scrollBar.SetValue(_scrollBar.MaxValue);
        }

        internal void ScrollTo(ChatBoxMessage message)
        {
            EnsureLayout();
            if (_rowOf.TryGetValue(message, out Row row))
            {
                _scrollBar.SetValue(row.Top - 12);
            }
        }

        internal override int ScrollAfterLayout(int offset, int maximum)
        {
            // Without a viewport yet there is nothing to follow.
            if (_follow)
            {
                offset = maximum;
            }
            else if (_anchor.Row is { } row && _rowOf.TryGetValue(row.Message, out Row now) && ReferenceEquals(row, now))
            {
                offset = row.Top + _anchor.Offset;
            }

            _positioned = true;
            offset = Math.Clamp(offset, 0, maximum);
            KeepAnchor(offset);
            return offset;
        }

        internal override void OnScrollChanged()
        {
            _follow = _scrollBar.Value >= _scrollBar.MaxValue - 2;
            KeepAnchor(_scrollBar.Value);
            bool top = _scrollBar.Value <= 2 && _scrollBar.MaxValue > 0;
            if (top && !_atTop && _positioned && IsHandleCreated)
            {
                BeginInvoke(_chat.RaiseLoadOlder);
            }

            _atTop = top;
        }

        // The first message in view, and how far into it the view begins.
        private void KeepAnchor(int offset)
        {
            foreach (Row row in _rows)
            {
                if (row.Top + row.Height > offset)
                {
                    _anchor = (row, offset - row.Top);
                    return;
                }
            }

            _anchor = default;
        }

        // -----------------------------------------------------------------------------------------------------
        // Drawing
        // -----------------------------------------------------------------------------------------------------

        internal override void ArrangeHostedControls()
        {
            base.ArrangeHostedControls();
            foreach (Row row in _rows)
            {
                foreach (PartRow part in row.Parts)
                {
                    if (part.Element is not null)
                    {
                        Rectangle bounds = part.Bounds;
                        bounds.Offset(0, row.Top);
                        ArrangeHosted(part.Element, bounds);
                    }
                }
            }
        }

        private const TextFormatFlags Center = WorkflowDraw.SingleLine | TextFormatFlags.HorizontalCenter;

        private void DrawText(Graphics g, string text, Font font, Rectangle bounds, Color color, TextFormatFlags flags = WorkflowDraw.SingleLine)
        {
            if (IsMirroredText)
            {
                flags |= (flags & TextFormatFlags.HorizontalCenter) != 0 ? TextFormatFlags.RightToLeft : TextFormatFlags.RightToLeft | TextFormatFlags.Right;
            }

            WorkflowDraw.Text(g, text, font, bounds, color, flags);
        }

        internal override void RenderContent(Graphics g, Rectangle visible)
        {
            MarkupLook look = LookForDrawing();
            MarkupLook own = OwnLook(look);
            Color muted = MutedColor;
            if (_rows.Count == 0 && _chat.EmptyView is null)
            {
                Font title = VisualPaint.Resize(Font, VisualPaint.Pixels(Font) * 1.3f, FontStyle.Bold);
                TextRenderer.DrawText(g, ControlText.Get("ChatBoxEmpty", null), title, Rectangle.Inflate(ClientRectangle, -16, -16), look.ForeColor,
                    WorkflowDraw.Wrap | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | (IsMirroredText ? TextFormatFlags.RightToLeft : 0));
            }

            Row last = _rows.FindLast(r => !r.IsOwn);
            foreach (Row row in _rows)
            {
                if (row.Top + row.Height < visible.Top)
                {
                    continue;
                }

                if (row.Top > visible.Bottom)
                {
                    break;
                }

                RenderRow(g, row, row.IsOwn ? own : look, visible, muted, row == last || row == _hoverRow);
            }

            if (_typingText is not null)
            {
                int x = _left + (_chat.ShowAvatars ? AvatarSize + AvatarGap : 0);
                var bounds = new Rectangle(x, _typingTop, Math.Max(1, _left + _column - x), 20);
                DrawText(g, _typingText, LabelFont, IsMirroredText ? bounds with { X = _width - bounds.Right } : bounds, muted);
            }
        }

        private void RenderRow(Graphics g, Row row, MarkupLook look, Rectangle visible, Color muted, bool showTools)
        {
            Rectangle At(Rectangle r) => new(r.X, r.Y + row.Top, r.Width, r.Height);
            Font small = SmallFont;
            if (row.Day is not null)
            {
                Color line = WorkflowDraw.C("ChatBox.Line", "#E1E5EF", "#3B4256");
                int w = Math.Min(MeasureText(row.Day, small).Width, _column);
                int x = _left + ((_column - w) / 2), y = row.Top + row.DayTop;
                WorkflowDraw.Text(g, row.Day, small, new Rectangle(x, y, w + 1, 18), muted, IsMirroredText ? Center | TextFormatFlags.RightToLeft : Center);
                using SolidBrush brush = new(line);
                g.FillRectangle(brush, _left, y + 9, Math.Max(0, x - 12 - _left), 1);
                g.FillRectangle(brush, x + w + 12, y + 9, Math.Max(0, _left + _column - (x + w + 12)), 1);
            }

            if (!row.Avatar.IsEmpty)
            {
                RenderAvatar(g, row.Message.Sender, At(row.Avatar));
            }

            if (!row.IsOwn)
            {
                DrawText(g, row.Message.Sender?.Name, NameFont, At(row.Name), look.ForeColor);
            }

            bool failed = row.Message.Status == ChatBoxMessageStatus.Failed;
            DrawText(g, row.TimeText, small, At(row.Time), failed ? Fade(WorkflowDraw.C("ChatBox.Danger", "#C4162C", "#FB7185")) : muted);
            foreach (PartRow part in row.Parts)
            {
                if (part.Bounds.Height <= 0 || part.Element is not null)
                {
                    continue;
                }

                Rectangle bounds = At(part.Bounds);
                if (part.Text is not null)
                {
                    if (!part.Bubble.IsEmpty)
                    {
                        WorkflowDraw.Fill(g, WorkflowDraw.C("ChatBox.OwnBubble", "#E9EAFF", "#3A3D73"), At(part.Bubble), _chat.BubbleRadius);
                    }

                    if (bounds.IntersectsWith(visible))
                    {
                        RenderText(g, part.Text, bounds.Location, visible, look);
                    }
                }
                else
                {
                    RenderAttachment(g, row, part, bounds, muted);
                }
            }

            foreach ((ChatBoxTool tool, Rectangle at) in row.Tools)
            {
                var key = new RowPart(row.Message, "tool", tool);
                bool isChecked = tool.Kind == ChatBoxToolKind.Toggle && row.Message.CheckedTools.Contains(tool.Name);
                if (!showTools && !isChecked && !(_parts.FocusKey is RowPart focus && ReferenceEquals(focus.Message, row.Message) && Focused))
                {
                    continue;
                }

                Rectangle bounds = At(at);
                Color color = isChecked ? Fade(ChatBox.AccentColor) : muted;
                if (!tool.IsEnabled)
                {
                    color = WorkflowDraw.Alpha(color, 0.5f);
                }

                if (_parts.IsHot(key))
                {
                    WorkflowDraw.Fill(g, ChatBox.HoverColor, bounds, 5);
                }

                if (ShowsFocus(key))
                {
                    WorkflowDraw.Border(g, ChatBox.AccentColor, bounds, 5, 1);
                }

                if (!ChatBoxIcon.Draw(g, tool.Icon, new Rectangle(bounds.X + ((bounds.Width - 16) / 2), bounds.Y + ((bounds.Height - 16) / 2), 16, 16), color))
                {
                    DrawText(g, tool.Text, small, bounds, color, Center);
                }
            }
        }

        private void RenderAvatar(Graphics g, ChatBoxUser user, Rectangle bounds)
        {
            if (ChatBoxIcon.Get(user?.ImageSource, TextColor) is { } image)
            {
                ChatBoxIcon.Picture(g, image, bounds, bounds.Width / 2f);
                return;
            }

            WorkflowDraw.Circle(g, WorkflowDraw.C("ChatBox.Avatar", "#E3E7F1", "#434858"), bounds);
            WorkflowDraw.Text(g, WorkflowDraw.Initials(user?.Name), VisualPaint.Resize(Font, 12, FontStyle.Bold), bounds, Fade(TextColor), Center);
        }

        private void RenderAttachment(Graphics g, Row row, PartRow part, Rectangle bounds, Color muted)
        {
            var key = new RowPart(row.Message, "attachment", part.Part);
            var file = part.Part as ChatBoxAttachmentPart;
            if (file is { Image: { } image })
            {
                ChatBoxIcon.Picture(g, image, bounds, 6);
            }
            else
            {
                if (_parts.IsHot(key))
                {
                    WorkflowDraw.Fill(g, ChatBox.HoverColor, bounds, 6);
                }

                WorkflowDraw.Border(g, ChatBox.BorderColor, bounds, 6);
                ChatBoxIcon.Document(g, muted, new Rectangle(IsMirroredText ? bounds.Right - 22 : bounds.X + 10, bounds.Y + ((bounds.Height - 14) / 2), 12, 14));
                DrawText(g, part.Label, LabelFont, new Rectangle(bounds.X + (IsMirroredText ? 10 : 30), bounds.Y, Math.Max(0, bounds.Width - 40), bounds.Height),
                    Fade(file?.Error is not null ? WorkflowDraw.C("ChatBox.Danger", "#C4162C", "#FB7185") : TextColor));
            }

            if (file is { Progress: < 1 and double done, Error: null })
            {
                ChatBoxIcon.Progress(g, new Rectangle(bounds.X + 8, bounds.Bottom - 5, Math.Max(0, bounds.Width - 16), 3), done, WorkflowDraw.C("ChatBox.Line", "#E1E5EF", "#3B4256"), ChatBox.AccentColor, IsMirroredText);
            }

            if (ShowsFocus(key))
            {
                WorkflowDraw.Border(g, ChatBox.AccentColor, bounds, 6, 2);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            HoverRow(e.Y + _scrollBar.Value);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            HoverRow(null);
        }

        private Row _hoverRow;

        private void HoverRow(int? y)
        {
            Row row = _rows.Find(r => y >= r.Top && y < r.Top + r.Height);
            if (row != _hoverRow)
            {
                _hoverRow = row;
                Invalidate();
            }
        }

        // -----------------------------------------------------------------------------------------------------
        // The text of a message
        // -----------------------------------------------------------------------------------------------------

        /// <summary>The text a message shows, without the markup.</summary>
        internal string PlainText(ChatBoxMessage message)
        {
            EnsureLayout();
            return _rowOf.TryGetValue(message, out Row row) ? PlainText(row) : string.Empty;
        }

        private static string PlainText(Row row) =>
            string.Join("\n", row.Parts.Select(p => p.Text is not null ? p.Text.Text : p.Part is ChatBoxAttachmentPart a ? a.Name : null).Where(t => !string.IsNullOrEmpty(t)));
    }
}
