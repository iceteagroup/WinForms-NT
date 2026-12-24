// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays raster map tiles, observable markers, clusters, and value-shaded GeoJSON regions.
/// </summary>
/// <remarks>
/// Coordinates use latitude/longitude degrees; GeoJSON uses longitude/latitude order.
/// Tile requests run in the browser. AzureMapsKey is therefore visible to the browser;
/// use an application tile proxy through CustomTiles when credentials must remain on the server.
/// Markers belong to one collection. Region properties named "name" supply literal tooltips.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
///	var map = new MapView { Dock = DockStyle.Fill, Center = new GeoPoint(51, 10), Zoom = 5 };
///	map.Markers.Add(new MapMarker { Location = new GeoPoint(53.55, 9.99), Text = "Hamburg", Badge = "12", Tone = ChipTone.Success });
///	map.MarkerClick += (s, e) => Console.WriteLine(e.Marker.Tag);
///	Controls.Add(map);
///	map.FitBounds();
/// ]]>
/// </code>
/// </example>
[DefaultProperty(nameof(Markers)), DefaultEvent(nameof(MarkerClick)), Description("Displays tiles, markers, clusters and value-shaded map regions.")]
[Category("Modern")]
[ToolboxItem(true)]
public partial class MapView : Control
{

    #region Constructors

    /// <summary>
    /// Creates a map centered at zero degrees at zoom level 3.
    /// </summary>
    public MapView()
    {
        Markers = new MapMarkerCollection();
        Markers.Changed += ModelChanged;
        InitializeNT();
    }

    #endregion

    #region Events

    private static readonly object s_centerChangedEvent = new();
    private static readonly object s_mapClickEvent = new();
    private static readonly object s_markerClickEvent = new();
    private static readonly object s_regionClickEvent = new();
    private static readonly object s_viewChangedEvent = new();
    private static readonly object s_zoomChangedEvent = new();

    /// <summary>
    /// An individual marker was activated.
    /// </summary>
    [Category("Action"), Description("Occurs when an individual marker is activated.")]
    public event EventHandler<MapMarkerEventArgs> MarkerClick
    {
        add => Events.AddHandler(s_markerClickEvent, value);
        remove => Events.RemoveHandler(s_markerClickEvent, value);
    }

    /// <summary>
    /// Raises MarkerClick independently of subscribed delegates.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnMarkerClick(MapMarkerEventArgs e) => ((EventHandler<MapMarkerEventArgs>)Events[s_markerClickEvent])?.Invoke(this, e);

    /// <summary>
    /// A polygon region was activated.
    /// </summary>
    [Category("Action"), Description("Occurs when a region is activated.")]
    public event EventHandler<MapRegionEventArgs> RegionClick
    {
        add => Events.AddHandler(s_regionClickEvent, value);
        remove => Events.RemoveHandler(s_regionClickEvent, value);
    }

    /// <summary>
    /// Raises RegionClick independently of subscribed delegates.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnRegionClick(MapRegionEventArgs e) => ((EventHandler<MapRegionEventArgs>)Events[s_regionClickEvent])?.Invoke(this, e);

    /// <summary>
    /// The map background was activated without panning.
    /// </summary>
    [Category("Action"), Description("Occurs when the map background is activated without panning.")]
    public event EventHandler<MapClickEventArgs> MapClick
    {
        add => Events.AddHandler(s_mapClickEvent, value);
        remove => Events.RemoveHandler(s_mapClickEvent, value);
    }

    /// <summary>
    /// Raises MapClick independently of subscribed delegates.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnMapClick(MapClickEventArgs e) => ((EventHandler<MapClickEventArgs>)Events[s_mapClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Center or Zoom changed through code or a completed user navigation.
    /// </summary>
    [Category("Property Changed"), Description("Occurs after Center or Zoom changes.")]
    public event EventHandler<MapViewEventArgs> ViewChanged
    {
        add => Events.AddHandler(s_viewChangedEvent, value);
        remove => Events.RemoveHandler(s_viewChangedEvent, value);
    }

    /// <summary>
    /// Raises ViewChanged independently of subscribed delegates.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnViewChanged(MapViewEventArgs e) => ((EventHandler<MapViewEventArgs>)Events[s_viewChangedEvent])?.Invoke(this, e);

    /// <summary>
    /// Center changed.
    /// </summary>
    [Category("Property Changed"), Description("Occurs after Center changes.")]
    public event EventHandler CenterChanged
    {
        add => Events.AddHandler(s_centerChangedEvent, value);
        remove => Events.RemoveHandler(s_centerChangedEvent, value);
    }

