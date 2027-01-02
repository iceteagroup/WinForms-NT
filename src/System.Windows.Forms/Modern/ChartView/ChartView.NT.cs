// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

// Painting and interaction of ChartView, a port of the SVG renderer of wisej.web.ChartView.js to System.Drawing:
// title, interactive legend, axes and gridlines, annotations, the cartesian series (line, area, column, bar,
// stacked, waterfall, candlestick, scatter, bubble, range area) and the radial ones (pie, donut, polar area, radar,
// funnel, treemap, heatmap), the crosshair and the in-plot tooltip, drag zoom and keyboard inspection.
public partial class ChartView
{
    private static readonly ChartType[] s_radialTypes = [ChartType.Pie, ChartType.Donut, ChartType.Radar, ChartType.PolarArea, ChartType.Funnel, ChartType.Treemap, ChartType.Heatmap];
    private static readonly ChartType[] s_categoricalTypes = [ChartType.Pie, ChartType.Donut, ChartType.PolarArea];

    private readonly List<Hit> _hits = [];
    private readonly HashSet<(int, int)> _exploded = [];
    private readonly HashSet<(int, int)> _hiddenSlices = [];
    private bool _dataDirty = true;
    private string? _dataError;
    private Hit? _hover;
    private string? _tooltipText;
    private Zoom? _zoom;
    private Drag? _drag;
    private Point? _down;
    private Geo? _geometry;
    private VisualAnimation _fade = null!;

    private sealed class Hit
    {
        public int Series;
        public int Index;
        public string Kind = "point";
        public float CX, CY;
        public RectangleF Rect;
        public bool IsArc;
        public float ArcX, ArcY, From, Sweep, Radius, Inner;
    }

    private sealed class AxisScale
    {
        public double Min, Max;
        public Func<double, float> Map = _ => 0;
        public Func<float, double> Inverse = _ => 0;
    }

    private sealed class Geo
    {
        public RectangleF Plot;
        public AxisScale X = new(), Y = new(), Y2 = new();
        public List<string> Categories = [];
        public bool Cartesian, Bars, NumericX, Clear;
        public Dictionary<string, double> Totals = [], Positive = [], Negative = [];
        public Color Grid, Label, Text, Background;
    }

    private sealed record Zoom(double? XMin, double? XMax, double? YMin, double? YMax, double? Y2Min, double? Y2Max);

    private sealed class Drag
    {
        public float X, Y, ToX, ToY;
    }

