// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms.Suite;

// The field: where its parts are, how they are drawn, and the mouse and keyboard in it.
public partial class LookupBox
{
    private const int Inset = 3;
    private const int LineGap = 3;
    private const int CloseWidth = 15;

    /// <summary>What is at a point of the field.</summary>
    internal enum Part
    {
        None,
        Button,
        Clear,
        Token,
        TokenClose,
        More,
    }

    /// <summary>A selected item in a box of its own.</summary>
    internal readonly record struct Token(Rectangle Bounds, string Text);

    private readonly List<Token> _tokens = [];
    private Rectangle _button;
    private Rectangle _clear;
    private Rectangle _more;
    private Rectangle _summary;
    private string _summaryText = string.Empty;
    private (Part Part, int Token) _hotPart = (Part.None, -1);
    private int _currentToken = -1;
    private int _lines = 1;
    private bool _arranging;
    private bool _writing;

    /// <summary>The tokens that the field has room for.</summary>
    internal IReadOnlyList<Token> ShownTokens => _tokens;

    /// <summary>The field that the user writes in.</summary>
    internal TextBox Editor => _box;

    private bool IsRtl => RightToLeft == RightToLeft.Yes;

    private bool CanWrite => !_readOnly && _searchMode != LookupSearchMode.None;

    /// <inheritdoc/>
    protected override Size DefaultSize => new(160, PreferredHeight);

    /// <summary>The height of a field with one line, that of the other fields with the same font.</summary>
    [Browsable(false)]
    public int PreferredHeight => EffectiveVisualStylesMode >= VisualStylesMode.Net11
        ? ModernControlVisualStyles.GetSingleLineTextBoxPreferredHeight(Font.Height, BorderStyle.Fixed3D, Application.SystemVisualSettings.FocusBorderMetrics, Application.SystemVisualSettings.TextScaleFactor, DeviceDpiInternal)
        : FontHeight + 7;

    private int LineHeight => PreferredHeight - (Inset * 2);

    /// <inheritdoc/>
    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
        => base.SetBoundsCore(x, y, width, PreferredHeight + ((_lines - 1) * (LineHeight + LineGap)), specified);

    /// <inheritdoc/>
    public override Size GetPreferredSize(Size proposedSize) => new(Math.Max(Width, MinimumSize.Width), Height);

    /// <inheritdoc/>
    [AmbientValue(typeof(Color), "Empty")]
    public override Color BackColor
    {
        get => ShouldSerializeBackColor() ? base.BackColor : SystemColors.Window;
        set => base.BackColor = value;
    }

    /// <inheritdoc/>
    [AmbientValue(typeof(Color), "Empty")]
    public override Color ForeColor
    {
        get => ShouldSerializeForeColor() ? base.ForeColor : SystemColors.WindowText;
        set => base.ForeColor = value;
    }

    /// <inheritdoc/>
    public override bool Focused => _box?.Focused == true;

    /// <summary>Finds the place of every part. The height follows the lines of tokens.</summary>
    private void ArrangeField()
    {
        if (_arranging || _box is null)
        {
            return;
        }

        _arranging = true;
        try
        {
            int lines = ArrangeLine(ClientSize.Width);
            if (lines != _lines || Height != PreferredHeight + ((lines - 1) * (LineHeight + LineGap)))
            {
                _lines = lines;
                Height = 0;
                ArrangeLine(ClientSize.Width);
            }
        }
        finally
        {
            _arranging = false;
        }
    }

