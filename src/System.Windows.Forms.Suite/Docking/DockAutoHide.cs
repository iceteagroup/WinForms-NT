// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Animation;

namespace System.Windows.Forms.Suite;

/// <summary>The buttons of the auto-hidden panes at an edge of the workspace.</summary>
internal sealed class DockEdgeStrip : Control
{
    private const int IconSize = 16;
    private readonly DockWorkspace _workspace;
    private readonly DockEdge _edge;
    private readonly Timer _hover;
    private int _hot = -1;

    internal DockEdgeStrip(DockWorkspace workspace, DockEdge edge)
    {
        _workspace = workspace;
        _edge = edge;
        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        Visible = false;
        _hover = new Timer { Interval = Math.Max(1, SystemInformation.MouseHoverTime) };
        _hover.Tick += (_, _) =>
        {
            _hover.Stop();
            if (_hot >= 0 && _hot < Panes.Count && _workspace.OpenOnHover)
            {
                _workspace.OpenFlyout(Panes[_hot], byHover: true);
            }
        };
    }

    private bool Upright => DockTree.IsSideBySide(_edge);

    internal List<DockPane> Panes { get; private set; } = [];

    internal bool HasButtons => Panes.Count > 0;

    internal int Thickness => Math.Max(FontHeight, IconSize) + 10;

    internal void Sync()
    {
        Panes = [.. _workspace.AutoHiddenPanes.Where(p => p.Edge == _edge)];
        Visible = HasButtons;
        Invalidate();
    }

    internal Rectangle ButtonBounds(int index)
    {
        int at = 4;
        for (int i = 0; i < Panes.Count; i++)
        {
            DockPane pane = Panes[i];
            int length = VisualPaint.Measure(pane.Text, Font).Width + 18 + (pane.Image is null ? 0 : IconSize + 5);
            if (i == index)
            {
                bool rtl = !Upright && RightToLeft == RightToLeft.Yes;
                return Upright ? new Rectangle(0, at, Width, length) : new Rectangle(rtl ? Width - at - length : at, 0, length, Height);
            }

            at += length + 2;
        }

        return Rectangle.Empty;
    }

