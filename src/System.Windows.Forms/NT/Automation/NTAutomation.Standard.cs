// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what the automation of the standard controls shares (check boxes, ranges, dates, tool strips, splitters,
// link labels, the property grid; their *.Automation.cs files): one-row pages, values in a range, dates as ISO text.
internal static partial class NTAutomation
{
    /// <summary>The argument that names a check state (checked, unchecked, indeterminate).</summary>
    internal static readonly AutomationActionParameter s_stateParameter = Parameter("state", typeof(string), "checked (default), unchecked or indeterminate.", required: false);

    /// <summary>
    ///  A page of one row: what a control that shows one value (a check box, a track bar, a date picker) has, so that
    ///  <c>data</c> answers the same way for it as for a list. The row is there only from offset 0.
    /// </summary>
    internal static AutomationDataPage SingleRow(int offset, int limit, string kind, (string Column, object? Value)[] cells, Dictionary<string, object?>? details = null)
    {
        details ??= [];
        details["kind"] = kind;
        IReadOnlyList<IReadOnlyList<object?>> rows = offset <= 0 && limit > 0 ? [[.. cells.Select(c => Cell(c.Value))]] : [];
        return new AutomationDataPage([.. cells.Select(c => c.Column)], rows, 1) { Details = details };
    }

    /// <summary>A page of the rows a control has computed: those from <paramref name="offset"/>, at most <paramref name="limit"/>.</summary>
    internal static AutomationDataPage RowsPage(string[] columns, List<object?[]> all, int offset, int limit, Dictionary<string, object?> details)
    {
        var rows = new List<IReadOnlyList<object?>>();
        for (int i = Math.Max(0, offset); i < Math.Min(all.Count, offset + limit); i++)
        {
            rows.Add([.. all[i].Select(Cell)]);
        }

        return new AutomationDataPage(columns, rows, all.Count) { Details = details };
    }

    /// <summary>A number in a range: out of it, the request fails (rather than being clamped) so that the caller knows.</summary>
    internal static int InRange(int value, int minimum, int maximum, string what)
        => value >= minimum && value <= maximum ? value : throw new NTAutomationException($"{what} {value} is out of range ({minimum} to {maximum})");

    /// <summary>A date and time as automation gives it: ISO 8601, invariant (yyyy-MM-dd, with the time when there is one).</summary>
    internal static string Iso(DateTime value, bool time = true)
        => value.ToString(time && value.TimeOfDay != TimeSpan.Zero ? "yyyy-MM-dd'T'HH:mm:ss" : "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static readonly string[] s_dateFormats =
    [
        "yyyy-MM-dd", "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.fff", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss",
    ];

    private static readonly string[] s_timeFormats = ["HH:mm", "HH:mm:ss"];

    /// <summary>
    ///  A date argument: ISO yyyy-MM-dd, optionally with a time (THH:mm[:ss]), or a time alone (HH:mm[:ss]). Whether a time
    ///  was given tells the date controls whether to keep the time of day they had (as the user's choice of a day does).
    /// </summary>
    internal static (DateTime Value, bool HasDate, bool HasTime) DateAndTime(IReadOnlyDictionary<string, object?> arguments, string name)
    {
        object given = Required(arguments, name);
        if (given is DateTime date)
        {
            return (date, true, date.TimeOfDay != TimeSpan.Zero);
        }

        string text = (Convert.ToString(given, CultureInfo.InvariantCulture) ?? "").Trim();
        if (DateTime.TryParseExact(text, s_dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed))
        {
            return (parsed, true, text.Length > 10);
        }

        if (DateTime.TryParseExact(text, s_timeFormats, CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out parsed))
        {
            return (parsed, false, true);
        }

        throw new NTAutomationException($"the argument '{name}' must be a date yyyy-MM-dd (optionally with a time THH:mm[:ss]), not '{text}'");
    }

    /// <summary>A date in the range a date control allows, else the request fails with the range.</summary>
    internal static DateTime DateInRange(DateTime value, DateTime minimum, DateTime maximum)
        => value >= minimum && value <= maximum ? value
            : throw new NTAutomationException($"{Iso(value)} is out of range ({Iso(minimum)} to {Iso(maximum)})");

    /// <summary>Whether a text names a thing by its text as displayed (the mnemonic '&amp;' and a trailing '...' ignored) or its name.</summary>
    internal static bool Names(string wanted, string? text, string? name)
        => (text is not null && (text == wanted || Plain(text).Equals(Plain(wanted), StringComparison.OrdinalIgnoreCase)))
            || (!string.IsNullOrEmpty(name) && name.Equals(wanted, StringComparison.OrdinalIgnoreCase));
}
