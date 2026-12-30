// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Suite;

/// <summary>
///  A drag of panes with the mouse. Nothing changes until they are dropped: the place they would take is shown, and Escape
///  or the other mouse button ends it. A floating window moves with the mouse and goes back when the drag is cancelled.
/// </summary>
internal sealed class DockDrag
{
    internal enum Action
    {
        Tab,
        Beside,
        Edge,
    }

    internal sealed record Target(DockSurface Surface, DockGroupNode? Group, Action Action, DockEdge Edge, int Index, Rectangle Preview);

    internal sealed record Guide(Rectangle Bounds, Target Target);

    private readonly DockWorkspace _workspace;
    private readonly DockFloatingWindow? _window;
    private readonly Point _windowStart;
    private readonly Size _grab;
    private readonly DockOverlay _overlay;
    private readonly DockDragLabel? _label;
    private readonly Cursor _cursor;
    private DockSurface? _surface;
    private DockGroupNode? _group;
    private bool _ended;

    internal DockDrag(DockWorkspace workspace, Control source, DockPane[] panes, bool wholeWindow, Point pressed)
    {
        _workspace = workspace;
        Source = source;
        Panes = panes;
        _cursor = source.Cursor;
        _overlay = new DockOverlay();
        Point mouse = Control.MousePosition;
        if (wholeWindow && source.FindForm() is DockFloatingWindow { WindowState: FormWindowState.Normal } window)
        {
            _window = window;
            _windowStart = window.Location;
            Point grabbed = source.PointToScreen(pressed);
            _grab = new Size(grabbed.X - window.Left, grabbed.Y - window.Top);
            window.Opacity = 0.7;
        }
        else
        {
            _label = new DockDragLabel(workspace, panes);
        }

        source.Capture = true;
        source.Cursor = Cursors.SizeAll;
        Move(mouse);
    }

    /// <summary>The control that has the mouse.</summary>
    internal Control Source { get; }

    internal DockPane[] Panes { get; }

    internal Target? Current { get; private set; }

    internal IReadOnlyList<Guide> Guides => _overlay.Guides;

    internal DockSurface? OverSurface => _surface;

    internal void Move(Point mouse)
    {
        if (_ended)
        {
            return;
        }

        if (_window is not null)
        {
            _window.Location = new Point(mouse.X - _grab.Width, mouse.Y - _grab.Height);
        }

        DockSurface? surface = (Control.ModifierKeys & Keys.Control) != 0 ? null : SurfaceAt(mouse);
        DockGroupNode? group = null;
        Point at = default;
        if (surface is not null)
        {
            at = surface.PointToClient(mouse);
            group = surface.Groups.FirstOrDefault(g => g.IsShown && g.Bounds.Contains(at));
        }

        if (surface != _surface || group != _group)
        {
            _surface = surface;
            _group = group;
            if (surface is null)
            {
                _overlay.Guides = [];
                _overlay.Parent = null;
            }
            else
            {
                _overlay.Guides = BuildGuides(surface, group);
                if (_overlay.Parent != surface.Parent)
                {
                    _overlay.Parent = surface.Parent;
                }

                _overlay.Bounds = surface.Bounds;
                _overlay.BringToFront();
            }
        }

        Target? target = null;
        if (surface is not null)
        {
            target = _overlay.Guides.FirstOrDefault(g => g.Bounds.Contains(at))?.Target;
            if (target is null && group?.View is { } view && view.DropIndex(new Point(at.X - group.Bounds.X, at.Y - group.Bounds.Y)) is int index and >= 0 && CanTab(group))
            {
                target = new Target(surface, group, Action.Tab, default, index, group.Bounds);
            }
        }

        Current = target;
        _overlay.Show(target);
        _label?.Follow(mouse, target is not null);
    }

    private DockSurface? SurfaceAt(Point mouse)
    {
        foreach (DockFloatingWindow window in _workspace.FloatingWindows.Reverse())
        {
            if (window != _window && window.Visible && window.Bounds.Contains(mouse))
            {
                return window.Surface.RectangleToScreen(window.Surface.ClientRectangle).Contains(mouse) ? window.Surface : null;
            }
        }

        DockSurface surface = _workspace.Surface;
        return _workspace.Visible && surface.RectangleToScreen(surface.ClientRectangle).Contains(mouse) ? surface : null;
    }

