using BruTile.Cache;
using BruTile.Predefined;
using BruTile.Web;
using Mapsui.Layers;
using Mapsui.Nts;
using Mapsui.Styles;
using Mapsui.Tiling.Layers;
using NetTopologySuite.Geometries;
using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Geo;
using TransitGames.Geo.Projection;
using Brush = Mapsui.Styles.Brush;
using Color = Mapsui.Styles.Color;
using Font = Mapsui.Styles.Font;

namespace TransitGames.UI.Maps;

/// <summary>A labelled marker, e.g. another player ("Anna · 2 min").</summary>
/// <param name="Id">Identifies a moving marker between updates (see GameMapView.AnimatePlayers).</param>
/// <param name="LabelMaxResolution">The label is hidden when the map shows more (map units per pixel); null: always visible.</param>
/// <param name="IsSign">Only the label, drawn on the spot like a sign.</param>
public sealed record MapMarker(
    GeoPoint Point, string ColorKey, string? Label = null, double Scale = 0.5, string? Id = null, double? LabelMaxResolution = null, bool IsSign = false);

/// <summary>How a region is painted; told apart without colours too.</summary>
public enum RegionFill
{
    None,
    Hatched,
    Solid,
}

/// <param name="ColorKey">Outline and fill.</param>
public sealed record RegionShape(Geometry Wgs84, string ColorKey, RegionFill Fill, double OutlineWidth = 2);

/// <summary>
/// Shared map layers for all games. Layers are plain Mapsui <see cref="MemoryLayer"/>s; update them with the
/// <c>Set*</c> methods, which convert domain objects (WGS84) to map features.
/// </summary>
public interface IMapLayerProvider
{
    /// <summary>OpenStreetMap tiles with an identifying User-Agent and a persistent tile cache (OSM tile policy).</summary>
    ILayer CreateBaseLayer();

    /// <summary>Polygon layer with the given fill and outline colours (palette keys, see <see cref="MapPalette"/>).</summary>
    /// <param name="fillAlpha">Opacity of the fill, when the palette colour is opaque.</param>
    MemoryLayer CreatePolygonLayer(string name, string fillColorKey, string? outlineColorKey = null, double outlineWidth = 3, double? fillAlpha = null);

    /// <summary>Round markers; features can carry a label (station names...).</summary>
    MemoryLayer CreatePointLayer(string name);

    /// <summary>Polylines (recorded tracks, movement trails).</summary>
    MemoryLayer CreateLineLayer(string name, string colorKey, double width = 4);

    void SetPolygon(MemoryLayer layer, Geometry? wgs84);

    void SetStations(MemoryLayer layer, IEnumerable<Station> stations);

    void SetPoints(MemoryLayer layer, IEnumerable<GeoPoint> points, string colorKey, double scale = 0.45);

    /// <summary>One polyline per list; lists with fewer than two points are skipped.</summary>
    void SetLines(MemoryLayer layer, IEnumerable<IReadOnlyList<GeoPoint>> lines);

    /// <summary>Regions of a game, each painted on its own.</summary>
    void SetRegions(MemoryLayer layer, IEnumerable<RegionShape> regions);

    /// <summary>Markers with their own colour and an always visible label.</summary>
    void SetMarkers(MemoryLayer layer, IEnumerable<MapMarker> markers);
}

public sealed class MapLayerProvider : IMapLayerProvider
{
    /// <summary>Resolution (map units per pixel) below which station names are drawn (≈ zoom 14).</summary>
    private const double LabelMaxResolution = 10;

    private static readonly TimeSpan TileCacheLifetime = TimeSpan.FromDays(14);

    private readonly string _tileCacheDirectory;

    public MapLayerProvider(string tileCacheDirectory) => _tileCacheDirectory = tileCacheDirectory;

    public ILayer CreateBaseLayer()
    {
        var source = new HttpTileSource(
            new GlobalSphericalMercator(),
            "https://tile.openstreetmap.org/{z}/{x}/{y}.png",
            name: "OpenStreetMap",
            persistentCache: new FileCache(_tileCacheDirectory, "png", TileCacheLifetime),
            attribution: new BruTile.Attribution("© OpenStreetMap contributors", "https://www.openstreetmap.org/copyright"),
            configureHttpRequestMessage: r => r.Headers.TryAddWithoutValidation("User-Agent", GeoDefaults.UserAgent));
        return new TileLayer(source) { Name = "osm" };
    }

    public MemoryLayer CreatePolygonLayer(string name, string fillColorKey, string? outlineColorKey = null, double outlineWidth = 3, double? fillAlpha = null) =>
        new(name)
        {
            Style = new VectorStyle
            {
                Fill = new Brush(MapPalette.Get(fillColorKey, fillAlpha)),
                Outline = outlineColorKey is null ? null : new Pen(MapPalette.Get(outlineColorKey), outlineWidth),
                Line = outlineColorKey is null ? null : new Pen(MapPalette.Get(outlineColorKey), outlineWidth),
            },
        };

