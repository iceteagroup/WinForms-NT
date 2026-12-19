// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Defines presentation and binding for one chart series.
/// </summary>
/// <example>
/// <code>
/// <![CDATA[
/// var series = new ChartSeries { Name = "Revenue", ChartType = ChartType.Column, ValueMember = "Revenue" };
/// ]]>
/// </code>
/// </example>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <term><see cref="Name" /></term><description>
/// Gets or sets the series legend and tooltip title.
/// </description>
/// </item>
/// <item>
/// <term><see cref="ChartType" /></term><description>
/// Gets or sets the geometry of this series. Cartesian series can share axes.
/// </description>
/// </item>
/// <item>
/// <term><see cref="DataSource" /></term><description>
/// Gets or sets an enumerable source, overriding ChartView.DataSource. Null uses shared data or Points.
/// </description>
/// </item>
/// </list>
/// </remarks>
[TypeConverter(typeof(ExpandableObjectConverter))]
[Description("Defines presentation and binding for one chart series.")]
public class ChartSeries
{

    #region Constructors

    /// <summary>
    /// Creates an observable series with empty samples.
    /// </summary>
    public ChartSeries() { Points.Changed += (s, e) => Changed?.Invoke(this, EventArgs.Empty); }

    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets the series legend and tooltip title.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the series legend and tooltip title.")]
    public string Name
    {
        get => name;
        set { value ??= ""; Set(ref name, value); }
    }

    /// <summary>
    /// Gets or sets the geometry of this series. Cartesian series can share axes.
    /// </summary>
    [DefaultValue(ChartType.Line), Category("Data"), Description("Gets or sets the geometry of this series. Cartesian series can share axes.")]
    public ChartType ChartType
    {
        get => chartType;
        set { ChartData.ValidateEnum(value); Set(ref chartType, value); }
    }

    /// <summary>
    /// Gets or sets an enumerable source, overriding ChartView.DataSource. Null uses shared data or Points.
    /// </summary>
    [Category("Data"), Description("Gets or sets an enumerable source, overriding ChartView.DataSource. Null uses shared data or Points.")]
    public object DataSource
    {
        get => dataSource;
        set { Set(ref dataSource, value); }
    }

    /// <summary>
    /// Gets or sets the semantic color used when Color and palette are not specified.
    /// </summary>
    [DefaultValue(ChartTone.Primary), Category("Data"), Description("Gets or sets the semantic color used when Color and palette are not specified.")]
    public ChartTone Tone
    {
        get => tone;
        set { ChartData.ValidateEnum(value); Set(ref tone, value); }
    }

    /// <summary>
    /// Gets or sets an explicit color; Color.Empty uses the chart palette.
    /// </summary>
    [DefaultValue(typeof(Color), ""), Category("Data"), Description("Gets or sets an explicit color; Color.Empty uses the chart palette.")]
    public Color Color
    {
        get => color;
        set { Set(ref color, value); }
    }

    /// <summary>
    /// Gets or sets whether line and area paths use bounded smooth curves.
    /// </summary>
    [DefaultValue(false), Category("Data"), Description("Gets or sets whether line and area paths use bounded smooth curves.")]
    public bool Smooth
    {
        get => smooth;
        set { Set(ref smooth, value); }
    }

    /// <summary>
    /// Gets or sets whether area and radar shapes are filled.
    /// </summary>
    [DefaultValue(true), Category("Data"), Description("Gets or sets whether area and radar shapes are filled.")]
    public bool Fill
    {
        get => fill;
        set { Set(ref fill, value); }
    }

    /// <summary>
    /// Gets or sets whether this series uses Y2Axis.
    /// </summary>
    [DefaultValue(false), Category("Data"), Description("Gets or sets whether this series uses Y2Axis.")]
    public bool SecondaryAxis
    {
        get => secondaryAxis;
        set { Set(ref secondaryAxis, value); }
    }

