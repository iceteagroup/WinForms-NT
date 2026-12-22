// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Drawing;
using System.Globalization;

namespace System.Windows.Forms;

internal enum ChatBoxButtonStyle
{
    Tool,
    Suggestion,
    Send,
    Remove,
}

/// <summary>A button of a <see cref="ChatBox"/>: a tool, a suggestion, send or remove.</summary>
[ToolboxItem(false)]
internal sealed class ChatBoxButton : Button
{
    private readonly ChatBox _chat;
    private readonly ChatBoxButtonStyle _style;
    private string _icon;
    private bool _isChecked;

    internal ChatBoxButton(ChatBox chat, ChatBoxButtonStyle style)
    {
        _chat = chat;
        _style = style;
        UseMnemonic = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
    }

    internal ChatBoxTool Tool { get; init; }

    internal bool IsToggle { get; set; }

    internal string Icon
    {
        get => _icon;
        set
        {
            if (_icon != value)
            {
                _icon = value;
                Invalidate();
            }
        }
    }

    internal bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked != value)
            {
                _isChecked = value;
                Invalidate();
                if (IsHandleCreated)
                {
                    AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
                }
            }
        }
    }

    private bool HasIcon => ChatBoxIcon.Exists(_icon);

    public override Size GetPreferredSize(Size proposedSize)
    {
        switch (_style)
        {
            case ChatBoxButtonStyle.Send:
                return new Size(38, 38);
            case ChatBoxButtonStyle.Remove:
                return new Size(28, 28);
            case ChatBoxButtonStyle.Suggestion:
                int room = proposedSize.Width > 1 ? proposedSize.Width - 26 : int.MaxValue;
                Size line = WorkflowDraw.Measure(Text, Font);
                Size text = line.Width <= room ? line : WorkflowDraw.Measure(Text, Font, room);
                return new Size(text.Width + 28, text.Height + 14);
            default:
                return HasIcon ? new Size(36, 36) : new Size(Math.Max(36, WorkflowDraw.Measure(Text, Font).Width + 18), 36);
        }
    }

    // What is behind the button: nothing shows through a control of its own window on every platform.
    private Color Surface => _style == ChatBoxButtonStyle.Suggestion || Tool is { Placement: ChatBoxToolPlacement.Header } ? ChatBox.BackgroundColor : ChatBox.InputColor;

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        Graphics g = pevent.Graphics;
        g.Clear(Surface);
        WorkflowDraw.Prepare(g);
        Rectangle all = ClientRectangle;
        bool hot = Enabled && MouseIsOver, focused = Focused && ShowFocusCues;
        int radius = _style == ChatBoxButtonStyle.Suggestion ? _chat.BubbleRadius : _chat.ButtonRadius;
        Color color = _style switch
        {
            ChatBoxButtonStyle.Send => ChatBox.AccentTextColor,
            ChatBoxButtonStyle.Suggestion => _chat.TextColor,
            _ => IsChecked ? ChatBox.AccentColor : ChatBox.MutedColor,
        };
        if (_style == ChatBoxButtonStyle.Send)
        {
            WorkflowDraw.Fill(g, WorkflowDraw.Alpha(ChatBox.AccentColor, !Enabled ? 0.4f : MouseIsDown && hot ? 0.8f : hot ? 0.9f : 1), Rectangle.Inflate(all, -3, -3), radius);
        }
        else if (hot || IsChecked)
        {
            WorkflowDraw.Fill(g, MouseIsDown && hot ? WorkflowDraw.Mix(ChatBox.HoverColor, ChatBox.MutedColor, 0.12f) : ChatBox.HoverColor, all, radius);
        }

        if (_style == ChatBoxButtonStyle.Suggestion)
        {
            WorkflowDraw.Border(g, focused ? ChatBox.AccentColor : ChatBox.BorderColor, all, radius, focused ? 2 : 1);
        }
        else if (focused)
        {
            WorkflowDraw.Border(g, ChatBox.AccentColor, all, _style == ChatBoxButtonStyle.Send ? _chat.BubbleRadius : radius, 2);
        }

        if (!Enabled && _style != ChatBoxButtonStyle.Send)
        {
            color = WorkflowDraw.Alpha(color, 0.5f);
        }

        int size = _style == ChatBoxButtonStyle.Remove ? 16 : 18;
        if (!ChatBoxIcon.Draw(g, _icon, new Rectangle((all.Width - size) / 2, (all.Height - size) / 2, size, size), color))
        {
            bool wraps = _style == ChatBoxButtonStyle.Suggestion && WorkflowDraw.Measure(Text, Font).Width > all.Width - 24;
            TextFormatFlags flags = (wraps ? WorkflowDraw.Wrap : WorkflowDraw.SingleLine) | (wraps ? 0 : TextFormatFlags.HorizontalCenter)
                | (RightToLeft == RightToLeft.Yes ? TextFormatFlags.RightToLeft | (wraps ? TextFormatFlags.Right : 0) : 0);
            WorkflowDraw.Text(g, Text, Font, Rectangle.Inflate(all, _style == ChatBoxButtonStyle.Suggestion ? -13 : -8, wraps ? -7 : 0), color, flags);
        }
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ToolAccessibleObject(this);

    private sealed class ToolAccessibleObject(ChatBoxButton owner) : ButtonBaseAccessibleObject(owner)
    {
        public override AccessibleRole Role => owner.IsToggle ? AccessibleRole.CheckButton : AccessibleRole.PushButton;

        public override AccessibleStates State => base.State | (owner.IsChecked ? AccessibleStates.Checked : 0);

        public override string Name => owner.Text;
    }
}