    public MemoryLayer CreatePointLayer(string name) => new(name) { Style = null };

    public MemoryLayer CreateLineLayer(string name, string colorKey, double width = 4) =>
        new(name) { Style = new VectorStyle { Line = new Pen(MapPalette.Get(colorKey), width) { PenStrokeCap = PenStrokeCap.Round } } };

    public void SetPolygon(MemoryLayer layer, Geometry? wgs84)
    {
        layer.Features = wgs84 is null || wgs84.IsEmpty ? [] : [new GeometryFeature(MapCoordinates.ToWorld(wgs84))];
        layer.DataHasChanged();
    }

    public void SetStations(MemoryLayer layer, IEnumerable<Station> stations)
    {
        var enabled = Marker(MapPalette.Get(MapPalette.Station), 0.45);
        var disabled = Marker(MapPalette.Get(MapPalette.StationExcluded), 0.35);
        layer.Features = stations
            .OrderBy(s => s.IsEnabled) // enabled drawn on top
            .Select(s =>
            {
                var feature = new PointFeature(MapCoordinates.ToWorld(s.Location)) { Data = s };
                feature.Styles.Add(s.IsEnabled ? enabled : disabled);
                feature.Styles.Add(Label(s.Name, s.IsEnabled));
                return feature;
            })
            .ToList();
        layer.DataHasChanged();
    }

    public void SetPoints(MemoryLayer layer, IEnumerable<GeoPoint> points, string colorKey, double scale = 0.45)
    {
        var style = Marker(MapPalette.Get(colorKey), scale);
        layer.Features = points.Select(p =>
        {
            var feature = new PointFeature(MapCoordinates.ToWorld(p));
            feature.Styles.Add(style);
            return feature;
        }).ToList();
        layer.DataHasChanged();
    }

    public void SetLines(MemoryLayer layer, IEnumerable<IReadOnlyList<GeoPoint>> lines)
    {
        layer.Features = lines
            .Where(l => l.Count >= 2)
            .Select(l => new GeometryFeature(MapCoordinates.ToWorld(
                GeometryFactories.Wgs84.CreateLineString(l.Select(p => new Coordinate(p.Longitude, p.Latitude)).ToArray()))))
            .ToList();
        layer.DataHasChanged();
    }

    public void SetRegions(MemoryLayer layer, IEnumerable<RegionShape> regions)
    {
        layer.Features = regions.Select(r =>
        {
            var feature = new GeometryFeature(MapCoordinates.ToWorld(r.Wgs84));
            feature.Styles.Add(new VectorStyle
            {
                Fill = r.Fill switch
                {
                    RegionFill.None => new Brush(MapPalette.Get(r.ColorKey, 0.06)),
                    RegionFill.Hatched => new Brush(MapPalette.Get(r.ColorKey, 0.75)) { FillStyle = FillStyle.ForwardDiagonal },
                    _ => new Brush(MapPalette.Get(r.ColorKey, 0.5)),
                },
                Outline = new Pen(MapPalette.Get(r.ColorKey), r.OutlineWidth),
            });
            return feature;
        }).ToList();
        layer.DataHasChanged();
    }

    public void SetMarkers(MemoryLayer layer, IEnumerable<MapMarker> markers)
    {
        layer.Features = markers.Select(m =>
        {
            var feature = new PointFeature(MapCoordinates.ToWorld(m.Point)) { Data = m };
            if (!m.IsSign)
            {
                feature.Styles.Add(Marker(MapPalette.Get(m.ColorKey), m.Scale));
            }

            if (!string.IsNullOrEmpty(m.Label))
            {
                feature.Styles.Add(new LabelStyle
                {
                    Text = m.Label,
                    Font = new Font { Size = m.IsSign ? 15 : 12, Bold = true },
                    ForeColor = Color.White,
                    BackColor = new Brush(MapPalette.Get(m.ColorKey, m.IsSign ? 1 : 0.85)),
                    Offset = m.IsSign ? new Offset(0, 0) : new Offset(0, -20),
                    MaxVisible = m.LabelMaxResolution ?? double.MaxValue,
                    CollisionDetection = m.LabelMaxResolution is not null,
                    CornerRounding = m.IsSign ? 5 : 0,
                    BorderColor = Color.White,
                    BorderThickness = m.IsSign ? 2 : 0,
                });
            }

            return feature;
        }).ToList();
        layer.DataHasChanged();
    }

    private static SymbolStyle Marker(Color color, double scale) => new()
    {
        SymbolType = SymbolType.Ellipse,
        Fill = new Brush(color),
        Outline = new Pen(Color.White, 2),
        SymbolScale = scale,
    };

    private static LabelStyle Label(string text, bool enabled) => new()
    {
        Text = text,
        MaxVisible = LabelMaxResolution,
        Font = new Font { Size = 12 },
        ForeColor = enabled ? Color.Black : Color.Gray,
        BackColor = new Brush(new Color(255, 255, 255, 200)),
        Offset = new Offset(0, -18),
        CollisionDetection = true,
    };
}