    private void InitializeNT()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
        _fade = new VisualAnimation(this, 180);
    }

    private void DataChanged()
    {
        _dataDirty = true;
        _hover = null;
        _tooltipText = null;
        if (Animated && IsHandleCreated)
        {
            _fade.Start();
        }

        Invalidate();
    }

    private void DisposeNT() => _fade.Dispose();

    /// <summary>The points of each series as last rendered (data binding resolved).</summary>
    internal ChartPoint[][] RenderedPoints
    {
        get
        {
            EnsureData();
            return renderedPoints;
        }
    }

    private void EnsureData()
    {
        if (!_dataDirty)
        {
            return;
        }

        _dataDirty = false;
        try
        {
            renderedPoints = [.. Series.Select(series => ChartData.Points(series, DataSource))];
            _dataError = null;
        }
        catch (ArgumentException ex)
        {
            renderedPoints = [.. Series.Select(_ => Array.Empty<ChartPoint>())];
            _dataError = ex.Message;
        }
    }

    internal static Color ToneColor(ChartTone tone) => tone switch
    {
        ChartTone.Success => ModernTheme.Get("ChartView.Success", "#00B85A", "#22C77F"),
        ChartTone.Warning => ModernTheme.Get("ChartView.Warning", "#F59A23", "#F5A83F"),
        ChartTone.Danger => ModernTheme.Get("ChartView.Danger", "#F22D3D", "#F25C6A"),
        ChartTone.Neutral => ModernTheme.Get("ChartView.Neutral", "#9AA4BA", "#8A96AB"),
        _ => ModernTheme.Get("ChartView.Primary", "#4F46E5", "#7C75FF"),
    };

    private static Color TealColor => ModernTheme.Get("ChartView.Teal", "#007F7C", "#2BB5B0");

    private Color SeriesColor(ChartSeries series, int index, int? pointIndex = null)
    {
        if (!series.Color.IsEmpty)
        {
            return series.Color;
        }

        if (series.Tone != ChartTone.Primary)
        {
            return ToneColor(series.Tone);
        }

        int key = pointIndex ?? index;
        if (palette.Length > 0)
        {
            return palette[key % palette.Length];
        }

        if (tonePalette.Length > 0)
        {
            return ToneColor(tonePalette[key % tonePalette.Length]);
        }

        Color[] defaults = [ToneColor(ChartTone.Primary), TealColor, ToneColor(ChartTone.Warning), ToneColor(ChartTone.Neutral), ToneColor(ChartTone.Danger), ToneColor(ChartTone.Success)];
        return defaults[key % defaults.Length];
    }

    private string SeriesName(ChartSeries series, int index)
        => series.Name.Length > 0 ? series.Name : VisualText.Format(VisualText.Get("ChartViewDefaultSeriesText", SeriesText), index + 1);

    private static string PointLabel(ChartSeries series, ChartPoint point)
        => VisualText.Format(series.LabelFormat, point.Value, point.Category);

    private static string TileLabel(ChartSeries series, ChartPoint point)
        => VisualText.Format(series.LabelTemplate, point.Value, point.Category, point.ColorValue);

    /// <summary>Formats an axis value (the axis Format: N/F/P/C with decimals, a date pattern, another .NET numeric format, or 5 significant digits).</summary>
    internal static string FormatValue(double value, ChartAxis? axis)
    {
        string format = axis?.Format ?? "";
        CultureInfo culture = CultureInfo.CurrentCulture;
        if (format.Length > 0 && "nNfFpPcC".Contains(format[0]) && format[1..].All(char.IsDigit))
        {
            int decimals = format.Length == 1 ? 2 : Math.Min(15, int.Parse(format[1..], CultureInfo.InvariantCulture));
            char kind = char.ToLowerInvariant(format[0]);
            string result = (kind == 'p' ? value * 100 : value).ToString((kind == 'f' ? "F" : "N") + decimals, culture);
            return kind == 'p' ? result + "%" : kind == 'c' ? culture.NumberFormat.CurrencySymbol + result : result;
        }

        if (format.IndexOfAny(['y', 'M', 'd']) >= 0)
        {
            DateTime date = DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Clamp(value, -62135596800000, 253402300799000)).UtcDateTime;
            return date.ToString(format, culture);
        }

        // NT: any other .NET numeric format (custom such as "#,0' k'", or standard such as "E2").
        if (format.Length > 0)
        {
            return value.ToString(format, culture);
        }

        if (value == 0)
        {
            return "0";
        }

        double magnitude = Math.Pow(10, Math.Floor(Math.Log10(Math.Abs(value))) - 4);
        double rounded = Math.Round(value / magnitude) * magnitude;
        return rounded.ToString("#,0.###", culture);
    }

    private static AxisScale CreateScale(IEnumerable<double> source, ChartAxis axis, double autoPadding, bool zero, float start, float end, double? zoomMin, double? zoomMax)
    {
        double[] values = [.. source.Where(double.IsFinite)];
        double low = values.Length > 0 ? values.Min() : 0, high = values.Length > 0 ? values.Max() : 1;
        if (zero)
        {
            low = Math.Min(0, low);
            high = Math.Max(0, high);
        }

        if (autoPadding > 0 && high > low)
        {
            double pad = (high / 2 - low / 2) * 2 * autoPadding;
            low = Math.Max(-double.MaxValue, low - pad);
            high = Math.Min(double.MaxValue, high + pad);
        }

        if (axis.Min.HasValue) low = axis.Min.Value;
        if (axis.Max.HasValue) high = axis.Max.Value;
        if (zoomMin.HasValue) low = zoomMin.Value;
        if (zoomMax.HasValue) high = zoomMax.Value;
        if (high <= low)
        {
            double gap = Math.Max(1, Math.Abs(low) * 0.1);
            low = Math.Max(-double.MaxValue, low - gap);
            high = Math.Min(double.MaxValue, high + gap);
        }

        double norm = Math.Max(Math.Max(Math.Abs(low), Math.Abs(high)), 1), lo = low / norm, span = high / norm - lo;
        return new AxisScale
        {
            Min = low,
            Max = high,
            Map = v => (float)(start + (v / norm - lo) / span * (end - start)),
            Inverse = p => (lo + (p - start) / (end - start) * span) * norm,
        };
    }

    // Drawing primitives (SVG text is anchored at its baseline).
    private static void DrawText(Graphics g, float x, float y, string? text, Color color, float size = 11, StringAlignment anchor = StringAlignment.Near, bool bold = false)
        => VisualPaint.TextAt(g, text, VisualPaint.UIFont(size, bold ? FontStyle.Bold : FontStyle.Regular), x, y, color, anchor);

    private static void FillRect(Graphics g, float x, float y, float width, float height, Color color, float radius = 0)
        => VisualPaint.FillRound(g, color, new RectangleF(x, y, Math.Max(0, width), Math.Max(0, height)), radius);

    private static void Line(Graphics g, float x1, float y1, float x2, float y2, Color color, float[]? dash = null, float width = 1)
    {
        using Pen pen = new(color, width);
        if (dash is not null)
        {
            pen.DashPattern = [.. dash.Select(d => d / width)];
        }

        g.DrawLine(pen, x1, y1, x2, y2);
    }

    private static GraphicsPath PolyPath(IReadOnlyList<PointF> points, bool smooth, bool close = false)
    {
        GraphicsPath path = Sparkline.LinePath(points, smooth);
        if (points.Count == 1)
        {
            path.AddLine(points[0], points[0]);
        }

        if (close)
        {
            path.CloseFigure();
        }

        return path;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        double opacity = (Enabled ? 1 : 0.5) * (_fade.IsRunning ? 0.4 + 0.6 * _fade.Progress : 1);
        VisualPaint.WithOpacity(e.Graphics, ClientSize, opacity, g =>
        {
            VisualPaint.Smooth(g);
            Render(g, ClientSize.Width, ClientSize.Height);
        });

        if (VisualPaint.ShowFocus(this))
        {
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -1, -1));
        }
    }

    private void Render(Graphics g, int width, int height)
    {
        EnsureData();
        _hits.Clear();
        Geo geo = new()
        {
            Grid = ModernTheme.Get("ChartView.Grid", "#E8EDF5", "#424854"),
            Label = ModernTheme.Get("ChartView.Label", "#8490A6", "#8D99AE"),
            Text = ModernTheme.Get("ChartView.Text", "#12213A", "#E6EAF2"),
            Background = ModernTheme.Get("ChartView.Background", ModernTheme.System(KnownColor.Window), ModernTheme.System(KnownColor.Window)),
        };

        int count = Series.Count;
        List<int> visible = [.. Enumerable.Range(0, count).Where(i => Series[i].Visible && i < renderedPoints.Length && renderedPoints[i].Length > 0)];
        bool hasSecondary = visible.Any(i => Series[i].SecondaryAxis);
        bool cartesian = visible.Any(i => !s_radialTypes.Contains(Series[i].ChartType));
        List<string> legendItems = [];
        for (int i = 0; i < count; i++)
        {
            if (s_categoricalTypes.Contains(Series[i].ChartType)) legendItems.AddRange(Points(i).Select(p => p.Category));
            else legendItems.Add(SeriesName(Series[i], i));
        }

        int legendRows = 1;
        float legendWidth = 14;
        foreach (string name in legendItems)
        {
            float itemWidth = Math.Min(180, name.Length * 6 + 60);
            if (legendWidth + itemWidth > width - 10)
            {
                legendRows++;
                legendWidth = 14;
            }

            legendWidth += itemWidth;
        }

        bool bars = visible.Count > 0 && visible.All(i => Series[i].ChartType == ChartType.Bar);
        float left = bars ? 90 : cartesian ? 52 : 14;
        float right = width - (Legend == ChartLegend.Right ? 130 : hasSecondary ? 58 : 18);
        float top = 18 + (Title.Length > 0 ? 24 : 0) + (Legend == ChartLegend.Top ? 24 + (legendRows - 1) * 17 : 0);
        float bottom = height - (Legend == ChartLegend.Bottom ? 38 + legendRows * 17 : cartesian ? 43 : 18);
        right = Math.Max(left + 1, right);
        bottom = Math.Max(top + 1, bottom);
        geo.Plot = RectangleF.FromLTRB(left, top, right, bottom);
        geo.Cartesian = cartesian;
        geo.Bars = bars;
        _geometry = geo;

        // On glass, or with a transparent BackColor, the chart shows what is behind it.
        geo.Clear = NTIsClearOnMaterial || (ShouldSerializeBackColor() && BackColor.A < 255);
        if (!geo.Clear)
        {
            g.Clear(geo.Background);
        }

        if (Title.Length > 0)
        {
            DrawText(g, 14, 24, Title, geo.Text, 12, StringAlignment.Near, bold: true);
        }

        PaintLegend(g, geo, width);
        if (visible.Count == 0)
        {
            DrawText(g, width / 2f, height / 2f, _dataError ?? VisualText.Get("ChartViewDefaultEmptyState", EmptyState), geo.Label, 13, StringAlignment.Center);
            return;
        }

        List<double> xValues = [], yValues = [], y2Values = [];
        foreach (int si in visible)
        {
            ChartSeries s = Series[si];
            double running = 0;
            ChartPoint[] points = Points(si);
            for (int i = 0; i < points.Length; i++)
            {
                ChartPoint p = points[i];
                if (!geo.Categories.Contains(p.Category)) geo.Categories.Add(p.Category);
                xValues.Add(p.X ?? i);
                List<double> values = s.SecondaryAxis ? y2Values : yValues;
                double value = p.Y ?? p.Value;
                values.Add(value);
                if (s.ChartType is ChartType.RangeArea or ChartType.Candlestick)
                {
                    if (p.Low.HasValue) values.Add(p.Low.Value);
                    if (p.High.HasValue) values.Add(p.High.Value);
                }

                if (s.ChartType == ChartType.Waterfall)
                {
                    running = p.IsTotal || !s.RunningTotal ? value : running + value;
                    values.Add(running);
                }

                if (s.ChartType is ChartType.StackedColumn or ChartType.Stacked100)
                {
                    string key = (s.SecondaryAxis ? "2" : "1") + ":" + p.Category;
                    Dictionary<string, double> sum = value < 0 ? geo.Negative : geo.Positive;
                    sum[key] = sum.GetValueOrDefault(key) + value;
                    values.Add(sum[key]);
                    geo.Totals[key] = geo.Totals.GetValueOrDefault(key) + Math.Abs(value);
                }
            }
        }

        foreach (bool secondary in (ReadOnlySpan<bool>)[false, true])
        {
            if (!visible.Any(i => Series[i].ChartType == ChartType.Stacked100 && Series[i].SecondaryAxis == secondary))
            {
                continue;
            }

            bool negativeValues = geo.Negative.Keys.Any(k => k[0] == (secondary ? '2' : '1'));
            List<double> range = [negativeValues ? -100 : 0, 100];
            if (secondary) y2Values = range; else yValues = range;
        }

        geo.Positive.Clear();
        geo.Negative.Clear();
        Zoom zoom = _zoom ?? new Zoom(null, null, null, null, null, null);
        bool numericX = visible.Any(i => Series[i].ChartType is ChartType.Scatter or ChartType.Bubble || Points(i).Any(p => p.X.HasValue));
        bool zero = visible.Any(i => Series[i].ChartType is ChartType.Column or ChartType.Bar or ChartType.Area or ChartType.StackedColumn or ChartType.Stacked100 or ChartType.Waterfall);
        bool markers = visible.Any(i => Series[i].ChartType is ChartType.Bubble or ChartType.Scatter);
        RectangleF plot = geo.Plot;
        double xPad = markers ? 28 / Math.Max(1, plot.Width - 56) : 0, yPad = markers ? 28 / Math.Max(1, plot.Height - 56) : 0;
        geo.NumericX = numericX;
        geo.X = CreateScale(numericX ? xValues : [-0.5, Math.Max(0.5, geo.Categories.Count - 0.5)], XAxis, xPad, false, plot.Left, plot.Right, zoom.XMin, zoom.XMax);
        geo.Y = CreateScale(yValues, YAxis, yPad, zero, plot.Bottom, plot.Top, zoom.YMin, zoom.YMax);
        geo.Y2 = CreateScale(y2Values, Y2Axis, yPad, zero, plot.Bottom, plot.Top, zoom.Y2Min, zoom.Y2Max);

        if (cartesian)
        {
            PaintAxes(g, geo, hasSecondary);
        }

        GraphicsState state = g.Save();
        g.SetClip(plot, System.Drawing.Drawing2D.CombineMode.Intersect);
        if (cartesian)
        {
            PaintAnnotations(g, geo);
        }

        for (int si = 0; si < count; si++)
        {
            ChartSeries s = Series[si];
            if (!s.Visible || Points(si).Length == 0)
            {
                continue;
            }

            Color color = SeriesColor(s, si);
            if (s_categoricalTypes.Contains(s.ChartType)) PaintCircular(g, s, si, geo);
            else if (s.ChartType == ChartType.Radar) PaintRadar(g, s, si, geo, color);
            else if (s.ChartType == ChartType.Funnel) PaintFunnel(g, s, si, geo);
            else if (s.ChartType == ChartType.Treemap) PaintTreemap(g, s, si, geo);
            else if (s.ChartType == ChartType.Heatmap) PaintHeatmap(g, s, si, geo, color);
            else PaintCartesian(g, s, si, geo, color);
        }

        g.Restore(state);
        PaintOverlay(g, geo, width, height);
    }

    private ChartPoint[] Points(int series) => series < renderedPoints.Length ? renderedPoints[series] : [];

    private void PaintLegend(Graphics g, Geo geo, int width)
    {
        if (Legend == ChartLegend.Hidden)
        {
            return;
        }

        RectangleF plot = geo.Plot;
        float x = Legend == ChartLegend.Right ? plot.Right + 16 : 14;
        float y = Legend == ChartLegend.Bottom ? plot.Bottom + 35 : Legend == ChartLegend.Right ? plot.Top + 12 : Title.Length > 0 ? 47 : 23;
        for (int index = 0; index < Series.Count; index++)
        {
            ChartSeries s = Series[index];
            bool categorical = s_categoricalTypes.Contains(s.ChartType);
            ChartPoint[] points = Points(index);
            double total = categorical ? points.Sum(p => Math.Max(0, p.Value)) : 0;
            int entries = categorical ? points.Length : 1;
            for (int pointIndex = 0; pointIndex < entries; pointIndex++)
            {
                string text = categorical
                    ? points[pointIndex].Category + (total > 0 ? " " + (Math.Max(0, points[pointIndex].Value) / total * 100).ToString("0", CultureInfo.CurrentCulture) + "%" : "")
                    : SeriesName(s, index);
                float length = Math.Min(180, text.Length * 6 + 28);
                bool hidden = !s.Visible || categorical && _hiddenSlices.Contains((index, pointIndex));
                if (Legend != ChartLegend.Right && x + length > width - 10)
                {
                    y += 17;
                    x = 14;
                }

                double alpha = hidden ? 0.4 : 1;
                FillRect(g, x, y - 8, 9, 9, VisualPaint.Alpha(SeriesColor(s, index, categorical ? pointIndex : null), alpha), 2);
                DrawText(g, x + 14, y, text, VisualPaint.Alpha(geo.Label, alpha), 10);
                _hits.Add(new Hit { Series = index, Index = categorical ? pointIndex : -1, Kind = categorical ? "sliceLegend" : "legend", Rect = new RectangleF(x, y - 13, length, 18), CX = x + length / 2, CY = y - 4 });
                if (Legend == ChartLegend.Right) y += 24; else x += length;
            }
        }
    }

    private void PaintAxes(Graphics g, Geo geo, bool secondary)
    {
        RectangleF p = geo.Plot;
        if (geo.Bars)
        {
            for (int tick = 0; tick <= 4; tick++)
            {
                float bx = p.Left + p.Width * tick / 4;
                double bv = geo.Y.Inverse(p.Bottom - p.Height * tick / 4);
                if (YAxis.Gridlines) Line(g, bx, p.Top, bx, p.Bottom, geo.Grid);
                DrawText(g, bx, p.Bottom + 17, FormatValue(bv, YAxis), geo.Label, 10, StringAlignment.Center);
            }

            for (int row = 0; row < geo.Categories.Count; row++)
            {
                DrawText(g, p.Left - 8, p.Top + (row + 0.5f) * p.Height / geo.Categories.Count + 4, geo.Categories[row], geo.Label, 10, StringAlignment.Far);
            }

            if (YAxis.Title.Length > 0) DrawText(g, (p.Left + p.Right) / 2, p.Bottom + 35, YAxis.Title, geo.Label, 10, StringAlignment.Center);
            return;
        }

        for (int i = 0; i <= 4; i++)
        {
            float y = p.Bottom - p.Height * i / 4;
            if (YAxis.Gridlines) Line(g, p.Left, y, p.Right, y, geo.Grid);
            DrawText(g, p.Left - 8, y + 3, FormatValue(geo.Y.Inverse(y), YAxis), geo.Label, 10, StringAlignment.Far);
            if (secondary) DrawText(g, p.Right + 8, y + 3, FormatValue(geo.Y2.Inverse(y), Y2Axis), geo.Label, 10);
        }

        int count = geo.NumericX ? 5 : geo.Categories.Count;
        int step = Math.Max(1, (int)Math.Ceiling(count / Math.Max(2, p.Width / 65)));
        for (int j = 0; j < count; j += step)
        {
            float x = geo.NumericX ? p.Left + p.Width * j / 4 : geo.X.Map(j);
            string label = geo.NumericX ? FormatValue(geo.X.Inverse(x), XAxis) : geo.Categories[j];
            if (x < p.Left - 0.5f || x > p.Right + 0.5f)
            {
                continue;
            }

            if (XAxis.Gridlines) Line(g, x, p.Top, x, p.Bottom, geo.Grid);
            if (XAxis.LabelRotation != 0)
            {
                GraphicsState state = g.Save();
                g.TranslateTransform(x, p.Bottom + 17);
                g.RotateTransform(XAxis.LabelRotation);
                using SolidBrush brush = new(geo.Label);
                using StringFormat format = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Far };
                g.DrawString(label, VisualPaint.UIFont(10), brush, 0, 3, format);
                g.Restore(state);
            }
            else
            {
                DrawText(g, x, p.Bottom + 17, label, geo.Label, 10, StringAlignment.Center);
            }
        }

        if (XAxis.Title.Length > 0) DrawText(g, (p.Left + p.Right) / 2, p.Bottom + 35, XAxis.Title, geo.Label, 10, StringAlignment.Center);
        if (YAxis.Title.Length > 0) DrawText(g, p.Left, p.Top - 6, YAxis.Title, geo.Label, 10);
        if (secondary && Y2Axis.Title.Length > 0) DrawText(g, p.Right, p.Top - 6, Y2Axis.Title, geo.Label, 10, StringAlignment.Far);
    }

    private void PaintAnnotations(Graphics g, Geo geo)
    {
        RectangleF p = geo.Plot;
        foreach (ChartAnnotation a in Annotations)
        {
            bool horizontal = a.Axis != ChartAnnotationAxis.X;
            AxisScale scale = a.Axis == ChartAnnotationAxis.Y2 ? geo.Y2 : horizontal ? geo.Y : geo.X;
            Color color = ToneColor(a.Tone);
            float value = scale.Map(a.Value);
            if (a.EndValue.HasValue)
            {
                float other = scale.Map(a.EndValue.Value);
                if (horizontal) FillRect(g, p.Left, Math.Min(value, other), p.Width, Math.Abs(value - other), VisualPaint.Alpha(color, 0.12));
                else FillRect(g, Math.Min(value, other), p.Top, Math.Abs(value - other), p.Height, VisualPaint.Alpha(color, 0.12));
            }
            else if (horizontal)
            {
                Line(g, p.Left, value, p.Right, value, color, [4, 3]);
            }
            else
            {
                Line(g, value, p.Top, value, p.Bottom, color, [4, 3]);
            }

            DrawText(g, horizontal ? p.Right - 4 : value + 4, horizontal ? value - 5 : p.Top + 12, a.Text, color, 10, horizontal ? StringAlignment.Far : StringAlignment.Near);
        }
    }

    private static float[]? Dash(ChartLineStyle style) => style switch { ChartLineStyle.Dashed => [6, 4], ChartLineStyle.Dotted => [1, 4], _ => null };

    private void PaintCartesian(Graphics g, ChartSeries s, int si, Geo geo, Color color)
    {
        ChartType type = s.ChartType;
        RectangleF p = geo.Plot;
        AxisScale ys = s.SecondaryAxis ? geo.Y2 : geo.Y;
        ChartPoint[] points = Points(si);
        List<PointF> positions = [], upper = [], lower = [];
        List<int> columns = [.. Enumerable.Range(0, Series.Count).Where(i => Series[i].Visible && Series[i].ChartType == ChartType.Column && Series[i].SecondaryAxis == s.SecondaryAxis)];
        float slot = p.Width / Math.Max(1, geo.Categories.Count), barWidth = Math.Max(1, slot * 0.7f / Math.Max(1, columns.Count));
        double running = 0;
        PointF? previous = null;
        double maxSize = points.Max(pt => pt.Size == 0 ? 1 : pt.Size);
        List<(float X, float Y, string Text)> labels = [];
        using GraphicsPath shapes = new();

        for (int index = 0; index < points.Length; index++)
        {
            ChartPoint point = points[index];
            int categoryIndex = geo.Categories.IndexOf(point.Category);
            float x = geo.X.Map(geo.NumericX ? point.X ?? index : categoryIndex);
            double value = point.Y ?? point.Value;
            float y = ys.Map(value), baseY = ys.Map(0);
            Hit hit = new() { Series = si, Index = index, CX = x, CY = y, Rect = new RectangleF(x - 7, y - 7, 14, 14) };
            if (type is ChartType.Column or ChartType.StackedColumn or ChartType.Stacked100 or ChartType.Waterfall or ChartType.Candlestick)
            {
                float width = type == ChartType.Column ? barWidth : slot * 0.68f, left = x - width / 2;
                Color fill = color;
                if (type == ChartType.Column) left = x - slot * 0.35f + columns.IndexOf(si) * barWidth;
                if (type is ChartType.StackedColumn or ChartType.Stacked100)
                {
                    string key = (s.SecondaryAxis ? "2" : "1") + ":" + point.Category;
                    Dictionary<string, double> sums = value < 0 ? geo.Negative : geo.Positive;
                    double prior = sums.GetValueOrDefault(key);
                    if (type == ChartType.Stacked100) value = geo.Totals.GetValueOrDefault(key) is double total && total != 0 ? value / total * 100 : 0;
                    baseY = ys.Map(prior);
                    sums[key] = prior + value;
                    y = ys.Map(sums[key]);
                }

                if (type == ChartType.Waterfall)
                {
                    double start = point.IsTotal || !s.RunningTotal ? 0 : running;
                    running = point.IsTotal || !s.RunningTotal ? value : running + value;
                    baseY = ys.Map(start);
                    y = ys.Map(running);
                    fill = point.IsTotal ? ToneColor(ChartTone.Neutral) : ToneColor(value >= 0 ? s.UpTone : s.DownTone);
                    if (s.Connectors && previous is PointF prev) Line(g, prev.X, prev.Y, left, prev.Y, geo.Label, [2, 2]);
                    previous = new PointF(left + width, y);
                }

                if (type == ChartType.Candlestick)
                {
                    double open = point.Open ?? value, close = point.Close ?? value;
                    baseY = ys.Map(open);
                    y = ys.Map(close);
                    fill = ToneColor(close >= open ? s.UpTone : s.DownTone);
                    Line(g, x, ys.Map(point.High ?? Math.Max(open, close)), x, ys.Map(point.Low ?? Math.Min(open, close)), fill);
                }

                FillRect(g, left + 1, Math.Min(y, baseY), width - 2, Math.Max(1, Math.Abs(y - baseY)), fill, 2);
                hit.Rect = new RectangleF(left, Math.Min(y, baseY), width, Math.Max(4, Math.Abs(y - baseY)));
                hit.CX = left + width / 2;
                hit.CY = y;
            }
            else if (type == ChartType.Bar)
            {
                float rowHeight = p.Height / Math.Max(1, geo.Categories.Count), row = p.Top + (categoryIndex + 0.5f) * rowHeight;
                float Horizontal(double v) => p.Left + (p.Bottom - ys.Map(v)) / p.Height * p.Width;
                float x0 = Horizontal(0), x1 = Horizontal(value);
                FillRect(g, Math.Min(x0, x1), row - rowHeight * 0.32f, Math.Abs(x1 - x0), rowHeight * 0.64f, color, 2);
                hit.Rect = new RectangleF(Math.Min(x0, x1), row - rowHeight * 0.32f, Math.Abs(x1 - x0), rowHeight * 0.64f);
                hit.CX = x1;
                hit.CY = row;
            }
            else if (type is ChartType.Scatter or ChartType.Bubble)
            {
                float radius = type == ChartType.Bubble ? (float)Math.Max(3, 22 * Math.Sqrt(point.Size / (maxSize == 0 ? 1 : maxSize))) : 4;
                RectangleF circle = new(x - radius, y - radius, radius * 2, radius * 2);
                VisualPaint.FillEllipse(g, VisualPaint.Alpha(color, 0.55), circle);
                using Pen pen = new(color);
                g.DrawEllipse(pen, circle);
                hit.Rect = circle;
            }
            else
            {
                positions.Add(new PointF(x, y));
                if (type == ChartType.RangeArea)
                {
                    upper.Add(new PointF(x, ys.Map(point.High ?? value)));
                    lower.Add(new PointF(x, ys.Map(point.Low ?? value)));
                }
            }

            if (x >= p.Left && x <= p.Right && hit.CY >= p.Top && hit.CY <= p.Bottom || type == ChartType.Bar)
            {
                _hits.Add(hit);
            }

            if (s.ShowLabels)
            {
                labels.Add((hit.CX, Math.Max(p.Top + 12, hit.CY - 7), PointLabel(s, point)));
            }
        }

        if (positions.Count > 0)
        {
            double opacity = s.FillOpacity;
            if (type == ChartType.RangeArea && upper.Count > 0)
            {
                using GraphicsPath band = Sparkline.LinePath(upper, s.Smooth);
                if (upper.Count == 1) band.AddLine(upper[0], upper[0]);
                List<PointF> back = [.. lower];
                back.Reverse();
                band.AddLines([.. back]);
                band.CloseFigure();
                using SolidBrush brush = new(VisualPaint.Alpha(color, opacity));
                g.FillPath(brush, band);
            }
            else if (type == ChartType.Area && s.Fill && positions.Count > 1)
            {
                float zeroY = ys.Map(0);
                using GraphicsPath area = Sparkline.LinePath(positions, s.Smooth);
                area.AddLine(positions[^1], new PointF(positions[^1].X, zeroY));
                area.AddLine(new PointF(positions[^1].X, zeroY), new PointF(positions[0].X, zeroY));
                area.CloseFigure();
                using SolidBrush brush = new(VisualPaint.Alpha(color, opacity));
                g.FillPath(brush, area);
            }

            if (positions.Count > 1)
            {
                using GraphicsPath line = Sparkline.LinePath(positions, s.Smooth);
                using Pen pen = new(color, 2) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
                if (Dash(s.LineStyle) is { } dash)
                {
                    pen.DashPattern = [.. dash.Select(d => d / 2)];
                    pen.DashCap = DashCap.Round;
                }

                g.DrawPath(pen, line);
            }

            if (s.Markers == ChartMarkers.Always || s.Markers != ChartMarkers.None && positions.Count < 12)
            {
                using Pen pen = new(color, 2);
                foreach (PointF v in positions)
                {
                    RectangleF marker = new(v.X - 3, v.Y - 3, 6, 6);
                    VisualPaint.FillEllipse(g, geo.Background, marker);
                    g.DrawEllipse(pen, marker);
                }
            }
        }

        foreach ((float lx, float ly, string text) in labels)
        {
            DrawText(g, lx, ly, text, color, 10, StringAlignment.Center);
        }
    }

    private static GraphicsPath ArcPath(float cx, float cy, float radius, float inner, double from, double to)
    {
        to = Math.Min(to, from + Math.PI * 2 - 0.000001);
        float start = (float)(from * 180 / Math.PI), sweep = (float)((to - from) * 180 / Math.PI);
        GraphicsPath path = new();
        path.AddArc(cx - radius, cy - radius, radius * 2, radius * 2, start, sweep);
        if (inner > 0)
        {
            path.AddArc(cx - inner, cy - inner, inner * 2, inner * 2, start + sweep, -sweep);
        }
        else
        {
            path.AddLine((float)(cx + Math.Cos(to) * radius), (float)(cy + Math.Sin(to) * radius), cx, cy);
        }

        path.CloseFigure();
        return path;
    }

    private void PaintCircular(Graphics g, ChartSeries s, int si, Geo geo)
    {
        RectangleF p = geo.Plot;
        float cx = (p.Left + p.Right) / 2, cy = (p.Top + p.Bottom) / 2, radius = Math.Max(1, Math.Min(p.Width, p.Height) / 2 - 15);
        double from = -Math.PI / 2;
        ChartPoint[] points = Points(si);
        int shown = Enumerable.Range(0, points.Length).Count(i => !_hiddenSlices.Contains((si, i)));
        double total = Enumerable.Range(0, points.Length).Where(i => !_hiddenSlices.Contains((si, i))).Sum(i => Math.Max(0, points[i].Value));
        double max = points.Max(pt => Math.Max(0, pt.Value));
        if (total == 0)
        {
            DrawText(g, cx, cy, VisualText.Get("ChartViewDefaultEmptyState", EmptyState), geo.Label, 12, StringAlignment.Center);
            return;
        }

        List<(float X, float Y, string Text)> labels = [];
        for (int index = 0; index < points.Length; index++)
        {
            if (_hiddenSlices.Contains((si, index)))
            {
                continue;
            }

            ChartPoint point = points[index];
            double value = Math.Max(0, point.Value);
            double sweep = s.ChartType == ChartType.PolarArea ? Math.PI * 2 / shown : Math.PI * 2 * value / total;
            float r = s.ChartType == ChartType.PolarArea ? (float)(radius * Math.Sqrt(value / (max == 0 ? 1 : max))) : radius;
            float inner = s.ChartType == ChartType.Donut ? (float)(r * s.InnerRadius) : 0;
            double middle = from + sweep / 2;
            float shift = _exploded.Contains((si, index)) ? 8 : 0;
            float x = cx + (float)Math.Cos(middle) * shift, y = cy + (float)Math.Sin(middle) * shift;
            if (value > 0)
            {
                using GraphicsPath slice = ArcPath(x, y, r, inner, from, from + sweep);
                using (SolidBrush brush = new(SeriesColor(s, si, index)))
                {
                    g.FillPath(brush, slice);
                }

                if (!geo.Clear)
                {
                    using Pen pen = new(geo.Background, 2);
                    g.DrawPath(pen, slice);
                }

                _hits.Add(new Hit
                {
                    Series = si, Index = index, Kind = "slice", IsArc = true, ArcX = x, ArcY = y, From = (float)from, Sweep = (float)sweep, Radius = r, Inner = inner,
                    CX = x + (float)Math.Cos(middle) * (inner + r) / 2, CY = y + (float)Math.Sin(middle) * (inner + r) / 2,
                });
                if (s.ShowLabels)
                {
                    labels.Add((x + (float)Math.Cos(middle) * r * 0.75f, y + (float)Math.Sin(middle) * r * 0.75f + 4, PointLabel(s, point)));
                }
            }

            from += sweep;
        }

        foreach ((float lx, float ly, string text) in labels)
        {
            DrawText(g, lx, ly, text, Color.White, 10, StringAlignment.Center);
        }

        if (s.ChartType == ChartType.Donut)
        {
            DrawText(g, cx, cy + 5, s.CenterText.Length > 0 ? s.CenterText : FormatValue(total, YAxis), geo.Text, 18, StringAlignment.Center);
        }
    }

    private void PaintRadar(Graphics g, ChartSeries s, int si, Geo geo, Color color)
    {
        RectangleF p = geo.Plot;
        float cx = (p.Left + p.Right) / 2, cy = (p.Top + p.Bottom) / 2, radius = Math.Max(1, Math.Min(p.Width, p.Height) / 2 - 28);
        ChartPoint[] points = Points(si);
        int count = points.Length;
        double maximum = YAxis.Max ?? Math.Max(1, geo.Y.Max);
        PointF Polar(float r, int i)
        {
            double angle = -Math.PI / 2 + i * Math.PI * 2 / count;
            return new PointF(cx + (float)Math.Cos(angle) * r, cy + (float)Math.Sin(angle) * r);
        }

        using (Pen grid = new(geo.Grid))
        {
            for (int ring = 1; ring <= 4; ring++)
            {
                if (s.GridShape == ChartGridShape.Circle)
                {
                    float rr = radius * ring / 4;
                    g.DrawEllipse(grid, cx - rr, cy - rr, rr * 2, rr * 2);
                }
                else
                {
                    using GraphicsPath polygon = PolyPath([.. Enumerable.Range(0, count).Select(i => Polar(radius * ring / 4, i))], false, close: true);
                    g.DrawPath(grid, polygon);
                }
            }
        }

        List<PointF> shape = [];
        for (int index = 0; index < count; index++)
        {
            PointF edge = Polar(radius, index), at = Polar((float)(radius * Math.Max(0, points[index].Value) / maximum), index), label = Polar(radius + 14, index);
            Line(g, cx, cy, edge.X, edge.Y, geo.Grid);
            DrawText(g, label.X, label.Y + 3, points[index].Category, geo.Label, 9, StringAlignment.Center);
            shape.Add(at);
            _hits.Add(new Hit { Series = si, Index = index, CX = at.X, CY = at.Y, Rect = new RectangleF(at.X - 8, at.Y - 8, 16, 16) });
        }

        using GraphicsPath path = PolyPath(shape, false, close: true);
        if (s.Fill)
        {
            using SolidBrush brush = new(VisualPaint.Alpha(color, s.FillOpacity));
            g.FillPath(brush, path);
        }

        using Pen pen = new(color, 2);
        if (Dash(s.LineStyle) is { } dash)
        {
            pen.DashPattern = [.. dash.Select(d => d / 2)];
        }

        g.DrawPath(pen, path);
    }

    private void PaintFunnel(Graphics g, ChartSeries s, int si, Geo geo)
    {
        RectangleF p = geo.Plot;
        ChartPoint[] points = Points(si);
        double max = Math.Max(1, points.Max(v => Math.Max(0, v.Value)));
        float row = p.Height / points.Length;
        for (int index = 0; index < points.Length; index++)
        {
            ChartPoint point = points[index];
            float width = (float)(p.Width * Math.Max(s.Neck, Math.Max(0, point.Value) / max)), x = p.Left + (p.Width - width) / 2, y = p.Top + index * row;
            float h = Math.Max(1, row - (s.ShowConversion ? 20 : 5));
            FillRect(g, x, y, width, h, SeriesColor(s, si, index), 4);
            DrawText(g, p.Left + p.Width / 2, y + h / 2 + 4, point.Category + "  " + PointLabel(s, point), Color.White, 10, StringAlignment.Center);
            if (s.ShowConversion && index + 1 < points.Length)
            {
                string conversion = point.Value > 0 ? (points[index + 1].Value / point.Value * 100).ToString("0", CultureInfo.CurrentCulture) + "% →" : "—";
                DrawText(g, p.Left + p.Width / 2, y + h + 14, conversion, geo.Label, 9, StringAlignment.Center);
            }

            _hits.Add(new Hit { Series = si, Index = index, Kind = "stage", CX = x + width / 2, CY = y + h / 2, Rect = new RectangleF(x, y, width, h) });
        }
    }

    private void PaintTreemap(Graphics g, ChartSeries s, int si, Geo geo)
    {
        ChartPoint[] points = Points(si);
        List<(ChartPoint Point, int Index, double Weight)> entries = [.. points.Select((pt, i) => (pt, i, Math.Max(0, pt.Size != 1 ? pt.Size : pt.Value))).Where(e => e.Item3 > 0).OrderByDescending(e => e.Item3)];

        void Split(List<(ChartPoint Point, int Index, double Weight)> items, float x, float y, float width, float height)
        {
            if (items.Count == 0)
            {
                return;
            }

            if (items.Count == 1)
            {
                (ChartPoint point, int index, _) = items[0];
                Color fill = point.ColorValue is double cv ? ToneColor(cv < 0 ? s.DownTone : s.UpTone) : SeriesColor(s, si, index);
                FillRect(g, x + 1, y + 1, width - 2, height - 2, fill, 4);
                string text = TileLabel(s, point);
                if (text.Length == 0) text = point.Category;
                int limit = Math.Max(0, (int)Math.Floor((width - 12) / 6));
                if (width > 24 && height > 20) DrawText(g, x + 7, y + 17, text.Length > limit ? text[..Math.Max(0, limit - 1)] + "…" : text, Color.White, 10);
                if (width > 45 && height > 40) DrawText(g, x + 7, y + 33, PointLabel(s, point), Color.White, 10);
                _hits.Add(new Hit { Series = si, Index = index, CX = x + width / 2, CY = y + height / 2, Rect = new RectangleF(x, y, width, height) });
                return;
            }

            double total = items.Sum(e => e.Weight), sum = 0;
            int cut = 0;
            while (cut < items.Count - 1 && sum < total / 2)
            {
                sum += items[cut++].Weight;
            }

            float fraction = (float)(sum / total);
            if (width >= height)
            {
                Split(items[..cut], x, y, width * fraction, height);
                Split(items[cut..], x + width * fraction, y, width * (1 - fraction), height);
            }
            else
            {
                Split(items[..cut], x, y, width, height * fraction);
                Split(items[cut..], x, y + height * fraction, width, height * (1 - fraction));
            }
        }

        Split(entries, geo.Plot.Left, geo.Plot.Top, geo.Plot.Width, geo.Plot.Height);
    }

    private void PaintHeatmap(Graphics g, ChartSeries s, int si, Geo geo, Color color)
    {
        RectangleF p = geo.Plot;
        ChartPoint[] points = Points(si);
        List<double> xs = [], ys = [];
        double max = 0;
        for (int index = 0; index < points.Length; index++)
        {
            double x = points[index].X ?? index, y = points[index].Y ?? 0;
            if (!xs.Contains(x)) xs.Add(x);
            if (!ys.Contains(y)) ys.Add(y);
            max = Math.Max(max, points[index].Value);
        }

        xs.Sort();
        ys.Sort();
        float width = (p.Width - 26) / Math.Max(1, xs.Count), height = (p.Height - 22) / Math.Max(1, ys.Count);
        for (int index = 0; index < points.Length; index++)
        {
            ChartPoint point = points[index];
            float x = p.Left + 26 + xs.IndexOf(point.X ?? index) * width, y = p.Top + ys.IndexOf(point.Y ?? 0) * height;
            int level = max > 0 ? (int)Math.Ceiling(Math.Max(0, point.Value) / max * (s.Levels - 1)) : 0;
            FillRect(g, x + 1, y + 1, width - 2, height - 2, level > 0 ? VisualPaint.Alpha(color, 0.15 + 0.85 * level / Math.Max(1, s.Levels - 1)) : geo.Grid, 2);
            _hits.Add(new Hit { Series = si, Index = index, CX = x + width / 2, CY = y + height / 2, Rect = new RectangleF(x, y, width, height) });
        }

        for (int i = 0; i < xs.Count; i++)
        {
            if (i % Math.Max(1, (int)Math.Ceiling(xs.Count / 8.0)) == 0)
            {
                DrawText(g, p.Left + 26 + (i + 0.5f) * width, p.Bottom - 5, FormatValue(xs[i], XAxis), geo.Label, 9, StringAlignment.Center);
            }
        }

        for (int i = 0; i < ys.Count; i++)
        {
            DrawText(g, p.Left + 20, p.Top + (i + 0.5f) * height + 3, FormatValue(ys[i], YAxis), geo.Label, 9, StringAlignment.Far);
        }
    }

    /// <summary>The tooltip lines for the hovered point (category first), or null when no tooltip is shown.</summary>
    internal string[]? TooltipLines
    {
        get
        {
            Hit? hover = _hover;
            if (hover is null || hover.Kind is "legend" or "sliceLegend" || Tooltip == ChartTooltip.None || _tooltipText == "" || hover.Series >= Series.Count)
            {
                return null;
            }

            ChartSeries series = Series[hover.Series];
            ChartPoint[] points = Points(hover.Series);
            if (hover.Index < 0 || hover.Index >= points.Length)
            {
                return null;
            }

            ChartPoint point = points[hover.Index];
            if (_tooltipText is not null)
            {
                return _tooltipText.Split('\n');
            }

            List<string> lines = [point.Category];
            if (Tooltip == ChartTooltip.Shared)
            {
                for (int i = 0; i < Series.Count; i++)
                {
                    if (!Series[i].Visible) continue;
                    ChartPoint? match = Points(i).FirstOrDefault(sample => point.X.HasValue ? sample.X == point.X : sample.Category == point.Category);
                    if (match is not null) lines.Add((Series[i].Name.Length > 0 ? Series[i].Name + ": " : "") + PointLabel(Series[i], match));
                }
            }
            else
            {
                lines.Add((series.Name.Length > 0 ? series.Name + ": " : "") + PointLabel(series, point));
            }

            return [.. lines];
        }
    }

    private void PaintOverlay(Graphics g, Geo geo, int width, int height)
    {
        RectangleF p = geo.Plot;
        if (_drag is { } drag)
        {
            FillRect(g, Math.Min(drag.X, drag.ToX), Math.Min(drag.Y, drag.ToY), Math.Abs(drag.ToX - drag.X), Math.Abs(drag.ToY - drag.Y), VisualPaint.Alpha(ToneColor(ChartTone.Primary), 0.13));
        }

        Hit? hover = _hover;
        if (hover is null || hover.Kind is "legend" or "sliceLegend")
        {
            return;
        }

        if (Crosshair)
        {
            Line(g, hover.CX, p.Top, hover.CX, p.Bottom, geo.Label, [3, 3]);
        }

        if (TooltipLines is not { } lines)
        {
            return;
        }

        Font font = VisualPaint.UIFont(11);
        float boxWidth = Math.Min(width - 10, Math.Max(85, lines.Max(l => VisualPaint.Measure(l, font).Width + 22f)));
        float boxHeight = lines.Length * 17 + 15;
        float left = Math.Min(width - boxWidth - 5, Math.Max(5, hover.CX + 12)), top = Math.Max(5, Math.Min(height - boxHeight - 5, hover.CY - boxHeight - 10));
        FillRect(g, left, top, boxWidth, boxHeight, ModernTheme.Get("ChartView.TooltipBack", "#172033", "#0B0F18"), 6);
        for (int i = 0; i < lines.Length; i++)
        {
            DrawText(g, left + 10, top + 17 + i * 17, lines[i], i == 0 ? ModernTheme.Get("ChartView.TooltipTitle", "#B9C4D8", "#B9C4D8") : ModernTheme.Get("ChartView.TooltipText", "#FFFFFF", "#FFFFFF"), 11);
        }
    }

    private Hit? HitTest(float x, float y)
    {
        Hit? nearest = null;
        double distance = 16;
        for (int i = _hits.Count - 1; i >= 0; i--)
        {
            Hit hit = _hits[i];
            if (hit.IsArc)
            {
                double dx = x - hit.ArcX, dy = y - hit.ArcY, r = Math.Sqrt(dx * dx + dy * dy);
                double angle = ((Math.Atan2(dy, dx) - hit.From) % (Math.PI * 2) + Math.PI * 4) % (Math.PI * 2);
                if (r >= hit.Inner && r <= hit.Radius && angle <= hit.Sweep) return hit;
            }
            else if (hit.Rect.Contains(x, y) || x >= hit.Rect.Left && x <= hit.Rect.Right && y >= hit.Rect.Top && y <= hit.Rect.Bottom)
            {
                return hit;
            }

            if (hit.Kind == "point")
            {
                double d = Math.Sqrt((x - hit.CX) * (x - hit.CX) + (y - hit.CY) * (y - hit.CY));
                if (d < distance)
                {
                    distance = d;
                    nearest = hit;
                }
            }
        }

        if (nearest is null && _geometry is { Cartesian: true } geo && geo.Plot.Contains(x, y))
        {
            double best = double.MaxValue;
            foreach (Hit hit in _hits)
            {
                if (hit.Index < 0 || hit.Series >= Series.Count || Series[hit.Series].ChartType is not (ChartType.Line or ChartType.Area or ChartType.RangeArea))
                {
                    continue;
                }

                double delta = Math.Abs(x - hit.CX);
                if (delta < best)
                {
                    best = delta;
                    nearest = hit;
                }
            }
        }

        return nearest;
    }

    private SeriesPointEventArgs? ResolvePoint(Hit hit, bool legend = false)
    {
        int si = hit.Series;
        if (!Enabled || si < 0 || si >= Series.Count || si >= renderedPoints.Length)
        {
            return null;
        }

        if (legend && hit.Index < 0)
        {
            return new SeriesPointEventArgs(Series[si], si, -1, null);
        }

        if (hit.Index < 0 || hit.Index >= renderedPoints[si].Length || !Series[si].Visible)
        {
            return null;
        }

        return new SeriesPointEventArgs(Series[si], si, hit.Index, renderedPoints[si][hit.Index]);
    }

    private void SetHover(Hit? hit)
    {
        Hit? old = _hover;
        if (old is not null && hit is not null && old.Series == hit.Series && old.Index == hit.Index && old.Kind == hit.Kind || old is null && hit is null)
        {
            return;
        }

        _hover = hit;
        _tooltipText = null;
        if (hit is not null && hit.Kind != "sliceLegend" && hit.Kind != "legend" && hit.Index >= 0 && Tooltip != ChartTooltip.None && ResolvePoint(hit) is { } point)
        {
            ChartTooltipEventArgs args = new(point);
            OnTooltipShowing(args);
            if (args.Cancel || args.Text is not null)
            {
                _tooltipText = args.Cancel ? "" : args.Text;
            }
        }

        Invalidate();
    }

    private void Activate(Hit? hit)
    {
        if (hit is null)
        {
            return;
        }

        if (hit.Kind == "sliceLegend")
        {
            if (!_hiddenSlices.Remove((hit.Series, hit.Index)))
            {
                _hiddenSlices.Add((hit.Series, hit.Index));
            }

            _hover = null;
            Invalidate();
        }

        if (hit.Kind == "slice" && hit.Series < Series.Count && Series[hit.Series].ExplodeOnClick)
        {
            if (!_exploded.Remove((hit.Series, hit.Index)))
            {
                _exploded.Add((hit.Series, hit.Index));
            }

            Invalidate();
        }

        bool legend = hit.Kind is "legend" or "sliceLegend";
        if (ResolvePoint(hit, legend) is not { } point)
        {
            return;
        }

        switch (hit.Kind)
        {
            case "legend":
            case "sliceLegend":
                if (point.PointIndex < 0) point.Series.Visible = !point.Series.Visible;
                OnLegendItemClick(point);
                break;
            case "slice":
                OnSliceClick(point);
                break;
            case "stage":
                OnStageClick(point);
                break;
            default:
                OnPointClick(point);
                break;
        }
    }

    private void ResetZoomCore()
    {
        if (_zoom is null)
        {
            return;
        }

        _zoom = null;
        _hover = null;
        Invalidate();
        if (Enabled)
        {
            OnZoomChanged(new ChartZoomEventArgs(null, null, null, null));
        }
    }

    /// <summary>Applies a drag zoom rectangle given in client coordinates (as a completed mouse drag does).</summary>
    internal void ZoomTo(RectangleF rectangle)
    {
        if (_geometry is not { Cartesian: true } geo || ZoomMode == ChartZoomMode.Off)
        {
            return;
        }

        Zoom next = _zoom ?? new Zoom(null, null, null, null, null, null);
        if (ZoomMode != ChartZoomMode.Y && rectangle.Width > 4)
        {
            next = next with { XMin = geo.X.Inverse(rectangle.Left), XMax = geo.X.Inverse(rectangle.Right) };
        }

        if (ZoomMode != ChartZoomMode.X && rectangle.Height > 4)
        {
            next = next with
            {
                YMin = geo.Y.Inverse(rectangle.Bottom), YMax = geo.Y.Inverse(rectangle.Top),
                Y2Min = geo.Y2.Inverse(rectangle.Bottom), Y2Max = geo.Y2.Inverse(rectangle.Top),
            };
        }

        _zoom = next;
        _hover = null;
        Invalidate();
        if (Enabled && !(next.XMin >= next.XMax) && !(next.YMin >= next.YMax))
        {
            OnZoomChanged(new ChartZoomEventArgs(next.XMin, next.XMax, next.YMin, next.YMax));
        }
    }

    /// <summary>Whether the chart is zoomed, for tests.</summary>
    internal bool IsZoomed => _zoom is not null;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!Enabled)
        {
            return;
        }

        if (_drag is { } drag && _geometry is { } geo)
        {
            RectangleF p = geo.Plot;
            drag.ToX = ZoomMode == ChartZoomMode.Y ? p.Right : Math.Clamp(e.X, p.Left, p.Right);
            drag.ToY = ZoomMode == ChartZoomMode.X ? p.Bottom : Math.Clamp(e.Y, p.Top, p.Bottom);
            Invalidate();
        }
        else
        {
            SetHover(HitTest(e.X, e.Y));
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_drag is null)
        {
            SetHover(null);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Enabled || e.Button != MouseButtons.Left)
        {
            return;
        }

        Focus();
        if (e.Clicks > 1)
        {
            ResetZoomCore();
            _down = null;
            return;
        }

        _down = e.Location;
        if (ZoomMode != ChartZoomMode.Off && _geometry is { Cartesian: true } geo && geo.Plot.Contains(e.Location))
        {
            RectangleF p = geo.Plot;
            _drag = new Drag { X = ZoomMode == ChartZoomMode.Y ? p.Left : e.X, Y = ZoomMode == ChartZoomMode.X ? p.Top : e.Y, ToX = e.X, ToY = e.Y };
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Drag? drag = _drag;
        Point? start = _down;
        _drag = null;
        _down = null;
        if (!Enabled || start is not Point down)
        {
            Invalidate();
            return;
        }

        double moved = Math.Sqrt(Math.Pow(e.X - down.X, 2) + Math.Pow(e.Y - down.Y, 2));
        if (drag is not null && moved > 6)
        {
            ZoomTo(RectangleF.FromLTRB(Math.Min(drag.X, drag.ToX), Math.Min(drag.Y, drag.ToY), Math.Max(drag.X, drag.ToX), Math.Max(drag.Y, drag.ToY)));
        }
        else if (moved <= 6)
        {
            Activate(HitTest(e.X, e.Y));
            if (!IsDisposed)
            {
                OnClick(EventArgs.Empty);
                OnMouseClick(e);
            }
        }

        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && _drag is not null)
        {
            _drag = null;
            _down = null;
            Invalidate();
        }
    }

    protected override bool IsInputKey(Keys keyData)
        => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter or Keys.Space or Keys.Escape || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !Enabled)
        {
            return;
        }

        switch (e.KeyCode)
        {
            case Keys.Escape:
                ResetZoomCore();
                e.Handled = true;
                return;
            case Keys.Enter:
            case Keys.Space:
                Activate(_hover);
                e.Handled = true;
                return;
            case Keys.Left:
            case Keys.Right:
            case Keys.Up:
            case Keys.Down:
                if (_hits.Count == 0)
                {
                    return;
                }

                int current = _hover is null ? -1 : _hits.FindIndex(h => h.Series == _hover.Series && h.Index == _hover.Index);
                int delta = e.KeyCode is Keys.Left or Keys.Up ? -1 : 1;
                SetHover(_hits[(current + delta + _hits.Count) % _hits.Count]);
                e.Handled = true;
                return;
        }
    }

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

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    /// <summary>Renders the chart into a new bitmap of the control size.</summary>
    internal Bitmap RenderBitmap()
    {
        Bitmap bitmap = new(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height), PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bitmap);
        VisualPaint.Smooth(g);
        Hit? hover = _hover;
        _hover = null;
        Render(g, bitmap.Width, bitmap.Height);
        _hover = hover;
        return bitmap;
    }

    private void ExportImageCore(ChartImageFormat format, string fileName)
    {
        // The widget replaces the characters that are invalid in a download name; here only the file name part.
        string directory = Path.GetDirectoryName(fileName) ?? "";
        string name = Path.Combine(directory, string.Concat(Path.GetFileName(fileName).Select(c => c is '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|' ? '_' : c)));
        using Bitmap bitmap = RenderBitmap();
        if (format == ChartImageFormat.Png)
        {
            bitmap.Save(name + ".png", ImageFormat.Png);
            return;
        }

        using MemoryStream png = new();
        bitmap.Save(png, ImageFormat.Png);
        string svg = $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{bitmap.Width}\" height=\"{bitmap.Height}\" viewBox=\"0 0 {bitmap.Width} {bitmap.Height}\">"
            + $"<image width=\"{bitmap.Width}\" height=\"{bitmap.Height}\" href=\"data:image/png;base64,{Convert.ToBase64String(png.ToArray())}\"/></svg>";
        File.WriteAllText(name + ".svg", svg);
    }

    /// <summary>The hit regions (kind, series, index, center) of the last rendering, for tests.</summary>
    internal IReadOnlyList<(string Kind, int Series, int Index, PointF Center)> HitRegions
        => [.. _hits.Select(h => (h.Kind, h.Series, h.Index, new PointF(h.CX, h.CY)))];
}
