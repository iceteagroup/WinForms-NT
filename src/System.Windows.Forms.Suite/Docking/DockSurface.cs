// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Suite;

/// <summary>
///  Shows a layout tree: the middle of the workspace, or the content of a floating window. The groups are its child
///  controls; the splitters are the gaps between them, handled here.
/// </summary>
internal sealed class DockSurface : Control
{
    internal const int SplitterSize = 5;
    internal const int MinimumGroupSize = 48;
    internal const int KeyboardStep = 16;

    internal sealed record Splitter(DockSplitNode Split, DockNode Before, DockNode After, Rectangle Bounds);

    private readonly List<Splitter> _splitters = [];
    private Splitter? _dragged;
    private Splitter? _hot;
    private int _dragStart;
    private (double Before, double After) _dragLengths;

    internal DockSurface(DockWorkspace workspace, DockFloatingWindow? window)
    {
        Workspace = workspace;
        FloatingWindow = window;
        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        TabStop = false;
    }

    internal DockWorkspace Workspace { get; }

    /// <summary>The window it is in, or null for the workspace itself.</summary>
    internal DockFloatingWindow? FloatingWindow { get; }

    internal DockNode? Root { get; set; }

    internal IReadOnlyList<Splitter> Splitters => _splitters;

    internal IEnumerable<DockGroupNode> Groups => Root?.Groups ?? [];

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        Arrange();
    }

    /// <summary>Places the groups; called after every change of the tree.</summary>
    internal void Arrange()
    {
        _splitters.Clear();
        if (Root is { IsShown: true } root && ClientSize is { Width: > 0, Height: > 0 })
        {
            Arrange(root, ClientRectangle);
        }

        Invalidate();
    }

    private void Arrange(DockNode node, Rectangle bounds)
    {
        node.Bounds = bounds;
        if (node is DockGroupNode group)
        {
            if (group.View is { } view)
            {
                view.Bounds = bounds;
            }

            return;
        }

        DockSplitNode split = (DockSplitNode)node;
        List<DockNode> shown = split.Children.FindAll(c => c.IsShown);
        if (shown.Count == 1)
        {
            Arrange(shown[0], bounds);
            return;
        }

        int extent = Math.Max(0, (split.SideBySide ? bounds.Width : bounds.Height) - SplitterSize * (shown.Count - 1));
        int[] sizes = Distribute(shown, split.SideBySide, extent);
        int at = split.SideBySide ? bounds.X : bounds.Y;
        for (int i = 0; i < shown.Count; i++)
        {
            // In a space smaller than the splitters alone nothing leaves it.
            at = Math.Min(at, split.SideBySide ? bounds.Right : bounds.Bottom);
            Arrange(shown[i], split.SideBySide ? new Rectangle(at, bounds.Y, sizes[i], bounds.Height) : new Rectangle(bounds.X, at, bounds.Width, sizes[i]));
            at += sizes[i];
            if (i + 1 < shown.Count)
            {
                _splitters.Add(new Splitter(split, shown[i], shown[i + 1],
                    split.SideBySide ? new Rectangle(at, bounds.Y, SplitterSize, bounds.Height) : new Rectangle(bounds.X, at, bounds.Width, SplitterSize)));
                at += SplitterSize;
            }
        }
    }

    /// <summary>
    ///  The sizes of the nodes of a split. With documents among them, the others keep their size in pixels and the
    ///  documents take the rest; without, all share the space in proportion. In a space that is too small everything
    ///  shrinks, and comes back to its size when there is room again.
    /// </summary>
    internal static int[] Distribute(IReadOnlyList<DockNode> nodes, bool sideBySide, int extent)
    {
        double[] sizes = new double[nodes.Count];
        double fixedSum = 0, fillSum = 0, fillMinimum = 0;
        bool anyFill = nodes.Any(n => n.Fills);
        for (int i = 0; i < nodes.Count; i++)
        {
            double length = Math.Max(1, nodes[i].Length);
            if (anyFill && !nodes[i].Fills)
            {
                fixedSum += length;
            }
            else
            {
                fillSum += length;
                fillMinimum += sideBySide ? nodes[i].MinimumExtent.Width : nodes[i].MinimumExtent.Height;
            }
        }

        double shrink = 1;
        if (anyFill && fixedSum > 0)
        {
            double room = Math.Max(extent - fillMinimum, extent / 2.0 * fixedSum / (fixedSum + fillMinimum));
            shrink = Math.Min(1, room / fixedSum);
        }

        double rest = extent - (anyFill ? fixedSum * shrink : 0);
        for (int i = 0; i < nodes.Count; i++)
        {
            double length = Math.Max(1, nodes[i].Length);
            sizes[i] = anyFill && !nodes[i].Fills ? length * shrink : rest * length / fillSum;
        }

        // Whole pixels that add up: round the edges, not the sizes.
        int[] result = new int[nodes.Count];
        double edge = 0;
        int last = 0;
        for (int i = 0; i < nodes.Count; i++)
        {
            edge += sizes[i];
            int next = i == nodes.Count - 1 ? extent : (int)Math.Round(edge);
            result[i] = Math.Max(0, next - last);
            last = next;
        }

        return result;
    }

    internal Splitter? SplitterAt(Point p) => _splitters.Find(s => s.Bounds.Contains(p));

    /// <summary>Moves a splitter by a number of pixels, within the minimum sizes on both sides.</summary>
    internal bool MoveSplitter(Splitter splitter, int delta)
    {
        FixLengths(splitter.Split);
        return MoveSplitter(splitter, delta, splitter.Before.Length, splitter.After.Length);
    }

    private bool MoveSplitter(Splitter splitter, int delta, double before, double after)
    {
        bool sideBySide = splitter.Split.SideBySide;
        int minimumBefore = sideBySide ? splitter.Before.MinimumExtent.Width : splitter.Before.MinimumExtent.Height;
        int minimumAfter = sideBySide ? splitter.After.MinimumExtent.Width : splitter.After.MinimumExtent.Height;
        double low = Math.Min(0, minimumBefore - before), high = Math.Max(0, after - minimumAfter);
        double moved = Math.Clamp(delta, low, high);
        if (splitter.Before.Length == before + moved && splitter.After.Length == after - moved)
        {
            return false;
        }

        splitter.Before.Length = before + moved;
        splitter.After.Length = after - moved;
        Arrange();
        Workspace.NoteLayoutChanged();
        return true;
    }

    /// <summary>The lengths of the nodes of a split become what they have on the screen now.</summary>
    private static void FixLengths(DockSplitNode split)
    {
        foreach (DockNode child in split.Children)
        {
            if (child.IsShown)
            {
                child.Length = Math.Max(1, split.SideBySide ? child.Bounds.Width : child.Bounds.Height);
            }
        }
    }

    /// <summary>Moves the nearest splitter of a group in a direction (the keyboard).</summary>
    internal bool ResizeGroup(DockGroupNode group, DockEdge direction)
    {
        bool sideBySide = DockTree.IsSideBySide(direction);
        int delta = direction is DockEdge.Left or DockEdge.Top ? -KeyboardStep : KeyboardStep;
        for (DockNode node = group; node.Parent is { } parent; node = parent)
        {
            if (parent.SideBySide != sideBySide)
            {
                continue;
            }

            Splitter? splitter = _splitters.Find(s => s.Before == node) ?? _splitters.Find(s => s.After == node);
            if (splitter is not null)
            {
                return MoveSplitter(splitter, delta);
            }
        }

        return false;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragged is { } dragged)
        {
            MoveSplitter(dragged, (dragged.Split.SideBySide ? e.X : e.Y) - _dragStart, _dragLengths.Before, _dragLengths.After);
            return;
        }

        SetHot(SplitterAt(e.Location));
    }

    private void SetHot(Splitter? splitter)
    {
        Cursor = splitter is null ? Cursors.Default : splitter.Split.SideBySide ? Cursors.VSplit : Cursors.HSplit;
        if (_hot?.Bounds != splitter?.Bounds)
        {
            _hot = splitter;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_dragged is null)
        {
            SetHot(null);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && SplitterAt(e.Location) is { } splitter)
        {
            FixLengths(splitter.Split);
            _dragged = splitter;
            _dragStart = splitter.Split.SideBySide ? e.X : e.Y;
            _dragLengths = (splitter.Before.Length, splitter.After.Length);
            Capture = true;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragged = null;
        SetHot(SplitterAt(e.Location));
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
        {
            _dragged = null;
        }
    }

    /// <summary>Escape while a splitter is dragged: it goes back.</summary>
    internal bool CancelDrag()
    {
        if (_dragged is not { } dragged)
        {
            return false;
        }

        dragged.Before.Length = _dragLengths.Before;
        dragged.After.Length = _dragLengths.After;
        _dragged = null;
        Capture = false;
        Arrange();
        Workspace.NoteLayoutChanged();
        return true;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
        => e.Graphics.FillRectangle(NTThemeBrushes.Brush(DockColors.Back), ClientRectangle);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if ((_dragged ?? _hot) is { } hot && _splitters.Find(s => s.Before == hot.Before && s.After == hot.After) is { } current)
        {
            Rectangle line = current.Bounds;
            line.Inflate(current.Split.SideBySide ? -1 : 0, current.Split.SideBySide ? 0 : -1);
            e.Graphics.FillRectangle(NTThemeBrushes.Brush(DockColors.Accent), line);
        }
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new SurfaceAccessibleObject(this);

    private sealed class SurfaceAccessibleObject(DockSurface owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => AccessibleRole.Pane;

        public override string? Name => owner.FloatingWindow?.Text ?? owner.Workspace.AccessibleName ?? owner.Workspace.Name;
    }
}

/// <summary>
///  The colors of the docking controls: from the theme in use, with a palette name each so that a theme can set them.
/// </summary>
internal static class DockColors
{
    internal static Color Accent => NTTheme.Accent;

    internal static Color Back => Get("Dock.Back", NTTheme.Get(KnownColor.Control));

    internal static Color Content => Get("Dock.Content", NTTheme.Get(KnownColor.Window));

    internal static Color Text => Get("Dock.Text", NTTheme.Get(KnownColor.ControlText));

    internal static Color DimText => Get("Dock.DimText", VisualPaint.Mix(Text, Back, 0.78));

    internal static Color Border => Get("Dock.Border", VisualPaint.Mix(Text, Back, NTTheme.IsDark ? 0.22 : 0.18));

    internal static Color Caption => Get("Dock.Caption", VisualPaint.Mix(Text, Back, 0.05));

    internal static Color ActiveCaption => Get("Dock.ActiveCaption", VisualPaint.Mix(Accent, Back, NTTheme.IsDark ? 0.32 : 0.16));

    internal static Color Hot => Get("Dock.Hot", VisualPaint.Mix(Text, Back, 0.12));

    internal static Color Preview => Get("Dock.Preview", Color.FromArgb(NTTheme.IsDark ? 110 : 80, Accent));

    private static Color Get(string name, Color fallback) => NTTheme.Current.HasColor(name) ? NTTheme.Get(name) : fallback;
}
