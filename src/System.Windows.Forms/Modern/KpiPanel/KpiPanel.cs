// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays one formatted metric with an optional trend, icon, accent, and compact visual.
/// </summary>
/// <remarks>
/// Assign display text to Value; the control never parses it as a number. Trend is formatted on the
/// server using TrendFormat and the current culture. Positive trends use the success color and negative
/// trends use the danger color independently of Tone. Sparkline updates reuse the existing client widget.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
/// var card = new KpiPanel
/// {
///  Title = "ON-TIME DELIVERIES", Value = "96.1%", Caption = "vs. last 7 days",
///  Trend = 2.4m, Tone = KpiTone.Success, AccentPosition = KpiAccentPosition.Top,
///  Visual = KpiVisual.ProgressBar, ProgressValue = 96.1, Maximum = 100, Clickable = true
/// };
/// card.Click += (sender, e) => MessageBox.Show("Delivery details");
/// this.Controls.Add(card);
/// ]]>
/// </code>
/// </example>
[ToolboxItem(true)]
[DefaultProperty(nameof(Value))]
[DefaultEvent(nameof(Click))]
[DefaultBindingProperty(nameof(Value))]
[Description("Metric card with formatted value, trend, icon, accent, and optional sparkline or progress bar.")]
[Category("Modern")]
public partial class KpiPanel : Control
{
    #region Constructors

    /// <summary>
    /// Initializes an empty metric card with no visual, no accent, and card activation disabled.
    /// </summary>
    public KpiPanel()
    {
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        InitializeNT();
    }
    #endregion

    #region Events

    private static readonly object s_valueChangedEvent = new();
    private static readonly object s_iconClickEvent = new();

    /// <summary>
    /// Occurs after the displayed Value changes. Assigning the same text does not raise the event.
    /// </summary>
    [Category("Property Changed")]
    [Description("Occurs after the displayed Value changes.")]
    public event EventHandler ValueChanged
    {
        add => Events.AddHandler(s_valueChangedEvent, value);
        remove => Events.RemoveHandler(s_valueChangedEvent, value);
    }

    /// <summary>
    /// Occurs when the visible icon is activated with the pointer or keyboard.
    /// </summary>
    /// <remarks>
    /// Icon activation is independent of Clickable and does not also raise Click. Disabled cards suppress both events.
    /// </remarks>
    [Category("Action")]
    [Description("Occurs when the icon is activated, independently of the card Click event.")]
    public event EventHandler IconClick
    {
        add => Events.AddHandler(s_iconClickEvent, value);
        remove => Events.RemoveHandler(s_iconClickEvent, value);
    }

    /// <summary>
    /// Raises ValueChanged.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnValueChanged(EventArgs e) => ((EventHandler)Events[s_valueChangedEvent])?.Invoke(this, e);

    /// <summary>
    /// Raises IconClick.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnIconClick(EventArgs e) => ((EventHandler)Events[s_iconClickEvent])?.Invoke(this, e);
    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets the plain-text metric title. The default is an empty string.
    /// </summary>
    [Category("Appearance"), DefaultValue(""), Localizable(true), Bindable(true)]
    [Description("Plain-text metric title.")]
    [Design.DesignerActionList]
    public string Title { get => title; set => SetText(ref title, value); }

    /// <summary>
    /// Gets or sets the already formatted metric text. The default is an empty string.
    /// </summary>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// card.Value = (0.492).ToString("P1", System.Globalization.CultureInfo.CurrentCulture);
    /// ]]>
    /// </code>
    /// </example>
    [Category("Appearance"), DefaultValue(""), Localizable(true), Bindable(true)]
    [Description("Already formatted metric text. Changing it raises ValueChanged.")]
    [Design.DesignerActionList]
    public string Value
    {
        get => value;
        set
        {
            if (SetText(ref this.value, value)) OnValueChanged(EventArgs.Empty);
        }
    }

    /// <summary>
    /// Gets or sets optional plain-text detail below the metric. The default is an empty string.
    /// </summary>
    [Category("Appearance"), DefaultValue(""), Localizable(true), Bindable(true)]
    [Description("Optional wrapping plain-text detail below the metric.")]
    public string Caption { get => caption; set => SetText(ref caption, value); }

    /// <summary>
    /// Gets or sets an icon image source or file path, file URL or data URI. Empty hides the icon button.
    /// </summary>
    [Category("Appearance"), DefaultValue(""), Localizable(true)]
    [Description("Icon image source or file path, file URL or data URI. Empty hides the icon button.")]
    public string Icon { get => icon; set => SetText(ref icon, value); }