    private int ArrangeLine(int width)
    {
        int height = LineHeight, line = 0, x = 0, gap = 3;
        int buttonWidth = Math.Min(SystemInformation.NTClassicScrollBarSize, Math.Max(0, width - 2));
        _button = Mirror(new Rectangle(width - 1 - buttonWidth, 1, buttonWidth, PreferredHeight - 2));
        int end = width - 1 - buttonWidth;
        bool clears = _showClear && AllowClear && !_readOnly && Enabled && _entries.Count > 0;
        _clear = clears ? Mirror(new Rectangle(end - CloseWidth - 1, Inset, CloseWidth, height)) : Rectangle.Empty;
        end -= clears ? CloseWidth + 2 : 1;
        int room = Math.Max(0, end - Inset);
        int write = CanWrite ? Math.Min(48, room / 3) : 0;
        _tokens.Clear();
        _more = _summary = Rectangle.Empty;
        _summaryText = string.Empty;
        if (_mode == LookupSelectionMode.Multiple && _entries.Count > 0)
        {
            if (_selectionDisplay == LookupSelectionDisplay.Tokens)
            {
                for (int i = 0; i < _entries.Count; i++)
                {
                    string text = TextOf(_entries[i]);
                    int wanted = Math.Min(room, VisualPaint.Measure(text, Font).Width + 10 + (_readOnly ? 0 : CloseWidth));
                    int after = i < _entries.Count - 1 ? MoreWidth(_entries.Count - i - 1) + gap : 0;
                    if (x > 0 && line < _maxTokenLines - 1 && x + wanted > room)
                    {
                        (x, line) = (0, line + 1);
                    }

                    int free = room - x - (line == _maxTokenLines - 1 ? write + after : 0);
                    if (wanted > free)
                    {
                        // The first one is made narrower, the others are counted.
                        if (x > 0 || free < 40)
                        {
                            int rest = _entries.Count - i;
                            _more = Mirror(new Rectangle(Inset + x, TopOf(line), Math.Min(MoreWidth(rest), room - x), height));
                            _summaryText = MoreText(rest);
                            x += _more.Width + gap;
                            break;
                        }

                        wanted = free;
                    }

                    _tokens.Add(new Token(Mirror(new Rectangle(Inset + x, TopOf(line), wanted, height)), text));
                    x += wanted + gap;
                }

                if (x > 0 && room - x < write && line < _maxTokenLines - 1)
                {
                    (x, line) = (0, line + 1);
                }
            }
            else
            {
                _summaryText = _selectionDisplay == LookupSelectionDisplay.Count && _entries.Count > 1 ? SuiteText.Format("Lookup_Count", _entries.Count)
                    : string.Join(", ", _entries.Take(50).Select(TextOf));
                int wanted = Math.Min(room - write, VisualPaint.Measure(_summaryText, Font).Width + 4);
                _summary = Mirror(new Rectangle(Inset, TopOf(0), Math.Max(0, wanted), height));
                x = wanted + gap;
            }
        }

        if (_currentToken >= _tokens.Count)
        {
            _currentToken = -1;
        }

        // (without a border it is as high as its text, and writes it a pixel lower than the tokens do theirs)
        int boxHeight = Math.Min(_box.PreferredHeight, height);
        _box.PlaceholderText = _entries.Count == 0 ? _placeholder : string.Empty;
        _box.Bounds = Mirror(new Rectangle(Inset + x + (x == 0 ? 1 : 0), TopOf(line) + ((height - boxHeight) / 2) - 1, Math.Max(0, room - x - 1), boxHeight));
        return line + 1;

        int TopOf(int line) => Inset + (line * (height + LineGap));

        Rectangle Mirror(Rectangle r) => IsRtl ? r with { X = width - r.Right } : r;
    }

    private static string MoreText(int count) => "+" + count.ToString("N0", Globalization.CultureInfo.CurrentCulture);

    private int MoreWidth(int count) => VisualPaint.Measure(MoreText(count), Font).Width + 8;

    private Rectangle CloseBounds(Token token)
        => _readOnly ? Rectangle.Empty : new Rectangle(IsRtl ? token.Bounds.X + 1 : token.Bounds.Right - CloseWidth - 1, token.Bounds.Y, CloseWidth, token.Bounds.Height);

