// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Drawing;
using System.Net.Http;

namespace System.Windows.Forms;

// WinForms-NT rendering and interaction of MapView (the wisej.web.MapView.js widget and its mixin): Web Mercator
// raster tiles from an optional tile source (MapTileCache: HttpClient + in-memory cache), or a plain background
// with a latitude/longitude grid; value-shaded GeoJSON regions with a legend; clustered marker chips; zoom
// buttons and credits. Drag pans, the wheel and +/- zoom, arrows pan, Page Up/Down select regions.
public partial class MapView
{
    /// <summary>
    ///  A finger drags the map (pans it) like the mouse does: touch platforms do not turn the drag into a scroll of the
    ///  page that contains the map. The page still scrolls from outside the map; two fingers still pinch to zoom.
    /// </summary>
    internal override bool NTIsTouchDragged => true;

    private const int TileSize = 256;
    private const int ClusterDistance = 48;
    private const int ZoomButtonSize = 28;

    private sealed class Group
    {
        public PointF Point;
        public readonly List<MapMarker> Markers = new();
        public RectangleF Bounds;
    }

    private sealed class DragState
    {
        public Point Origin;
        public GeoPoint Center;
        public GeoPoint Current;
        public bool Moved;
    }

    private DragState _drag;
    private List<Group> _groups = new();
    private List<(MapRegionData Region, List<PointF[]> Rings)> _regionHits = new();
    private string _regionFocus;
    private int _markerFocus = -1;
    private Group _hoverGroup;
    private int _hoverZoom;   // -1 out, 1 in
    private int _pressedZoom;
    private Group _pressedGroup;
    private Font _creditFont;
    private Font _chipFont;
    private Action<string> _tileLoaded;

    /// <summary>
    ///  Whether tiles are downloaded. By default they are, except on the headless platform (tests); null restores
    ///  the default.
    /// </summary>
    internal static bool? TilesEnabledOverride { get; set; }

    internal static bool TilesEnabled => TilesEnabledOverride ?? NTPlatform.Current is not Platform.Headless.HeadlessPlatform;

