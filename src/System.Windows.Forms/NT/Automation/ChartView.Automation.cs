// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a chart and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class ChartView : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_chartSeries = NTAutomation.Parameter("series", typeof(object), "The series: its index or name (default: the first).", required: false);
    private static readonly AutomationActionParameter s_chartPoint = NTAutomation.Parameter("point", typeof(object), "The point: its index in the series, or its category (X) as displayed.");

    private static readonly NTAutomationActions s_chartViewActions = new(
        NTAutomationActions.Action<ChartView>("select_point", "Inspects a point as the arrow keys do: it is highlighted and its tooltip shown (Enter would activate it).",
            [s_chartSeries, s_chartPoint], (c, a) =>
        {
            Hit hit = c.NTAutomationHit(a);
            c.SetHover(hit);
            return c.NTAutomationDescribe(hit);
        }),
        NTAutomationActions.Action<ChartView>("click_point", "A real click on a point, bar or slice (PointClick, SliceClick or StageClick).",
            [s_chartSeries, s_chartPoint], (c, a) =>
        {
            Hit hit = c.NTAutomationHit(a);
            NTAutomation.Click(c, NTAutomation.Around(new PointF(hit.CX, hit.CY)), twice: false);
            return c.NTAutomationDescribe(hit);
        }),
        NTAutomationActions.Action<ChartView>("toggle_series", "Shows or hides a series as its legend item does (LegendItemClick).",
            [NTAutomation.Parameter("series", typeof(object), "The series: its index or name."),
                NTAutomation.Parameter("visible", typeof(bool), "Shown (true) or hidden (false); none: the other way round.", required: false)], (c, a) =>
        {
            int series = c.NTAutomationSeries(NTAutomation.Required(a, "series"));
            ChartSeries s = c.Series[series];
            if (s.Visible != NTAutomation.Bool(a, "visible", !s.Visible))
            {
                if (!c.Enabled)
                {
                    throw new NTAutomationException("the chart is disabled");
                }

                c.Activate(new Hit { Series = series, Index = -1, Kind = "legend" });
            }

            return new Dictionary<string, object?> { ["series"] = c.SeriesName(s, series), ["visible"] = s.Visible };
        }),
        NTAutomationActions.Action<ChartView>("reset_zoom", "Resets the zoom to the configured axis bounds (as a double click or Escape does).", [], (c, a) =>
        {
            c.ResetZoom();
            return null;
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_chartViewActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_chartViewActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>
    ///  One row per point of every series: the series, the point's index, X (its category, or its value as the X axis
    ///  shows it), Y (as its axis shows it), the range and size values the series has, and whether it is shown. Details:
    ///  the chart types, the series (name, type, color, visible), the axes, the legend, the inspected point.
    /// </summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        ChartPoint[][] points = RenderedPoints;
        int count = Math.Min(points.Length, Series.Count);
        bool ranges = Enumerable.Range(0, count).Any(i => points[i].Any(p => p.Low.HasValue || p.High.HasValue || p.Open.HasValue || p.Close.HasValue));
        bool sizes = Enumerable.Range(0, count).Any(i => Series[i].ChartType == ChartType.Bubble);
        List<NTAutomation.Column> columns =
        [
            new("Series", "The series' name."),
            new("Point", "The point's index in its series (what the actions take)."),
            new("X", "The category, or the X value as the axis shows it."),
            new("Y", "The value as its axis shows it."),
        ];
        if (ranges)
        {
            columns.AddRange([new("Low", "The low value."), new("High", "The high value."), new("Open", "The open value."), new("Close", "The close value.")]);
        }

        if (sizes)
        {
            columns.Add(new("Size", "The bubble size."));
        }

        columns.Add(new("Visible", "Whether the point is shown (its series visible, its slice not hidden from the legend)."));

        int[] starts = new int[count + 1];
        for (int i = 0; i < count; i++)
        {
            starts[i + 1] = starts[i] + points[i].Length;
        }

        var details = new Dictionary<string, object?>
        {
            ["title"] = Title,
            ["chart_types"] = Series.Select(s => s.ChartType.ToString()).Distinct().ToArray(),
            ["series"] = Enumerable.Range(0, Series.Count).Select(i => new Dictionary<string, object?>
            {
                ["index"] = i,
                ["name"] = SeriesName(Series[i], i),
                ["type"] = Series[i].ChartType.ToString(),
                ["color"] = System.Drawing.ColorTranslator.ToHtml(SeriesColor(Series[i], i)),
                ["visible"] = Series[i].Visible,
                ["secondary_axis"] = Series[i].SecondaryAxis,
                ["points"] = i < points.Length ? points[i].Length : 0,
            }).ToArray(),
            ["axes"] = new Dictionary<string, object?> { ["x"] = Axis(XAxis), ["y"] = Axis(YAxis), ["y2"] = Axis(Y2Axis) },
            ["legend"] = new Dictionary<string, object?> { ["position"] = Legend.ToString(), ["items"] = LegendItems() },
            ["zoomed"] = IsZoomed,
            ["current"] = _hover is { Index: >= 0 } hover && hover.Kind is not ("legend" or "sliceLegend") ? new Dictionary<string, object?> { ["series"] = hover.Series, ["point"] = hover.Index } : null,
        };
        if (_dataError is not null)
        {
            details["error"] = _dataError;
        }

        return NTAutomation.Table([.. columns], starts[count], offset, limit, options, "chart", Row, details);

        (object?[], object?[]?) Row(int flat)
        {
            int si = 0;
            while (starts[si + 1] <= flat)
            {
                si++;
            }

            int pi = flat - starts[si];
            ChartSeries s = Series[si];
            ChartPoint p = points[si][pi];
            ChartAxis axis = s.SecondaryAxis ? Y2Axis : YAxis;
            bool visible = s.Visible && !_hiddenSlices.Contains((si, pi));
            var shown = new List<object?> { SeriesName(s, si), pi, p.X is double x ? FormatValue(x, XAxis) : p.Category, FormatValue(p.Y ?? p.Value, axis) };
            var raw = new List<object?> { SeriesName(s, si), pi, p.X.HasValue ? p.X.Value : p.Category, p.Y ?? p.Value };
            if (ranges)
            {
                foreach (double? value in (ReadOnlySpan<double?>)[p.Low, p.High, p.Open, p.Close])
                {
                    shown.Add(value is double v ? FormatValue(v, axis) : null);
                    raw.Add(value);
                }
            }

            if (sizes)
            {
                shown.Add(p.Size);
                raw.Add(p.Size);
            }

            shown.Add(visible);
            raw.Add(visible);
            return ([.. shown], [.. raw]);
        }

        static Dictionary<string, object?> Axis(ChartAxis axis)
            => new() { ["title"] = axis.Title, ["min"] = axis.Min, ["max"] = axis.Max, ["format"] = axis.Format };
    }

    private Dictionary<string, object?>[] LegendItems()
    {
        var items = new List<Dictionary<string, object?>>();
        if (Legend == ChartLegend.Hidden)
        {
            return [];
        }

        for (int i = 0; i < Series.Count; i++)
        {
            ChartSeries s = Series[i];
            if (s_categoricalTypes.Contains(s.ChartType))
            {
                ChartPoint[] points = Points(i);
                for (int p = 0; p < points.Length; p++)
                {
                    items.Add(new() { ["text"] = points[p].Category, ["series"] = i, ["point"] = p, ["hidden"] = !s.Visible || _hiddenSlices.Contains((i, p)) });
                }
            }
            else
            {
                items.Add(new() { ["text"] = SeriesName(s, i), ["series"] = i, ["hidden"] = !s.Visible });
            }
        }

        return [.. items];
    }

    private int NTAutomationSeries(object? series)
        => series is null
            ? Series.Count > 0 ? 0 : throw new NTAutomationException("the chart has no series")
            : NTAutomation.Pick(Series.Count, series, "series", i => Series[i].Name, i => SeriesName(Series[i], i));

    /// <summary>The drawn hit region of a point (the chart is rendered first, so that it is that of the current size and data).</summary>
    private Hit NTAutomationHit(IReadOnlyDictionary<string, object?> arguments)
    {
        int series = NTAutomationSeries(arguments.TryGetValue("series", out object? s) ? s : null);
        ChartPoint[] points = RenderedPoints[series];
        int point = NTAutomation.Pick(points.Length, NTAutomation.Required(arguments, "point"), "point",
            i => points[i].Category, i => points[i].X is double x ? FormatValue(x, XAxis) : null);
        using (RenderBitmap())
        {
        }

        return _hits.FirstOrDefault(h => h.Series == series && h.Index == point && h.Kind is not ("legend" or "sliceLegend"))
            ?? throw new NTAutomationException($"the point {point} of '{SeriesName(Series[series], series)}' is not drawn (its series is hidden, or it is zoomed out of view)");
    }

    private Dictionary<string, object?> NTAutomationDescribe(Hit hit)
    {
        ChartPoint point = RenderedPoints[hit.Series][hit.Index];
        return new Dictionary<string, object?>
        {
            ["series"] = SeriesName(Series[hit.Series], hit.Series),
            ["point"] = hit.Index,
            ["x"] = point.X is double x ? FormatValue(x, XAxis) : point.Category,
            ["y"] = FormatValue(point.Y ?? point.Value, Series[hit.Series].SecondaryAxis ? Y2Axis : YAxis),
            ["kind"] = hit.Kind,
        };
    }
}
