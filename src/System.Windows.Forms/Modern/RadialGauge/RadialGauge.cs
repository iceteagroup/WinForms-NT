// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays a read-only circular capacity gauge with absolute tone thresholds.
/// </summary>
/// <remarks>
/// Values outside the range remain available as text; only the painted fill is clamped.
/// Thresholds use the same nonnegative absolute boundaries as MeterBar, even when Minimum is negative.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
/// var gauge = new RadialGauge { Value = 81, Shape = RadialGaugeShape.Arc, Label = "MEMORY" };
/// gauge.Thresholds.Add(new MeterThreshold(75, MeterTone.Warning));
/// gauge.Thresholds.Add(new MeterThreshold(90, MeterTone.Danger));
/// this.Controls.Add(gauge);
/// ]]>
/// </code>
/// </example>
[ToolboxItem(true)]
[DefaultProperty(nameof(Value))]
[DefaultEvent(nameof(ValueChanged))]
[DefaultBindingProperty(nameof(Value))]
[Description("Circular capacity gauge with absolute tone thresholds.")]
[Category("Modern")]
public partial class RadialGauge : Control
{
    #region Constructors

    /// <summary>
    /// Initializes a nonfocusable gauge with a range of zero to one hundred.
    /// </summary>
    public RadialGauge()
    {
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        Thresholds.Changed += SettingsChanged;
        InitializeNT();
    }
    #endregion

    #region Events

    private static readonly object s_valueChangedEvent = new();
    private static readonly object s_thresholdCrossedEvent = new();

    /// <summary>
    /// Occurs after Value changes.
    /// </summary>
    [Category("Property Changed")]
    [Description("Occurs after Value changes.")]
    public event EventHandler ValueChanged
    {
        add => Events.AddHandler(s_valueChangedEvent, value);
        remove => Events.RemoveHandler(s_valueChangedEvent, value);
    }

