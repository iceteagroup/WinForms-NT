// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms.Suite;

/// <summary>
///  The window with the list of a <see cref="LookupBox"/>, and a line below it with what can be done with all. It never has the
///  focus: the keyboard stays in the field.
/// </summary>
[ToolboxItem(false), DesignTimeVisible(false)]
internal sealed class LookupDropDown : Control
{
    internal enum Part
    {
        None,
        All,
        Selected,
        New,
        Grip,
    }

    private readonly LookupBox _owner;
    private readonly LookupGrid _grid;
    private Size _userSize;
    private Part _hot;
    private (Point Mouse, Size Size)? _sizing;
    private bool _above;

    internal LookupDropDown(LookupBox owner, LookupGrid grid)
    {
        (_owner, _grid) = (owner, grid);
        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Name = "lookup";
        Controls.Add(grid);
    }

    private bool IsRtl => RightToLeft == RightToLeft.Yes;

    private bool HasLine => _owner.SelectionMode == LookupSelectionMode.Multiple || _owner.AllowNewItems;

    private int LineHeight => HasLine ? Font.Height + 12 : _owner.DropDownResizable ? 14 : 0;

    internal void Open()
    {
        Rectangle anchor = _owner.RectangleToScreen(_owner.ClientRectangle);
        Rectangle area = Screen.FromRectangle(anchor).WorkingArea;
        int count = _owner.SearchProvider is null ? Math.Min(_grid.Source.Rows.Count, _owner.MaxDropDownItems) : _owner.MaxDropDownItems;
        if (_owner.CurrentSearch is not null)
        {
            // It opened with a search: there can be more when the user takes letters away.
            count = Math.Min(_owner.MaxDropDownItems, Math.Max(count, 5));
        }

        Size wanted = _grid.SizeFor(count);
        Size size = _owner.DropDownResizable && !_userSize.IsEmpty ? _userSize
            : new Size(_owner.DropDownWidth > 0 ? _owner.DropDownWidth : Math.Min(wanted.Width + 2, 900), wanted.Height + LineHeight + 2);
        size.Width = Math.Min(area.Width, Math.Max(size.Width, _owner.Width));

        // Where there is more room, and no higher than that.
        int below = area.Bottom - anchor.Bottom, above = anchor.Top - area.Top;
        size.Height = Math.Min(size.Height, Math.Max(80, Math.Max(below, above)));
        Rectangle bounds = NTPopupManager.PlaceNear(anchor, size, alignRight: IsRtl);
        _above = bounds.Bottom <= anchor.Top;
        NTShowPopup(_owner, bounds, new NTPopupOptions { AutoClose = true, ConsumeOutsideClick = true, TakesKeyboard = false, ExcludedScreenArea = anchor });
        Arrange();
    }

    /// <summary>Items came or went.</summary>
    internal void OnListChanged() => Invalidate();

    internal override void NTOnPopupCloseRequested(NTPopupCloseReason reason)
    {
        if (_owner.DroppedDown)
        {
            _owner.DroppedDown = false;
        }
        else
        {
            NTHidePopup();
        }
    }

