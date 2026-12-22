// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Drawing;
using System.Windows.Forms.Layout;

namespace System.Windows.Forms;

// The view of the ChatBox: it paints the frame, the header and the box around the input; the messages, the text and the
// buttons are controls placed on it. The colors are those of ModernTheme.
public partial class ChatBox
{
    private const int LargestFooter = 760;

    private readonly ViewLayout _layoutEngine = new();
    private readonly List<ChatBoxButton> _toolButtons = [];
    private readonly List<ChatBoxButton> _suggestionButtons = [];
    private ChatBoxInput _input;
    private ChatBoxButton _send;
    private ChatBoxButton _attach;
    private DropHint _dropHint;
    private ToolTip _toolTip;
    private ContextMenuStrip _toolMenu;
    private Rectangle _headerBounds;
    private Rectangle _titleBounds;
    private Rectangle _subtitleBounds;
    private Rectangle _inputFrame;
    private bool _updatingInput;

    internal static Color BackgroundColor => WorkflowDraw.C("ChatBox.Background", "#FFFFFF", "#23252B");

    internal static Color BorderColor => WorkflowDraw.C("ChatBox.Border", "#D7DCE8", "#4A5164");

    internal static Color LineColor => WorkflowDraw.C("ChatBox.Line", "#E1E5EF", "#3B4256");

    internal static Color MutedColor => WorkflowDraw.C("ChatBox.MutedText", "#5D6A85", "#A3AEC6");

    internal static Color AccentColor => WorkflowDraw.C("ChatBox.Accent", "#4946EE", "#8B8EF9");

    internal static Color AccentTextColor => WorkflowDraw.C("ChatBox.Accent.Text", "#FFFFFF", "#14162B");

    internal static Color HoverColor => WorkflowDraw.C("ChatBox.Hover", "#F0F1FC", "#33363F");

    internal static Color InputColor => WorkflowDraw.C("ChatBox.Input", "#FFFFFF", "#2B2D33");

    internal static Color DangerColor => WorkflowDraw.C("ChatBox.Danger", "#C4162C", "#FB7185");

    /// <summary>The color of message texts: one set on the control comes before the palette.</summary>
    internal Color TextColor => ShouldSerializeForeColor() ? ForeColor : WorkflowDraw.C("ChatBox.Text", "#13213B", "#E5E9F2");

    // Times, sizes and the second line of the header.
    internal static Font SmallFont(Font font)
    {
        float size = VisualPaint.Pixels(font);
        return VisualPaint.Resize(font, Math.Max(size - 2, Math.Min(size, 11)), FontStyle.Regular);
    }

    internal int ButtonRadius => Math.Clamp(BubbleRadius - 4, 0, 20);

    private bool Mirrored => RightToLeft == RightToLeft.Yes;

    /// <inheritdoc/>
    protected override Size DefaultSize => new(420, 520);

    /// <summary>Gets the layout engine, which places the parts of the chat.</summary>
    public override LayoutEngine LayoutEngine => _layoutEngine;

    // The parts are placed by OnLayout.
    private sealed class ViewLayout : LayoutEngine
    {
        public override bool Layout(object container, LayoutEventArgs layoutEventArgs) => false;
    }

    private void CreateView()
    {
        _input = new ChatBoxInput(this);
        _input.TextChanged += (s, e) =>
        {
            if (!_updatingInput)
            {
                InputText = _input.Text;
            }
        };
        _attach = new ChatBoxButton(this, ChatBoxButtonStyle.Tool) { Icon = ChatBoxIcon.Attach, Visible = false };
        _attach.Click += AttachClick;
        _send = new ChatBoxButton(this, ChatBoxButtonStyle.Send) { Icon = ChatBoxIcon.Send, Enabled = false };
        _send.Click += SendClick;
        Controls.Add(_list);
        Controls.Add(_input);
        Controls.Add(_attach);
        Controls.Add(_send);
        UpdateColors();
    }

    private void UpdateColors()
    {
        _list.BackColor = BackgroundColor;
        _input.BackColor = InputColor;
        _input.ForeColor = TextColor;
        foreach (Control control in Controls)
        {
            if (control is ChatBoxButton or ChatBoxAttachmentChip)
            {
                control.Invalidate(true);
            }
        }

        Invalidate();
    }