/// <summary>What the user writes in a <see cref="ChatBox"/>. It is as high as its text, up to a limit.</summary>
[ToolboxItem(false)]
internal sealed class ChatBoxInput : TextBox
{
    private readonly ChatBox _chat;
    private string _placeholder;

    internal ChatBoxInput(ChatBox chat)
    {
        _chat = chat;
        AutoSize = false;
        Multiline = true;
        AcceptsReturn = true;
        WordWrap = true;
        BorderStyle = BorderStyle.None;
        MaxLength = 0;
    }

    /// <summary>The text shown while nothing is written, also with the keyboard focus.</summary>
    internal string Placeholder
    {
        get => _placeholder;
        set
        {
            if (_placeholder != value)
            {
                _placeholder = value;
                Invalidate();
            }
        }
    }

    internal int LineHeight => FontHeight;

    /// <summary>The height of the text in a width. A scroll bar is there only when it is higher than the limit.</summary>
    internal int HeightFor(int width, int largest)
    {
        if (Width != width)
        {
            Width = width;
        }

        int lines = TextLength == 0 ? 1 : GetLineFromCharIndex(TextLength) + 1;
        int height = lines * LineHeight;
        ScrollBars bars = height > largest ? ScrollBars.Vertical : ScrollBars.None;
        if (ScrollBars != bars)
        {
            bool focused = Focused;
            int start = SelectionStart, length = SelectionLength;
            ScrollBars = bars;
            if (focused && !Focused)
            {
                Focus();
            }

            if (SelectionStart != start || SelectionLength != length)
            {
                Select(start, length);
            }
        }

        return Math.Min(height, largest);
    }

    private protected override void NTPaintText(PaintEventArgs e)
    {
        base.NTPaintText(e);
        if (TextLength == 0 && !string.IsNullOrEmpty(Placeholder))
        {
            bool mirrored = RightToLeft == RightToLeft.Yes;
            Rectangle bounds = ClientRectangle;
            bounds = new Rectangle(bounds.X + (mirrored ? 0 : 2), bounds.Y, Math.Max(0, bounds.Width - 2), Math.Min(bounds.Height, LineHeight));
            WorkflowDraw.Text(e.Graphics, Placeholder, Font, bounds, ChatBox.MutedColor, WorkflowDraw.SingleLine | (mirrored ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : 0));
        }
    }

    private protected override void NTPasteCore()
    {
        if (!_chat.PasteFiles())
        {
            base.NTPasteCore();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && _chat.HandleEnter(e.KeyData))
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        _chat.InputFocusChanged();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        _chat.InputFocusChanged();
    }
}

