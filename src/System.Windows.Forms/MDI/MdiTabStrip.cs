// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

/// <summary>
///  The tab strip of a tabbed MDI client (<see cref="Form.MdiDisplayMode"/> = <see cref="MdiDisplayMode.Tabs"/>): one
///  tab per visible MDI child with its icon, its text and a close button, the active tab highlighted, painted with the
///  theme's TAB parts (as the TabControl). It is a child window of the <see cref="MdiClient"/>
///  (<see cref="Control.NTAddChildWindow(Control)"/>), not one of its controls.
/// </summary>
/// <remarks>
///  <para>
///   The layout is computed left to right with the tabs at the top (the canonical frame) and mapped: mirrored for
///   right to left (the first tab on the right, the icon on the right of the text, the close button on the left) and
///   flipped for <see cref="TabAlignment.Bottom"/> (the theme parts are drawn upside down, the content is not).
///  </para>
/// </remarks>
internal sealed class MdiTabStrip : Control
{
    private const string ThemeClass = "TAB";
    private const int PartTabItem = 1;
    private const int PartPane = 9;
    private const int TopMargin = 2;
    private const int SideMargin = 2;
    private const int IconSize = 16;
    private const int CloseSize = 16;
    private const int OverflowWidth = 22;
    private const int MaxTextWidth = 200;
    private const int MinTabWidth = 48;
    private const int TabPadding = 7;

    private static readonly TextFormatFlags s_textFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    private readonly MdiClient _client;
    private TabLayout? _layout;
    private int _firstVisible;
    private int _hot = -1;
    private bool _hotClose;
    private bool _hotOverflow;
    private Form? _pressedClose;
    private bool _pressedOverflow;
    private Form? _pressedMiddle;
    private Form? _dragTab;
    private Point _dragStart;
    private bool _dragging;
    private ContextMenuStrip? _contextMenu;
    private Form? _contextTab;
    private ContextMenuStrip? _overflowMenu;
    private ToolTip? _toolTip;
    private NTTimer? _toolTipTimer;
    private object? _toolTipItem;
    private bool _toolTipShown;

