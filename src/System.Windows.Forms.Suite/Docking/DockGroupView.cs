// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Suite;

/// <summary>
///  Shows a group of panes: a caption with buttons and tabs at the bottom for tool panes, tabs at the top for documents.
///  The panes are its child controls and only the selected one is visible. It is also what slides out from the edge.
/// </summary>
internal sealed class DockGroupView : Control
{
    internal enum Part
    {
        None,
        Tab,
        TabClose,
        Caption,
        Menu,
        Pin,
        Close,
        Overflow,
    }

    internal readonly record struct Hit(Part Part, int Tab = -1)
    {
        /// <summary>Outside of every part. (The default of the struct isn't it: that one has the first tab.)</summary>
        internal static readonly Hit Nothing = new(Part.None);
    }

    private const int ButtonSize = 20;
    private const int IconSize = 16;
    private const int TabPadding = 8;
    private const int MaximumTabText = 220;
    private const int OverflowWidth = 24;

    private readonly VisualToolTip _toolTip;
    private readonly List<Rectangle> _tabs = [];
    private bool _tabsValid;
    private int _first;
    private Hit _hot = Hit.Nothing;
    private Hit _pressed = Hit.Nothing;
    private Point _pressedAt;
    private DockPane? _reordered;

    internal DockGroupView(DockWorkspace workspace, DockGroupNode node)
    {
        Workspace = workspace;
        Node = node;
        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        _toolTip = new VisualToolTip(this);
    }

    internal DockWorkspace Workspace { get; }

    internal DockGroupNode Node { get; }

    /// <summary>The surface it is on; null while it slides out from the edge.</summary>
    internal DockSurface? Surface => Parent as DockSurface;

    internal bool IsFlyout => Parent is DockFlyout;

    private bool Rtl => RightToLeft == RightToLeft.Yes;

    private bool TabsAtTop => Node.IsDocuments;

    internal int CaptionHeight => Node.IsDocuments ? 0 : Math.Max(FontHeight, ButtonSize) + 6;

    internal int TabHeight => Node.IsDocuments ? Math.Max(FontHeight, IconSize) + 12 : Node.Panes.Count > 1 ? Math.Max(FontHeight, IconSize) + 8 : 0;

    /// <summary>The strip with the tabs.</summary>
    internal Rectangle TabStrip => TabsAtTop ? new Rectangle(0, 0, Width, TabHeight) : new Rectangle(0, Height - TabHeight, Width, TabHeight);

    private Rectangle Caption => new(0, 0, Width, CaptionHeight);

