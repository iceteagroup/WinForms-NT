// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Drawing.Drawing2D;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

// WinForms-NT rendering and interaction of OrgChart (the wisej.web.OrgChart.js widget and its mixin): the tidy
// tree layout of the web widget (top-down or left-right), node cards with tone avatars, connectors and
// "− N reports" expand buttons painted with SDM; scrolling, panning by dragging the background, Ctrl+wheel zoom,
// drag and drop reparenting and tree keyboard navigation.
public partial class OrgChart
{
    private const int NodeWidth = 184;
    private const int NodeHeight = 58;
    private const int ExpandHeight = 24;
    private const int SiblingGap = 24;
    private const int LevelGap = 42;
    private const int ChartMargin = 24;

    private sealed class Box
    {
        public OrgNode Node;
        public Box Parent;
        public readonly List<Box> Children = new();
        public int Depth;
        public int ChildCount;
        public bool Expanded;
        public int Width = NodeWidth;
        public int Height = NodeHeight;
        public float Span;
        public float X;
        public float Y;

        public RectangleF Bounds => new(X, Y, Width, Height);

        public RectangleF ExpandBounds => new(X, Y + Height + 2, Width, ExpandHeight);
    }

    private sealed class DragState
    {
        public Box Box;
        public Point Origin;
        public Point Location;
        public PointF Offset;
        public bool Active;
        public Box Target;
        public bool Pan;
        public Point PanStart;
    }

    private readonly List<Box> _boxes = new();
    private readonly Dictionary<OrgNode, Box> _boxByNode = new();
    private bool _layoutValid;
    private SizeF _contentSize;
    private float _zoom = 1f;
    private PlanningScrollBar _hScroll;
    private PlanningScrollBar _vScroll;
    private PlanningScrollBar _scrollTracking;
    private OrgNode _selected;
    private OrgNode _focus;
    private OrgNode _hoverNode;
    private OrgNode _hoverExpand;
    private OrgNode _pressedExpand;
    private DragState _drag;
    private Font _detailFont;

