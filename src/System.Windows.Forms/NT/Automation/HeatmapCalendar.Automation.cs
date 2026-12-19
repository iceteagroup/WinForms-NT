// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a heatmap calendar and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class HeatmapCalendar : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_heatmapDate = NTAutomation.Parameter("date", typeof(object), "The day: a date (2026-03-01), or its index from StartDate (a number).");

    private static readonly NTAutomationActions s_heatmapActions = new(
        NTAutomationActions.Action<HeatmapCalendar>("select_date", "Makes a day the active one, as the arrow keys do (scrolled into view; Enter would click it).", [s_heatmapDate], (h, a) =>
        {
            int index = h.NTAutomationDay(a, "date");
            h._active = index;
            h._anchor = h._end = -1;
            h.NTAutomationScrollTo(index);
            h.Invalidate();
            return h.NTAutomationDescribe(index);
        }),
        NTAutomationActions.Action<HeatmapCalendar>("click_date", "A real click on a day's cell, scrolled into view first (CellClick).", [s_heatmapDate], (h, a) =>
        {
            int index = h.NTAutomationDay(a, "date");
            h.NTAutomationScrollTo(index);
            NTAutomation.Click(h, h.CellBounds(index), twice: false);
            return h.NTAutomationDescribe(index);
        }),
        NTAutomationActions.Action<HeatmapCalendar>("select_range", "Selects a range of days, as Shift and the arrow keys do (RangeSelected).",
            [NTAutomation.Parameter("start", typeof(object), "The first day: a date or an index."), NTAutomation.Parameter("end", typeof(object), "The last day: a date or an index.")], (h, a) =>
        {
            int first = h.NTAutomationDay(a, "start"), last = h.NTAutomationDay(a, "end");
            h._anchor = first;
            h._active = h._end = last;
            h.NTAutomationScrollTo(last);
            h.RaiseRange(first, last);
            h.Invalidate();
            return new Dictionary<string, object?> { ["start"] = h.StartDate.AddDays(Math.Min(first, last)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["end"] = h.StartDate.AddDays(Math.Max(first, last)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) };
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_heatmapActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_heatmapActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>
    ///  One row per day of the range: its date, its value (the sum of the records of that day, as the tooltip shows it) and
    ///  its intensity level (0: none). Details: the range, the levels, the maximum and the total, the active day.
    /// </summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        double[] days = values;
        double maximum = days.Length > 0 ? days.Max() : 0;
        var details = new Dictionary<string, object?>
        {
            ["start_date"] = startDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["end_date"] = endDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["levels"] = Levels,
            ["maximum"] = maximum,
            ["total"] = days.Sum(),
            ["days_with_value"] = days.Count(v => v > 0),
            ["active_date"] = days.Length > 0 ? startDate.AddDays(_active).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
        };

        return NTAutomation.Table(
            [new("Date", "The day."), new("Value", "The day's value (the sum of its records)."), new("Level", "The intensity band of the color (0: none, up to Levels - 1).")],
            days.Length, offset, limit, options, "heatmap-calendar",
            i => ([NTAutomation.DateText(startDate.AddDays(i)), days[i], Level(days[i], maximum)], [startDate.AddDays(i), days[i], Level(days[i], maximum)]),
            details);
    }

    private int NTAutomationDay(IReadOnlyDictionary<string, object?> arguments, string name)
    {
        object value = NTAutomation.Required(arguments, name);
        int index = value is int or long or short ? Convert.ToInt32(value, CultureInfo.InvariantCulture)
            : value is string text && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed
            : (NTAutomation.Date(arguments, name).Date - startDate).Days;
        return index >= 0 && index < values.Length
            ? index
            : throw new NTAutomationException($"{value} is not in the calendar ({startDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} to {endDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)})");
    }

    private void NTAutomationScrollTo(int index)
    {
        Rectangle cell = CellBounds(index);
        if (cell.Left < 0 || cell.Right > ClientSize.Width)
        {
            ScrollTo(_scrollX + cell.Left - Math.Max(0, (ClientSize.Width - cell.Width) / 2));
        }
    }

    private Dictionary<string, object?> NTAutomationDescribe(int index)
        => new() { ["date"] = startDate.AddDays(index).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["value"] = values[index], ["level"] = Level(values[index], values.Max()) };
}