    /// <summary>
    /// Gets or sets whether the series is drawn; legend toggling updates this property.
    /// </summary>
    [DefaultValue(true), Category("Data"), Description("Gets or sets whether the series is drawn; legend toggling updates this property.")]
    public bool Visible
    {
        get => visible;
        set { Set(ref visible, value); }
    }

    /// <summary>
    /// Gets or sets a .NET composite format: {0} is the value and {1} is the category.
    /// </summary>
    [DefaultValue("{0:N0}"), Category("Data"), Description("Gets or sets a .NET composite format: {0} is the value and {1} is the category.")]
    public string LabelFormat
    {
        get => labelFormat;
        set { value ??= ""; _ = string.Format(value, 0d, ""); Set(ref labelFormat, value); }
    }

    /// <summary>
    /// Gets or sets whether point values are printed on the plot.
    /// </summary>
    [DefaultValue(false), Category("Data"), Description("Gets or sets whether point values are printed on the plot.")]
    public bool ShowLabels
    {
        get => showLabels;
        set { Set(ref showLabels, value); }
    }

    /// <summary>
    /// Gets or sets the visibility of point markers.
    /// </summary>
    [DefaultValue(ChartMarkers.Auto), Category("Data"), Description("Gets or sets the visibility of point markers.")]
    public ChartMarkers Markers
    {
        get => markers;
        set { ChartData.ValidateEnum(value); Set(ref markers, value); }
    }