    private void SetRegion(ref Control region, Control value)
    {
        if (ReferenceEquals(region, value))
        {
            return;
        }

        if (value is not null && (ReferenceEquals(value, _header) || ReferenceEquals(value, _inputArea) || ReferenceEquals(value, _emptyView)))
        {
            throw new ArgumentException("The control is already a region of the chat.", nameof(value));
        }

        Control old = region;
        region = value;
        if (old is not null)
        {
            old.SizeChanged -= RegionSizeChanged;
            Controls.Remove(old);
        }

        if (value is not null)
        {
            Controls.Add(value);
            value.SizeChanged += RegionSizeChanged;
        }

        UpdateEmpty();
        UpdateInput();
        PerformLayout();
        Invalidate();
    }

    private bool _inLayout;

    private void RegionSizeChanged(object sender, EventArgs e)
    {
        if (!_inLayout)
        {
            PerformLayout();
        }
    }

    private void SetToolTip(Control control, string text)
    {
        _toolTip ??= new ToolTip();
        if (_toolTip.GetToolTip(control) != (text ?? string.Empty))
        {
            _toolTip.SetToolTip(control, text);
        }
    }

    // -----------------------------------------------------------------------------------------------------
    // Layout
    // -----------------------------------------------------------------------------------------------------

    /// <inheritdoc/>
    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (_inLayout || _send is null || ClientSize.Width <= 0 || ClientSize.Height <= 0)
        {
            return;
        }