    private (Part Part, int Token) PartAt(Point p)
    {
        if (_clear.Contains(p))
        {
            return (Part.Clear, -1);
        }

        if (_more.Contains(p))
        {
            return (Part.More, -1);
        }

        for (int i = 0; i < _tokens.Count; i++)
        {
            if (_tokens[i].Bounds.Contains(p))
            {
                return (CloseBounds(_tokens[i]).Contains(p) ? Part.TokenClose : Part.Token, i);
            }
        }

        return _button.Contains(p) ? (Part.Button, -1) : (Part.None, -1);
    }

    /// <summary>The text box goes with the properties of the field.</summary>
    private void SyncBox()
    {
        _box.ReadOnly = !CanWrite;
        _box.Cursor = CanWrite || _readOnly ? Cursors.IBeam : Cursors.Default;
        SyncColors();
        ShowSelection();
    }

    private void SyncColors()
    {
        _box.BackColor = Enabled ? BackColor : SystemColors.Control;
        _box.ForeColor = ForeColor;
        Invalidate();
    }

    private void Write(string text)
    {
        if (_box.Text == text)
        {
            return;
        }

        _writing = true;
        try
        {
            _box.Text = text;
            if (_box.Focused)
            {
                _box.SelectAll();
            }
        }
        finally
        {
            _writing = false;
        }
    }

    // ---- What the field hears of ----

