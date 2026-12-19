// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Configures a chart coordinate axis. Null bounds derive the scale from data.
/// </summary>
/// <example>
/// <code>
/// <![CDATA[
/// chart.YAxis.Min = 0; chart.YAxis.Title = "Revenue";
/// ]]>
/// </code>
/// </example>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <term><see cref="Title" /></term><description>
/// Gets or sets the axis title.
/// </description>
/// </item>
/// <item>
/// <term><see cref="Min" /></term><description>
/// Gets or sets the finite minimum, below Max when both are set.
/// </description>
/// </item>
/// <item>
/// <term><see cref="Max" /></term><description>
/// Gets or sets the finite maximum, above Min when both are set.
/// </description>
/// </item>
/// </list>
/// </remarks>
[TypeConverter(typeof(ExpandableObjectConverter))]
[Description("Configures a chart coordinate axis. Null bounds derive the scale from data.")]
public class ChartAxis
{

    #region Properties

    /// <summary>
    /// Gets or sets the axis title.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the axis title.")]
    public string Title
    {
        get => title;
        set { value ??= ""; Set(ref title, value); }
    }

    /// <summary>
    /// Gets or sets the finite minimum, below Max when both are set.
    /// </summary>
    [Category("Data"), Description("Gets or sets the finite minimum, below Max when both are set.")]
    public double? Min
    {
        get => min;
        set { if (value.HasValue && !double.IsFinite(value.Value)) throw new ArgumentOutOfRangeException(nameof(value)); if (value.HasValue && Max.HasValue && value >= Max) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref min, value); }
    }

    /// <summary>
    /// Gets or sets the finite maximum, above Min when both are set.
    /// </summary>
    [Category("Data"), Description("Gets or sets the finite maximum, above Min when both are set.")]
    public double? Max
    {
        get => max;
        set { if (value.HasValue && !double.IsFinite(value.Value)) throw new ArgumentOutOfRangeException(nameof(value)); if (value.HasValue && Min.HasValue && value <= Min) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref max, value); }
    }

    /// <summary>
    /// Gets or sets the .NET numeric format used for axis ticks.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the .NET numeric format used for axis ticks.")]
    public string Format
    {
        get => format;
        set { value ??= ""; _ = 0d.ToString(value); Set(ref format, value); }
    }

    /// <summary>
    /// Gets or sets whether reference gridlines are visible.
    /// </summary>
    [DefaultValue(true), Category("Data"), Description("Gets or sets whether reference gridlines are visible.")]
    public bool Gridlines
    {
        get => gridlines;
        set { Set(ref gridlines, value); }
    }

    /// <summary>
    /// Gets or sets the tick label angle between -90 and 90 degrees.
    /// </summary>
    [DefaultValue(0), Category("Data"), Description("Gets or sets the tick label angle between -90 and 90 degrees.")]
    public int LabelRotation
    {
        get => labelRotation;
        set { if (value < -90 || value > 90) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref labelRotation, value); }
    }

    #endregion

    #region Implementation

    private string title = "";
    private double? min = null;
    private double? max = null;
    private string format = "";
    private bool gridlines = true;
    private int labelRotation = 0;

    internal event EventHandler Changed;

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    #endregion

}
