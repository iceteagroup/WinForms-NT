// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays themed charts with mixed series, data binding, interactive legends, and zoom.
/// </summary>
/// <example>
/// <code>
/// <![CDATA[
/// var chart = new ChartView { DataSource = sales };
/// chart.Series.Add(new ChartSeries { Name = "Revenue", ChartType = ChartType.Column, ValueMember = "Revenue", CategoryMember = "Quarter" });
/// this.Controls.Add(chart);
/// ]]>
/// </code>
/// </example>
/// <remarks>
/// <para>
/// Derives from or implements <see cref="Control" />, <see cref="Control" />.
/// </para>
/// <list type="bullet">
/// <item>
/// <term><see cref="DataSource" /></term><description>
/// Gets or sets the shared enumerable or list source used by series without a source.
/// </description>
/// </item>
/// <item>
/// <term><see cref="Legend" /></term><description>
/// Gets or sets the position of the interactive legend.
/// </description>
/// </item>
/// <item>
/// <term><see cref="Tooltip" /></term><description>
/// Gets or sets single, shared, or disabled point tooltips.
/// </description>
/// </item>
/// </list>
/// </remarks>
[ToolboxItem(true)]
[DefaultProperty(nameof(Series)), DefaultEvent(nameof(PointClick)), DefaultBindingProperty(nameof(DataSource))]
[Description("Displays themed charts with mixed series, data binding, interactive legends, and zoom.")]
[Category("Modern")]
public partial class ChartView : Control
{
    #region Constructors

    /// <summary>
    /// Creates a chart and observes changes to its series, axes, and annotations.
    /// </summary>
    public ChartView()
    {
        Series.Changed += ModelChanged;
        Annotations.Changed += ModelChanged;
        XAxis.Changed += ModelChanged; YAxis.Changed += ModelChanged; Y2Axis.Changed += ModelChanged;
        InitializeNT();
    }
    #endregion

    #region Events

    private static readonly object s_pointClickEvent = new();
    private static readonly object s_sliceClickEvent = new();
    private static readonly object s_stageClickEvent = new();
    private static readonly object s_legendItemClickEvent = new();
    private static readonly object s_tooltipShowingEvent = new();
    private static readonly object s_zoomChangedEvent = new();

    /// <summary>
    /// Occurs when a cartesian point or tile is activated.
    /// </summary>
    [Category("Action"), Description("Occurs when a cartesian point or tile is activated.")]
    public event EventHandler<SeriesPointEventArgs> PointClick
    {
        add => Events.AddHandler(s_pointClickEvent, value);
        remove => Events.RemoveHandler(s_pointClickEvent, value);
    }