    /// <inheritdoc/>
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ArrangeField();
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        ArrangeField();
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        DroppedDown = false;
        ArrangeField();
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ShowSelection();
    }

    /// <inheritdoc/>
    protected override void OnHandleDestroyed(EventArgs e)
    {
        CloseList(settle: false);
        base.OnHandleDestroyed(e);
    }

    /// <inheritdoc/>
    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        DroppedDown = false;
        SyncColors();
        ArrangeField();
    }

    /// <inheritdoc/>
    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        SyncColors();
    }

    /// <inheritdoc/>
    protected override void OnForeColorChanged(EventArgs e)
    {
        base.OnForeColorChanged(e);
        SyncColors();
    }

    /// <inheritdoc/>
    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        SyncColors();
        ArrangeField();
    }

    internal override void NTOnSetFocus() => _box.Focus();

    /// <inheritdoc/>
    protected internal override void OnLeave(EventArgs e)
    {
        Settle();
        CloseList(settle: false);
        _currentToken = -1;
        base.OnLeave(e);
    }

    private void OnBoxFocusChanged()
    {
        if (!_box.Focused)
        {
            // Another window has the keyboard now, or another field.
            _currentToken = -1;
        }

        Invalidate();
    }

    // ---- Drawing ----

    private bool IsHot => IsHandleCreated && Enabled && ClientRectangle.Contains(PointToClient(MousePosition));

    /// <inheritdoc/>
    protected override void OnPaint(PaintEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        Graphics g = e.Graphics;
        Rectangle client = ClientRectangle;
        int state = !Enabled ? 4 : Focused || DroppedDown ? 3 : IsHot ? 2 : 1;
        g.FillRectangle(NTThemeBrushes.Brush(NTTheme.Resolve(Parent?.BackColor ?? SystemColors.Control)), client);
        NTVisualStyles.DrawBackground(g, "COMBOBOX", 4, state, client);
        Color back = NTTheme.Resolve(_box.BackColor);
        Rectangle inside = NTVisualStyles.GetContentRectangle("COMBOBOX", 4, state, client);
        g.FillRectangle(NTThemeBrushes.Brush(back), inside.Width > 0 && inside.Height > 0 && client.Contains(inside) ? inside : Rectangle.Inflate(client, -2, -2));
        Color text = NTTheme.Resolve(Enabled ? ForeColor : SystemColors.GrayText);
        for (int i = 0; i < _tokens.Count; i++)
        {
            PaintToken(g, i, back, text);
        }

        TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
            | TextFormatFlags.PreserveGraphicsClipping | (IsRtl ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : TextFormatFlags.Left);
        if (!_more.IsEmpty)
        {
            bool hot = _hotPart.Part == Part.More;
            VisualPaint.FillRound(g, VisualPaint.Mix(text, back, hot ? 0.16 : 0.08), _more, 4);
            TextRenderer.DrawText(g, _summaryText, Font, _more, text, (flags & ~(TextFormatFlags.Right | TextFormatFlags.EndEllipsis)) | TextFormatFlags.HorizontalCenter);
        }

        if (!_summary.IsEmpty)
        {
            TextRenderer.DrawText(g, _summaryText, Font, Rectangle.Inflate(_summary, -1, 0), text, flags);
        }

        if (!_clear.IsEmpty)
        {
            PaintCross(g, _clear, _hotPart.Part == Part.Clear, back, text);
        }

        int button = !Enabled || _readOnly ? 4 : DroppedDown ? 3 : _hotPart.Part == Part.Button ? 2 : 1;
        NTVisualStyles.DrawBackground(g, "COMBOBOX", IsRtl ? 7 : 6, button, _button);
        base.OnPaint(e);
    }

    private void PaintToken(Graphics g, int index, Color back, Color text)
    {
        Token token = _tokens[index];
        bool current = index == _currentToken && Focused, hot = _hotPart.Part is Part.Token or Part.TokenClose && _hotPart.Token == index;
        bool dark = back.GetBrightness() < 0.5;
        Color accent = Enabled ? NTTheme.Accent : text;
        Color fill = VisualPaint.Mix(accent, back, (current ? 0.5 : hot ? 0.28 : 0.18) + (dark ? 0.1 : 0));
        VisualPaint.FillRound(g, fill, token.Bounds, 4);
        if (current)
        {
            VisualPaint.StrokeRound(g, accent, new RectangleF(token.Bounds.X + 0.5f, token.Bounds.Y + 0.5f, token.Bounds.Width - 1, token.Bounds.Height - 1), 4);
        }

        Rectangle close = CloseBounds(token);
        Rectangle place = Rectangle.Inflate(token.Bounds, -5, 0);
        place = new Rectangle(IsRtl ? place.X + close.Width : place.X, place.Y, Math.Max(0, place.Width - close.Width + 1), place.Height);
        TextRenderer.DrawText(g, token.Text, Font, place, text, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter
            | TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsClipping | (IsRtl ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : TextFormatFlags.Left));
        if (!close.IsEmpty)
        {
            PaintCross(g, close, _hotPart.Part == Part.TokenClose && hot, fill, text);
        }
    }

    private static void PaintCross(Graphics g, Rectangle bounds, bool hot, Color back, Color text)
    {
        Rectangle box = new(bounds.X + ((bounds.Width - 13) / 2), bounds.Y + ((bounds.Height - 13) / 2), 13, 13);
        if (hot)
        {
            VisualPaint.FillRound(g, VisualPaint.Mix(text, back, 0.18), box, 3);
        }

        NTThemePainter.DrawGlyph(g, NTGlyph.Close, Rectangle.Inflate(box, -3, -3), VisualPaint.Mix(text, back, hot ? 1 : 0.65), 1.1f);
    }

    // ---- The mouse ----

    /// <inheritdoc/>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (CanFocus && !Focused)
        {
            _box.Focus();
        }

        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled)
        {
            return;
        }

        (Part part, int token) = PartAt(e.Location);
        if (_readOnly)
        {
            return;
        }

        switch (part)
        {
            case Part.Clear:
                ClearByUser();
                break;
            case Part.TokenClose:
                RemoveAt(token);
                break;
            case Part.Token:
                _currentToken = token;
                Invalidate();
                break;
            case Part.More:
                ShowSelectedOnly();
                break;
            case Part.Button:
                ToggleList();
                break;
            default:
                if (!CanWrite)
                {
                    ToggleList();
                }

                break;
        }
    }

    /// <summary>A click on the text of a field that nobody can write in opens the list too.</summary>
    private void OnBoxMouseDown(MouseEventArgs e)
    {
        _currentToken = -1;
        if (e.Button == MouseButtons.Left && !CanWrite && !_readOnly)
        {
            ToggleList();
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseMove(e);
        SetHotPart(PartAt(e.Location));
    }

    /// <inheritdoc/>
    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        SetHotPart((Part.None, -1));
        Invalidate();
    }

    private void SetHotPart((Part Part, int Token) part)
    {
        if (_hotPart != part)
        {
            _hotPart = part;
            Invalidate();
        }
    }

    // ---- The keyboard ----

    /// <summary>Whether a key is for the field, not for the buttons of the form.</summary>
    private bool WantsKey(Keys keyData) => (keyData & Keys.KeyCode) switch
    {
        Keys.Escape => DroppedDown || _searching,
        Keys.Enter => DroppedDown || (_searching && _box.TextLength > 0),
        _ => false,
    };

    /// <summary>Tab takes what was searched for, then the focus goes on.</summary>
    private void OnTab()
    {
        if (DroppedDown && _searching && _box.Text.AsSpan().Trim().Length > 0 && _grid.CurrentItem is { } row && _grid.IsRowUsable(row) && !IsSelected(row.Item))
        {
            Take(row.Item);
        }
    }

    private void OnBoxKeyDown(KeyEventArgs e)
    {
        OnKeyDown(e);
        if (e.Handled || _readOnly)
        {
            return;
        }

        Keys key = e.KeyCode;
        if (e.KeyData is Keys.F4 or (Keys.Alt | Keys.Down) or (Keys.Alt | Keys.Up))
        {
            ToggleList();
            Done();
            return;
        }

        if (e.Alt)
        {
            return;
        }

        if (TokenKey(e.KeyData))
        {
            Done();
            return;
        }

        if (!DroppedDown)
        {
            if (e.KeyData == Keys.Down || (e.KeyData == Keys.Space && !CanWrite))
            {
                DroppedDown = true;
                Done();
            }
            else if (key == Keys.Escape && _searching)
            {
                Revert();
                Done();
            }
            else if (key == Keys.Enter && _searching)
            {
                Settle();
                Done();
            }
            else if (key is Keys.Delete or Keys.Back && !CanWrite && _mode == LookupSelectionMode.Single)
            {
                ClearByUser();
                Done();
            }

            return;
        }

        bool empty = _box.TextLength == 0 || !CanWrite || (!_searching && _mode == LookupSelectionMode.Single);
        switch (key)
        {
            case Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown when e.Modifiers == 0:
                MoveInList(key);
                Done();
                break;
            case Keys.Home or Keys.End when e.Control || !CanWrite:
                MoveInList(key);
                Done();
                break;
            case Keys.Left or Keys.Right when _grid.Source.IsHierarchical && empty && e.Modifiers == 0:
                MoveInList(key);
                Done();
                break;
            case Keys.Enter when e.Control:
                TakeNew(_box.Text);
                Done();
                break;
            case Keys.Enter:
                TakeCurrent();
                Done();
                break;
            case Keys.Space when !CanWrite:
                TakeCurrent();
                Done();
                break;
            case Keys.Escape:
                Revert();
                DroppedDown = false;
                Done();
                break;
            case Keys.F6 when _mode == LookupSelectionMode.Multiple:
                ShowSelectedOnly();
                Done();
                break;
        }

        void Done() => e.Handled = e.SuppressKeyPress = true;
    }

    /// <summary>The keys that go over the tokens: they are before the text.</summary>
    private bool TokenKey(Keys key)
    {
        if (_mode != LookupSelectionMode.Multiple || _entries.Count == 0 || _box.SelectionLength > 0 || _box.SelectionStart > 0)
        {
            _currentToken = -1;
            return false;
        }

        Keys back = IsRtl ? Keys.Right : Keys.Left, forward = IsRtl ? Keys.Left : Keys.Right;
        bool list = DroppedDown && _grid.Source.IsHierarchical && _currentToken < 0;
        if (key == back && !list && _tokens.Count > 0)
        {
            GoToToken(_currentToken < 0 ? _tokens.Count - 1 : Math.Max(0, _currentToken - 1));
            return true;
        }

        if (_currentToken < 0)
        {
            if (key == Keys.Back && _box.TextLength == 0)
            {
                RemoveAt(_entries.Count - 1);
                return true;
            }

            return false;
        }

        if (key == forward || key == Keys.End)
        {
            GoToToken(key == Keys.End || _currentToken + 1 >= _tokens.Count ? -1 : _currentToken + 1);
            return true;
        }

        if (key == Keys.Home)
        {
            GoToToken(0);
            return true;
        }

        if (key is Keys.Delete or Keys.Back)
        {
            int at = _currentToken;
            RemoveAt(at);
            GoToToken(Math.Min(at, _tokens.Count - 1));
            return true;
        }

        if ((key & Keys.KeyCode) is not (Keys.ShiftKey or Keys.ControlKey or Keys.Menu))
        {
            GoToToken(-1);
        }

        return false;
    }

    private void GoToToken(int index)
    {
        _currentToken = index;
        Invalidate();
        if (index >= 0)
        {
            Announce(_tokens[index].Text);
        }
    }

    /// <summary>A letter in a field that nobody can write in.</summary>
    private void OnBoxKeyPress(KeyPressEventArgs e)
    {
        OnKeyPress(e);
        if (!e.Handled && !_readOnly && !CanWrite && !char.IsControl(e.KeyChar))
        {
            DroppedDown = true;
            _grid.TypeLetter(e.KeyChar);
            e.Handled = true;
        }
    }

    private void RemoveAt(int index)
    {
        if (index >= 0 && index < _entries.Count && !_readOnly && (AllowClear || _entries.Count > 1))
        {
            string text = TextOf(_entries[index]);
            List<Entry> rest = [.. _entries];
            rest.RemoveAt(index);
            Change(rest, byUser: true);
            Announce(SuiteText.Format("Lookup_Removed", text));
        }
    }

    private void ClearByUser()
    {
        if (AllowClear && !_readOnly && _entries.Count > 0)
        {
            Change([], byUser: true);
        }
    }

    private void Announce(string text)
    {
        if (IsHandleCreated)
        {
            AccessibilityObject.RaiseAutomationNotification(Automation.AutomationNotificationKind.Other, Automation.AutomationNotificationProcessing.ImportantMostRecent, text);
        }
    }

    /// <summary>The text box in the field.</summary>
    private sealed class LookupEdit : TextBox
    {
        private readonly LookupBox _owner;

        internal LookupEdit(LookupBox owner)
        {
            _owner = owner;
            BorderStyle = BorderStyle.None;
            NTShowsPlaceholderWithFocus = true;
            Name = "text";
        }

        // (the modern text box draws a field of its own)
        public override VisualStylesMode VisualStylesMode
        {
            get => VisualStylesMode.Classic;
            set { }
        }

        protected override bool IsInputKey(Keys keyData) => _owner.WantsKey(keyData) || base.IsInputKey(keyData);

        /// <summary>The text box would select its text, before the list hears of the key.</summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.A) && TextLength == 0 && _owner is { DroppedDown: true, SelectionMode: LookupSelectionMode.Multiple })
            {
                _owner.ToggleAll();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData is Keys.Tab or (Keys.Shift | Keys.Tab))
            {
                _owner.OnTab();
            }

            return base.ProcessDialogKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            _owner.OnBoxKeyDown(e);
            if (!e.Handled)
            {
                base.OnKeyDown(e);
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            _owner.OnKeyUp(e);
            base.OnKeyUp(e);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            _owner.OnBoxKeyPress(e);
            if (!e.Handled)
            {
                base.OnKeyPress(e);
            }
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            if (!_owner._writing)
            {
                _owner.OnUserText();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _owner.OnBoxMouseDown(e);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _owner.Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _owner.Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            _owner.OnBoxFocusChanged();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            _owner.OnBoxFocusChanged();
        }

        protected override AccessibleObject CreateAccessibilityInstance() => new EditObject(_owner, this);
    }
}
