// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

// The client side of the CommandPalette (wisej.web.CommandPalette.js / CommandPalette.mixin.theme): a popup
// (Control.NTShowPopup) over the active form with a search box (the ported TextBox), grouped results and keyboard
// navigation. The Shortcut is an application-wide key filter (Application.AddMessageFilter).
public partial class CommandPalette
{
    private PalettePopup? _popup;
    private ShortcutFilter? _filter;
    private bool _disposed;
    private Control? _previousFocus;
    private CommandListener? _commands;

    private bool IsDisposed => _disposed;

    private void InitializeView()
    {
        _filter = new ShortcutFilter(this);
        Application.AddMessageFilter(_filter);
    }

    private void ReleaseView()
    {
        _disposed = true;
        _commands?.Release();
        if (_filter is not null)
        {
            Application.RemoveMessageFilter(_filter);
            _filter = null;
        }

        if (_popup is not null)
        {
            _popup.Dispose();
            _popup = null;
        }
    }

    /// <summary>The Wisej "Update()" (send the palette to the browser): show, refresh or hide the popup.</summary>
    private void UpdateView()
    {
        if (_disposed)
        {
            return;
        }

        if (!isOpen || !enabled)
        {
            HidePopup();
            return;
        }

        if (_popup is { IsDisposed: false } popup && popup.NTIsPopupOpen)
        {
            popup.Refresh(opening: false);
            return;
        }

        ShowPopup();
    }

    private void ShowPopup()
    {
        Form? owner = Form.ActiveForm ?? Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Visible && !f.IsDisposed);
        if (owner is null)
        {
            return;
        }

        if (_popup is null || _popup.IsDisposed)
        {
            _popup = new PalettePopup(this);
        }

        Control? focused = owner.ActiveControl;
        while (focused is ContainerControl { ActiveControl: { } inner })
        {
            focused = inner;
        }