    private int ButtonAt(Point p)
    {
        for (int i = 0; i < Panes.Count; i++)
        {
            if (ButtonBounds(i).Contains(p))
            {
                return i;
            }
        }

        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hot = ButtonAt(e.Location);
        if (hot != _hot)
        {
            _hot = hot;
            _hover.Stop();
            if (hot >= 0 && _workspace.OpenOnHover)
            {
                _hover.Start();
            }

            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hot = -1;
        _hover.Stop();
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _hover.Stop();
        if (ButtonAt(e.Location) is int index and >= 0)
        {
            if (e.Button == MouseButtons.Left)
            {
                Press(Panes[index]);
            }
            else if (e.Button == MouseButtons.Right)
            {
                _workspace.ShowPaneMenu(Panes[index], this, e.Location);
            }
        }
    }

    private void Press(DockPane pane)
    {
        if (_workspace.Flyout.Pane == pane && pane.ContainsFocus)
        {
            _workspace.LeaveFlyout();
        }
        else
        {
            _workspace.Activate(pane);
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
        => e.Graphics.FillRectangle(NTThemeBrushes.Brush(DockColors.Back), ClientRectangle);

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        for (int i = 0; i < Panes.Count; i++)
        {
            DockPane pane = Panes[i];
            Rectangle bounds = ButtonBounds(i);
            bool open = _workspace.Flyout.Pane == pane;
            if (i == _hot || open)
            {
                g.FillRectangle(NTThemeBrushes.Brush(DockColors.Hot), bounds);
            }

            // The line is on the side of the workspace's edge.
            Rectangle line = _edge switch
            {
                DockEdge.Left => new Rectangle(bounds.X, bounds.Y, 3, bounds.Height),
                DockEdge.Right => new Rectangle(bounds.Right - 3, bounds.Y, 3, bounds.Height),
                DockEdge.Top => new Rectangle(bounds.X, bounds.Y, bounds.Width, 3),
                _ => new Rectangle(bounds.X, bounds.Bottom - 3, bounds.Width, 3),
            };
            g.FillRectangle(NTThemeBrushes.Brush(open || i == _hot ? DockColors.Accent : DockColors.Border), line);

            using DockGroupView.DrawingState _ = new(g);
            Rectangle box = bounds;
            if (Upright)
            {
                // Read from the top down, as the spine of a book.
                g.TranslateTransform(bounds.Right, bounds.Y);
                g.RotateTransform(90);
                box = new Rectangle(0, 0, bounds.Height, bounds.Width);
            }

            bool rtl = !Upright && RightToLeft == RightToLeft.Yes;
            int start = 9;
            if (pane.Image is { } image)
            {
                g.DrawImage(image, new Rectangle(rtl ? box.Right - start - IconSize : box.X + start, box.Y + (box.Height - IconSize) / 2, IconSize, IconSize));
                start += IconSize + 5;
            }

            Rectangle text = new(rtl ? box.X + 7 : box.X + start, box.Y, box.Width - start - 7, box.Height);
            VisualPaint.Text(g, pane.Text, Font, text, DockColors.Text, rtl ? HorizontalAlignment.Right : HorizontalAlignment.Left, rtl);
        }
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _workspace?.PerformLayout();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hover.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new StripAccessibleObject(this);

    private sealed class StripAccessibleObject(DockEdgeStrip owner) : ControlAccessibleObject(owner)
    {
        private readonly Dictionary<DockPane, ButtonAccessibleObject> _buttons = [];

        public override AccessibleRole Role => AccessibleRole.ToolBar;

        public override string? Name => SuiteText.Get("Dock_AutoHide");

        public override int GetChildCount() => owner.Panes.Count;

        public override AccessibleObject? GetChild(int index)
        {
            if (index < 0 || index >= owner.Panes.Count)
            {
                return null;
            }

            DockPane pane = owner.Panes[index];
            foreach (DockPane gone in _buttons.Keys.Where(p => !owner.Panes.Contains(p)).ToArray())
            {
                _buttons.Remove(gone);
            }

            return _buttons.TryGetValue(pane, out ButtonAccessibleObject? button) ? button : _buttons[pane] = new ButtonAccessibleObject(owner, pane);
        }
    }

    private sealed class ButtonAccessibleObject(DockEdgeStrip owner, DockPane pane) : NTItemAccessibleObject(owner)
    {
        protected override Rectangle ClientBounds => owner.ButtonBounds(owner.Panes.IndexOf(pane));

        public override AccessibleRole Role => AccessibleRole.PushButton;

        public override string? Name => pane.Text;

        public override AccessibleStates State => owner._workspace.Flyout.Pane == pane ? AccessibleStates.Expanded : AccessibleStates.Collapsed;

        public override string? DefaultAction => SR.AccessibleActionPress;

        public override void DoDefaultAction() => owner.Press(pane);
    }
}

/// <summary>The auto-hidden pane that has slid out, over the other panes.</summary>
internal sealed class DockFlyout : Control
{
    private const int GripSize = DockSurface.SplitterSize;
    private readonly DockWorkspace _workspace;
    private readonly Timer _timer = new() { Interval = 200 };
    private Rectangle _area;
    private int? _dragStart;
    private Size _dragSize;
    private int _away;
    private bool _closing;

    internal DockFlyout(DockWorkspace workspace)
    {
        _workspace = workspace;
        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.ContainerControl | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        TabStop = false;
        _timer.Tick += OnTick;
    }

    internal DockGroupNode? Node { get; private set; }

    internal DockPane? Pane => Node?.Selected;

    /// <summary>Whether the timer that closes it after the mouse has left is running.</summary>
    internal bool ClosesByItself => _timer.Enabled;

    internal void Open(DockPane pane, bool byHover)
    {
        if (Pane != pane)
        {
            Close();
            Node = new DockGroupNode { Selected = pane };
            Node.Panes.Add(pane);
            pane.Group = Node;
            DockGroupView view = new(_workspace, Node);
            Node.View = view;
            Controls.Add(view);
            view.Sync();
            Visible = true;
            Place(_area);
            BringToFront();
            _workspace.Strip(pane.Edge).Invalidate();
            if (!AnimationSettings.IsReducedMotion && AnimationSettings.ThemeAnimationsEnabled)
            {
                this.Animate(Animations.SlideIn(pane.Edge switch
                {
                    DockEdge.Left => SlideDirection.Left,
                    DockEdge.Right => SlideDirection.Right,
                    DockEdge.Top => SlideDirection.Down,
                    _ => SlideDirection.Up,
                }, subtle: true));
            }
        }

        _away = 0;
        _timer.Enabled = byHover;
    }

    /// <summary>The pane goes back behind its button.</summary>
    internal void Close()
    {
        if (Node is not { } node || _closing)
        {
            return;
        }

        _closing = true;
        try
        {
            _timer.Stop();
            _dragStart = null;
            DockPane pane = node.Selected!;
            this.StopAnimations();
            Node = null;
            pane.Group = null;
            Visible = false;
            _workspace.Park(pane);
            node.View?.Dispose();
            node.View = null;
            _workspace.Strip(pane.Edge).Invalidate();
        }
        finally
        {
            _closing = false;
        }
    }

    internal void StopTimer() => _timer.Dispose();

    internal void PlaceAgain() => Place(_area);

    internal void Place(Rectangle area)
    {
        _area = area;
        if (Pane is not { } pane)
        {
            return;
        }

        bool sideBySide = DockTree.IsSideBySide(pane.Edge);
        int extent = sideBySide ? area.Width : area.Height;
        int size = Math.Min((sideBySide ? pane.PaneSize.Width : pane.PaneSize.Height) + GripSize, Math.Max(extent - 24, extent / 2));
        Bounds = pane.Edge switch
        {
            DockEdge.Left => new Rectangle(area.X, area.Y, size, area.Height),
            DockEdge.Right => new Rectangle(area.Right - size, area.Y, size, area.Height),
            DockEdge.Top => new Rectangle(area.X, area.Y, area.Width, size),
            _ => new Rectangle(area.X, area.Bottom - size, area.Width, size),
        };
        PerformLayout();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Pane is { } pane && Node?.View is { } view)
        {
            view.Bounds = pane.Edge switch
            {
                DockEdge.Left => new Rectangle(0, 0, Width - GripSize, Height),
                DockEdge.Right => new Rectangle(GripSize, 0, Width - GripSize, Height),
                DockEdge.Top => new Rectangle(0, 0, Width, Height - GripSize),
                _ => new Rectangle(0, GripSize, Width, Height - GripSize),
            };
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (Pane is not { } pane || pane.ContainsFocus)
        {
            _timer.Stop();
            return;
        }

        Point mouse = MousePosition;
        DockEdgeStrip strip = _workspace.Strip(pane.Edge);
        bool near = RectangleToScreen(ClientRectangle).Contains(mouse) || strip.RectangleToScreen(strip.ButtonBounds(strip.Panes.IndexOf(pane))).Contains(mouse)
            || _workspace.PaneMenu is { Visible: true } || _dragStart is not null;
        _away = near ? 0 : _away + 1;
        if (_away >= 3)
        {
            _workspace.CloseFlyout();
        }
    }

    protected internal override void OnLeave(EventArgs e)
    {
        base.OnLeave(e);
        if (IsHandleCreated && !_closing)
        {
            // The focus is still on its way.
            BeginInvoke(() =>
            {
                if (!IsDisposed && !ContainsFocus && _workspace.PaneMenu is not { Visible: true })
                {
                    _workspace.CloseFlyout();
                }
            });
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Pane is not { } pane)
        {
            return;
        }

        bool sideBySide = DockTree.IsSideBySide(pane.Edge);
        Cursor = sideBySide ? Cursors.VSplit : Cursors.HSplit;
        if (_dragStart is { } start)
        {
            Point mouse = MousePosition;
            int moved = (sideBySide ? mouse.X : mouse.Y) - start;
            if (pane.Edge is DockEdge.Right or DockEdge.Bottom)
            {
                moved = -moved;
            }

            pane.SetPaneSizeCore(sideBySide ? new Size(_dragSize.Width + moved, _dragSize.Height) : new Size(_dragSize.Width, _dragSize.Height + moved));
            Place(_area);
            _workspace.NoteLayoutChanged();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && Pane is { } pane)
        {
            Point mouse = MousePosition;
            _dragStart = DockTree.IsSideBySide(pane.Edge) ? mouse.X : mouse.Y;
            _dragSize = pane.PaneSize;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragStart = null;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
        => e.Graphics.FillRectangle(NTThemeBrushes.Brush(DockColors.Border), ClientRectangle);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
        }

        base.Dispose(disposing);
    }
}

public partial class DockWorkspace
{
    /// <summary>A pane that is not shown waits here: it keeps the font, the colors and the data binding of the workspace.</summary>
    internal void Park(DockPane pane) => MovePane(pane, _parking, visible: false);

    /// <summary>
    /// Puts a pane into another control. Taking it out of the old one moves the focus, and what hears of that can ask
    /// for a move of the same pane before this one has arrived: that waits until it has.
    /// </summary>
    internal void MovePane(DockPane pane, Control parent, bool visible)
    {
        if (_moving == pane || (pane.Parent == parent && !visible))
        {
            return;
        }

        DockPane? outer = _moving;
        bool committing = _committing;
        _moving = pane;
        _committing = true;
        try
        {
            if (!visible)
            {
                pane.Visible = false;
            }

            pane.Parent = parent;
        }
        finally
        {
            _moving = outer;
            _committing = committing;
        }

        if (!committing && _commitAgain)
        {
            Commit();
        }
    }

    internal void OpenFlyout(DockPane pane, bool byHover)
    {
        if (_flyout.Pane == pane && !byHover)
        {
            _flyout.Open(pane, byHover: false);
            return;
        }

        if (_flyout.Pane is { ContainsFocus: true } && byHover)
        {
            return;
        }

        _flyout.Open(pane, byHover);
    }

    internal void CloseFlyout() => _flyout.Close();

    /// <summary>Closes the pane that slid out and goes back to the document.</summary>
    internal void LeaveFlyout()
    {
        DockPane? pane = _flyout.Pane;
        DockPane? next = ActiveDocument ?? _recent.Find(p => p != pane && p.IsShown);
        CloseFlyout();
        if (next is not null)
        {
            Activate(next);
        }
        else
        {
            SetActive(null);
        }
    }
}
