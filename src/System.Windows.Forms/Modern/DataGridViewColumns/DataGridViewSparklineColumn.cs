// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections;
using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Represents a read-only column that shows a small trend chart of the cell value: a <c>double[]</c>, or a
/// <see cref="ChartSeries"/> (in the cell or in <see cref="Series"/>, whose members read the cell's list).
/// </summary>
/// <example>
/// <code>
/// grid.Columns.Add(new DataGridViewSparklineColumn { DataPropertyName = "Trend", ChartType = SparklineChartType.Area });
/// </code>
/// </example>
[ToolboxItem(true), DesignTimeVisible(false)]
public class DataGridViewSparklineColumn : DataGridViewColumn, IGridVisualColumn
{
    // The renderer's SVG: a 92x30 plot in a "-2 -2 96 34" view box stretched over the cell (height 34).
    private const float PlotWidth = 92, PlotHeight = 30, ViewWidth = 96, ViewHeight = 34;

    private string trendAccessibleText;
    private ChartSeries series;
    private SparklineChartType chartType = SparklineChartType.Line;
    private SparklineTone tone = SparklineTone.Primary;
    private string toneMember = "";
    private bool showValue;
    private string valueFormat = "{0:N0}";
    private double? minimum;
    private double? maximum;

    /// <summary>Initializes a new sparkline column.</summary>
    public DataGridViewSparklineColumn() : base(new DataGridViewSparklineCell())
    {
        ReadOnly = true;
    }

    /// <summary>Gets or sets the template used to create new cells.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override DataGridViewCell CellTemplate
    {
        get => base.CellTemplate;
        set
        {
            if (value is not DataGridViewSparklineCell)
                throw new InvalidCastException("A DataGridViewSparklineCell template is required.");

            base.CellTemplate = value;
        }
    }

