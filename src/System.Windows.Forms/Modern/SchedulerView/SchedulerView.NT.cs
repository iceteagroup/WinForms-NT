// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Drawing.Drawing2D;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

// WinForms-NT rendering and interaction of SchedulerView (the wisej.web.SchedulerView.js widget and its mixin): a
// toolbar (previous/today/next, the date, the view buttons), the day/week/work week time grid with an all-day
// row, the month grid, the agenda and the resource timeline, all painted with SDM. Appointments are dragged to
// move them, dragged by their trailing edge to resize them, empty slots are dragged to create appointments.
public partial class SchedulerView
{
    private const int ToolbarHeight = 50;
    private const int SlotHeight = 24;
    private const int GutterWidth = 54;
    private const int DayTitleHeight = 34;
    private const int ChipHeight = 22;
    private const int TimelineLabelWidth = 120;
    private const int TimelineLaneHeight = 46;

    private enum RegionKind
    {
        AllDay,
        Timed,
        MonthDay,
        AgendaDay,
        TimelineLane,
    }

    /// <summary>A day (or resource lane) area of the content that slots are located in.</summary>
    private sealed class DayRegion
    {
        public RegionKind Kind;
        public DateTime Day;
        public string Resource = "";
        public Rectangle Bounds;  // content coordinates
    }

    /// <summary>A painted appointment occurrence.</summary>
    private sealed class Box
    {
        public SchedulerAppointmentEventArgs Occurrence;
        public Rectangle Bounds;  // content coordinates
        public bool Compact;      // single line (all-day row, month cells)
        public bool Horizontal;   // timeline: resized by the right edge
    }

    private sealed class ToolButton
    {
        public string Action;
        public string Text;
        public Rectangle Bounds;  // client coordinates
        public bool Pressed;
    }

    private struct Slot
    {
        public DateTime Start;
        public DateTime End;
        public string Resource;
        public bool AllDay;
    }

    private sealed class DragState
    {
        public Point Origin;
        public Slot Slot;
        public Slot Target;
        public SchedulerAppointmentEventArgs Item;
        public bool Resize;
        public bool Moved;
        public Point Location;
    }

    private readonly List<DayRegion> _regions = new();
    private readonly List<Box> _boxes = new();
    private readonly List<ToolButton> _buttons = new();
    private readonly List<(Rectangle Bounds, string Text, bool Today)> _labels = new();
    private readonly List<(int Y, string Text)> _hourLabels = new();
    private readonly List<(int Y, int X1, int X2)> _hLines = new();
    private readonly List<(int X, int Y1, int Y2)> _vLines = new();
    private readonly List<(Rectangle Bounds, bool Vertical)> _nowMarkers = new();
    private readonly List<(Rectangle Bounds, string Text)> _emptyTexts = new();
    private readonly List<Rectangle> _todayCells = new();
    private int _layoutRevision = -1;
    private Size _layoutSize;
    private int _contentWidth;
    private int _contentHeight;
    private PlanningScrollBar _vScroll;
    private PlanningScrollBar _hScroll;
    private PlanningScrollBar _scrollTracking;
    private DragState _drag;
    private ToolButton _pressedButton;
    private ToolButton _hoverButton;
    private Box _hoverBox;
    private (string Id, DateTime Start)? _focusAppointment;
    private Slot? _focusSlot;
    private Font _smallFont;
    private Font _boldFont;
    private Timer _clock;

