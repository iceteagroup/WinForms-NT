// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Drawing;

namespace System.Windows.Forms;

// Painting of Sparkline (wisej.web.Sparkline.js, Sparkline.mixin.theme): a line, area or bar chart without axes, an
// optional threshold band above Threshold, smooth Bézier segments and a marker on the newest sample. Moving the
// mouse over a different sample raises PointHover.
public partial class Sparkline
{
    private const float MarkerRadius = 3;
    private const float ChartPadding = 4;

    private void InitializeNT()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    internal static Color ToneColor(SparklineTone tone) => tone switch
    {
        SparklineTone.Neutral => ModernTheme.Get("Sparkline.Neutral", "#94A3B8", "#8A96AB"),
        SparklineTone.Success => ModernTheme.Get("Sparkline.Success", "#00B85A", "#22C77F"),
        SparklineTone.Warning => ModernTheme.Get("Sparkline.Warning", "#F59A23", "#F5A83F"),
        SparklineTone.Danger => ModernTheme.Get("Sparkline.Danger", "#FF2938", "#FF5A66"),
        _ => ModernTheme.Get("Sparkline.Primary", "#4F46E5", "#7C75FF"),
    };

    /// <summary>The scaled geometry of a sparkline.</summary>
    internal sealed class Geometry
    {
        public float Left, Right, Top, Bottom, Baseline;
        public PointF[] Points = [];
        public Func<double, float> Y = _ => 0;
    }

    /// <summary>Scales the samples into <paramref name="area"/> (sparkline.js _geometry).</summary>
    internal static Geometry LayoutSamples(double[] values, RectangleF area, SparklineChartType type, double? minimum, double? maximum, float lineWidth, bool rtl)
    {
        double low = values.Length > 0 ? values.Min() : 0, high = values.Length > 0 ? values.Max() : 1;
        if (type != SparklineChartType.Line)
        {
            low = Math.Min(0, low);
            high = Math.Max(0, high);
        }

        if (minimum.HasValue) low = minimum.Value;
        if (maximum.HasValue) high = maximum.Value;
        if (high <= low)
        {
            double center = minimum ?? maximum ?? low;
            double delta = Math.Max(Math.Abs(center) * 0.05, 1);
            low = minimum ?? Math.Max(-double.MaxValue, center - delta);
            high = maximum ?? Math.Min(double.MaxValue, center + delta);
        }

        float inset = Math.Max(ChartPadding, Math.Max(lineWidth / 2, MarkerRadius));
        float left = area.Left + Math.Min(area.Width / 2, inset), top = area.Top + Math.Min(area.Height / 2, inset);
        float right = area.Right - Math.Min(area.Width / 2, inset), bottom = area.Bottom - Math.Min(area.Height / 2, inset);
        double scale = Math.Max(Math.Abs(low), Math.Abs(high));
        if (scale == 0) scale = 1;
        double lo = low / scale, span = high / scale - lo;
        float Y(double v)
        {
            double ratio = span > 0 ? (Math.Clamp(v, low, high) / scale - lo) / span : 0.5;
            return (float)(bottom - ratio * (bottom - top));
        }

        int count = values.Length;
        bool bars = type == SparklineChartType.Bar;
        PointF[] points = new PointF[count];
        for (int i = 0; i < count; i++)
        {
            double fraction = bars ? (i + 0.5) / count : count == 1 ? 0.5 : (double)i / (count - 1);
            points[i] = new PointF((float)(left + (rtl ? 1 - fraction : fraction) * (right - left)), Y(values[i]));
        }

        return new Geometry { Left = left, Right = right, Top = top, Bottom = bottom, Points = points, Baseline = Y(0), Y = Y };
    }

    /// <summary>A line path through the points, with horizontal-tangent Bézier segments when smooth.</summary>
    internal static GraphicsPath LinePath(IReadOnlyList<PointF> points, bool smooth)
    {
        GraphicsPath path = new();
        for (int i = 1; i < points.Count; i++)
        {
            PointF a = points[i - 1], b = points[i];
            if (smooth)
            {
                float mid = (a.X + b.X) / 2;
                path.AddBezier(a, new PointF(mid, a.Y), new PointF(mid, b.Y), b);
            }
            else
            {
                path.AddLine(a, b);
            }
        }

        return path;
    }

