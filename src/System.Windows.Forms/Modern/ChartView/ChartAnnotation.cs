// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Adds a reference line or bounded band to a chart axis.
/// </summary>
/// <example>
/// <code>
/// <![CDATA[
/// chart.Annotations.Add(new ChartAnnotation { Value = 80, Text = "SLA", Tone = ChartTone.Danger });
/// ]]>
/// </code>
/// </example>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <term><see cref="Axis" /></term><description>
/// Gets or sets the coordinate axis.
/// </description>
/// </item>
/// <item>
/// <term><see cref="Value" /></term><description>
/// Gets or sets the line coordinate or band starting coordinate.
/// </description>
/// </item>
/// <item>
/// <term><see cref="EndValue" /></term><description>
/// Gets or sets the band ending coordinate; null draws a line.
/// </description>
/// </item>
/// </list>
/// </remarks>
[TypeConverter(typeof(ExpandableObjectConverter))]
[Description("Adds a reference line or bounded band to a chart axis.")]
public class ChartAnnotation
{

    #region Properties

    /// <summary>
    /// Gets or sets the coordinate axis.
    /// </summary>
    [DefaultValue(ChartAnnotationAxis.Y), Category("Data"), Description("Gets or sets the coordinate axis.")]
    public ChartAnnotationAxis Axis
    {
        get => axis;
        set { ChartData.ValidateEnum(value); Set(ref axis, value); }
    }

    /// <summary>
    /// Gets or sets the line coordinate or band starting coordinate.
    /// </summary>
    [DefaultValue(0d), Category("Data"), Description("Gets or sets the line coordinate or band starting coordinate.")]
    public double Value
    {
        get => value;
        set { if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref this.value, value); }
    }

    /// <summary>
    /// Gets or sets the band ending coordinate; null draws a line.
    /// </summary>
    [Category("Data"), Description("Gets or sets the band ending coordinate; null draws a line.")]
    public double? EndValue
    {
        get => endValue;
        set { if (value.HasValue && !double.IsFinite(value.Value)) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref endValue, value); }
    }

    /// <summary>
    /// Gets or sets the annotation label.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the annotation label.")]
    public string Text
    {
        get => text;
        set { value ??= ""; Set(ref text, value); }
    }

    /// <summary>
    /// Gets or sets the semantic annotation color.
    /// </summary>
    [DefaultValue(ChartTone.Warning), Category("Data"), Description("Gets or sets the semantic annotation color.")]
    public ChartTone Tone
    {
        get => tone;
        set { ChartData.ValidateEnum(value); Set(ref tone, value); }
    }

    #endregion

    #region Implementation

    private ChartAnnotationAxis axis = ChartAnnotationAxis.Y;
    private double value = 0d;
    private double? endValue = null;
    private string text = "";
    private ChartTone tone = ChartTone.Warning;

    internal event EventHandler Changed;

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    #endregion

}