        _previousFocus = focused;
        _popup.Open(owner, query);
    }

    // The commands of the listed entries, only while the palette is open: they can live longer than the palette.
    private void ListenToCommands(IEnumerable<PaletteCommand> items)
    {
        _commands ??= new CommandListener(UpdateView);
        _commands.Release();
        foreach (PaletteCommand item in items)
        {
            if (item.Command is not null)
            {
                _commands.Listen(item.Command);
            }
        }
    }

    private void HidePopup()
    {
        _commands?.Release();
        if (_popup is { IsDisposed: false } popup && popup.NTIsPopupOpen)
        {
            popup.NTHidePopup();
            Control? previous = _previousFocus;
            _previousFocus = null;
            if (previous is { IsDisposed: false, Enabled: true, Visible: true })
            {
                previous.Focus();
            }
        }
    }

    /// <summary>The open popup (tests).</summary>
    internal Control? PopupControl => _popup is { IsDisposed: false } popup && popup.NTIsPopupOpen ? popup : null;

    /// <summary>The search box of the popup (tests).</summary>
    internal TextBox? SearchBox => _popup?.Search;

    /// <summary>The visible result rows: text, enabled and selected (tests).</summary>
    internal IReadOnlyList<(string Group, string Text, bool Selected)> VisibleRows => _popup?.Snapshot() ?? [];

    // ---------------------------------------------------------------------------------------------------------
    // Grouping (wisej.web.CommandPalette.groupItems)
    // ---------------------------------------------------------------------------------------------------------

    private List<(string Name, List<PaletteCommand> Items)> GroupItems(string text)
    {
        var source = filterMode == CommandFilterMode.Client ? commands.ToList() : results.ToList();
        var recentItems = recent.Where(item => item.CanRun && (filterMode == CommandFilterMode.Server || commands.Contains(item))).Take(maxRecent).ToList();
        if (showRecent && query.Length == 0 && minQueryLength == 0) source = recentItems.Concat(source).Distinct().ToList();
        var groups = new List<(string Name, List<PaletteCommand> Items)>();
        if (text.Trim().Length < minQueryLength) return groups;
        var items = source.Where(item => item != null && (filterMode == CommandFilterMode.Server || Matches(item, text))).ToList();
        var history = text.Length == 0 && showRecent ? recentItems.Where(item => items.Contains(item) && item.CanRun).ToList() : [];
        string recentName = ControlText.Get("CommandPaletteDefaultRecentText", RecentText);
        string commandsName = ControlText.Get("CommandPaletteDefaultCommandsText", CommandsText);
        if (history.Count > 0) groups.Add((recentName, history));
        foreach (var item in items)
        {
            if (history.Contains(item)) continue;
            string name = item.Category.Length > 0 ? item.Category : commandsName;
            int index = groups.FindIndex(g => g.Name == name && !ReferenceEquals(g.Items, history));
            if (index < 0)
            {
                groups.Add((name, [item]));
            }
            else
            {
                groups[index].Items.Add(item);
            }
        }

        return groups;
    }

    private string EmptyText(string text)
        => text.Trim().Length < minQueryLength
            ? string.Format(CultureInfo.CurrentCulture, minQueryLength == 1
                ? ControlText.Get("CommandPaletteDefaultMinimumCharacterText", MinimumCharacterText)
                : ControlText.Get("CommandPaletteDefaultMinimumCharactersText", MinimumCharactersText), minQueryLength)
            : ControlText.Get("CommandPaletteDefaultNoMatchingCommandsText", NoMatchingCommandsText);

    // ---------------------------------------------------------------------------------------------------------
    // Shortcut
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Opens the palette (or focuses its search box) when the Shortcut is pressed in any window.</summary>
    private sealed class ShortcutFilter(CommandPalette owner) : IMessageFilter
    {
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;

        public bool PreFilterMessage(ref Message m)
        {
            if ((m.Msg != WM_KEYDOWN && m.Msg != WM_SYSKEYDOWN) || owner._disposed || !owner.Enabled || owner.Shortcut == Keys.None)
            {
                return false;
            }

            Keys keyData = (Keys)(int)m.WParam | Control.ModifierKeys;
            if (keyData != owner.Shortcut)
            {
                return false;
            }

            if (owner._popup is { IsDisposed: false } popup && popup.NTIsPopupOpen)
            {
                popup.Search.Focus();
            }
            else
            {
                owner.ProcessOpen();
            }

            return true;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Popup
    // ---------------------------------------------------------------------------------------------------------

    private sealed class PalettePopup : Control
    {
        private const int HeaderHeight = 58;

        private sealed class RowView
        {
            public required PaletteCommand Command { get; init; }

            public int Group { get; init; }

            public Rectangle Bounds { get; set; }
        }

        private readonly CommandPalette _owner;
        private readonly List<RowView> _rows = [];
        private readonly List<(string Text, Rectangle Bounds)> _headings = [];
        private string? _empty;
        private Rectangle _emptyBounds;
        private Rectangle _list;
        private Rectangle _footer;
        private Rectangle _close;
        private int _contentHeight;
        private int _scroll;
        private int _selected = -1;
        private bool _syncing;
        private bool _closeHot;
        private int _hotRow = -1;

        internal PalettePopup(CommandPalette owner)
        {
            _owner = owner;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Search = new TextBox
            {
                BorderStyle = BorderStyle.None,
                MaxLength = 1024,
                Font = WorkflowDraw.Font(14),
            };
            Search.TextChanged += (s, e) =>
            {
                if (!_syncing)
                {
                    _owner.ProcessQuery(Search.Text);
                }
            };
            Search.KeyDown += OnSearchKeyDown;
            Controls.Add(Search);
        }

        internal TextBox Search { get; }

        // The palette has rounded corners (its Region): its window has an alpha channel from the start, so that the
        // corners are see-through on every platform.
        internal override bool NTIsTransparentSurface => true;

        // Colors (CommandPalette.mixin.theme)

        private static Color Back => WorkflowDraw.Surface("CommandPalette.Background");

        private static Color Border => WorkflowDraw.C("CommandPalette.Border", "#D4DAEA", "#454C60");

        private static Color Separator => WorkflowDraw.C("CommandPalette.Separator", "#EDF0F7", "#363C4D");

        private static Color Text => WorkflowDraw.C("CommandPalette.Text", "#13213B", "#E5E9F2");

        private static Color Muted => WorkflowDraw.C("CommandPalette.Muted", "#8190AB", "#8D99B3");

        private static Color Mark => WorkflowDraw.C("CommandPalette.Mark", "#8995AE", "#8D99B3");

        private static Color SelectedBack => WorkflowDraw.C("CommandPalette.Selected", "#EEF2FF", WorkflowDraw.Mix(WorkflowDraw.Surface("CommandPalette.Background"), Color.FromArgb(0x63, 0x66, 0xF1), 0.25f));

        private static Font BodyFont => WorkflowDraw.Font(14);

        private static Font DetailFont => WorkflowDraw.Font(12);

        private static Font MetaFont => WorkflowDraw.Mono(11);

        private static Font CategoryFont => WorkflowDraw.Mono(12);

        internal void Open(Form owner, string text)
        {
            _syncing = true;
            Search.Text = text;
            Search.SelectionStart = Search.TextLength;
            _syncing = false;
            _scroll = 0;
            _selected = -1;
            Search.PlaceholderText = ControlText.Get("CommandPaletteDefaultPlaceholderText", _owner.PlaceholderText);
            BuildRows();
            NTShowPopup(owner, Place(owner), new NTPopupOptions { TakesKeyboard = true });
            LayoutRows();
            Invalidate();
            Search.Focus();
        }

        /// <summary>The popup bounds: centered over the owner form, a third from the top (wisej _position).</summary>
        private Rectangle Place(Form owner)
        {
            Rectangle area = owner.RectangleToScreen(owner.ClientRectangle);
            int width = Math.Max(1, Math.Min(_owner.Width, area.Width - 32));

            int height = Math.Max(1, Math.Min(area.Height - 48, Math.Max(190, MeasureHeight(width))));
            return new Rectangle(area.X + Math.Max(0, (area.Width - width) / 2), area.Y + Math.Max(16, (area.Height - height) / 3), width, height);
        }

        internal void Refresh(bool opening)
        {
            Search.PlaceholderText = ControlText.Get("CommandPaletteDefaultPlaceholderText", _owner.PlaceholderText);
            BuildRows();
            if (NTPopupOwner is Form owner)
            {
                Rectangle bounds = Place(owner);
                if (bounds != Bounds)
                {
                    NTShowPopup(owner, bounds, NTPopup!.Options);
                }
            }

            LayoutRows();
            Invalidate();
        }

        private PaletteCommand? _selectedCommand;

        private void BuildRows()
        {
            PaletteCommand? previous = _selected >= 0 && _selected < _rows.Count ? _rows[_selected].Command : _selectedCommand;
            _rows.Clear();
            _headings.Clear();
            List<(string Name, List<PaletteCommand> Items)> groups = _owner.GroupItems(Search.Text);
            _owner.ListenToCommands(groups.SelectMany(g => g.Items));
            for (int g = 0; g < groups.Count; g++)
            {
                _headings.Add((groups[g].Name.ToUpper(CultureInfo.CurrentCulture), Rectangle.Empty));
                foreach (PaletteCommand command in groups[g].Items)
                {
                    _rows.Add(new RowView { Command = command, Group = g });
                }
            }

            _empty = _rows.Count == 0 ? _owner.EmptyText(Search.Text) : null;
            int index = previous is null ? -1 : _rows.FindIndex(r => ReferenceEquals(r.Command, previous) && r.Command.CanRun);
            _selected = index >= 0 ? index : _rows.FindIndex(r => r.Command.CanRun);
            _selectedCommand = _selected >= 0 ? _rows[_selected].Command : null;
        }

        private int MeasureHeight(int width)
        {
            int height = HeaderHeight + 12;
            int group = -1;
            foreach (RowView row in _rows)
            {
                if (row.Group != group)
                {
                    group = row.Group;
                    height += 10 + CategoryFont.Height + 4;
                }

                height += RowHeight(row.Command) + 2;
            }

            if (_empty is not null)
            {
                height += 40 + BodyFont.Height;
            }

            height += FooterHeight(width);
            return height + 2;
        }

        private int FooterHeight(int width)
            => 20 + WorkflowDraw.Measure(ControlText.Get("CommandPaletteDefaultKeyboardHelpText", _owner.KeyboardHelpText), MetaFont, Math.Max(1, width - 32)).Height + 1;

        private static int RowHeight(PaletteCommand command)
            => Math.Max(42, 16 + BodyFont.Height + (command.Description.Length > 0 ? 2 + DetailFont.Height : 0));

        private void LayoutRows()
        {
            int width = Width;
            Size close = WorkflowDraw.Measure(ControlText.Get("CommandPaletteDefaultEscapeText", _owner.EscapeText), MetaFont) + new Size(14, 6);
            _close = new Rectangle(width - 16 - close.Width, (HeaderHeight - close.Height) / 2, close.Width, close.Height);
            int searchHeight = Search.PreferredHeight;
            Search.Bounds = new Rectangle(16 + 18 + 10, (HeaderHeight - searchHeight) / 2, Math.Max(10, _close.X - 10 - 44), searchHeight);
            Search.BackColor = Back;
            Search.ForeColor = Text;

            int footerHeight = FooterHeight(width);
            _footer = new Rectangle(1, Height - 1 - footerHeight, width - 2, footerHeight);
            _list = new Rectangle(1, HeaderHeight, width - 2, Math.Max(0, _footer.Y - HeaderHeight));
            int y = 6;
            int group = -1;
            for (int i = 0; i < _rows.Count; i++)
            {
                RowView row = _rows[i];
                if (row.Group != group)
                {
                    group = row.Group;
                    _headings[group] = (_headings[group].Text, new Rectangle(8 + 10, y + 10, _list.Width - 36, CategoryFont.Height));
                    y += 10 + CategoryFont.Height + 4;
                }

                row.Bounds = new Rectangle(8, y, _list.Width - 16, RowHeight(row.Command));
                y += row.Bounds.Height + 2;
            }

            if (_empty is not null)
            {
                _emptyBounds = new Rectangle(8 + 12, y + 20, _list.Width - 40, BodyFont.Height);
                y += 40 + BodyFont.Height;
            }

            _contentHeight = y + 6;
            _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _contentHeight - _list.Height));
            EnsureSelectionVisible();
        }

        private void EnsureSelectionVisible()
        {
            if (_selected < 0 || _selected >= _rows.Count)
            {
                return;
            }

            Rectangle r = _rows[_selected].Bounds;
            int top = _selected == _rows.FindIndex(x => x.Group == _rows[_selected].Group) ? r.Y - 14 - CategoryFont.Height : r.Y;
            if (top < _scroll)
            {
                _scroll = Math.Max(0, top - 4);
            }
            else if (r.Bottom > _scroll + _list.Height)
            {
                _scroll = r.Bottom - _list.Height + 6;
            }
        }

        private void Select(int index)
        {
            _selected = index;
            _selectedCommand = index >= 0 && index < _rows.Count ? _rows[index].Command : null;
            EnsureSelectionVisible();
            Invalidate();
        }

        private void Execute(int index)
        {
            if (index < 0 || index >= _rows.Count || !_rows[index].Command.CanRun)
            {
                return;
            }

            _owner.ProcessExecute(_rows[index].Command, Search.Text);
        }

        private void Move(Keys key, bool shift)
        {
            int count = _rows.Count;
            if (count == 0)
            {
                return;
            }

            int direction = key == Keys.Up || (key == Keys.Tab && shift) ? -1 : 1;
            RowView? current = _selected >= 0 && _selected < count ? _rows[_selected] : null;
            for (int n = 1; n <= count; n++)
            {
                int index = ((Math.Max(_selected, 0) + direction * n) % count + count) % count;
                RowView row = _rows[index];
                if (row.Command.CanRun && (key != Keys.Tab || current is null || row.Group != current.Group))
                {
                    Select(index);
                    break;
                }
            }
        }

        private void OnSearchKeyDown(object? sender, KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Escape:
                    _owner.ProcessClose();
                    break;
                case Keys.Enter:
                    Execute(_selected);
                    break;
                case Keys.Up:
                case Keys.Down:
                    Move(e.KeyCode, e.Shift);
                    break;
                default:
                    return;
            }

            e.Handled = true;
            e.SuppressKeyPress = true;
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if ((keyData & Keys.KeyCode) == Keys.Tab && (keyData & (Keys.Control | Keys.Alt)) == 0)
            {
                Move(Keys.Tab, (keyData & Keys.Shift) != 0);
                return true;
            }

            if ((keyData & Keys.KeyCode) == Keys.Escape)
            {
                _owner.ProcessClose();
                return true;
            }

            return base.ProcessDialogKey(keyData);
        }

        internal override void NTOnPopupCloseRequested(NTPopupCloseReason reason) => _owner.ProcessClose();

        internal IReadOnlyList<(string Group, string Text, bool Selected)> Snapshot()
            => _rows.Select((r, i) => (_headings[r.Group].Text, r.Command.Text, i == _selected)).ToList();

        // Painting

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            using Drawing.Drawing2D.GraphicsPath shape = WorkflowDraw.RoundRect(new RectangleF(0, 0, Width, Height), 12);
            Region = new Region(shape);
            LayoutRows();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using SolidBrush back = new(Back);
            e.Graphics.FillRectangle(back, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            WorkflowDraw.Prepare(g);
            WorkflowDraw.Stroke(g, Border, new RectangleF(0, 0, Width, Height), 12, 1);
            using SolidBrush separator = new(Separator);
            g.FillRectangle(separator, 1, HeaderHeight - 1, Width - 2, 1);
            WorkflowDraw.Ring(g, Mark, new RectangleF(16, (HeaderHeight - 18) / 2f, 18, 18), 2);

            // The close button (ESC).
            WorkflowDraw.Fill(g, _closeHot ? WorkflowDraw.Mix(Back, Muted, 0.12f) : Back, _close, 3);
            WorkflowDraw.Stroke(g, Border, _close, 3, 1);
            WorkflowDraw.Text(g, ControlText.Get("CommandPaletteDefaultEscapeText", _owner.EscapeText), MetaFont, _close, Muted, WorkflowDraw.SingleLine | TextFormatFlags.HorizontalCenter);

            // Results.
            Region clip = g.Clip;
            g.SetClip(_list, Drawing.Drawing2D.CombineMode.Intersect);
            Drawing.Drawing2D.GraphicsState saved = g.Save();
            g.TranslateTransform(_list.X, _list.Y - _scroll);
            foreach ((string text, Rectangle bounds) in _headings)
            {
                WorkflowDraw.Text(g, text, CategoryFont, bounds, Muted, WorkflowDraw.SingleLine);
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                PaintRow(g, _rows[i], i);
            }

            if (_empty is not null)
            {
                WorkflowDraw.Text(g, _empty, BodyFont, _emptyBounds, Muted, WorkflowDraw.SingleLine);
            }

            g.Restore(saved);
            g.Clip = clip;
            if (_contentHeight > _list.Height && _list.Height > 0)
            {
                // A thin overlay scroll indicator.
                float thumb = Math.Max(24, _list.Height * (float)_list.Height / _contentHeight);
                float top = _list.Y + (_list.Height - thumb) * _scroll / (_contentHeight - _list.Height);
                WorkflowDraw.Fill(g, WorkflowDraw.Alpha(Muted, 0.45f), new RectangleF(Width - 7, top + 2, 4, thumb - 4), 2);
            }

            g.FillRectangle(separator, _footer.X, _footer.Y, _footer.Width, 1);
            WorkflowDraw.Text(g, ControlText.Get("CommandPaletteDefaultKeyboardHelpText", _owner.KeyboardHelpText), MetaFont,
                new Rectangle(16, _footer.Y + 11, Width - 32, _footer.Height - 20), Muted, WorkflowDraw.Wrap);
        }

        private void PaintRow(Graphics g, RowView row, int index)
        {
            PaletteCommand command = row.Command;
            bool enabled = command.CanRun;
            Rectangle r = row.Bounds;
            if (index == _selected)
            {
                WorkflowDraw.Fill(g, SelectedBack, r, 7);
            }
            else if (index == _hotRow && enabled)
            {
                WorkflowDraw.Fill(g, WorkflowDraw.Alpha(SelectedBack, 0.5f), r, 7);
            }

            float opacity = enabled ? 1 : 0.45f;
            RectangleF icon = new(r.X + 10, r.Y + (r.Height - 18) / 2f, 18, 18);
            if (WorkflowDraw.Icon(command.Icon) is { } image)
            {
                WorkflowDraw.DrawImage(g, image, icon);
            }
            else if (command.Icon.Length > 0)
            {
                ActionCard.PaintFallbackIcon(g, WorkflowDraw.Alpha(Mark, opacity), RectangleF.Inflate(icon, -1, -1));
            }
            else
            {
                WorkflowDraw.Ring(g, WorkflowDraw.Alpha(Mark, opacity), icon, 1);
            }

            int textX = r.X + 10 + 18 + 10;
            int shortcutWidth = command.Shortcut.Length > 0 ? Math.Min(100, WorkflowDraw.Measure(command.Shortcut, MetaFont).Width + 2) : 0;
            int textWidth = Math.Max(1, r.Right - 10 - (shortcutWidth > 0 ? shortcutWidth + 10 : 0) - textX);
            int textHeight = BodyFont.Height + (command.Description.Length > 0 ? 2 + DetailFont.Height : 0);
            int y = r.Y + (r.Height - textHeight) / 2;
            WorkflowDraw.Text(g, command.Text, BodyFont, new Rectangle(textX, y, textWidth, BodyFont.Height), WorkflowDraw.Alpha(Text, opacity));
            if (command.Description.Length > 0)
            {
                WorkflowDraw.Text(g, command.Description, DetailFont, new Rectangle(textX, y + BodyFont.Height + 2, textWidth, DetailFont.Height), WorkflowDraw.Alpha(Muted, opacity));
            }

            if (shortcutWidth > 0)
            {
                WorkflowDraw.Text(g, command.Shortcut, MetaFont, new Rectangle(r.Right - 10 - shortcutWidth, r.Y, shortcutWidth, r.Height), WorkflowDraw.Alpha(Muted, opacity), WorkflowDraw.SingleLine | TextFormatFlags.Right);
            }
        }

        // Mouse

        private int RowAt(Point p)
        {
            if (!_list.Contains(p))
            {
                return -1;
            }

            Point content = new(p.X - _list.X, p.Y - _list.Y + _scroll);
            return _rows.FindIndex(r => r.Bounds.Contains(content));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int row = RowAt(e.Location);
            bool closeHot = _close.Contains(e.Location);
            if (row != _hotRow || closeHot != _closeHot)
            {
                _hotRow = row;
                _closeHot = closeHot;
                if (row >= 0 && _rows[row].Command.CanRun)
                {
                    _selected = row; // pointerover selects
                    _selectedCommand = _rows[row].Command;
                }

                Invalidate();
            }

            Cursor = (row >= 0 && _rows[row].Command.CanRun) || closeHot ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hotRow = -1;
            _closeHot = false;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            if (_close.Contains(e.Location))
            {
                _owner.ProcessClose();
                return;
            }

            int row = RowAt(e.Location);
            if (row >= 0)
            {
                Execute(row);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            _scroll = Math.Clamp(_scroll - (NTTopLevelWindow.IsTouchMovement ? e.Delta : _wheel.Take(e.Delta, 48)), 0, Math.Max(0, _contentHeight - _list.Height));
            Invalidate();
        }

        private WheelPixels _wheel;

        internal override NTScrollArea NTScrollArea
            => new(_list, new Point(0, _scroll), new Point(0, Math.Max(0, _contentHeight - _list.Height)), 0) { Wheel = 48 };

        internal override bool NTHandlesMouseWheel => true;

        /// <summary>The bounds of a result row in client coordinates (tests).</summary>
        internal Rectangle RowBounds(int index)
        {
            Rectangle r = _rows[index].Bounds;
            return new Rectangle(r.X + _list.X, r.Y + _list.Y - _scroll, r.Width, r.Height);
        }
    }

    /// <summary>The bounds of a result row in the popup's client coordinates (tests).</summary>
    internal Rectangle GetRowBounds(int index) => _popup!.RowBounds(index);
}
