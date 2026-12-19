// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// What the automation of the modern value and input controls shares (KpiPanel, MeterBar, RadialGauge, ChipLabel,
// CommandPalette, QueryBuilder, DropZone, MediaPlayerView; their *.Automation.cs files): pages of rows built from
// what a control draws, the columns asked for, numbers given as text.
internal static partial class NTAutomation
{
    /// <summary>
    ///  A page of rows a control draws itself: the columns asked for (by name or index), the displayed values and, on
    ///  request, the values behind them (<paramref name="values"/>, else the displayed ones), and the details with the
    ///  kind of control.
    /// </summary>
    internal static AutomationDataPage ValuesPage(string kind, string[] columns, IReadOnlyList<object?[]> displayed, IReadOnlyList<object?[]>? values,
        int offset, int limit, AutomationDataOptions options, Dictionary<string, object?>? details = null)
    {
        int[] shown = [.. Enumerable.Range(0, columns.Length).Where(i => Wanted(options.Columns, columns[i], columns[i], i))];
        var rows = new List<IReadOnlyList<object?>>();
        var raw = options.UnderlyingValues ? new List<IReadOnlyList<object?>>() : null;
        for (int r = Math.Max(0, offset); r < Math.Min(displayed.Count, offset + limit); r++)
        {
            rows.Add([.. shown.Select(c => Cell(displayed[r][c]))]);
            raw?.Add([.. shown.Select(c => Cell((values ?? displayed)[r][c]))]);
        }

        details ??= [];
        details["kind"] = kind;
        return new AutomationDataPage([.. shown.Select(c => columns[c])], rows, displayed.Count) { Values = raw, Details = details };
    }

    /// <summary>A number argument that must be given (a number, or its invariant text).</summary>
    internal static double ValuesNumber(IReadOnlyDictionary<string, object?> arguments, string name) => Required(arguments, name) switch
    {
        double d => d,
        string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) => parsed,
        string s => throw new NTAutomationException($"the argument '{name}' must be a number, not '{s}'"),
        IConvertible c => c.ToDouble(CultureInfo.InvariantCulture),
        var other => throw new NTAutomationException($"the argument '{name}' must be a number, not '{other}'"),
    };

    /// <summary>A value of an enumeration by name (case does not matter), or a reason listing the names.</summary>
    internal static T ValuesEnum<T>(string text, string what) where T : struct, Enum
        => Enum.TryParse(text.Replace(" ", "", StringComparison.Ordinal).Replace("_", "", StringComparison.Ordinal), ignoreCase: true, out T value) && Enum.IsDefined(value)
            ? value
            : throw new NTAutomationException($"unknown {what} '{text}' ({string.Join(", ", Enum.GetNames<T>())})");

    /// <summary>The middle of a control's client area minus a part of it (an icon, a close button), for a real click on the rest.</summary>
    internal static Rectangle ValuesWithout(Rectangle client, Rectangle part, bool rightToLeft)
    {
        if (part.IsEmpty)
        {
            return client;
        }

        // The part is in a corner or at an end: the rest is what is below it, or beside it.
        if (part.Bottom < client.Bottom - 8 && part.Height < client.Height / 2)
        {
            return Rectangle.FromLTRB(client.Left, part.Bottom, client.Right, client.Bottom);
        }

        return rightToLeft
            ? Rectangle.FromLTRB(part.Right, client.Top, client.Right, client.Bottom)
            : Rectangle.FromLTRB(client.Left, client.Top, part.Left, client.Bottom);
    }
}
