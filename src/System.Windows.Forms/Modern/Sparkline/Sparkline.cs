// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays a compact line, area, or bar chart without axes.
/// </summary>
/// <remarks>
/// Samples use absolute units. The newest MaxPoints samples are retained. Click is inherited from Control.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
/// var chart = new Sparkline { ChartType = SparklineChartType.Area, MaxPoints = 60, ShowLastPoint = true };
/// chart.Values = new double[] { 12, 18, 14, 25, 20 };
/// this.Controls.Add(chart);
/// chart.Push(28);
/// ]]>
/// </code>
/// </example>
[ToolboxItem(true)]
[DefaultProperty(nameof(Values))]
[DefaultEvent(nameof(PointHover))]
[DefaultBindingProperty(nameof(Values))]
[Description("Compact line, area, or bar chart with a rolling window and optional threshold band.")]
[Category("Modern")]
public partial class Sparkline : Control
{
    #region Constructors

    /// <summary>
    /// Initializes an empty, nonfocusable sparkline with a 30-sample rolling window.
    /// </summary>
    public Sparkline()
    {
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        InitializeNT();
    }
    #endregion

    #region Events

    private static readonly object s_pointHoverEvent = new();

    /// <summary>
    /// Occurs when the pointer enters a different sample's horizontal region.
    /// </summary>
    /// <remarks>
    /// Stale notifications received after the sample window changes are ignored.
    /// Notifications also reach overrides of OnPointHover when no event handler is attached.
    /// </remarks>
    [Category("Action")]
    [Description("Occurs when the pointer enters a different sample, reporting its window index and absolute value.")]
    public event EventHandler<SparklinePointEventArgs> PointHover
    {
        add => Events.AddHandler(s_pointHoverEvent, value);
        remove => Events.RemoveHandler(s_pointHoverEvent, value);
    }

    /// <summary>
    /// Raises PointHover with a snapshot of the hovered sample.
    /// </summary>
    /// <param name="e">Sample index and value.</param>
    protected virtual void OnPointHover(SparklinePointEventArgs e) =>
        ((EventHandler<SparklinePointEventArgs>)Events[s_pointHoverEvent])?.Invoke(this, e);
    #endregion

    #region Properties

    /// <summary>
    /// Gets a copy of the samples or replaces them, retaining the newest MaxPoints values.
    /// </summary>
    /// <remarks>
    /// Null clears the chart. Mutating the source array or returned copy does not affect the control.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A sample is NaN or infinite.</exception>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// chart.Values = new double[] { 10, 20, 15 };
    /// var samples = chart.Values;
    /// samples[0] = 12;
    /// chart.Values = samples; // Assign the edited copy to update the chart.
    /// ]]>
    /// </code>
    /// </example>
    [Category("Data")]
    [Description("Finite samples in chronological order. Only the newest MaxPoints samples are retained.")]
    [Bindable(true)]
    [MergableProperty(false)]
    [Design.DesignerActionList]
    public double[] Values
    {
        get => (double[])values.Clone();
        set
        {
            var samples = value ?? Array.Empty<double>();
            foreach (double sample in samples) ValidateFinite(sample, nameof(Values));
            var next = samples.Skip(Math.Max(0, samples.Length - maxPoints)).ToArray();
            if (values.SequenceEqual(next)) return;
            values = next;
            DataChanged();
        }
    }

    /// <summary>
    /// Clears the samples, restoring the default Values property.
    /// </summary>
    public void ResetValues() => Clear();