    /// <summary>
    /// Gets or sets the donut hole radius as a fraction between zero and 0.9.
    /// </summary>
    [DefaultValue(0.62d), Category("Data"), Description("Gets or sets the donut hole radius as a fraction between zero and 0.9.")]
    public double InnerRadius
    {
        get => innerRadius;
        set { if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value)); if (value < 0 || value > .9) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref innerRadius, value); }
    }

    /// <summary>
    /// Gets or sets the label inside a donut.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the label inside a donut.")]
    public string CenterText
    {
        get => centerText;
        set { value ??= ""; Set(ref centerText, value); }
    }

    /// <summary>
    /// Gets or sets whether selecting a pie or donut slice offsets it from the center.
    /// </summary>
    [DefaultValue(true), Category("Data"), Description("Gets or sets whether selecting a pie or donut slice offsets it from the center.")]
    public bool ExplodeOnClick
    {
        get => explodeOnClick;
        set { Set(ref explodeOnClick, value); }
    }

    /// <summary>
    /// Gets or sets the radar grid shape.
    /// </summary>
    [DefaultValue(ChartGridShape.Polygon), Category("Data"), Description("Gets or sets the radar grid shape.")]
    public ChartGridShape GridShape
    {
        get => gridShape;
        set { ChartData.ValidateEnum(value); Set(ref gridShape, value); }
    }

    /// <summary>
    /// Gets or sets whether waterfall values accumulate; IsTotal points always use absolute values.
    /// </summary>
    [DefaultValue(true), Category("Data"), Description("Gets or sets whether waterfall values accumulate; IsTotal points always use absolute values.")]
    public bool RunningTotal
    {
        get => runningTotal;
        set { Set(ref runningTotal, value); }
    }

    /// <summary>
    /// Gets or sets whether waterfall segments are joined by reference lines.
    /// </summary>
    [DefaultValue(true), Category("Data"), Description("Gets or sets whether waterfall segments are joined by reference lines.")]
    public bool Connectors
    {
        get => connectors;
        set { Set(ref connectors, value); }
    }

    /// <summary>
    /// Gets or sets the color for gains or rising candles.
    /// </summary>
    [DefaultValue(ChartTone.Success), Category("Data"), Description("Gets or sets the color for gains or rising candles.")]
    public ChartTone UpTone
    {
        get => upTone;
        set { ChartData.ValidateEnum(value); Set(ref upTone, value); }
    }

    /// <summary>
    /// Gets or sets the color for losses or falling candles.
    /// </summary>
    [DefaultValue(ChartTone.Danger), Category("Data"), Description("Gets or sets the color for losses or falling candles.")]
    public ChartTone DownTone
    {
        get => downTone;
        set { ChartData.ValidateEnum(value); Set(ref downTone, value); }
    }

    /// <summary>
    /// Gets or sets the funnel minimum width ratio between zero and one.
    /// </summary>
    [DefaultValue(0.2d), Category("Data"), Description("Gets or sets the funnel minimum width ratio between zero and one.")]
    public double Neck
    {
        get => neck;
        set { if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value)); if (value < 0 || value > 1) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref neck, value); }
    }

    /// <summary>
    /// Gets or sets whether funnel stages display conversion percentages.
    /// </summary>
    [DefaultValue(true), Category("Data"), Description("Gets or sets whether funnel stages display conversion percentages.")]
    public bool ShowConversion
    {
        get => showConversion;
        set { Set(ref showConversion, value); }
    }

    /// <summary>
    /// Gets or sets the heatmap intensity level count from two to twenty.
    /// </summary>
    [DefaultValue(5), Category("Data"), Description("Gets or sets the heatmap intensity level count from two to twenty.")]
    public int Levels
    {
        get => levels;
        set { if (value < 2 || value > 20) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref levels, value); }
    }

    /// <summary>
    /// Gets or sets a treemap composite label template: {0} value, {1} category, {2} color value.
    /// </summary>
    [DefaultValue("{1}"), Category("Data"), Description("Gets or sets a treemap composite label template: {0} value, {1} category, {2} color value.")]
    public string LabelTemplate
    {
        get => labelTemplate;
        set { value ??= ""; _ = string.Format(value, 0d, "", 0d); Set(ref labelTemplate, value); }
    }

    /// <summary>
    /// Gets or sets the bound member path for Value. Empty uses the unbound point value.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the bound member path for Value. Empty uses the unbound point value.")]
    public string ValueMember
    {
        get => valueMember;
        set { value ??= ""; Set(ref valueMember, value); }
    }

    /// <summary>
    /// Gets or sets the bound member path for Category. Empty uses the unbound point value.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the bound member path for Category. Empty uses the unbound point value.")]
    public string CategoryMember
    {
        get => categoryMember;
        set { value ??= ""; Set(ref categoryMember, value); }
    }

    /// <summary>
    /// Gets or sets the bound member path for X. Empty uses the unbound point value.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the bound member path for X. Empty uses the unbound point value.")]
    public string XMember
    {
        get => xMember;
        set { value ??= ""; Set(ref xMember, value); }
    }

    /// <summary>
    /// Gets or sets the bound member path for Y. Empty uses the unbound point value.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the bound member path for Y. Empty uses the unbound point value.")]
    public string YMember
    {
        get => yMember;
        set { value ??= ""; Set(ref yMember, value); }
    }

    /// <summary>
    /// Gets or sets the bound member path for Size. Empty uses the unbound point value.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the bound member path for Size. Empty uses the unbound point value.")]
    public string SizeMember
    {
        get => sizeMember;
        set { value ??= ""; Set(ref sizeMember, value); }
    }

    /// <summary>
    /// Gets or sets the bound member path for Low. Empty uses the unbound point value.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the bound member path for Low. Empty uses the unbound point value.")]
    public string LowMember
    {
        get => lowMember;
        set { value ??= ""; Set(ref lowMember, value); }
    }

    /// <summary>
    /// Gets or sets the bound member path for High. Empty uses the unbound point value.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the bound member path for High. Empty uses the unbound point value.")]
    public string HighMember
    {
        get => highMember;
        set { value ??= ""; Set(ref highMember, value); }
    }

    /// <summary>
    /// Gets or sets the bound member path for Open. Empty uses the unbound point value.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the bound member path for Open. Empty uses the unbound point value.")]
    public string OpenMember
    {
        get => openMember;
        set { value ??= ""; Set(ref openMember, value); }
    }

    /// <summary>
    /// Gets or sets the bound member path for Close. Empty uses the unbound point value.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the bound member path for Close. Empty uses the unbound point value.")]
    public string CloseMember
    {
        get => closeMember;
        set { value ??= ""; Set(ref closeMember, value); }
    }

    /// <summary>
    /// Gets or sets the bound member path for Color. Empty uses the unbound point value.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the bound member path for Color. Empty uses the unbound point value.")]
    public string ColorMember
    {
        get => colorMember;
        set { value ??= ""; Set(ref colorMember, value); }
    }

    /// <summary>
    /// Gets or sets the bound member path for Total. Empty uses the unbound point value.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the bound member path for Total. Empty uses the unbound point value.")]
    public string TotalMember
    {
        get => totalMember;
        set { value ??= ""; Set(ref totalMember, value); }
    }

    /// <summary>
    /// Gets or sets radar spoke member paths. When set, the first bound record supplies one value per spoke.
    /// </summary>
    [Category("Data"), Description("Gets or sets radar spoke member paths. When set, the first bound record supplies one value per spoke.")]
    public string[] AxisMembers
    {
        get => (string[])axisMembers.Clone();
        set { value ??= Array.Empty<string>(); Set(ref axisMembers, (string[])value.Clone()); }
    }

    /// <summary>
    /// Gets the mutable unbound sample collection. Used when no data source is supplied.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content), Category("Data"), Description("Gets the observable unbound samples used when no data source is supplied.")]
    public ChartPointCollection Points { get; } = new ChartPointCollection();

    /// <summary>
    /// Gets or sets the stroke pattern for line, area and radar outlines.
    /// </summary>
    [DefaultValue(ChartLineStyle.Solid), Category("Appearance"), Description("Gets or sets the stroke pattern for line, area and radar outlines.")]
    public ChartLineStyle LineStyle
    {
        get => lineStyle;
        set { ChartData.ValidateEnum(value); Set(ref lineStyle, value); }
    }

    /// <summary>
    /// Gets or sets the area and radar fill opacity from zero to one.
    /// </summary>
    [DefaultValue(0.16d), Category("Appearance"), Description("Gets or sets area and radar fill opacity from zero to one.")]
    public double FillOpacity
    {
        get => fillOpacity;
        set { if (!double.IsFinite(value) || value < 0 || value > 1) throw new ArgumentOutOfRangeException(nameof(value)); Set(ref fillOpacity, value); }
    }

    #endregion

    #region Implementation

    private ChartLineStyle lineStyle;
    private double fillOpacity = 0.16;

    private string name = "";
    private ChartType chartType = ChartType.Line;
    private object dataSource = null;
    private ChartTone tone = ChartTone.Primary;
    private Color color = Color.Empty;
    private bool smooth = false;
    private bool fill = true;
    private bool secondaryAxis = false;
    private bool visible = true;
    private string labelFormat = "{0:N0}";
    private bool showLabels = false;
    private ChartMarkers markers = ChartMarkers.Auto;
    private double innerRadius = 0.62d;
    private string centerText = "";
    private bool explodeOnClick = true;
    private ChartGridShape gridShape = ChartGridShape.Polygon;
    private bool runningTotal = true;
    private bool connectors = true;
    private ChartTone upTone = ChartTone.Success;
    private ChartTone downTone = ChartTone.Danger;
    private double neck = 0.2d;
    private bool showConversion = true;
    private int levels = 5;
    private string labelTemplate = "{1}";
    private string valueMember = "";
    private string categoryMember = "";
    private string xMember = "";
    private string yMember = "";
    private string sizeMember = "";
    private string lowMember = "";
    private string highMember = "";
    private string openMember = "";
    private string closeMember = "";
    private string colorMember = "";
    private string totalMember = "";
    private string[] axisMembers = Array.Empty<string>();

    internal event EventHandler Changed;

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    #endregion

}
