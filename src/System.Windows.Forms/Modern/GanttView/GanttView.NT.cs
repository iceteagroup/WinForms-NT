// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Drawing.Drawing2D;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

// WinForms-NT rendering and interaction of GanttView (the wisej.web.GanttView.js widget and its mixin): a fixed
// task list and timeline header, a scrolling chart painted with SDM (only the visible rows and days), dependency
// arrows, drag to move/resize/change progress/link, keyboard navigation and Ctrl+wheel time scale zoom.
public partial class GanttView
{
    private const int HeaderHeight = 37;
    private const int RowHeight = 52;
    private const int BarOffset = 11;
    private const int BarHeight = 28;

    private sealed class Row
    {
        public GanttTask Task;
        public int Index;
        public int Depth;
        public bool HasChildren;
        public bool Expanded;
        public bool Critical;
    }

    private enum DragMode
    {
        Move,
        ResizeStart,
        ResizeEnd,
        Progress,
        Link,
    }

    private sealed class DragState
    {
        public Row Row;
        public DragMode Mode;
        public Point Origin;
        public Point Point;
        public bool Moved;
        public DateTime? Start;
        public DateTime? End;
        public double? Progress;
    }

    private readonly List<Row> _rows = new();
    private readonly Dictionary<string, Row> _rowById = new(StringComparer.Ordinal);
    private int _builtRevision = -1;
    private PlanningScrollBar _hScroll;
    private PlanningScrollBar _vScroll;
    private PlanningScrollBar _scrollTracking;
    private string _activeId;
    private DragState _drag;
    private Font _smallFont;
    private DateTime _first;
    private int _days;