    internal MdiTabStrip(MdiClient client)
    {
        _client = client;
        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    /// <summary>The layout of the visible tabs.</summary>
    private sealed class TabLayout
    {
        public required Form[] Tabs { get; init; }

        public required Rectangle[] Canonical { get; init; }

        public required Rectangle[] Items { get; init; }

        public int First { get; init; }

        public int Last { get; init; }

        public bool Overflow { get; init; }

        public Rectangle OverflowButton { get; init; }
    }

    private Form? MdiContainer => _client.ParentInternal as Form;

    /// <summary>Whether the strip is at the bottom of the MDI client (<see cref="Form.MdiTabAlignment"/>).</summary>
    internal bool NTBottom => MdiContainer?.MdiTabAlignment == TabAlignment.Bottom;

    private bool CloseButtons => MdiContainer?.ShowMdiTabCloseButtons ?? true;

    private bool Rtl => RightToLeft == RightToLeft.Yes;

    /// <summary>The height of a tab: the font or the icon, and the vertical padding.</summary>
    private int ItemHeight => Math.Max(FontHeight, IconSize) + 8;

    /// <summary>The height of the strip: the tabs, the margin above them and the line of the pane below them.</summary>
    internal int NTStripHeight => ItemHeight + TopMargin + 1;

    /// <summary>The visible MDI children, in the order of their tabs.</summary>
    internal Form[] NTTabs => GetLayout().Tabs;

    /// <summary>The index of the first tab shown when they do not all fit.</summary>
    internal int NTFirstVisible => GetLayout().First;

    /// <summary>The index of the last tab shown.</summary>
    internal int NTLastVisible => GetLayout().Last;

    /// <summary>Whether the tabs do not all fit (the overflow button is shown).</summary>
    internal bool NTOverflow => GetLayout().Overflow;

    /// <summary>The overflow button (strip coordinates), or an empty rectangle.</summary>
    internal Rectangle NTOverflowButtonBounds => GetLayout().Overflow ? Map(GetLayout().OverflowButton) : Rectangle.Empty;

    /// <summary>The context menu of the tabs (Close, Close Others, Close All), once opened.</summary>
    internal ContextMenuStrip? NTContextMenu => _contextMenu;

    /// <summary>The drop-down list of all the tabs, once opened.</summary>
    internal ContextMenuStrip? NTOverflowMenu => _overflowMenu;

    /// <summary>The tooltip of the tabs, once shown.</summary>
    internal ToolTip? NTToolTip => _toolTip;

    /// <summary>The text of the tooltip shown, or <see langword="null"/>.</summary>
    internal string? NTToolTipText => _toolTipShown ? ToolTipTextFor(_toolTipItem) : null;

    /// <summary>The bounds of a tab (strip coordinates), or an empty rectangle when it is not shown.</summary>
    internal Rectangle NTGetTabBounds(Form tab)
    {
        TabLayout layout = GetLayout();
        int index = Array.IndexOf(layout.Tabs, tab);
        return index >= 0 ? layout.Items[index] : Rectangle.Empty;
    }

    /// <summary>The close button of a tab (strip coordinates), or an empty rectangle.</summary>
    internal Rectangle NTGetCloseBounds(Form tab)
    {
        TabLayout layout = GetLayout();
        int index = Array.IndexOf(layout.Tabs, tab);
        return index >= 0 && !layout.Items[index].IsEmpty && CloseButtons ? Map(CloseBox(layout.Canonical[index])) : Rectangle.Empty;
    }

    internal void NTInvalidateLayout()
    {
        _layout = null;
        Invalidate();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Layout
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Maps a rectangle of the canonical frame (left to right, tabs at the top) to the strip.</summary>
    private Rectangle Map(Rectangle canonical)
    {
        Rectangle r = Orient(canonical);
        if (NTBottom)
        {
            r.Y = Height - r.Bottom;
        }

        return r;
    }

    /// <summary>Mirrors a canonical rectangle for right to left (the theme parts are drawn in this frame).</summary>
    private Rectangle Orient(Rectangle canonical)
    {
        if (Rtl)
        {
            canonical.X = Width - canonical.Right;
        }

        return canonical;
    }

    private Size MeasureText(string text)
        => string.IsNullOrEmpty(text) ? Size.Empty : TextRenderer.MeasureText(text, Font, new Size(int.MaxValue, int.MaxValue), s_textFlags);

    private static bool HasIcon(Form tab) => tab.ShowIcon && tab.Icon is not null;

    private int TabWidth(Form tab)
    {
        int width = TabPadding + Math.Min(MaxTextWidth, MeasureText(tab.Text).Width) + TabPadding;
        if (HasIcon(tab))
        {
            width += IconSize + 5;
        }

        if (CloseButtons)
        {
            width += CloseSize;
        }

        return Math.Max(MinTabWidth, width);
    }

    private TabLayout GetLayout()
    {
        if (_layout is { } layout)
        {
            return layout;
        }

        Form[] tabs = _client.NTDisplayOrder;
        int[] widths = [.. tabs.Select(TabWidth)];
        int available = Math.Max(0, Width - 2 * SideMargin);
        bool overflow = widths.Sum() > available;
        int first = 0;
        int last = tabs.Length - 1;
        Rectangle overflowButton = Rectangle.Empty;
        if (overflow)
        {
            // The tabs that fit before the overflow button, from the first visible one, keeping the active tab shown.
            available = Math.Max(0, available - OverflowWidth - 2);
            int active = Array.IndexOf(tabs, MdiContainer?.ActiveMdiChildInternal);
            first = Math.Clamp(_firstVisible, 0, Math.Max(0, tabs.Length - 1));
            if (active >= 0 && active < first)
            {
                first = active;
            }

            while (active > first && Sum(widths, first, active) > available)
            {
                first++;
            }

            while (first > 0 && Sum(widths, first - 1, tabs.Length - 1) <= available)
            {
                first--;
            }

            last = first;
            while (last + 1 < tabs.Length && Sum(widths, first, last + 1) <= available)
            {
                last++;
            }

            overflowButton = new Rectangle(Width - SideMargin - OverflowWidth, TopMargin, OverflowWidth, ItemHeight);
        }

        _firstVisible = first;
        Rectangle[] canonical = new Rectangle[tabs.Length];
        Rectangle[] items = new Rectangle[tabs.Length];
        int x = SideMargin;
        for (int i = first; i <= last && i < tabs.Length; i++)
        {
            int width = Math.Min(widths[i], Math.Max(MinTabWidth, available));
            canonical[i] = new Rectangle(x, TopMargin, width, ItemHeight);
            items[i] = Map(canonical[i]);
            x += width;
        }

        _layout = new TabLayout
        {
            Tabs = tabs,
            Canonical = canonical,
            Items = items,
            First = first,
            Last = Math.Min(last, tabs.Length - 1),
            Overflow = overflow,
            OverflowButton = overflowButton,
        };
        return _layout;
    }

    private static int Sum(int[] widths, int from, int to)
    {
        int sum = 0;
        for (int i = from; i <= to; i++)
        {
            sum += widths[i];
        }

        return sum;
    }

    /// <summary>The close button of a tab in the canonical frame.</summary>
    private Rectangle CloseBox(Rectangle item)
        => new(item.Right - TabPadding + 3 - CloseSize, item.Y + (item.Height - CloseSize) / 2 + 1, CloseSize, CloseSize);

    private int HitTestTab(Point p)
    {
        TabLayout layout = GetLayout();
        if (layout.Overflow && Map(layout.OverflowButton).Contains(p))
        {
            return -1;
        }

        for (int i = 0; i < layout.Items.Length; i++)
        {
            if (!layout.Items[i].IsEmpty && layout.Items[i].Contains(p))
            {
                return i;
            }
        }

        return -1;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        _layout = null;
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _layout = null;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Painting
    // ------------------------------------------------------------------------------------------------------------

    protected override void OnPaintBackground(PaintEventArgs e)
        => e.Graphics.FillRectangle(NTThemeBrushes.Brush(NTTheme.Get(KnownColor.Control)), ClientRectangle);

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        TabLayout layout = GetLayout();
        Form? active = MdiContainer?.ActiveMdiChildInternal;
        int selected = Array.IndexOf(layout.Tabs, active);

        // The edge of the pane under the tabs (the pane itself is the active child): the pane part, wider than the
        // strip so that its rounded corners stay outside, clipped to the strip.
        GraphicsState state = g.Save();
        g.SetClip(ClientRectangle);
        DrawPart(g, new Rectangle(-24, Height - 1, Width + 48, 48), PartPane, 1);
        g.Restore(state);

        for (int i = layout.First; i <= layout.Last && i < layout.Tabs.Length; i++)
        {
            if (i != selected && i != _hot)
            {
                PaintTab(g, layout, i, selected: false);
            }
        }

        if (_hot >= layout.First && _hot <= layout.Last && _hot < layout.Tabs.Length && _hot != selected)
        {
            PaintTab(g, layout, _hot, selected: false);
        }

        if (selected >= layout.First && selected <= layout.Last)
        {
            PaintTab(g, layout, selected, selected: true);
        }

        if (layout.Overflow)
        {
            Rectangle button = Map(layout.OverflowButton);
            if (_hotOverflow || _pressedOverflow)
            {
                NTVisualStyles.DrawBackground(g, "TOOLBAR", 1, _pressedOverflow ? 3 : 2, Rectangle.Inflate(button, -1, -2));
            }

            Rectangle glyph = new(button.X + (button.Width - 10) / 2, button.Y + (button.Height - 10) / 2, 10, 10);
            NTThemePainter.DrawGlyph(g, NTGlyph.ChevronDown, glyph, NTVisualStyles.GetTextColor(ThemeClass, PartTabItem, 1, disabled: false), 1.5f);
        }
    }

    /// <summary>Draws a theme part given in the canonical frame (flipped for a strip at the bottom).</summary>
    private void DrawPart(Graphics g, Rectangle canonical, int part, int state)
    {
        Rectangle oriented = Orient(canonical);
        if (!NTBottom)
        {
            DrawThemePart(g, oriented, part, state);
            return;
        }

        GraphicsState saved = g.Save();
        using Matrix flip = new(1, 0, 0, -1, 0, Height);
        g.MultiplyTransform(flip, MatrixOrder.Prepend);
        DrawThemePart(g, oriented, part, state);
        g.Restore(saved);
    }

    private static void DrawThemePart(Graphics g, Rectangle bounds, int part, int state)
    {
        NTPartStyle style = NTVisualStyles.GetStyle(ThemeClass, part, state);
        if (part == PartTabItem && style.EdgeStyle is { } edge and not NTEdgeStyle.Flat)
        {
            // Classic tabs: a raised edge on the left, top and right sides (the bottom opens on the pane).
            if (NTTheme.Current.ParseColor(style.Fill) is { } fill)
            {
                g.FillRectangle(NTThemeBrushes.Brush(fill), bounds);
            }

            NTClassic.DrawEdge(g, bounds, edge == NTEdgeStyle.Sunken3D ? 0xA : 0x5, 0x1 | 0x2 | 0x4 | 0x1000);
            return;
        }

        NTVisualStyles.DrawBackground(g, ThemeClass, part, state, bounds);
    }

    private void PaintTab(Graphics g, TabLayout layout, int index, bool selected)
    {
        Form tab = layout.Tabs[index];
        Rectangle canonical = layout.Canonical[index];
        int state = !Enabled ? 4 : selected ? 3 : index == _hot ? 2 : 1;
        if (selected)
        {
            // The active tab is a little larger and covers the edge of the pane: it opens on the child.
            DrawPart(g, new Rectangle(canonical.X - 2, canonical.Y - 2, canonical.Width + 4, canonical.Height + 3), PartTabItem, state);
        }
        else
        {
            // Adjacent tabs share their border.
            bool followed = NTVisualStyles.GetStyle(ThemeClass, PartTabItem, 1).EdgeStyle is null or NTEdgeStyle.Flat
                && index < layout.Last && layout.Canonical[index + 1].X == canonical.Right;
            DrawPart(g, new Rectangle(canonical.X, canonical.Y, canonical.Width + (followed ? 1 : 0), canonical.Height), PartTabItem, state);
        }

        Color color = !Enabled ? NTTheme.Get(KnownColor.GrayText) : NTVisualStyles.GetTextColor(ThemeClass, PartTabItem, state, disabled: false);
        int x = canonical.X + TabPadding;
        int right = canonical.Right - TabPadding;
        if (CloseButtons)
        {
            right = CloseBox(canonical).X - 3;
        }

        if (HasIcon(tab))
        {
            Rectangle icon = Map(new Rectangle(x, canonical.Y + (canonical.Height - IconSize) / 2, IconSize, IconSize));
            g.DrawIcon(tab.Icon!, icon);
            x += IconSize + 5;
        }

        if (right > x && !string.IsNullOrEmpty(tab.Text))
        {
            int textHeight = FontHeight;
            Rectangle text = Map(new Rectangle(x, canonical.Y + (canonical.Height - textHeight) / 2, right - x, textHeight));
            TextFormatFlags flags = s_textFlags | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter
                | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform;
            if (Rtl)
            {
                flags |= TextFormatFlags.RightToLeft | TextFormatFlags.Right;
            }

            TextRenderer.DrawText(g, tab.Text, Font, text, color, flags);
        }

        if (CloseButtons)
        {
            Rectangle close = Map(CloseBox(canonical));
            bool hot = index == _hot && _hotClose;
            bool pressed = _pressedClose == tab && hot;
            if (hot)
            {
                NTVisualStyles.DrawBackground(g, "TOOLBAR", 1, pressed ? 3 : 2, close);
            }

            // The close glyph is lighter on the inactive tabs that are not under the mouse.
            Color glyph = selected || index == _hot ? color : Color.FromArgb(160, color);
            Rectangle box = Rectangle.Inflate(close, -4, -4);
            NTThemePainter.DrawGlyph(g, NTGlyph.Close, box, glyph, 1f);
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Mouse
    // ------------------------------------------------------------------------------------------------------------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragTab is { } dragged && (e.Button & MouseButtons.Left) != 0)
        {
            Size drag = SystemInformation.DragSize;
            if (!_dragging && (Math.Abs(e.X - _dragStart.X) > drag.Width / 2 || Math.Abs(e.Y - _dragStart.Y) > drag.Height / 2))
            {
                _dragging = true;
                HideToolTip();
            }

            if (_dragging)
            {
                DragTo(dragged, e.X);
            }

            return;
        }

        UpdateHot(e.Location);
    }

    /// <summary>Reorders the dragged tab: it takes the place of the tab under the mouse once past its middle.</summary>
    private void DragTo(Form dragged, int x)
    {
        TabLayout layout = GetLayout();
        int from = Array.IndexOf(layout.Tabs, dragged);
        if (from < 0)
        {
            return;
        }

        for (int i = layout.First; i <= layout.Last && i < layout.Tabs.Length; i++)
        {
            Rectangle item = layout.Items[i];
            if (i == from || item.IsEmpty || x < item.Left || x >= item.Right)
            {
                continue;
            }

            // Past the middle of the neighbor in the direction of the move (left to right in the canonical frame).
            int middle = item.Left + item.Width / 2;
            bool forward = i > from;
            bool past = Rtl ? (forward ? x <= middle : x > middle) : (forward ? x >= middle : x < middle);
            if (past)
            {
                _client.NTMoveTab(dragged, i);
                _hot = i;
                Invalidate();
            }

            return;
        }
    }

    private void UpdateHot(Point p)
    {
        TabLayout layout = GetLayout();
        int hot = HitTestTab(p);
        bool hotClose = hot >= 0 && CloseButtons && Map(CloseBox(layout.Canonical[hot])).Contains(p);
        bool hotOverflow = layout.Overflow && Map(layout.OverflowButton).Contains(p);
        if (hot != _hot || hotClose != _hotClose || hotOverflow != _hotOverflow)
        {
            _hot = hot;
            _hotClose = hotClose;
            _hotOverflow = hotOverflow;
            Invalidate();
        }

        TrackToolTip(hotOverflow ? this : hotClose ? (object)("close", layout.Tabs[hot]) : hot >= 0 ? layout.Tabs[hot] : null);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        HideToolTip();
        TabLayout layout = GetLayout();
        if (layout.Overflow && Map(layout.OverflowButton).Contains(e.Location))
        {
            if (e.Button == MouseButtons.Left)
            {
                _pressedOverflow = true;
                Invalidate();
                ShowOverflowMenu();
                _pressedOverflow = false;
                Invalidate();
            }

            return;
        }

        int index = HitTestTab(e.Location);
        if (index < 0)
        {
            return;
        }

        Form tab = layout.Tabs[index];
        switch (e.Button)
        {
            case MouseButtons.Left:
                if (CloseButtons && Map(CloseBox(layout.Canonical[index])).Contains(e.Location))
                {
                    _pressedClose = tab;
                    _hot = index;
                    _hotClose = true;
                    Invalidate();
                    return;
                }

                MdiContainer?.NTActivateMdiTab(tab);
                _dragTab = tab;
                _dragStart = e.Location;
                _dragging = false;
                break;
            case MouseButtons.Middle:
                _pressedMiddle = tab;
                break;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        TabLayout layout = GetLayout();
        int index = HitTestTab(e.Location);
        Form? tab = index >= 0 ? layout.Tabs[index] : null;
        switch (e.Button)
        {
            case MouseButtons.Left:
                _dragTab = null;
                _dragging = false;
                if (_pressedClose is { } pressed)
                {
                    _pressedClose = null;
                    Invalidate();
                    if (pressed == tab && Map(CloseBox(layout.Canonical[index])).Contains(e.Location))
                    {
                        CloseTab(pressed);
                    }
                }

                break;
            case MouseButtons.Middle:
                // A middle click closes the tab (on release, over the tab where it was pressed).
                if (_pressedMiddle is { } middle && middle == tab)
                {
                    _pressedMiddle = null;
                    CloseTab(middle);
                }

                _pressedMiddle = null;
                break;
            case MouseButtons.Right when tab is not null:
                ShowContextMenu(tab, e.Location);
                break;
        }

        if (!IsDisposed)
        {
            UpdateHot(e.Location);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        HideToolTip();
        if (_hot >= 0 || _hotOverflow)
        {
            _hot = -1;
            _hotClose = false;
            _hotOverflow = false;
            Invalidate();
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Commands
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Closes the MDI child of a tab as its close button would (FormClosing can cancel it: the tab stays).</summary>
    internal static void CloseTab(Form tab)
    {
        if (!tab.IsDisposed)
        {
            tab.Close();
        }
    }

    /// <summary>Closes the tabs other than <paramref name="keep"/>; each one can cancel its own closing.</summary>
    internal void CloseOthers(Form? keep)
    {
        foreach (Form tab in _client.NTDisplayOrder)
        {
            if (tab != keep)
            {
                CloseTab(tab);
            }
        }
    }

    /// <summary>Opens the context menu of a tab (Close, Close Others, Close All) at a point of the strip.</summary>
    internal void ShowContextMenu(Form tab, Point location)
    {
        HideToolTip();
        _contextTab = tab;
        if (_contextMenu is null)
        {
            _contextMenu = new ContextMenuStrip();
            _contextMenu.Items.Add(new ToolStripMenuItem(SR.MdiTabClose, null, (s, e) =>
            {
                if (_contextTab is { } target)
                {
                    CloseTab(target);
                }
            })
            { Name = "Close", ShortcutKeyDisplayString = "Ctrl+F4" });
            _contextMenu.Items.Add(new ToolStripMenuItem(SR.MdiTabCloseOthers, null, (s, e) => CloseOthers(_contextTab)) { Name = "CloseOthers" });
            _contextMenu.Items.Add(new ToolStripMenuItem(SR.MdiTabCloseAll, null, (s, e) => CloseOthers(null)) { Name = "CloseAll" });
        }

        _contextMenu.Items[1].Enabled = _client.NTDisplayOrder.Length > 1;
        _contextMenu.RightToLeft = RightToLeft;
        _contextMenu.Show(this, location);
    }

    /// <summary>Opens the list of all the tabs under the overflow button (the active one checked).</summary>
    internal void ShowOverflowMenu()
    {
        HideToolTip();
        _overflowMenu ??= new ContextMenuStrip();
        foreach (ToolStripItem item in _overflowMenu.Items)
        {
            item.Image?.Dispose();
        }

        _overflowMenu.Items.Clear();
        Form? active = MdiContainer?.ActiveMdiChildInternal;
        foreach (Form tab in _client.NTDisplayOrder)
        {
            Form target = tab;
            ToolStripMenuItem item = new(WindowsFormsUtils.EscapeTextWithAmpersands(tab.Text) ?? string.Empty)
            {
                Checked = tab == active,
                Image = HasIcon(tab) ? tab.Icon!.ToBitmap() : null,
            };
            item.Click += (s, e) => MdiContainer?.NTActivateMdiTab(target);
            _overflowMenu.Items.Add(item);
        }

        _overflowMenu.RightToLeft = RightToLeft;
        Rectangle button = NTOverflowButtonBounds;
        bool bottom = NTBottom;
        Point anchor = Rtl ? new Point(button.Left, bottom ? button.Top : button.Bottom) : new Point(button.Right, bottom ? button.Top : button.Bottom);
        ToolStripDropDownDirection direction = (Rtl, bottom) switch
        {
            (false, false) => ToolStripDropDownDirection.BelowLeft,
            (true, false) => ToolStripDropDownDirection.BelowRight,
            (false, true) => ToolStripDropDownDirection.AboveLeft,
            _ => ToolStripDropDownDirection.AboveRight,
        };
        _overflowMenu.Show(this, anchor, direction);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Tooltips: the full title of a tab (it may be cut), "Close" on the close buttons, the overflow button
    // ------------------------------------------------------------------------------------------------------------

    private string? ToolTipTextFor(object? item) => item switch
    {
        Form tab => tab.Text,
        ValueTuple<string, Form> => SR.MdiTabCloseButtonTip,
        MdiTabStrip => SR.MdiTabListTip,
        _ => null,
    };

    private void TrackToolTip(object? item)
    {
        if (Equals(item, _toolTipItem))
        {
            return;
        }

        HideToolTip();
        _toolTipItem = item;
        if (item is not null)
        {
            _toolTipTimer ??= new NTTimer(OnToolTipTimer);
            _toolTipTimer.Interval = SystemInformation.MouseHoverTime;
            _toolTipTimer.Start();
        }
    }

    /// <summary>Shows the tooltip of the item under the mouse (the hover delay elapsed; called by tests directly).</summary>
    internal void OnToolTipTimer()
    {
        _toolTipTimer?.Stop();
        if (IsDisposed || !IsHandleCreated || ToolTipTextFor(_toolTipItem) is not { Length: > 0 } text)
        {
            return;
        }

        _toolTip ??= new ToolTip();
        Point p = PointToClient(MousePosition);
        _toolTip.Show(text, this, p.X, NTBottom ? p.Y - 24 : p.Y + 20);
        _toolTipShown = true;
    }

    private void HideToolTip()
    {
        _toolTipTimer?.Stop();
        _toolTipItem = null;
        if (_toolTipShown)
        {
            _toolTipShown = false;
            _toolTip?.Hide(this);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTipTimer?.Stop();
            _toolTip?.Dispose();
            _contextMenu?.Dispose();
            _overflowMenu?.Dispose();
        }

        base.Dispose(disposing);
    }
}