    /// <summary>Paints a sparkline into <paramref name="area"/> and returns its geometry.</summary>
    internal static Geometry PaintSparkline(Graphics g, RectangleF area, double[] values, SparklineChartType type, Color color, int lineWidth,
        bool showLastPoint, double? minimum, double? maximum, double? threshold, bool smooth, bool rtl)
    {
        Geometry geo = LayoutSamples(values, area, type, minimum, maximum, lineWidth, rtl);
        PointF[] points = geo.Points;
        if (values.Length > 0 && threshold.HasValue)
        {
            Color band = ModernTheme.Get("Sparkline.Threshold", "#F59A23", "#F5A83F");
            float y = geo.Y(threshold.Value);
            using SolidBrush brush = new(VisualPaint.Alpha(band, 0.12));
            g.FillRectangle(brush, geo.Left, geo.Top, geo.Right - geo.Left, Math.Max(0, y - geo.Top));
        }

        if (points.Length > 0 && type == SparklineChartType.Bar)
        {
            float slot = (geo.Right - geo.Left) / points.Length, barWidth = slot * 0.7f;
            Color muted = ModernTheme.Get("Sparkline.Muted", "#CBD0DF", "#4A5163");
            for (int i = 0; i < points.Length; i++)
            {
                PointF p = points[i];
                RectangleF bar = new(p.X - barWidth / 2, Math.Min(p.Y, geo.Baseline), barWidth, Math.Abs(p.Y - geo.Baseline));
                VisualPaint.FillRound(g, i == points.Length - 1 ? color : muted, bar, 1);
            }
        }
        else if (points.Length > 0)
        {
            PointF last = points[^1];
            if (type == SparklineChartType.Area && points.Length > 1)
            {
                using GraphicsPath area2 = LinePath(points, smooth);
                area2.AddLine(last, new PointF(last.X, geo.Baseline));
                area2.AddLine(new PointF(last.X, geo.Baseline), new PointF(points[0].X, geo.Baseline));
                area2.CloseFigure();
                using SolidBrush fill = new(VisualPaint.Alpha(color, 0.18));
                g.FillPath(fill, area2);
            }

            if (points.Length > 1)
            {
                using GraphicsPath line = LinePath(points, smooth);
                using Pen pen = new(color, lineWidth) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawPath(pen, line);
            }

            if (showLastPoint || points.Length == 1)
            {
                VisualPaint.FillEllipse(g, color, new RectangleF(last.X - MarkerRadius, last.Y - MarkerRadius, MarkerRadius * 2, MarkerRadius * 2));
            }
        }

        return geo;
    }

    private Geometry? _geometry;

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        VisualPaint.WithOpacity(e.Graphics, ClientSize, Enabled ? 1 : 0.5, g =>
        {
            VisualPaint.Smooth(g);
            Color color = LineColor.IsEmpty ? ToneColor(Tone) : LineColor;
            _geometry = PaintSparkline(g, ClientRectangle, values, ChartType, color, LineWidth, ShowLastPoint, Minimum, Maximum, Threshold, Smooth, RightToLeft == RightToLeft.Yes);
        });
    }

    /// <summary>The sample index under a client x coordinate (sparkline.js _hitIndex), or -1.</summary>
    internal int HitIndex(int x)
    {
        Geometry geo = _geometry ?? LayoutSamples(values, ClientRectangle, ChartType, Minimum, Maximum, LineWidth, RightToLeft == RightToLeft.Yes);
        int count = values.Length;
        if (count == 0 || geo.Right <= geo.Left)
        {
            return -1;
        }

        double fraction = Math.Clamp((x - geo.Left) / (geo.Right - geo.Left), 0, 1);
        if (RightToLeft == RightToLeft.Yes)
        {
            fraction = 1 - fraction;
        }

        return ChartType == SparklineChartType.Bar ? Math.Min(count - 1, (int)Math.Floor(fraction * count)) : (int)Math.Round(fraction * (count - 1));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!Enabled)
        {
            return;
        }

        int index = HitIndex(e.X);
        if (index < 0 || index == hoverIndex)
        {
            return;
        }

        hoverIndex = index;
        OnPointHover(new SparklinePointEventArgs(index, values[index]));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hoverIndex = -1;
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }
}
