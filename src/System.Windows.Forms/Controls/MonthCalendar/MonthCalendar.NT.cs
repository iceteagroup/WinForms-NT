// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Globalization;

namespace System.Windows.Forms;

/// <summary>The views of the month calendar (MCMV_MONTH, MCMV_YEAR, MCMV_DECADE, MCMV_CENTURY).</summary>
internal enum NTCalendarView
{
    Month = 0,
    Year = 1,
    Decade = 2,
    Century = 3,
}

// The native MONTHCAL_CLASS control (SysMonthCal32, comctl32 v6 look): the displayed months (one calendar per month,
// as many as fit the window), the selection (MCS_MULTISELECT: a range of at most MaxSelectionCount days, by drag or
// Shift), the bold days (MCS_DAYSTATE: MCN_GETDAYSTATE when the display changes, MCM_SETDAYSTATE), today and its
// rectangle, the week numbers, the zoom views (title click: year, decade and century views; a cell zooms back in),
// the previous/next buttons (with auto-repeat), the keyboard and the theme colors ("Calendar.*" palette names).
// The notifications are reported as MonthCalendar.WndProc handled them: MCN_SELCHANGE (WmDateChanged), MCN_SELECT
// (WmDateSelected), MCN_GETDAYSTATE (WmDateBold) and MCN_VIEWCHANGE (WmCalViewChanged).
public partial class MonthCalendar
{
    private const int CalendarGap = 6; // InsertWidthSize/InsertHeightSize
    private const int MaxCalendars = 12;
    private const int ScrollRepeatDelay = 500;
    private const int ScrollRepeatInterval = 200;
    /// <summary>
    ///  The "Today:" label of the today button, in the user interface language <paramref name="culture"/> (comctl32
    ///  shows it localized): the localized "Today: {0}" resource string without its date.
    /// </summary>
    internal static string NTTodayLabel(CultureInfo culture)
        => string.Format(
            culture,
            SR.ResourceManager.GetString(nameof(SR.MonthCalendarTodayButtonAccessibleName), culture) ?? SR.MonthCalendarTodayButtonAccessibleName,
            string.Empty).TrimEnd();

    // Native state.
    private NTCalendarView _ntView = NTCalendarView.Month;
    private DateTime _ntAnchor = new(DateTime.Now.Year, DateTime.Now.Month, 1);
    private DateTime _ntCursor = DateTime.Now.Date;
    private DateTime _ntMin = DateTimePicker.MinimumDateTime;
    private DateTime _ntMax = DateTimePicker.MaximumDateTime;
    private DateTime? _ntTodaySet;
    private readonly Dictionary<int, uint> _ntDayStates = [];

    // Mouse.
    private bool _ntSelecting;
    private DateTime _ntSelectAnchor;
    private DateTime? _ntClickedTrailing;
    private int _ntScrollPressed; // -1 previous, 1 next
    private NTTimer? _ntScrollTimer;
    private NTHit _ntHot;
    private bool _ntMouseLeaveHooked;

    // Cached metrics and fonts.
    private NTMetricsCache? _ntMetrics;
    private Font? _ntBoldFont;
    private Font? _ntBoldFontSource;

    internal readonly record struct NTHit(HitArea Area, DateTime Date, int Calendar = -1, int Cell = -1);

    private sealed record NTMetricsCache(
        Font Font,
        bool WeekNumbers,
        int TextHeight,
        int CellWidth,
        int CellHeight,
        int TitleHeight,
        int DayOfWeekHeight,
        int PadX,
        int PadTop,
        int PadBottom,
        int CalendarWidth,
        int CalendarHeight,
        int TodayHeight,
        int WeekWidth);

    // ------------------------------------------------------------------------------------------------------------
    // Public members that wrapped window messages
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Not used: kept for source compatibility (the calendar is managed, see <c>MonthCalendar.NT.cs</c>).</summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams
    {
        get
        {
            // RightToLeftLayout: WS_EX_LAYOUTRTL (mirrored, see Control.IsMirrored).
            CreateParams cp = base.CreateParams;
            cp.ExStyle = NTApplyRightToLeftLayout(cp.ExStyle, RightToLeftLayout);
            return cp;
        }
    }

    /// <summary>Not used: kept for source compatibility (the calendar is managed, see <c>MonthCalendar.NT.cs</c>).</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

    protected override void CreateHandle() => base.CreateHandle();

    protected override AccessibleObject CreateAccessibilityInstance() => new NTMonthCalendarAccessibleObject(this);

    // ------------------------------------------------------------------------------------------------------------
    // State (MCM_*)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The current view (MCM_GETCURRENTVIEW).</summary>
    internal NTCalendarView NTView => _ntView;

    /// <summary>The first day of the first displayed month (or year, decade, century in the other views).</summary>
    internal DateTime NTFirstDisplayed => _ntAnchor;

    /// <summary>The keyboard focus date.</summary>
    internal DateTime NTCursor => _ntCursor;

    /// <summary>The number of calendars shown (as many as fit the window, at most 12).</summary>
    internal int NTCalendarCount
    {
        get
        {
            (int cols, int rows) = NTGrid;
            return cols * rows;
        }
    }

    /// <summary>
    ///  MCM_GETTODAY: the date set with MCM_SETTODAY, else a <see cref="TodayDate"/> set before the handle was created
    ///  (Windows Forms sends it with MCM_SETTODAY when the handle is created), else the system date.
    /// </summary>
    private DateTime NTToday => _ntTodaySet ?? (_todayDateSet ? _todaysDate : DateTime.Now.Date);

    /// <summary>MCM_SETTODAY (null: the system date).</summary>
    private void NTSetToday(DateTime? today)
    {
        _ntTodaySet = today?.Date;
        Invalidate();
    }

    /// <summary>MCM_SETRANGE.</summary>
    private bool NTSetRange(DateTime min, DateTime max)
    {
        if (min > max)
        {
            return false;
        }

        _ntMin = min;
        _ntMax = max;
        _ntAnchor = NTClampAnchor(_ntAnchor);
        _ntCursor = NTClampDate(_ntCursor);
        NTDisplayChanged();
        return true;
    }

    /// <summary>MCM_SETSELRANGE: the selection is <see cref="_selectionStart"/>/<see cref="_selectionEnd"/>; shows it.</summary>
    private void NTSetSelRange(DateTime lower, DateTime upper)
    {
        if (_ntCursor.Date < lower.Date || _ntCursor.Date > upper.Date)
        {
            _ntCursor = lower.Date;
        }

        NTEnsureMonthVisible(upper.Date);
        NTEnsureMonthVisible(lower.Date);
        Invalidate();
    }

    /// <summary>MCM_SETDAYSTATE: the bold days of the months from the month of <paramref name="start"/>.</summary>
    private void NTSetDayState(ReadOnlySpan<uint> states, DateTime start)
    {
        _ntDayStates.Clear();
        int first = NTMonthIndex(start);
        for (int i = 0; i < states.Length; i++)
        {
            _ntDayStates[first + i] = states[i];
        }

        Invalidate();
    }