    private void Arrange() => _grid.Bounds = new Rectangle(1, 1, Math.Max(0, Width - 2), Math.Max(0, Height - 2 - LineHeight));

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Arrange();
    }

    // ---- The line below ----

    private Rectangle Line => new(1, Height - 1 - LineHeight, Math.Max(0, Width - 2), LineHeight);

    private string TextOf(Part part) => part switch
    {
        Part.All => SuiteText.Get("Lookup_All"),
        Part.Selected => SuiteText.Format("Lookup_Selected", _owner.SelectedCount),
        Part.New => SuiteText.Format("Lookup_New", _owner.NewText ?? string.Empty),
        _ => string.Empty,
    };

    // (what is around the text of a part with a check box)
    private const int CheckRoom = 32;

    /// <summary>The place of a part, empty when it isn't there.</summary>
    internal Rectangle BoundsOf(Part part)
    {
        Rectangle line = Line;
        bool multiple = _owner.SelectionMode == LookupSelectionMode.Multiple, any = multiple && _grid.Source.Rows.Count > 0;
        int grip = _owner.DropDownResizable && !_above ? 14 : 0;
        int text = VisualPaint.Measure(TextOf(part), Font).Width;
        int all = any ? VisualPaint.Measure(TextOf(Part.All), Font).Width + CheckRoom : 0;
        int selected = multiple && _owner.SelectedCount > 0 ? VisualPaint.Measure(TextOf(Part.Selected), Font).Width + 12 : 0;
        Rectangle bounds = part switch
        {
            Part.All when any => new Rectangle(4, line.Y + 2, all, line.Height - 4),
            Part.Selected when selected > 0 => new Rectangle(line.Right - grip - selected - 2, line.Y + 2, selected, line.Height - 4),
            Part.New when _owner.NewText is not null => new Rectangle(4 + all, line.Y + 2, Math.Max(0, Math.Min(text + 12, line.Right - grip - selected - 8 - all)), line.Height - 4),
            Part.Grip when grip > 0 => new Rectangle(line.Right - 14, line.Bottom - 14, 14, 14),
            _ => Rectangle.Empty,
        };
        return IsRtl && !bounds.IsEmpty ? bounds with { X = Width - bounds.Right } : bounds;
    }

    private Part PartAt(Point p)
    {
        foreach (Part part in (ReadOnlySpan<Part>)[Part.Grip, Part.All, Part.Selected, Part.New])
        {
            if (BoundsOf(part).Contains(p))
            {
                return part;
            }
        }

        return Part.None;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Color back = NTTheme.Resolve(_grid.BackColor), text = NTTheme.Resolve(_grid.ForeColor);
        g.FillRectangle(NTThemeBrushes.Brush(back), ClientRectangle);
        Rectangle line = Line;
        if (HasLine)
        {
            Color fill = VisualPaint.Mix(text, back, back.GetBrightness() < 0.5 ? 0.07 : 0.04);
            g.FillRectangle(NTThemeBrushes.Brush(fill), line);
            g.FillRectangle(NTThemeBrushes.Brush(VisualPaint.Mix(text, back, 0.12)), line.X, line.Y, line.Width, 1);
            foreach (Part part in (ReadOnlySpan<Part>)[Part.All, Part.Selected, Part.New])
            {
                PaintPart(g, part, fill, text);
            }
        }

        if (BoundsOf(Part.Grip) is { IsEmpty: false } grip)
        {
            NTThemePainter.DrawGlyph(g, NTGlyph.SizeGrip, Rectangle.Inflate(grip, -2, -2), VisualPaint.Mix(text, back, 0.5), mirrored: IsRtl);
        }

        Color border = NTFluentMenu.IsEnabled ? NTTheme.Get("Menu.Border") : NTTheme.ControlBorder;
        g.DrawRectangle(NTThemeBrushes.Pen(border), 0, 0, Width - 1, Height - 1);
        base.OnPaint(e);
    }

    private void PaintPart(Graphics g, Part part, Color back, Color text)
    {
        Rectangle bounds = BoundsOf(part);
        if (bounds.IsEmpty)
        {
            return;
        }

        bool on = part == Part.Selected && _owner.ShowsSelectedOnly;
        if (_hot == part || on)
        {
            VisualPaint.FillRound(g, on ? VisualPaint.Mix(NTTheme.Accent, back, 0.3) : VisualPaint.Mix(text, back, 0.08), bounds, 4);
        }

        Rectangle place = Rectangle.Inflate(bounds, -5, 0);
        if (part == Part.All)
        {
            _grid.PaintCheck(g, new Rectangle(IsRtl ? place.Right - 16 : place.X, place.Y, 16, place.Height), _owner.AllState, usable: true);
            place = new Rectangle(IsRtl ? place.X : place.X + 18, place.Y, Math.Max(0, place.Width - 18), place.Height);
        }

        TextRenderer.DrawText(g, TextOf(part), Font, place, text, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter
            | TextFormatFlags.EndEllipsis | (IsRtl ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : TextFormatFlags.Left));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        switch (PartAt(e.Location))
        {
            case Part.Grip:
                _sizing = (MousePosition, Size);
                Capture = true;
                break;
            case Part.All:
                _owner.ToggleAll();
                break;
            case Part.Selected:
                _owner.ShowSelectedOnly();
                break;
            case Part.New when _owner.NewText is { } text:
                _owner.TakeNew(text);
                break;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_sizing is { } sizing)
        {
            Point now = MousePosition;
            int more = now.X - sizing.Mouse.X;
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int width = Math.Max(Math.Min(_owner.Width, 120), sizing.Size.Width + (IsRtl ? -more : more));
            int height = Math.Max(80, sizing.Size.Height + now.Y - sizing.Mouse.Y);
            _userSize = new Size(Math.Min(width, IsRtl ? Right - area.Left : area.Right - Left), Math.Min(height, area.Bottom - Top));
            Bounds = new Rectangle(IsRtl ? Right - _userSize.Width : Left, Top, _userSize.Width, _userSize.Height);
            return;
        }

        Part part = PartAt(e.Location);
        Cursor = part == Part.Grip ? IsRtl ? Cursors.SizeNESW : Cursors.SizeNWSE : Cursors.Default;
        if (part != _hot)
        {
            _hot = part;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _sizing = null;
        Capture = false;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hot = Part.None;
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new DropDownObject(this);

    private sealed class DropDownObject(LookupDropDown list) : ControlAccessibleObject(list)
    {
        private readonly Dictionary<Part, PartObject> _parts = [];

        public override AccessibleRole Role => AccessibleRole.Pane;

        public override string? Name { get => list._owner.AccessibilityObject.Name; set { } }

        private List<Part> Parts => [.. ((Part[])[Part.All, Part.Selected, Part.New]).Where(p => !list.BoundsOf(p).IsEmpty)];

        public override int GetChildCount() => 1 + Parts.Count;

        public override AccessibleObject? GetChild(int index)
        {
            if (index == 0)
            {
                return list._grid.AccessibilityObject;
            }

            List<Part> parts = Parts;
            if (index < 0 || index > parts.Count)
            {
                return null;
            }

            Part part = parts[index - 1];
            return _parts.TryGetValue(part, out PartObject? found) ? found : _parts[part] = new PartObject(list, part);
        }
    }

    private sealed class PartObject(LookupDropDown list, Part part) : NTItemAccessibleObject(list)
    {
        protected override Rectangle ClientBounds => list.BoundsOf(part);

        public override AccessibleRole Role => part == Part.All ? AccessibleRole.CheckButton : AccessibleRole.PushButton;

        public override string? Name { get => list.TextOf(part); set { } }

        public override AccessibleStates State => part switch
        {
            Part.All => list._owner.AllState switch { CheckState.Checked => AccessibleStates.Checked, CheckState.Indeterminate => AccessibleStates.Mixed, _ => AccessibleStates.None },
            Part.Selected when list._owner.ShowsSelectedOnly => AccessibleStates.Pressed,
            _ => AccessibleStates.None,
        };

        public override string? DefaultAction => SR.AccessibleActionPress;

        public override void DoDefaultAction()
        {
            switch (part)
            {
                case Part.All:
                    list._owner.ToggleAll();
                    break;
                case Part.Selected:
                    list._owner.ShowSelectedOnly();
                    break;
                case Part.New when list._owner.NewText is { } text:
                    list._owner.TakeNew(text);
                    break;
            }
        }
    }
}

/// <summary>The list of a <see cref="LookupBox"/>: a tree grid that leaves the focus in the field and has check boxes for several items.</summary>
[ToolboxItem(false), DesignTimeVisible(false)]
internal sealed class LookupGrid : TreeDataGrid
{
    private readonly LookupBox _owner;
    private TreeDataGridRow? _pressed;

    internal LookupGrid(LookupBox owner)
    {
        _owner = owner;
        SetStyle(ControlStyles.Selectable, false);
        BorderStyle = BorderStyle.None;
        GridLines = TreeDataGridLines.None;
        IsReadOnly = true;
        TabStop = false;
        Name = "list";
        RowActivationGestures = TreeDataGridActivationGestures.None;
        SelectionMode = TreeDataGridSelectionMode.Single;
        PreserveSelectionOnSourceReset = false;
    }

    internal override Control ThreadOwner => _owner;

    internal override bool LeavesFocus => true;

    internal override int LeadWidth => _owner.SelectionMode == LookupSelectionMode.Multiple ? 22 : 0;

    internal override bool IsRowUsable(TreeDataGridRow row) => _owner.IsUsable(row.Item);

    internal TreeDataGridRow? CurrentItem => Source.SelectedRows is [{ Index: >= 0 } row] ? row : null;

    /// <summary>The columns or their texts are others.</summary>
    internal void ColumnsAreOld() => OnColumnsChanged();

    internal void SetCurrent(TreeDataGridRow? row)
    {
        if (row is null)
        {
            Source.ClearSelection();
            Source.CurrentRow = null;
            if (Source.Rows.Count > 0)
            {
                ScrollIntoView(Source.Rows[0]);
            }

            return;
        }

        if (ScrollIntoView(row))
        {
            Source.SelectRows([row]);
            Source.CurrentRow = row;
        }
    }

    internal void TypeLetter(char letter) => OnKeyPress(new KeyPressEventArgs(letter));

    internal override void PaintLead(Graphics g, TreeDataGridRow row, Rectangle bounds, bool usable)
        => PaintCheck(g, new Rectangle(bounds.X + (RightToLeft == RightToLeft.Yes ? 0 : 5), bounds.Y, 17, bounds.Height), _owner.IsSelected(row.Item) ? CheckState.Checked : CheckState.Unchecked, usable);

    internal void PaintCheck(Graphics g, Rectangle bounds, CheckState state, bool usable)
    {
        CheckBoxState look = CheckBoxRenderer.ConvertFromButtonState((state == CheckState.Checked ? ButtonState.Checked : ButtonState.Normal) | (usable ? 0 : ButtonState.Inactive), isMixed: state == CheckState.Indeterminate, isHot: false);
        Size size = CheckBoxRenderer.GetGlyphSize(g, look);
        CheckBoxRenderer.DrawCheckBox(g, new Point(bounds.X + ((bounds.Width - size.Width) / 2), bounds.Y + ((bounds.Height - size.Height) / 2)), look);
    }

    /// <summary>What was searched for gets another background.</summary>
    internal override void PaintBelowText(Graphics g, TreeDataGridColumn column, string text, Font font, Rectangle bounds, Color color)
    {
        if (_owner.CurrentSearch is not { } search || !column.Definition.IsTextSearchEnabled || column.TextAlignment != TreeDataGridTextAlignment.Start
            || (RightToLeft == RightToLeft.Yes) != HasRightToLeftLetters(text))
        {
            // (in a mixed text the parts aren't where they are in the string)
            return;
        }

        bool rtl = RightToLeft == RightToLeft.Yes;
        foreach ((int start, int length) in search.PartsOf(text))
        {
            int before = start == 0 ? 0 : Width(text[..start]), through = Width(text[..(start + length)]);
            Rectangle mark = new(rtl ? bounds.Right - through : bounds.X + before, bounds.Y + ((bounds.Height - font.Height) / 2), through - before, font.Height);
            mark.Intersect(bounds);
            VisualPaint.FillRound(g, VisualPaint.Alpha(NTTheme.Accent, 0.3), mark, 2);
        }

        int Width(string part) => VisualPaint.Measure(part, font).Width;
    }

    private static bool HasRightToLeftLetters(string text)
    {
        foreach (char c in text)
        {
            if (c is >= '\u0590' and <= '\u08ff' or >= '\ufb1d' and <= '\ufefc')
            {
                return true;
            }
        }

        return false;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _pressed = e.Button == MouseButtons.Left && HitTest(e.Location) is { Area: not TreeDataGridHitTestArea.Expander, Row: { } row } ? row : null;
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        TreeDataGridRow? pressed = _pressed;
        _pressed = null;
        if (pressed is { Index: >= 0 } && e.Button == MouseButtons.Left && HitTest(e.Location).Row == pressed)
        {
            _owner.OnRowClicked(pressed);
        }
    }
}