    /// <summary>
    /// Raises PointClick.
    /// </summary>
    /// <param name="e">Event details.</param>
    protected virtual void OnPointClick(SeriesPointEventArgs e) => ((EventHandler<SeriesPointEventArgs>)Events[s_pointClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs when a pie, donut, or polar slice is activated.
    /// </summary>
    [Category("Action"), Description("Occurs when a pie, donut, or polar slice is activated.")]
    public event EventHandler<SeriesPointEventArgs> SliceClick
    {
        add => Events.AddHandler(s_sliceClickEvent, value);
        remove => Events.RemoveHandler(s_sliceClickEvent, value);
    }

    /// <summary>
    /// Raises SliceClick.
    /// </summary>
    /// <param name="e">Event details.</param>
    protected virtual void OnSliceClick(SeriesPointEventArgs e) => ((EventHandler<SeriesPointEventArgs>)Events[s_sliceClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs when a funnel stage is activated.
    /// </summary>
    [Category("Action"), Description("Occurs when a funnel stage is activated.")]
    public event EventHandler<SeriesPointEventArgs> StageClick
    {
        add => Events.AddHandler(s_stageClickEvent, value);
        remove => Events.RemoveHandler(s_stageClickEvent, value);
    }

    /// <summary>
    /// Raises StageClick.
    /// </summary>
    /// <param name="e">Event details.</param>
    protected virtual void OnStageClick(SeriesPointEventArgs e) => ((EventHandler<SeriesPointEventArgs>)Events[s_stageClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs after a legend item toggles its series or categorical slice visibility.
    /// </summary>
    [Category("Action"), Description("Occurs after a legend item toggles its series visibility.")]
    public event EventHandler<SeriesPointEventArgs> LegendItemClick
    {
        add => Events.AddHandler(s_legendItemClickEvent, value);
        remove => Events.RemoveHandler(s_legendItemClickEvent, value);
    }

    /// <summary>
    /// Raises LegendItemClick.
    /// </summary>
    /// <param name="e">Event details.</param>
    protected virtual void OnLegendItemClick(SeriesPointEventArgs e) => ((EventHandler<SeriesPointEventArgs>)Events[s_legendItemClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs when a new point tooltip is shown. Set Text or Cancel to replace or hide it.
    /// </summary>
    [Category("Action"), Description("Occurs when a new point tooltip is shown. Set Text or Cancel to replace or hide it.")]
    public event EventHandler<ChartTooltipEventArgs> TooltipShowing
    {
        add => Events.AddHandler(s_tooltipShowingEvent, value);
        remove => Events.RemoveHandler(s_tooltipShowingEvent, value);
    }

    /// <summary>
    /// Raises TooltipShowing.
    /// </summary>
    /// <param name="e">Event details.</param>
    protected virtual void OnTooltipShowing(ChartTooltipEventArgs e) => ((EventHandler<ChartTooltipEventArgs>)Events[s_tooltipShowingEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs after a user completes drag zoom or resets the viewport.
    /// </summary>
    [Category("Action"), Description("Occurs after a user completes drag zoom or resets the viewport.")]
    public event EventHandler<ChartZoomEventArgs> ZoomChanged
    {
        add => Events.AddHandler(s_zoomChangedEvent, value);
        remove => Events.RemoveHandler(s_zoomChangedEvent, value);
    }

    /// <summary>
    /// Raises ZoomChanged.
    /// </summary>
    /// <param name="e">Event details.</param>
    protected virtual void OnZoomChanged(ChartZoomEventArgs e) => ((EventHandler<ChartZoomEventArgs>)Events[s_zoomChangedEvent])?.Invoke(this, e);
    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets the shared enumerable or list source used by series without a source.
    /// </summary>
    [DefaultValue(null), Category("Data"), Description("Gets or sets the shared enumerable or list source used by series without a source.")]
    public object DataSource
    {
        get => dataSource;
        set { Set(ref dataSource, value); }
    }

    /// <summary>
    /// Gets or sets the position of the interactive legend.
    /// </summary>
    [DefaultValue(ChartLegend.Top), Category("Data"), Description("Gets or sets the position of the interactive legend.")]
    public ChartLegend Legend
    {
        get => legend;
        set { ChartData.ValidateEnum(value); Set(ref legend, value); }
    }

    /// <summary>
    /// Gets or sets single, shared, or disabled point tooltips.
    /// </summary>
    [DefaultValue(ChartTooltip.Shared), Category("Data"), Description("Gets or sets single, shared, or disabled point tooltips.")]
    public ChartTooltip Tooltip
    {
        get => tooltip;
        set { ChartData.ValidateEnum(value); Set(ref tooltip, value); }
    }

    /// <summary>
    /// Gets or sets whether the hovered coordinate is marked by a guide line.
    /// </summary>
    [DefaultValue(true), Category("Data"), Description("Gets or sets whether the hovered coordinate is marked by a guide line.")]
    public bool Crosshair
    {
        get => crosshair;
        set { Set(ref crosshair, value); }
    }

    /// <summary>
    /// Gets or sets whether chart updates fade into view.
    /// </summary>
    [DefaultValue(true), Category("Data"), Description("Gets or sets whether chart updates fade into view.")]
    public bool Animated
    {
        get => animated;
        set { Set(ref animated, value); }
    }

    /// <summary>
    /// Gets or sets the axes affected by drag zoom. Double-click resets zoom.
    /// </summary>
    [DefaultValue(ChartZoomMode.Off), Category("Data"), Description("Gets or sets the axes affected by drag zoom. Double-click resets zoom.")]
    public ChartZoomMode ZoomMode
    {
        get => zoomMode;
        set { ChartData.ValidateEnum(value); Set(ref zoomMode, value); }
    }

    /// <summary>
    /// Gets or sets the message displayed when no series has samples.
    /// </summary>
    /// <remarks>
    /// Null uses the built-in text for the current UI culture. An empty string suppresses the text.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Data"), Description("Overrides EmptyState. Null uses the built-in localized text; an empty string suppresses the text.")]
    public string EmptyState
    {
        get => emptyState;
        set { Set(ref emptyState, value); }
    }

    /// <summary>
    /// Gets or sets the chart title.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Gets or sets the chart title.")]
    public string Title
    {
        get => title;
        set { value ??= ""; Set(ref title, value); }
    }

    /// <summary>
    /// Gets the observable Series configuration.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content), Category("Data"), Description("Gets the observable Series configuration.")]
    [Design.DesignerActionList]
    public SeriesCollection Series { get; } = new SeriesCollection();

    /// <summary>
    /// Gets the observable Annotations configuration.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content), Category("Data"), Description("Gets the observable Annotations configuration.")]
    public ChartAnnotationCollection Annotations { get; } = new ChartAnnotationCollection();

    /// <summary>
    /// Gets the observable XAxis configuration.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content), Category("Data"), Description("Gets the observable XAxis configuration.")]
    public ChartAxis XAxis { get; } = new ChartAxis();

    /// <summary>
    /// Gets the observable YAxis configuration.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content), Category("Data"), Description("Gets the observable YAxis configuration.")]
    public ChartAxis YAxis { get; } = new ChartAxis();

    /// <summary>
    /// Gets the observable Y2Axis configuration.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content), Category("Data"), Description("Gets the observable Y2Axis configuration.")]
    public ChartAxis Y2Axis { get; } = new ChartAxis();

    /// <summary>
    /// Gets or sets a copied array of series colors. An empty array uses theme defaults.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden), Category("Appearance"), Description("Gets or sets a copied array of series colors. An empty array uses theme defaults.")]
    public Color[] Palette
    {
        get => (Color[])palette.Clone();
        set { palette = value == null ? Array.Empty<Color>() : (Color[])value.Clone(); Invalidate(); }
    }

    /// <summary>
    /// Gets or sets a copied array of series colors. An empty array uses theme defaults.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden), Category("Appearance"), Description("Gets or sets a copied array of series colors. An empty array uses theme defaults.")]
    public ChartTone[] TonePalette
    {
        get => (ChartTone[])tonePalette.Clone();
        set { if (value != null) foreach (var tone in value) ChartData.ValidateEnum(tone); tonePalette = value == null ? Array.Empty<ChartTone>() : (ChartTone[])value.Clone(); Invalidate(); }
    }

    /// <summary>
    /// Gets the default chart size.
    /// </summary>
    protected override Size DefaultSize => new Size(520, 300);

    /// <summary>
    /// Gets or sets the localized override for the "Series {0}" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// {0} is the one-based series number. Literal braces can be written as <c>{{</c> and <c>}}</c>.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Series {0}”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string SeriesText
    {
        get => seriesText;
        set
        {
            if (seriesText == value) return;
            seriesText = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "Use arrow keys to inspect points, Enter to activate, Escape to reset zoom." text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Use arrow keys to inspect points, Enter to activate, Escape to reset zoom.”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string KeyboardHelpText
    {
        get => keyboardHelpText;
        set
        {
            if (keyboardHelpText == value) return;
            keyboardHelpText = value;
            Invalidate();
        }
    }
    #endregion

    #region Methods

    /// <summary>
    /// Saves the currently rendered chart, including zoom, legend, and theme colors.
    /// </summary>
    /// <param name="format">SVG or PNG.</param>
    /// <param name="fileName">File name without an extension (relative to the current directory); invalid file name characters are replaced.</param>
    /// <remarks>
    /// PNG saves the rendered chart at the control size. SVG saves an SVG document embedding that rendering.
    /// </remarks>
    public void ExportImage(ChartImageFormat format = ChartImageFormat.Svg, string fileName = "chart")
    {
        ChartData.ValidateEnum(format);
        ExportImageCore(format, fileName ?? "chart");
    }

    /// <summary>
    /// Resets the viewport to the configured axis bounds, raising ZoomChanged when the chart was zoomed.
    /// </summary>
    public void ResetZoom() => ResetZoomCore();
    #endregion

    #region Implementation

    private string seriesText;
    private string keyboardHelpText;

    private object dataSource = null;
    private ChartLegend legend = ChartLegend.Top;
    private ChartTooltip tooltip = ChartTooltip.Shared;
    private bool crosshair = true;
    private bool animated = true;
    private ChartZoomMode zoomMode = ChartZoomMode.Off;
    private string emptyState = null;
    private string title = "";

    private Color[] palette = Array.Empty<Color>();
    private ChartTone[] tonePalette = Array.Empty<ChartTone>();
    private ChartPoint[][] renderedPoints = Array.Empty<ChartPoint[]>();

    /// <summary>
    /// Releases notifications from shared series and axis models.
    /// </summary>
    /// <param name="disposing">Whether managed resources are being released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Series.Changed -= ModelChanged; Annotations.Changed -= ModelChanged;
            XAxis.Changed -= ModelChanged; YAxis.Changed -= ModelChanged; Y2Axis.Changed -= ModelChanged;
            DisposeNT();
        }
        base.Dispose(disposing);
    }

    private void ModelChanged(object sender, EventArgs e) => DataChanged();

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value; DataChanged();
    }
    #endregion

}