    /// <summary>MCN_GETDAYSTATE: asks the bold days of the months that are displayed (fully or partially).</summary>
    private void NTRequestDayStates()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        SelectionRange range = NTGetMonthRange(visible: false);
        int count = NTMonthIndex(range.End) - NTMonthIndex(range.Start) + 1;
        if (count <= 0 || count > 400)
        {
            return;
        }

        int[] states = new int[count];
        WmDateBold(states);
        _ntDayStates.Clear();
        int first = NTMonthIndex(range.Start);
        for (int i = 0; i < count; i++)
        {
            _ntDayStates[first + i] = (uint)states[i];
        }

        UpdateDisplayRange();
    }

    private static int NTMonthIndex(DateTime date) => date.Year * 12 + date.Month - 1;

    internal bool NTIsBold(DateTime date)
        => _ntDayStates.TryGetValue(NTMonthIndex(date), out uint state) && (state & (1u << (date.Day - 1))) != 0;

    /// <summary>MCM_GETMONTHRANGE: GMR_VISIBLE (the displayed months) or GMR_DAYSTATE (with the trailing days).</summary>
    private SelectionRange NTGetMonthRange(bool visible)
    {
        int count = Math.Max(1, NTCalendarCount);
        DateTime start;
        DateTime end;
        switch (_ntView)
        {
            case NTCalendarView.Month:
                start = _ntAnchor;
                end = NTAddMonths(_ntAnchor, count).AddDays(-1);
                if (!visible)
                {
                    start = NTFirstCell(_ntAnchor);
                    end = NTFirstCell(NTAddMonths(_ntAnchor, count - 1)).AddDays(41);
                }

                break;
            default:
                int years = NTUnitYears * count;
                start = _ntAnchor;
                end = new DateTime(Math.Min(9999, _ntAnchor.Year + years - 1), 12, 31);
                break;
        }

        return new SelectionRange { Start = start, End = end };
    }

    private void NTInvalidateCalendar()
    {
        _ntMetrics = null;
        NTDisplayChanged();
    }

    /// <summary>The display changed: asks the day states again (MCN_GETDAYSTATE) and repaints.</summary>
    private void NTDisplayChanged()
    {
        if (IsHandleCreated && _ntView == NTCalendarView.Month)
        {
            NTRequestDayStates();
        }
        else if (IsHandleCreated)
        {
            UpdateDisplayRange();
        }

        Invalidate();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Dates
    // ------------------------------------------------------------------------------------------------------------

    private DayOfWeek NTFirstDayOfWeek
        => _firstDayOfWeek == Day.Default
            ? CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek
            : (DayOfWeek)(((int)_firstDayOfWeek + 1) % 7);

    private static DateTime NTAddMonths(DateTime date, int months)
    {
        int index = NTMonthIndex(date) + months;
        index = Math.Clamp(index, NTMonthIndex(DateTime.MinValue), NTMonthIndex(DateTime.MaxValue));
        int year = index / 12;
        int month = index % 12 + 1;
        return new DateTime(year, month, Math.Min(date.Day, DateTime.DaysInMonth(year, month)));
    }

    private static DateTime NTAddYears(DateTime date, int years)
    {
        int year = Math.Clamp(date.Year + years, 1, 9999);
        return new DateTime(year, date.Month, Math.Min(date.Day, DateTime.DaysInMonth(year, date.Month)));
    }

    /// <summary>The first cell of a month grid: the first week starts before the 1st (a whole week when on the first day).</summary>
    private DateTime NTFirstCell(DateTime month)
    {
        DateTime first = new(month.Year, month.Month, 1);
        int offset = ((int)first.DayOfWeek - (int)NTFirstDayOfWeek + 7) % 7;
        if (offset == 0)
        {
            offset = 7;
        }

        return first.Ticks >= TimeSpan.TicksPerDay * offset ? first.AddDays(-offset) : first;
    }

    private bool NTInRange(DateTime date) => date.Date >= _ntMin.Date && date.Date <= _ntMax.Date;

    private DateTime NTClampDate(DateTime date)
        => date.Date < _ntMin.Date ? _ntMin.Date : date.Date > _ntMax.Date ? _ntMax.Date : date.Date;

    /// <summary>The number of years of a calendar in the current view (0 for the month view).</summary>
    private int NTUnitYears => _ntView switch
    {
        NTCalendarView.Year => 1,
        NTCalendarView.Decade => 10,
        NTCalendarView.Century => 100,
        _ => 0,
    };

    /// <summary>The start of the unit (month, year, decade, century) of a date in a view.</summary>
    private static DateTime NTUnitStart(DateTime date, NTCalendarView view) => view switch
    {
        NTCalendarView.Year => new DateTime(date.Year, 1, 1),
        NTCalendarView.Decade => new DateTime(Math.Max(1, date.Year - date.Year % 10), 1, 1),
        NTCalendarView.Century => new DateTime(Math.Max(1, date.Year - date.Year % 100), 1, 1),
        _ => new DateTime(date.Year, date.Month, 1),
    };

    /// <summary>The unit shown by a calendar.</summary>
    private DateTime NTCalendarUnit(int calendar) => _ntView switch
    {
        NTCalendarView.Month => NTAddMonths(_ntAnchor, calendar),
        _ => NTAddYears(_ntAnchor, NTUnitYears * calendar),
    };

    /// <summary>Keeps the displayed units inside the range (the buttons do not scroll past MinDate/MaxDate).</summary>
    private DateTime NTClampAnchor(DateTime anchor)
    {
        anchor = NTUnitStart(anchor, _ntView);
        int count = Math.Max(1, NTCalendarCount);
        DateTime minUnit = NTUnitStart(_ntMin, _ntView);
        DateTime maxUnit = NTUnitStart(_ntMax, _ntView);
        DateTime lastAllowedFirst = _ntView == NTCalendarView.Month
            ? NTAddMonths(maxUnit, -(count - 1))
            : NTAddYears(maxUnit, -NTUnitYears * (count - 1));
        if (anchor > lastAllowedFirst)
        {
            anchor = lastAllowedFirst;
        }

        if (anchor < minUnit)
        {
            anchor = minUnit;
        }

        return anchor;
    }

    /// <summary>Scrolls the month view so that the month of a date is displayed.</summary>
    private void NTEnsureMonthVisible(DateTime date)
    {
        if (_ntView != NTCalendarView.Month)
        {
            return;
        }

        int count = Math.Max(1, NTCalendarCount);
        int index = NTMonthIndex(date) - NTMonthIndex(_ntAnchor);
        DateTime anchor = _ntAnchor;
        if (index < 0)
        {
            anchor = new DateTime(date.Year, date.Month, 1);
        }
        else if (index >= count)
        {
            anchor = NTAddMonths(new DateTime(date.Year, date.Month, 1), -(count - 1));
        }

        anchor = NTClampAnchor(anchor);
        if (anchor != _ntAnchor)
        {
            _ntAnchor = anchor;
            NTDisplayChanged();
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Metrics and layout
    // ------------------------------------------------------------------------------------------------------------

    private static TextFormatFlags NTTextFlags => TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    /// <summary>GetTextExtentPoint32: the text width and the font's text metric height.</summary>
    private Size NTTextExtent(string text)
        => new(TextRenderer.MeasureText(text, Font, new Size(int.MaxValue, int.MaxValue), NTTextFlags).Width, ListBox.NTGetTextMetricHeight(Font));

    private NTMetricsCache NTMetrics
    {
        get
        {
            if (_ntMetrics is { } m && ReferenceEquals(m.Font, Font) && m.WeekNumbers == _showWeekNumbers)
            {
                return m;
            }

            Font font = Font;
            int textHeight = ListBox.NTGetTextMetricHeight(font);
            DateTimeFormatInfo format = CultureInfo.CurrentCulture.DateTimeFormat;
            int widest = TextRenderer.MeasureText("00", font, new Size(int.MaxValue, int.MaxValue), NTTextFlags).Width;
            foreach (string name in format.ShortestDayNames)
            {
                widest = Math.Max(widest, TextRenderer.MeasureText(name, font, new Size(int.MaxValue, int.MaxValue), NTTextFlags).Width);
            }

            int cellWidth = Math.Max(widest + 12, textHeight * 2 + 1);
            int cellHeight = textHeight + 3;
            int titleHeight = textHeight + 10;
            int dayOfWeekHeight = textHeight + 4;
            int padX = 6;
            int padTop = 2;
            int padBottom = 4;
            int weekWidth = _showWeekNumbers ? cellWidth : 0;
            int calendarWidth = 2 * padX + weekWidth + 7 * cellWidth;
            int calendarHeight = padTop + titleHeight + dayOfWeekHeight + 6 * cellHeight + padBottom;
            int todayHeight = textHeight + 4;
            _ntMetrics = new NTMetricsCache(font, _showWeekNumbers, textHeight, cellWidth, cellHeight, titleHeight, dayOfWeekHeight,
                padX, padTop, padBottom, calendarWidth, calendarHeight, todayHeight, weekWidth);
            return _ntMetrics;
        }
    }

    /// <summary>MCM_GETMINREQRECT: one calendar, with the today line unless MCS_NOTODAY.</summary>
    private Size NTGetMinReqRect()
    {
        NTMetricsCache m = NTMetrics;
        return new Size(m.CalendarWidth, m.CalendarHeight + (_showToday ? m.TodayHeight : 0));
    }

    private string NTTodayText => $"{NTTodayLabel(CultureInfo.CurrentUICulture)} {NTToday.ToString("d", CultureInfo.CurrentCulture)}";

    /// <summary>MCM_GETMAXTODAYWIDTH.</summary>
    private int NTMaxTodayWidth => NTTextExtent(NTTodayText).Width + 2 * NTMetrics.PadX;

    /// <summary>The number of calendar columns and rows that fit the window.</summary>
    private (int Cols, int Rows) NTGrid
    {
        get
        {
            NTMetricsCache m = NTMetrics;
            Size client = ClientSize;
            int todayHeight = _showToday ? m.TodayHeight : 0;
            int cols = Math.Max(1, (client.Width + CalendarGap) / (m.CalendarWidth + CalendarGap));
            int rows = Math.Max(1, (client.Height - todayHeight + CalendarGap) / (m.CalendarHeight + CalendarGap));
            while (cols * rows > MaxCalendars)
            {
                if (cols > rows)
                {
                    cols--;
                }
                else
                {
                    rows--;
                }
            }

            return (cols, rows);
        }
    }

    /// <summary>The origin of the calendar grid (the calendars are centered in the window).</summary>
    private Point NTGridOrigin
    {
        get
        {
            NTMetricsCache m = NTMetrics;
            (int cols, int rows) = NTGrid;
            int width = cols * m.CalendarWidth + (cols - 1) * CalendarGap;
            int height = rows * m.CalendarHeight + (rows - 1) * CalendarGap + (_showToday ? m.TodayHeight : 0);
            Size client = ClientSize;
            return new Point(Math.Max(0, (client.Width - width) / 2), Math.Max(0, (client.Height - height) / 2));
        }
    }

    internal Rectangle NTCalendarBounds(int calendar)
    {
        NTMetricsCache m = NTMetrics;
        (int cols, _) = NTGrid;
        Point origin = NTGridOrigin;
        int col = calendar % cols;
        int row = calendar / cols;
        return new Rectangle(
            origin.X + col * (m.CalendarWidth + CalendarGap),
            origin.Y + row * (m.CalendarHeight + CalendarGap),
            m.CalendarWidth,
            m.CalendarHeight);
    }

    internal Rectangle NTTitleBounds(int calendar)
    {
        NTMetricsCache m = NTMetrics;
        Rectangle r = NTCalendarBounds(calendar);
        return new Rectangle(r.X + m.PadX, r.Y + m.PadTop, r.Width - 2 * m.PadX, m.TitleHeight);
    }

    /// <summary>The previous (-1) or next (1) button.</summary>
    internal Rectangle NTButtonBounds(int direction)
    {
        (int cols, _) = NTGrid;
        Rectangle title = NTTitleBounds(direction < 0 ? 0 : cols - 1);
        int size = title.Height - 4;
        return direction < 0
            ? new Rectangle(title.X, title.Y + 2, size, size)
            : new Rectangle(title.Right - size, title.Y + 2, size, size);
    }

    private Rectangle NTBodyBounds(int calendar)
    {
        NTMetricsCache m = NTMetrics;
        Rectangle title = NTTitleBounds(calendar);
        return new Rectangle(title.X, title.Bottom, title.Width, m.DayOfWeekHeight + 6 * m.CellHeight);
    }

    /// <summary>A day cell (0..41) of a month calendar, or a cell (0..11) of the other views.</summary>
    internal Rectangle NTCellBounds(int calendar, int cell)
    {
        NTMetricsCache m = NTMetrics;
        Rectangle body = NTBodyBounds(calendar);
        if (_ntView == NTCalendarView.Month)
        {
            return new Rectangle(
                body.X + m.WeekWidth + cell % 7 * m.CellWidth,
                body.Y + m.DayOfWeekHeight + cell / 7 * m.CellHeight,
                m.CellWidth,
                m.CellHeight);
        }

        int width = body.Width / 4;
        int height = body.Height / 3;
        return new Rectangle(body.X + cell % 4 * width, body.Y + cell / 4 * height, width, height);
    }

    internal Rectangle NTTodayBounds
    {
        get
        {
            if (!_showToday)
            {
                return Rectangle.Empty;
            }

            NTMetricsCache m = NTMetrics;
            (_, int rows) = NTGrid;
            Rectangle last = NTCalendarBounds((rows - 1) * NTGrid.Cols);
            Size text = NTTextExtent(NTTodayText);
            return new Rectangle(last.X + m.PadX, last.Bottom, text.Width + 4, m.TodayHeight);
        }
    }

    /// <summary>Whether a day cell of a calendar is shown (trailing days only before the first and after the last month).</summary>
    private bool NTDayCellShown(int calendar, DateTime date, DateTime month)
    {
        if (date.Month == month.Month && date.Year == month.Year)
        {
            return true;
        }

        return date < month ? calendar == 0 : calendar == NTCalendarCount - 1;
    }

    /// <summary>The value of a cell of the year (month), decade (year) or century (decade) views.</summary>
    private DateTime NTViewCellDate(DateTime unit, int cell) => _ntView switch
    {
        NTCalendarView.Year => new DateTime(unit.Year, cell + 1, 1),
        NTCalendarView.Decade => new DateTime(Math.Clamp(unit.Year - 1 + cell, 1, 9999), 1, 1),
        _ => new DateTime(Math.Clamp(unit.Year - 10 + cell * 10, 1, 9999), 1, 1),
    };

    // ------------------------------------------------------------------------------------------------------------
    // Hit testing (MCM_HITTEST)
    // ------------------------------------------------------------------------------------------------------------

    internal NTHit NTHitTest(Point p)
    {
        if (!ClientRectangle.Contains(p))
        {
            return new NTHit(HitArea.Nowhere, default);
        }

        if (_showToday && NTTodayBounds.Contains(p))
        {
            return new NTHit(HitArea.TodayLink, NTToday);
        }

        if (NTButtonBounds(-1).Contains(p))
        {
            return new NTHit(HitArea.PrevMonthButton, default);
        }

        if (NTButtonBounds(1).Contains(p))
        {
            return new NTHit(HitArea.NextMonthButton, default);
        }

        NTMetricsCache m = NTMetrics;
        int count = NTCalendarCount;
        for (int calendar = 0; calendar < count; calendar++)
        {
            Rectangle bounds = NTCalendarBounds(calendar);
            if (!bounds.Contains(p))
            {
                continue;
            }

            DateTime unit = NTCalendarUnit(calendar);
            Rectangle title = NTTitleBounds(calendar);
            if (title.Contains(p))
            {
                Rectangle text = NTTitleTextBounds(calendar);
                if (!text.Contains(p))
                {
                    return new NTHit(HitArea.TitleBackground, unit, calendar);
                }

                // The month name, then the year.
                if (_ntView == NTCalendarView.Month)
                {
                    int monthWidth = NTTextExtent(unit.ToString("MMMM", CultureInfo.CurrentCulture)).Width;
                    return new NTHit(p.X < text.X + monthWidth ? HitArea.TitleMonth : HitArea.TitleYear, unit, calendar);
                }

                return new NTHit(HitArea.TitleYear, unit, calendar);
            }

            Rectangle body = NTBodyBounds(calendar);
            if (_ntView == NTCalendarView.Month)
            {
                if (p.Y < body.Y + m.DayOfWeekHeight && p.Y >= body.Y)
                {
                    return new NTHit(HitArea.DayOfWeek, unit, calendar);
                }

                DateTime first = NTFirstCell(unit);
                for (int cell = 0; cell < 42; cell++)
                {
                    Rectangle r = NTCellBounds(calendar, cell);
                    if (m.WeekWidth > 0 && cell % 7 == 0 && new Rectangle(r.X - m.WeekWidth, r.Y, m.WeekWidth, r.Height).Contains(p))
                    {
                        return new NTHit(HitArea.WeekNumbers, first.AddDays(cell), calendar, cell);
                    }

                    if (r.Contains(p))
                    {
                        DateTime date = first.AddDays(cell);
                        if (!NTDayCellShown(calendar, date, unit))
                        {
                            return new NTHit(HitArea.CalendarBackground, default, calendar);
                        }

                        HitArea area = date < unit ? HitArea.PrevMonthDate
                            : date.Month != unit.Month ? HitArea.NextMonthDate
                            : HitArea.Date;
                        return new NTHit(area, date, calendar, cell);
                    }
                }
            }
            else
            {
                for (int cell = 0; cell < 12; cell++)
                {
                    if (NTCellBounds(calendar, cell).Contains(p))
                    {
                        return new NTHit(HitArea.Date, NTViewCellDate(unit, cell), calendar, cell);
                    }
                }
            }

            return new NTHit(HitArea.CalendarBackground, default, calendar);
        }

        return new NTHit(HitArea.Nowhere, default);
    }

    private string NTTitleText(DateTime unit) => _ntView switch
    {
        NTCalendarView.Month => unit.ToString(CultureInfo.CurrentCulture.DateTimeFormat.YearMonthPattern, CultureInfo.CurrentCulture),
        NTCalendarView.Year => unit.Year.ToString(CultureInfo.CurrentCulture),
        NTCalendarView.Decade => $"{unit.Year}-{unit.Year + 9}",
        _ => $"{unit.Year}-{unit.Year + 99}",
    };

    private Rectangle NTTitleTextBounds(int calendar)
    {
        Rectangle title = NTTitleBounds(calendar);
        Size text = NTTextExtent(NTTitleText(NTCalendarUnit(calendar)));
        return new Rectangle(title.X + (title.Width - text.Width) / 2 - 3, title.Y + (title.Height - text.Height) / 2 - 1, text.Width + 6, text.Height + 2);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Painting
    // ------------------------------------------------------------------------------------------------------------

    private Color NTBackColor => ShouldSerializeBackColor() ? BackColor : NTTheme.Get("Calendar.Back");

    private Color NTTextColor => ShouldSerializeForeColor() ? ForeColor : NTTheme.Get("Calendar.Text");

    private Font NTBoldFont
    {
        get
        {
            if (_ntBoldFont is null || !ReferenceEquals(_ntBoldFontSource, Font))
            {
                _ntBoldFont?.Dispose();
                _ntBoldFontSource = Font;
                _ntBoldFont = new Font(Font, FontStyle.Bold);
            }

            return _ntBoldFont;
        }
    }

    internal override bool NTPaintNativeClient(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Rectangle client = ClientRectangle;
        Color back = NTBackColor;

        // The theme may draw the calendar as a part of its own (a card); not over a color of the application, and not in
        // the dropdown of a DateTimePicker, which is a window.
        bool styled = !ShouldSerializeBackColor() && ParentInternal is not null && NTVisualStyles.IsStyled(NTThemeClass, NTPartBackground);
        if (styled)
        {
            g.FillRectangle(NTThemeBrushes.Brush(ParentInternal!.BackColor), client);
            NTVisualStyles.DrawBackground(g, NTThemeClass, NTPartBackground, 0, client);
            NTSetPaintedHalo(NTThemeClass, NTPartBackground, 0, client);
        }
        else
        {
            g.FillRectangle(NTThemeBrushes.Brush(back), client);
        }

        int count = NTCalendarCount;
        for (int calendar = 0; calendar < count; calendar++)
        {
            Rectangle bounds = NTCalendarBounds(calendar);
            if (!bounds.IntersectsWith(e.ClipRectangle))
            {
                continue;
            }

            NTPaintTitle(g, calendar);
            if (_ntView == NTCalendarView.Month)
            {
                NTPaintMonth(g, calendar);
            }
            else
            {
                NTPaintViewCells(g, calendar);
            }
        }

        NTPaintButton(g, -1);
        NTPaintButton(g, 1);

        if (_showToday)
        {
            Rectangle today = NTTodayBounds;
            bool hot = _ntHot.Area == HitArea.TodayLink;
            Color color = hot ? NTTheme.Get("Calendar.TitleHotText") : NTTextColor;
            TextRenderer.DrawText(g, NTTodayText, Font, today, color, NTTextFlags | TextFormatFlags.VerticalCenter);
        }

        // The window border (the comctl32 v6 calendar draws a thin frame).
        if (!styled)
        {
            using Pen pen = new(NTTheme.Get("Calendar.Border"));
            g.DrawRectangle(pen, client.X, client.Y, client.Width - 1, client.Height - 1);
        }

        return true;
    }

    // The visual style of the native calendar (vssym32.h).
    private const string NTThemeClass = "MONTHCAL";
    private const int NTPartBackground = 1;   // MC_BACKGROUND
    private const int NTPartCell = 5;         // MC_GRIDCELLBACKGROUND and its states MCGCB_*
    private const int NTCellSelected = 1;
    private const int NTCellHot = 2;
    private const int NTCellToday = 5;

    /// <summary>
    ///  Fills a selected or hot day, month or year: with the part of the theme when it has one, else with
    ///  <paramref name="color"/>. Selected days next to each other are one shape.
    /// </summary>
    private static void NTFillCell(Graphics g, int state, string color, Rectangle r, bool joinsLeft = false, bool joinsRight = false)
    {
        if (NTVisualStyles.IsStyled(NTThemeClass, NTPartCell, state))
        {
            NTVisualStyles.DrawCellOfRow(g, NTThemeClass, NTPartCell, state, r, joinsLeft, joinsRight);
        }
        else
        {
            g.FillRectangle(NTThemeBrushes.Brush(NTTheme.Get(color)), r);
        }
    }

    private static void NTPaintTodayBox(Graphics g, Rectangle r)
    {
        if (NTVisualStyles.IsStyled(NTThemeClass, NTPartCell, NTCellToday))
        {
            NTVisualStyles.DrawBackground(g, NTThemeClass, NTPartCell, NTCellToday, r);
            return;
        }

        using Pen pen = new(NTTheme.Get("Calendar.TodayBorder"));
        g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
    }

    private void NTPaintTitle(Graphics g, int calendar)
    {
        Rectangle title = NTTitleBounds(calendar);
        bool customTitle = ShouldSerializeTitleBackColor() || ShouldSerializeTitleForeColor();
        Color titleBack = customTitle ? _titleBackColor : NTTheme.Get("Calendar.TitleBack");
        if (titleBack != NTBackColor)
        {
            g.FillRectangle(NTThemeBrushes.Brush(titleBack), title);
        }

        bool hot = (_ntHot.Area is HitArea.TitleMonth or HitArea.TitleYear) && _ntHot.Calendar == calendar && _ntView != NTCalendarView.Century;
        Rectangle textBounds = NTTitleTextBounds(calendar);
        if (hot)
        {
            NTFillCell(g, NTCellHot, "Calendar.HotBack", textBounds);
        }

        Color color = customTitle ? _titleForeColor : hot ? NTTheme.Get("Calendar.TitleHotText") : NTTheme.Get("Calendar.TitleText");
        TextRenderer.DrawText(g, NTTitleText(NTCalendarUnit(calendar)), Font, title, color,
            NTTextFlags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private void NTPaintButton(Graphics g, int direction)
    {
        Rectangle r = NTButtonBounds(direction);
        bool enabled = Enabled && NTCanScroll(direction);
        bool hot = (direction < 0 ? HitArea.PrevMonthButton : HitArea.NextMonthButton) == _ntHot.Area;
        if (enabled && (hot || _ntScrollPressed == direction))
        {
            NTFillCell(g, NTCellHot, _ntScrollPressed == direction ? "Calendar.PressedBack" : "Calendar.HotBack", r);
        }

        Color color = !enabled ? NTTheme.Get(KnownColor.GrayText) : hot ? NTTheme.Get("Calendar.TitleHotText") : NTTheme.Get("Calendar.Arrow");
        Point middle = new(r.X + (r.Width / 2), r.Y + (r.Height / 2));
        if (NTStockGlyphs.DrawArrow(g, NTStockGlyph.CalendarArrow, direction < 0 ? ArrowDirection.Left : ArrowDirection.Right, middle, ref color, enabled))
        {
            return;
        }

        int size = 8;
        Rectangle box = new(r.X + (r.Width - size) / 2, r.Y + (r.Height - size) / 2, size, size);
        NTThemePainter.DrawGlyph(g, direction < 0 ? NTGlyph.ArrowLeft : NTGlyph.ArrowRight, box, color);
    }

    private void NTPaintMonth(Graphics g, int calendar)
    {
        NTMetricsCache m = NTMetrics;
        DateTime unit = NTCalendarUnit(calendar);
        Rectangle body = NTBodyBounds(calendar);
        DateTimeFormatInfo format = CultureInfo.CurrentCulture.DateTimeFormat;
        Color text = NTTextColor;
        Color trailing = ShouldSerializeTrailingForeColor() ? _trailingForeColor : NTTheme.Get("Calendar.TrailingText");
        Color gray = NTTheme.Get(KnownColor.GrayText);
        TextFormatFlags center = NTTextFlags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;

        // The day names and the line below them.
        Color dayNames = NTTheme.Get("Calendar.DayOfWeekText");
        int firstDay = (int)NTFirstDayOfWeek;
        for (int i = 0; i < 7; i++)
        {
            Rectangle cell = new(body.X + m.WeekWidth + i * m.CellWidth, body.Y, m.CellWidth, m.DayOfWeekHeight - 1);
            TextRenderer.DrawText(g, format.ShortestDayNames[(firstDay + i) % 7], Font, cell, dayNames, center);
        }

        Color separator = NTTheme.Get("Calendar.Separator");
        g.FillRectangle(NTThemeBrushes.Brush(separator), body.X + m.WeekWidth, body.Y + m.DayOfWeekHeight - 2, 7 * m.CellWidth, 1);

        DateTime first = NTFirstCell(unit);
        DateTime today = NTToday;
        DateTime selStart = _selectionStart.Date;
        DateTime selEnd = _selectionEnd.Date;
        for (int cell = 0; cell < 42; cell++)
        {
            DateTime date = first.AddDays(cell);
            Rectangle r = NTCellBounds(calendar, cell);

            // Week numbers.
            if (m.WeekWidth > 0 && cell % 7 == 0)
            {
                DateTime reference = date.AddDays(3);
                int week = CultureInfo.CurrentCulture.Calendar.GetWeekOfYear(reference, format.CalendarWeekRule, NTFirstDayOfWeek);
                Rectangle weekCell = new(r.X - m.WeekWidth, r.Y, m.WeekWidth - 4, r.Height);
                TextRenderer.DrawText(g, week.ToString(CultureInfo.CurrentCulture), Font, weekCell,
                    NTTheme.Get("Calendar.WeekNumberText"), center);
            }

            if (!NTDayCellShown(calendar, date, unit))
            {
                continue;
            }

            bool inMonth = date.Month == unit.Month && date.Year == unit.Year;
            bool selected = date >= selStart && date <= selEnd;
            bool hot = _ntHot.Calendar == calendar && _ntHot.Cell == cell && _ntHot.Area is HitArea.Date or HitArea.PrevMonthDate or HitArea.NextMonthDate;
            if (selected)
            {
                bool joinsLeft = cell % 7 > 0 && date > selStart && NTDayCellShown(calendar, date.AddDays(-1), unit);
                bool joinsRight = cell % 7 < 6 && date < selEnd && NTDayCellShown(calendar, date.AddDays(1), unit);
                NTFillCell(g, NTCellSelected, "Calendar.SelectedBack", r, joinsLeft, joinsRight);
            }
            else if (hot && Enabled)
            {
                NTFillCell(g, NTCellHot, "Calendar.HotBack", r);
            }

            if (date == today && _showTodayCircle)
            {
                Rectangle box = new(r.X + 1, r.Y, r.Width - 2, r.Height);
                NTPaintTodayBox(g, box);
            }

            Color color = !Enabled || !NTInRange(date) ? gray
                : !inMonth ? trailing
                : selected ? NTTheme.Get("Calendar.SelectedText")
                : text;
            if (selected && ShouldSerializeForeColor() && inMonth)
            {
                color = text;
            }

            Font font = NTIsBold(date) ? NTBoldFont : Font;
            TextRenderer.DrawText(g, date.Day.ToString(CultureInfo.CurrentCulture), font, r, color, center);
        }

        // The focus rectangle on the keyboard cursor.
        if (Focused && ShowFocusCues)
        {
            int index = (int)(_ntCursor.Date - first).TotalDays;
            if (index >= 0 && index < 42 && NTDayCellShown(calendar, _ntCursor.Date, unit) && _ntCursor.Month == unit.Month)
            {
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(NTCellBounds(calendar, index), -2, -2));
            }
        }
    }

    private void NTPaintViewCells(Graphics g, int calendar)
    {
        DateTime unit = NTCalendarUnit(calendar);
        DateTimeFormatInfo format = CultureInfo.CurrentCulture.DateTimeFormat;
        TextFormatFlags center = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter
            | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak;
        DateTime today = NTToday;
        Color text = NTTextColor;
        Color trailing = ShouldSerializeTrailingForeColor() ? _trailingForeColor : NTTheme.Get("Calendar.TrailingText");
        Color gray = NTTheme.Get(KnownColor.GrayText);
        for (int cell = 0; cell < 12; cell++)
        {
            DateTime value = NTViewCellDate(unit, cell);
            Rectangle r = Rectangle.Inflate(NTCellBounds(calendar, cell), -2, -2);
            (string label, bool current, bool selected, bool outside, bool inRange) = _ntView switch
            {
                NTCalendarView.Year => (
                    format.AbbreviatedMonthNames[cell],
                    today.Year == value.Year && today.Month == value.Month,
                    _selectionStart.Year == value.Year && _selectionStart.Month == value.Month,
                    false,
                    NTMonthIndex(value) >= NTMonthIndex(_ntMin) && NTMonthIndex(value) <= NTMonthIndex(_ntMax)),
                NTCalendarView.Decade => (
                    value.Year.ToString(CultureInfo.CurrentCulture),
                    today.Year == value.Year,
                    _selectionStart.Year == value.Year,
                    cell == 0 || cell == 11,
                    value.Year >= _ntMin.Year && value.Year <= _ntMax.Year),
                _ => (
                    $"{value.Year}-\n{value.Year + 9}",
                    today.Year / 10 == value.Year / 10,
                    _selectionStart.Year / 10 == value.Year / 10,
                    cell == 0 || cell == 11,
                    value.Year + 9 >= _ntMin.Year && value.Year <= _ntMax.Year),
            };

            bool hot = _ntHot.Calendar == calendar && _ntHot.Cell == cell && _ntHot.Area == HitArea.Date;
            if (selected)
            {
                NTFillCell(g, NTCellSelected, "Calendar.SelectedBack", r);
            }
            else if (hot && Enabled)
            {
                NTFillCell(g, NTCellHot, "Calendar.HotBack", r);
            }

            if (current)
            {
                NTPaintTodayBox(g, r);
            }

            Color color = !Enabled || !inRange ? gray : outside ? trailing : selected ? NTTheme.Get("Calendar.SelectedText") : text;
            TextRenderer.DrawText(g, label, Font, r, color, center);

            if (Focused && ShowFocusCues && NTCursorCell(calendar) == cell)
            {
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(r, -2, -2));
            }
        }
    }

    /// <summary>The cell of the keyboard cursor in a calendar of the year/decade/century views, or -1.</summary>
    private int NTCursorCell(int calendar)
    {
        DateTime unit = NTCalendarUnit(calendar);
        for (int cell = 0; cell < 12; cell++)
        {
            DateTime value = NTViewCellDate(unit, cell);
            bool match = _ntView switch
            {
                NTCalendarView.Year => value.Year == _ntCursor.Year && value.Month == _ntCursor.Month,
                NTCalendarView.Decade => value.Year == _ntCursor.Year && cell is > 0 and < 11,
                _ => value.Year / 10 == _ntCursor.Year / 10 && cell is > 0 and < 11,
            };

            if (match)
            {
                return cell;
            }
        }

        return -1;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Scrolling, views and selection (the user's actions and their notifications)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Whether the previous (-1) or next (1) button can scroll.</summary>
    private bool NTCanScroll(int direction)
    {
        DateTime target = NTScrollTarget(direction);
        return target != _ntAnchor;
    }

    /// <summary>The scroll step in units (months for the month view): ScrollChange, or the number of calendars.</summary>
    private int NTScrollStep => _ntView == NTCalendarView.Month && _scrollChange > 0 ? _scrollChange : Math.Max(1, NTCalendarCount);

    private DateTime NTScrollTarget(int direction)
    {
        int step = NTScrollStep * direction;
        DateTime target = _ntView == NTCalendarView.Month
            ? NTAddMonths(_ntAnchor, step)
            : NTAddYears(_ntAnchor, NTUnitYears * step);
        return NTClampAnchor(target);
    }

    /// <summary>The previous/next buttons (and PageUp/PageDown): scrolls the display; in the month view the selection moves too.</summary>
    internal void NTScroll(int direction)
    {
        DateTime target = NTScrollTarget(direction);
        if (target == _ntAnchor)
        {
            return;
        }

        int months = NTMonthIndex(target) - NTMonthIndex(_ntAnchor);
        _ntAnchor = target;
        if (_ntView == NTCalendarView.Month)
        {
            // comctl32 moves the selection by the scrolled months (MCN_SELCHANGE).
            DateTime start = NTClampDate(NTAddMonths(_selectionStart.Date, months));
            DateTime end = NTClampDate(NTAddMonths(_selectionEnd.Date, months));
            _ntCursor = NTClampDate(NTAddMonths(_ntCursor, months));
            NTDisplayChanged();
            NTNotifySelChange(start, end);
        }
        else
        {
            NTDisplayChanged();
        }
    }

    /// <summary>MCN_SELCHANGE when the selection changed.</summary>
    private void NTNotifySelChange(DateTime start, DateTime end)
    {
        if (start.Date != _selectionStart.Date || end.Date != _selectionEnd.Date)
        {
            WmDateChanged(start.Date, end.Date);
        }

        Invalidate();
    }

    /// <summary>MCN_SELECT.</summary>
    private void NTNotifySelect() => WmDateSelected(_selectionStart, _selectionEnd);

    /// <summary>The selection a user action asks: the range from the anchor to a date, at most MaxSelectionCount days.</summary>
    private (DateTime Start, DateTime End) NTRangeTo(DateTime anchor, DateTime date)
    {
        int max = Math.Max(1, _maxSelectionCount);
        if (date >= anchor)
        {
            DateTime end = date;
            if ((end - anchor).Days >= max)
            {
                end = anchor.AddDays(max - 1);
            }

            return (anchor, NTClampDate(end));
        }
        else
        {
            DateTime start = date;
            if ((anchor - start).Days >= max)
            {
                start = anchor.AddDays(1 - max);
            }

            return (NTClampDate(start), anchor);
        }
    }

    /// <summary>Changes the view (MCN_VIEWCHANGE), keeping a date displayed.</summary>
    internal void NTSetView(NTCalendarView view, DateTime show)
    {
        if (view == _ntView)
        {
            return;
        }

        NTCalendarView old = _ntView;
        _ntView = view;
        _ntAnchor = NTClampAnchor(NTUnitStart(show, view));
        _ntCursor = view == NTCalendarView.Month ? _ntCursor : NTClampDate(show);
        WmCalViewChanged(old, view);
        NTDisplayChanged();
    }

    /// <summary>The title click: the next wider view.</summary>
    private void NTZoomOut(int calendar)
    {
        if (_ntView == NTCalendarView.Century)
        {
            return;
        }

        DateTime show = _ntView == NTCalendarView.Month
            ? (NTMonthIndex(_selectionStart) - NTMonthIndex(_ntAnchor) is int i && i >= 0 && i < NTCalendarCount ? _selectionStart.Date : NTCalendarUnit(calendar))
            : NTCalendarUnit(calendar);
        _ntCursor = NTClampDate(show);
        NTSetView(_ntView + 1, show);
    }

    /// <summary>A cell of the year/decade/century views: the next narrower view on that value.</summary>
    private void NTZoomIn(DateTime value)
    {
        switch (_ntView)
        {
            case NTCalendarView.Year:
                {
                    // The month is shown and the selection moves to it (MCN_SELCHANGE).
                    DateTime month = new(value.Year, value.Month, 1);
                    int months = NTMonthIndex(month) - NTMonthIndex(_selectionStart);
                    DateTime start = NTClampDate(NTAddMonths(_selectionStart.Date, months));
                    DateTime end = NTClampDate(NTAddMonths(_selectionEnd.Date, months));
                    _ntCursor = start;
                    NTSetView(NTCalendarView.Month, month);
                    NTNotifySelChange(start, end);
                    NTEnsureMonthVisible(start);
                    break;
                }

            case NTCalendarView.Decade:
                NTSetView(NTCalendarView.Year, new DateTime(value.Year, Math.Min(12, _ntCursor.Month), 1));
                break;
            case NTCalendarView.Century:
                NTSetView(NTCalendarView.Decade, new DateTime(value.Year, 1, 1));
                break;
        }
    }

    /// <summary>The today link: selects today and shows it in the month view (MCN_SELCHANGE, MCN_SELECT).</summary>
    private void NTGoToToday()
    {
        DateTime today = NTClampDate(NTToday);
        if (_ntView != NTCalendarView.Month)
        {
            NTSetView(NTCalendarView.Month, today);
        }

        _ntCursor = today;
        NTEnsureMonthVisible(today);
        NTNotifySelChange(today, today);
        NTNotifySelect();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Mouse
    // ------------------------------------------------------------------------------------------------------------

    internal override void NTOnMouseDown(Point location, MouseButtons button, int clicks)
    {
        NTHookMouseLeave();

        // WM_LBUTTONDOWN (MonthCalendar.WndProc): the focus first; nothing when the validation was cancelled.
        if (button == MouseButtons.Left)
        {
            if (CanFocus && !Focused)
            {
                Focus();
            }

            if (!ValidationCancelled && Enabled)
            {
                NTMouseDown(location, clicks);
            }
        }

        if (!IsDisposed)
        {
            base.NTOnMouseDown(location, button, clicks);
        }
    }

    private void NTMouseDown(Point location, int clicks)
    {
        NTHit hit = NTHitTest(location);
        switch (hit.Area)
        {
            case HitArea.PrevMonthButton:
            case HitArea.NextMonthButton:
                int direction = hit.Area == HitArea.PrevMonthButton ? -1 : 1;
                if (NTCanScroll(direction))
                {
                    _ntScrollPressed = direction;
                    NTScroll(direction);
                    _ntScrollTimer ??= new NTTimer(NTOnScrollTimer);
                    _ntScrollTimer.Interval = ScrollRepeatDelay;
                    _ntScrollTimer.Start();
                    Invalidate();
                }

                break;

            case HitArea.TitleMonth:
            case HitArea.TitleYear:
                NTZoomOut(hit.Calendar);
                break;

            case HitArea.TodayLink:
                NTGoToToday();
                break;

            case HitArea.Date when _ntView != NTCalendarView.Month:
                NTZoomIn(hit.Date);
                break;

            case HitArea.Date:
            case HitArea.PrevMonthDate:
            case HitArea.NextMonthDate:
                if (!NTInRange(hit.Date))
                {
                    break;
                }

                bool extend = (ModifierKeys & Keys.Shift) != 0 && _maxSelectionCount > 1;
                if (!extend)
                {
                    _ntSelectAnchor = hit.Date;
                }

                (DateTime start, DateTime end) = NTRangeTo(_ntSelectAnchor, hit.Date);
                _ntCursor = hit.Date;
                _ntSelecting = true;
                _ntClickedTrailing = hit.Area == HitArea.Date ? null : hit.Date;
                NTNotifySelChange(start, end);
                break;
        }
    }

    private void NTOnScrollTimer()
    {
        if (_ntScrollPressed == 0 || IsDisposed || !NTCanScroll(_ntScrollPressed))
        {
            _ntScrollTimer?.Stop();
            return;
        }

        NTHit hit = NTHitTest(PointToClient(MousePosition));
        if (hit.Area == (_ntScrollPressed < 0 ? HitArea.PrevMonthButton : HitArea.NextMonthButton))
        {
            NTScroll(_ntScrollPressed);
        }

        _ntScrollTimer!.Interval = ScrollRepeatInterval;
    }

    internal override void NTOnMouseMove(Point location)
    {
        NTHookMouseLeave();
        NTHit hit = NTHitTest(location);
        if (_ntSelecting && hit.Area is HitArea.Date or HitArea.PrevMonthDate or HitArea.NextMonthDate && NTInRange(hit.Date))
        {
            // Drag selection (MCS_MULTISELECT).
            DateTime date = _maxSelectionCount > 1 ? hit.Date : _ntSelectAnchor;
            (DateTime start, DateTime end) = NTRangeTo(_ntSelectAnchor, date);
            _ntCursor = date;
            if (date != _ntClickedTrailing)
            {
                _ntClickedTrailing = null;
            }

            NTNotifySelChange(start, end);
        }

        if (hit != _ntHot)
        {
            _ntHot = hit;
            Invalidate();
        }

        base.NTOnMouseMove(location);
    }

    internal override void NTOnMouseUp(Point location, MouseButtons button)
    {
        if (_ntScrollPressed != 0)
        {
            _ntScrollPressed = 0;
            _ntScrollTimer?.Stop();
            Invalidate();
        }

        if (_ntSelecting && button == MouseButtons.Left)
        {
            _ntSelecting = false;

            // A click on a trailing day shows its month.
            if (_ntClickedTrailing is { } trailing)
            {
                _ntClickedTrailing = null;
                NTEnsureMonthVisible(trailing);
            }

            NTNotifySelect();
        }

        base.NTOnMouseUp(location, button);
    }

    private void NTHookMouseLeave()
    {
        if (_ntMouseLeaveHooked)
        {
            return;
        }

        _ntMouseLeaveHooked = true;
        MouseLeave += (sender, e) =>
        {
            if (_ntHot.Area != HitArea.Nowhere)
            {
                _ntHot = default;
                Invalidate();
            }
        };
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
        {
            _ntScrollPressed = 0;
            _ntScrollTimer?.Stop();
        }

        base.OnMouseCaptureChanged(e);
    }

    internal override bool NTHandlesMouseWheel => true;

    /// <summary>The wheel changes the month: a finger dragged on the calendar does not.</summary>
    internal override bool NTTouchScrolls => false;

    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        if (deltaY != 0 && Enabled)
        {
            NTScrollOne(deltaY > 0 ? -1 : 1);
        }

        return base.NTOnMouseWheel(location, deltaX, deltaY);
    }

    /// <summary>Scrolls by one unit (the mouse wheel).</summary>
    private void NTScrollOne(int direction)
    {
        DateTime target = NTClampAnchor(_ntView == NTCalendarView.Month
            ? NTAddMonths(_ntAnchor, direction)
            : NTAddYears(_ntAnchor, NTUnitYears * direction));
        if (target != _ntAnchor)
        {
            _ntAnchor = target;
            NTDisplayChanged();
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Keyboard
    // ------------------------------------------------------------------------------------------------------------

    internal override NTDialogCodes NTDialogCode => NTDialogCodes.WantArrows;

    internal override void NTDefaultKeyDown(KeyEventArgs e)
    {
        if (!e.Alt && Enabled && NTHandleKey(e.KeyCode, e.Control, e.Shift))
        {
            e.Handled = true;
            return;
        }

        base.NTDefaultKeyDown(e);
    }

    /// <summary>The calendar keys; returns whether the key was used.</summary>
    internal bool NTHandleKey(Keys key, bool control, bool shift)
    {
        if (_ntView != NTCalendarView.Month)
        {
            return NTHandleViewKey(key, control);
        }

        DateTime cursor = _ntCursor.Date;
        DateTime target = key switch
        {
            Keys.Left => cursor.AddDays(-1),
            Keys.Right => cursor.AddDays(1),
            Keys.Up => cursor.AddDays(-7),
            Keys.Down => cursor.AddDays(7),
            Keys.PageUp => control ? NTAddYears(cursor, -1) : NTAddMonths(cursor, -1),
            Keys.PageDown => control ? NTAddYears(cursor, 1) : NTAddMonths(cursor, 1),
            Keys.Home => new DateTime(cursor.Year, cursor.Month, 1),
            Keys.End => new DateTime(cursor.Year, cursor.Month, DateTime.DaysInMonth(cursor.Year, cursor.Month)),
            _ => DateTime.MinValue,
        };

        if (target == DateTime.MinValue)
        {
            return false;
        }

        target = NTClampDate(target);
        if (!shift || _maxSelectionCount <= 1)
        {
            _ntSelectAnchor = target;
        }
        else if (_selectionStart.Date != _ntSelectAnchor.Date && _selectionEnd.Date != _ntSelectAnchor.Date)
        {
            _ntSelectAnchor = cursor == _selectionStart.Date ? _selectionEnd.Date : _selectionStart.Date;
        }

        (DateTime start, DateTime end) = NTRangeTo(_ntSelectAnchor, target);
        _ntCursor = target;
        NTEnsureMonthVisible(target);
        NTNotifySelChange(start, end);
        return true;
    }

    private bool NTHandleViewKey(Keys key, bool control)
    {
        int step = _ntView switch
        {
            NTCalendarView.Year => 1,
            NTCalendarView.Decade => 12,
            _ => 120,
        };

        int delta = key switch
        {
            Keys.Left => -1,
            Keys.Right => 1,
            Keys.Up => -4,
            Keys.Down => 4,
            _ => 0,
        };

        if (delta != 0)
        {
            DateTime target = NTClampDate(NTAddMonths(_ntCursor, delta * step));
            _ntCursor = target;
            DateTime unit = NTUnitStart(target, _ntView);
            int index = (NTMonthIndex(unit) - NTMonthIndex(_ntAnchor)) / 12 / Math.Max(1, NTUnitYears);
            if (unit < _ntAnchor || index >= NTCalendarCount)
            {
                _ntAnchor = NTClampAnchor(unit);
                NTDisplayChanged();
            }

            Invalidate();
            return true;
        }

        switch (key)
        {
            case Keys.PageUp:
            case Keys.PageDown:
                NTScroll(key == Keys.PageUp ? -1 : 1);
                return true;
            case Keys.Enter:
            case Keys.Space:
                DateTime value = _ntView switch
                {
                    NTCalendarView.Year => new DateTime(_ntCursor.Year, _ntCursor.Month, 1),
                    NTCalendarView.Decade => new DateTime(_ntCursor.Year, 1, 1),
                    _ => new DateTime(Math.Max(1, _ntCursor.Year - _ntCursor.Year % 10), 1, 1),
                };

                NTZoomIn(value);
                return true;
            case Keys.Escape when control:
                return false;
        }

        return false;
    }
}

public partial class MonthCalendar
{
    /// <summary>
    ///  SystemEvents.UserPreferenceChanged (Locale): upstream recreates the handle; the managed calendar measures and
    ///  paints with the new culture (month and day names, first day of the week, today's date format).
    /// </summary>
    private void NTUserPreferenceChanged(Microsoft.Win32.UserPreferenceCategory category)
    {
        if (category == Microsoft.Win32.UserPreferenceCategory.Locale && IsHandleCreated)
        {
            AdjustSize();
            Invalidate();
        }
    }

    /// <summary>The size of the calendar for its CalendarDimensions (GetMinReqRect with the fudge factor).</summary>
    internal Size PreferredCalendarSize => GetMinReqRect();

    /// <summary>Back to the month view showing the selection (a dropdown calendar opens like that).</summary>
    internal void NTResetView()
    {
        if (_ntView != NTCalendarView.Month)
        {
            NTCalendarView old = _ntView;
            _ntView = NTCalendarView.Month;
            WmCalViewChanged(old, NTCalendarView.Month);
        }

        _ntAnchor = NTClampAnchor(new DateTime(_selectionStart.Year, _selectionStart.Month, 1));
        _ntCursor = _selectionStart.Date;
        _ntSelectAnchor = _selectionStart.Date;
        NTDisplayChanged();
    }
}