    /// <summary>Where the selected pane is, inside the border.</summary>
    internal Rectangle Content
    {
        get
        {
            int top = TabsAtTop ? TabHeight : CaptionHeight;
            int bottom = TabsAtTop ? 1 : Math.Max(1, TabHeight);
            return new Rectangle(1, top, Math.Max(0, Width - 2), Math.Max(0, Height - top - bottom));
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Layout
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The panes of the group changed: takes them in, shows the selected one.</summary>
    internal void Sync()
    {
        SuspendLayout();
        try
        {
            _tabsValid = false;
            foreach (DockPane pane in Node.Panes)
            {
                bool shown = pane == Node.Selected;
                if (pane.Parent != this)
                {
                    // Out of sight first, so that its content is not laid out twice.
                    pane.Visible = false;
                    pane.Dock = DockStyle.None;
                    pane.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                    Workspace.MovePane(pane, this, visible: true);
                }

                if (shown)
                {
                    pane.Bounds = Content;
                    pane.Visible = true;
                }
            }

            foreach (DockPane pane in Node.Panes)
            {
                if (pane != Node.Selected)
                {
                    pane.Visible = false;
                }
            }
        }
        finally
        {
            ResumeLayout(performLayout: false);
        }

        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Node.Selected is { } selected && selected.Parent == this)
        {
            selected.Bounds = Content;
        }
    }

    protected override void OnResize(EventArgs e)
    {
        _tabsValid = false;
        base.OnResize(e);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        InvalidateTabs();
        PerformLayout();
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        InvalidateTabs();
    }

    internal void InvalidateTabs()
    {
        _tabsValid = false;
        Invalidate();
    }

    private Rectangle Mirror(Rectangle r) => Rtl ? new Rectangle(Width - r.Right, r.Y, r.Width, r.Height) : r;

    private int TabWidth(DockPane pane)
    {
        if (pane.TabTextWidth < 0)
        {
            pane.TabTextWidth = VisualPaint.Measure(pane.Text, Font).Width;
        }

        int width = TabPadding * 2 + Math.Min(MaximumTabText, pane.TabTextWidth) + 2;
        if (pane.Image is not null)
        {
            width += IconSize + 5;
        }

        return HasTabClose(pane) ? width + ButtonSize - 4 : width;
    }

    private bool HasTabClose(DockPane pane) => Node.IsDocuments && pane.CanClose;

    /// <summary>The bounds of the tabs; empty for those that do not fit.</summary>
    internal IReadOnlyList<Rectangle> Tabs
    {
        get
        {
            if (!_tabsValid)
            {
                ArrangeTabs();
            }

            return _tabs;
        }
    }

    /// <summary>Whether some tabs do not fit; the button at the end lists all.</summary>
    internal bool Overflows { get; private set; }

    private void ArrangeTabs()
    {
        _tabsValid = true;
        _tabs.Clear();
        Overflows = false;
        int count = Node.Panes.Count;
        Rectangle strip = TabStrip;
        if (strip.Height == 0 || count == 0)
        {
            return;
        }

        int available = Width - 2;
        int[] widths = new int[count];
        int sum = 0;
        for (int i = 0; i < count; i++)
        {
            widths[i] = TabWidth(Node.Panes[i]);
            sum += widths[i];
        }

        int selected = Math.Max(0, Node.Selected is null ? 0 : Node.Panes.IndexOf(Node.Selected));
        int first = 0, last = count - 1;
        if (sum > available)
        {
            if (!Node.IsDocuments)
            {
                // Tool tabs share the width, so that all stay in reach.
                int each = available / count;
                if (each >= 32)
                {
                    int spare = widths.Sum(w => Math.Max(0, each - w)), wide = widths.Count(w => w > each);
                    for (int i = 0; i < count; i++)
                    {
                        widths[i] = Math.Min(widths[i], each + spare / Math.Max(1, wide));
                    }

                    sum = widths.Sum();
                }
            }

            if (sum > available)
            {
                Overflows = true;
                available -= OverflowWidth;
                first = Math.Clamp(_first, 0, selected);
                int used = 0;
                for (int i = first; i <= selected; i++)
                {
                    used += widths[i];
                }

                while (used > available && first < selected)
                {
                    used -= widths[first++];
                }

                last = selected;
                while (last + 1 < count && used + widths[last + 1] <= available)
                {
                    used += widths[++last];
                }

                while (first > 0 && used + widths[first - 1] <= available)
                {
                    used += widths[--first];
                }
            }
        }

        _first = first;
        int x = 1;
        for (int i = 0; i < count; i++)
        {
            if (i < first || i > last)
            {
                _tabs.Add(Rectangle.Empty);
                continue;
            }

            int width = Math.Min(widths[i], Math.Max(0, available + 1 - x));
            _tabs.Add(Mirror(new Rectangle(x, strip.Y, width, strip.Height)));
            x += width;
        }
    }

    internal Rectangle OverflowButton
    {
        get
        {
            _ = Tabs;
            Rectangle strip = TabStrip;
            return Overflows ? Mirror(new Rectangle(Width - OverflowWidth, strip.Y + (strip.Height - ButtonSize) / 2, ButtonSize, ButtonSize)) : Rectangle.Empty;
        }
    }

    private Rectangle TabCloseButton(int index)
    {
        Rectangle tab = Tabs[index];
        if (tab.IsEmpty || !HasTabClose(Node.Panes[index]))
        {
            return Rectangle.Empty;
        }

        int size = ButtonSize - 4;
        int y = tab.Y + (tab.Height - size) / 2;
        return Rtl ? new Rectangle(tab.X + 5, y, size, size) : new Rectangle(tab.Right - 5 - size, y, size, size);
    }

    /// <summary>The buttons of the caption, from the end: close, pin, menu.</summary>
    internal Rectangle ButtonBounds(Part part)
    {
        if (CaptionHeight == 0 || Node.Selected is not { } pane)
        {
            return Rectangle.Empty;
        }

        int slot = 0;
        bool close = pane.CanClose;
        bool pin = HasPin(pane);
        switch (part)
        {
            case Part.Close when close:
                break;
            case Part.Pin when pin:
                slot = close ? 1 : 0;
                break;
            case Part.Menu:
                slot = (close ? 1 : 0) + (pin ? 1 : 0);
                break;
            default:
                return Rectangle.Empty;
        }

        return Mirror(new Rectangle(Width - 4 - (slot + 1) * ButtonSize - slot * 2, (CaptionHeight - ButtonSize) / 2, ButtonSize, ButtonSize));
    }

    private bool HasPin(DockPane pane) => IsFlyout || (Surface is { FloatingWindow: null } && pane.Allows(DockPlaces.AutoHide));

    internal Hit HitTest(Point p)
    {
        if (CaptionHeight > 0 && Caption.Contains(p))
        {
            foreach (Part part in (ReadOnlySpan<Part>)[Part.Close, Part.Pin, Part.Menu])
            {
                if (ButtonBounds(part).Contains(p))
                {
                    return new Hit(part);
                }
            }

            return new Hit(Part.Caption);
        }

        if (!TabStrip.Contains(p))
        {
            return Hit.Nothing;
        }

        if (OverflowButton.Contains(p))
        {
            return new Hit(Part.Overflow);
        }

        for (int i = 0; i < Tabs.Count; i++)
        {
            if (Tabs[i].Contains(p))
            {
                return new Hit(TabCloseButton(i).Contains(p) ? Part.TabClose : Part.Tab, i);
            }
        }

        // The empty part of the strip moves the whole group.
        return new Hit(Part.Caption);
    }

    /// <summary>The place in the tabs for a pane dropped at a point, or -1 when it is not over them.</summary>
    internal int DropIndex(Point p)
    {
        if (!TabStrip.Contains(p))
        {
            return -1;
        }

        for (int i = 0; i < Tabs.Count; i++)
        {
            Rectangle tab = Tabs[i];
            if (tab.Contains(p))
            {
                bool firstHalf = p.X < tab.X + tab.Width / 2;
                return i + (firstHalf != Rtl ? 0 : 1);
            }
        }

        return Node.Panes.Count;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Mouse
    // ------------------------------------------------------------------------------------------------------------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Workspace.Drag is { } drag)
        {
            drag.Move(MousePosition);
            return;
        }

        if (_pressed.Part is Part.Tab or Part.Caption && e.Button == MouseButtons.Left)
        {
            MovePressed(e.Location);
            return;
        }

        Hit hit = HitTest(e.Location);
        if (hit != _hot)
        {
            _hot = hit;
            Invalidate();
            string? tip = TipFor(hit);
            if (tip is null)
            {
                _toolTip.Hide();
            }
            else
            {
                _toolTip.Update(tip, e.Location);
            }
        }
    }

    private string? TipFor(Hit hit)
    {
        switch (hit.Part)
        {
            case Part.Close or Part.TabClose:
                return SuiteText.Get("Dock_Close");
            case Part.Pin:
                return SuiteText.Get(IsFlyout ? "Dock_Pin" : "Dock_AutoHide");
            case Part.Menu:
                return SuiteText.Get("Dock_Menu");
            case Part.Overflow:
                return SuiteText.Get("Dock_AllTabs");
            case Part.Tab when hit.Tab < Node.Panes.Count:
                DockPane pane = Node.Panes[hit.Tab];
                return pane.ToolTipText.Length > 0 ? pane.ToolTipText : TabWidth(pane) > Tabs[hit.Tab].Width || pane.TabTextWidth > MaximumTabText ? pane.Text : null;
            default:
                return null;
        }
    }

    private void MovePressed(Point location)
    {
        Size slack = SystemInformation.DragSize;
        if (_reordered is null && Math.Abs(location.X - _pressedAt.X) <= slack.Width && Math.Abs(location.Y - _pressedAt.Y) <= slack.Height)
        {
            return;
        }

        Rectangle strip = TabStrip;
        strip.Inflate(0, 8);
        if (_pressed.Part == Part.Tab && strip.Contains(location) && Node.Panes.Count > 1)
        {
            // Along the strip the tabs change places.
            DockPane? pane = _reordered ?? (_pressed.Tab < Node.Panes.Count ? Node.Panes[_pressed.Tab] : null);
            if (pane is null || !Node.Panes.Contains(pane))
            {
                return;
            }

            _reordered = pane;
            int from = Node.Panes.IndexOf(pane);
            for (int i = 0; i < Tabs.Count; i++)
            {
                Rectangle tab = Tabs[i];
                if (i == from || tab.IsEmpty || !tab.Contains(new Point(location.X, tab.Y)))
                {
                    continue;
                }

                // Only when it then lies under the mouse: a wide tab would jump back and forth otherwise.
                int width = Tabs[from].Width;
                bool toRight = tab.X > Tabs[from].X;
                if (toRight ? location.X >= tab.Right - width : location.X < tab.X + width)
                {
                    Node.Panes.RemoveAt(from);
                    Node.Panes.Insert(i, pane);
                    InvalidateTabs();
                    Workspace.NoteLayoutChanged();
                }

                break;
            }

            return;
        }

        DockPane[] panes = _pressed.Part == Part.Caption ? [.. Node.Panes]
            : _reordered is { } moved ? [moved]
            : _pressed.Tab >= 0 && _pressed.Tab < Node.Panes.Count ? [Node.Panes[_pressed.Tab]] : [];
        _pressed = Hit.Nothing;
        _reordered = null;
        if (panes.Length > 0 && !IsFlyout)
        {
            _toolTip.Hide();
            Workspace.StartDrag(this, panes, wholeWindow: Surface is { FloatingWindow: not null } surface && surface.Groups.Sum(g => g.Panes.Count) == panes.Length, _pressedAt);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _toolTip.Hide();
        if (_hot != Hit.Nothing)
        {
            _hot = Hit.Nothing;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _toolTip.Hide();
        if (Workspace.Drag is { } drag)
        {
            drag.Cancel();
            return;
        }

        Hit hit = HitTest(e.Location);
        DockPane? pane = hit.Tab >= 0 ? Node.Panes[hit.Tab] : Node.Selected;
        if (e.Button == MouseButtons.Left)
        {
            _pressed = hit;
            _pressedAt = e.Location;
            _reordered = null;
            if (hit.Part is Part.Tab or Part.Caption or Part.None && pane is not null)
            {
                Workspace.Activate(pane);
            }

            Invalidate();
        }
        else if (e.Button == MouseButtons.Middle)
        {
            _pressed = hit;
        }
        else if (e.Button == MouseButtons.Right && pane is not null && hit.Part is Part.Tab or Part.TabClose or Part.Caption)
        {
            Workspace.Activate(pane!);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (Workspace.Drag is { } drag)
        {
            _pressed = Hit.Nothing;
            drag.Move(MousePosition);
            drag.Drop();
            return;
        }

        Hit pressed = _pressed;
        _pressed = Hit.Nothing;
        bool reordered = _reordered is not null;
        _reordered = null;
        Hit hit = HitTest(e.Location);
        Invalidate();
        if (reordered)
        {
            return;
        }

        if (e.Button == MouseButtons.Right)
        {
            if ((hit.Tab >= 0 ? Node.Panes[hit.Tab] : Node.Selected) is { } target && hit.Part is Part.Tab or Part.TabClose or Part.Caption)
            {
                Workspace.ShowPaneMenu(target!, this, e.Location);
            }

            return;
        }

        if (hit != pressed)
        {
            return;
        }

        if (e.Button == MouseButtons.Middle)
        {
            if (hit.Tab >= 0 && Node.Panes[hit.Tab] is { CanClose: true } closed)
            {
                Workspace.Close(closed);
            }

            return;
        }

        if (e.Button == MouseButtons.Left)
        {
            Press(hit);
        }
    }

    /// <summary>What a click on a part does.</summary>
    internal void Press(Hit hit)
    {
        switch (hit.Part)
        {
            case Part.TabClose when hit.Tab < Node.Panes.Count:
                Workspace.Close(Node.Panes[hit.Tab]);
                break;
            case Part.Close when Node.Selected is { } pane:
                Workspace.Close(pane);
                break;
            case Part.Pin when Node.Selected is { } pane:
                if (IsFlyout)
                {
                    Workspace.PinGroup(pane);
                }
                else
                {
                    Workspace.AutoHideGroup(Node);
                }

                break;
            case Part.Menu when Node.Selected is { } pane:
                Rectangle button = ButtonBounds(Part.Menu);
                Workspace.ShowPaneMenu(pane, this, new Point(button.X, button.Bottom));
                break;
            case Part.Overflow:
                Rectangle overflow = OverflowButton;
                Workspace.ShowTabList(this, new Point(overflow.X, overflow.Bottom));
                break;
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        Hit hit = HitTest(e.Location);
        if (e.Button == MouseButtons.Left && hit.Part is Part.Tab or Part.Caption && !IsFlyout)
        {
            _pressed = Hit.Nothing;
            Workspace.ToggleFloating(hit.Part == Part.Tab ? [Node.Panes[hit.Tab]] : [.. Node.Panes]);
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
        {
            _pressed = Hit.Nothing;
            _reordered = null;
            if (Workspace.Drag is { } drag && drag.Source == this)
            {
                drag.CaptureLost();
            }
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Painting
    // ------------------------------------------------------------------------------------------------------------

    protected override void OnPaintBackground(PaintEventArgs e)
        => e.Graphics.FillRectangle(NTThemeBrushes.Brush(DockColors.Back), ClientRectangle);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        bool active = Workspace.ActivePane is { } pane && Node.Panes.Contains(pane);
        Rectangle content = Content;
        g.DrawRectangle(NTThemeBrushes.Pen(DockColors.Border), 0, content.Y - 1, Width - 1, content.Height + 1);
        if (Node.IsDocuments && Node.Panes.Count == 0)
        {
            TextRenderer.DrawText(g, Workspace.EmptyText, Font, content, DockColors.DimText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }

        if (CaptionHeight > 0)
        {
            PaintCaption(g, active);
        }

        for (int i = 0; i < Tabs.Count; i++)
        {
            if (!Tabs[i].IsEmpty)
            {
                PaintTab(g, i, active);
            }
        }

        if (Overflows)
        {
            PaintButton(g, OverflowButton, new Hit(Part.Overflow), NTGlyph.ChevronDown, DockColors.Text);
        }
    }

    private void PaintCaption(Graphics g, bool active)
    {
        Rectangle caption = Caption;
        g.FillRectangle(NTThemeBrushes.Brush(active ? DockColors.ActiveCaption : DockColors.Caption), caption);
        g.DrawRectangle(NTThemeBrushes.Pen(DockColors.Border), 0, 0, Width - 1, caption.Height);
        if (Node.Selected is not { } pane)
        {
            return;
        }

        int end = Width - 6;
        foreach (Part part in (ReadOnlySpan<Part>)[Part.Close, Part.Pin, Part.Menu])
        {
            Rectangle button = ButtonBounds(part);
            if (button.IsEmpty)
            {
                continue;
            }

            end = Math.Min(end, Mirror(button).X - 4);
            if (part == Part.Pin)
            {
                PaintButton(g, button, new Hit(part), NTGlyph.None, DockColors.Text);
                PaintPin(g, button, DockColors.Text, pinned: !IsFlyout);
            }
            else
            {
                PaintButton(g, button, new Hit(part), part == Part.Close ? NTGlyph.Close : NTGlyph.ChevronDown, DockColors.Text);
            }
        }

        int start = TabPadding;
        if (pane.Image is { } image)
        {
            g.DrawImage(image, Mirror(new Rectangle(start, (caption.Height - IconSize) / 2, IconSize, IconSize)));
            start += IconSize + 5;
        }

        VisualPaint.Text(g, pane.Text, Font, Mirror(new Rectangle(start, 0, Math.Max(0, end - start), caption.Height)), DockColors.Text,
            Rtl ? HorizontalAlignment.Right : HorizontalAlignment.Left, Rtl);
    }

    private void PaintTab(Graphics g, int index, bool active)
    {
        DockPane pane = Node.Panes[index];
        Rectangle tab = Tabs[index];
        bool selected = pane == Node.Selected;
        bool hot = _hot.Tab == index;
        Color accent = active ? DockColors.Accent : DockColors.DimText;
        if (selected)
        {
            // It opens on the pane: over the line between them.
            Rectangle body = TabsAtTop ? new Rectangle(tab.X, tab.Y, tab.Width, tab.Height) : new Rectangle(tab.X, tab.Y - 1, tab.Width, tab.Height);
            g.FillRectangle(NTThemeBrushes.Brush(DockColors.Content), body);
            Pen border = NTThemeBrushes.Pen(DockColors.Border);
            g.DrawLine(border, tab.X, tab.Y, tab.X, tab.Bottom - 1);
            g.DrawLine(border, tab.Right - 1, tab.Y, tab.Right - 1, tab.Bottom - 1);
            g.FillRectangle(NTThemeBrushes.Brush(accent), TabsAtTop ? new Rectangle(tab.X, tab.Y, tab.Width, 2) : new Rectangle(tab.X, tab.Bottom - 2, tab.Width, 2));
        }
        else if (hot)
        {
            Rectangle body = Rectangle.Inflate(tab, -1, -2);
            g.FillRectangle(NTThemeBrushes.Brush(DockColors.Hot), body);
        }

        // Everything inside is placed from the start of the tab, then mirrored within it.
        int start = TabPadding;
        int end = tab.Width - TabPadding;
        if (HasTabClose(pane))
        {
            end = tab.Width - 5 - (ButtonSize - 4) - 2;
            if (selected || hot)
            {
                PaintButton(g, TabCloseButton(index), new Hit(Part.TabClose, index), NTGlyph.Close, DockColors.Text);
            }
        }

        Rectangle Place(int x, int width, int height)
            => new(Rtl ? tab.Right - x - width : tab.X + x, tab.Y + (tab.Height - height) / 2, width, height);

        if (pane.Image is { } image)
        {
            g.DrawImage(image, Place(start, IconSize, IconSize));
            start += IconSize + 5;
        }

        VisualPaint.Text(g, pane.Text, Font, Place(start, Math.Max(0, end - start), tab.Height), selected ? DockColors.Text : DockColors.DimText,
            Rtl ? HorizontalAlignment.Right : HorizontalAlignment.Left, Rtl);
    }

    private void PaintButton(Graphics g, Rectangle bounds, Hit hit, NTGlyph glyph, Color color)
    {
        if (bounds.IsEmpty)
        {
            return;
        }

        if (_hot == hit)
        {
            using DrawingState _ = new(g);
            VisualPaint.FillRound(g, _pressed == hit ? VisualPaint.Mix(DockColors.Text, DockColors.Back, 0.24) : VisualPaint.Mix(DockColors.Text, DockColors.Back, 0.14), bounds, 3);
        }

        if (glyph != NTGlyph.None)
        {
            Rectangle box = new(bounds.X + (bounds.Width - 10) / 2, bounds.Y + (bounds.Height - 10) / 2, 10, 10);
            NTThemePainter.DrawGlyph(g, glyph, box, color, 1.2f);
        }
    }

    /// <summary>A pin: upright when the pane stays, lying when it slides away.</summary>
    private static void PaintPin(Graphics g, Rectangle bounds, Color color, bool pinned)
    {
        using DrawingState _ = new(g);
        using Pen pen = new(color, 1.2f);
        float x = bounds.X + bounds.Width / 2f, y = bounds.Y + bounds.Height / 2f;
        if (!pinned)
        {
            g.TranslateTransform(x, y);
            g.RotateTransform(90);
            g.TranslateTransform(-x, -y);
        }

        g.DrawRectangle(pen, x - 2.5f, y - 5, 5, 5.5f);
        g.DrawLine(pen, x - 4.5f, y + 0.5f, x + 4.5f, y + 0.5f);
        g.DrawLine(pen, x, y + 0.5f, x, y + 5);
    }

    /// <summary>Smooth drawing, and the state of the graphics put back after it.</summary>
    internal readonly struct DrawingState : IDisposable
    {
        private readonly Graphics _graphics;
        private readonly Drawing.Drawing2D.GraphicsState _state;

        internal DrawingState(Graphics graphics)
        {
            _graphics = graphics;
            _state = graphics.Save();
            VisualPaint.Smooth(graphics);
        }

        public void Dispose() => _graphics.Restore(_state);
    }

    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Accessibility: the tabs and the buttons, then the panes
    // ------------------------------------------------------------------------------------------------------------

    protected override AccessibleObject CreateAccessibilityInstance() => new GroupAccessibleObject(this);

    internal sealed class GroupAccessibleObject(DockGroupView owner) : ControlAccessibleObject(owner)
    {
        private readonly Dictionary<Hit, PartAccessibleObject> _parts = [];

        public override AccessibleRole Role => AccessibleRole.PageTabList;

        public override string? Name => owner.Node.Selected?.Text ?? SuiteText.Get("Dock_Documents");

        private List<Hit> Parts()
        {
            List<Hit> parts = [];
            for (int i = 0; i < owner.Node.Panes.Count; i++)
            {
                parts.Add(new Hit(Part.Tab, i));
            }

            if (owner.CaptionHeight > 0 && owner.Node.Selected is not null)
            {
                foreach (Part part in (ReadOnlySpan<Part>)[Part.Menu, Part.Pin, Part.Close])
                {
                    if (!owner.ButtonBounds(part).IsEmpty)
                    {
                        parts.Add(new Hit(part));
                    }
                }
            }
            else if (owner.Overflows)
            {
                parts.Add(new Hit(Part.Overflow));
            }

            return parts;
        }

        public override int GetChildCount() => Parts().Count + (owner.Node.Selected is null ? 0 : 1);

        public override AccessibleObject? GetChild(int index)
        {
            List<Hit> parts = Parts();
            if (index < 0 || index > parts.Count)
            {
                return null;
            }

            if (index == parts.Count)
            {
                return owner.Node.Selected?.AccessibilityObject;
            }

            if (!_parts.TryGetValue(parts[index], out PartAccessibleObject? part))
            {
                _parts[parts[index]] = part = new PartAccessibleObject(owner, parts[index]);
            }

            return part;
        }

        public override AccessibleObject? GetSelected() => owner.Node.Selected is { } selected ? GetChild(owner.Node.Panes.IndexOf(selected)) : null;
    }

    private sealed class PartAccessibleObject(DockGroupView owner, Hit hit) : NTItemAccessibleObject(owner)
    {
        private DockPane? Pane => hit.Tab >= 0 && hit.Tab < owner.Node.Panes.Count ? owner.Node.Panes[hit.Tab] : null;

        protected override Rectangle ClientBounds => hit.Part switch
        {
            Part.Tab => hit.Tab < owner.Tabs.Count ? owner.Tabs[hit.Tab] : Rectangle.Empty,
            Part.Overflow => owner.OverflowButton,
            _ => owner.ButtonBounds(hit.Part),
        };

        public override AccessibleRole Role => hit.Part == Part.Tab ? AccessibleRole.PageTab : AccessibleRole.PushButton;

        public override string? Name => hit.Part == Part.Tab ? Pane?.Text : owner.TipFor(hit);

        public override string? Description => Pane is { ToolTipText.Length: > 0 } pane ? pane.ToolTipText : null;

        public override AccessibleStates State
            => hit.Part == Part.Tab ? BaseStates(Pane == owner.Node.Selected, Pane is { IsActive: true }) : AccessibleStates.None;

        public override string? DefaultAction => SR.AccessibleActionPress;

        public override void DoDefaultAction()
        {
            if (Pane is { } pane)
            {
                owner.Workspace.Activate(pane);
            }
            else
            {
                owner.Press(hit);
            }
        }

        public override void Select(AccessibleSelection flags)
        {
            if (Pane is { } pane && (flags & (AccessibleSelection.TakeSelection | AccessibleSelection.TakeFocus)) != 0)
            {
                owner.Workspace.Activate(pane);
            }
        }
    }
}
