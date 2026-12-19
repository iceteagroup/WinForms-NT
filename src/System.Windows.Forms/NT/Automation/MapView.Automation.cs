// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a map and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class MapView : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_mapMarker = NTAutomation.Parameter("marker", typeof(object), "The marker: its index in Markers, or its text.");

    private static readonly NTAutomationActions s_mapViewActions = new(
        NTAutomationActions.Action<MapView>("select_marker", "Focuses a marker's chip, as Tab does (the map is panned to it when it is off screen; Enter would click it).", [s_mapMarker], (m, a) =>
        {
            MapMarker marker = m.NTAutomationMarker(NTAutomation.Required(a, "marker"));
            m.NTAutomationOnScreen(marker);
            m._groups = m.BuildGroups();
            m._markerFocus = m._groups.FindIndex(g => g.Markers.Contains(marker));
            m._regionFocus = null;
            m.Invalidate();
            return m.NTAutomationDescribe(marker);
        }),
        NTAutomationActions.Action<MapView>("click_marker", "A real click on a marker's chip (MarkerClick); the map is panned to it, and zoomed in while it is in a cluster.", [s_mapMarker], (m, a) =>
        {
            MapMarker marker = m.NTAutomationMarker(NTAutomation.Required(a, "marker"));
            m.NTAutomationOnScreen(marker);
            Group group = m.NTAutomationGroup(marker);
            while (group.Markers.Count > 1 && m.zoom < 19)
            {
                m.SetView(marker.Location, m.zoom + 1, true);
                group = m.NTAutomationGroup(marker);
            }

            if (group.Markers.Count > 1)
            {
                throw new NTAutomationException($"the marker '{marker.Text}' is in a cluster of {group.Markers.Count} at the highest zoom (the same place)");
            }

            m._groups = m.BuildGroups();
            NTAutomation.Click(m, Rectangle.Round(group.Bounds), twice: false);
            return m.NTAutomationDescribe(marker);
        }),
        NTAutomationActions.Action<MapView>("select_region", "Focuses a region, as Page Up and Page Down do (Enter would click it).",
            [NTAutomation.Parameter("region", typeof(object), "The region: its feature id, its name, or its index.")], (m, a) =>
        {
            MapRegionData[] regions = m.regionData;
            MapRegionData region = regions[NTAutomation.Pick(regions.Length, NTAutomation.Required(a, "region"), "region", i => regions[i].Id, i => regions[i].Text)];
            m._regionFocus = region.Key;
            m._markerFocus = -1;
            m.Invalidate();
            return new Dictionary<string, object?> { ["region"] = region.Id, ["name"] = region.Text, ["value"] = region.Value };
        }),
        NTAutomationActions.Action<MapView>("set_view", "Moves the map's center and/or changes its zoom (ViewChanged).",
            [NTAutomation.Parameter("latitude", typeof(double), "The center's latitude, in degrees.", required: false),
                NTAutomation.Parameter("longitude", typeof(double), "The center's longitude, in degrees.", required: false),
                NTAutomation.Parameter("zoom", typeof(int), "The zoom level, 0 to 19.", required: false)], (m, a) =>
        {
            double latitude = NTAutomation.Number(a, "latitude") ?? m.Center.Latitude;
            double longitude = NTAutomation.Number(a, "longitude") ?? m.Center.Longitude;
            int level = (int)(NTAutomation.Number(a, "zoom") ?? m.zoom);
            if (level is < 0 or > 19)
            {
                throw new NTAutomationException($"the zoom is 0 to 19, not {level}");
            }

            GeoPoint point;
            try
            {
                point = new GeoPoint(latitude, longitude);
            }
            catch (ArgumentException ex)
            {
                throw new NTAutomationException(ex.Message);
            }

            m.SetView(point, level, true);
            return m.NTAutomationView();
        }),
        NTAutomationActions.Action<MapView>("fit_bounds", "Centers and zooms the map so that every marker is in view.", [], (m, a) =>
        {
            m.FitBounds();
            return m.NTAutomationView();
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_mapViewActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_mapViewActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>
    ///  One row per marker, then one per region: its kind and index, its name, its coordinates (a region: the middle of
    ///  its bounds), its value (a region's), a marker's badge, whether it is on screen, whether it has the focus.
    ///  Details: the center, the zoom, the provider and style, the chips (clusters count once).
    /// </summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        MapMarker[] markers = [.. Markers];
        MapRegionData[] regions = regionData;
        List<Group> groups = BuildGroups();
        Group? focused = _markerFocus >= 0 && _markerFocus < _groups.Count ? _groups[_markerFocus] : null;
        Dictionary<string, object?> details = NTAutomationView();
        details["provider"] = Provider.ToString();
        details["style"] = MapStyle.ToString();
        details["cluster"] = Cluster;
        details["markers"] = markers.Length;
        details["regions"] = regions.Length;
        details["chips"] = groups.Count;
        details["focused_region"] = regions.FirstOrDefault(r => r.Key == _regionFocus)?.Id;

        return NTAutomation.Table(
            [
                new("Kind", "marker or region."), new("Index", "Its index among the markers or the regions (what the actions take, as its name)."),
                new("Name", "A marker's text, a region's name (or feature id)."), new("Latitude", "In degrees (a region: the middle of its bounds)."),
                new("Longitude", "In degrees (a region: the middle of its bounds)."), new("Value", "A region's value (ValueMember)."), new("Badge", "A marker's badge."),
                new("OnScreen", "A marker: whether its chip is shown (alone, or in a cluster of 'Cluster' markers)."), new("Cluster", "A marker: how many markers its chip stands for (0: off screen)."),
                new("Focused", "Whether it has the keyboard focus."),
            ],
            markers.Length + regions.Length, offset, limit, options, "map", i =>
            {
                if (i < markers.Length)
                {
                    MapMarker marker = markers[i];
                    Group? group = groups.FirstOrDefault(g => g.Markers.Contains(marker));
                    return (["marker", i, marker.Text, marker.Location.Latitude, marker.Location.Longitude, null, marker.Badge.Length > 0 ? marker.Badge : null,
                        group is not null, group?.Markers.Count ?? 0, focused is not null && focused.Markers.Contains(marker)], null);
                }

                MapRegionData region = regions[i - markers.Length];
                double[][] points = [.. region.Polygons.SelectMany(p => p).SelectMany(ring => ring).Where(c => c.Length >= 2)];
                double? latitude = points.Length > 0 ? (points.Min(c => c[1]) + points.Max(c => c[1])) / 2 : null;
                double? longitude = points.Length > 0 ? (points.Min(c => c[0]) + points.Max(c => c[0])) / 2 : null;
                return (["region", i - markers.Length, region.Text, latitude, longitude, region.Value, null, null, null, region.Key == _regionFocus], null);
            },
            details);
    }

    private MapMarker NTAutomationMarker(object marker)
        => Markers[NTAutomation.Pick(Markers.Count, marker, "marker", i => Markers[i].Text)];

    /// <summary>Pans the map to a marker whose chip is off screen.</summary>
    private void NTAutomationOnScreen(MapMarker marker)
    {
        PointF p = ScreenPoint(marker.Location.Latitude, marker.Location.Longitude);
        if (p.X < 16 || p.Y < 16 || p.X > ClientSize.Width - 16 || p.Y > ClientSize.Height - 16)
        {
            SetView(marker.Location, zoom, true);
        }
    }

    private Group NTAutomationGroup(MapMarker marker)
        => BuildGroups().FirstOrDefault(g => g.Markers.Contains(marker)) ?? throw new NTAutomationException($"the marker '{marker.Text}' is not on screen");

    private Dictionary<string, object?> NTAutomationView() => new()
    {
        ["center"] = new Dictionary<string, object?> { ["latitude"] = center.Latitude, ["longitude"] = center.Longitude },
        ["zoom"] = zoom,
    };

    private Dictionary<string, object?> NTAutomationDescribe(MapMarker marker)
        => new() { ["marker"] = Markers.IndexOf(marker), ["text"] = marker.Text, ["focused"] = _markerFocus >= 0 && _markerFocus < _groups.Count && _groups[_markerFocus].Markers.Contains(marker) };
}
