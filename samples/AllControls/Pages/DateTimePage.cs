// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace AllControls.Pages;

/// <summary>MonthCalendar (several months, bolded dates, ranges, week numbers), DateTimePicker in every format, a live clock and a countdown Timer.</summary>
public sealed class DateTimePage : DemoPage
{
    private readonly MonthCalendar _calendar = new() { Name = "Calendar", MaxSelectionCount = 31, ShowWeekNumbers = true, CalendarDimensions = new Size(2, 2), FirstDayOfWeek = Day.Monday };
    private readonly DateTimePicker _from = new() { Name = "FromPicker", Format = DateTimePickerFormat.Long, Width = 230 };
    private readonly DateTimePicker _to = new() { Name = "ToPicker", Format = DateTimePickerFormat.Short, Width = 230 };
    private readonly DateTimePicker _time = new() { Name = "TimePicker", Format = DateTimePickerFormat.Time, ShowUpDown = true, Width = 230 };
    private readonly DateTimePicker _custom = new() { Name = "CustomPicker", Format = DateTimePickerFormat.Custom, CustomFormat = "dddd, dd MMMM yyyy 'at' HH:mm", Width = 280 };
    private readonly DateTimePicker _optional = new() { Name = "OptionalPicker", ShowCheckBox = true, Width = 230 };
    private readonly Label _difference = new() { Name = "Difference", AutoSize = true, Font = new Font(Control.DefaultFont, FontStyle.Bold) };
    private readonly Label _selection = new() { Name = "Selection", AutoSize = true };
    private readonly Label _clock = new() { Name = "Clock", AutoSize = true, Font = new Font(FontFamily.GenericMonospace, 22f, FontStyle.Bold) };
    private readonly ListView _zones = new() { Name = "WorldClocks", View = View.Details, Dock = DockStyle.Fill, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable };
    private readonly System.Windows.Forms.Timer _clockTimer = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _countdown = new() { Interval = 100 };
    private readonly ProgressBar _countdownBar = new() { Name = "CountdownBar", Dock = DockStyle.Top, Height = 18, Maximum = 100 };
    private readonly NumericUpDown _seconds = new() { Minimum = 1, Maximum = 120, Value = 10, Width = 60 };
    private readonly List<DateTime> _holidays = [];
    private int _ticks;