    /// <summary>Gets or sets the chart type: line, area or bar.</summary>
    [DefaultValue(SparklineChartType.Line), Category("Appearance"), Description("Chart type: line, area or bar.")]
    public SparklineChartType ChartType
    {
        get => chartType;
        set
        {
            GridVisualData.ValidateEnum(value);
            if (chartType == value)
                return;

            chartType = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets the color of the chart.</summary>
    [DefaultValue(SparklineTone.Primary), Category("Appearance"), Description("Color of the chart.")]
    public SparklineTone Tone
    {
        get => tone;
        set
        {
            GridVisualData.ValidateEnum(value);
            if (tone == value)
                return;

            tone = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets the property path of a per-row tone.</summary>
    [DefaultValue(""), Category("Data"), Description("Property path of a per-row tone.")]
    public string ToneMember
    {
        get => toneMember;
        set
        {
            value ??= "";
            if (toneMember == value)
                return;

            toneMember = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets whether the last value is shown after the chart.</summary>
    [DefaultValue(false), Category("Appearance"), Description("Whether the last value is shown after the chart.")]
    public bool ShowValue
    {
        get => showValue;
        set
        {
            if (showValue == value)
                return;

            showValue = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets the composite format of the shown value.</summary>
    [DefaultValue("{0:N0}"), Category("Appearance"), Description("Composite format of the shown value.")]
    public string ValueFormat
    {
        get => valueFormat;
        set
        {
            value ??= "";
            _ = string.Format(CultureInfo.CurrentCulture, value, 0d);
            if (valueFormat == value)
                return;

            valueFormat = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets a fixed lower bound of the scale (null: from the values).</summary>
    [DefaultValue(null), Category("Appearance"), Description("Fixed lower bound of the scale.")]
    public double? Minimum
    {
        get => minimum;
        set
        {
            if (value.HasValue && (!double.IsFinite(value.Value) || (Maximum.HasValue && value.Value >= Maximum.Value)))
                throw new ArgumentOutOfRangeException(nameof(value));

            if (minimum == value)
                return;

            minimum = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets a fixed upper bound of the scale (null: from the values).</summary>
    [DefaultValue(null), Category("Appearance"), Description("Fixed upper bound of the scale.")]
    public double? Maximum
    {
        get => maximum;
        set
        {
            if (value.HasValue && (!double.IsFinite(value.Value) || (Minimum.HasValue && value.Value <= Minimum.Value)))
                throw new ArgumentOutOfRangeException(nameof(value));

            if (maximum == value)
                return;

            maximum = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets a series template: its members read the cell's list, its type and tone style the chart.</summary>
    [DefaultValue(null), Category("Data"), Description("Series template applied to the cell's list.")]
    public ChartSeries Series
    {
        get => series;
        set
        {
            if (ReferenceEquals(series, value))
                return;

            if (series is not null)
                series.Changed -= SeriesChanged;

            series = value;
            if (series is not null)
                series.Changed += SeriesChanged;

            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets the accessible description of the trend.</summary>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Accessible description of the trend.")]
    public string TrendAccessibleText
    {
        get => trendAccessibleText;
        set
        {
            if (trendAccessibleText == value)
                return;

            trendAccessibleText = value;
            GridVisualData.Changed(this);
        }
    }

    /// <inheritdoc/>
    public override object Clone()
    {
        var clone = (DataGridViewSparklineColumn)base.Clone();
        clone.ChartType = ChartType;
        clone.Tone = Tone;
        clone.ToneMember = ToneMember;
        clone.ShowValue = ShowValue;
        clone.ValueFormat = ValueFormat;
        clone.Minimum = Minimum;
        clone.Maximum = Maximum;
        clone.Series = Series;
        clone.TrendAccessibleText = TrendAccessibleText;
        return clone;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && series is not null)
            series.Changed -= SeriesChanged;

        base.Dispose(disposing);
    }

    private void SeriesChanged(object sender, EventArgs e) => GridVisualData.Changed(this);

    /// <summary>The values, chart type ("line", "area", "bar") and tone of a cell.</summary>
    internal (double[] Values, string Type, SparklineTone Tone) Data(GridVisualContext c)
    {
        ChartSeries model = c.Value as ChartSeries ?? Series;
        double[] values = model is not null
            ? ChartData.Points(model, c.Value is IEnumerable && c.Value is not string ? c.Value : null).Select(p => p.Value).Where(double.IsFinite).ToArray()
            : c.Value is double[] samples ? samples.Where(double.IsFinite).ToArray()
            : c.Value is IEnumerable list && c.Value is not string ? list.Cast<object>().Select(v => GridVisualData.Number(v, double.NaN)).Where(double.IsFinite).ToArray()
            : [];
        string type = model is null ? ChartType.ToString().ToLowerInvariant()
            : model.ChartType == Forms.ChartType.Area ? "area"
            : model.ChartType is Forms.ChartType.Bar or Forms.ChartType.Column ? "bar" : "line";
        SparklineTone fallback = model is null ? Tone : Enum.TryParse(model.Tone.ToString(), out SparklineTone t) ? t : Tone;
        return (values, type, GridVisualData.Tone(c.Member(ToneMember), fallback));
    }

    /// <summary>The plot geometry of the web renderer: points in a width x height box and the zero baseline.</summary>
    internal static (PointF[] Points, float Baseline) Geometry(double[] values, double? minimum, double? maximum, float width, float height, string type, bool rtl)
    {
        if (values.Length == 0)
            return ([], height);

        double low = values.Min(), high = values.Max();
        if (type != "line")
        {
            low = Math.Min(low, 0);
            high = Math.Max(high, 0);
        }

        if (minimum.HasValue)
            low = minimum.Value;

        if (maximum.HasValue)
            high = maximum.Value;

        if (high <= low)
        {
            double center = minimum ?? maximum ?? low;
            double delta = Math.Max(Math.Abs(center) * 0.05, 1);
            low = minimum ?? Math.Max(-double.MaxValue, center - delta);
            high = maximum ?? Math.Min(double.MaxValue, center + delta);
        }

        double scale = Math.Max(Math.Abs(low), Math.Abs(high));
        if (scale == 0)
            scale = 1;

        double span = high / scale - low / scale;
        float Y(double value)
        {
            double ratio = span > 0 ? (Math.Max(low, Math.Min(high, value)) / scale - low / scale) / span : 0.5;
            return (float)(height * (1 - ratio));
        }

        PointF[] points = new PointF[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            double fraction = type == "bar" ? (i + 0.5) / values.Length : values.Length == 1 ? 0.5 : (double)i / (values.Length - 1);
            points[i] = new PointF((float)((rtl ? 1 - fraction : fraction) * width), Y(values[i]));
        }

        return (points, Y(0));
    }

    void IGridVisualColumn.Paint(GridVisualContext c)
    {
        (double[] values, string type, SparklineTone sparkTone) = Data(c);
        Color color = GridVisualPaint.Tone(sparkTone.ToString());
        if (!c.Enabled)
            color = VisualPaint.Alpha(color, 0.5);

        Graphics g = c.Graphics;
        Font detail = GridVisualPaint.DetailFont;
        string text = ShowValue && values.Length > 0 ? string.Format(CultureInfo.CurrentCulture, ValueFormat, values[^1]) : "";
        int textWidth = text.Length > 0 ? GridVisualPaint.Measure(text, detail).Width : 0;

        // The SVG takes the remaining width (flex: 1, at least 16 px) and 34 px of height; the value follows (gap 8).
        int width = Math.Max(16, c.Bounds.Width - (textWidth > 0 ? textWidth + 8 : 0));
        RectangleF box = new(c.RightToLeft ? c.Bounds.Right - width : c.Bounds.X, c.Bounds.Y + (c.Bounds.Height - ViewHeight) / 2f, width, ViewHeight);
        float sx = box.Width / ViewWidth, sy = box.Height / ViewHeight;
        PointF Map(PointF p) => new(box.X + (p.X + 2) * sx, box.Y + (p.Y + 2) * sy);

        (PointF[] points, float baseline) = Geometry(values, Minimum, Maximum, PlotWidth, PlotHeight, type, c.RightToLeft);
        if (points.Length > 0)
        {
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (type == "bar")
            {
                float barWidth = PlotWidth / points.Length * 0.7f;
                Color muted = GridVisualPaint.Neutral;
                for (int i = 0; i < points.Length; i++)
                {
                    PointF a = Map(new PointF(points[i].X - barWidth / 2, Math.Min(points[i].Y, baseline)));
                    PointF b = Map(new PointF(points[i].X + barWidth / 2, Math.Max(points[i].Y, baseline)));
                    using SolidBrush brush = new(i == points.Length - 1 ? color : muted);
                    g.FillRectangle(brush, a.X, a.Y, Math.Max(0.5f, b.X - a.X), Math.Max(0.5f, b.Y - a.Y));
                }
            }
            else
            {
                PointF[] mapped = points.Select(Map).ToArray();
                if (type == "area" && mapped.Length > 1)
                {
                    using GraphicsPath area = new();
                    area.AddLines(mapped);
                    area.AddLine(mapped[^1], Map(new PointF(points[^1].X, baseline)));
                    area.AddLine(Map(new PointF(points[^1].X, baseline)), Map(new PointF(points[0].X, baseline)));
                    area.CloseFigure();
                    using SolidBrush fill = new(VisualPaint.Alpha(color, 0.18));
                    g.FillPath(fill, area);
                }

                if (mapped.Length > 1)
                {
                    using Pen pen = new(color, 1.7f) { LineJoin = LineJoin.Round };
                    g.DrawLines(pen, mapped);
                }
                else
                {
                    PointF p = Map(new PointF(PlotWidth / 2, points[0].Y));
                    VisualPaint.FillEllipse(g, color, new RectangleF(p.X - 2 * sx, p.Y - 2, 4 * sx, 4));
                }
            }

            g.Restore(state);
        }

        if (text.Length > 0)
        {
            Rectangle valueBounds = c.RightToLeft
                ? new Rectangle(c.Bounds.X, c.Bounds.Y, textWidth, c.Bounds.Height)
                : new Rectangle(c.Bounds.Right - textWidth, c.Bounds.Y, textWidth, c.Bounds.Height);
            GridVisualPaint.Text(g, text, detail, valueBounds, color, c.RightToLeft);
        }
    }

    string IGridVisualColumn.HitTest(GridVisualContext c, Point point) => null;

    bool IGridVisualColumn.Activate(DataGridViewVisualCell cell, int rowIndex, string role) => false;
}

/// <summary>The cell of a <see cref="DataGridViewSparklineColumn"/>.</summary>
public class DataGridViewSparklineCell : DataGridViewVisualCell
{
}