    private void InitializeNT()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        _hScroll = new PlanningScrollBar(vertical: false, this) { SmallChange = 40 };
        _vScroll = new PlanningScrollBar(vertical: true, this) { SmallChange = RowHeight };
        _hScroll.ValueChanged += Invalidate;
        _vScroll.ValueChanged += Invalidate;
    }

    private void DisposeNT()
    {
        _smallFont?.Dispose();
        _smallFont = null;
    }

    /// <summary>The Wisej client refresh (<c>Update()</c>): repaints with the current data.</summary>
    private void InvalidateView()
    {
        if (IsHandleCreated)
        {
            Arrange();
        }

        Invalidate();
    }

    #region Colors

    private static Color BackgroundColor => ModernTheme.Get("GanttView.Background", "#FFFFFF", "#1E2433");
    private static Color TextColor => ModernTheme.Get("GanttView.Text", "#14213A", "#E6E9F2");
    private static Color BorderColor => ModernTheme.Get("GanttView.Border", "#DFE4EF", "#363D50");
    private static Color GridColor => ModernTheme.Get("GanttView.Grid", "#EDF0F7", "#2C3345");
    private static Color MutedColor => ModernTheme.Get("GanttView.Muted", "#8491A8", "#8B95AB");
    private static Color WeekendColor => ModernTheme.Get("GanttView.Weekend", "#F8F9FD", "#232A3A");
    private static Color MarkerColor => ModernTheme.Get("GanttView.Marker", "#F32D43", "#F2606B");

    private static Color BarColor(MeterTone tone) => tone switch
    {
        MeterTone.Primary => ModernTheme.Get("GanttView.Bar.Primary", "#4F46E5", "#8B85FF"),
        MeterTone.Success => ModernTheme.Get("GanttView.Bar.Success", "#00AE60", "#2BC47E"),
        MeterTone.Warning => ModernTheme.Get("GanttView.Bar.Warning", "#F78D22", "#F7A04B"),
        MeterTone.Danger => ModernTheme.Get("GanttView.Bar.Danger", "#ED2635", "#F2606B"),
        _ => ModernTheme.Get("GanttView.Bar.Neutral", "#8B95A8", "#8B95AB"),
    };

    #endregion

    #region Layout

    private Font SmallFont => _smallFont ??= PlanningGraphics.Small(Font, 7.5f);

    private int DayWidth => TimeScale switch { GanttTimeScale.Days => 42, GanttTimeScale.Weeks => 20, _ => 7 };

    private int ListWidth => TaskListWidth;

    /// <summary>The scrolling chart viewport (below the header, right of the task list).</summary>
    private Rectangle ChartViewport
    {
        get
        {
            Rectangle client = ClientRectangle;
            int right = client.Right - (_vScroll.IsNeeded ? PlanningScrollBar.Thickness : 0);
            int bottom = client.Bottom - (_hScroll.IsNeeded ? PlanningScrollBar.Thickness : 0);
            return Rectangle.FromLTRB(ListWidth, HeaderHeight + 1, Math.Max(ListWidth, right), Math.Max(HeaderHeight + 1, bottom));
        }
    }

    protected override void OnFontChanged(EventArgs e)
    {
        DisposeNT();
        base.OnFontChanged(e);
        InvalidateView();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Arrange();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Arrange();
    }

    /// <summary>The visible rows in tree order (the BuildData snapshot of the web control).</summary>
    private void BuildRows()
    {
        _builtRevision = revision;
        _rows.Clear();
        _rowById.Clear();
        HashSet<string> critical = CriticalPath ? new HashSet<string>(GetCriticalTaskIds(), StringComparer.Ordinal) : new HashSet<string>();
        HashSet<string> ids = new(Tasks.Select(t => t.Id), StringComparer.Ordinal);
        Dictionary<string, List<GanttTask>> children = new(StringComparer.Ordinal);
        foreach (GanttTask task in Tasks)
        {
            if (!string.IsNullOrEmpty(task.ParentId) && ids.Contains(task.ParentId))
            {
                if (!children.TryGetValue(task.ParentId, out List<GanttTask> list))
                {
                    children[task.ParentId] = list = new List<GanttTask>();
                }

                list.Add(task);
            }
        }

        HashSet<string> seen = new(StringComparer.Ordinal);
        void Add(GanttTask task, int depth)
        {
            if (!seen.Add(task.Id))
            {
                return;
            }

            bool hasChildren = children.TryGetValue(task.Id, out List<GanttTask> list);
            Row row = new() { Task = task, Index = _rows.Count, Depth = depth, HasChildren = hasChildren, Expanded = !collapsed.Contains(task.Id), Critical = critical.Contains(task.Id) };
            _rows.Add(row);
            _rowById[task.Id] = row;
            if (hasChildren && row.Expanded)
            {
                foreach (GanttTask child in list)
                {
                    Add(child, depth + 1);
                }
            }
        }

        foreach (GanttTask task in Tasks)
        {
            if (string.IsNullOrEmpty(task.ParentId) || !ids.Contains(task.ParentId))
            {
                Add(task, 0);
            }
        }

        // The date range: two days before the first start (back to Monday) to five days after the last end.
        DateTime today = DateTime.Today;
        DateTime first = _rows.Count > 0 ? _rows.Min(r => r.Task.Start.Date).AddDays(-2) : today.AddDays(-2);
        first = first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
        DateTime last = _rows.Count > 0 ? _rows.Max(r => (r.Task.Milestone ? r.Task.Start : r.Task.End).Date).AddDays(5) : today.AddDays(28);
        _first = first;
        _days = Math.Max(1, (last - first).Days);
    }

    private void EnsureRows()
    {
        if (_builtRevision != revision)
        {
            BuildRows();
            ArrangeScrollBars();
        }
    }

    private void Arrange()
    {
        EnsureRows();
        ArrangeScrollBars();
    }

    private void ArrangeScrollBars()
    {
        Rectangle client = ClientRectangle;
        int thickness = PlanningScrollBar.Thickness;
        int contentWidth = _days * DayWidth + 2;
        int contentHeight = _rows.Count * RowHeight;
        bool v = false, h = false;
        for (int pass = 0; pass < 2; pass++)
        {
            v = contentHeight > client.Height - HeaderHeight - 1 - (h ? thickness : 0);
            h = contentWidth > client.Width - ListWidth - (v ? thickness : 0);
        }

        int viewWidth = Math.Max(0, client.Width - ListWidth - (v ? thickness : 0));
        int viewHeight = Math.Max(0, client.Height - HeaderHeight - 1 - (h ? thickness : 0));
        _hScroll.SetRange(h ? contentWidth : 0, viewWidth);
        _vScroll.SetRange(v ? contentHeight : 0, viewHeight);
        _hScroll.Bounds = h ? new Rectangle(ListWidth, client.Bottom - thickness, viewWidth, thickness) : Rectangle.Empty;
        _vScroll.Bounds = v ? new Rectangle(client.Right - thickness, HeaderHeight + 1, thickness, viewHeight) : Rectangle.Empty;
    }

    private int DayIndex(DateTime date) => (date.Date - _first).Days;

    /// <summary>The x coordinate (client) of the start of a date.</summary>
    private float DateX(DateTime date) => ListWidth + DayIndex(date) * DayWidth - _hScroll.Value;

    private int RowTop(int index) => HeaderHeight + 1 + index * RowHeight - _vScroll.Value;

    /// <summary>The task with the drag proposal applied (dates and progress shown while dragging).</summary>
    private (DateTime Start, DateTime End, double Progress) Display(Row row)
    {
        GanttTask task = row.Task;
        if (_drag is { Moved: true } drag && drag.Row.Task == task && drag.Mode != DragMode.Link)
        {
            return (drag.Start ?? task.Start, drag.End ?? task.End, drag.Progress ?? task.Progress);
        }

        return (task.Start, task.End, task.Progress);
    }

    /// <summary>The bar rectangle of a row (client coordinates); width 0 for milestones.</summary>
    private RectangleF BarBounds(Row row)
    {
        (DateTime start, DateTime end, _) = Display(row);
        float x = DateX(start);
        float width = row.Task.Milestone ? 0 : Math.Max(6, (end.Date - start.Date).Days * DayWidth);
        return new RectangleF(x, RowTop(row.Index) + BarOffset, width, BarHeight);
    }

    private int RowAt(int y)
    {
        if (y <= HeaderHeight)
        {
            return -1;
        }

        int index = (y - HeaderHeight - 1 + _vScroll.Value) / RowHeight;
        return index >= 0 && index < _rows.Count ? index : -1;
    }

    private void ScrollToDate(DateTime date)
    {
        EnsureRows();
        _hScroll.Value = Math.Max(0, DayIndex(date) * DayWidth);
    }

    /// <summary>The bounds of a task bar in client coordinates (tests).</summary>
    internal Rectangle GetTaskBounds(GanttTask task)
    {
        EnsureRows();
        return _rowById.TryGetValue(task.Id, out Row row) ? Rectangle.Round(BarBounds(row)) : Rectangle.Empty;
    }

    #endregion

    #region Painting

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        EnsureRows();
        Graphics g = e.Graphics;
        PlanningGraphics.Smooth(g);
        Rectangle client = ClientRectangle;
        RectangleF frame = new(0.5f, 0.5f, client.Width - 1, client.Height - 1);
        using (GraphicsPath framePath = PlanningGraphics.RoundRect(frame, 9))
        {
            using SolidBrush back = new(BackgroundColor);
            g.FillPath(back, framePath);
        }

        Rectangle viewport = ChartViewport;
        int dayWidth = DayWidth;
        int firstDay = Math.Max(0, _hScroll.Value / dayWidth);
        int lastDay = Math.Min(_days + viewport.Width / dayWidth + 1, (_hScroll.Value + viewport.Width) / dayWidth + 1);
        int firstRow = Math.Max(0, _vScroll.Value / RowHeight);
        int lastRow = Math.Min(_rows.Count - 1, (_vScroll.Value + viewport.Height) / RowHeight);
        Color grid = GridColor;
        Color muted = MutedColor;

        // Timeline: weekends, major lines and labels (header), clipped to the chart columns.
        GraphicsState state = g.Save();
        g.SetClip(Rectangle.FromLTRB(viewport.Left, 0, viewport.Right, viewport.Bottom), System.Drawing.Drawing2D.CombineMode.Intersect);
        using (SolidBrush weekend = new(WeekendColor))
        using (Pen gridPen = new(grid))
        {
            for (int d = firstDay; d <= lastDay; d++)
            {
                DateTime date = _first.AddDays(d);
                float x = ListWidth + d * dayWidth - _hScroll.Value;
                if (!WorkCalendar.IsWorkingDay(date))
                {
                    g.FillRectangle(weekend, x, HeaderHeight, dayWidth, viewport.Bottom - HeaderHeight);
                }

                bool major = TimeScale == GanttTimeScale.Days || (TimeScale == GanttTimeScale.Weeks && date.DayOfWeek == DayOfWeek.Monday) || (TimeScale == GanttTimeScale.Months && date.Day == 1);
                if (major)
                {
                    g.DrawLine(gridPen, x, 0, x, viewport.Bottom);
                    string label = date.ToString(CultureInfo.CurrentCulture.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM"), CultureInfo.CurrentCulture);
                    if (TimeScale == GanttTimeScale.Days)
                    {
                        label = date.Day == 1 ? label : date.Day.ToString(CultureInfo.CurrentCulture);
                    }
                    else if (TimeScale == GanttTimeScale.Weeks)
                    {
                        string week = string.Format(CultureInfo.CurrentCulture, ControlText.Get("GanttViewDefaultWeekNumberText", WeekNumberText), ISOWeek.GetWeekOfYear(date));
                        label = week.Length > 0 ? week + " " + label : label;
                    }
                    else
                    {
                        label = date.ToString("MMM yyyy", CultureInfo.CurrentCulture);
                    }

                    int width = TimeScale == GanttTimeScale.Days ? dayWidth : TimeScale == GanttTimeScale.Weeks ? 7 * dayWidth : 30 * dayWidth;
                    PlanningGraphics.Text(g, label, SmallFont, new Rectangle((int)x + 6, 12, width - 8, 16), muted);
                }
            }
        }

        g.Restore(state);

        // Header caption and separators.
        PlanningGraphics.Text(g, ControlText.Get("GanttViewDefaultTaskHeaderText", TaskHeaderText), SmallFont, new Rectangle(14, 12, ListWidth - 20, 16), muted);
        PlanningGraphics.Line(g, grid, 1, 0, HeaderHeight + 0.5f, client.Width, HeaderHeight + 0.5f);

        // Rows: selection, separators, task list.
        state = g.Save();
        g.SetClip(Rectangle.FromLTRB(0, HeaderHeight + 1, viewport.Right, viewport.Bottom), System.Drawing.Drawing2D.CombineMode.Intersect);
        string milestoneText = ControlText.Get("GanttViewDefaultMilestoneText", MilestoneText);
        for (int i = firstRow; i <= lastRow; i++)
        {
            Row row = _rows[i];
            int top = RowTop(i);
            Color tone = BarColor(row.Task.Tone);
            if (row.Task.Id == _activeId)
            {
                using SolidBrush selected = new(PlanningGraphics.WithAlpha(tone, Focused ? 0.08f : 0.05f));
                g.FillRectangle(selected, 1, top, ListWidth - 2, RowHeight - 1);
                if (Focused)
                {
                    PlanningGraphics.Line(g, tone, 2, 2, top + 1, 2, top + RowHeight - 2);
                }
            }

            PlanningGraphics.Line(g, grid, 1, 0, top + RowHeight - 0.5f, viewport.Right, top + RowHeight - 0.5f);
            int labelX = 15 + row.Depth * 16;
            if (row.HasChildren)
            {
                PaintExpander(g, new RectangleF(labelX, top + 15, 10, 10), row.Expanded, muted);
            }

            (DateTime start, DateTime end, _) = Display(row);
            int textX = labelX + 17;
            int textWidth = Math.Max(10, ListWidth - textX - 8);
            PlanningGraphics.Text(g, row.Task.Text, Font, new Rectangle(textX, top + 9, textWidth, Font.Height), TextColor);
            string dates = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + (row.Task.Milestone
                ? (milestoneText.Length > 0 ? " · " + milestoneText : "")
                : " → " + end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            PlanningGraphics.Text(g, dates, SmallFont, new Rectangle(textX, top + 11 + Font.Height, textWidth, SmallFont.Height), muted);
        }

        g.Restore(state);
        PlanningGraphics.Line(g, grid, 1, ListWidth - 0.5f, 0, ListWidth - 0.5f, viewport.Bottom);

        // Chart: dependencies, bars, today marker.
        state = g.Save();
        g.SetClip(viewport, System.Drawing.Drawing2D.CombineMode.Intersect);
        PaintDependencies(g, firstRow, lastRow);
        for (int i = firstRow; i <= lastRow; i++)
        {
            PaintBar(g, _rows[i]);
        }

        DateTime today = DateTime.Today;
        if (ShowToday && today >= _first && DayIndex(today) <= _days)
        {
            float x = DateX(today);
            Color marker = MarkerColor;
            PlanningGraphics.Line(g, marker, 1, x, HeaderHeight, x, viewport.Bottom);
            PlanningGraphics.Text(g, ControlText.Get("GanttViewDefaultTodayText", TodayText), SmallFont, new Rectangle((int)x + 5, HeaderHeight + 3, 80, SmallFont.Height), marker);
        }

        if (_drag is { Mode: DragMode.Link, Moved: true } link)
        {
            RectangleF from = BarBounds(link.Row);
            using Pen pen = new(MarkerColor, 2) { DashPattern = [2.5f, 1.5f] };
            g.DrawLine(pen, from.Right, from.Y + 14, link.Point.X, link.Point.Y);
        }

        g.Restore(state);

        if (_rows.Count == 0)
        {
            PlanningGraphics.Text(g, ControlText.Get("GanttViewDefaultNoTasksText", NoTasksText), Font, new Rectangle(ListWidth + 30, 64, Math.Max(0, viewport.Width - 40), 20), muted);
        }

        _hScroll.Paint(g);
        _vScroll.Paint(g);
        using (GraphicsPath framePath = PlanningGraphics.RoundRect(frame, 9))
        using (Pen border = new(BorderColor))
        {
            g.DrawPath(border, framePath);
        }

        if (!Enabled)
        {
            using SolidBrush veil = new(PlanningGraphics.WithAlpha(BackgroundColor, 0.45f));
            g.FillRectangle(veil, client);
        }
    }

    private static void PaintExpander(Graphics g, RectangleF r, bool expanded, Color color)
    {
        PointF[] points = expanded
            ? [new(r.X, r.Y + 2), new(r.Right, r.Y + 2), new(r.X + r.Width / 2, r.Bottom - 1)]
            : [new(r.X + 2, r.Y), new(r.Right - 1, r.Y + r.Height / 2), new(r.X + 2, r.Bottom)];
        using SolidBrush brush = new(color);
        g.FillPolygon(brush, points);
    }

    private void PaintDependencies(Graphics g, int firstRow, int lastRow)
    {
        using Pen pen = new(MutedColor, 1.4f);
        foreach (Row row in _rows)
        {
            foreach (string id in row.Task.DependsOn)
            {
                if (!_rowById.TryGetValue(id, out Row predecessor))
                {
                    continue;
                }

                // Skip arrows entirely above or below the visible rows.
                int lo = Math.Min(row.Index, predecessor.Index), hi = Math.Max(row.Index, predecessor.Index);
                if (hi < firstRow || lo > lastRow)
                {
                    continue;
                }

                RectangleF start = BarBounds(predecessor), end = BarBounds(row);
                float x1 = start.Right + 3, y1 = start.Y + 14, x2 = end.X - (row.Task.Milestone ? 14 : 5), y2 = end.Y + 14;
                float middle = Math.Max(x1 + 12, x2 - 16);
                g.DrawLines(pen, new PointF[] { new(x1, y1), new(middle, y1), new(middle, y2), new(x2, y2) });
                g.DrawLines(pen, new PointF[] { new(x2 - 5, y2 - 4), new(x2, y2), new(x2 - 5, y2 + 4) });
            }
        }
    }

    private void PaintBar(Graphics g, Row row)
    {
        GanttTask task = row.Task;
        RectangleF r = BarBounds(row);
        (_, _, double progress) = Display(row);
        Color tone = BarColor(task.Tone);
        bool selected = task.Id == _activeId;
        bool dragging = _drag is { Moved: true } && _drag.Row == row && _drag.Mode != DragMode.Link;
        if (dragging)
        {
            PlanningGraphics.Shadow(g, task.Milestone ? new RectangleF(r.X - 9, r.Y + 5, 18, 18) : r, 7, Color.Black, 4);
        }

        if (task.Milestone)
        {
            float cx = r.X, cy = r.Y + 14;
            PointF[] diamond = [new(cx, cy - 12), new(cx + 12, cy), new(cx, cy + 12), new(cx - 12, cy)];
            using SolidBrush brush = new(tone);
            g.FillPolygon(brush, diamond);
        }
        else
        {
            PlanningGraphics.FillRound(g, PlanningGraphics.WithAlpha(tone, 0.2f), r, 7);
            double fill = ShowProgress ? progress / 100 : 1;
            if (fill > 0)
            {
                GraphicsState state = g.Save();
                g.IntersectClip(new RectangleF(r.X, r.Y, (float)(r.Width * fill), r.Height));
                PlanningGraphics.FillRound(g, tone, r, 7);
                g.Restore(state);
            }

            if (ShowProgress && r.Width > 42)
            {
                // The label is white over the completed part and in the tone color over the remaining part.
                string label = Math.Round(progress).ToString(CultureInfo.CurrentCulture) + "%";
                Rectangle bounds = new((int)r.X + 8, (int)r.Y, (int)r.Width - 10, (int)r.Height);
                RectangleF done = new(r.X, r.Y, (float)(r.Width * fill), r.Height);
                GraphicsState state = g.Save();
                g.IntersectClip(done);
                PlanningGraphics.Text(g, label, SmallFont, bounds, Color.White);
                g.Restore(state);
                state = g.Save();
                g.ExcludeClip(Rectangle.Ceiling(done));
                PlanningGraphics.Text(g, label, SmallFont, bounds, tone);
                g.Restore(state);
            }

            if (selected && AllowResize && Enabled)
            {
                PlanningGraphics.Line(g, PlanningGraphics.Blend(Color.White, tone, 0.7f), 2, r.X + 4, r.Y + 8, r.X + 4, r.Y + 20);
                PlanningGraphics.Line(g, tone, 2, r.Right - 4, r.Y + 8, r.Right - 4, r.Y + 20);
                if (ShowProgress)
                {
                    PointF handle = new((float)(r.X + r.Width * progress / 100), r.Bottom);
                    PlanningGraphics.FillCircle(g, Color.White, handle, 4);
                    using Pen pen = new(tone);
                    g.DrawEllipse(pen, handle.X - 4, handle.Y - 4, 8, 8);
                }
            }
        }

        if (row.Critical)
        {
            PlanningGraphics.Line(g, MarkerColor, 2, r.X, r.Y + 33, r.X + Math.Max(8, r.Width), r.Y + 33);
        }

        if (selected && AllowLink && Enabled)
        {
            PointF link = new(r.Right + 9, r.Y + 14);
            PlanningGraphics.FillCircle(g, Color.White, link, 4);
            using Pen pen = new(tone);
            g.DrawEllipse(pen, link.X - 4, link.Y - 4, 8, 8);
        }
    }

    #endregion

    #region Mouse

    private PlanningScrollBar ScrollBarAt(Point p) => _hScroll.Contains(p) ? _hScroll : _vScroll.Contains(p) ? _vScroll : null;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        EnsureRows();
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

        if (!Enabled || e.Button != MouseButtons.Left || _drag is not null)
        {
            return;
        }

        int index = RowAt(e.Y);
        if (index < 0)
        {
            return;
        }

        Row row = _rows[index];
        _activeId = row.Task.Id;
        Invalidate();
        if (e.Clicks >= 2)
        {
            OnTaskDoubleClick(new GanttTaskEventArgs(row.Task));
            return;
        }

        if (e.X < ListWidth)
        {
            if (row.HasChildren && e.X < 36 + row.Depth * 16)
            {
                SetExpanded(row.Task, !row.Expanded);
            }
            else
            {
                OnTaskClick(new GanttTaskEventArgs(row.Task));
            }

            return;
        }

        RectangleF r = BarBounds(row);
        GanttTask task = row.Task;
        DragMode? mode = null;
        if (AllowLink && Math.Abs(e.X - (r.Right + 9)) < 7 && Math.Abs(e.Y - (r.Y + 14)) < 9)
        {
            mode = DragMode.Link;
        }
        else if (AllowResize && !task.Milestone && ShowProgress && Math.Abs(e.X - (r.X + r.Width * task.Progress / 100)) < 7 && Math.Abs(e.Y - r.Bottom) < 7)
        {
            mode = DragMode.Progress;
        }
        else if (e.Y >= r.Y && e.Y <= r.Bottom && e.X >= r.X - (task.Milestone ? 12 : 0) && e.X <= r.X + Math.Max(r.Width, 12))
        {
            if (!task.Milestone && AllowResize && Math.Abs(e.X - r.X) < 7)
            {
                mode = DragMode.ResizeStart;
            }
            else if (!task.Milestone && AllowResize && Math.Abs(e.X - r.Right) < 7)
            {
                mode = DragMode.ResizeEnd;
            }
            else if (AllowDrag)
            {
                mode = DragMode.Move;
            }
        }

        if (mode is DragMode m)
        {
            _drag = new DragState { Row = row, Mode = m, Origin = e.Location, Point = e.Location };
            Capture = true;
        }
        else
        {
            OnTaskClick(new GanttTaskEventArgs(task));
        }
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
        if (drag is null)
        {
            UpdateCursor(e.Location);
            return;
        }

        drag.Point = e.Location;
        if (Math.Abs(e.X - drag.Origin.X) + Math.Abs(e.Y - drag.Origin.Y) > 3)
        {
            drag.Moved = true;
        }

        GanttTask task = drag.Row.Task;
        int delta = (int)Math.Round((e.X - drag.Origin.X) / (double)DayWidth);
        switch (drag.Mode)
        {
            case DragMode.Move:
                (drag.Start, drag.End) = MoveDates(task, delta);
                break;
            case DragMode.ResizeStart:
                drag.Start = Min(task.End.AddDays(-1), task.Start.AddDays(delta));
                break;
            case DragMode.ResizeEnd:
                drag.End = Max(task.Start.AddDays(1), task.End.AddDays(delta));
                break;
            case DragMode.Progress:
                RectangleF r = BarBounds(drag.Row);
                drag.Progress = Math.Clamp(Math.Round((e.X - r.X) / r.Width * 100), 0, 100);
                break;
        }

        Invalidate();

        static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
        static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
    }

    private void UpdateCursor(Point p)
    {
        Cursor cursor = Cursors.Default;
        int index = Enabled ? RowAt(p.Y) : -1;
        if (index >= 0 && p.X >= ListWidth && _activeId == _rows[index].Task.Id)
        {
            RectangleF r = BarBounds(_rows[index]);
            if (!_rows[index].Task.Milestone && AllowResize && p.Y >= r.Y && p.Y <= r.Bottom && (Math.Abs(p.X - r.X) < 7 || Math.Abs(p.X - r.Right) < 7))
            {
                cursor = Cursors.SizeWE;
            }
            else if (AllowDrag && r.Contains(p))
            {
                cursor = Cursors.SizeAll;
            }
        }

        if (Cursor != cursor)
        {
            Cursor = cursor;
        }
    }

    /// <summary>Moves a task by whole days keeping its working-day duration (the _moveDates proposal).</summary>
    private (DateTime Start, DateTime End) MoveDates(GanttTask task, int delta)
    {
        DateTime start = WorkCalendar.NextWorkingDay(task.Start.AddDays(delta));
        if (task.Milestone)
        {
            return (start, start);
        }

        return (start, WorkCalendar.AddWorkingDays(start, Math.Max(1, WorkCalendar.WorkingDays(task.Start, task.End))));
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

        DragState drag = _drag;
        if (drag is null || e.Button != MouseButtons.Left)
        {
            return;
        }

        _drag = null;
        Capture = false;
        GanttTask task = drag.Row.Task;
        Invalidate();
        if (!drag.Moved)
        {
            OnTaskClick(new GanttTaskEventArgs(task));
            return;
        }

        if (!Enabled || task.Owner != Tasks)
        {
            return;
        }

        if (drag.Mode == DragMode.Link)
        {
            int index = RowAt(e.Y);
            if (AllowLink && index >= 0 && _rows[index].Task != task)
            {
                try
                {
                    AddDependency(task, _rows[index].Task);
                }
                catch (ArgumentException)
                {
                }
            }
        }
        else if (drag.Mode == DragMode.Progress)
        {
            if (AllowResize && ShowProgress && drag.Progress is double progress)
            {
                SetTaskProgress(task, progress);
            }
        }
        else
        {
            bool resize = drag.Mode != DragMode.Move;
            if (resize ? AllowResize : AllowDrag)
            {
                RescheduleTask(task, drag.Start ?? task.Start, drag.End ?? task.End, resize);
            }
        }

        InvalidateData();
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

            CompleteEdit();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hScroll.OnMouseLeave();
        _vScroll.OnMouseLeave();
    }

    internal override bool NTZoomsWithWheel => true;

    /// <summary>Scroll chaining: an axis the chart cannot scroll further passes the movement to the page around it.</summary>
    internal override bool? NTCanScrollFurther(bool vertical, bool forward)
    {
        EnsureRows();
        return (vertical ? _vScroll : _hScroll).CanScrollFurther(forward);
    }

    /// <summary>WM_MOUSEHWHEEL (a touchpad, a sideways swipe) scrolls sideways like Shift+wheel.</summary>
    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        if (deltaY != 0 || deltaX == 0)
        {
            return base.NTOnMouseWheel(location, deltaX, deltaY);
        }

        EnsureRows();
        return _hScroll.OnWheel(-deltaX);
    }

    internal override NTScrollArea NTScrollArea
    {
        get
        {
            EnsureRows();
            Rectangle chart = ChartViewport;
            return new(Rectangle.FromLTRB(1, 1, chart.Right, chart.Bottom), new Point(_hScroll.Value, _vScroll.Value), new Point(_hScroll.MaxValue, _vScroll.MaxValue), 0)
            {
                Wheel = _vScroll.WheelStep,
                WheelX = _hScroll.WheelStep,
                Bars = [_hScroll.Bar, _vScroll.Bar],
                Parts =
                [
                    (chart, true, true),
                    (Rectangle.FromLTRB(1, chart.Top, chart.Left, chart.Bottom), false, true),
                    (Rectangle.FromLTRB(chart.Left, 1, chart.Right, chart.Top), true, false),
                ],
            };
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        EnsureRows();
        if ((ModifierKeys & Keys.Control) != 0)
        {
            Zoom(e.Delta > 0 ? 1 : -1, e.X);
        }
        else if ((ModifierKeys & Keys.Shift) != 0)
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

    /// <summary>Zooms the time scale in (Months → Weeks → Days) or out, keeping the date under <paramref name="x"/>.</summary>
    private void Zoom(int direction, int x)
    {
        GanttTimeScale scale = (GanttTimeScale)Math.Clamp((int)TimeScale - direction, (int)GanttTimeScale.Days, (int)GanttTimeScale.Months);
        if (scale == TimeScale)
        {
            return;
        }

        double day = (x - ListWidth + _hScroll.Value) / (double)DayWidth;
        TimeScale = scale;
        ArrangeScrollBars();
        _hScroll.Value = (int)Math.Round(day * DayWidth - (x - ListWidth));
    }

    private void CompleteEdit()
    {
        if (_drag is not null)
        {
            _drag = null;
            Invalidate();
        }
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled)
        {
            Capture = false;
            CompleteEdit();
        }

        Invalidate();
    }

    #endregion

    #region Keyboard

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        EnsureRows();
        _activeId ??= _rows.FirstOrDefault()?.Task.Id;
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
            case Keys.PageUp:
            case Keys.PageDown:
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

        EnsureRows();
        int active = _activeId is not null && _rowById.TryGetValue(_activeId, out Row current) ? current.Index : -1;
        Row row = active >= 0 ? _rows[active] : null;
        int page = Math.Max(1, ChartViewport.Height / RowHeight - 1);
        switch (e.KeyCode)
        {
            case Keys.Escape:
                Capture = false;
                CompleteEdit();
                break;
            case Keys.Up:
            case Keys.Down:
            case Keys.PageUp:
            case Keys.PageDown:
            case Keys.Home:
            case Keys.End:
                if (_rows.Count == 0)
                {
                    break;
                }

                int next = e.KeyCode switch
                {
                    Keys.Up => active - 1,
                    Keys.Down => active + 1,
                    Keys.PageUp => active - page,
                    Keys.PageDown => active + page,
                    Keys.Home => 0,
                    _ => _rows.Count - 1,
                };
                Activate(Math.Clamp(next, 0, _rows.Count - 1));
                break;
            case Keys.Enter:
            case Keys.Space:
                if (row is null)
                {
                    return;
                }

                OnTaskClick(new GanttTaskEventArgs(row.Task));
                break;
            case Keys.Left:
            case Keys.Right:
                if (row is null || !row.HasChildren)
                {
                    return;
                }

                SetExpanded(row.Task, e.KeyCode == Keys.Right);
                break;
            case Keys.Add:
            case Keys.Oemplus:
                if (!e.Control)
                {
                    return;
                }

                Zoom(1, ChartViewport.X + ChartViewport.Width / 2);
                break;
            case Keys.Subtract:
            case Keys.OemMinus:
                if (!e.Control)
                {
                    return;
                }

                Zoom(-1, ChartViewport.X + ChartViewport.Width / 2);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void Activate(int index)
    {
        Row row = _rows[index];
        _activeId = row.Task.Id;
        int top = index * RowHeight;
        Rectangle viewport = ChartViewport;
        if (top < _vScroll.Value)
        {
            _vScroll.Value = top;
        }
        else if (top + RowHeight > _vScroll.Value + viewport.Height)
        {
            _vScroll.Value = top + RowHeight - viewport.Height;
        }

        Invalidate();
    }

    #endregion
}