    // ------------------------------------------------------------------------------------------------------------
    // What is allowed
    // ------------------------------------------------------------------------------------------------------------

    private bool All(DockPlaces place) => Array.TrueForAll(Panes, p => p.Allows(place));

    private bool HasDocument => Array.Exists(Panes, p => p.Kind == DockPaneKind.Document);

    private static DockPlaces PlaceOf(DockEdge edge) => edge switch
    {
        DockEdge.Left => DockPlaces.Left,
        DockEdge.Top => DockPlaces.Top,
        DockEdge.Right => DockPlaces.Right,
        _ => DockPlaces.Bottom,
    };

    /// <summary>Whether the panes may be in the place where a group is.</summary>
    private bool CanJoin(DockSurface surface, DockGroupNode group)
    {
        if (HasDocument && !group.IsDocuments)
        {
            return false;
        }

        if (surface.FloatingWindow is not null)
        {
            return All(DockPlaces.Floating);
        }

        return group.IsDocuments ? All(DockPlaces.Documents) : _workspace.EdgeOf(group) is not { } edge || All(PlaceOf(edge));
    }

    /// <summary>Whether nothing else is in the group: then it is where the panes are already.</summary>
    private bool IsOwn(DockGroupNode group) => group.Panes.Count > 0 && group.Panes.TrueForAll(p => Panes.Contains(p));

    private bool CanTab(DockGroupNode group) => _surface is { } surface && CanJoin(surface, group) && !IsOwn(group);

    private bool CanBeside(DockSurface surface, DockGroupNode group, DockEdge edge)
    {
        if (IsOwn(group))
        {
            return false;
        }

        // A tool pane beside documents is at that edge of them; a document there starts another group of documents.
        bool toolBesideDocuments = group.IsDocuments && !HasDocument && surface.FloatingWindow is null;
        return toolBesideDocuments ? All(PlaceOf(edge)) : CanJoin(surface, group) && !(group.IsPermanent && group.Panes.Count == 0);
    }

    private List<Guide> BuildGuides(DockSurface surface, DockGroupNode? group)
    {
        const int size = DockOverlay.GuideSize, gap = 4, margin = 10;
        List<Guide> guides = [];
        Rectangle all = surface.ClientRectangle;
        if (group is not null)
        {
            // In the middle of the group, but not over the guides at the edges of the surface.
            int reach = size * 3 / 2 + gap + margin + size + 6;
            int x = Math.Clamp(group.Bounds.X + group.Bounds.Width / 2, Math.Min(reach, all.Width / 2), Math.Max(all.Width - reach, all.Width / 2)) - size / 2;
            int y = Math.Clamp(group.Bounds.Y + group.Bounds.Height / 2, Math.Min(reach, all.Height / 2), Math.Max(all.Height - reach, all.Height / 2)) - size / 2;
            if (CanTab(group))
            {
                guides.Add(new Guide(new Rectangle(x, y, size, size), new Target(surface, group, Action.Tab, default, -1, group.Bounds)));
            }

            foreach (DockEdge edge in Enum.GetValues<DockEdge>())
            {
                if (CanBeside(surface, group, edge))
                {
                    (int dx, int dy) = Direction(edge);
                    guides.Add(new Guide(new Rectangle(x + dx * (size + gap), y + dy * (size + gap), size, size),
                        new Target(surface, group, Action.Beside, edge, -1, Slice(group.Bounds, edge, group.IsDocuments && !HasDocument ? Extent(edge) : 0))));
                }
            }
        }

        if (surface.FloatingWindow is null && !HasDocument)
        {
            foreach (DockEdge edge in Enum.GetValues<DockEdge>())
            {
                if (All(PlaceOf(edge)))
                {
                    Rectangle bounds = edge switch
                    {
                        DockEdge.Left => new Rectangle(margin, (all.Height - size) / 2, size, size),
                        DockEdge.Right => new Rectangle(all.Right - margin - size, (all.Height - size) / 2, size, size),
                        DockEdge.Top => new Rectangle((all.Width - size) / 2, margin, size, size),
                        _ => new Rectangle((all.Width - size) / 2, all.Bottom - margin - size, size, size),
                    };
                    guides.Add(new Guide(bounds, new Target(surface, null, Action.Edge, edge, -1, Slice(all, edge, Extent(edge)))));
                }
            }
        }

        return guides;
    }