    private void InitializeNT()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        _hScroll = new PlanningScrollBar(vertical: false, this) { SmallChange = 40 };
        _vScroll = new PlanningScrollBar(vertical: true, this) { SmallChange = 40 };
        _hScroll.ValueChanged += () => { PlaceTemplates(); Invalidate(); };
        _vScroll.ValueChanged += () => { PlaceTemplates(); Invalidate(); };
    }

    private void DisposeNT()
    {
        _detailFont?.Dispose();
        _detailFont = null;
    }

    private void InvalidateLayout()
    {
        _layoutValid = false;
        if (IsHandleCreated)
        {
            EnsureLayout();
        }

        Invalidate();
    }

    #region Colors

    private static Color TextColor => ModernTheme.Get("OrgChart.Text", "#14213A", "#E6E9F2");
    private static Color MutedColor => ModernTheme.Get("OrgChart.Muted", "#8491A8", "#8B95AB");
    private static Color BorderColor => ModernTheme.Get("OrgChart.Border", "#DFE4EF", "#363D50");
    private static Color PrimaryColor => ModernTheme.Get("OrgChart.Primary", "#4F46E5", "#8B85FF");
    private static Color NodeColor => ModernTheme.Get("OrgChart.Background", "#FFFFFF", "#1E2433");
    private static Color ConnectorColor => ModernTheme.Get("OrgChart.Connector", "#DCE2ED", "#3A4256");
    private static Color DropColor => ModernTheme.Get("OrgChart.Drop", "#EEF0FF", "#2B2A52");

    private static (Color Back, Color Text) AvatarColors(MeterTone tone) => tone switch
    {
        MeterTone.Neutral => (ModernTheme.Get("OrgChart.Avatar.Neutral", "#EDF0F5", "#2C3345"), ModernTheme.Get("OrgChart.Avatar.Neutral.Text", "#64748B", "#A3ACBF")),
        MeterTone.Success => (ModernTheme.Get("OrgChart.Avatar.Success", "#D9F2E6", "#173D2C"), ModernTheme.Get("OrgChart.Avatar.Success.Text", "#00945B", "#2BC47E")),
        MeterTone.Warning => (ModernTheme.Get("OrgChart.Avatar.Warning", "#FFE8D1", "#4A3420"), ModernTheme.Get("OrgChart.Avatar.Warning.Text", "#BD6200", "#F7A04B")),
        MeterTone.Danger => (ModernTheme.Get("OrgChart.Avatar.Danger", "#FFE4E8", "#4A2328"), ModernTheme.Get("OrgChart.Avatar.Danger.Text", "#D62040", "#F2606B")),
        _ => (ModernTheme.Get("OrgChart.Avatar.Primary", "#E1E5FF", "#2E2C5C"), PrimaryColor),
    };

    #endregion

    #region Layout

    private Font DetailFont => _detailFont ??= PlanningGraphics.Mono(8f);

    private bool Horizontal => ChartLayout == OrgChartLayout.LeftRight;

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        InvalidateLayout();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ArrangeScrollBars();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        InvalidateLayout();
    }

    private void EnsureLayout()
    {
        if (!_layoutValid)
        {
            LayoutNodes();
            ArrangeScrollBars();
            PlaceTemplates();
        }
    }

    /// <summary>The _layoutNodes of the web widget: subtree spans, level offsets, centered parents.</summary>
    private void LayoutNodes()
    {
        _layoutValid = true;
        _boxes.Clear();
        _boxByNode.Clear();
        Dictionary<string, Box> byId = new(StringComparer.Ordinal);
        Dictionary<string, int> childCounts = new(StringComparer.Ordinal);
        foreach (OrgNode node in Nodes)
        {
            if (!string.IsNullOrEmpty(node.ParentId))
            {
                childCounts[node.ParentId] = childCounts.TryGetValue(node.ParentId, out int count) ? count + 1 : 1;
            }
        }

        foreach (OrgNode node in Nodes.Where(IsVisible))
        {
            Box box = new() { Node = node, Expanded = IsExpanded(node), ChildCount = childCounts.TryGetValue(node.Id, out int count) ? count : 0 };
            if (templates.TryGetValue(node, out UserControl template))
            {
                box.Width = Math.Max(80, template.Width + 24);
                box.Height = Math.Max(40, template.Height + 20);
            }

            byId[node.Id] = box;
            _boxByNode[node] = box;
        }

        List<Box> roots = new();
        foreach (Box box in byId.Values)
        {
            if (byId.TryGetValue(box.Node.ParentId, out Box parent) && parent != box)
            {
                box.Parent = parent;
                parent.Children.Add(box);
            }
            else
            {
                roots.Add(box);
            }
        }

        bool horizontal = Horizontal;
        List<float> levels = new();
        float Cross(Box b) => horizontal ? b.Height + (b.ChildCount > 0 ? 28 : 0) : b.Width;
        float Major(Box b) => horizontal ? b.Width : b.Height + (b.ChildCount > 0 ? 28 : 0);
        float Measure(Box box, int depth)
        {
            box.Depth = depth;
            _boxes.Add(box);
            while (levels.Count <= depth)
            {
                levels.Add(0);
            }

            levels[depth] = Math.Max(levels[depth], Major(box));
            float size = 0;
            for (int i = 0; i < box.Children.Count; i++)
            {
                size += Measure(box.Children[i], depth + 1) + (i > 0 ? SiblingGap : 0);
            }

            return box.Span = Math.Max(Cross(box), size);
        }

        foreach (Box root in roots)
        {
            Measure(root, 0);
        }

        float[] offsets = new float[levels.Count];
        float major = ChartMargin;
        for (int i = 0; i < levels.Count; i++)
        {
            offsets[i] = major;
            major += levels[i] + LevelGap;
        }

        void Place(Box box, float cross)
        {
            float breadth = Cross(box);
            box.X = horizontal ? offsets[box.Depth] : cross + (box.Span - breadth) / 2;
            box.Y = horizontal ? cross + (box.Span - breadth) / 2 : offsets[box.Depth];
            float childrenSpan = box.Children.Sum(c => c.Span) + Math.Max(0, box.Children.Count - 1) * SiblingGap;
            float start = cross + (box.Span - childrenSpan) / 2;
            foreach (Box child in box.Children)
            {
                Place(child, start);
                start += child.Span + SiblingGap;
            }
        }

        float position = ChartMargin;
        foreach (Box root in roots)
        {
            Place(root, position);
            position += root.Span + SiblingGap;
        }

        _contentSize = horizontal ? new SizeF(Math.Max(48, major - 18), position) : new SizeF(position, Math.Max(48, major - 18));
        if (_selected is not null && !_boxByNode.ContainsKey(_selected))
        {
            _selected = null;
        }

        if (_focus is not null && !_boxByNode.ContainsKey(_focus))
        {
            _focus = null;
        }
    }

    private void ArrangeScrollBars()
    {
        Rectangle client = ClientRectangle;
        int thickness = PlanningScrollBar.Thickness;
        int width = (int)Math.Ceiling(_contentSize.Width * _zoom), height = (int)Math.Ceiling(_contentSize.Height * _zoom);
        bool h = width > client.Width, v = height > client.Height - (h ? thickness : 0);
        h = width > client.Width - (v ? thickness : 0);
        _hScroll.SetRange(h ? width : 0, client.Width - (v ? thickness : 0));
        _vScroll.SetRange(v ? height : 0, client.Height - (h ? thickness : 0));
        _hScroll.Bounds = h ? new Rectangle(0, client.Bottom - thickness, client.Width - (v ? thickness : 0), thickness) : Rectangle.Empty;
        _vScroll.Bounds = v ? new Rectangle(client.Right - thickness, 0, thickness, client.Height - (h ? thickness : 0)) : Rectangle.Empty;
    }

    private PointF ToClient(PointF content) => new(content.X * _zoom - _hScroll.Value, content.Y * _zoom - _vScroll.Value);

    private RectangleF ToClient(RectangleF content) => new(ToClient(content.Location), new SizeF(content.Width * _zoom, content.Height * _zoom));

    private PointF ToContent(Point client) => new((client.X + _hScroll.Value) / _zoom, (client.Y + _vScroll.Value) / _zoom);

    private void PlaceTemplates()
    {
        if (templates.Count == 0)
        {
            return;
        }

        foreach ((OrgNode node, UserControl template) in templates)
        {
            if (_boxByNode.TryGetValue(node, out Box box))
            {
                RectangleF r = ToClient(box.Bounds);
                template.Location = new Point((int)Math.Round(r.X + 12 * _zoom), (int)Math.Round(r.Y + 10 * _zoom));
                template.Visible = _drag is not { Active: true } || _drag.Box != box;
            }
            else
            {
                template.Visible = false;
            }
        }
    }

    private Box BoxAt(Point client, out bool expand)
    {
        PointF p = ToContent(client);
        expand = false;
        for (int i = _boxes.Count - 1; i >= 0; i--)
        {
            Box box = _boxes[i];
            if (box.Bounds.Contains(p))
            {
                return box;
            }

            if (box.ChildCount > 0 && box.ExpandBounds.Contains(p))
            {
                expand = true;
                return box;
            }
        }

        return null;
    }

    /// <summary>The bounds of a node card in client coordinates (tests).</summary>
    internal Rectangle GetNodeBounds(OrgNode node)
    {
        EnsureLayout();
        return _boxByNode.TryGetValue(node, out Box box) ? Rectangle.Round(ToClient(box.Bounds)) : Rectangle.Empty;
    }

    /// <summary>The bounds of the expand button of a node in client coordinates (tests).</summary>
    internal Rectangle GetExpandBounds(OrgNode node)
    {
        EnsureLayout();
        return _boxByNode.TryGetValue(node, out Box box) && box.ChildCount > 0 ? Rectangle.Round(ToClient(box.ExpandBounds)) : Rectangle.Empty;
    }

    /// <summary>The zoom factor (Ctrl+wheel, Ctrl+plus/minus/0).</summary>
    internal float ZoomFactor => _zoom;

    private void SetZoom(float zoom, Point anchor)
    {
        zoom = Math.Clamp(zoom, 0.25f, 2f);
        if (Math.Abs(zoom - _zoom) < 0.001f)
        {
            return;
        }

        PointF content = ToContent(anchor);
        _zoom = zoom;
        ArrangeScrollBars();
        _hScroll.Value = (int)Math.Round(content.X * _zoom - anchor.X);
        _vScroll.Value = (int)Math.Round(content.Y * _zoom - anchor.Y);
        PlaceTemplates();
        Invalidate();
    }

    #endregion

    #region Painting

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        EnsureLayout();
        Graphics g = e.Graphics;
        PlanningGraphics.Smooth(g);
        GraphicsState state = g.Save();
        g.TranslateTransform(-_hScroll.Value, -_vScroll.Value);
        g.ScaleTransform(_zoom, _zoom);
        RectangleF visible = new(ToContent(e.ClipRectangle.Location), new SizeF(e.ClipRectangle.Width / _zoom, e.ClipRectangle.Height / _zoom));
        PaintConnectors(g, visible);
        string reportText = ControlText.Get("OrgChartDefaultReportText", ReportText);
        string reportsText = ControlText.Get("OrgChartDefaultReportsText", ReportsText);
        foreach (Box box in _boxes)
        {
            RectangleF area = RectangleF.Union(box.Bounds, box.ExpandBounds);
            if (!area.IntersectsWith(visible))
            {
                continue;
            }

            PaintNode(g, box, box.Bounds, _drag is { Active: true } && _drag.Box == box ? 0.35f : 1f);
            if (box.ChildCount > 0)
            {
                string text = string.Format(CultureInfo.CurrentCulture, box.ChildCount == 1 ? reportText : reportsText, box.ChildCount);
                RectangleF r = box.ExpandBounds;
                bool hot = _hoverExpand == box.Node || (Focused && _focus == box.Node && _focusOnExpand);
                if (hot)
                {
                    PlanningGraphics.FillRound(g, DropColor, r, 10);
                }

                PlanningGraphics.Text(g, text.Length > 0 ? (box.Expanded ? "− " : "+ ") + text : "", DetailFont, Rectangle.Round(r), hot ? PrimaryColor : MutedColor,
                    PlanningGraphics.SingleLine | TextFormatFlags.HorizontalCenter);
            }
        }

        g.Restore(state);
        if (_drag is { Active: true } drag)
        {
            RectangleF ghost = new(drag.Location.X - drag.Offset.X * _zoom, drag.Location.Y - drag.Offset.Y * _zoom, drag.Box.Width * _zoom, drag.Box.Height * _zoom);
            state = g.Save();
            PlanningGraphics.Shadow(g, ghost, 9 * _zoom, Color.Black, 8);
            g.TranslateTransform(ghost.X, ghost.Y);
            g.ScaleTransform(_zoom, _zoom);
            PaintNode(g, drag.Box, new RectangleF(0, 0, drag.Box.Width, drag.Box.Height), 1f, ghost: true);
            g.Restore(state);
        }

        _hScroll.Paint(g);
        _vScroll.Paint(g);
        if (!Enabled)
        {
            using SolidBrush veil = new(PlanningGraphics.WithAlpha(NTTheme.Resolve(BackColor), 0.45f));
            g.FillRectangle(veil, ClientRectangle);
        }
    }

    private void PaintConnectors(Graphics g, RectangleF visible)
    {
        bool horizontal = Horizontal;
        using Pen pen = new(ConnectorColor);
        foreach (Box parent in _boxes)
        {
            foreach (Box child in parent.Children)
            {
                float x1 = parent.X + (horizontal ? parent.Width : parent.Width / 2f), y1 = parent.Y + (horizontal ? parent.Height / 2f : parent.Height);
                float x2 = child.X + (horizontal ? 0 : child.Width / 2f), y2 = child.Y + (horizontal ? child.Height / 2f : 0);
                RectangleF bounds = RectangleF.FromLTRB(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2) + 1, Math.Max(y1, y2) + 1);
                if (!bounds.IntersectsWith(visible))
                {
                    continue;
                }

                if (horizontal)
                {
                    float x = (x1 + x2) / 2;
                    g.DrawLines(pen, new PointF[] { new(x1, y1), new(x, y1), new(x, y2), new(x2, y2) });
                }
                else
                {
                    float y = (y1 + y2) / 2;
                    g.DrawLines(pen, new PointF[] { new(x1, y1), new(x1, y), new(x2, y), new(x2, y2) });
                }
            }
        }
    }

    private void PaintNode(Graphics g, Box box, RectangleF r, float opacity, bool ghost = false)
    {
        OrgNode node = box.Node;
        bool selected = node == _selected;
        bool focused = Focused && node == _focus && !_focusOnExpand;
        bool target = _drag is { Active: true } && _drag.Target == box && !ghost;
        Color back = target ? DropColor : NodeColor;
        Color border = target || selected || focused ? PrimaryColor : node == _hoverNode && !ghost ? PlanningGraphics.Blend(PrimaryColor, BorderColor, 0.35f) : BorderColor;
        if (opacity < 1)
        {
            back = PlanningGraphics.WithAlpha(back, opacity);
            border = PlanningGraphics.WithAlpha(border, opacity);
        }

        if (focused)
        {
            PlanningGraphics.DrawRound(g, PlanningGraphics.WithAlpha(PrimaryColor, 0.25f), 3, RectangleF.Inflate(r, 2, 2), 11);
        }

        PlanningGraphics.FillRound(g, back, r, 9);
        PlanningGraphics.DrawRound(g, border, 1, r, 9);
        if (templates.ContainsKey(node) && !ghost)
        {
            return;
        }

        Color text = opacity < 1 ? PlanningGraphics.WithAlpha(TextColor, opacity) : TextColor;
        Color muted = opacity < 1 ? PlanningGraphics.WithAlpha(MutedColor, opacity) : MutedColor;
        RectangleF avatar = new(r.X + 11, r.Y + (r.Height - 30) / 2, 30, 30);
        (Color avatarBack, Color avatarText) = AvatarColors(node.Tone);
        if (node.Image is Image image)
        {
            using GraphicsPath circle = new();
            circle.AddEllipse(avatar);
            GraphicsState state = g.Save();
            g.SetClip(circle, CombineMode.Intersect);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(image, avatar);
            g.Restore(state);
        }
        else
        {
            PlanningGraphics.FillRound(g, opacity < 1 ? PlanningGraphics.WithAlpha(avatarBack, opacity) : avatarBack, avatar, 15);
            PlanningGraphics.Text(g, PlanningGraphics.Initials(node.Text), DetailFont, Rectangle.Round(avatar), opacity < 1 ? PlanningGraphics.WithAlpha(avatarText, opacity) : avatarText,
                PlanningGraphics.SingleLine | TextFormatFlags.HorizontalCenter);
        }

        float textX = avatar.Right + 10;
        int width = (int)(r.Right - 11 - textX);
        int titleHeight = Font.Height, subHeight = DetailFont.Height;
        float top = r.Y + (r.Height - titleHeight - 2 - subHeight) / 2;
        PlanningGraphics.Text(g, node.Text, Font, new Rectangle((int)textX, (int)top, width, titleHeight), text);
        PlanningGraphics.Text(g, node.SubText, DetailFont, new Rectangle((int)textX, (int)top + titleHeight + 2, width, subHeight), muted);
    }

    #endregion

    #region Mouse

    private bool _focusOnExpand;

    private PlanningScrollBar ScrollBarAt(Point p) => _hScroll.Contains(p) ? _hScroll : _vScroll.Contains(p) ? _vScroll : null;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        EnsureLayout();
        if (CanFocus && !Focused)
        {
            Focus();
        }

        if (ScrollBarAt(e.Location) is PlanningScrollBar bar)
        {
            _scrollTracking = bar;
            bar.OnMouseDown(e.Location, e.Button);
            Capture = true;
            return;
        }

        if (!Enabled || e.Button is not (MouseButtons.Left or MouseButtons.Middle))
        {
            return;
        }

        Box box = BoxAt(e.Location, out bool expand);
        if (box is null || e.Button == MouseButtons.Middle)
        {
            // Pan the chart by dragging the background.
            _drag = new DragState { Pan = true, Origin = e.Location, PanStart = new Point(_hScroll.Value, _vScroll.Value) };
            Capture = true;
            return;
        }

        if (expand)
        {
            _pressedExpand = box.Node;
            return;
        }

        _focus = box.Node;
        _focusOnExpand = false;
        if (e.Clicks >= 2)
        {
            OnNodeDoubleClick(new OrgNodeEventArgs(box.Node));
            return;
        }

        PointF content = ToContent(e.Location);
        _drag = new DragState { Box = box, Origin = e.Location, Location = e.Location, Offset = new PointF(content.X - box.X, content.Y - box.Y) };
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_scrollTracking is not null)
        {
            _scrollTracking.OnMouseMove(e.Location);
            return;
        }

        _hScroll.OnMouseMove(e.Location);
        _vScroll.OnMouseMove(e.Location);
        DragState drag = _drag;
        if (drag is not null && drag.Pan)
        {
            _hScroll.Value = drag.PanStart.X - (e.X - drag.Origin.X);
            _vScroll.Value = drag.PanStart.Y - (e.Y - drag.Origin.Y);
            if (Cursor != Cursors.SizeAll && (Math.Abs(e.X - drag.Origin.X) > 2 || Math.Abs(e.Y - drag.Origin.Y) > 2))
            {
                Cursor = Cursors.SizeAll;
            }

            return;
        }

        if (drag is not null)
        {
            Size threshold = SystemInformation.DragSize;
            if (!drag.Active && AllowDragReparent && (Math.Abs(e.X - drag.Origin.X) > threshold.Width / 2 || Math.Abs(e.Y - drag.Origin.Y) > threshold.Height / 2))
            {
                drag.Active = true;
                PlaceTemplates();
            }

            if (drag.Active)
            {
                drag.Location = e.Location;
                Box target = BoxAt(e.Location, out bool expand);
                drag.Target = target is not null && !expand && CanParent(drag.Box, target) ? target : null;
                Invalidate();
            }

            return;
        }

        Box hover = BoxAt(e.Location, out bool onExpand);
        OrgNode hoverNode = hover is not null && !onExpand ? hover.Node : null;
        OrgNode hoverExpand = hover is not null && onExpand ? hover.Node : null;
        if (hoverNode != _hoverNode || hoverExpand != _hoverExpand)
        {
            _hoverNode = hoverNode;
            _hoverExpand = hoverExpand;
            Cursor = hover is not null && Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    /// <summary>The _canParent of the web widget: not the current parent, not the node or one of its descendants.</summary>
    private bool CanParent(Box item, Box target)
    {
        if (!Enabled || !AllowDragReparent || item.Node.ParentId == target.Node.Id)
        {
            return false;
        }

        for (Box b = target; b is not null; b = b.Parent)
        {
            if (b == item)
            {
                return false;
            }
        }

        return true;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_scrollTracking is not null)
        {
            _scrollTracking.OnMouseUp(e.Location, e.Button);
            _scrollTracking = null;
            Capture = false;
            return;
        }

        if (_pressedExpand is OrgNode pressed)
        {
            _pressedExpand = null;
            Box box = BoxAt(e.Location, out bool expand);
            if (box?.Node == pressed && expand && Enabled)
            {
                SetExpanded(pressed, !IsExpanded(pressed));
            }

            return;
        }

        DragState drag = _drag;
        _drag = null;
        Capture = false;
        if (drag is null)
        {
            return;
        }

        if (drag.Pan)
        {
            Cursor = Cursors.Default;
            return;
        }

        if (drag.Active)
        {
            PlaceTemplates();
            Invalidate();
            if (drag.Target is Box target && Enabled && AllowDragReparent)
            {
                try
                {
                    webMove = true;
                    MoveNode(drag.Box.Node, target.Node);
                }
                finally
                {
                    webMove = false;
                }
            }

            return;
        }

        if (Enabled && BoxAt(e.Location, out bool onExpand) == drag.Box && !onExpand)
        {
            _selected = drag.Box.Node;
            Invalidate();
            OnNodeClick(new OrgNodeEventArgs(drag.Box.Node));
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
        {
            _scrollTracking?.Cancel();
            _scrollTracking = null;
            if (_drag is not null && MouseButtons == MouseButtons.None)
            {
                return;
            }

            CompleteDrag();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hScroll.OnMouseLeave();
        _vScroll.OnMouseLeave();
        if (_hoverNode is not null || _hoverExpand is not null)
        {
            _hoverNode = _hoverExpand = null;
            Invalidate();
        }
    }

    /// <summary>
    ///  A finger dragged on the chart pans it, on a person as well as on the background (touch backends,
    ///  NTTopLevelWindow.GetTouchPanTarget); a tap selects, and holding still before moving drags the person onto another
    ///  (the touch backends turn a long press into a mouse drag), as on the Kanban board.
    /// </summary>
    internal override bool NTTouchScrolls
    {
        get
        {
            EnsureLayout();
            return _hScroll.IsNeeded || _vScroll.IsNeeded;
        }
    }

    internal override bool NTHandlesMouseWheel => _hScroll.IsNeeded || _vScroll.IsNeeded;

    /// <summary>Scroll chaining: an axis the chart cannot scroll further passes the movement to the page around it.</summary>
    internal override bool? NTCanScrollFurther(bool vertical, bool forward)
    {
        EnsureLayout();
        return (vertical ? _vScroll : _hScroll).CanScrollFurther(forward);
    }

    internal override NTScrollArea NTScrollArea
    {
        get
        {
            EnsureLayout();
            Rectangle client = ClientRectangle;
            Rectangle bounds = Rectangle.FromLTRB(0, 0, _vScroll.IsNeeded ? _vScroll.Bounds.Left : client.Right, _hScroll.IsNeeded ? _hScroll.Bounds.Top : client.Bottom);
            return new(bounds, new Point(_hScroll.Value, _vScroll.Value), new Point(_hScroll.MaxValue, _vScroll.MaxValue), 0)
            {
                Wheel = _vScroll.WheelStep,
                WheelX = _hScroll.WheelStep,
                Bars = [_hScroll.Bar, _vScroll.Bar],
            };
        }
    }

    /// <summary>
    ///  WM_MOUSEHWHEEL scrolls sideways; a finger (wheel deltas of one unit per pixel) moves the chart with it, pixel for
    ///  pixel, instead of the wheel's lines.
    /// </summary>
    internal override bool NTZoomsWithWheel => true;

    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        EnsureLayout();
        if (NTTopLevelWindow.IsTouchMovement)
        {
            // A positive vertical delta is the finger moving down (towards the top); a positive horizontal one, left.
            return deltaY != 0 ? _vScroll.OnWheel(deltaY) : _hScroll.OnWheel(-deltaX);
        }

        if (deltaY != 0 || deltaX == 0)
        {
            return base.NTOnMouseWheel(location, deltaX, deltaY);
        }

        return _hScroll.OnWheel(-deltaX);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        EnsureLayout();
        if ((ModifierKeys & Keys.Control) != 0)
        {
            SetZoom(_zoom * (e.Delta > 0 ? 1.15f : 1 / 1.15f), e.Location);
        }
        else if ((ModifierKeys & Keys.Shift) != 0 || !_vScroll.IsNeeded)
        {
            _hScroll.OnWheel(e.Delta);
        }
        else
        {
            _vScroll.OnWheel(e.Delta);
        }

        if (e is HandledMouseEventArgs handled)
        {
            handled.Handled = true;
        }
    }

    private void CompleteDrag()
    {
        if (_drag is not null)
        {
            _drag = null;
            Cursor = Cursors.Default;
            PlaceTemplates();
            Invalidate();
        }
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled)
        {
            Capture = false;
            CompleteDrag();
        }

        Invalidate();
    }

    #endregion

    #region Keyboard

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        EnsureLayout();
        _focus ??= _selected ?? _boxes.FirstOrDefault()?.Node;
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Left:
            case Keys.Right:
            case Keys.Up:
            case Keys.Down:
            case Keys.Home:
            case Keys.End:
                return true;
        }

        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !Enabled)
        {
            return;
        }

        EnsureLayout();
        Box box = _focus is not null && _boxByNode.TryGetValue(_focus, out Box current) ? current : null;
        if (e.Control && e.KeyCode is Keys.Add or Keys.Oemplus or Keys.Subtract or Keys.OemMinus or Keys.D0 or Keys.NumPad0)
        {
            Point center = new(ClientSize.Width / 2, ClientSize.Height / 2);
            SetZoom(e.KeyCode is Keys.D0 or Keys.NumPad0 ? 1f : _zoom * (e.KeyCode is Keys.Add or Keys.Oemplus ? 1.15f : 1 / 1.15f), center);
            e.Handled = true;
            return;
        }

        if (box is null)
        {
            if (_boxes.Count > 0 && e.KeyCode is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Home or Keys.End)
            {
                FocusNode(_boxes[0]);
                e.Handled = true;
            }

            return;
        }

        bool horizontal = Horizontal;
        switch (e.KeyCode)
        {
            case Keys.Enter:
            case Keys.Space:
                if (_focusOnExpand)
                {
                    SetExpanded(box.Node, !box.Expanded);
                }
                else
                {
                    _selected = box.Node;
                    OnNodeClick(new OrgNodeEventArgs(box.Node));
                }

                break;
            case Keys.Add:
            case Keys.Oemplus:
            case Keys.Subtract:
            case Keys.OemMinus:
                if (box.ChildCount > 0)
                {
                    SetExpanded(box.Node, e.KeyCode is Keys.Add or Keys.Oemplus);
                }

                break;
            case Keys.Home:
                FocusNode(_boxes[0]);
                break;
            case Keys.End:
                FocusNode(_boxes[^1]);
                break;
            case Keys.Up:
            case Keys.Down:
            case Keys.Left:
            case Keys.Right:
                // Toward the root / toward the children / previous / next sibling (rotated for LeftRight).
                bool toParent = horizontal ? e.KeyCode == Keys.Left : e.KeyCode == Keys.Up;
                bool toChild = horizontal ? e.KeyCode == Keys.Right : e.KeyCode == Keys.Down;
                if (toParent)
                {
                    if (box.Parent is Box parent)
                    {
                        FocusNode(parent);
                    }
                }
                else if (toChild)
                {
                    if (box.Children.Count > 0)
                    {
                        FocusNode(box.Children[0]);
                    }
                }
                else
                {
                    int step = e.KeyCode is Keys.Left or Keys.Up ? -1 : 1;
                    List<Box> level = _boxes.Where(b => b.Depth == box.Depth).OrderBy(b => horizontal ? b.Y : b.X).ToList();
                    int index = level.IndexOf(box) + step;
                    if (index >= 0 && index < level.Count)
                    {
                        FocusNode(level[index]);
                    }
                }

                break;
            default:
                return;
        }

        e.Handled = true;
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        // Tab moves between the node cards and their expand buttons (the focusable widgets of the web control).
        if ((keyData & Keys.KeyCode) == Keys.Tab && (keyData & (Keys.Control | Keys.Alt)) == 0 && Focused && _focus is not null)
        {
            EnsureLayout();
            List<(Box Box, bool Expand)> order = new();
            foreach (Box b in _boxes)
            {
                order.Add((b, false));
                if (b.ChildCount > 0)
                {
                    order.Add((b, true));
                }
            }

            int index = order.FindIndex(o => o.Box.Node == _focus && o.Expand == _focusOnExpand);
            int next = index + ((keyData & Keys.Shift) != 0 ? -1 : 1);
            if (index >= 0 && next >= 0 && next < order.Count)
            {
                FocusNode(order[next].Box, order[next].Expand);
                return true;
            }
        }

        return base.ProcessDialogKey(keyData);
    }

    private void FocusNode(Box box, bool expand = false)
    {
        _focus = box.Node;
        _focusOnExpand = expand;
        RectangleF r = ToClient(RectangleF.Union(box.Bounds, box.ChildCount > 0 ? box.ExpandBounds : box.Bounds));
        Rectangle view = new(0, 0, ClientSize.Width - (_vScroll.IsNeeded ? PlanningScrollBar.Thickness : 0), ClientSize.Height - (_hScroll.IsNeeded ? PlanningScrollBar.Thickness : 0));
        if (r.Left < 0)
        {
            _hScroll.Value += (int)Math.Floor(r.Left) - 8;
        }
        else if (r.Right > view.Right)
        {
            _hScroll.Value += (int)Math.Ceiling(r.Right - view.Right) + 8;
        }

        if (r.Top < 0)
        {
            _vScroll.Value += (int)Math.Floor(r.Top) - 8;
        }
        else if (r.Bottom > view.Bottom)
        {
            _vScroll.Value += (int)Math.Ceiling(r.Bottom - view.Bottom) + 8;
        }

        Invalidate();
    }

    #endregion
}