    private void InitializeNT()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        _tileLoaded = url =>
        {
            if (IsHandleCreated && !IsDisposed)
            {
                try
                {
                    BeginInvoke(new Action(Invalidate));
                }
                catch (InvalidOperationException)
                {
                }
            }
        };
        MapTileCache.Shared.TileLoaded += _tileLoaded;
    }

    private void DisposeNT()
    {
        MapTileCache.Shared.TileLoaded -= _tileLoaded;
        _creditFont?.Dispose();
        _chipFont?.Dispose();
        _creditFont = _chipFont = null;
    }

    /// <summary>The Wisej client refresh (<c>Update()</c>): repaints.</summary>
    private void InvalidateMap() => Invalidate();

    protected override void OnFontChanged(EventArgs e)
    {
        _chipFont?.Dispose();
        _creditFont?.Dispose();
        _chipFont = _creditFont = null;
        base.OnFontChanged(e);
        Invalidate();
    }

    #region Colors

    private static Color SurfaceColor => ModernTheme.Get("MapView.Surface", "#FFFFFF", "#1E2433");
    private static Color BackgroundColor => ModernTheme.Get("MapView.Background", "#EDF0F7", "#161B26");
    private static Color TextColor => ModernTheme.Get("MapView.Text", "#12213A", "#E6E9F2");
    private static Color BorderColor => ModernTheme.Get("MapView.Border", "#DCE2EE", "#363D50");
    private static Color PrimaryColor => ModernTheme.Get("MapView.Primary", "#4F46E5", "#8B85FF");
    private static Color GridColor => ModernTheme.Get("MapView.Grid", "#D5DBE8", "#2A3245");
    private static Color GridTextColor => ModernTheme.Get("MapView.GridText", "#8491A8", "#6F7A90");

    private static readonly string[] s_regionLight = ["#E0E7FF", "#C7D2FE", "#A5B4FC", "#818CF8", "#4F46E5"];
    private static readonly string[] s_regionDark = ["#2E3366", "#3B3F8C", "#4C4FB3", "#6366F1", "#8B85FF"];

    private static Color RegionColor(int index) => ModernTheme.Get("MapView.Region" + (index + 1).ToString(CultureInfo.InvariantCulture), s_regionLight[index], s_regionDark[index]);

    private static Color ToneColor(ChipTone tone) => tone switch
    {
        ChipTone.Neutral => ModernTheme.Get("MapView.Neutral", "#556178", "#A3ACBF"),
        ChipTone.Success => ModernTheme.Get("MapView.Success", "#008E50", "#2BC47E"),
        ChipTone.Warning => ModernTheme.Get("MapView.Warning", "#B95600", "#F7A04B"),
        ChipTone.Danger => ModernTheme.Get("MapView.Danger", "#D82032", "#F2606B"),
        _ => PrimaryColor,
    };

    #endregion

    #region Projection

    private Font ChipFont => _chipFont ??= PlanningGraphics.Small(Font, 8.25f);

    private Font CreditFont => _creditFont ??= PlanningGraphics.Small(Font, 7.5f);

    private GeoPoint ViewCenter => _drag is { Moved: true } drag ? drag.Current : center;

    private double WorldScale => TileSize * Math.Pow(2, zoom);

    private static PointD Project(double latitude, double longitude)
    {
        double s = Math.Sin(Math.Clamp(latitude, -85.0511287798066, 85.0511287798066) * Math.PI / 180);
        return new PointD((longitude + 180) / 360, Math.Clamp((1 - Math.Log((1 + s) / (1 - s)) / (2 * Math.PI)) / 2, 0, 1));
    }

    private static GeoPoint Unproject(double x, double y)
    {
        double latitude = Math.Atan(Math.Sinh(Math.PI * (1 - 2 * Math.Clamp(y, 0, 1)))) * 180 / Math.PI;
        double longitude = ((x % 1 + 1) % 1) * 360 - 180;
        return new GeoPoint(Math.Clamp(latitude, -90, 90), Math.Clamp(longitude, -180, 180));
    }

    private readonly record struct PointD(double X, double Y);

    /// <summary>The client point of a location (wrapped to the copy of the world nearest the center).</summary>
    private PointF ScreenPoint(double latitude, double longitude)
    {
        GeoPoint view = ViewCenter;
        PointD c = Project(view.Latitude, view.Longitude), p = Project(latitude, longitude);
        double dx = p.X - c.X;
        dx -= Math.Round(dx);
        return new PointF((float)(ClientSize.Width / 2.0 + dx * WorldScale), (float)(ClientSize.Height / 2.0 + (p.Y - c.Y) * WorldScale));
    }

    private GeoPoint LocationAt(Point client)
    {
        GeoPoint view = ViewCenter;
        PointD c = Project(view.Latitude, view.Longitude);
        return Unproject(c.X + (client.X - ClientSize.Width / 2.0) / WorldScale, c.Y + (client.Y - ClientSize.Height / 2.0) / WorldScale);
    }

    /// <summary>The client point of a location (tests).</summary>
    internal Point GetScreenPoint(GeoPoint location) => Point.Round(ScreenPoint(location.Latitude, location.Longitude));

    /// <summary>The number of marker chips (clusters count once) currently laid out (tests).</summary>
    internal int ChipCount
    {
        get
        {
            _groups = BuildGroups();
            return _groups.Count;
        }
    }

    private string TileUrl(int x, int y, int z)
    {
        switch (Provider)
        {
            case MapProvider.OSM:
                return string.Create(CultureInfo.InvariantCulture, $"https://tile.openstreetmap.org/{z}/{x}/{y}.png");
            case MapProvider.Azure:
                return AzureMapsKey.Length == 0 ? null : string.Create(CultureInfo.InvariantCulture,
                    $"https://atlas.microsoft.com/map/tile?api-version=2024-04-01&tilesetId=microsoft.base.road&tileSize=256&zoom={z}&x={x}&y={y}&subscription-key={Uri.EscapeDataString(AzureMapsKey)}");
            default:
                // Application-relative templates have no meaning outside a web application.
                return TileUrlTemplate.Length == 0 || TileUrlTemplate.StartsWith('/') ? null
                    : TileUrlTemplate.Replace("{x}", x.ToString(CultureInfo.InvariantCulture)).Replace("{y}", y.ToString(CultureInfo.InvariantCulture)).Replace("{z}", z.ToString(CultureInfo.InvariantCulture));
        }
    }

    #endregion

    #region Painting

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        Rectangle client = ClientRectangle;
        RectangleF frame = new(0.5f, 0.5f, client.Width - 1, client.Height - 1);
        GraphicsState state = g.Save();
        using (GraphicsPath clip = PlanningGraphics.RoundRect(frame, 10))
        {
            PlanningGraphics.Smooth(g);
            g.SetClip(clip, CombineMode.Intersect);
            using (SolidBrush back = new(BackgroundColor))
            {
                g.FillRectangle(back, client);
            }

            bool tiles = PaintTiles(g);
            if (!tiles)
            {
                PaintGraticule(g);
            }

            PaintRegions(g);
            _groups = BuildGroups();
            foreach (Group group in _groups)
            {
                PaintGroup(g, group);
            }

            PaintZoomButtons(g);
            PaintCredits(g);
        }

        g.Restore(state);
        PlanningGraphics.Smooth(g);
        PlanningGraphics.DrawRound(g, Focused ? PlanningGraphics.Blend(PrimaryColor, BorderColor, 0.6f) : BorderColor, 1, client, 10);
        if (!Enabled)
        {
            using SolidBrush veil = new(PlanningGraphics.WithAlpha(SurfaceColor, 0.5f));
            g.FillRectangle(veil, client);
        }
    }

    /// <summary>Draws the cached tiles; returns false when tiles are disabled or none is available yet.</summary>
    private bool PaintTiles(Graphics g)
    {
        if (!TilesEnabled)
        {
            return false;
        }

        int count = 1 << zoom;
        GeoPoint view = ViewCenter;
        PointD c = Project(view.Latitude, view.Longitude);
        double left = c.X * count * TileSize - ClientSize.Width / 2.0, top = c.Y * count * TileSize - ClientSize.Height / 2.0;
        bool any = false;
        List<(string Url, Rectangle Bounds)> missing = new();
        using ImageAttributes dark = MapStyle == MapStyle.Dark ? DarkTileAttributes() : null;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        for (int y = Math.Max(0, (int)Math.Floor(top / TileSize)); y <= Math.Min(count - 1, (int)Math.Floor((top + ClientSize.Height - 1) / TileSize)); y++)
        {
            for (int x = (int)Math.Floor(left / TileSize); x <= (int)Math.Floor((left + ClientSize.Width - 1) / TileSize); x++)
            {
                string url = TileUrl((x % count + count) % count, y, zoom);
                if (url is null)
                {
                    return any;
                }

                Rectangle bounds = new((int)Math.Round(x * TileSize - left), (int)Math.Round(y * TileSize - top), TileSize, TileSize);
                Bitmap tile = MapTileCache.Shared.Get(url, out _);
                if (tile is null)
                {
                    continue;
                }

                any = true;
                if (dark is null)
                {
                    g.DrawImage(tile, bounds);
                }
                else
                {
                    g.DrawImage(tile, bounds, 0, 0, tile.Width, tile.Height, GraphicsUnit.Pixel, dark);
                }
            }
        }

        PlanningGraphics.Smooth(g);
        return any;
    }

    /// <summary>The CSS filter "invert(1) hue-rotate(180deg) brightness(.85) saturate(.7)" as a color matrix.</summary>
    private static ImageAttributes DarkTileAttributes()
    {
        // Lightness inversion keeping the hue (invert + hue-rotate 180), then saturation 0.7 and brightness 0.85:
        // out = 0.85 * (1 + 0.7 c - 1.7 Y), Y the luma.
        float[] luma = [0.299f, 0.587f, 0.114f];
        float[][] m = new float[5][];
        for (int row = 0; row < 5; row++)
        {
            m[row] = new float[5];
        }

        for (int output = 0; output < 3; output++)
        {
            for (int input = 0; input < 3; input++)
            {
                // ColorMatrix: row = input channel, column = output channel.
                m[input][output] = 0.85f * ((input == output ? 0.7f : 0f) - 1.7f * luma[input]);
            }

            m[4][output] = 0.85f;
        }

        m[3][3] = 1;
        ImageAttributes attributes = new();
        attributes.SetColorMatrix(new ColorMatrix(m));
        return attributes;
    }

    /// <summary>The plain background grid: parallels and meridians every "nice" number of degrees.</summary>
    private void PaintGraticule(Graphics g)
    {
        double pixelsPerDegree = WorldScale / 360;
        double[] steps = [30, 15, 10, 5, 2, 1, 0.5, 0.25, 0.1, 0.05, 0.02, 0.01, 0.005, 0.002, 0.001, 0.0005, 0.0002, 0.0001];
        // The finest step that is still at least 90 px apart; the coarsest one when even that is closer (low zooms).
        double step = steps[0];
        foreach (double candidate in steps)
        {
            if (candidate * pixelsPerDegree < 90)
            {
                break;
            }

            step = candidate;
        }

        GeoPoint topLeft = LocationAt(Point.Empty), bottomRight = LocationAt(new Point(ClientSize.Width, ClientSize.Height));
        using Pen pen = new(GridColor);
        Color text = GridTextColor;
        string format = step >= 1 ? "0" : step >= 0.1 ? "0.0" : step >= 0.01 ? "0.00" : "0.000";

        // Meridians: walk the visible screen span in degrees (handles the antimeridian).
        double west = LocationAt(Point.Empty).Longitude;
        double spanDegrees = ClientSize.Width / pixelsPerDegree;
        double first = Math.Floor(west / step) * step;
        for (double lng = first; lng <= west + spanDegrees + step; lng += step)
        {
            double wrapped = ((lng + 180) % 360 + 360) % 360 - 180;
            float x = ScreenPoint(0, wrapped).X;
            if (x < -1 || x > ClientSize.Width + 1)
            {
                continue;
            }

            g.DrawLine(pen, x, 0, x, ClientSize.Height);
            string label = Math.Abs(wrapped).ToString(format, CultureInfo.InvariantCulture) + "°" + (wrapped < 0 ? "W" : wrapped > 0 ? "E" : "");
            PlanningGraphics.Text(g, label, CreditFont, new Rectangle((int)x + 3, 4, 70, 14), text);
        }

        // Parallels.
        double south = Math.Max(-85, bottomRight.Latitude), north = Math.Min(85, topLeft.Latitude);
        for (double lat = Math.Floor(south / step) * step; lat <= north + step; lat += step)
        {
            if (lat < -85 || lat > 85)
            {
                continue;
            }

            float y = ScreenPoint(lat, center.Longitude).Y;
            g.DrawLine(pen, 0, y, ClientSize.Width, y);
            string label = Math.Abs(lat).ToString(format, CultureInfo.InvariantCulture) + "°" + (lat < 0 ? "S" : lat > 0 ? "N" : "");
            PlanningGraphics.Text(g, label, CreditFont, new Rectangle(4, (int)y - 15, 70, 14), text);
        }
    }

    private void PaintRegions(Graphics g)
    {
        _regionHits = new();
        if (regionData.Length == 0)
        {
            return;
        }

        double[] values = regionData.Where(r => r.Value.HasValue).Select(r => r.Value.Value).ToArray();
        double min = values.Length > 0 ? values.Min() : 0, max = values.Length > 0 ? values.Max() : 0;
        if (!regionData.Any(r => r.Key == _regionFocus))
        {
            _regionFocus = null;
        }

        GeoPoint view = ViewCenter;
        PointD c = Project(view.Latitude, view.Longitude);
        double scale = WorldScale;
        foreach (MapRegionData region in regionData)
        {
            List<PointF[]> rings = new();
            using GraphicsPath path = new(FillMode.Alternate);
            foreach (double[][][] polygon in region.Polygons)
            {
                double anchor = Project(polygon[0][0][1], polygon[0][0][0]).X;
                anchor += Math.Round(c.X - anchor);
                foreach (double[][] ring in polygon)
                {
                    double last = anchor;
                    PointF[] points = new PointF[ring.Length];
                    for (int i = 0; i < ring.Length; i++)
                    {
                        PointD p = Project(ring[i][1], ring[i][0]);
                        double x = p.X + Math.Round(last - p.X);
                        last = x;
                        points[i] = new PointF((float)(ClientSize.Width / 2.0 + (x - c.X) * scale), (float)(ClientSize.Height / 2.0 + (p.Y - c.Y) * scale));
                    }

                    rings.Add(points);
                    path.AddPolygon(points);
                }
            }

            _regionHits.Add((region, rings));
            RectangleF bounds = path.GetBounds();
            if (!bounds.IntersectsWith(ClientRectangle))
            {
                continue;
            }

            bool focused = _regionFocus == region.Key;
            using SolidBrush fill = new(PlanningGraphics.WithAlpha(RegionFill(region.Value, min, max), 0.5f));
            g.FillPath(fill, path);
            using Pen pen = new(focused ? PrimaryColor : SurfaceColor, focused ? 3 : 1.5f);
            g.DrawPath(pen, path);
        }

        if (ShowLegend && values.Length > 0)
        {
            string label = ControlText.Get("MapViewDefaultLegendText", LegendText);
            int legendWidth = Math.Min(ClientSize.Width - 24, Math.Max(150, label.Length * 7 + 100));
            Rectangle r = new(12, ClientSize.Height - 54, Math.Max(0, legendWidth), 30);
            PlanningGraphics.FillRound(g, SurfaceColor, r, 8);
            PlanningGraphics.Text(g, label, CreditFont, new Rectangle(r.X + 8, r.Y, r.Width - 70, r.Height), TextColor);
            for (int i = 0; i < 5; i++)
            {
                PlanningGraphics.FillRound(g, RegionFill(min * (1 - i / 4.0) + max * (i / 4.0), min, max), new RectangleF(legendWidth - 59 + i * 12, r.Y + 11, 9, 9), 2);
            }
        }
    }

    private static Color RegionFill(double? value, double min, double max)
    {
        if (value is null)
        {
            return BorderColor;
        }

        double fraction = max == min ? 0.5 : (value.Value / 2 - min / 2) / (max / 2 - min / 2);
        return RegionColor(Math.Clamp((int)Math.Floor(fraction * 5), 0, 4));
    }

    /// <summary>The _groups of the web widget: markers within 48 pixels share a cluster chip.</summary>
    private List<Group> BuildGroups()
    {
        List<Group> groups = new();
        Dictionary<(int, int), List<Group>> buckets = new();
        int width = ClientSize.Width, height = ClientSize.Height;
        foreach (MapMarker marker in Markers)
        {
            PointF p = ScreenPoint(marker.Location.Latitude, marker.Location.Longitude);
            if (p.X < -160 || p.X > width + 160 || p.Y < -40 || p.Y > height + 40)
            {
                continue;
            }

            int bx = (int)Math.Floor(p.X / ClusterDistance), by = (int)Math.Floor(p.Y / ClusterDistance);
            Group group = null;
            if (Cluster && zoom < 19)
            {
                for (int dx = -1; dx <= 1 && group is null; dx++)
                {
                    for (int dy = -1; dy <= 1 && group is null; dy++)
                    {
                        if (buckets.TryGetValue((bx + dx, by + dy), out List<Group> candidates))
                        {
                            group = candidates.FirstOrDefault(c => Math.Sqrt(Math.Pow(c.Point.X - p.X, 2) + Math.Pow(c.Point.Y - p.Y, 2)) < ClusterDistance);
                        }
                    }
                }
            }

            if (group is null)
            {
                group = new Group { Point = p };
                groups.Add(group);
                if (!buckets.TryGetValue((bx, by), out List<Group> list))
                {
                    buckets[(bx, by)] = list = new List<Group>();
                }

                list.Add(group);
            }

            group.Markers.Add(marker);
        }

        foreach (Group group in groups)
        {
            string text = ChipText(group);
            Size size = PlanningGraphics.Measure(text, ChipFont);
            float w = size.Width + 16 + (group.Markers.Count > 1 ? 0 : 12), h = ChipFont.Height + 8;
            group.Bounds = new RectangleF((float)Math.Round(group.Point.X - w / 2), (float)Math.Round(group.Point.Y - h / 2), w, h);
        }

        return groups;
    }

    private static string ChipText(Group group)
    {
        if (group.Markers.Count > 1)
        {
            return group.Markers.Count.ToString(CultureInfo.CurrentCulture);
        }

        MapMarker marker = group.Markers[0];
        return marker.Text + (marker.Badge.Length == 0 ? "" : " · " + marker.Badge);
    }

    private void PaintGroup(Graphics g, Group group)
    {
        RectangleF r = group.Bounds;
        if (!r.IntersectsWith(ClientRectangle))
        {
            return;
        }

        bool many = group.Markers.Count > 1;
        bool focused = Focused && _markerFocus >= 0 && _markerFocus < _groups.Count && _groups[_markerFocus] == group;
        PlanningGraphics.Shadow(g, r, r.Height / 2, Color.Black, 3);
        PlanningGraphics.FillRound(g, many ? PrimaryColor : SurfaceColor, r, r.Height / 2);
        if (focused || group == _hoverGroup)
        {
            PlanningGraphics.DrawRound(g, focused ? PrimaryColor : BorderColor, focused ? 2 : 1, r, r.Height / 2);
        }

        float x = r.X + 8;
        if (!many)
        {
            MapMarker marker = group.Markers[0];
            Color tone = ToneColor(marker.Tone);
            if (marker.Pulse)
            {
                PlanningGraphics.FillCircle(g, PlanningGraphics.WithAlpha(tone, 0.25f), new PointF(x + 4, r.Y + r.Height / 2), 7);
            }

            PlanningGraphics.FillCircle(g, tone, new PointF(x + 4, r.Y + r.Height / 2), 4);
            x += 12;
        }

        PlanningGraphics.Text(g, ChipText(group), ChipFont, Rectangle.Round(new RectangleF(x, r.Y, r.Right - x - 6, r.Height)), many ? Color.White : TextColor,
            PlanningGraphics.SingleLine | (many ? TextFormatFlags.HorizontalCenter : 0));
    }

    private Rectangle ZoomButton(bool zoomIn) => new(ClientSize.Width - 12 - ZoomButtonSize, zoomIn ? 12 : 12 + ZoomButtonSize, ZoomButtonSize, ZoomButtonSize);

    private void PaintZoomButtons(Graphics g)
    {
        foreach (bool zoomIn in new[] { true, false })
        {
            Rectangle r = ZoomButton(zoomIn);
            bool enabled = zoomIn ? zoom < 19 : zoom > 0;
            bool hot = _hoverZoom == (zoomIn ? 1 : -1) && enabled;
            PlanningGraphics.FillRound(g, hot ? BackgroundColor : SurfaceColor, r, 4);
            PlanningGraphics.DrawRound(g, BorderColor, 1, r, 4);
            Color color = enabled ? TextColor : PlanningGraphics.WithAlpha(TextColor, 0.35f);
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            PlanningGraphics.Line(g, color, 1.5f, cx - 5, cy, cx + 5, cy);
            if (zoomIn)
            {
                PlanningGraphics.Line(g, color, 1.5f, cx, cy - 5, cx, cy + 5);
            }
        }
    }

    private void PaintCredits(Graphics g)
    {
        string credit = Provider switch
        {
            MapProvider.OSM => "© OpenStreetMap contributors",
            MapProvider.Azure => "© Microsoft · © TomTom",
            _ => "",
        };
        string text = credit + (credit.Length > 0 && Attribution.Length > 0 ? " · " : "") + Attribution;
        if (text.Length == 0 || !TilesEnabled && Attribution.Length == 0)
        {
            return;
        }

        if (!TilesEnabled)
        {
            text = Attribution;
        }

        Size size = PlanningGraphics.Measure(text, CreditFont);
        Rectangle r = new(ClientSize.Width - size.Width - 12, ClientSize.Height - size.Height - 4, size.Width + 12, size.Height + 4);
        using SolidBrush back = new(PlanningGraphics.WithAlpha(SurfaceColor, 0.85f));
        g.FillRectangle(back, r);
        PlanningGraphics.Text(g, text, CreditFont, r, TextColor, PlanningGraphics.SingleLine | TextFormatFlags.HorizontalCenter);
    }

    #endregion

    #region Interaction

    private static bool InRing(PointF p, PointF[] ring)
    {
        bool inside = false;
        for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
        {
            PointF a = ring[i], b = ring[j];
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    private MapRegionData RegionAt(PointF p)
    {
        for (int i = _regionHits.Count - 1; i >= 0; i--)
        {
            (MapRegionData region, List<PointF[]> rings) = _regionHits[i];
            int index = 0;
            foreach (double[][][] polygon in region.Polygons)
            {
                PointF[] outer = rings[index];
                bool hole = false;
                for (int h = 1; h < polygon.Length; h++)
                {
                    hole |= InRing(p, rings[index + h]);
                }

                if (InRing(p, outer) && !hole)
                {
                    return region;
                }

                index += polygon.Length;
            }
        }

        return null;
    }

    private Group GroupAt(Point p)
    {
        for (int i = _groups.Count - 1; i >= 0; i--)
        {
            if (_groups[i].Bounds.Contains(p))
            {
                return _groups[i];
            }
        }

        return null;
    }

    private void ActivateGroup(Group group)
    {
        if (!Enabled)
        {
            return;
        }

        if (group.Markers.Count == 1)
        {
            OnMarkerClick(new MapMarkerEventArgs(group.Markers[0]));
        }
        else
        {
            SetView(group.Markers[0].Location, Math.Min(19, zoom + 2), false);
        }
    }

    private void ZoomBy(int delta, Point? anchor = null)
    {
        int level = Math.Clamp(zoom + delta, 0, 19);
        if (!Enabled || level == zoom)
        {
            return;
        }

        if (anchor is Point a)
        {
            // Keep the location under the anchor in place.
            GeoPoint under = LocationAt(a);
            PointD u = Project(under.Latitude, under.Longitude);
            double scale = TileSize * Math.Pow(2, level);
            GeoPoint next = Unproject(u.X - (a.X - ClientSize.Width / 2.0) / scale, u.Y - (a.Y - ClientSize.Height / 2.0) / scale);
            SetView(next, level, false);
        }
        else
        {
            SetView(center, level, false);
        }
    }

    private void PanBy(int dx, int dy)
    {
        PointD c = Project(center.Latitude, center.Longitude);
        SetView(Unproject(c.X + dx / WorldScale, c.Y + dy / WorldScale), zoom, false);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (CanFocus && !Focused)
        {
            Focus();
        }

        if (!Enabled || e.Button != MouseButtons.Left)
        {
            return;
        }

        foreach (bool zoomIn in new[] { true, false })
        {
            if (ZoomButton(zoomIn).Contains(e.Location))
            {
                _pressedZoom = zoomIn ? 1 : -1;
                return;
            }
        }

        if (GroupAt(e.Location) is Group group)
        {
            _pressedGroup = group;
            _markerFocus = _groups.IndexOf(group);
            Invalidate();
            return;
        }

        _drag = new DragState { Origin = e.Location, Center = center, Current = center };
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        DragState drag = _drag;
        if (drag is not null)
        {
            int dx = e.X - drag.Origin.X, dy = e.Y - drag.Origin.Y;
            if (!drag.Moved && Math.Sqrt(dx * dx + dy * dy) < 4)
            {
                return;
            }

            drag.Moved = true;
            PointD c = Project(drag.Center.Latitude, drag.Center.Longitude);
            drag.Current = Unproject(c.X - dx / WorldScale, c.Y - dy / WorldScale);
            if (Cursor != Cursors.SizeAll)
            {
                Cursor = Cursors.SizeAll;
            }

            Invalidate();
            return;
        }

        Group hover = GroupAt(e.Location);
        int hoverZoom = ZoomButton(true).Contains(e.Location) ? 1 : ZoomButton(false).Contains(e.Location) ? -1 : 0;
        if (hover != _hoverGroup || hoverZoom != _hoverZoom)
        {
            _hoverGroup = hover;
            _hoverZoom = hoverZoom;
            Cursor = hover is not null || hoverZoom != 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (_pressedZoom != 0)
        {
            int pressed = _pressedZoom;
            _pressedZoom = 0;
            if (ZoomButton(pressed > 0).Contains(e.Location))
            {
                ZoomBy(pressed);
            }

            return;
        }

        if (_pressedGroup is Group group)
        {
            _pressedGroup = null;
            if (GroupAt(e.Location) is Group target && target.Markers.SequenceEqual(group.Markers))
            {
                ActivateGroup(group);
            }

            return;
        }

        DragState drag = _drag;
        _drag = null;
        Capture = false;
        if (drag is null)
        {
            return;
        }

        Cursor = Cursors.Default;
        if (!Enabled)
        {
            Invalidate();
            return;
        }

        if (drag.Moved)
        {
            SetView(drag.Current, zoom, false);
            Invalidate();
            return;
        }

        if (RegionAt(e.Location) is MapRegionData region)
        {
            _regionFocus = region.Key;
            Invalidate();
            OnRegionClick(new MapRegionEventArgs(region.Id, region.Value));
        }
        else
        {
            OnMapClick(new MapClickEventArgs(LocationAt(e.Location)));
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && _drag is not null && MouseButtons != MouseButtons.None)
        {
            CancelDrag();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverGroup is not null || _hoverZoom != 0)
        {
            _hoverGroup = null;
            _hoverZoom = 0;
            Invalidate();
        }
    }

    internal override bool NTZoomsWithWheel => true;

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_drag is null && e.Delta != 0)
        {
            ZoomBy(e.Delta > 0 ? 1 : -1, e.Location);
        }

        if (e is HandledMouseEventArgs handled)
        {
            handled.Handled = true;
        }
    }

    private void CancelDrag()
    {
        if (_drag is not null)
        {
            _drag = null;
            Cursor = Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled)
        {
            Capture = false;
            CancelDrag();
        }

        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Left:
            case Keys.Right:
            case Keys.Up:
            case Keys.Down:
            case Keys.PageUp:
            case Keys.PageDown:
                return true;
        }

        return base.IsInputKey(keyData);
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        // Tab moves between the marker chips (focusable in the web control), then leaves the map.
        if ((keyData & Keys.KeyCode) == Keys.Tab && (keyData & (Keys.Control | Keys.Alt)) == 0 && Focused)
        {
            _groups = BuildGroups();
            int next = _markerFocus + ((keyData & Keys.Shift) != 0 ? -1 : 1);
            if ((keyData & Keys.Shift) != 0 && _markerFocus < 0)
            {
                next = _groups.Count - 1;
            }

            if (next >= 0 && next < _groups.Count)
            {
                _markerFocus = next;
                Invalidate();
                return true;
            }

            _markerFocus = -1;
            Invalidate();
        }

        return base.ProcessDialogKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !Enabled)
        {
            return;
        }

        switch (e.KeyCode)
        {
            case Keys.Escape:
                Capture = false;
                CancelDrag();
                _regionFocus = null;
                _markerFocus = -1;
                Invalidate();
                break;
            case Keys.Add:
            case Keys.Oemplus:
                ZoomBy(1);
                break;
            case Keys.Subtract:
            case Keys.OemMinus:
                ZoomBy(-1);
                break;
            case Keys.Left:
                PanBy(-80, 0);
                break;
            case Keys.Right:
                PanBy(80, 0);
                break;
            case Keys.Up:
                PanBy(0, -80);
                break;
            case Keys.Down:
                PanBy(0, 80);
                break;
            case Keys.PageUp:
            case Keys.PageDown:
                if (regionData.Length == 0)
                {
                    return;
                }

                int index = Array.FindIndex(regionData, r => r.Key == _regionFocus);
                index = (index + (e.KeyCode == Keys.PageDown ? 1 : -1) + regionData.Length) % regionData.Length;
                _regionFocus = regionData[index].Key;
                _markerFocus = -1;
                Invalidate();
                break;
            case Keys.Enter:
            case Keys.Space:
                if (_markerFocus >= 0 && _markerFocus < _groups.Count)
                {
                    ActivateGroup(_groups[_markerFocus]);
                }
                else if (regionData.FirstOrDefault(r => r.Key == _regionFocus) is MapRegionData region)
                {
                    OnRegionClick(new MapRegionEventArgs(region.Id, region.Value));
                }
                else
                {
                    return;
                }

                break;
            default:
                return;
        }

        e.Handled = true;
    }

    #endregion
}