    internal static (int X, int Y) Direction(DockEdge edge) => edge switch
    {
        DockEdge.Left => (-1, 0),
        DockEdge.Right => (1, 0),
        DockEdge.Top => (0, -1),
        _ => (0, 1),
    };

    private int Extent(DockEdge edge) => DockTree.IsSideBySide(edge) ? Panes[0].PaneSize.Width : Panes[0].PaneSize.Height;

    /// <summary>The part of an area that the panes would take.</summary>
    private static Rectangle Slice(Rectangle area, DockEdge edge, int extent)
    {
        int space = DockTree.IsSideBySide(edge) ? area.Width : area.Height;
        int half = Math.Max(DockSurface.MinimumGroupSize, (space - DockSurface.SplitterSize) / 2);
        extent = extent <= 0 ? half : Math.Min(extent, Math.Max(half, space - 2 * DockSurface.MinimumGroupSize));
        return edge switch
        {
            DockEdge.Left => area with { Width = extent },
            DockEdge.Right => new Rectangle(area.Right - extent, area.Y, extent, area.Height),
            DockEdge.Top => area with { Height = extent },
            _ => new Rectangle(area.X, area.Bottom - extent, area.Width, extent),
        };
    }

    // ------------------------------------------------------------------------------------------------------------
    // The end
    // ------------------------------------------------------------------------------------------------------------

    internal void Drop()
    {
        if (_ended)
        {
            return;
        }

        Target? target = Current;
        Point mouse = Control.MousePosition;
        End();
        DockPane active = Array.Find(Panes, p => p.IsActive) ?? Panes[0];
        switch (target)
        {
            case { Action: Action.Tab, Group: { } group }:
                _workspace.MoveToTabs(Panes, group, target.Index);
                break;
            case { Action: Action.Beside, Group: { } group }:
                _workspace.MoveBeside(Panes, _window, group, target.Edge, 0);
                break;
            case { Action: Action.Edge }:
                _workspace.MoveToEdge(Panes, _window, target.Edge);
                break;
            case null when _window is null && All(DockPlaces.Floating):
                DockPane first = Panes[0];
                Size size = first.FloatingBounds.IsEmpty ? new Size(Math.Max(220, Source.Width), Math.Max(180, Math.Min(Source.Height, 480))) : first.FloatingBounds.Size;
                _workspace.FloatPanes(Panes, new Rectangle(mouse.X - Math.Min(80, size.Width / 3), mouse.Y - 12, size.Width, size.Height));
                break;
            case null when _window is { IsDisposed: false } window:
                // Dropped where its bar cannot be reached any more: back onto the screen.
                window.Bounds = DockWorkspace.OnScreen(window.Bounds);
                break;
        }

        _workspace.Activate(active);
    }

    internal void Cancel()
    {
        if (_ended)
        {
            return;
        }

        End();
        if (_window is { IsDisposed: false } window)
        {
            window.Location = _windowStart;
        }
    }

    internal void CaptureLost()
    {
        if (!_ended)
        {
            Cancel();
        }
    }

    private void End()
    {
        _ended = true;
        _workspace.EndDrag();
        Source.Cursor = _cursor;
        Source.Capture = false;
        _overlay.Parent = null;
        _overlay.Dispose();
        _label?.Dispose();
        if (_window is { IsDisposed: false } window)
        {
            window.Opacity = 1;
        }
    }
}

/// <summary>Shows the guides and the place the panes would take, over a surface.</summary>
internal sealed class DockOverlay : Control
{
    internal const int GuideSize = 34;
    private IReadOnlyList<DockDrag.Guide> _guides = [];
    private DockDrag.Target? _target;