        _inLayout = true;
        try
        {
            LayoutView();
        }
        finally
        {
            _inLayout = false;
        }
    }

    private void Place(Control control, Rectangle bounds)
    {
        bounds = Flip(bounds);
        if (control.Bounds != bounds)
        {
            control.SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }
    }

    private Rectangle Flip(Rectangle r) => Mirrored && !r.IsEmpty ? r with { X = ClientSize.Width - r.Right } : r;

    private static int RegionHeight(Control region, int width) => region.AutoSize ? region.GetPreferredSize(new Size(width, 0)).Height : region.Height;

    private void LayoutView()
    {
        const int Border = 1;
        int width = Math.Max(1, ClientSize.Width - (2 * Border)), height = ClientSize.Height - Border;
        int tab = 0;

        // The header.
        int top = Border;
        _headerBounds = _titleBounds = _subtitleBounds = Rectangle.Empty;
        List<ChatBoxButton> headerTools = _toolButtons.FindAll(b => b.Tool.Placement == ChatBoxToolPlacement.Header);
        headerTools.ForEach(b => b.Visible = _header is null);
        if (_header is not null)
        {
            _header.TabIndex = tab++;
            Place(_header, new Rectangle(Border, top, width, RegionHeight(_header, width)));
            top = _header.Bottom;
        }
        else if (headerTools.Count > 0 || Title.Length > 0 || Subtitle.Length > 0)
        {
            int title = Title.Length > 0 ? WorkflowDraw.Measure(Title, TitleFont).Height : 0;
            int subtitle = Subtitle.Length > 0 ? WorkflowDraw.Measure(Subtitle, SmallFont(Font)).Height : 0;
            int bar = Math.Max(56, title + subtitle + 12);
            int x = Border + width - 8;
            foreach (ChatBoxButton button in Enumerable.Reverse(headerTools))
            {
                Size size = button.GetPreferredSize(Size.Empty);
                x -= size.Width;
                Place(button, new Rectangle(x, top + ((bar - size.Height) / 2), size.Width, size.Height));
            }

            headerTools.ForEach(b => b.TabIndex = tab++);
            int left = Border + 16, y = top + ((bar - title - subtitle) / 2);
            _titleBounds = Flip(new Rectangle(left, y, Math.Max(0, x - left - 4), title));
            _subtitleBounds = Flip(new Rectangle(left, y + title, Math.Max(0, x - left - 4), subtitle));
            _headerBounds = new Rectangle(Border, top, width, bar);
            top += bar;
        }

        // The input, from the bottom.
        int listTab = tab++;
        int bottom = LayoutFooter(Border, width, top, height, ref tab);

        // The messages; at a corner of the frame they leave room for its curve.
        int inset = (int)Math.Ceiling(CornerRadius * 0.3);
        int above = top == Border ? inset : 0, below = bottom == height ? inset : 0;
        int side = above > 0 || below > 0 ? inset : 0;
        var middle = new Rectangle(Border + side, top + above, Math.Max(1, width - (2 * side)), Math.Max(0, bottom - top - above - below));
        _list.TabIndex = listTab;
        Place(_list, middle);
        if (_emptyView is { } empty)
        {
            empty.TabIndex = listTab;
            Size size = MarkupControl.IsStretched(empty) ? middle.Size : empty.AutoSize ? empty.GetPreferredSize(new Size(middle.Width, 0)) : empty.Size;
            size = new Size(Math.Min(size.Width, middle.Width), Math.Min(size.Height, middle.Height));
            Place(empty, new Rectangle(middle.X + ((middle.Width - size.Width) / 2), middle.Y + ((middle.Height - size.Height) / 2), size.Width, size.Height));
        }

        if (_dropHint is { Visible: true })
        {
            _dropHint.Bounds = ClientRectangle;
        }

        Invalidate();
    }

    // Returns where the footer begins.
    private int LayoutFooter(int left, int width, int top, int bottom, ref int tab)
    {
        bool own = _inputArea is not null;
        bool shown = !IsReadOnly && !own;
        if (own)
        {
            _inputArea.Visible = !IsReadOnly;
        }

        _input.Visible = shown;
        _send.Visible = shown;
        _attach.Visible = shown && CanAttach;
        _suggestionButtons.ForEach(b => b.Visible = shown);
        List<ChatBoxButton> tools = _toolButtons.FindAll(b => b.Tool.Placement == ChatBoxToolPlacement.Input);
        tools.ForEach(b => b.Visible = shown);
        ChatBoxAttachmentChip[] chips = Chips.ToArray();
        foreach (ChatBoxAttachmentChip chip in chips)
        {
            chip.Visible = shown;
        }

        _inputFrame = Rectangle.Empty;
        if (IsReadOnly)
        {
            return bottom;
        }

        if (own)
        {
            int height = RegionHeight(_inputArea, width);
            _inputArea.TabIndex = tab++;
            Place(_inputArea, new Rectangle(left, bottom - height, width, height));
            return bottom - height;
        }

        int frameWidth = Math.Clamp(width - 32, 1, LargestFooter);
        int frameLeft = left + ((width - frameWidth) / 2);
        int inner = Math.Max(1, frameWidth - 16);

        // Everything is laid out from 0, then moved to the bottom.
        var places = new List<(Control Control, Rectangle Bounds)>();
        int y = 6;
        y = Flow(_suggestionButtons, frameLeft, frameWidth, y, 8, places);
        if (_suggestionButtons.Count > 0)
        {
            y += 2;
        }

        int frameTop = y;
        y += 8;
        if (chips.Length > 0)
        {
            y = Flow(chips, frameLeft + 9, inner - 1, y + 1, 6, places);
        }

        int largest = Math.Max(_input.LineHeight, Math.Min(160, (bottom - top) / 3));
        int textWidth = Math.Max(1, inner - 16);
        int text = _input.HeightFor(textWidth, largest);
        places.Add((_input, new Rectangle(frameLeft + 16, y + 8, textWidth, text)));
        y += 8 + text + 6;

        // The buttons: add, the tools (in as many rows as they need) and send.
        int x = frameLeft + 8;
        var row = new List<Control>();
        if (CanAttach)
        {
            row.Add(_attach);
        }

        row.AddRange(tools);
        const int SendSize = 38;
        int buttonsEnd = Flow(row, x, Math.Max(1, inner - SendSize - 4), y + 1, 0, places);
        int rowBottom = Math.Max(y + SendSize, row.Count > 0 ? buttonsEnd + 1 : 0);
        places.Add((_send, new Rectangle(frameLeft + frameWidth - 8 - SendSize, y, SendSize, SendSize)));
        y = rowBottom + 8;
        int frameHeight = y - frameTop;
        int start = Math.Max(top, bottom - y - 14);
        foreach ((Control control, Rectangle bounds) in places)
        {
            control.TabIndex = tab++;
            Place(control, bounds with { Y = bounds.Y + start });
        }

        _inputFrame = new Rectangle(frameLeft, start + frameTop, frameWidth, frameHeight);
        return start;
    }

    // Places controls in rows. Returns the end of the last one, with the gap when there is one.
    private static int Flow(IEnumerable<Control> controls, int left, int width, int y, int gap, List<(Control, Rectangle)> places)
    {
        int x = left, row = 0;
        foreach (Control control in controls)
        {
            Size size = control.GetPreferredSize(new Size(width, 0));
            size.Width = Math.Min(size.Width, width);
            if (x > left && x + size.Width > left + width)
            {
                x = left;
                y += row + gap;
                row = 0;
            }

            places.Add((control, new Rectangle(x, y, size.Width, size.Height)));
            x += size.Width + gap;
            row = Math.Max(row, size.Height);
        }

        return row > 0 ? y + row + gap : y;
    }

    // -----------------------------------------------------------------------------------------------------
    // Drawing
    // -----------------------------------------------------------------------------------------------------

    private Font TitleFont => VisualPaint.Resize(Font, VisualPaint.Pixels(Font) + 1, FontStyle.Bold);

    /// <inheritdoc/>
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        WorkflowDraw.Prepare(g);
        Rectangle all = ClientRectangle;
        WorkflowDraw.Fill(g, BackgroundColor, all, CornerRadius);
        TextFormatFlags flags = WorkflowDraw.SingleLine | (Mirrored ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : 0);
        if (!_headerBounds.IsEmpty)
        {
            WorkflowDraw.Text(g, Title, TitleFont, _titleBounds, WorkflowDraw.Fade(TextColor, Enabled), flags);
            WorkflowDraw.Text(g, Subtitle, SmallFont(Font), _subtitleBounds, WorkflowDraw.Fade(MutedColor, Enabled), flags);
            using SolidBrush line = new(LineColor);
            g.FillRectangle(line, _headerBounds.Left, _headerBounds.Bottom - 1, _headerBounds.Width, 1);
        }

        if (!_inputFrame.IsEmpty)
        {
            WorkflowDraw.Fill(g, InputColor, _inputFrame, BubbleRadius);
            WorkflowDraw.Border(g, _input.Focused ? AccentColor : WorkflowDraw.C("ChatBox.Input.Border", "#8390AA", "#6C7791"), _inputFrame, BubbleRadius);
        }

        WorkflowDraw.Border(g, BorderColor, all, CornerRadius);
        base.OnPaint(e);
    }

    internal void InputFocusChanged() => Invalidate(Rectangle.Inflate(_inputFrame, 1, 1));

    private void ViewChanged()
    {
        UpdateColors();
        _list.UpdateView();
        PerformLayout();
    }

    /// <inheritdoc/>
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        ViewChanged();
    }

    /// <inheritdoc/>
    protected override void OnForeColorChanged(EventArgs e)
    {
        base.OnForeColorChanged(e);
        ViewChanged();
    }

    /// <inheritdoc/>
    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        ViewChanged();
    }

    /// <inheritdoc/>
    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        ViewChanged();
    }

    /// <inheritdoc/>
    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        UpdateColors();
    }

    /// <inheritdoc/>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateColors();
        UpdateAttachments();
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip?.Dispose();
            _toolMenu?.Dispose();

            // The collections can live longer than the control.
            _messages.CollectionChanged -= MessagesCollectionChanged;
            _typingUsers.CollectionChanged -= TypingUsersCollectionChanged;
            _suggestions.CollectionChanged -= SuggestionsCollectionChanged;
            _list.Detach();
            foreach (ChatBoxAttachmentPart file in _watched)
            {
                file.PropertyChanged -= AttachmentChanged;
            }

            _watched.Clear();
        }

        base.Dispose(disposing);
    }

    // -----------------------------------------------------------------------------------------------------
    // Header and empty view
    // -----------------------------------------------------------------------------------------------------

    private void UpdateHeader()
    {
        PerformLayout();
        Invalidate();
    }

    private void UpdateEmpty()
    {
        bool empty = _messages is not { Count: > 0 };
        if (_emptyView is not null && _emptyView.Visible != empty)
        {
            _emptyView.Visible = empty;
        }

        if (empty && _emptyView is not null)
        {
            _emptyView.BringToFront();
        }

        _list.Invalidate();
    }

    // -----------------------------------------------------------------------------------------------------
    // Tools
    // -----------------------------------------------------------------------------------------------------

    private void UpdateTools()
    {
        ChatBoxTool[] tools = Tools.Where(t => t.Placement != ChatBoxToolPlacement.Message && t.IsVisible).ToArray();

        // The buttons of the tools that stay are kept, with the keyboard focus.
        foreach (ChatBoxButton gone in _toolButtons.Where(b => !tools.Contains(b.Tool)).ToArray())
        {
            _toolButtons.Remove(gone);
            Controls.Remove(gone);
            gone.Dispose();
        }

        foreach (ChatBoxTool tool in tools)
        {
            if (ToolButton(tool) is not { } button)
            {
                button = new ChatBoxButton(this, ChatBoxButtonStyle.Tool) { Tool = tool };
                button.Click += ToolButtonClick;
                _toolButtons.Add(button);
                Controls.Add(button);
            }

            bool icon = ChatBoxIcon.Exists(tool.Icon);
            button.Icon = tool.Icon;
            button.Text = tool.Text;
            button.Enabled = tool.IsEnabled;
            button.IsToggle = tool.Kind == ChatBoxToolKind.Toggle;
            button.IsChecked = button.IsToggle && tool.IsChecked;
            SetToolTip(button, icon ? tool.Text : null);
        }

        _toolButtons.Sort((a, b) => Tools.IndexOf(a.Tool).CompareTo(Tools.IndexOf(b.Tool)));
        UpdateHeader();
    }

    /// <summary>The button of a tool of the header or the input, or null.</summary>
    internal ChatBoxButton ToolButton(ChatBoxTool tool) => _toolButtons.Find(b => ReferenceEquals(b.Tool, tool));

    private void ToolButtonClick(object sender, EventArgs e)
    {
        var button = (ChatBoxButton)sender;
        ChatBoxTool tool = button.Tool;
        switch (tool.Kind)
        {
            case ChatBoxToolKind.Menu:
                ShowMenu(tool, null, button, new Point(Mirrored ? button.Width : 0, button.Height));
                return;
            case ChatBoxToolKind.Toggle:
                tool.IsChecked = !tool.IsChecked;
                break;
        }

        ClickTool(tool, null);
    }

    /// <summary>Shows the menu of a tool. Its items raise <see cref="ToolClick"/>.</summary>
    internal void ShowMenu(ChatBoxTool tool, ChatBoxMessage message, Control control, Point location)
    {
        _toolMenu?.Dispose();
        _toolMenu = new ContextMenuStrip { RightToLeft = RightToLeft };
        AddItems(_toolMenu.Items, tool, message);
        _toolMenu.Show(control, location, Mirrored ? ToolStripDropDownDirection.BelowLeft : ToolStripDropDownDirection.BelowRight);
    }

    internal ContextMenuStrip ToolMenu => _toolMenu;

    private void AddItems(ToolStripItemCollection items, ChatBoxTool tool, ChatBoxMessage message)
    {
        foreach (ChatBoxTool item in tool.Items.Where(i => i.IsVisible))
        {
            bool toggle = item.Kind == ChatBoxToolKind.Toggle;
            var entry = new ToolStripMenuItem
            {
                // A text, not an access key.
                Text = item.Text.Replace("&", "&&", StringComparison.Ordinal),
                AccessibleName = item.Text,
                Enabled = item.IsEnabled,
                Checked = toggle && (message is null ? item.IsChecked : message.CheckedTools.Contains(item.Name)),
                Image = ChatBoxIcon.Get(item.Icon, ModernTheme.System(KnownColor.MenuText)),
                Tag = item,
            };
            if (item.Kind == ChatBoxToolKind.Menu)
            {
                AddItems(entry.DropDownItems, item, message);
            }
            else
            {
                entry.Click += (s, e) =>
                {
                    if (toggle && message is null)
                    {
                        item.IsChecked = !item.IsChecked;
                    }
                    else if (toggle && !message.CheckedTools.Remove(item.Name))
                    {
                        message.CheckedTools.Add(item.Name);
                    }

                    ClickTool(item, message);
                };
            }

            items.Add(entry);
        }
    }

    // -----------------------------------------------------------------------------------------------------
    // Suggestions
    // -----------------------------------------------------------------------------------------------------

    private void UpdateSuggestions()
    {
        foreach (ChatBoxButton old in _suggestionButtons)
        {
            Controls.Remove(old);

            // It can be the one that was clicked.
            if (IsHandleCreated)
            {
                BeginInvoke(old.Dispose);
            }
            else
            {
                old.Dispose();
            }
        }

        _suggestionButtons.Clear();
        foreach (string text in _suggestions)
        {
            var button = new ChatBoxButton(this, ChatBoxButtonStyle.Suggestion) { Text = text };
            button.Click += (s, e) => Send(text);
            _suggestionButtons.Add(button);
            Controls.Add(button);
        }

        PerformLayout();
    }

    internal IReadOnlyList<ChatBoxButton> SuggestionButtons => _suggestionButtons;

    // -----------------------------------------------------------------------------------------------------
    // Input
    // -----------------------------------------------------------------------------------------------------

    internal ChatBoxInput Input => _input;

    internal ChatBoxButton SendButton => _send;

    internal ChatBoxButton AttachButton => _attach;

    internal bool ShowsDropHint => _dropHint is { Visible: true };

    private void UpdateInput()
    {
        if (_send is null)
        {
            return;
        }

        if (_input.Text.ReplaceLineEndings("\n") != _inputText)
        {
            _updatingInput = true;
            try
            {
                _input.Text = _inputText.ReplaceLineEndings("\r\n");
                _input.SelectionStart = _input.TextLength;
                _input.ScrollToCaret();
            }
            finally
            {
                _updatingInput = false;
            }
        }

        string placeholder = ControlText.Get("ChatBoxPlaceholder", Placeholder);
        _input.Placeholder = placeholder;
        _input.AccessibleName = string.IsNullOrEmpty(placeholder) ? ControlText.Get("ChatBoxMessage", null) : placeholder;
        string attach = ControlText.Get("ChatBoxAttach", null);
        _attach.Text = attach;
        SetToolTip(_attach, attach);
        string name = ControlText.Get(IsBusy ? "ChatBoxStop" : "ChatBoxSend", null);
        _send.Text = name;
        _send.Icon = IsBusy ? ChatBoxIcon.Stop : ChatBoxIcon.Send;
        _send.Enabled = IsBusy || ((_inputText.Trim().Length > 0 || Attachments.Count > 0) && AttachmentsReady);
        SetToolTip(_send, name);
        PerformLayout();
    }

    /// <summary>A key in the input. Returns whether it sent the message.</summary>
    internal bool HandleEnter(Keys keyData)
    {
        if ((keyData & Keys.KeyCode) != Keys.Enter)
        {
            return false;
        }

        Keys modifiers = keyData & Keys.Modifiers;
        if (SendOnEnter ? modifiers is Keys.None or Keys.Control : modifiers == Keys.Control)
        {
            Send();
            return true;
        }

        return false;
    }

    private void SendClick(object sender, EventArgs e)
    {
        if (IsBusy)
        {
            OnStopClick(EventArgs.Empty);
        }
        else
        {
            Send();
            FocusInput();
        }
    }

    private void ShowDropHint(bool show)
    {
        if (show == ShowsDropHint)
        {
            return;
        }

        if (show && _dropHint is null)
        {
            _dropHint = new DropHint(this) { Visible = false };
            Controls.Add(_dropHint);
        }

        if (show)
        {
            _dropHint.Bounds = ClientRectangle;
            _dropHint.BringToFront();
        }

        _dropHint.Visible = show;
    }

    /// <summary>Covers the chat while files are dragged over it.</summary>
    private sealed class DropHint : Control
    {
        private readonly ChatBox _chat;

        internal DropHint(ChatBox chat)
        {
            _chat = chat;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            WorkflowDraw.Prepare(g);
            WorkflowDraw.Fill(g, BackgroundColor, ClientRectangle, _chat.CornerRadius);
            WorkflowDraw.Border(g, AccentColor, Rectangle.Inflate(ClientRectangle, -8, -8), _chat.BubbleRadius, 2);
            TextRenderer.DrawText(g, ControlText.Get("ChatBoxAttachDrop", null), VisualPaint.Resize(Font, VisualPaint.Pixels(Font) * 1.3f, FontStyle.Bold), Rectangle.Inflate(ClientRectangle, -24, -24), _chat.TextColor,
                WorkflowDraw.Wrap | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | (_chat.Mirrored ? TextFormatFlags.RightToLeft : 0));
        }
    }
}