    private void InitializeNT()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        _vScroll = new PlanningScrollBar(vertical: true, this) { SmallChange = SlotHeight * 2 };
        _hScroll = new PlanningScrollBar(vertical: false, this) { SmallChange = 40 };
        _vScroll.ValueChanged += Invalidate;
        _hScroll.ValueChanged += Invalidate;
        _clock = new Timer { Interval = 60000 };
        _clock.Tick += (s, e) =>
        {
            if (ShowCurrentTime && _drag is null)
            {
                _layoutRevision = -1;
                Invalidate();
            }
        };
    }

    private void DisposeNT()
    {
        _clock?.Dispose();
        _smallFont?.Dispose();
        _boldFont?.Dispose();
        _smallFont = _boldFont = null;
    }

    /// <summary>The Wisej client refresh (<c>Update()</c>): lays out and repaints.</summary>
    private void InvalidateView()
    {
        _layoutRevision = -1;
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _clock.Start();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        _clock.Stop();
        base.OnHandleDestroyed(e);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        _smallFont?.Dispose();
        _boldFont?.Dispose();
        _smallFont = _boldFont = null;
        base.OnFontChanged(e);
        InvalidateView();
    }

    #region Colors

    private static Color BackgroundColor => ModernTheme.Get("SchedulerView.Background", "#FFFFFF", "#1E2433");
    private static Color BorderColor => ModernTheme.Get("SchedulerView.Border", "#E8ECF5", "#363D50");
    private static Color TextColor => ModernTheme.Get("SchedulerView.Text", "#14213A", "#E6E9F2");
    private static Color MutedColor => ModernTheme.Get("SchedulerView.Muted", "#8491A8", "#8B95AB");
    private static Color PrimaryColor => ModernTheme.Get("SchedulerView.Primary", "#4F46E5", "#8B85FF");
    private static Color SoftColor => ModernTheme.Get("SchedulerView.Soft", "#F5F6FF", "#272E46");
    private static Color DangerColor => ToneColor(MeterTone.Danger);

    private static Color ToneColor(MeterTone tone) => tone switch
    {
        MeterTone.Primary => PrimaryColor,
        MeterTone.Success => ModernTheme.Get("SchedulerView.Success", "#00AD62", "#2BC47E"),
        MeterTone.Warning => ModernTheme.Get("SchedulerView.Warning", "#F68B22", "#F7A04B"),
        MeterTone.Danger => ModernTheme.Get("SchedulerView.Danger", "#EF3340", "#F2606B"),
        _ => ModernTheme.Get("SchedulerView.Neutral", "#8491A8", "#8B95AB"),
    };

    #endregion

    #region Layout

    private Font SmallFont => _smallFont ??= PlanningGraphics.Small(Font, 7.5f);

    private Font BoldFont => _boldFont ??= new Font(Font, FontStyle.Bold);

    /// <summary>The content viewport (below the toolbar, inside the frame and the scroll bars).</summary>
    private Rectangle Viewport
    {
        get
        {
            Rectangle client = ClientRectangle;
            return Rectangle.FromLTRB(1, ToolbarHeight + 1,
                Math.Max(1, client.Right - 1 - (_vScroll.IsNeeded ? PlanningScrollBar.Thickness : 0)),
                Math.Max(ToolbarHeight + 1, client.Bottom - 1 - (_hScroll.IsNeeded ? PlanningScrollBar.Thickness : 0)));
        }
    }

    private Point ToClient(Point content) => new(content.X - _hScroll.Value + 1, content.Y - _vScroll.Value + ToolbarHeight + 1);

    private Rectangle ToClient(Rectangle content) => new(ToClient(content.Location), content.Size);

    private Point ToContent(Point client) => new(client.X - 1 + _hScroll.Value, client.Y - ToolbarHeight - 1 + _vScroll.Value);

    private int SlotMinutes => SlotDuration;

    private void EnsureLayout()
    {
        if (_layoutRevision != revision || _layoutSize != ClientSize)
        {
            ArrangeContent();
        }
    }

    private void ArrangeContent()
    {
        _layoutRevision = revision;
        _layoutSize = ClientSize;
        _regions.Clear();
        _boxes.Clear();
        _labels.Clear();
        _hourLabels.Clear();
        _hLines.Clear();
        _vLines.Clear();
        _nowMarkers.Clear();
        _emptyTexts.Clear();
        _todayCells.Clear();
        LayoutToolbar();

        IReadOnlyList<SchedulerAppointmentEventArgs> items;
        try
        {
            items = GetOccurrences();
        }
        catch (InvalidOperationException)
        {
            items = Array.Empty<SchedulerAppointmentEventArgs>();
        }

        // Two passes: the width depends on the vertical scroll bar, which depends on the height.
        for (int pass = 0; pass < 2; pass++)
        {
            _regions.Clear();
            _boxes.Clear();
            _labels.Clear();
            _hourLabels.Clear();
            _hLines.Clear();
            _vLines.Clear();
            _nowMarkers.Clear();
            _emptyTexts.Clear();
            _todayCells.Clear();
            int width = Math.Max(0, ClientSize.Width - 2 - (_vScroll.IsNeeded ? PlanningScrollBar.Thickness : 0));
            switch (View)
            {
                case SchedulerViewMode.Month:
                    LayoutDays(items, month: true, width);
                    break;
                case SchedulerViewMode.Agenda:
                    LayoutDays(items, month: false, width);
                    break;
                case SchedulerViewMode.Timeline:
                    LayoutTimeline(items, width);
                    break;
                default:
                    LayoutTimed(items, View == SchedulerViewMode.Day ? 1 : View == SchedulerViewMode.WorkWeek ? 5 : 7, width);
                    break;
            }

            Rectangle client = ClientRectangle;
            int thickness = PlanningScrollBar.Thickness;
            int viewHeight = Math.Max(0, client.Height - ToolbarHeight - 2);
            int viewWidth = Math.Max(0, client.Width - 2);
            bool v = _contentHeight > viewHeight;
            bool h = _contentWidth > viewWidth - (v ? thickness : 0);
            v = _contentHeight > viewHeight - (h ? thickness : 0);
            _vScroll.SetRange(v ? _contentHeight : 0, viewHeight - (h ? thickness : 0));
            _hScroll.SetRange(h ? _contentWidth : 0, viewWidth - (v ? thickness : 0));
            _vScroll.Bounds = v ? new Rectangle(client.Right - 1 - thickness, ToolbarHeight + 1, thickness, viewHeight - (h ? thickness : 0)) : Rectangle.Empty;
            _hScroll.Bounds = h ? new Rectangle(1, client.Bottom - 1 - thickness, viewWidth - (v ? thickness : 0), thickness) : Rectangle.Empty;
        }
    }

    private void LayoutToolbar()
    {
        _buttons.Clear();
        int x = 14;
        int y = (ToolbarHeight - 26) / 2;
        void Add(string action, string text, bool right = false)
        {
            int width = Math.Max(26, PlanningGraphics.Measure(text, Font).Width + 16);
            _buttons.Add(new ToolButton { Action = action, Text = text, Bounds = new Rectangle(x, y, width, 26), Pressed = action == View.ToString() });
            x += width + 6;
        }

        Add("previous", "‹");
        Add("today", ControlText.Get("SchedulerViewDefaultTodayText", TodayText));
        Add("next", "›");

        (string Action, string Text)[] views =
        [
            (nameof(SchedulerViewMode.Day), ControlText.Get("SchedulerViewDefaultDayText", DayText)),
            (nameof(SchedulerViewMode.Week), ControlText.Get("SchedulerViewDefaultWeekText", WeekText)),
            (nameof(SchedulerViewMode.WorkWeek), ControlText.Get("SchedulerViewDefaultWorkWeekText", WorkWeekText)),
            (nameof(SchedulerViewMode.Month), ControlText.Get("SchedulerViewDefaultMonthText", MonthText)),
            (nameof(SchedulerViewMode.Agenda), ControlText.Get("SchedulerViewDefaultAgendaText", AgendaText)),
            (nameof(SchedulerViewMode.Timeline), ControlText.Get("SchedulerViewDefaultTimelineText", TimelineText)),
        ];
        int total = views.Sum(v => Math.Max(26, PlanningGraphics.Measure(v.Text, Font).Width + 16) + 6) - 6;
        int titleEnd = x + PlanningGraphics.Measure(TitleText, BoldFont).Width + 16;
        x = Math.Max(titleEnd, ClientSize.Width - 14 - total);
        foreach ((string action, string text) in views)
        {
            Add(action, text);
        }
    }

    private string TitleText
    {
        get
        {
            string pattern = CultureInfo.CurrentCulture.DateTimeFormat.LongDatePattern.Replace("dddd,", "").Replace("dddd", "").Trim(' ', ',');
            return Date.ToString(pattern, CultureInfo.CurrentCulture);
        }
    }

    private static List<(SchedulerAppointmentEventArgs Item, int Lane, int Lanes)> Pack(IEnumerable<SchedulerAppointmentEventArgs> entries)
    {
        // The pack() of the web widget: overlapping clusters share the width in lanes.
        List<SchedulerAppointmentEventArgs> sorted = entries.OrderBy(e => e.Start).ThenByDescending(e => e.End).ToList();
        List<(SchedulerAppointmentEventArgs Item, int Lane, int Lanes)> result = new();
        List<int> cluster = new();
        List<DateTime> ends = new();
        DateTime edge = DateTime.MinValue;
        void Flush()
        {
            foreach (int i in cluster)
            {
                result[i] = (result[i].Item, result[i].Lane, ends.Count);
            }

            cluster.Clear();
            ends.Clear();
        }

        foreach (SchedulerAppointmentEventArgs entry in sorted)
        {
            if (entry.Start >= edge)
            {
                Flush();
            }

            int lane = ends.FindIndex(end => end <= entry.Start);
            if (lane < 0)
            {
                lane = ends.Count;
                ends.Add(entry.End);
            }
            else
            {
                ends[lane] = entry.End;
            }

            result.Add((entry, lane, 1));
            cluster.Add(result.Count - 1);
            if (entry.End > edge)
            {
                edge = entry.End;
            }
        }

        Flush();
        return result;
    }

    private static IEnumerable<SchedulerAppointmentEventArgs> DayItems(IEnumerable<SchedulerAppointmentEventArgs> items, DateTime day)
        => items.Where(x => x.Start < day.AddDays(1) && x.End > day);

    private void LayoutTimed(IReadOnlyList<SchedulerAppointmentEventArgs> items, int days, int width)
    {
        DateTime start = RangeStart;
        _contentWidth = Math.Max(width, Math.Max(520, GutterWidth + days * 90));
        float column = (_contentWidth - GutterWidth) / (float)days;
        int Col(int d) => GutterWidth + (int)Math.Round(d * column);
        DateTime now = DateTime.Now;

        // Day titles and all-day row.
        int allDayCount = 0;
        for (int d = 0; d < days; d++)
        {
            DateTime day = start.AddDays(d);
            _labels.Add((new Rectangle(Col(d), 0, Col(d + 1) - Col(d), DayTitleHeight), day.Day.ToString(CultureInfo.CurrentCulture) + " " + day.ToString("ddd", CultureInfo.CurrentCulture), day == DateTime.Today));
            allDayCount = Math.Max(allDayCount, DayItems(items, day).Count(x => x.Appointment.AllDay));
        }

        _hLines.Add((DayTitleHeight, 0, _contentWidth));
        int allDayHeight = Math.Max(46, 8 + allDayCount * (ChipHeight + 3));
        int gridTop = DayTitleHeight + allDayHeight;
        _hLines.Add((gridTop, 0, _contentWidth));
        _labels.Add((new Rectangle(8, DayTitleHeight + 6, GutterWidth - 10, 30), ControlText.Get("SchedulerViewDefaultAllDayText", AllDayText), false));
        int minutes = (EndHour - StartHour) * 60;
        int height = minutes / SlotMinutes * SlotHeight;
        for (int h = StartHour; h < EndHour; h++)
        {
            _hourLabels.Add((gridTop + (h - StartHour) * 60 / SlotMinutes * SlotHeight, h.ToString("00", CultureInfo.InvariantCulture) + ":00"));
        }

        for (int s = 1; s <= minutes / SlotMinutes; s++)
        {
            _hLines.Add((gridTop + s * SlotHeight, GutterWidth, _contentWidth));
        }

        for (int d = 0; d < days; d++)
        {
            DateTime day = start.AddDays(d);
            int x = Col(d), w = Col(d + 1) - x;
            _vLines.Add((x, DayTitleHeight, gridTop + height));
            Rectangle allDay = new(x, DayTitleHeight, w, allDayHeight);
            _regions.Add(new DayRegion { Kind = RegionKind.AllDay, Day = day, Bounds = allDay });
            int y = allDay.Y + 4;
            foreach (SchedulerAppointmentEventArgs item in DayItems(items, day).Where(x => x.Appointment.AllDay))
            {
                _boxes.Add(new Box { Occurrence = item, Bounds = new Rectangle(x + 3, y, w - 6, ChipHeight), Compact = true });
                y += ChipHeight + 3;
            }

            Rectangle lane = new(x, gridTop, w, height);
            _regions.Add(new DayRegion { Kind = RegionKind.Timed, Day = day, Bounds = lane });
            DateTime lo = day.AddHours(StartHour), hi = day.AddHours(EndHour);
            foreach ((SchedulerAppointmentEventArgs item, int laneIndex, int lanes) in Pack(DayItems(items, day).Where(x => !x.Appointment.AllDay && x.End > lo && x.Start < hi)))
            {
                DateTime from = item.Start > lo ? item.Start : lo, to = item.End < hi ? item.End : hi;
                int top = (int)Math.Round((from - lo).TotalMinutes / SlotMinutes * SlotHeight);
                int boxHeight = (int)Math.Round((to - from).TotalMinutes / SlotMinutes * SlotHeight);
                float laneWidth = w / (float)lanes;
                _boxes.Add(new Box
                {
                    Occurrence = item,
                    Bounds = new Rectangle(x + (int)(laneIndex * laneWidth) + 2, gridTop + top + 1, (int)laneWidth - 4, Math.Max(22, boxHeight - 2)),
                });
            }

            if (ShowCurrentTime && now >= lo && now < hi)
            {
                int y2 = gridTop + (int)Math.Round((now - lo).TotalMinutes / SlotMinutes * SlotHeight);
                _nowMarkers.Add((new Rectangle(x, y2, w, 1), false));
            }
        }

        _vLines.Add((_contentWidth - 1, DayTitleHeight, gridTop + height));
        _contentHeight = gridTop + height + 1;
    }

    private void LayoutDays(IReadOnlyList<SchedulerAppointmentEventArgs> items, bool month, int width)
    {
        DateTime start = RangeStart;
        DateTime today = DateTime.Today;
        DateTime now = DateTime.Now;
        if (month)
        {
            _contentWidth = Math.Max(width, 700);
            float column = _contentWidth / 7f;
            int y = 0;
            for (int week = 0; week < 6; week++)
            {
                int rowHeight = 110;
                for (int d = 0; d < 7; d++)
                {
                    int count = DayItems(items, start.AddDays(week * 7 + d)).Count();
                    rowHeight = Math.Max(rowHeight, 26 + count * (ChipHeight + 3) + (ShowCurrentTime && start.AddDays(week * 7 + d) == today ? 20 : 0) + 6);
                }

                for (int d = 0; d < 7; d++)
                {
                    DateTime day = start.AddDays(week * 7 + d);
                    int x = (int)Math.Round(d * column), w = (int)Math.Round((d + 1) * column) - x;
                    Rectangle cell = new(x, y, w, rowHeight);
                    _regions.Add(new DayRegion { Kind = RegionKind.MonthDay, Day = day, Bounds = cell });
                    if (day == today)
                    {
                        _todayCells.Add(cell);
                    }

                    _labels.Add((new Rectangle(x + 6, y + 4, w - 10, 18), day.ToString("ddd, MMM d", CultureInfo.CurrentCulture), day == today));
                    int itemY = y + 26;
                    if (ShowCurrentTime && day == today)
                    {
                        _nowMarkers.Add((new Rectangle(x + 6, itemY, w - 12, 16), true));
                        itemY += 20;
                    }

                    foreach (SchedulerAppointmentEventArgs item in DayItems(items, day))
                    {
                        _boxes.Add(new Box { Occurrence = item, Bounds = new Rectangle(x + 5, itemY, w - 10, ChipHeight), Compact = true });
                        itemY += ChipHeight + 3;
                    }

                    _vLines.Add((x + w - 1, y, y + rowHeight));
                }

                y += rowHeight;
                _hLines.Add((y - 1, 0, _contentWidth));
            }

            _contentHeight = y;
            return;
        }

        // Agenda: seven day sections.
        _contentWidth = width;
        int top = 0;
        int boxWidth = Math.Min(600, Math.Max(100, width - 24));
        for (int d = 0; d < 7; d++)
        {
            DateTime day = start.AddDays(d);
            List<SchedulerAppointmentEventArgs> dayItems = DayItems(items, day).ToList();
            int y = top + 12;
            _labels.Add((new Rectangle(12, y, width - 24, 18), day.ToString("ddd, MMM d", CultureInfo.CurrentCulture), day == today));
            y += 26;
            bool nowShown = !(ShowCurrentTime && now.Date == day);
            foreach (SchedulerAppointmentEventArgs item in dayItems)
            {
                if (!nowShown && !item.Appointment.AllDay && item.Start > now)
                {
                    _nowMarkers.Add((new Rectangle(12, y, boxWidth, 16), true));
                    y += 22;
                    nowShown = true;
                }

                _boxes.Add(new Box { Occurrence = item, Bounds = new Rectangle(12, y, boxWidth, 40) });
                y += 44;
            }

            if (!nowShown)
            {
                _nowMarkers.Add((new Rectangle(12, y, boxWidth, 16), true));
                y += 22;
            }

            if (dayItems.Count == 0)
            {
                _emptyTexts.Add((new Rectangle(20, y, width - 32, 22), ControlText.Get("SchedulerViewDefaultNoAppointmentsText", NoAppointmentsText)));
                y += 26;
            }

            y += 8;
            Rectangle section = new(0, top, width, y - top);
            _regions.Add(new DayRegion { Kind = RegionKind.AgendaDay, Day = day, Bounds = section });
            if (day == today)
            {
                _todayCells.Add(section);
            }

            _hLines.Add((y - 1, 0, width));
            top = y;
        }

        _contentHeight = top;
    }

    private void LayoutTimeline(IReadOnlyList<SchedulerAppointmentEventArgs> items, int width)
    {
        DateTime day = RangeStart;
        DateTime lo = day.AddHours(StartHour), hi = day.AddHours(EndHour);
        _contentWidth = Math.Max(width, 700);
        int laneWidth = _contentWidth - TimelineLabelWidth;
        int hours = EndHour - StartHour;
        _labels.Add((new Rectangle(14, 0, TimelineLabelWidth - 20, 30), ControlText.Get("SchedulerViewDefaultResourceText", ResourceText), false));
        for (int h = 0; h < hours; h++)
        {
            int x = TimelineLabelWidth + h * laneWidth / hours;
            _vLines.Add((x, 0, 30));
            _hourLabels.Add((x, (StartHour + h).ToString(CultureInfo.InvariantCulture) + ":00"));
        }

        _hLines.Add((30, 0, _contentWidth));
        int y = 31;
        DateTime now = DateTime.Now;
        IEnumerable<(string Id, string Text)> resources = new[] { ("", ControlText.Get("SchedulerViewDefaultUnassignedText", UnassignedText)) }
            .Concat(Resources.Select(r => (r.Id, r.Text)));
        foreach ((string id, string text) in resources)
        {
            var entries = Pack(DayItems(items, day).Where(e => (e.ResourceId ?? "") == id && e.End > lo && e.Start < hi));
            int lanes = Math.Max(1, entries.Count == 0 ? 1 : entries.Max(e => e.Lanes));
            int height = lanes * TimelineLaneHeight;
            _labels.Add((new Rectangle(14, y, TimelineLabelWidth - 20, height), text, false));
            Rectangle lane = new(TimelineLabelWidth, y, laneWidth, height);
            _regions.Add(new DayRegion { Kind = RegionKind.TimelineLane, Day = day, Resource = id, Bounds = lane });
            foreach ((SchedulerAppointmentEventArgs item, int laneIndex, _) in entries)
            {
                DateTime from = item.Start > lo ? item.Start : lo, to = item.End < hi ? item.End : hi;
                int x1 = TimelineLabelWidth + (int)Math.Round((from - lo).TotalMinutes / (hi - lo).TotalMinutes * laneWidth);
                int x2 = TimelineLabelWidth + (int)Math.Round((to - lo).TotalMinutes / (hi - lo).TotalMinutes * laneWidth);
                _boxes.Add(new Box { Occurrence = item, Bounds = new Rectangle(x1, y + laneIndex * TimelineLaneHeight + 3, Math.Max(8, x2 - x1 - 2), 40), Horizontal = true });
            }

            if (ShowCurrentTime && now >= lo && now < hi)
            {
                int x = TimelineLabelWidth + (int)Math.Round((now - lo).TotalMinutes / (hi - lo).TotalMinutes * laneWidth);
                _nowMarkers.Add((new Rectangle(x, y, 1, height), false));
            }

            y += height;
            _hLines.Add((y, 0, _contentWidth));
            y++;
        }

        _vLines.Add((TimelineLabelWidth, 0, y));
        _contentHeight = y;
    }

    /// <summary>The slot under a content point (the _locate of the web widget).</summary>
    private Slot? Locate(Point content)
    {
        foreach (DayRegion region in _regions)
        {
            if (!region.Bounds.Contains(content))
            {
                continue;
            }

            return LocateIn(region, content);
        }

        return null;
    }

    private Slot LocateIn(DayRegion region, Point content)
    {
        DateTime day = region.Day;
        if (region.Kind is RegionKind.AllDay or RegionKind.MonthDay)
        {
            return new Slot { Start = day, End = day.AddDays(1), Resource = region.Resource, AllDay = true };
        }

        int minute = StartHour * 60;
        Rectangle r = region.Bounds;
        if (region.Kind == RegionKind.TimelineLane)
        {
            double fraction = Math.Clamp((content.X - r.X) / (double)r.Width, 0, 0.99999);
            minute += (int)Math.Floor(fraction * (EndHour - StartHour) * 60 / SlotMinutes) * SlotMinutes;
        }
        else if (region.Kind == RegionKind.Timed)
        {
            minute += Math.Clamp(content.Y - r.Y, 0, r.Height - 1) / SlotHeight * SlotMinutes;
        }

        return new Slot { Start = day.AddMinutes(minute), End = day.AddMinutes(minute + SlotMinutes), Resource = region.Resource, AllDay = false };
    }

    /// <summary>The nearest region to a content point (used while dragging outside the regions).</summary>
    private Slot? LocateNearest(Point content)
    {
        DayRegion best = null;
        long distance = long.MaxValue;
        foreach (DayRegion region in _regions)
        {
            Rectangle r = region.Bounds;
            long dx = content.X < r.Left ? r.Left - content.X : content.X > r.Right ? content.X - r.Right : 0;
            long dy = content.Y < r.Top ? r.Top - content.Y : content.Y > r.Bottom ? content.Y - r.Bottom : 0;
            if (dx * dx + dy * dy < distance && (_drag?.Slot.AllDay ?? false) == (region.Kind is RegionKind.AllDay or RegionKind.MonthDay) || dx == 0 && dy == 0)
            {
                distance = dx * dx + dy * dy;
                best = region;
            }
        }

        return best is null ? null : LocateIn(best, new Point(Math.Clamp(content.X, best.Bounds.Left, best.Bounds.Right - 1), Math.Clamp(content.Y, best.Bounds.Top, best.Bounds.Bottom - 1)));
    }

    private Box BoxAt(Point content)
    {
        for (int i = _boxes.Count - 1; i >= 0; i--)
        {
            if (_boxes[i].Bounds.Contains(content))
            {
                return _boxes[i];
            }
        }

        return null;
    }

    private bool IsResizeHandle(Box box, Point content)
        => AllowResize && (box.Horizontal ? content.X >= box.Bounds.Right - 8 : !box.Compact && content.Y >= box.Bounds.Bottom - 7);

    /// <summary>The bounds of the first painted box of an appointment, in client coordinates (tests).</summary>
    internal Rectangle GetAppointmentBounds(SchedulerAppointment appointment)
    {
        EnsureLayout();
        Box box = _boxes.FirstOrDefault(b => b.Occurrence.Appointment == appointment);
        return box is null ? Rectangle.Empty : ToClient(box.Bounds);
    }

    /// <summary>The client point of the slot starting at <paramref name="start"/> (tests).</summary>
    internal Point GetSlotPoint(DateTime start, string resource = "")
    {
        EnsureLayout();
        foreach (DayRegion region in _regions)
        {
            if (region.Day != start.Date || region.Resource != resource || region.Kind == RegionKind.AllDay)
            {
                continue;
            }

            Rectangle r = region.Bounds;
            int minutes = (int)(start - region.Day.AddHours(StartHour)).TotalMinutes;
            Point p = region.Kind switch
            {
                RegionKind.Timed => new Point(r.X + r.Width / 2, r.Y + minutes / SlotMinutes * SlotHeight + SlotHeight / 2),
                RegionKind.TimelineLane => new Point(r.X + (int)((minutes + SlotMinutes / 2.0) / ((EndHour - StartHour) * 60) * r.Width), r.Y + r.Height / 2),
                _ => new Point(r.X + r.Width / 2, r.Bottom - 8),
            };
            return ToClient(p);
        }

        return Point.Empty;
    }

    #endregion

    #region Painting

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        EnsureLayout();
        Graphics g = e.Graphics;
        PlanningGraphics.Smooth(g);
        Rectangle client = ClientRectangle;
        RectangleF frame = new(0.5f, 0.5f, client.Width - 1, client.Height - 1);
        using (GraphicsPath path = PlanningGraphics.RoundRect(frame, 10))
        using (SolidBrush back = new(BackgroundColor))
        {
            g.FillPath(back, path);
        }

        PaintToolbar(g);
        Rectangle viewport = Viewport;
        GraphicsState state = g.Save();
        g.SetClip(viewport, System.Drawing.Drawing2D.CombineMode.Intersect);
        PaintContent(g, viewport);
        g.Restore(state);
        _vScroll.Paint(g);
        _hScroll.Paint(g);
        using (GraphicsPath path = PlanningGraphics.RoundRect(frame, 10))
        using (Pen border = new(BorderColor))
        {
            g.DrawPath(border, path);
        }

        if (_drag is { Moved: true })
        {
            PaintPreview(g);
        }

        if (!Enabled)
        {
            using SolidBrush veil = new(PlanningGraphics.WithAlpha(BackgroundColor, 0.45f));
            g.FillRectangle(veil, client);
        }
    }

    private void PaintToolbar(Graphics g)
    {
        Color text = TextColor;
        foreach (ToolButton button in _buttons)
        {
            if (button.Pressed)
            {
                PlanningGraphics.FillRound(g, SoftColor, button.Bounds, 5);
            }
            else if (button == _hoverButton || button == _pressedButton)
            {
                PlanningGraphics.FillRound(g, PlanningGraphics.WithAlpha(SoftColor, 0.8f), button.Bounds, 5);
            }

            PlanningGraphics.Text(g, button.Text, Font, button.Bounds, button.Pressed ? PrimaryColor : text, PlanningGraphics.SingleLine | TextFormatFlags.HorizontalCenter);
        }

        ToolButton next = _buttons.First(b => b.Action == "next");
        ToolButton firstView = _buttons.First(b => b.Action == nameof(SchedulerViewMode.Day));
        PlanningGraphics.Text(g, TitleText, BoldFont, Rectangle.FromLTRB(next.Bounds.Right + 8, 0, firstView.Bounds.Left - 8, ToolbarHeight), text);
        PlanningGraphics.Line(g, BorderColor, 1, 1, ToolbarHeight + 0.5f, ClientSize.Width - 1, ToolbarHeight + 0.5f);
    }

    private void PaintContent(Graphics g, Rectangle viewport)
    {
        Rectangle visible = new(ToContent(viewport.Location), viewport.Size);
        Color border = BorderColor, muted = MutedColor;
        using (SolidBrush soft = new(SoftColor))
        {
            foreach (Rectangle cell in _todayCells)
            {
                if (cell.IntersectsWith(visible))
                {
                    g.FillRectangle(soft, ToClient(cell));
                }
            }
        }

        if (_drag is { Moved: true, Item: null } create)
        {
            PaintCreateRange(g, create);
        }

        using (Pen pen = new(border))
        {
            foreach ((int y, int x1, int x2) in _hLines)
            {
                if (y >= visible.Top - 1 && y <= visible.Bottom)
                {
                    Point a = ToClient(new Point(x1, y)), b = ToClient(new Point(x2, y));
                    g.DrawLine(pen, a.X, a.Y + 0.5f, b.X, b.Y + 0.5f);
                }
            }

            foreach ((int x, int y1, int y2) in _vLines)
            {
                if (x >= visible.Left - 1 && x <= visible.Right && y2 >= visible.Top && y1 <= visible.Bottom)
                {
                    Point a = ToClient(new Point(x, y1)), b = ToClient(new Point(x, y2));
                    g.DrawLine(pen, a.X + 0.5f, a.Y, b.X + 0.5f, b.Y);
                }
            }
        }

        foreach ((Rectangle bounds, string text, bool today) in _labels)
        {
            if (bounds.IntersectsWith(visible))
            {
                bool title = View is SchedulerViewMode.Day or SchedulerViewMode.Week or SchedulerViewMode.WorkWeek && bounds.Y == 0;
                TextFormatFlags flags = title ? PlanningGraphics.SingleLine | TextFormatFlags.HorizontalCenter
                    : View == SchedulerViewMode.Agenda ? PlanningGraphics.SingleLine
                    : bounds.Height > 24 ? TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | (View == SchedulerViewMode.Timeline ? TextFormatFlags.VerticalCenter : 0)
                    : PlanningGraphics.SingleLine;
                Font font = View == SchedulerViewMode.Agenda ? BoldFont : View == SchedulerViewMode.Month ? SmallFont : Font;
                Color color = View == SchedulerViewMode.Month && !today ? muted : (bounds.X < GutterWidth && View is not SchedulerViewMode.Month and not SchedulerViewMode.Agenda && !title && View != SchedulerViewMode.Timeline) ? muted : TextColor;
                if (today && title)
                {
                    color = PrimaryColor;
                }

                PlanningGraphics.Text(g, text, font, ToClient(bounds), color, flags);
            }
        }

        foreach ((int pos, string text) in _hourLabels)
        {
            if (View == SchedulerViewMode.Timeline)
            {
                PlanningGraphics.Text(g, text, SmallFont, ToClient(new Rectangle(pos + 7, 0, 60, 30)), muted);
            }
            else if (pos >= visible.Top - 10 && pos <= visible.Bottom + 10)
            {
                PlanningGraphics.Text(g, text, SmallFont, ToClient(new Rectangle(0, pos - 12, GutterWidth - 6, 12)), muted, PlanningGraphics.SingleLine | TextFormatFlags.Right);
            }
        }

        foreach ((Rectangle bounds, string text) in _emptyTexts)
        {
            if (bounds.IntersectsWith(visible))
            {
                PlanningGraphics.Text(g, text, SmallFont, ToClient(bounds), muted);
            }
        }

        foreach (Box box in _boxes)
        {
            if (box.Bounds.IntersectsWith(visible))
            {
                PaintBox(g, box);
            }
        }

        if (Focused && _focusSlot is Slot focus && _drag is null)
        {
            foreach (Rectangle area in RangeAreas(focus))
            {
                PlanningGraphics.DrawRound(g, PrimaryColor, 2, ToClient(area), 3);
            }
        }

        Color danger = DangerColor;
        foreach ((Rectangle bounds, bool label) in _nowMarkers)
        {
            Rectangle r = ToClient(bounds);
            if (label)
            {
                PlanningGraphics.Line(g, danger, 1, r.X, r.Y + 0.5f, r.Right, r.Y + 0.5f);
                PlanningGraphics.Text(g, "● " + DateTime.Now.ToString("t", CultureInfo.CurrentCulture), SmallFont, new Rectangle(r.X, r.Y + 2, r.Width, r.Height - 2), danger);
            }
            else if (bounds.Height == 1)
            {
                PlanningGraphics.Line(g, danger, 1, r.X, r.Y + 0.5f, r.Right, r.Y + 0.5f);
                PlanningGraphics.FillCircle(g, danger, new PointF(r.X + 3.5f, r.Y + 0.5f), 3.5f);
            }
            else
            {
                PlanningGraphics.Line(g, danger, 1, r.X + 0.5f, r.Y, r.X + 0.5f, r.Bottom);
            }
        }
    }

    private void PaintBox(Graphics g, Box box)
    {
        SchedulerAppointmentEventArgs item = box.Occurrence;
        Rectangle r = ToClient(box.Bounds);
        Color tone = ToneColor(item.Appointment.Tone);
        Color back = PlanningGraphics.Blend(tone, BackgroundColor, ModernTheme.IsDark ? 0.22f : 0.13f);
        bool dragged = _drag is { Moved: true } && _drag.Item is not null && _drag.Item.Appointment == item.Appointment && _drag.Item.Start == item.Start;
        if (dragged)
        {
            back = PlanningGraphics.WithAlpha(back, 0.5f);
        }

        PlanningGraphics.FillRound(g, back, r, 5);
        GraphicsState state = g.Save();
        g.IntersectClip(new Rectangle(r.X, r.Y, 3, r.Height));
        PlanningGraphics.FillRound(g, tone, r, 5);
        g.Restore(state);
        bool focused = Focused && _focusAppointment is (string id, DateTime start) && id == item.Appointment.Id && start == item.Start;
        if (focused || box == _hoverBox)
        {
            PlanningGraphics.DrawRound(g, focused ? PrimaryColor : PlanningGraphics.WithAlpha(tone, 0.5f), focused ? 2 : 1, r, 5);
        }

        Color text = ModernTheme.IsDark ? PlanningGraphics.Blend(tone, Color.White, 0.75f) : PlanningGraphics.Blend(tone, Color.Black, 0.85f);
        string resource = string.IsNullOrEmpty(item.ResourceId) ? "" : " · " + (Resources.FirstOrDefault(x => x.Id == item.ResourceId)?.Text ?? item.ResourceId);
        string detail = (item.Appointment.AllDay ? ControlText.Get("SchedulerViewDefaultAllDayText", AllDayText)
            : item.Start.ToString("t", CultureInfo.CurrentCulture) + " – " + item.End.ToString("t", CultureInfo.CurrentCulture))
            + (item.Appointment.Recurrence != null ? " ↻" : "") + resource;
        Rectangle inner = Rectangle.FromLTRB(r.X + 8, r.Y + 3, r.Right - 5, r.Bottom - 2);
        if (box.Compact || r.Height < 34)
        {
            PlanningGraphics.Text(g, item.Appointment.Text, SmallFont, new Rectangle(inner.X, r.Y, inner.Width, Math.Min(r.Height, ChipHeight)), text);
            return;
        }

        PlanningGraphics.Text(g, item.Appointment.Text, Font, new Rectangle(inner.X, inner.Y, inner.Width, Font.Height), text);
        PlanningGraphics.Text(g, detail, SmallFont, new Rectangle(inner.X, inner.Y + Font.Height + 1, inner.Width, Math.Max(0, inner.Bottom - inner.Y - Font.Height - 1)), text,
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }

    private void PaintCreateRange(Graphics g, DragState drag)
    {
        Color fill = PlanningGraphics.WithAlpha(PrimaryColor, 0.12f);
        foreach (Rectangle area in RangeAreas(Proposal(drag)))
        {
            PlanningGraphics.FillRound(g, fill, ToClient(area), 4);
        }
    }

    /// <summary>The content rectangles covered by a slot range (one per day/resource region).</summary>
    private IEnumerable<Rectangle> RangeAreas(Slot range)
    {
        foreach (DayRegion region in _regions)
        {
            bool allDayRegion = region.Kind is RegionKind.AllDay or RegionKind.MonthDay or RegionKind.AgendaDay;
            if (region.Resource != (range.Resource ?? "") || allDayRegion != (range.AllDay || View == SchedulerViewMode.Agenda))
            {
                continue;
            }

            DateTime lo = allDayRegion ? region.Day : region.Day.AddHours(StartHour);
            DateTime hi = allDayRegion ? region.Day.AddDays(1) : region.Day.AddHours(EndHour);
            DateTime from = range.Start > lo ? range.Start : lo, to = range.End < hi ? range.End : hi;
            if (to <= from)
            {
                continue;
            }

            Rectangle r = region.Bounds;
            yield return region.Kind switch
            {
                RegionKind.Timed => new Rectangle(r.X + 1, r.Y + (int)((from - lo).TotalMinutes / SlotMinutes * SlotHeight), r.Width - 2, (int)((to - from).TotalMinutes / SlotMinutes * SlotHeight)),
                RegionKind.TimelineLane => new Rectangle(r.X + (int)((from - lo).TotalMinutes / (hi - lo).TotalMinutes * r.Width), r.Y + 1, (int)((to - from).TotalMinutes / (hi - lo).TotalMinutes * r.Width), r.Height - 2),
                _ => Rectangle.Inflate(r, -1, -1),
            };
        }
    }

    private void PaintPreview(Graphics g)
    {
        Slot proposal = Proposal(_drag);
        string text = (_drag.Item?.Appointment.Text ?? ControlText.Get("SchedulerViewDefaultNewAppointmentText", NewAppointmentText)) + " · "
            + proposal.Start.ToString("MMM d, t", CultureInfo.CurrentCulture) + " – " + proposal.End.ToString("t", CultureInfo.CurrentCulture);
        Size size = PlanningGraphics.Measure(text, Font);
        Rectangle r = new(_drag.Location.X + 12, _drag.Location.Y + 12, Math.Min(300, size.Width + 20), size.Height + 16);
        if (r.Right > ClientSize.Width - 2)
        {
            r.X = Math.Max(2, _drag.Location.X - 12 - r.Width);
        }

        if (r.Bottom > ClientSize.Height - 2)
        {
            r.Y = Math.Max(2, _drag.Location.Y - 12 - r.Height);
        }

        PlanningGraphics.Shadow(g, r, 6, Color.Black, 6);
        PlanningGraphics.FillRound(g, PlanningGraphics.Blend(SoftColor, BackgroundColor, 1), r, 6);
        PlanningGraphics.DrawRound(g, PrimaryColor, 1, r, 6);
        PlanningGraphics.Text(g, text, Font, Rectangle.Inflate(r, -10, 0), TextColor);
    }

    #endregion

    #region Mouse

    private PlanningScrollBar ScrollBarAt(Point p) => _vScroll.Contains(p) ? _vScroll : _hScroll.Contains(p) ? _hScroll : null;

    private ToolButton ButtonAt(Point p) => _buttons.FirstOrDefault(b => b.Bounds.Contains(p));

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

        if (!Enabled || e.Button != MouseButtons.Left)
        {
            return;
        }

        if (ButtonAt(e.Location) is ToolButton button)
        {
            _pressedButton = button;
            Invalidate();
            return;
        }

        if (!Viewport.Contains(e.Location))
        {
            return;
        }

        Point content = ToContent(e.Location);
        Box box = BoxAt(content);
        if (e.Clicks >= 2)
        {
            _drag = null;
            if (box is not null)
            {
                OnAppointmentDoubleClick(box.Occurrence);
            }
            else if (Locate(content) is Slot slot)
            {
                ProcessSlotDoubleClick(slot.Start, slot.End, slot.Resource);
            }

            return;
        }

        if (box is not null)
        {
            _focusAppointment = (box.Occurrence.Appointment.Id, box.Occurrence.Start);
            _focusSlot = null;
            Invalidate();
        }

        Slot? located = Locate(content);
        if (located is null)
        {
            return;
        }

        if (located is Slot s && box is null)
        {
            _focusSlot = s;
            _focusAppointment = null;
            Invalidate();
        }

        bool resize = box is not null && IsResizeHandle(box, content);
        if (box is not null ? !(resize ? AllowResize : AllowMove) : !AllowCreate)
        {
            _drag = new DragState { Origin = e.Location, Slot = located.Value, Target = located.Value, Item = box?.Occurrence, Resize = resize, Location = e.Location };
            _drag.Moved = false;
            _drag.Item = box?.Occurrence;
            _clickOnly = true;
            return;
        }

        _clickOnly = false;
        _drag = new DragState { Origin = e.Location, Slot = located.Value, Target = located.Value, Item = box?.Occurrence, Resize = resize, Location = e.Location };
    }

    private bool _clickOnly;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_scrollTracking is not null)
        {
            _scrollTracking.OnMouseMove(e.Location);
            return;
        }

        _vScroll.OnMouseMove(e.Location);
        _hScroll.OnMouseMove(e.Location);
        DragState drag = _drag;
        if (drag is null || _clickOnly)
        {
            UpdateHover(e.Location);
            return;
        }

        if (!drag.Moved && Math.Sqrt(Math.Pow(e.X - drag.Origin.X, 2) + Math.Pow(e.Y - drag.Origin.Y, 2)) < 5)
        {
            return;
        }

        if (!drag.Moved)
        {
            Capture = true;
        }

        drag.Moved = true;
        drag.Location = e.Location;
        Rectangle viewport = Viewport;
        if (e.Y > viewport.Bottom - 28)
        {
            _vScroll.Value += 20;
        }
        else if (e.Y < viewport.Top + 28)
        {
            _vScroll.Value -= 20;
        }

        Point content = ToContent(e.Location);
        if ((Locate(content) ?? LocateNearest(content)) is Slot target)
        {
            drag.Target = target;
        }

        Invalidate();
    }

    private void UpdateHover(Point p)
    {
        ToolButton button = ButtonAt(p);
        Box box = Viewport.Contains(p) ? BoxAt(ToContent(p)) : null;
        if (button != _hoverButton || box != _hoverBox)
        {
            _hoverButton = button;
            _hoverBox = box;
            Invalidate();
        }

        Cursor cursor = box is not null && Enabled && IsResizeHandle(box, ToContent(p)) ? (box.Horizontal ? Cursors.SizeWE : Cursors.SizeNS) : button is not null ? Cursors.Hand : Cursors.Default;
        if (Cursor != cursor)
        {
            Cursor = cursor;
        }
    }

    /// <summary>The range a drag proposes (the _proposal of the web widget).</summary>
    private Slot Proposal(DragState d)
    {
        if (d.Item is null)
        {
            return new Slot
            {
                Start = d.Slot.Start < d.Target.Start ? d.Slot.Start : d.Target.Start,
                End = d.Slot.End > d.Target.End ? d.Slot.End : d.Target.End,
                Resource = d.Slot.Resource,
                AllDay = d.Slot.AllDay,
            };
        }

        DateTime start = d.Item.Start, end = d.Item.End;
        bool allDay = d.Item.Appointment.AllDay;
        if (d.Resize)
        {
            DateTime minimum = start + (allDay ? TimeSpan.FromDays(1) : TimeSpan.FromMinutes(SlotMinutes));
            DateTime target = allDay ? d.Target.End.AddTicks(-1).Date.AddDays(1) : d.Target.End;
            end = target > minimum ? target : minimum;
        }
        else
        {
            TimeSpan delta = allDay ? TimeSpan.FromDays((d.Target.Start.Date - d.Slot.Start.Date).Days) : d.Target.Start - d.Slot.Start;
            start += delta;
            end += delta;
        }

        return new Slot { Start = start, End = end, Resource = d.Resize ? d.Item.ResourceId : d.Target.Resource, AllDay = allDay };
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

        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (_pressedButton is ToolButton pressed)
        {
            _pressedButton = null;
            Invalidate();
            if (ButtonAt(e.Location) == pressed)
            {
                ProcessNavigate(pressed.Action);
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

        Invalidate();
        if (!drag.Moved || _clickOnly)
        {
            _clickOnly = false;
            if (drag.Item is not null && Enabled)
            {
                OnAppointmentClick(drag.Item);
            }

            return;
        }

        Slot proposal = Proposal(drag);
        if (drag.Item is null)
        {
            ProcessCreate(proposal.Start, proposal.End, proposal.Resource, proposal.AllDay);
        }
        else
        {
            ProcessChange(drag.Item, proposal.Start, proposal.End, proposal.Resource, drag.Resize);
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

            CancelDrag();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _vScroll.OnMouseLeave();
        _hScroll.OnMouseLeave();
        if (_hoverBox is not null || _hoverButton is not null)
        {
            _hoverBox = null;
            _hoverButton = null;
            Invalidate();
        }
    }

    /// <summary>Scroll chaining: an axis the schedule cannot scroll further passes the movement to the page around it.</summary>
    internal override bool? NTCanScrollFurther(bool vertical, bool forward)
    {
        EnsureLayout();
        return (vertical ? _vScroll : _hScroll).CanScrollFurther(forward);
    }

    /// <summary>WM_MOUSEHWHEEL (a touchpad, a sideways swipe) scrolls sideways like Shift+wheel.</summary>
    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        if (deltaY != 0 || deltaX == 0)
        {
            return base.NTOnMouseWheel(location, deltaX, deltaY);
        }

        EnsureLayout();
        return _hScroll.OnWheel(-deltaX);
    }

    internal override NTScrollArea NTScrollArea
    {
        get
        {
            EnsureLayout();
            return new(Viewport, new Point(_hScroll.Value, _vScroll.Value), new Point(_hScroll.MaxValue, _vScroll.MaxValue), 0)
            {
                Wheel = _vScroll.WheelStep,
                WheelX = _hScroll.WheelStep,
                Bars = [_hScroll.Bar, _vScroll.Bar],
            };
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        EnsureLayout();
        if ((ModifierKeys & Keys.Shift) != 0)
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

    private void CancelDrag()
    {
        if (_drag is not null)
        {
            _drag = null;
            _clickOnly = false;
            Invalidate();
        }
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled)
        {
            Capture = false;
            CancelDrag();
        }

        Invalidate();
    }

    #endregion

    #region Keyboard

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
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
            case Keys.Insert:
            case Keys.Enter:
                return true;
        }

        return base.IsInputKey(keyData);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Alt+arrows move the focused appointment, Alt+Shift+arrows resize it.
        if (Focused && (keyData & Keys.Alt) != 0 && (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down && FocusedOccurrence() is SchedulerAppointmentEventArgs item)
        {
            Keys key = keyData & Keys.KeyCode;
            bool resize = (keyData & Keys.Shift) != 0;
            TimeSpan delta = (key is Keys.Up or Keys.Left ? -1 : 1) * (key is Keys.Left or Keys.Right || item.Appointment.AllDay ? TimeSpan.FromDays(1) : TimeSpan.FromMinutes(SlotMinutes));
            if (resize ? AllowResize : AllowMove)
            {
                DateTime start = item.Start + (resize ? TimeSpan.Zero : delta);
                ProcessChange(item, start, item.End + delta, item.ResourceId, resize);
                _focusAppointment = (item.Appointment.Id, start);
            }

            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private SchedulerAppointmentEventArgs FocusedOccurrence()
    {
        EnsureLayout();
        return _focusAppointment is (string id, DateTime start)
            ? _boxes.Select(b => b.Occurrence).FirstOrDefault(o => o.Appointment.Id == id && o.Start == start) ?? _boxes.Select(b => b.Occurrence).FirstOrDefault(o => o.Appointment.Id == id)
            : null;
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        // Tab moves between the appointments (the focusable buttons of the web control).
        if ((keyData & Keys.KeyCode) == Keys.Tab && (keyData & (Keys.Control | Keys.Alt)) == 0 && Focused)
        {
            EnsureLayout();
            List<SchedulerAppointmentEventArgs> order = _boxes.Select(b => b.Occurrence).ToList();
            SchedulerAppointmentEventArgs current = FocusedOccurrence();
            int index = current is null ? -1 : order.IndexOf(current);
            int next = (keyData & Keys.Shift) != 0 ? (index < 0 ? order.Count - 1 : index - 1) : index + 1;
            if (next >= 0 && next < order.Count)
            {
                _focusAppointment = (order[next].Appointment.Id, order[next].Start);
                _focusSlot = null;
                EnsureVisible(_boxes[next].Bounds);
                Invalidate();
                return true;
            }
        }

        return base.ProcessDialogKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !Enabled)
        {
            return;
        }

        EnsureLayout();
        if (e.KeyCode == Keys.Escape)
        {
            Capture = false;
            CancelDrag();
            e.Handled = true;
            return;
        }

        if (e.KeyCode is Keys.PageUp or Keys.PageDown)
        {
            ProcessNavigate(e.KeyCode == Keys.PageDown ? "next" : "previous");
            e.Handled = true;
            return;
        }

        if (FocusedOccurrence() is SchedulerAppointmentEventArgs item && _focusSlot is null)
        {
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                OnAppointmentClick(item);
                e.Handled = true;
                return;
            }

            if (e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down)
            {
                // Arrows leave the appointment for the slot it starts in.
                _focusSlot = new Slot { Start = item.Start, End = item.Start.AddMinutes(SlotMinutes), Resource = item.ResourceId, AllDay = item.Appointment.AllDay };
                _focusAppointment = null;
                Invalidate();
                e.Handled = true;
                return;
            }
        }

        Slot slot = _focusSlot ?? DefaultSlot();
        switch (e.KeyCode)
        {
            case Keys.Enter:
                ProcessSlotDoubleClick(slot.Start, slot.End, slot.Resource);
                break;
            case Keys.Insert:
                if (AllowCreate)
                {
                    ProcessCreate(slot.Start, slot.End, slot.Resource, slot.AllDay);
                }

                break;
            case Keys.Left:
            case Keys.Right:
            case Keys.Up:
            case Keys.Down:
                MoveFocusSlot(slot, e.KeyCode);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private Slot DefaultSlot()
    {
        bool allDay = View is SchedulerViewMode.Month or SchedulerViewMode.Agenda;
        DateTime start = RangeStart.AddHours(allDay ? 0 : StartHour);
        return new Slot { Start = start, End = allDay ? start.AddDays(1) : start.AddMinutes(SlotMinutes), AllDay = allDay, Resource = "" };
    }

    private void MoveFocusSlot(Slot slot, Keys key)
    {
        int sign = key is Keys.Left or Keys.Up ? -1 : 1;
        bool vertical = key is Keys.Up or Keys.Down;
        Slot next = slot;
        switch (View)
        {
            case SchedulerViewMode.Month:
                next.Start = slot.Start.AddDays(sign * (vertical ? 7 : 1));
                break;
            case SchedulerViewMode.Agenda:
                next.Start = slot.Start.AddDays(sign);
                break;
            case SchedulerViewMode.Timeline:
                if (vertical)
                {
                    List<string> ids = new[] { "" }.Concat(Resources.Select(r => r.Id)).ToList();
                    int index = Math.Clamp(ids.IndexOf(slot.Resource ?? "") + sign, 0, ids.Count - 1);
                    next.Resource = ids[index];
                }
                else
                {
                    next.Start = slot.Start.AddMinutes(sign * SlotMinutes);
                }

                break;
            default:
                next.Start = vertical ? slot.Start.AddMinutes(sign * SlotMinutes) : slot.Start.AddDays(sign);
                break;
        }

        next.End = slot.AllDay ? next.Start.AddDays(1) : next.Start.AddMinutes(SlotMinutes);
        bool inRange = next.Start >= RangeStart && next.Start < RangeEnd
            && (slot.AllDay || (next.Start.TimeOfDay >= TimeSpan.FromHours(StartHour) && next.Start.TimeOfDay < TimeSpan.FromHours(EndHour)));
        if (inRange)
        {
            _focusSlot = next;
            _focusAppointment = null;
            Point p = GetSlotPoint(next.Start, next.Resource ?? "");
            if (p != Point.Empty)
            {
                EnsureVisible(new Rectangle(ToContent(p).X - 5, ToContent(p).Y - SlotHeight, 10, SlotHeight * 2));
            }

            Invalidate();
        }
    }

    private void EnsureVisible(Rectangle content)
    {
        Rectangle viewport = Viewport;
        if (content.Top < _vScroll.Value)
        {
            _vScroll.Value = content.Top;
        }
        else if (content.Bottom > _vScroll.Value + viewport.Height)
        {
            _vScroll.Value = content.Bottom - viewport.Height;
        }
    }

    #endregion
}