    public DateTimePage(DemoContext context) : base(context)
    {
        DateTime now = Context.Now;
        _calendar.TodayDate = now.Date;
        _calendar.SetDate(now.Date);

        // Bolded: public holidays (fixed dates every year) and generated deadlines of this quarter.
        foreach ((int month, int day) in new[] { (1, 1), (5, 1), (8, 15), (12, 25), (12, 26) })
        {
            _calendar.AddAnnuallyBoldedDate(new DateTime(now.Year, month, day));
        }

        Random random = new(14);
        for (int i = 0; i < 12; i++)
        {
            DateTime deadline = now.Date.AddDays(random.Next(-40, 80));
            _holidays.Add(deadline);
            _calendar.AddBoldedDate(deadline);
        }

        _calendar.UpdateBoldedDates();
        _calendar.DateChanged += (s, e) => UpdateSelection();
        _calendar.DateSelected += (s, e) => Context.Log($"Selected {e.Start:d} – {e.End:d}");

        _from.Value = now.Date;
        _to.Value = now.Date.AddDays(45);
        _time.Value = now;
        _custom.Value = now;
        _optional.Value = now.AddMonths(1);
        _to.MinDate = new DateTime(2000, 1, 1);
        _to.MaxDate = new DateTime(2040, 12, 31);
        foreach (DateTimePicker picker in new[] { _from, _to })
        {
            picker.ValueChanged += (s, e) => UpdateDifference();
        }

        _optional.ValueChanged += (s, e) => Context.Log("Optional date: " + (_optional.Checked ? _optional.Value.ToShortDateString() : "(none)"));

        TableLayoutPanel layout = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, AutoScroll = true };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        GroupBox calendarBox = Section("MonthCalendar: 2 × 2 months, bolded dates, week numbers, range selection");
        calendarBox.AutoSize = true;
        calendarBox.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        calendarBox.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        FlowLayoutPanel calendarStack = new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Location = new Point(6, 22) };
        FlowLayoutPanel calendarCommands = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false };
        calendarCommands.Controls.AddRange(
        [
            Command("Today", (s, e) => _calendar.SetDate(Context.Now.Date)),
            Command("Select this week", (s, e) => SelectWeek(), "SelectWeek"),
            Command("Next month", (s, e) => _calendar.SetDate(_calendar.SelectionStart.AddMonths(1))),
            Command("Clear bolded", (s, e) => { _calendar.RemoveAllBoldedDates(); _calendar.UpdateBoldedDates(); }),
        ]);
        calendarStack.Controls.AddRange([_calendar, _selection, calendarCommands]);
        calendarBox.Controls.Add(calendarStack);
        layout.Controls.Add(calendarBox, 0, 0);

        // Pickers and timers.
        TableLayoutPanel right = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        GroupBox pickers = Section("DateTimePicker: every format", DockStyle.Fill);
        pickers.AutoSize = true;
        TableLayoutPanel pickerTable = new() { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
        AddRow(pickerTable, "Long:", _from);
        AddRow(pickerTable, "Short (min/max):", _to);
        AddRow(pickerTable, "Time (up-down):", _time);
        AddRow(pickerTable, "Custom:", _custom);
        AddRow(pickerTable, "Optional (check box):", _optional);
        AddRow(pickerTable, "From long to short:", _difference);
        pickers.Controls.Add(pickerTable);
        right.Controls.Add(pickers, 0, 0);

        GroupBox timers = Section("Timer: a live clock and a countdown", DockStyle.Fill);
        timers.AutoSize = true;
        FlowLayoutPanel timerFlow = new() { Dock = DockStyle.Top, AutoSize = true };
        Button start = Command("Start", (s, e) => StartCountdown(), "StartCountdown");
        Button stop = Command("Stop", (s, e) => _countdown.Stop());
        timerFlow.Controls.AddRange([_clock, Caption("Countdown seconds:"), _seconds, start, stop]);
        timers.Controls.Add(_countdownBar);
        timers.Controls.Add(timerFlow);
        right.Controls.Add(timers, 0, 1);

        GroupBox zones = Section("World clocks (TimeZoneInfo)", DockStyle.Fill);
        _zones.SmallImageList = Icons.Small;
        _zones.Columns.Add("City", 140);
        _zones.Columns.Add("Time", 160);
        _zones.Columns.Add("UTC offset", 90);
        zones.Controls.Add(_zones);
        right.Controls.Add(zones, 0, 2);
        layout.Controls.Add(right, 1, 0);
        Controls.Add(layout);

        _clockTimer.Tick += (s, e) => UpdateClock();
        _countdown.Tick += (s, e) => CountdownTick();
        if (Context.Live)
        {
            _clockTimer.Start();
        }

        UpdateClock();
        UpdateDifference();
        UpdateSelection();
    }

    public override string Counts => $"Selection: {_calendar.SelectionStart:d} – {_calendar.SelectionEnd:d} — bolded: {_calendar.BoldedDates.Length} — countdown {(_countdown.Enabled ? "running" : "stopped")}, {_ticks} ticks";

    private DateTime Now => Context.Live ? DateTime.Now : Context.Now;

    private static void AddRow(TableLayoutPanel table, string text, Control control)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        control.Anchor = AnchorStyles.Left;
        table.Controls.Add(control, 1, row);
    }

    private void UpdateClock()
    {
        DateTime now = Now;
        _clock.Text = now.ToString("HH:mm:ss", CultureInfo.CurrentCulture);
        (string City, string Zone, int Fallback)[] zones =
        [
            ("San Francisco", "America/Los_Angeles", -8), ("New York", "America/New_York", -5), ("London", "Europe/London", 0),
            ("Rome", "Europe/Rome", 1), ("Dubai", "Asia/Dubai", 4), ("Bangalore", "Asia/Kolkata", 5), ("Tokyo", "Asia/Tokyo", 9), ("Sydney", "Australia/Sydney", 10),
        ];
        DateTime utc = Context.Live ? DateTime.UtcNow : DateTime.SpecifyKind(Context.Now, DateTimeKind.Utc);
        _zones.BeginUpdate();
        if (_zones.Items.Count != zones.Length)
        {
            _zones.Items.Clear();
            foreach ((string city, _, _) in zones)
            {
                _zones.Items.Add(new ListViewItem([city, string.Empty, string.Empty], "globe"));
            }
        }

        for (int i = 0; i < zones.Length; i++)
        {
            TimeSpan offset;
            try
            {
                offset = TimeZoneInfo.FindSystemTimeZoneById(zones[i].Zone).GetUtcOffset(utc);
            }
            catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                offset = TimeSpan.FromHours(zones[i].Fallback);
            }

            _zones.Items[i].SubItems[1].Text = (utc + offset).ToString("ddd HH:mm:ss", CultureInfo.CurrentCulture);
            _zones.Items[i].SubItems[2].Text = (offset < TimeSpan.Zero ? "−" : "+") + offset.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
        }

        _zones.EndUpdate();
    }

    private void UpdateDifference()
    {
        TimeSpan span = _to.Value.Date - _from.Value.Date;
        int workdays = Enumerable.Range(0, Math.Max(0, (int)span.TotalDays)).Select(d => _from.Value.Date.AddDays(d)).Count(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday));
        _difference.Text = $"{span.TotalDays:N0} days, {workdays} working days";
        NotifyCounts();
    }

    private void UpdateSelection()
    {
        SelectionRange range = _calendar.SelectionRange;
        int bolded = _holidays.Count(h => h >= range.Start && h <= range.End);
        _selection.Text = $"Selected {range.Start:D} – {range.End:D}\n{(range.End - range.Start).TotalDays + 1:N0} day(s), {bolded} deadline(s)";
        NotifyCounts();
    }

    public void SelectWeek()
    {
        DateTime day = _calendar.SelectionStart;
        int offset = ((int)day.DayOfWeek + 6) % 7;
        _calendar.SelectionRange = new SelectionRange(day.AddDays(-offset), day.AddDays(6 - offset));
    }

    public void StartCountdown()
    {
        _ticks = 0;
        _countdownBar.Value = 0;
        _countdown.Start();
        NotifyCounts();
    }

    private void CountdownTick()
    {
        _ticks++;
        int total = (int)_seconds.Value * 10;
        _countdownBar.Value = Math.Min(100, _ticks * 100 / total);
        if (_ticks >= total)
        {
            _countdown.Stop();
            Context.Log("Countdown finished");
        }

        NotifyCounts();
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("calendar ranges", () =>
        {
            _calendar.SetDate(Context.Now.Date);
            SelectWeek();
            Smoke.Equal(6.0, (_calendar.SelectionEnd - _calendar.SelectionStart).TotalDays, "a week");
            Smoke.Equal(DayOfWeek.Monday, _calendar.SelectionStart.DayOfWeek, "starts on Monday");
            Smoke.Check(_selection.Text.Contains("7 day(s)", StringComparison.Ordinal), "the selection label");
            Smoke.Check(_calendar.BoldedDates.Length >= 10, "bolded dates");
        });
        smoke.Step("pickers and the difference", () =>
        {
            _from.Value = new DateTime(2026, 3, 2);
            _to.Value = new DateTime(2026, 3, 16);
            Smoke.Equal("14 days, 10 working days", _difference.Text, "difference");
            _optional.Checked = true;
            _custom.Value = new DateTime(2026, 1, 1, 8, 5, 0);
            Smoke.Check(_custom.Text.Contains("2026", StringComparison.Ordinal), "custom format");
        });
        smoke.Step("countdown timer ticks", () =>
        {
            _seconds.Value = 1;
            StartCountdown();
            Smoke.Check(_countdown.Enabled, "started");
            for (int i = 0; i < 10; i++)
            {
                CountdownTick();
            }

            Smoke.Check(!_countdown.Enabled, "stopped at the end");
            Smoke.Equal(100, _countdownBar.Value, "progress complete");
        });
        smoke.Step("world clocks", () =>
        {
            UpdateClock();
            Smoke.Equal(8, _zones.Items.Count, "zones");
            Smoke.Check(_zones.Items[0].SubItems[1].Text.Length > 0, "times");
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _clockTimer.Dispose();
            _countdown.Dispose();
        }

        base.Dispose(disposing);
    }
}