    /// <summary>
    /// Gets or sets the chart mode. The default is Line.
    /// </summary>
    [Category("Appearance"), DefaultValue(SparklineChartType.Line)]
    [Description("Draws a line, filled area, or individual bars.")]
    public SparklineChartType ChartType
    {
        get => chartType;
        set
        {
            ValidateEnum(value);
            if (chartType == value) return;
            chartType = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the semantic color. The default is Primary.
    /// </summary>
    /// <remarks>
    /// LineColor, when nonempty, overrides this color.
    /// </remarks>
    [Category("Appearance"), DefaultValue(SparklineTone.Primary)]
    [Description("Semantic theme color used when LineColor is empty.")]
    public SparklineTone Tone
    {
        get => tone;
        set
        {
            ValidateEnum(value);
            if (tone == value) return;
            tone = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets a custom chart color. Color.Empty uses the theme's Tone color.
    /// </summary>
    [Category("Appearance"), DefaultValue(typeof(Color), "")]
    [Description("Overrides the tone color for the line, area, and last bar. Empty uses the theme.")]
    public Color LineColor
    {
        get => lineColor;
        set
        {
            if (lineColor == value) return;
            lineColor = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets line thickness in pixels. The default is 2.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The width is less than one.</exception>
    [Category("Appearance"), DefaultValue(2)]
    [Description("Line thickness in pixels. Does not change bar width.")]
    public int LineWidth
    {
        get => lineWidth;
        set
        {
            if (value < 1) throw new ArgumentOutOfRangeException(nameof(value));
            if (lineWidth == value) return;
            lineWidth = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets whether the last line or area sample has a marker. The default is false.
    /// </summary>
    /// <remarks>
    /// A single sample always has a marker. Bar charts always accent the last bar.
    /// </remarks>
    [Category("Appearance"), DefaultValue(false)]
    [Description("Marks the newest sample in line and area modes. A single sample always has a marker.")]
    public bool ShowLastPoint
    {
        get => showLastPoint;
        set
        {
            if (showLastPoint == value) return;
            showLastPoint = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the lower scale bound, or null for automatic scaling.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The bound is nonfinite or is not less than Maximum.</exception>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// chart.Minimum = 0;
    /// chart.Maximum = 100;
    /// chart.Values = new double[] { -10, 40, 120 }; // Drawing is clipped; sample values are retained.
    /// chart.Minimum = null; // Restores an automatic lower bound.
    /// ]]>
    /// </code>
    /// </example>
    [Category("Behavior"), DefaultValue(null)]
    [Description("Fixed lower bound in sample units, or null for automatic scaling. Values outside the scale are clipped.")]
    public double? Minimum
    {
        get => minimum;
        set
        {
            ValidateFinite(value, nameof(Minimum));
            if (value.HasValue && maximum.HasValue && value >= maximum)
                throw new ArgumentOutOfRangeException(nameof(value), "Minimum must be less than Maximum.");
            if (minimum == value) return;
            minimum = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the upper scale bound, or null for automatic scaling.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The bound is nonfinite or is not greater than Minimum.</exception>
    [Category("Behavior"), DefaultValue(null)]
    [Description("Fixed upper bound in sample units, or null for automatic scaling. Values outside the scale are clipped.")]
    public double? Maximum
    {
        get => maximum;
        set
        {
            ValidateFinite(value, nameof(Maximum));
            if (value.HasValue && minimum.HasValue && value <= minimum)
                throw new ArgumentOutOfRangeException(nameof(value), "Maximum must be greater than Minimum.");
            if (maximum == value) return;
            maximum = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the absolute level above which a threshold band is drawn, or null to hide it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The threshold is not finite.</exception>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// chart.Minimum = 0;
    /// chart.Maximum = 100;
    /// chart.Threshold = 75; // Shades values above 75 without changing the scale.
    /// chart.Threshold = null; // Hides the band.
    /// ]]>
    /// </code>
    /// </example>
    [Category("Appearance"), DefaultValue(null)]
    [Description("Absolute threshold level. Shades the region above it without changing the scale; null hides the band.")]
    public double? Threshold
    {
        get => threshold;
        set
        {
            ValidateFinite(value, nameof(Threshold));
            if (threshold == value) return;
            threshold = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets whether line and area paths use smooth curves. The default is false.
    /// </summary>
    /// <remarks>
    /// Curves remain between neighboring sample values. Bars ignore this property.
    /// </remarks>
    [Category("Appearance"), DefaultValue(false)]
    [Description("Uses smooth curves between samples in line and area modes, without overshooting adjacent values.")]
    public bool Smooth
    {
        get => smooth;
        set
        {
            if (smooth == value) return;
            smooth = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the positive rolling-window capacity. The default is 30.
    /// </summary>
    /// <remarks>
    /// Reducing capacity immediately discards the oldest excess samples.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The capacity is less than one.</exception>
    [Category("Behavior"), DefaultValue(30)]
    [Description("Maximum retained sample count. Reducing it discards the oldest samples immediately.")]
    public int MaxPoints
    {
        get => maxPoints;
        set
        {
            if (value < 1) throw new ArgumentOutOfRangeException(nameof(value));
            if (maxPoints == value) return;
            maxPoints = value;
            if (values.Length > value) { values = values.Skip(values.Length - value).ToArray(); DataChanged(); }
            else Invalidate();
        }
    }

    /// <summary>
    /// Gets the default chart size of 140 by 48 pixels.
    /// </summary>
    protected override Size DefaultSize => new Size(140, 48);

    /// <summary>
    /// Gets or sets tab navigation participation. The default is false.
    /// </summary>
    [DefaultValue(false)]
    public new bool TabStop { get => base.TabStop; set => base.TabStop = value; }


    /// <summary>
    /// Gets or sets the localized override for the "{0} sample. Latest value: {1}." text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// {0} is the sample count and {1} is the latest value. Used for the CLDR one category of the current UI culture. Literal braces can be written as <c>{{</c> and <c>}}</c>.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “{0} sample. Latest value: {1}.”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string SampleSummaryText
    {
        get => sampleSummaryText;
        set
        {
            if (sampleSummaryText == value) return;
            sampleSummaryText = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "{0} samples. Latest value: {1}." text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// {0} is the sample count and {1} is the latest value. Used for the CLDR other category of the current UI culture. Literal braces can be written as <c>{{</c> and <c>}}</c>.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “{0} samples. Latest value: {1}.”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string SamplesSummaryText
    {
        get => samplesSummaryText;
        set
        {
            if (samplesSummaryText == value) return;
            samplesSummaryText = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "No samples." text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “No samples.”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string NoSamplesText
    {
        get => noSamplesText;
        set
        {
            if (noSamplesText == value) return;
            noSamplesText = value;
            Invalidate();
        }
    }
    #endregion

    #region Methods

    /// <summary>
    /// Appends a sample, discarding the oldest sample when the window is full.
    /// </summary>
    /// <param name="value">Finite absolute sample value.</param>
    /// <exception cref="ArgumentOutOfRangeException">The sample is NaN or infinite.</exception>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// chart.MaxPoints = 3;
    /// chart.Values = new double[] { 10, 20, 30 };
    /// chart.Push(40); // Values now contains 20, 30, 40.
    /// ]]>
    /// </code>
    /// </example>
    public void Push(double value)
    {
        ValidateFinite(value, nameof(value));
        int keep = Math.Min(values.Length, maxPoints - 1);
        var next = new double[keep + 1];
        Array.Copy(values, values.Length - keep, next, 0, keep);
        next[keep] = value;
        values = next;
        DataChanged();
    }

    /// <summary>
    /// Removes all samples while preserving scale, style, and rolling-window settings.
    /// </summary>
    public void Clear() => Values = null;
    #endregion

    #region Implementation

    private string sampleSummaryText;
    private string samplesSummaryText;
    private string noSamplesText;

    private double[] values = Array.Empty<double>();

    private int maxPoints = 30;

    private int lineWidth = 2;

    private int revision;
    private int hoverIndex = -1;

    private SparklineChartType chartType;

    private SparklineTone tone = SparklineTone.Primary;

    private Color lineColor = Color.Empty;

    private double? minimum, maximum, threshold;

    private bool smooth, showLastPoint;

    private bool ShouldSerializeValues() => values.Length != 0;

    private void DataChanged() { revision = unchecked(revision + 1); hoverIndex = -1; Invalidate(); }

    private static void ValidateFinite(double? value, string name)
    {
        if (value.HasValue && !double.IsFinite(value.Value)) throw new ArgumentOutOfRangeException(name, "Values must be finite.");
    }

    private static void ValidateEnum<T>(T value) where T : struct, Enum
    {
        if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), Convert.ToInt32(value), typeof(T));
    }
    #endregion

}
