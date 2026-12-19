// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Platform.Headless;
using HitArea = System.Windows.Forms.MonthCalendar.HitArea;

namespace System.Windows.Forms.Tests;

public partial class CalendarTests : HeadlessTest
{
    private static readonly DateTime s_today = new(2026, 11, 15);

    private static Form CreateForm(int width = 520, int height = 420)
        => new()
        {
            FormBorderStyle = FormBorderStyle.None,
            ClientSize = new Size(width, height),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(100, 100),
        };

    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
        private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;

        public CultureScope(string name)
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            CultureInfo.CurrentUICulture = new CultureInfo(name);
        }

        public void Dispose()
        {
            CultureInfo.CurrentCulture = _culture;
            CultureInfo.CurrentUICulture = _uiCulture;
        }
    }

    private static MonthCalendar CreateCalendar()
    {
        MonthCalendar calendar = new() { Location = new Point(10, 10), TodayDate = s_today };
        calendar.SetDate(s_today);
        return calendar;
    }

    private sealed class CalendarLog
    {
        public List<string> Changed { get; } = [];
        public List<string> Selected { get; } = [];

        public CalendarLog(MonthCalendar calendar)
        {
            calendar.DateChanged += (s, e) => Changed.Add($"{e.Start:yyyy-MM-dd}..{e.End:yyyy-MM-dd}");
            calendar.DateSelected += (s, e) => Selected.Add($"{e.Start:yyyy-MM-dd}..{e.End:yyyy-MM-dd}");
        }
    }

    /// <summary>A point of a calendar control in the coordinates of its window.</summary>
    private static Point InWindow(Control control, Point client)
    {
        Control top = control.TopLevelControl ?? control;
        return top.PointToClient(control.PointToScreen(client));
    }

    private static Point CenterOf(Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    /// <summary>The client point of a day of the month view.</summary>
    private static Point DayPoint(MonthCalendar calendar, DateTime date)
    {
        for (int c = 0; c < calendar.NTCalendarCount; c++)
        {
            for (int cell = 0; cell < 42; cell++)
            {
                Point p = CenterOf(calendar.NTCellBounds(c, cell));
                MonthCalendar.HitTestInfo hit = calendar.HitTest(p);
                if (hit.HitArea == HitArea.Date && hit.Time == date)
                {
                    return p;
                }
            }
        }

        throw new InvalidOperationException($"{date:d} is not displayed.");
    }

    private static void ClickClient(HeadlessWindow window, Control control, Point client)
    {
        Point p = InWindow(control, client);
        window.Click(p.X, p.Y);
    }

    [Fact]
    public void MonthCalendar_Defaults_DisplayRange_AndHitTest()
    {
        using CultureScope culture = new("en-US");
        using Form form = CreateForm();
        MonthCalendar calendar = CreateCalendar();
        form.Controls.Add(calendar);
        form.Show();

        Size single = calendar.SingleMonthSize;
        Assert.Equal(new Size(single.Width + 2, single.Height + 2), calendar.Size);
        Assert.Equal(s_today, calendar.SelectionStart);
        Assert.Equal(s_today, calendar.TodayDate);
        Assert.Equal(1, calendar.NTCalendarCount);

        // November 2026 starts on a Sunday: the grid starts with the last week of October.
        SelectionRange visible = calendar.GetDisplayRange(visible: true);
        Assert.Equal((new DateTime(2026, 11, 1), new DateTime(2026, 11, 30)), (visible.Start, visible.End));
        SelectionRange all = calendar.GetDisplayRange(visible: false);
        Assert.Equal((new DateTime(2026, 10, 25), new DateTime(2026, 12, 5)), (all.Start, all.End));

        Assert.Equal(HitArea.PrevMonthButton, calendar.HitTest(CenterOf(calendar.NTButtonBounds(-1))).HitArea);
        Assert.Equal(HitArea.NextMonthButton, calendar.HitTest(CenterOf(calendar.NTButtonBounds(1))).HitArea);
        Assert.Equal(HitArea.TodayLink, calendar.HitTest(CenterOf(calendar.NTTodayBounds)).HitArea);
        MonthCalendar.HitTestInfo first = calendar.HitTest(CenterOf(calendar.NTCellBounds(0, 0)));
        Assert.Equal((HitArea.PrevMonthDate, new DateTime(2026, 10, 25)), (first.HitArea, first.Time == default ? new DateTime(2026, 10, 25) : first.Time));
        MonthCalendar.HitTestInfo day = calendar.HitTest(CenterOf(calendar.NTCellBounds(0, 7 + 3)));
        Assert.Equal((HitArea.Date, new DateTime(2026, 11, 4)), (day.HitArea, day.Time));
        Assert.Equal(HitArea.TitleMonth, calendar.HitTest(new Point(calendar.Width / 2 - 20, calendar.NTTitleBounds(0).Y + 10)).HitArea);
        Assert.Equal(HitArea.TitleYear, calendar.HitTest(new Point(calendar.Width / 2 + 25, calendar.NTTitleBounds(0).Y + 10)).HitArea);

        // Two months side by side.
        calendar.CalendarDimensions = new Size(2, 1);
        Assert.Equal(2, calendar.NTCalendarCount);
        Assert.Equal(2 * single.Width + 6 + 2, calendar.Width);
        visible = calendar.GetDisplayRange(visible: true);
        Assert.Equal((new DateTime(2026, 11, 1), new DateTime(2026, 12, 31)), (visible.Start, visible.End));

        // CalendarDimensions are reduced to 12 months.
        calendar.CalendarDimensions = new Size(5, 5);
        Assert.True(calendar.CalendarDimensions.Width * calendar.CalendarDimensions.Height <= 12);
    }

    [Fact]
    public void MonthCalendar_Mouse_ClickDragAndShift_SelectRanges()
    {
        using CultureScope culture = new("en-US");
        using Form form = CreateForm();
        MonthCalendar calendar = CreateCalendar();
        form.Controls.Add(calendar);
        form.Show();
        DoEvents();
        CalendarLog log = new(calendar);
        HeadlessWindow window = WindowOf(form);

        ClickClient(window, calendar, DayPoint(calendar, new DateTime(2026, 11, 3)));
        Assert.Equal(new DateTime(2026, 11, 3), calendar.SelectionStart);
        Assert.Equal(new DateTime(2026, 11, 3), calendar.SelectionEnd);
        Assert.Equal(["2026-11-03..2026-11-03"], log.Changed);
        Assert.Equal(["2026-11-03..2026-11-03"], log.Selected);
        Assert.True(calendar.Focused);

        // Drag from the 2nd to the 20th: at most MaxSelectionCount (7) days.
        Point from = InWindow(calendar, DayPoint(calendar, new DateTime(2026, 11, 2)));
        Point to = InWindow(calendar, DayPoint(calendar, new DateTime(2026, 11, 20)));
        window.MouseDown(from.X, from.Y);
        window.MouseMove(to.X, to.Y);
        window.MouseUp(to.X, to.Y);
        Assert.Equal(new DateTime(2026, 11, 2), calendar.SelectionStart);
        Assert.Equal(new DateTime(2026, 11, 8), calendar.SelectionEnd);
        Assert.Equal("2026-11-02..2026-11-08", log.Selected[^1]);

        // Shift+click extends from the anchor (backwards too).
        calendar.MaxSelectionCount = 30;
        ClickClient(window, calendar, DayPoint(calendar, new DateTime(2026, 11, 10)));
        Platform.ModifierKeys = Keys.Shift;
        ClickClient(window, calendar, DayPoint(calendar, new DateTime(2026, 11, 25)));
        Platform.ModifierKeys = Keys.None;
        Assert.Equal((new DateTime(2026, 11, 10), new DateTime(2026, 11, 25)), (calendar.SelectionStart, calendar.SelectionEnd));
        Assert.Equal(16, calendar.SelectionRange.End.Subtract(calendar.SelectionRange.Start).Days + 1);

        // A trailing day selects it and shows its month.
        ClickClient(window, calendar, CenterOf(calendar.NTCellBounds(0, 41)));
        Assert.Equal(new DateTime(2026, 12, 5), calendar.SelectionStart);
        Assert.Equal(new DateTime(2026, 12, 1), calendar.GetDisplayRange(visible: true).Start);

        // The today link.
        ClickClient(window, calendar, CenterOf(calendar.NTTodayBounds));
        Assert.Equal(s_today, calendar.SelectionStart);
        Assert.Equal(new DateTime(2026, 11, 1), calendar.GetDisplayRange(visible: true).Start);
    }

    [Fact]
    public void MonthCalendar_Buttons_ScrollAndMoveTheSelection()
    {
        using CultureScope culture = new("en-US");
        using Form form = CreateForm();
        MonthCalendar calendar = CreateCalendar();
        calendar.SetDate(new DateTime(2026, 1, 31));
        form.Controls.Add(calendar);
        form.Show();
        DoEvents();
        CalendarLog log = new(calendar);
        HeadlessWindow window = WindowOf(form);

        ClickClient(window, calendar, CenterOf(calendar.NTButtonBounds(1)));
        Assert.Equal(new DateTime(2026, 2, 1), calendar.GetDisplayRange(visible: true).Start);
        Assert.Equal(new DateTime(2026, 2, 28), calendar.SelectionStart);
        Assert.Equal(["2026-02-28..2026-02-28"], log.Changed);
        Assert.Empty(log.Selected);

        ClickClient(window, calendar, CenterOf(calendar.NTButtonBounds(-1)));
        ClickClient(window, calendar, CenterOf(calendar.NTButtonBounds(-1)));
        Assert.Equal(new DateTime(2025, 12, 1), calendar.GetDisplayRange(visible: true).Start);
        Assert.Equal(new DateTime(2025, 12, 28), calendar.SelectionStart);

        // ScrollChange.
        calendar.ScrollChange = 3;
        ClickClient(window, calendar, CenterOf(calendar.NTButtonBounds(1)));
        Assert.Equal(new DateTime(2026, 3, 1), calendar.GetDisplayRange(visible: true).Start);

        // MaxDate stops the scrolling.
        calendar.MaxDate = new DateTime(2026, 4, 10);
        ClickClient(window, calendar, CenterOf(calendar.NTButtonBounds(1)));
        Assert.Equal(new DateTime(2026, 4, 1), calendar.GetDisplayRange(visible: true).Start);
        ClickClient(window, calendar, CenterOf(calendar.NTButtonBounds(1)));
        Assert.Equal(new DateTime(2026, 4, 1), calendar.GetDisplayRange(visible: true).Start);
        Assert.True(calendar.SelectionEnd <= calendar.MaxDate);

        // Days after MaxDate cannot be selected.
        DateTime before = calendar.SelectionStart;
        ClickClient(window, calendar, DayPoint(calendar, new DateTime(2026, 4, 20)));
        Assert.Equal(before, calendar.SelectionStart);
    }

    [Fact]
    public void MonthCalendar_Views_TitleZoomsOut_CellsZoomIn()
    {
        using CultureScope culture = new("en-US");
        using Form form = CreateForm();
        MonthCalendar calendar = CreateCalendar();
        form.Controls.Add(calendar);
        form.Show();
        DoEvents();
        CalendarLog log = new(calendar);
        HeadlessWindow window = WindowOf(form);
        Point title = new(calendar.Width / 2, calendar.NTTitleBounds(0).Y + calendar.NTTitleBounds(0).Height / 2);

        ClickClient(window, calendar, title);
        Assert.Equal(NTCalendarView.Year, calendar.NTView);
        ClickClient(window, calendar, title);
        Assert.Equal(NTCalendarView.Decade, calendar.NTView);
        ClickClient(window, calendar, title);
        Assert.Equal(NTCalendarView.Century, calendar.NTView);
        ClickClient(window, calendar, title);
        Assert.Equal(NTCalendarView.Century, calendar.NTView);
        Assert.Equal(new DateTime(2000, 1, 1), calendar.NTFirstDisplayed);

        // Century -> decade 2030-2039 (cell 4: 1990, 2000, 2010, 2020, 2030).
        ClickClient(window, calendar, CenterOf(calendar.NTCellBounds(0, 4)));
        Assert.Equal(NTCalendarView.Decade, calendar.NTView);
        Assert.Equal(new DateTime(2030, 1, 1), calendar.NTFirstDisplayed);

        // Decade -> year 2032 (cell 3: 2029, 2030, 2031, 2032).
        ClickClient(window, calendar, CenterOf(calendar.NTCellBounds(0, 3)));
        Assert.Equal(NTCalendarView.Year, calendar.NTView);
        Assert.Equal(2032, calendar.NTFirstDisplayed.Year);

        // Year -> March 2032: the selection moves there.
        ClickClient(window, calendar, CenterOf(calendar.NTCellBounds(0, 2)));
        Assert.Equal(NTCalendarView.Month, calendar.NTView);
        Assert.Equal(new DateTime(2032, 3, 1), calendar.GetDisplayRange(visible: true).Start);
        Assert.Equal(new DateTime(2032, 3, 15), calendar.SelectionStart);
        Assert.Equal("2032-03-15..2032-03-15", log.Changed[^1]);

        // The previous button in the year view scrolls years.
        calendar.NTSetView(NTCalendarView.Year, calendar.SelectionStart);
        ClickClient(window, calendar, CenterOf(calendar.NTButtonBounds(-1)));
        Assert.Equal(2031, calendar.NTFirstDisplayed.Year);
    }

    [Fact]
    public void MonthCalendar_Keyboard_MovesTheSelection()
    {
        using CultureScope culture = new("en-US");
        using Form form = CreateForm();
        MonthCalendar calendar = CreateCalendar();
        form.Controls.Add(calendar);
        form.Show();
        calendar.Focus();
        DoEvents();
        CalendarLog log = new(calendar);
        HeadlessWindow window = WindowOf(form);

        window.KeyPress(Keys.Right);
        Assert.Equal(new DateTime(2026, 11, 16), calendar.SelectionStart);
        window.KeyPress(Keys.Down);
        Assert.Equal(new DateTime(2026, 11, 23), calendar.SelectionStart);
        window.KeyPress(Keys.Left);
        window.KeyPress(Keys.Up);
        Assert.Equal(new DateTime(2026, 11, 15), calendar.SelectionStart);
        window.KeyPress(Keys.End);
        Assert.Equal(new DateTime(2026, 11, 30), calendar.SelectionStart);
        window.KeyPress(Keys.Home);
        Assert.Equal(new DateTime(2026, 11, 1), calendar.SelectionStart);

        // PageDown/PageUp: a month (the display follows); Ctrl: a year.
        window.KeyPress(Keys.PageDown);
        Assert.Equal(new DateTime(2026, 12, 1), calendar.SelectionStart);
        Assert.Equal(new DateTime(2026, 12, 1), calendar.GetDisplayRange(visible: true).Start);
        window.KeyPress(Keys.PageDown | Keys.Control);
        Assert.Equal(new DateTime(2027, 12, 1), calendar.SelectionStart);
        Assert.Equal(new DateTime(2027, 12, 1), calendar.GetDisplayRange(visible: true).Start);
        window.KeyPress(Keys.PageUp | Keys.Control);
        window.KeyPress(Keys.PageUp);
        Assert.Equal(new DateTime(2026, 11, 1), calendar.SelectionStart);

        // Shift extends the selection.
        window.KeyPress(Keys.Right | Keys.Shift);
        window.KeyPress(Keys.Right | Keys.Shift);
        Assert.Equal((new DateTime(2026, 11, 1), new DateTime(2026, 11, 3)), (calendar.SelectionStart, calendar.SelectionEnd));

        // The arrows move across months.
        calendar.SetDate(new DateTime(2026, 11, 30));
        window.KeyPress(Keys.Right);
        Assert.Equal(new DateTime(2026, 12, 1), calendar.SelectionStart);
        Assert.Equal(new DateTime(2026, 12, 1), calendar.GetDisplayRange(visible: true).Start);

        Assert.Empty(log.Selected);
        Assert.True(log.Changed.Count >= 10);
    }

    [Fact]
    public void MonthCalendar_BoldDates_AnnualMonthlySpecific()
    {
        using CultureScope culture = new("en-US");
        using Form form = CreateForm();
        MonthCalendar calendar = CreateCalendar();
        calendar.BoldedDates = [new DateTime(2026, 11, 3)];
        calendar.AnnuallyBoldedDates = [new DateTime(2000, 12, 25)];
        calendar.MonthlyBoldedDates = [new DateTime(2000, 1, 10)];
        form.Controls.Add(calendar);
        form.Show();
        DoEvents();

        Assert.True(calendar.NTIsBold(new DateTime(2026, 11, 3)));
        Assert.True(calendar.NTIsBold(new DateTime(2026, 11, 10)));
        Assert.False(calendar.NTIsBold(new DateTime(2026, 11, 4)));

        // Next month: the annual and monthly dates are asked again (MCN_GETDAYSTATE).
        calendar.SetDate(new DateTime(2026, 12, 1));
        Assert.True(calendar.NTIsBold(new DateTime(2026, 12, 25)));
        Assert.True(calendar.NTIsBold(new DateTime(2026, 12, 10)));
        Assert.False(calendar.NTIsBold(new DateTime(2026, 12, 3)));

        // Added dates show after UpdateBoldedDates.
        calendar.AddBoldedDate(new DateTime(2026, 12, 7));
        Assert.False(calendar.NTIsBold(new DateTime(2026, 12, 7)));
        calendar.UpdateBoldedDates();
        Assert.True(calendar.NTIsBold(new DateTime(2026, 12, 7)));
        calendar.RemoveAllBoldedDates();
        calendar.RemoveAllMonthlyBoldedDates();
        calendar.UpdateBoldedDates();
        Assert.False(calendar.NTIsBold(new DateTime(2026, 12, 7)));
        Assert.False(calendar.NTIsBold(new DateTime(2026, 12, 10)));
        Assert.True(calendar.NTIsBold(new DateTime(2026, 12, 25)));
    }

    [Fact]
    public void MonthCalendar_Culture_FirstDayOfWeek_AndNames()
    {
        using Form form = CreateForm();
        MonthCalendar calendar;
        using (new CultureScope("de-DE"))
        {
            calendar = CreateCalendar();
            form.Controls.Add(calendar);
            form.Show();
            DoEvents();

            // Monday first in Germany: the grid starts on Monday, October 26.
            Assert.Equal(new DateTime(2026, 10, 26), calendar.GetDisplayRange(visible: false).Start);
            Snapshot(form, "monthcalendar-de-DE");

            // FirstDayOfWeek overrides the culture.
            calendar.FirstDayOfWeek = Day.Sunday;
            Assert.Equal(new DateTime(2026, 10, 25), calendar.GetDisplayRange(visible: false).Start);
            calendar.FirstDayOfWeek = Day.Wednesday;
            Assert.Equal(new DateTime(2026, 10, 28), calendar.GetDisplayRange(visible: false).Start);
        }

        using (new CultureScope("fr-FR"))
        {
            calendar.FirstDayOfWeek = Day.Default;
            calendar.Invalidate();
            Assert.Equal(new DateTime(2026, 10, 26), calendar.GetDisplayRange(visible: false).Start);
            Snapshot(form, "monthcalendar-fr-FR");
        }
    }

    [Fact]
    public void DateTimePicker_Defaults_AndValue()
    {
        using CultureScope culture = new("en-US");
        using Form form = CreateForm();
        DateTimePicker picker = new() { Location = new Point(10, 10) };
        form.Controls.Add(picker);
        form.Show();

        Assert.Equal(new Size(200, 23), picker.Size);
        Assert.Equal(DateTimePickerFormat.Long, picker.Format);
        Assert.True(picker.Checked);

        int valueChanged = 0;
        int textChanged = 0;
        picker.ValueChanged += (s, e) => valueChanged++;
        picker.TextChanged += (s, e) => textChanged++;
        picker.Value = new DateTime(2026, 3, 4, 9, 5, 0);
        Assert.Equal("Wednesday, March 4, 2026", picker.Text);
        Assert.Equal((1, 1), (valueChanged, textChanged));

        picker.Format = DateTimePickerFormat.Short;
        Assert.Equal("3/4/2026", picker.Text);
        picker.Format = DateTimePickerFormat.Time;
        Assert.Equal(new DateTime(2026, 3, 4, 9, 5, 0).ToLongTimeString(), picker.Text);

        int formatChanged = 0;
        picker.FormatChanged += (s, e) => formatChanged++;
        picker.Format = DateTimePickerFormat.Custom;
        picker.CustomFormat = "'Week day:' dddd, dd.MM.yy HH:mm:ss";
        Assert.Equal(1, formatChanged);
        Assert.Equal("Week day: Wednesday, 04.03.26 09:05:00", picker.Text);

        // MaxDate clamps the value.
        picker.MaxDate = new DateTime(2026, 2, 1);
        Assert.Equal(new DateTime(2026, 2, 1), picker.Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => picker.Value = new DateTime(2027, 1, 1));
    }

    [Fact]
    public void DateTimePicker_FieldEditing_ArrowsAndDigits()
    {
        using CultureScope culture = new("en-US");
        using Form form = CreateForm();
        DateTimePicker picker = new() { Location = new Point(10, 10), Format = DateTimePickerFormat.Short, Value = new DateTime(2026, 11, 15) };
        form.Controls.Add(picker);
        form.Show();
        picker.Focus();
        DoEvents();
        HeadlessWindow window = WindowOf(form);
        int changes = 0;
        picker.ValueChanged += (s, e) => changes++;

        // M/d/yyyy: the month is selected first.
        Assert.Equal(NTFieldKind(picker, DateTimePicker.NTFieldKind.Month), picker.NTSelectedField);
        window.KeyPress(Keys.Up);
        Assert.Equal(new DateTime(2026, 12, 15), picker.Value);
        window.KeyPress(Keys.Up);
        Assert.Equal(new DateTime(2026, 1, 15), picker.Value);
        window.KeyPress(Keys.Down);
        Assert.Equal(new DateTime(2026, 12, 15), picker.Value);

        // Right: the day; Down wraps.
        window.KeyPress(Keys.Right);
        Assert.Equal(NTFieldKind(picker, DateTimePicker.NTFieldKind.Day), picker.NTSelectedField);
        window.KeyPress(Keys.Home);
        Assert.Equal(new DateTime(2026, 12, 1), picker.Value);
        window.KeyPress(Keys.Down);
        Assert.Equal(new DateTime(2026, 12, 31), picker.Value);

        // Typing: the field is applied and the next one selected when complete.
        window.KeyPress(Keys.Left);
        window.Type("3");
        Assert.Equal(new DateTime(2026, 3, 31), picker.Value);
        Assert.Equal(NTFieldKind(picker, DateTimePicker.NTFieldKind.Day), picker.NTSelectedField);
        window.Type("/");
        Assert.Equal(NTFieldKind(picker, DateTimePicker.NTFieldKind.Day), picker.NTSelectedField);
        window.Type("09");
        Assert.Equal(new DateTime(2026, 3, 9), picker.Value);
        Assert.Equal(NTFieldKind(picker, DateTimePicker.NTFieldKind.Year), picker.NTSelectedField);
        window.Type("2031");
        Assert.Equal(new DateTime(2031, 3, 9), picker.Value);
        Assert.Equal("3/9/2031", picker.Text);

        // A full date typed from the first field.
        window.KeyPress(Keys.Left);
        window.KeyPress(Keys.Left);
        window.Type("12252030");
        Assert.Equal(new DateTime(2030, 12, 25), picker.Value);
        Assert.True(changes >= 8);

        // Tab leaves the control (like the native control).
        TextBox next = new() { Location = new Point(10, 60) };
        form.Controls.Add(next);
        picker.Focus();
        window.KeyPress(Keys.Tab);
        Assert.True(next.Focused);
    }

    private static int NTFieldKind(DateTimePicker picker, DateTimePicker.NTFieldKind kind)
    {
        for (int i = 0; i < picker.NTFields.Count; i++)
        {
            if (picker.NTFields[i].Kind == kind)
            {
                return i;
            }
        }

        return -2;
    }

    [Fact]
    public void DateTimePicker_CustomFormat_TimeFields_AmPm_AndUpDown()
    {
        using CultureScope culture = new("en-US");
        using Form form = CreateForm();
        DateTimePicker picker = new()
        {
            Location = new Point(10, 10),
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "MMMM d, yyyy h:mm tt",
            ShowUpDown = true,
            Value = new DateTime(2026, 11, 15, 9, 5, 0),
        };
        form.Controls.Add(picker);
        form.Show();
        picker.Focus();
        DoEvents();
        HeadlessWindow window = WindowOf(form);
        Assert.Equal("November 15, 2026 9:05 AM", picker.Text);

        // Month names by their first letters.
        window.Type("f");
        Assert.Equal(2, picker.Value.Month);
        window.Type("ju");
        Assert.Equal(6, picker.Value.Month);
        window.Type("l");
        Assert.Equal(7, picker.Value.Month);

        // The hour, the minutes, AM/PM.
        window.KeyPress(Keys.End);
        window.KeyPress(Keys.Right);
        window.KeyPress(Keys.Right);
        window.KeyPress(Keys.Right);
        Assert.Equal(NTFieldKind(picker, DateTimePicker.NTFieldKind.Hour12), picker.NTSelectedField);
        window.Type("11");
        Assert.Equal(11, picker.Value.Hour);
        Assert.Equal(NTFieldKind(picker, DateTimePicker.NTFieldKind.Minute), picker.NTSelectedField);
        window.Type("45");
        Assert.Equal(45, picker.Value.Minute);
        Assert.Equal(NTFieldKind(picker, DateTimePicker.NTFieldKind.AmPm), picker.NTSelectedField);
        window.Type("p");
        Assert.Equal(23, picker.Value.Hour);

        // The up-down buttons step the selected field.
        Rectangle buttons = picker.NTButtonRectangle;
        ClickClient(window, picker, new Point(buttons.X + buttons.Width / 2, buttons.Y + 3));
        Assert.Equal(11, picker.Value.Hour);
        window.KeyPress(Keys.Left);
        ClickClient(window, picker, new Point(buttons.X + buttons.Width / 2, buttons.Bottom - 3));
        Assert.Equal(44, picker.Value.Minute);
        Assert.False(picker.NTDroppedDown);
    }

    [Fact]
    public void DateTimePicker_CheckBox()
    {
        using CultureScope culture = new("en-US");
        using Form form = CreateForm();
        DateTimePicker picker = new() { Location = new Point(10, 10), ShowCheckBox = true, Value = new DateTime(2026, 11, 15) };
        form.Controls.Add(picker);
        form.Show();
        DoEvents();
        HeadlessWindow window = WindowOf(form);
        int changes = 0;
        picker.ValueChanged += (s, e) => changes++;

        Assert.True(picker.Checked);
        ClickClient(window, picker, CenterOf(picker.NTCheckBoxRectangle));
        Assert.False(picker.Checked);
        Assert.Equal(1, changes);
        Assert.True(picker.NTCheckBoxFocused);

        // Space toggles the focused check box.
        window.KeyPress(Keys.Space, " ");
        Assert.True(picker.Checked);
        Assert.Equal(2, changes);

        picker.Checked = false;
        Assert.False(picker.Checked);

        // Editing a field checks the box.
        window.KeyPress(Keys.Right);
        window.KeyPress(Keys.Up);
        Assert.True(picker.Checked);
    }

    [Fact]
    public void DateTimePicker_DropDown_SelectsADateInAnotherMonth()
    {
        using CultureScope culture = new("en-US");
        using Form form = CreateForm();
        DateTimePicker picker = new() { Location = new Point(10, 10), Format = DateTimePickerFormat.Short, Value = new DateTime(2026, 11, 15, 8, 30, 0) };
        form.Controls.Add(picker);
        form.Show();
        DoEvents();
        HeadlessWindow window = WindowOf(form);
        List<string> events = [];
        picker.DropDown += (s, e) => events.Add("DropDown");
        picker.CloseUp += (s, e) => events.Add("CloseUp");
        picker.ValueChanged += (s, e) => events.Add($"ValueChanged {picker.Value:yyyy-MM-dd HH:mm}");

        Rectangle button = picker.NTButtonRectangle;
        ClickClient(window, picker, CenterOf(button));
        Assert.True(picker.NTDroppedDown);
        Assert.Equal(["DropDown"], events);
        MonthCalendar calendar = picker.NTMonthCalendar!;
        Assert.True(calendar.NTIsPopupOpen);
        Assert.Equal(new DateTime(2026, 11, 15), calendar.SelectionStart);
        Assert.Equal(1, calendar.MaxSelectionCount);

        // The calendar is below the picker.
        Point pickerBottom = picker.PointToScreen(new Point(0, picker.Height));
        Assert.Equal(pickerBottom, calendar.Location);

        // Next month twice (the value follows), then a click on a date closes the dropdown.
        HeadlessWindow popup = WindowOf(calendar);
        Point next = CenterOf(calendar.NTButtonBounds(1));
        popup.Click(next.X, next.Y);
        popup.Click(next.X, next.Y);
        Assert.Equal(new DateTime(2027, 1, 1), calendar.GetDisplayRange(visible: true).Start);
        Assert.Equal(new DateTime(2027, 1, 15, 8, 30, 0), picker.Value);
        Point day = DayPoint(calendar, new DateTime(2027, 1, 22));
        popup.Click(day.X, day.Y);
        Assert.False(picker.NTDroppedDown);
        Assert.False(calendar.NTIsPopupOpen);
        Assert.Equal(new DateTime(2027, 1, 22, 8, 30, 0), picker.Value);
        Assert.Equal("CloseUp", events[^1]);
        Assert.Equal("1/22/2027", picker.Text);

        // Alt+Down opens, the arrows move the date, Enter closes.
        picker.Focus();
        window.KeyPress(Keys.Down | Keys.Alt);
        Assert.True(picker.NTDroppedDown);
        window.KeyPress(Keys.Right);
        Assert.Equal(new DateTime(2027, 1, 23, 8, 30, 0), picker.Value);
        window.KeyPress(Keys.Enter);
        Assert.False(picker.NTDroppedDown);

        // Escape closes; a click outside closes.
        window.KeyPress(Keys.F4);
        Assert.True(picker.NTDroppedDown);
        window.KeyPress(Keys.Escape);
        Assert.False(picker.NTDroppedDown);
        ClickClient(window, picker, CenterOf(button));
        Assert.True(picker.NTDroppedDown);
        window.Click(400, 300);
        Assert.False(picker.NTDroppedDown);
        Assert.Equal(4, events.Count(e => e == "CloseUp"));
    }

    [Fact]
    public void Visual_MonthCalendar()
    {
        using CultureScope culture = new("en-US");
        using Form form = CreateForm(760, 420);
        MonthCalendar single = CreateCalendar();
        single.BoldedDates = [new DateTime(2026, 11, 3), new DateTime(2026, 11, 20)];
        single.SelectionRange = new SelectionRange(new DateTime(2026, 11, 9), new DateTime(2026, 11, 12));
        form.Controls.Add(single);

        MonthCalendar wide = CreateCalendar();
        wide.Location = new Point(260, 10);
        wide.CalendarDimensions = new Size(2, 1);
        wide.ShowWeekNumbers = true;
        wide.FirstDayOfWeek = Day.Monday;
        form.Controls.Add(wide);

        MonthCalendar year = CreateCalendar();
        year.Location = new Point(10, 210);
        form.Controls.Add(year);

        form.Show();
        year.NTSetView(NTCalendarView.Year, s_today);
        DoEvents();
        foreach (string theme in new[] { "windows11-light", "windows11-dark", "classic", "macos-light" })
        {
            Application.SetTheme(theme);
            DoEvents();
            Snapshot(form, $"monthcalendar-{theme}");
        }

        Application.ResetTheme();
    }

    [Fact]
    public void Visual_DateTimePicker()
    {
        using CultureScope culture = new("en-US");
        using Form form = CreateForm(560, 420);
        DateTime value = new(2026, 11, 15, 14, 30, 5);
        DateTimePicker longFormat = new() { Location = new Point(10, 10), Width = 240, Value = value };
        DateTimePicker shortFormat = new() { Location = new Point(10, 40), Format = DateTimePickerFormat.Short, Value = value };
        DateTimePicker time = new() { Location = new Point(10, 70), Format = DateTimePickerFormat.Time, ShowUpDown = true, Value = value };
        DateTimePicker custom = new()
        {
            Location = new Point(10, 100),
            Width = 260,
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "dddd, MMM dd yyyy 'at' HH:mm",
            ShowCheckBox = true,
            Value = value,
        };
        DateTimePicker unchecked_ = new() { Location = new Point(10, 130), ShowCheckBox = true, Checked = false, Value = value };
        DateTimePicker disabled = new() { Location = new Point(10, 160), Enabled = false, Value = value };
        DateTimePicker dropped = new() { Location = new Point(290, 10), Format = DateTimePickerFormat.Short, Value = value };
        form.Controls.AddRange([longFormat, shortFormat, time, custom, unchecked_, disabled, dropped]);
        form.Show();
        shortFormat.Focus();
        DoEvents();
        dropped.NTDropDown();
        dropped.NTMonthCalendar!.TodayDate = s_today;
        DoEvents();

        foreach (string theme in new[] { "windows11-light", "windows11-dark", "classic", "macos-light" })
        {
            Application.SetTheme(theme);
            DoEvents();
            Snapshot(form, $"datetimepicker-{theme}");
            MonthCalendar calendar = dropped.NTMonthCalendar!;
            Snapshot(calendar, $"datetimepicker-dropdown-{theme}");
        }

        Application.ResetTheme();
    }
}