/// <summary>A pending attachment: its picture or a document, its name, its size or error, its progress and a remove button.</summary>
[ToolboxItem(false)]
internal sealed class ChatBoxAttachmentChip : Control
{
    private readonly ChatBox _chat;
    private readonly ChatBoxAttachmentPart _file;
    private readonly ChatBoxButton _remove;
    private readonly ToolTip _toolTip = new();
    private string _detail = string.Empty;

    internal ChatBoxAttachmentChip(ChatBox chat, ChatBoxAttachmentPart file, Action remove)
    {
        _chat = chat;
        _file = file;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.ContainerControl, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        AccessibleRole = AccessibleRole.Grouping;
        _remove = new ChatBoxButton(chat, ChatBoxButtonStyle.Remove) { Icon = ChatBoxIcon.Remove };
        _remove.Click += (s, e) => remove();
        Controls.Add(_remove);
    }

    internal ChatBoxButton RemoveButton => _remove;

    internal string Detail => _detail;

    internal bool ShowsPicture => _file.Image is not null;

    private bool Mirrored => RightToLeft == RightToLeft.Yes;

    private bool Loading => _file.Error is null && _file.Progress is < 1;

    internal void UpdateFile()
    {
        _detail = _file.Error ?? (_file.Length is long length ? ChatBoxMessageList.SizeText(length) : string.Empty);
        AccessibleName = _detail.Length > 0 ? _file.Name + ", " + _detail : _file.Name;
        _remove.Text = string.Format(CultureInfo.CurrentCulture, ControlText.Get("ChatBoxRemoveAttachment", null), _file.Name);
        string tip = _file.Error is null ? _file.Name : _file.Name + "\n" + _file.Error;
        if (_toolTip.GetToolTip(this) != tip)
        {
            _toolTip.SetToolTip(this, tip);
        }

        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int text = Math.Max(WorkflowDraw.Measure(_file.Name, Font).Width, WorkflowDraw.Measure(_detail, ChatBox.SmallFont(Font)).Width);
        return new Size(Math.Clamp(48 + text + 34, 110, 260), Math.Max(46, Font.Height + ChatBox.SmallFont(Font).Height + 10));
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        _remove.SetBounds(Mirrored ? 3 : Width - 31, (Height - 28) / 2, 28, 28);
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(ChatBox.InputColor);
        WorkflowDraw.Prepare(g);
        bool failed = _file.Error is not null;
        WorkflowDraw.Border(g, failed ? ChatBox.DangerColor : ChatBox.BorderColor, ClientRectangle, _chat.ButtonRadius);
        Rectangle At(int x, int y, int width, int height) => new(Mirrored ? Width - x - width : x, y, width, height);
        Rectangle picture = At(6, (Height - 34) / 2, 34, 34);
        if (_file.Image is { } image)
        {
            ChatBoxIcon.Picture(g, image, picture, 4);
        }
        else
        {
            WorkflowDraw.Fill(g, ChatBox.HoverColor, picture, 4);
            ChatBoxIcon.Document(g, ChatBox.MutedColor, new Rectangle(picture.X + 10, picture.Y + 8, 14, 17));
        }

        Font small = ChatBox.SmallFont(Font);
        int width = Math.Max(0, Width - 48 - 32), name = Font.Height;
        int second = Loading ? 6 : _detail.Length > 0 ? small.Height : 0;
        int y = (Height - name - second) / 2;
        TextFormatFlags flags = WorkflowDraw.SingleLine | (Mirrored ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : 0);
        WorkflowDraw.Text(g, _file.Name, Font, At(48, y, width, name), _chat.TextColor, flags);
        if (Loading)
        {
            ChatBoxIcon.Progress(g, At(48, y + name + 3, width, 3), _file.Progress ?? 0, ChatBox.LineColor, ChatBox.AccentColor, Mirrored);
        }
        else
        {
            WorkflowDraw.Text(g, _detail, small, At(48, y + name, width, small.Height), failed ? ChatBox.DangerColor : ChatBox.MutedColor, flags);
        }

        base.OnPaint(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }
}
