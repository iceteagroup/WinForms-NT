// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays read-only capacity usage with labels, semantic thresholds, and optional stacked segments.
/// </summary>
/// <remarks>
/// Value and all threshold and segment amounts use absolute units. Maximum determines the fill scale only.
/// Values above Maximum remain available as data and text, while the fill is capped at 100 percent.
/// Segments partition Value in collection order; any remainder uses the active threshold tone.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
/// var meter = new MeterBar { Label = "Memory", Maximum = 384, Value = 312.3, Format = "{0:N1} / {1:N0} GB" };
/// meter.Thresholds.Add(new MeterThreshold(300, MeterTone.Warning));
/// meter.Thresholds.Add(new MeterThreshold(360, MeterTone.Danger));
/// this.Controls.Add(meter);
/// ]]>
/// </code>
/// </example>
[ToolboxItem(true)]
[DefaultProperty(nameof(Value))]
[DefaultEvent(nameof(ValueChanged))]
[DefaultBindingProperty(nameof(Value))]
[Description("Read-only capacity meter with a label, value text, tone thresholds, and stacked segments.")]
[Category("Modern")]
public partial class MeterBar : Control
{
    #region Constructors

    /// <summary>
    /// Initializes an empty meter with a maximum of 100 and a six-pixel bar.
    /// </summary>
    public MeterBar()
    {
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        Thresholds.Changed += SettingsChanged;
        Segments.Changed += SettingsChanged;
        InitializeNT();
    }
    #endregion

    #region Events

    private static readonly object s_valueChangedEvent = new();
    private static readonly object s_thresholdCrossedEvent = new();

    /// <summary>
    /// Occurs after Value changes, before ThresholdCrossed notifications.
    /// </summary>
    /// <remarks>
    /// Assigning the same value does not raise this event.
    /// </remarks>
    [Category("Property Changed")]
    [Description("Occurs when Value changes, before any threshold crossing events.")]
    public event EventHandler ValueChanged
    {
        add => Events.AddHandler(s_valueChangedEvent, value);
        remove => Events.RemoveHandler(s_valueChangedEvent, value);
    }

    /// <summary>
    /// Occurs once for each absolute threshold crossed in either direction by a Value change.
    /// </summary>
    /// <remarks>
    /// Boundaries are inclusive on entry: old &lt; From &lt;= new upward, new &lt; From &lt;= old downward.
    /// Multiple crossings are reported in traversal order. Maximum and collection edits do not raise this event.
    /// </remarks>
    [Category("Behavior")]
    [Description("Occurs for each absolute threshold crossed when Value changes, in traversal order.")]
    public event EventHandler<MeterThresholdEventArgs> ThresholdCrossed
    {
        add => Events.AddHandler(s_thresholdCrossedEvent, value);
        remove => Events.RemoveHandler(s_thresholdCrossedEvent, value);
    }

    /// <summary>
    /// Raises ValueChanged.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnValueChanged(EventArgs e) => ((EventHandler)Events[s_valueChangedEvent])?.Invoke(this, e);

    /// <summary>
    /// Raises ThresholdCrossed for one boundary.
    /// </summary>
    /// <param name="e">Snapshot of the crossed boundary and the old and new usage.</param>
    protected virtual void OnThresholdCrossed(MeterThresholdEventArgs e) =>
        ((EventHandler<MeterThresholdEventArgs>)Events[s_thresholdCrossedEvent])?.Invoke(this, e);
    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets absolute usage. The default is 0. Usage may exceed Maximum.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not finite.</exception>
    [Category("Behavior")]
    [Description("Absolute usage. May exceed Maximum; the visible fill is capped at full capacity.")]
    [DefaultValue(0d)]
    [Bindable(true)]
    [RefreshProperties(RefreshProperties.Repaint)]
    [Design.DesignerActionList]
    public double Value
    {
        get => value;
        set
        {
            ValidateAmount(value, nameof(Value));
            if (this.value == value) return;
            double old = this.value;
            // Snapshot boundaries before raising user callbacks, which may edit the collection.
            var crossed = Thresholds
                .Where(t => value > old ? old < t.From && t.From <= value : value < t.From && t.From <= old)
                .OrderBy(t => value > old ? t.From : -t.From)
                .Select(t => new MeterThresholdEventArgs(t.From, t.Tone, old, value)).ToArray();
            this.value = value;
            AnimateValue(old);
            OnValueChanged(EventArgs.Empty);
            foreach (var crossing in crossed)
                OnThresholdCrossed(crossing);
        }
    }