    /// <summary>
    /// Raises ValueChanged.
    /// </summary>
    /// <param name="e">Event data captured for this change.</param>
    protected virtual void OnValueChanged(EventArgs e) =>
        ((EventHandler)Events[s_valueChangedEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs after ValueChanged for each crossed boundary, in traversal order.
    /// </summary>
    [Category("Action")]
    [Description("Occurs for every absolute threshold crossed by Value.")]
    public event EventHandler<MeterThresholdEventArgs> ThresholdCrossed
    {
        add => Events.AddHandler(s_thresholdCrossedEvent, value);
        remove => Events.RemoveHandler(s_thresholdCrossedEvent, value);
    }

    /// <summary>
    /// Raises ThresholdCrossed.
    /// </summary>
    /// <param name="e">Event data captured for this change.</param>
    protected virtual void OnThresholdCrossed(MeterThresholdEventArgs e) =>
        ((EventHandler<MeterThresholdEventArgs>)Events[s_thresholdCrossedEvent])?.Invoke(this, e);
    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets the finite absolute value. The default is zero.
    /// </summary>
    /// <remarks>
    /// Threshold crossings are snapshotted before callbacks. Assigning the same value raises no events.
    /// Changes to range limits or thresholds do not raise ThresholdCrossed.
    /// </remarks>
    [DefaultValue(0d), Bindable(true)]
    [Category("Data"), Description("The finite absolute value.")]
    [Design.DesignerActionList]
    public double Value
    {
        get => value;
        set
        {
            ValidateFinite(value);
            if (this.value == value) return;
            double old = this.value;
            var crossings = Thresholds.Where(t => value > old ? old < t.From && t.From <= value : value < t.From && t.From <= old)
                .OrderBy(t => value > old ? t.From : -t.From)
                .Select(t => new MeterThresholdEventArgs(t.From, t.Tone, old, value)).ToArray();
            this.value = value;
            AnimateValue(old);
            OnValueChanged(EventArgs.Empty);
            foreach (var crossing in crossings) OnThresholdCrossed(crossing);
        }
    }

    /// <summary>
    /// Gets or sets the finite lower bound, strictly less than Maximum.
    /// </summary>
    [DefaultValue(0d)]
    [Category("Data"), Description("The finite lower range bound.")]
    [Design.DesignerActionList]
    public double Minimum
    {
        get => minimum;
        set
        {
            ValidateFinite(value);
            if (value >= Maximum) throw new ArgumentOutOfRangeException(nameof(value));
            if (minimum == value) return;
            minimum = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the finite upper bound, strictly greater than Minimum.
    /// </summary>
    [DefaultValue(100d)]
    [Category("Data"), Description("The finite upper range bound.")]
    [Design.DesignerActionList]
    public double Maximum
    {
        get => maximum;
        set
        {
            ValidateFinite(value);
            if (value <= Minimum) throw new ArgumentOutOfRangeException(nameof(value));
            if (maximum == value) return;
            maximum = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the ring or arc layout. Uncustomized angles follow the shape.
    /// </summary>
    [DefaultValue(RadialGaugeShape.Ring)]
    [Category("Appearance"), Description("The ring or arc layout.")]
    public RadialGaugeShape Shape
    {
        get => shape;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(RadialGaugeShape));
            if (shape == value) return;
            shape = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets stroke thickness in pixels; the renderer caps it to fit small gauges.
    /// </summary>
    [DefaultValue(8)]
    [Category("Appearance"), Description("The stroke thickness in pixels.")]
    public int Thickness
    {
        get => thickness;
        set
        {
            if (value < 1) throw new ArgumentOutOfRangeException(nameof(value));
            if (thickness == value) return;
            thickness = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the tone used when no threshold matches.
    /// </summary>
    [DefaultValue(MeterTone.Primary)]
    [Category("Appearance"), Description("The tone used when no threshold matches.")]
    public MeterTone Tone
    {
        get => tone;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(MeterTone));
            if (tone == value) return;
            tone = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the plain-text label beneath the value.
    /// </summary>
    [DefaultValue("")]
    [Category("Appearance"), Description("The plain-text label beneath the value.")]
    public string Label
    {
        get => label;
        set
        {
            value ??= "";
            if (label == value) return;
            label = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets a composite format using Value, Minimum, Maximum, and the range fraction.
    /// </summary>
    /// <remarks>
    /// Uses CurrentCulture. Arguments are {0}=Value, {1}=Minimum, {2}=Maximum, {3}=fraction of the range.
    /// The default "{3:P0}" displays a percentage. The fraction is clamped to zero through one.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// gauge.ValueFormat = "{0:N1} GB";
    /// ]]>
    /// </code>
    /// </example>
    [DefaultValue("{3:P0}")]
    [Category("Appearance"), Description("Composite format: {0}=Value, {1}=Minimum, {2}=Maximum, {3}=range fraction.")]
    public string ValueFormat
    {
        get => valueFormat;
        set
        {
            value ??= "{3:P0}";
            _ = string.Format(CultureInfo.CurrentCulture, value, Value, Minimum, Maximum, Fraction);
            if (valueFormat == value) return;
            valueFormat = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets whether the formatted center value is visible.
    /// </summary>
    [DefaultValue(true)]
    [Category("Appearance"), Description("Whether the center value is visible.")]
    public bool ShowValue
    {
        get => showValue;
        set
        {
            if (showValue == value) return;
            showValue = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets whether value updates animate, respecting reduced-motion preferences.
    /// </summary>
    [DefaultValue(false)]
    [Category("Behavior"), Description("Whether value updates animate, respecting reduced motion.")]
    public bool Animated
    {
        get => animated;
        set
        {
            if (animated == value) return;
            animated = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the angle. Clockwise degrees from three o’clock; defaults to -90 for Ring and 180 for Arc.
    /// </summary>
    /// <remarks>
    /// An explicitly assigned angle is retained when Shape changes. Reset in the designer to restore automatic defaults.
    /// Angles remain clockwise in right-to-left layouts.
    /// </remarks>
    [Category("Appearance"), Description("The clockwise start angle in degrees from three o’clock.")]
    public int StartAngle
    {
        get => startAngle ?? (Shape == RadialGaugeShape.Ring ? -90 : 180);
        set
        {
            if (startAngle == value) return;
            startAngle = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the angle. Clockwise sweep from 1 through 360 degrees; defaults to 360 for Ring and 180 for Arc.
    /// </summary>
    /// <remarks>
    /// An explicitly assigned angle is retained when Shape changes. Reset in the designer to restore automatic defaults.
    /// Angles remain clockwise in right-to-left layouts.
    /// </remarks>
    [Category("Appearance"), Description("The clockwise sweep from 1 to 360 degrees.")]
    public int SweepAngle
    {
        get => sweepAngle ?? (Shape == RadialGaugeShape.Ring ? 360 : 180);
        set
        {
            if (value < 1 || value > 360) throw new ArgumentOutOfRangeException(nameof(value));
            if (sweepAngle == value) return;
            sweepAngle = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets the observed collection of absolute tone boundaries shared with MeterBar.
    /// </summary>
    /// <remarks>
    /// The highest matching boundary wins; the last item wins equal boundaries. Editing items refreshes the gauge.
    /// Boundaries are inclusive on upward crossings and exclusive on downward crossings.
    /// </remarks>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [Category("Data"), Description("The observed collection of absolute tone boundaries.")]
    public MeterThresholdCollection Thresholds { get; } = new MeterThresholdCollection();

    /// <summary>
    /// Gets the effective tone after applying thresholds.
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MeterTone CurrentTone => Thresholds.Where(t => t.From <= Value).OrderBy(t => t.From).LastOrDefault()?.Tone ?? Tone;

    /// <summary>
    /// Gets the server-formatted value using the current culture.
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string ValueText => string.Format(CultureInfo.CurrentCulture, ValueFormat, Value, Minimum, Maximum, Fraction);

    /// <summary>
    /// Gets the default size of 140 by 140 pixels.
    /// </summary>
    protected override Size DefaultSize => new Size(140, 140);

    /// <summary>
    /// Gets or sets tab participation. The default is false.
    /// </summary>
    [DefaultValue(false)]
    public new bool TabStop { get => base.TabStop; set => base.TabStop = value; }

    #endregion

    #region Methods

    /// <summary>
    /// Detaches threshold notifications before releasing resources.
    /// </summary>
    /// <param name="disposing">Whether managed resources should be released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing) { Thresholds.Changed -= SettingsChanged; _animation.Dispose(); }
        base.Dispose(disposing);
    }
    #endregion

    #region Implementation

    private double value, minimum;
    private double maximum = 100;
    private RadialGaugeShape shape;
    private int? startAngle, sweepAngle;
    private int thickness = 8;
    private MeterTone tone = MeterTone.Primary;
    private string label = "", valueFormat = "{3:P0}";
    private bool showValue = true, animated;
    private double Fraction
    {
        get
        {
            double scale = Math.Max(Math.Abs(Minimum), Math.Abs(Maximum));
            return (Math.Clamp(Value, Minimum, Maximum) / scale - Minimum / scale) / (Maximum / scale - Minimum / scale);
        }
    }
    private void ResetStartAngle() { startAngle = null; Invalidate(); }
    private void ResetSweepAngle() { sweepAngle = null; Invalidate(); }
    private bool ShouldSerializeStartAngle() => startAngle.HasValue;
    private bool ShouldSerializeSweepAngle() => sweepAngle.HasValue;
    private void SettingsChanged(object sender, EventArgs e) => Invalidate();
    private static void ValidateFinite(double value)
    {
        if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value), "The value must be finite.");
    }
    #endregion

}

/// <summary>
/// Specifies the default geometry of a radial gauge.
/// </summary>
/// <remarks>
/// <para>
/// Select one of the named values, such as <see cref="RadialGaugeShape.Ring" />, <see cref="RadialGaugeShape.Arc" />. The member descriptions define the behavior of each value.
/// </para>
/// </remarks>
public enum RadialGaugeShape
{

    /// <summary>
    /// A full circle starting at twelve o’clock.
    /// </summary>
    Ring,

    /// <summary>
    /// An upper semicircle starting at nine o’clock.
    /// </summary>
    Arc
}
