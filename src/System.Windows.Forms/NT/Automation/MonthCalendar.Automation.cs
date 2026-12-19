// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a month calendar and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class MonthCalendar : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_automationDate = NTAutomation.Parameter("date", typeof(string), "The date, yyyy-MM-dd.");

    private static readonly NTAutomationActions s_monthCalendarActions = new(
        NTAutomationActions.Action<MonthCalendar>("select_date", "Selects a day (DateChanged runs) and shows its month.", [s_automationDate], (m, a) =>
        {
            DateTime date = m.NTAutomationDate(a, "date");
            return m.NTAutomationSelect(date, date);
        }),
        NTAutomationActions.Action<MonthCalendar>("select_range", "Selects the days from start to end (at most MaxSelectionCount days).",
            [NTAutomation.Parameter("start", typeof(string), "The first day, yyyy-MM-dd."), NTAutomation.Parameter("end", typeof(string), "The last day, yyyy-MM-dd.")], (m, a) =>
        {
            DateTime start = m.NTAutomationDate(a, "start");
            DateTime end = m.NTAutomationDate(a, "end");
            if (end < start)
            {
                throw new NTAutomationException($"the range ends ({NTAutomation.Iso(end)}) before it starts ({NTAutomation.Iso(start)})");
            }

            if ((end - start).Days + 1 > m.MaxSelectionCount)
            {
                throw new NTAutomationException($"the range has {(end - start).Days + 1} days: the calendar selects at most {m.MaxSelectionCount} (MaxSelectionCount)");
            }

            return m.NTAutomationSelect(start, end);
        }),
        NTAutomationActions.Action<MonthCalendar>("click_date", "A real click on a day's cell (its month shown first): DateSelected and DateChanged run as for the user.",
            [s_automationDate], (m, a) => m.NTAutomationClickDate(m.NTAutomationDate(a, "date"))));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_monthCalendarActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_monthCalendarActions.Invoke(this, action, arguments);

    /// <summary>The selection, the range of days allowed and today; the bold days and the days shown in the details.</summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit)
    {
        SelectionRange shown = GetDisplayRange(visible: true);
        return NTAutomation.SingleRow(offset, limit, "MonthCalendar",
            [
                ("SelectionStart", NTAutomation.Iso(SelectionStart, time: false)), ("SelectionEnd", NTAutomation.Iso(SelectionEnd, time: false)),
                ("MinDate", NTAutomation.Iso(MinDate, time: false)), ("MaxDate", NTAutomation.Iso(MaxDate, time: false)), ("TodayDate", NTAutomation.Iso(TodayDate, time: false)),
            ],
            new()
            {
                ["max_selection_count"] = MaxSelectionCount,
                ["displayed"] = new Dictionary<string, object?> { ["start"] = NTAutomation.Iso(shown.Start, time: false), ["end"] = NTAutomation.Iso(shown.End, time: false) },
                ["bolded_dates"] = BoldedDates.Select(d => NTAutomation.Iso(d, time: false)).ToArray(),
                ["annually_bolded_dates"] = AnnuallyBoldedDates.Select(d => d.ToString("MM-dd", Globalization.CultureInfo.InvariantCulture)).ToArray(),
                ["monthly_bolded_dates"] = MonthlyBoldedDates.Select(d => d.Day).Distinct().Order().ToArray(),
            });
    }

    private DateTime NTAutomationDate(IReadOnlyDictionary<string, object?> arguments, string name)
    {
        (DateTime value, bool hasDate, _) = NTAutomation.DateAndTime(arguments, name);
        if (!hasDate)
        {
            throw new NTAutomationException($"the argument '{name}' must be a date yyyy-MM-dd");
        }

        return NTAutomation.DateInRange(value.Date, MinDate.Date, MaxDate.Date);
    }

    private Dictionary<string, object?> NTAutomationSelect(DateTime start, DateTime end)
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the calendar '{Name}' is disabled");
        }

        SetSelectionRange(start, end);
        return new Dictionary<string, object?> { ["start"] = NTAutomation.Iso(SelectionStart, time: false), ["end"] = NTAutomation.Iso(SelectionEnd, time: false) };
    }

    /// <summary>
    ///  A real click on the cell of a day: the month view and the day's month shown, the cell found by the calendar's own
    ///  hit test (so the click lands where the user's would). Used by the date picker's drop-down calendar too.
    /// </summary>
    internal Dictionary<string, object?> NTAutomationClickDate(DateTime date)
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the calendar '{Name}' is disabled");
        }

        date = date.Date;
        NTSetView(NTCalendarView.Month, date);
        NTEnsureMonthVisible(date);
        if (NTFindDayCell(date) is not { } cell)
        {
            throw new NTAutomationException($"the day {NTAutomation.Iso(date)} is not shown by the calendar");
        }

        NTAutomation.Click(this, cell, twice: false);
        return new Dictionary<string, object?> { ["clicked"] = NTAutomation.Iso(date), ["start"] = NTAutomation.Iso(SelectionStart, time: false), ["end"] = NTAutomation.Iso(SelectionEnd, time: false) };
    }

    /// <summary>The cell of a day of the current month view, as the hit test sees it (a day of the month, not a trailing one).</summary>
    private Rectangle? NTFindDayCell(DateTime date)
    {
        Rectangle? trailing = null;
        for (int calendar = 0; calendar < NTCalendarCount; calendar++)
        {
            for (int cell = 0; cell < 42; cell++)
            {
                Rectangle bounds = NTCellBounds(calendar, cell);
                NTHit hit = NTHitTest(new Point(bounds.X + bounds.Width / 2, bounds.Y + Math.Min(bounds.Height / 2, 12)));
                if (hit.Date.Date == date && hit.Area is HitArea.Date)
                {
                    return bounds;
                }

                if (hit.Date.Date == date && hit.Area is HitArea.PrevMonthDate or HitArea.NextMonthDate)
                {
                    trailing ??= bounds;
                }
            }
        }

        return trailing;
    }
}
