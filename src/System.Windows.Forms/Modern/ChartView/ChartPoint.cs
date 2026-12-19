// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Stores one unbound sample, including optional range, OHLC, and size values.
/// </summary>
/// <example>
/// <code>
/// <![CDATA[
/// var point = new ChartPoint { Category = "Q1", Value = 120, Size = 8 };
/// ]]>
/// </code>
/// </example>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <term><see cref="Category" /></term><description>
/// Gets or sets the category label.
/// </description>
/// </item>
/// <item>
/// <term><see cref="Value" /></term><description>
/// Gets or sets the finite sample value.
/// </description>
/// </item>
/// <item>
/// <term><see cref="X" /></term><description>
/// Gets or sets the numeric X coordinate, or null to use the category position.
/// </description>
/// </item>
/// </list>
/// </remarks>
[TypeConverter(typeof(ExpandableObjectConverter))]
[Description("Stores one unbound sample, including optional range, OHLC, and size values.")]
public class ChartPoint
{

    #region Properties

    /// <summary>
    /// Gets or sets the category label.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the category label.")]
    public string Category
    {
        get => category;
        set { value ??= ""; Set(ref category, value); }
    }

    /// <summary>
    /// Gets or sets the finite sample value.
    /// </summary>
    [DefaultValue(0d), Category("Data"), Description("Gets or sets the finite sample value.")]
    public double Value
    {
        get => value;
        set { if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref this.value, value); }
    }

    /// <summary>
    /// Gets or sets the numeric X coordinate, or null to use the category position.
    /// </summary>
    [Category("Data"), Description("Gets or sets the numeric X coordinate, or null to use the category position.")]
    public double? X
    {
        get => x;
        set { if (value.HasValue && !double.IsFinite(value.Value)) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref x, value); }
    }

    /// <summary>
    /// Gets or sets the numeric Y coordinate, or null to use Value.
    /// </summary>
    [Category("Data"), Description("Gets or sets the numeric Y coordinate, or null to use Value.")]
    public double? Y
    {
        get => y;
        set { if (value.HasValue && !double.IsFinite(value.Value)) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref y, value); }
    }

    /// <summary>
    /// Gets or sets the nonnegative bubble or treemap weight.
    /// </summary>
    [DefaultValue(1d), Category("Data"), Description("Gets or sets the nonnegative bubble or treemap weight.")]
    public double Size
    {
        get => size;
        set { if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value)); if (value < 0) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref size, value); }
    }

    /// <summary>
    /// Gets or sets the range or candle low.
    /// </summary>
    [Category("Data"), Description("Gets or sets the range or candle low.")]
    public double? Low
    {
        get => low;
        set { if (value.HasValue && !double.IsFinite(value.Value)) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref low, value); }
    }

    /// <summary>
    /// Gets or sets the range or candle high.
    /// </summary>
    [Category("Data"), Description("Gets or sets the range or candle high.")]
    public double? High
    {
        get => high;
        set { if (value.HasValue && !double.IsFinite(value.Value)) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref high, value); }
    }

    /// <summary>
    /// Gets or sets the candle opening value.
    /// </summary>
    [Category("Data"), Description("Gets or sets the candle opening value.")]
    public double? Open
    {
        get => open;
        set { if (value.HasValue && !double.IsFinite(value.Value)) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref open, value); }
    }

    /// <summary>
    /// Gets or sets the candle closing value.
    /// </summary>
    [Category("Data"), Description("Gets or sets the candle closing value.")]
    public double? Close
    {
        get => close;
        set { if (value.HasValue && !double.IsFinite(value.Value)) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref close, value); }
    }

    /// <summary>
    /// Gets or sets the signed numeric value used to color a treemap tile.
    /// </summary>
    [Category("Data"), Description("Gets or sets the signed numeric value used to color a treemap tile.")]
    public double? ColorValue
    {
        get => colorValue;
        set { if (value.HasValue && !double.IsFinite(value.Value)) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref colorValue, value); }
    }

    /// <summary>
    /// Gets or sets whether a waterfall point represents an absolute total.
    /// </summary>
    [DefaultValue(false), Category("Data"), Description("Gets or sets whether a waterfall point represents an absolute total.")]
    public bool IsTotal
    {
        get => isTotal;
        set { Set(ref isTotal, value); }
    }

    /// <summary>
    /// Gets or sets application data retained only on the server.
    /// </summary>
    [Category("Data"), Description("Gets or sets application data retained only on the server.")]
    public object Tag
    {
        get => tag;
        set { Set(ref tag, value); }
    }

    #endregion

    #region Implementation

    private string category = "";
    private double value = 0d;
    private double? x = null;
    private double? y = null;
    private double size = 1d;
    private double? low = null;
    private double? high = null;
    private double? open = null;
    private double? close = null;
    private double? colorValue = null;
    private bool isTotal = false;
    private object tag = null;

    internal event EventHandler Changed;

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    #endregion

}