    /// <summary>
    /// Gets or sets a signed trend, or null to hide the trend. The default is null.
    /// </summary>
    /// <remarks>
    /// The value is independent of Value and ProgressValue. An upward or downward marker indicates its sign;
    /// zero uses a neutral marker. Whether an increase is desirable is application-specific.
    /// </remarks>
    [Category("Data"), DefaultValue(null), Bindable(true)]
    [Description("Signed decimal trend. Null hides it; positive, negative, and zero values use distinct markers.")]
    public decimal? Trend
    {
        get => trend;
        set { if (trend == value) return; trend = value; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets the .NET numeric format for Trend. The default is "0.##".
    /// </summary>
    /// <remarks>
    /// Formats the signed decimal using the current culture. This is a numeric format, not a composite format.
    /// Use positive and negative custom sections when the direction marker should replace a minus sign.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// card.Trend = -2.4m;
    /// card.TrendFormat = "0.0;0.0;0"; // Downward marker followed by 2.4.
    /// ]]>
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The format is null.</exception>
    /// <exception cref="FormatException">The numeric format is invalid.</exception>
    [Category("Appearance"), DefaultValue("0.##"), Localizable(true)]
    [Description(".NET numeric format for the signed Trend, evaluated using the current culture.")]
    public string TrendFormat
    {
        get => trendFormat;
        set
        {
            ArgumentNullException.ThrowIfNull(value, nameof(value));
            _ = 0m.ToString(value, CultureInfo.CurrentCulture);
            SetText(ref trendFormat, value);
        }
    }

    /// <summary>
    /// Gets or sets the semantic accent and visual color. The default is Primary.
    /// </summary>
    [Category("Appearance"), DefaultValue(KpiTone.Primary)]
    [Description("Semantic theme color for the accent and visual; trend direction colors are independent.")]
    public KpiTone Tone
    {
        get => tone;
        set { ValidateEnum(value); if (tone == value) return; tone = value; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets accent placement. The default is None. Left becomes the leading edge in right-to-left layout.
    /// </summary>
    [Category("Appearance"), DefaultValue(KpiAccentPosition.None)]
    [Description("Accent along the top or leading edge, or none. Left is mirrored in right-to-left layout.")]
    public KpiAccentPosition AccentPosition
    {
        get => accentPosition;
        set { ValidateEnum(value); if (accentPosition == value) return; accentPosition = value; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets the compact visual below the metric. The default is None.
    /// </summary>
    /// <remarks>
    /// Changing modes retains both SparklineValues and ProgressValue so the application can switch back.
    /// Gauge uses ProgressValue and Maximum with the card’s Tone; Value remains independently formatted.
    /// </remarks>
    [Category("Appearance"), DefaultValue(KpiVisual.None)]
    [Description("Optional sparkline or progress bar below the metric. Switching modes retains their data.")]
    public KpiVisual Visual
    {
        get => visual;
        set { ValidateEnum(value); if (visual == value) return; visual = value; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets an observable ChartSeries used by the compact sparkline.
    /// </summary>
    /// <remarks>
    /// The series is shared and remains owned by the application. Line, area and bar series
    /// use their corresponding compact geometry; other series use a line of their Value samples.
    /// Null restores SparklineValues. Call Invalidate after changing an external data source.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// card.Visual = KpiVisual.Sparkline;
    /// card.ChartSeries = revenueSeries;
    /// ]]>
    /// </code>
    /// </example>
    [DefaultValue(null), Category("Data"), Description("Gets or sets a shared ChartSeries projected into the compact sparkline; null uses SparklineValues.")]
    public ChartSeries ChartSeries
    {
        get => chartSeries;
        set
        {
            if (ReferenceEquals(chartSeries, value)) return;
            if (chartSeries != null) chartSeries.Changed -= ChartSeriesChanged;
            chartSeries = value;
            if (chartSeries != null) chartSeries.Changed += ChartSeriesChanged;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets a copy of the finite sparkline samples, or replaces them. Null clears the samples.
    /// </summary>
    /// <remarks>
    /// Samples remain in supplied order and are not trimmed. Assign a new array to update the visual;
    /// editing the supplied array or returned copy does not change the control. Update sends new data to
    /// the existing client sparkline without recreating the card.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// card.Visual = KpiVisual.Sparkline;
    /// card.SparklineValues = new double[] { 65, 72, 68, 59, 49.2 };
    /// card.Value = "49.2%";
    /// ]]>
    /// </code>
    /// </example>
    /// <exception cref="ArgumentOutOfRangeException">A sample is NaN or infinite.</exception>
    [Category("Data"), Bindable(true), MergableProperty(false)]
    [Description("Finite samples in chronological order. Assign a new array to update the existing sparkline.")]
    public double[] SparklineValues
    {
        get => (double[])sparklineValues.Clone();
        set
        {
            var samples = value ?? Array.Empty<double>();
            foreach (double sample in samples)
                if (!double.IsFinite(sample)) throw new ArgumentOutOfRangeException(nameof(value), "Samples must be finite.");
            if (sparklineValues.SequenceEqual(samples)) return;
            sparklineValues = (double[])samples.Clone();
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the nonnegative absolute progress amount. The default is zero.
    /// </summary>
    /// <remarks>
    /// Values above Maximum are retained, but the visible bar or gauge is capped at full capacity. This does not change Value.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The amount is negative or nonfinite.</exception>
    [Category("Data"), DefaultValue(0d), Bindable(true)]
    [Description("Nonnegative absolute progress. Values above Maximum are retained but the visible fill is capped.")]
    public double ProgressValue
    {
        get => progressValue;
        set { ValidateAmount(value); if (progressValue == value) return; progressValue = value; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets the positive finite progress capacity. The default is 100.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The capacity is nonfinite or is not positive.</exception>
    [Category("Behavior"), DefaultValue(100d)]
    [Description("Positive finite capacity used to scale ProgressValue.")]
    public double Maximum
    {
        get => maximum;
        set
        {
            ValidateAmount(value);
            if (value == 0) throw new ArgumentOutOfRangeException(nameof(value), "Maximum must be positive.");
            if (maximum == value) return;
            maximum = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets whether the card surface raises Click. The default is false.
    /// </summary>
    /// <remarks>
    /// Setting this property also sets TabStop and the Selectable style to the same value. An enabled clickable
    /// card supports pointer activation, Enter, and Space. The icon remains independently interactive.
    /// </remarks>
    [Category("Behavior"), DefaultValue(false)]
    [Description("Enables card Click activation and sets TabStop and the Selectable style. The icon remains independently interactive.")]
    public bool Clickable
    {
        get => clickable;
        set
        {
            if (clickable == value) return;
            clickable = value;
            TabStop = value;
            SetStyle(ControlStyles.Selectable, value);
            Cursor = value ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets the default card size of 270 by 160 pixels.
    /// </summary>
    protected override Size DefaultSize => new Size(270, 160);

    /// <summary>
    /// Gets or sets card tab navigation participation. The default is false.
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
    /// Restores the default empty sparkline sample array.
    /// </summary>
    public void ResetSparklineValues() => SparklineValues = null;
    #endregion

    #region Implementation

    private string noSamplesText = null;

    private string samplesSummaryText = null;

    private string sampleSummaryText = null;

    private string title = "", value = "", caption = "", icon = "", trendFormat = "0.##";
    private decimal? trend;
    private ChartSeries chartSeries;

    /// <summary>
    /// Releases observation of an application-owned chart series.
    /// </summary>
    /// <param name="disposing">Whether managed resources are being released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing && chartSeries != null) chartSeries.Changed -= ChartSeriesChanged;
        base.Dispose(disposing);
    }

    private void ChartSeriesChanged(object sender, EventArgs e) => Invalidate();

    private KpiTone tone = KpiTone.Primary;
    private KpiAccentPosition accentPosition;
    private KpiVisual visual;
    private double[] sparklineValues = Array.Empty<double>();
    private double progressValue, maximum = 100;
    private bool clickable;

    private bool ShouldSerializeSparklineValues() => sparklineValues.Length != 0;

    private bool SetText(ref string field, string next)
    {
        next ??= "";
        if (field == next) return false;
        field = next;
        Invalidate();
        return true;
    }

    private static void ValidateEnum<T>(T value) where T : struct, Enum
    {
        if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), Convert.ToInt32(value), typeof(T));
    }

    private static void ValidateAmount(double value)
    {
        if (!double.IsFinite(value) || value < 0) throw new ArgumentOutOfRangeException(nameof(value), "Amount must be finite and nonnegative.");
    }
    #endregion

}