    /// <summary>
    /// Raises CenterChanged independently of subscribed delegates.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnCenterChanged(EventArgs e) => ((EventHandler)Events[s_centerChangedEvent])?.Invoke(this, e);

    /// <summary>
    /// Zoom changed.
    /// </summary>
    [Category("Property Changed"), Description("Occurs after Zoom changes.")]
    public event EventHandler ZoomChanged
    {
        add => Events.AddHandler(s_zoomChangedEvent, value);
        remove => Events.RemoveHandler(s_zoomChangedEvent, value);
    }

    /// <summary>
    /// Raises ZoomChanged independently of subscribed delegates.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnZoomChanged(EventArgs e) => ((EventHandler)Events[s_zoomChangedEvent])?.Invoke(this, e);

    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets: The raster tile provider.
    /// </summary>
    [DefaultValue(MapProvider.OSM), Category("Data"), Description("The raster tile provider.")]
    public MapProvider Provider { get => provider; set { if (!value.IsDefined()) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(MapProvider)); Set(ref provider, value); } }

    /// <summary>
    /// Gets or sets the tile color treatment. The default is Light.
    /// </summary>
    /// <remarks>
    /// Light preserves the provider's original tile colors. Dark applies a themeable CSS filter
    /// to tile images without changing markers, regions, or attribution. Changing this property
    /// preserves the viewport. Use Light with a provider that already supplies dark tiles.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///	map.MapStyle = MapStyle.Dark;
    /// ]]>
    /// </code>
    /// </example>
    [DefaultValue(MapStyle.Light), Category("Appearance"), Description("Tile color treatment: Light preserves the original colors; Dark applies a filter to tiles only.")]
    public MapStyle MapStyle
    {
        get => mapStyle;
        set
        {
            if (!value.IsDefined()) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(MapStyle));
            Set(ref mapStyle, value);
        }
    }

    /// <summary>
    /// Gets or sets: Custom XYZ tile URL with {z}, {x}, and {y} placeholders. Empty disables tiles. HTTPS, HTTP and application-relative paths are accepted.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Custom tile URL with {z}, {x} and {y} placeholders.")]
    public string TileUrlTemplate { get => tileUrlTemplate; set { value ??= ""; ValidateTileUrl(value); Set(ref tileUrlTemplate, value); } }

    /// <summary>
    /// Gets or sets: Azure Maps subscription key sent to the browser. Required by the Azure provider.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Azure Maps subscription key visible to the browser.")]
    public string AzureMapsKey { get => azureMapsKey; set { value ??= ""; Set(ref azureMapsKey, value); } }

    /// <summary>
    /// Gets or sets: Additional literal tile provider attribution, displayed with the built-in provider credit.
    /// </summary>
    [DefaultValue(""), Category("Appearance"), Description("Additional plain-text provider attribution.")]
    public string Attribution { get => attribution; set { value ??= ""; Set(ref attribution, value); } }

    /// <summary>
    /// Gets or sets: Whether nearby markers combine into count buttons until zoom level 19.
    /// </summary>
    [DefaultValue(true), Category("Behavior"), Description("Groups nearby markers into count buttons.")]
    public bool Cluster { get => cluster; set { Set(ref cluster, value); } }

    /// <summary>
    /// Gets or sets: Whether the region value legend is visible when numeric values exist.
    /// </summary>
    [DefaultValue(true), Category("Appearance"), Description("Shows the numeric region color legend.")]
    public bool ShowLegend { get => showLegend; set { Set(ref showLegend, value); } }

    /// <summary>
    /// Gets or sets the viewport center in degrees. The default is (0, 0).
    /// </summary>
    [DefaultValue(typeof(GeoPoint), "0, 0"), Bindable(true), Category("Data"), Description("The viewport center in latitude and longitude degrees.")]
    public GeoPoint Center { get => center; set => SetView(value, zoom, true); }

    /// <summary>
    /// Gets or sets the integer zoom level from 0 through 19. The default is 3.
    /// </summary>
    [DefaultValue(3), Bindable(true), Category("Data"), Description("Integer zoom level from 0 through 19.")]
    public int Zoom
    {
        get => zoom;
        set { if (value < 0 || value > 19) throw new ArgumentOutOfRangeException(nameof(value)); SetView(center, value, true); }
    }

    /// <summary>
    /// Gets the owned marker collection. Item and collection edits automatically refresh the map.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content), Category("Data"), Description("The owned observable marker collection.")]
    [Design.DesignerActionList]
    public MapMarkerCollection Markers { get; }

    /// <summary>
    /// Gets or sets GeoJSON Feature or FeatureCollection text containing Polygon or MultiPolygon regions.
    /// </summary>
    /// <remarks>
    /// The default is empty. Null becomes empty. Invalid geometry throws without replacing current regions.
    /// Rings must be closed; polygon holes are supported. Null geometry is ignored.
    /// Feature ids are returned by RegionClick; an absent id uses the zero-based feature index.
    /// </remarks>
    [DefaultValue(""), Category("Data"), Description("GeoJSON Feature or FeatureCollection with Polygon or MultiPolygon geometry.")]
    public string Regions
    {
        get => regions;
        set
        {
            value ??= "";
            if (regions == value) return;
            var parsed = MapRegionData.Parse(value, valueMember);
            regions = value; regionData = parsed; ModelChanged(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Gets or sets the direct GeoJSON properties member used for numeric shading. The default is "value".
    /// </summary>
    /// <remarks>
    /// Missing, null, and nonnumeric values receive a neutral fill. Finite numbers use five equal intervals
    /// between the minimum and maximum values. A constant range uses the middle shade.
    /// </remarks>
    [DefaultValue("value"), Category("Data"), Description("GeoJSON properties member containing numeric region values.")]
    public string ValueMember
    {
        get => valueMember;
        set
        {
            value ??= "";
            if (valueMember == value) return;
            var parsed = MapRegionData.Parse(regions, value);
            valueMember = value; regionData = parsed; ModelChanged(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Gets the default size, 480 by 280 pixels.
    /// </summary>
    protected override Size DefaultSize => new Size(480, 280);

    /// <summary>
    /// Gets or sets: Zoom in button tooltip and accessible name.
    /// </summary>
    /// <remarks>
    /// Null resolves the current UI culture's translation. An explicit empty string is preserved.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Localized zoom-in tooltip; null uses the default.")]
    public string ZoomInText { get => zoomInText; set => Set(ref zoomInText, value); }

    /// <summary>
    /// Gets or sets: Zoom out button tooltip and accessible name.
    /// </summary>
    /// <remarks>
    /// Null resolves the current UI culture's translation. An explicit empty string is preserved.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Localized zoom-out tooltip; null uses the default.")]
    public string ZoomOutText { get => zoomOutText; set => Set(ref zoomOutText, value); }

    /// <summary>
    /// Gets or sets: Region value legend title.
    /// </summary>
    /// <remarks>
    /// Null resolves the current UI culture's translation. An explicit empty string is preserved.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Localized region legend title; null uses the default.")]
    public string LegendText { get => legendText; set => Set(ref legendText, value); }

    /// <summary>
    /// Gets or sets: Cluster accessible label; {0} is the marker count.
    /// </summary>
    /// <remarks>
    /// Null resolves the current UI culture's translation. An explicit empty string is preserved.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Localized cluster label; {0} is the marker count.")]
    public string ClusterText { get => clusterText; set => Set(ref clusterText, value); }

    /// <summary>
    /// Gets or sets: Keyboard help for panning and zooming.
    /// </summary>
    /// <remarks>
    /// Null resolves the current UI culture's translation. An explicit empty string is preserved.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Localized keyboard help; null uses the default.")]
    public string KeyboardHelpText { get => keyboardHelpText; set => Set(ref keyboardHelpText, value); }

    /// <summary>
    /// Gets or sets: Default accessible map name when AccessibleName is empty.
    /// </summary>
    /// <remarks>
    /// Null resolves the current UI culture's translation. An explicit empty string is preserved.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Localized map name when AccessibleName is empty.")]
    public string MapAccessibleText { get => mapAccessibleText; set => Set(ref mapAccessibleText, value); }

    #endregion

    #region Methods

    /// <summary>
    /// Centers the map on a coordinate while preserving Zoom.
    /// </summary>
    /// <param name="point">The new center in degrees.</param>
    public void PanTo(GeoPoint point) => Center = point;

    /// <summary>
    /// Fits all owned markers using 64 pixels of edge padding.
    /// </summary>
    /// <remarks>
    /// Empty collections leave the view unchanged. A single location uses zoom 15.
    /// The shortest longitude interval is used when markers cross the antimeridian.
    /// Call after sizing the control to calculate the desired viewport.
    /// </remarks>
    public void FitBounds() => FitBounds(Markers);

    /// <summary>
    /// Fits a sequence of marker locations in the current control size.
    /// </summary>
    /// <param name="markers">Markers to include; they need not belong to this map.</param>
    /// <param name="padding">Nonnegative edge padding in pixels. The default is 64.</param>
    public void FitBounds(IEnumerable<MapMarker> markers, int padding = 64)
    {
        ModernCompatibilityExtensions.ThrowIfNull(markers, nameof(markers));
        if (padding < 0) throw new ArgumentOutOfRangeException(nameof(padding));
        var points = markers.Select(m => m?.Location ?? throw new ArgumentException("Markers cannot contain null.", nameof(markers))).ToArray();
        if (points.Length == 0) return;
        var xs = points.Select(p => (p.Longitude + 180) / 360).OrderBy(x => x).ToArray();
        double gap = -1, start = 0;
        for (int i = 0; i < xs.Length; i++)
        {
            double next = i + 1 == xs.Length ? xs[0] + 1 : xs[i + 1];
            if (next - xs[i] > gap) { gap = next - xs[i]; start = next % 1; }
        }
        double span = 1 - gap, minY = points.Min(p => MercatorY(p.Latitude)), maxY = points.Max(p => MercatorY(p.Latitude));
        double scaleX = Math.Max(1, ClientSize.Width - padding * 2d) / (256 * Math.Max(span, 1e-12));
        double scaleY = Math.Max(1, ClientSize.Height - padding * 2d) / (256 * Math.Max(maxY - minY, 1e-12));
        int targetZoom = span < 1e-12 && maxY - minY < 1e-12 ? 15 : ModernCompatibilityExtensions.Clamp((int)Math.Floor(ModernCompatibilityExtensions.Log2(Math.Min(scaleX, scaleY))), 0, 19);
        double lng = ((start + span / 2) % 1) * 360 - 180;
        double lat = Math.Atan(Math.Sinh(Math.PI * (1 - minY - maxY))) * 180 / Math.PI;
        SetView(new GeoPoint(lat, lng), targetZoom, true);
    }

    #endregion

    #region Implementation

    private GeoPoint center;
    private int zoom = 3, dataRevision, viewVersion;
    private string regions = "", valueMember = "value";
    private MapRegionData[] regionData = Array.Empty<MapRegionData>();
    private MapProvider provider = MapProvider.OSM;
    private MapStyle mapStyle = MapStyle.Light;
    private string tileUrlTemplate = "";
    private string azureMapsKey = "";
    private string attribution = "";
    private bool cluster = true;
    private bool showLegend = true;
    private string zoomInText;
    private string zoomOutText;
    private string legendText;
    private string clusterText;
    private string keyboardHelpText;
    private string mapAccessibleText;

    /// <summary>
    /// Releases owned item subscriptions and marker ownership.
    /// </summary>
    /// <param name="disposing">Whether managed resources are being released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing) { Markers.Changed -= ModelChanged; Markers.Clear(); DisposeNT(); }
        base.Dispose(disposing);
    }

    private static double MercatorY(double latitude)
    {
        double sine = Math.Sin(ModernCompatibilityExtensions.Clamp(latitude, -85.0511287798066, 85.0511287798066) * Math.PI / 180);
        return (1 - Math.Log((1 + sine) / (1 - sine)) / (2 * Math.PI)) / 2;
    }

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value; InvalidateMap();
    }

    private void ModelChanged(object sender, EventArgs e) { dataRevision++; InvalidateMap(); }

    private void SetView(GeoPoint point, int level, bool fromCode)
    {
        bool moved = !center.Equals(point), zoomed = zoom != level;
        if (!moved && !zoomed) return;
        center = point; zoom = level;
        if (fromCode) { viewVersion++; }
        InvalidateMap();
        if (moved) OnCenterChanged(EventArgs.Empty);
        if (zoomed) OnZoomChanged(EventArgs.Empty);
        OnViewChanged(new MapViewEventArgs(center, zoom));
    }

    private static void ValidateTileUrl(string value)
    {
        if (value.Length == 0) return;
        if (!value.Contains("{x}") || !value.Contains("{y}") || !value.Contains("{z}")) throw new ArgumentException("TileUrlTemplate requires {x}, {y}, and {z} placeholders.");
        if (value.StartsWith("/", StringComparison.Ordinal) && !value.StartsWith("//", StringComparison.Ordinal)) return;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || (uri.Scheme != "https" && uri.Scheme != "http")) throw new ArgumentException("TileUrlTemplate requires an HTTP(S) or application-relative URL.");
    }

    #endregion

}