    /// <summary>
    /// Gets or sets the positive capacity used to scale the bar. The default is 100.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite or is not positive.</exception>
    [Category("Behavior")]
    [Description("Positive capacity used to scale the fill. Does not change absolute threshold boundaries.")]
    [DefaultValue(100d)]
    [RefreshProperties(RefreshProperties.Repaint)]
    [Design.DesignerActionList]
    public double Maximum
    {
        get => maximum;
        set
        {
            ValidateAmount(value, nameof(Maximum));
            if (value == 0) throw new ArgumentOutOfRangeException(nameof(value), "Maximum must be positive.");
            if (maximum == value) return;
            maximum = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the label above the bar. The default is an empty string.
    /// </summary>
    [Category("Appearance")]
    [Description("Plain-text label identifying the capacity being measured.")]
    [DefaultValue("")]
    [Localizable(true)]
    [Bindable(true)]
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
    /// Gets the displayed value text, or sets an explicit override.
    /// </summary>
    /// <remarks>
    /// Assign null or an empty string, or call ResetValueText, to generate text using Format.
    /// </remarks>
    [Category("Appearance")]
    [Description("Value text override. Leave empty to generate text from Format, Value, and Maximum.")]
    [Localizable(true)]
    [Bindable(true)]
    public string ValueText
    {
        get => valueText.Length == 0 ? string.Format(CultureInfo.CurrentCulture, Format, Value, Maximum) : valueText;
        set
        {
            value ??= "";
            if (valueText == value) return;
            valueText = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Restores automatic value text generated from Format.
    /// </summary>
    public void ResetValueText() => ValueText = "";

    /// <summary>
    /// Gets or sets the composite format for automatic value text. The default is "{0:N0} / {1:N0}".
    /// </summary>
    /// <remarks>
    /// Argument 0 is Value and argument 1 is Maximum; formatting uses the current culture.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The format is null.</exception>
    /// <exception cref="FormatException">The format is invalid or references an argument other than 0 or 1.</exception>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// meter.Format = "{0:N1} / {1:N0} GB";
    /// meter.ResetValueText(); // Re-enables formatted text after an explicit ValueText override.
    /// ]]>
    /// </code>
    /// </example>
    [Category("Appearance")]
    [Description("Composite format for automatic value text: {0} = Value, {1} = Maximum.")]
    [DefaultValue("{0:N0} / {1:N0}")]
    [Localizable(true)]
    [RefreshProperties(RefreshProperties.Repaint)]
    public string Format
    {
        get => format;
        set
        {
            ArgumentNullException.ThrowIfNull(value, nameof(value));
            _ = string.Format(CultureInfo.CurrentCulture, value, Value, Maximum);
            if (format == value) return;
            format = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets absolute tone boundaries. The highest matching From wins; equal boundaries use the last item.
    /// </summary>
    /// <remarks>
    /// Editing thresholds refreshes the appearance without raising ThresholdCrossed.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// meter.Maximum = 200;
    /// meter.Thresholds.Add(new MeterThreshold(150, MeterTone.Warning));
    /// meter.Thresholds.Add(new MeterThreshold(180, MeterTone.Danger));
    /// meter.Value = 190; // Crosses 150, then 180; CurrentTone becomes Danger.
    /// ]]>
    /// </code>
    /// </example>
    [Category("Behavior")]
    [Description("Absolute tone boundaries, in the same units as Value. Highest matching From wins.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [MergableProperty(false)]
    public MeterThresholdCollection Thresholds { get; } = new MeterThresholdCollection();

    /// <summary>
    /// Gets the named, colored portions stacked within Value, in collection order.
    /// </summary>
    /// <remarks>
    /// Excess amounts are clipped; unallocated usage uses CurrentTone. Editing segments does not change Value.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// meter.Value = 80;
    /// meter.Segments.Add(new MeterSegment("Applications", 50, MeterTone.Primary));
    /// meter.Segments.Add(new MeterSegment("Cache", 20, MeterTone.Success));
    /// // The remaining 10 units use CurrentTone; adding segments does not change Value.
    /// ]]>
    /// </code>
    /// </example>
    [Category("Appearance")]
    [Description("Named portions of Value, stacked in collection order and clipped to the visible total.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [MergableProperty(false)]
    public MeterSegmentCollection Segments { get; } = new MeterSegmentCollection();

    /// <summary>
    /// Gets or sets the bar thickness in pixels. The default is 6.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The height is less than one.</exception>
    [Category("Appearance")]
    [Description("Thickness of the capacity bar in pixels.")]
    [DefaultValue(6)]
    public int BarHeight
    {
        get => barHeight;
        set
        {
            if (value < 1) throw new ArgumentOutOfRangeException(nameof(value));
            if (barHeight == value) return;
            barHeight = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets whether fill changes animate. The default is false.
    /// </summary>
    /// <remarks>
    /// Animation is disabled in the designer and when the browser requests reduced motion.
    /// </remarks>
    [Category("Behavior")]
    [Description("Animates fill changes, respecting the browser's reduced-motion preference.")]
    [DefaultValue(false)]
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
    /// Gets the active threshold tone, or Primary when no threshold matches.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MeterTone CurrentTone => Thresholds.Where(t => t.From <= Value)
        .OrderBy(t => t.From).LastOrDefault()?.Tone ?? MeterTone.Primary;

    /// <summary>
    /// Gets the default meter size of 300 by 42 pixels.
    /// </summary>
    protected override Size DefaultSize => new Size(300, 42);

    /// <summary>
    /// Gets or sets whether the meter participates in tab navigation. The default is false.
    /// </summary>
    [DefaultValue(false)]
    public new bool TabStop { get => base.TabStop; set => base.TabStop = value; }

    #endregion

    #region Methods

    /// <summary>
    /// Detaches collection notifications before releasing the control.
    /// </summary>
    /// <param name="disposing">Whether managed resources should be released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Thresholds.Changed -= SettingsChanged;
            Segments.Changed -= SettingsChanged;
            _animation.Dispose();
        }
        base.Dispose(disposing);
    }
    #endregion

    #region Implementation

    private double value;

    private double maximum = 100;

    private string label = "";

    private string valueText = "";

    private string format = "{0:N0} / {1:N0}";

    private int barHeight = 6;

    private bool animated;

    private bool ShouldSerializeValueText() => valueText.Length != 0;

    private void SettingsChanged(object sender, EventArgs e) => Invalidate();

    private static void ValidateAmount(double amount, string name)
    {
        if (!double.IsFinite(amount) || amount < 0)
            throw new ArgumentOutOfRangeException(name, "The amount must be finite and nonnegative.");
    }
    #endregion

}
