// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what the automation of the modern data views shares (ChartView, Sparkline, HeatmapCalendar, GanttView,
// SchedulerView, OrgChart, MapView, DiffViewer; their *.Automation.cs files): pages of the rows they draw themselves,
// items by index, id or text, dates and numbers as arguments.
internal static partial class NTAutomation
{
    /// <summary>A column of a <see cref="Table"/>: its name and what it holds.</summary>
    internal readonly record struct Column(string Name, string Description);

    /// <summary>
    ///  A page of rows a control draws itself: the columns asked for (by name or index), the displayed values of each row
    ///  and, on request, the values behind them. <paramref name="row"/> gives the displayed values and the raw values (or
    ///  <see langword="null"/>: the same) of a row, one per column. <paramref name="details"/> gets "kind" and "columns".
    /// </summary>
    internal static AutomationDataPage Table(Column[] columns, int count, int offset, int limit, AutomationDataOptions options, string kind,
        Func<int, (object?[] Shown, object?[]? Raw)> row, Dictionary<string, object?>? details = null)
    {
        int[] shown = [.. Enumerable.Range(0, columns.Length).Where(c => Wanted(options.Columns, columns[c].Name, columns[c].Name, c))];
        if (shown.Length == 0)
        {
            throw new NTAutomationException($"no column {string.Join(", ", options.Columns!)} (columns: {string.Join(", ", columns.Select(c => c.Name))})");
        }

        var rows = new List<IReadOnlyList<object?>>();
        var values = options.UnderlyingValues ? new List<IReadOnlyList<object?>>() : null;
        for (int i = Math.Max(0, offset); i < Math.Min(count, offset + Math.Max(0, limit)); i++)
        {
            (object?[] display, object?[]? raw) = row(i);
            rows.Add([.. shown.Select(c => Cell(display[c]))]);
            values?.Add([.. shown.Select(c => (raw ?? display)[c] is DateTime date ? date.ToString("s", CultureInfo.InvariantCulture) : Cell((raw ?? display)[c]))]);
        }

        details ??= [];
        details["kind"] = kind;
        details["columns"] = shown.Select(c => new Dictionary<string, object?> { ["index"] = c, ["name"] = columns[c].Name, ["description"] = columns[c].Description }).ToArray();
        return new AutomationDataPage([.. shown.Select(c => columns[c].Name)], rows, count) { Values = values, Details = details };
    }

    /// <summary>
    ///  An item by index (a number), else by one of its names in order (an id, a text; exact, then ignoring case), else by
    ///  a text that is an index.
    /// </summary>
    internal static int Pick(int count, object item, string what, params Func<int, string?>[] names)
    {
        if (item is int or long or short or double or float or decimal)
        {
            int index = Convert.ToInt32(item, CultureInfo.InvariantCulture);
            return index >= 0 && index < count ? index : throw new NTAutomationException($"{what} {index} is out of range ({count} in all)");
        }

        string wanted = Convert.ToString(item, CultureInfo.InvariantCulture) ?? "";
        foreach (StringComparison comparison in (ReadOnlySpan<StringComparison>)[StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase])
        {
            foreach (Func<int, string?> name in names)
            {
                for (int i = 0; i < count; i++)
                {
                    if (string.Equals(name(i), wanted, comparison))
                    {
                        return i;
                    }
                }
            }
        }

        if (int.TryParse(wanted, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && parsed >= 0 && parsed < count)
        {
            return parsed;
        }

        throw new NTAutomationException($"no {what} '{wanted}' ({count} in all)");
    }

    /// <summary>A date argument: a date, or a text (ISO 8601 such as 2026-03-01, or as the current culture writes it).</summary>
    internal static DateTime Date(IReadOnlyDictionary<string, object?> arguments, string name) => Required(arguments, name) switch
    {
        DateTime date => date,
        DateTimeOffset offset => offset.DateTime,
        DateOnly day => day.ToDateTime(TimeOnly.MinValue),
        var other => DateTime.TryParse(Convert.ToString(other, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed)
            || DateTime.TryParse(Convert.ToString(other, CultureInfo.CurrentCulture), CultureInfo.CurrentCulture, DateTimeStyles.None, out parsed)
            ? parsed
            : throw new NTAutomationException($"the argument '{name}' must be a date (2026-03-01), not '{other}'"),
    };

    /// <summary>A number argument that may be missing.</summary>
    internal static double? Number(IReadOnlyDictionary<string, object?> arguments, string name)
    {
        if (!arguments.TryGetValue(name, out object? value) || value is null)
        {
            return null;
        }

        return value switch
        {
            string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) => parsed,
            IConvertible c and not string => c.ToDouble(CultureInfo.InvariantCulture),
            _ => throw new NTAutomationException($"the argument '{name}' must be a number, not '{value}'"),
        };
    }

    /// <summary>A date as a page of data shows it: the short date, with the time when it has one.</summary>
    internal static string DateText(DateTime date)
        => date.TimeOfDay == TimeSpan.Zero ? date.ToString("d", CultureInfo.CurrentCulture) : date.ToString("g", CultureInfo.CurrentCulture);

    /// <summary>A rectangle of a few pixels around a point (a real click on it lands on the point).</summary>
    internal static Rectangle Around(PointF point) => new((int)Math.Round(point.X) - 1, (int)Math.Round(point.Y) - 1, 3, 3);
}