    internal DockOverlay()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.Transparent;
        TabStop = false;
    }

    internal IReadOnlyList<DockDrag.Guide> Guides
    {
        get => _guides;
        set
        {
            _guides = value;
            Invalidate();
        }
    }

    internal void Show(DockDrag.Target? target)
    {
        if (_target != target)
        {
            _target = target;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        using DockGroupView.DrawingState _ = new(g);
        if (_target is { } target)
        {
            VisualPaint.FillRound(g, DockColors.Preview, target.Preview, 4);
            VisualPaint.StrokeRound(g, DockColors.Accent, target.Preview, 4, 2);
        }

        foreach (DockDrag.Guide guide in _guides)
        {
            bool hot = guide.Target == _target;
            VisualPaint.FillRound(g, hot ? DockColors.Accent : DockColors.Content, guide.Bounds, 5);
            VisualPaint.StrokeRound(g, hot ? DockColors.Accent : DockColors.Border, guide.Bounds, 5);
            Color ink = hot ? NTTheme.Get(KnownColor.HighlightText) : DockColors.Accent;

            // A small window, with the part that the panes would take filled.
            Rectangle box = Rectangle.Inflate(guide.Bounds, -9, -9);
            using Pen pen = new(ink, 1.4f);
            g.DrawRectangle(pen, box);
            Rectangle part = guide.Target.Action == DockDrag.Action.Tab ? box : guide.Target.Edge switch
            {
                DockEdge.Left => box with { Width = box.Width / 2 },
                DockEdge.Right => new Rectangle(box.Right - box.Width / 2, box.Y, box.Width / 2, box.Height),
                DockEdge.Top => box with { Height = box.Height / 2 },
                _ => new Rectangle(box.X, box.Bottom - box.Height / 2, box.Width, box.Height / 2),
            };
            g.FillRectangle(NTThemeBrushes.Brush(ink), guide.Target.Action == DockDrag.Action.Tab ? new Rectangle(part.X, part.Y, part.Width / 2, 4) : part);
        }
    }
}

/// <summary>The title of the dragged panes beside the mouse, also outside the application's windows.</summary>
internal sealed class DockDragLabel : Form
{
    private readonly string _text;

    internal DockDragLabel(DockWorkspace workspace, DockPane[] panes)
    {
        _text = panes.Length == 1 ? panes[0].Text : $"{panes[0].Text} (+{panes.Length - 1})";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Font = workspace.Font;
        Owner = workspace.FindForm();
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Size size = VisualPaint.Measure(_text, Font);
        Size = new Size(Math.Min(320, size.Width + 20), size.Height + 12);
    }

    protected override bool ShowWithoutActivation => true;

    internal void Follow(Point mouse, bool overTarget)
    {
        Location = new Point(mouse.X + 14, mouse.Y + 18);
        Opacity = overTarget ? 0.6 : 0.95;
        if (!Visible)
        {
            Show();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.FillRectangle(NTThemeBrushes.Brush(DockColors.Content), ClientRectangle);
        e.Graphics.DrawRectangle(NTThemeBrushes.Pen(DockColors.Accent), 0, 0, Width - 1, Height - 1);
        VisualPaint.Text(e.Graphics, _text, Font, Rectangle.Inflate(ClientRectangle, -9, 0), DockColors.Text);
    }
}

public partial class DockWorkspace
{
    /// <param name="source">The control that has the mouse.</param>
    /// <param name="panes">What is dragged.</param>
    /// <param name="wholeWindow">Whether that is all of a floating window, which then moves with the mouse.</param>
    /// <param name="pressed">Where the button was pressed, in the source.</param>
    internal void StartDrag(Control source, DockPane[] panes, bool wholeWindow, Point pressed)
    {
        if (!AllowDragging || Drag is not null || panes.Length == 0 || Array.Exists(panes, p => p.AllowedPlaces == DockPlaces.None))
        {
            return;
        }

        CloseFlyout();
        Drag = new DockDrag(this, source, panes, wholeWindow, pressed);
    }

    internal void EndDrag() => Drag = null;
}
