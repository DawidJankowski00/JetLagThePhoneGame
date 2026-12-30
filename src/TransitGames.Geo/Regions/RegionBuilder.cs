using System.Globalization;
using System.Text.Json;
using NetTopologySuite.Coverage;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Utilities;
using NetTopologySuite.Precision;
using SQLite;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Core.Persistence;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Overpass;
using TransitGames.Geo.Projection;

namespace TransitGames.Geo.Regions;

/// <summary>Turns outlines from any source into regions, and divides an area into equal fields.</summary>
public static class RegionBuilder
{
    /// <summary>
    /// Simplified all together, so neighbours keep one common border without gaps. The tolerance follows the size of
    /// the whole: a border of a county needs less detail than one of a district.
    /// </summary>
    public static IReadOnlyList<Region> Build(IReadOnlyList<(string Id, string Name, Geometry Wgs84)> outlines, LocalProjection projection)
    {
        if (outlines.Count == 0)
        {
            return [];
        }

        var local = outlines.Select(o => projection.Project(o.Wgs84)).ToArray();
        var tolerance = Math.Clamp(Math.Sqrt(local.Sum(g => g.Area)) / 1500, 10, 250);
        var simplified = CoverageSimplifier.Simplify(local, tolerance);
        return Finish(outlines.Select((o, i) => (o.Id, o.Name, simplified[i].IsEmpty ? o.Wgs84 : projection.Unproject(simplified[i]))));
    }

    /// <summary>Square fields of the same size covering the area; slivers at its edge are left out.</summary>
    public static IReadOnlyList<Region> Grid(GameArea area, int count)
    {
        var bounds = area.LocalGeometry.EnvelopeInternal;
        var side = Math.Sqrt(area.LocalGeometry.Area / Math.Max(1, count));
        var fields = new List<(string, string, Geometry)>();
        var rows = (int)Math.Ceiling(bounds.Height / side);
        var columns = (int)Math.Ceiling(bounds.Width / side);
        var (left, top) = (bounds.Centre.X - columns * side / 2, bounds.Centre.Y + rows * side / 2);
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                var square = GeometryFactories.Local.ToGeometry(new Envelope(left + column * side, left + (column + 1) * side, top - (row + 1) * side, top - row * side));
                var field = square.Intersection(area.LocalGeometry);
                if (field.Area >= square.Area * 0.4)
                {
                    var name = $"{Letters(row)}{column + 1}";
                    fields.Add(($"grid/{name}", name, area.Projection.Unproject(PolygonsOf(field))));
                }
            }
        }

        return Finish(fields);
    }

    /// <summary>Every polygon feature of a GeoJSON file; the name is its attribute "name".</summary>
    /// <exception cref="GeoJsonFormatException">Not GeoJSON, or without polygons.</exception>
    public static IReadOnlyList<Region> FromGeoJson(string geoJson)
    {
        var outlines = GeoJson.ReadFeatures(geoJson)
            .Where(f => f.Geometry is Polygon or MultiPolygon && !f.Geometry.IsEmpty)
            .Select((f, i) => ($"file/{i}", f.Attributes?.GetOptionalValue("name")?.ToString() is { Length: > 0 } name ? name : (i + 1).ToString(CultureInfo.InvariantCulture), GeometryFixer.Fix(f.Geometry)))
            .ToList();
        return outlines.Count == 0 ? throw new GeoJsonFormatException("The GeoJSON does not contain any polygon.") : Finish(outlines);
    }

    /// <summary>An area made of regions, for the map and the saved game.</summary>
    public static GameArea AreaOf(string name, IReadOnlyList<Region> regions) =>
        GameArea.Create(name, PolygonsOf(GeometryFactories.Wgs84.BuildGeometry(regions.Select(r => GeoJson.ReadPolygonal(r.GeoJson)).ToList()).Union()), GameAreaSource.OsmBoundary);

    private static List<Region> Finish(IEnumerable<(string Id, string Name, Geometry Wgs84)> outlines)
    {
        // Five decimals are about a metre; rounding moves a shared corner to the same place on both sides.
        var reducer = new GeometryPrecisionReducer(new PrecisionModel(100_000)) { Pointwise = true };
        var regions = new List<Region>();
        foreach (var (id, name, outline) in outlines)
        {
            var rounded = PolygonsOf(GeometryFixer.Fix(reducer.Reduce(outline)));
            if (rounded.IsEmpty)
            {
                continue;
            }

            var inside = rounded.Centroid is { } centroid && rounded.Covers(centroid) ? centroid : rounded.InteriorPoint;
            regions.Add(new Region(id, name, GeoJson.Write(rounded), Math.Round(SphericalArea.Km2(rounded), 2), new GeoPoint(Math.Round(inside.Y, 5), Math.Round(inside.X, 5))));
        }

        // Two with one name could not be told apart in the log.
        return
        [
            .. regions.GroupBy(r => r.Name).SelectMany(g => g.Count() == 1 ? g.AsEnumerable() : g.Select((r, i) => r with { Name = $"{r.Name} ({i + 1})" }))
                .OrderBy(r => r.Name, StringComparer.CurrentCulture),
        ];
    }

    private static Geometry PolygonsOf(Geometry geometry) => geometry is Polygon or MultiPolygon
        ? geometry
        : geometry.Factory.BuildGeometry(PolygonExtracter.GetPolygons(geometry));

    private static string Letters(int row) => row < 26 ? ((char)('A' + row)).ToString() : Letters(row / 26 - 1) + (char)('A' + row % 26);
}

/// <summary>A level of administrative division with how many of its units lie in the area.</summary>
public sealed record RegionLevel(int AdminLevel, IReadOnlyList<long> Relations)
{
    public int Count => Relations.Count;
}

/// <summary>Administrative divisions from OpenStreetMap, kept on the phone once downloaded.</summary>
public sealed class RegionService(IOverpassClient overpass, AppDatabase? database = null)
{
    /// <summary>Above this only counties and voivodeships are offered: municipalities would be thousands.</summary>
    private const double SmallAreaKm2 = 2500;

    /// <summary>Outlines asked for at once; a county alone is some 200 KB.</summary>
    private const int ChunkSize = 15;

    /// <summary>Levels that divide the area into at least three parts; a unit counts when its middle lies in the area.</summary>
    /// <exception cref="OverpassException">No Overpass server answered.</exception>
    public Task<IReadOnlyList<RegionLevel>> FindLevelsAsync(GameArea area, CancellationToken cancellationToken = default) =>
        CachedAsync($"{area.Key}|levels", () => FindLevelsOnlineAsync(area, cancellationToken));

    /// <exception cref="OverpassException">No Overpass server answered.</exception>
    public Task<IReadOnlyList<Region>> DownloadAsync(GameArea area, RegionLevel level, CancellationToken cancellationToken = default) =>
        CachedAsync($"{area.Key}|{level.AdminLevel}", () => DownloadOnlineAsync(area, level, cancellationToken));

    private async Task<IReadOnlyList<T>> CachedAsync<T>(string key, Func<Task<IReadOnlyList<T>>> download)
    {
        if (database is null)
        {
            return await download().ConfigureAwait(false);
        }

        var db = await database.GetAsync<RegionSetRow>().ConfigureAwait(false);
        if (await db.FindAsync<RegionSetRow>(key).ConfigureAwait(false) is { } row && JsonSerializer.Deserialize<List<T>>(row.Json, GameJson.Options) is { Count: > 0 } kept)
        {
            return kept;
        }

        var fresh = await download().ConfigureAwait(false);
        if (fresh.Count > 0)
        {
            await db.InsertOrReplaceAsync(new RegionSetRow { Key = key, Json = JsonSerializer.Serialize(fresh, GameJson.Options) }).ConfigureAwait(false);
        }

        return fresh;
    }

    private async Task<IReadOnlyList<RegionLevel>> FindLevelsOnlineAsync(GameArea area, CancellationToken cancellationToken)
    {
        var levels = area.AreaSquareKilometers <= SmallAreaKm2 ? "8|9|10|11" : area.AreaSquareKilometers <= SmallAreaKm2 * 4 ? "6|7|8" : "4|6";
        var response = await overpass.QueryAsync(
            $"[out:json][timeout:60];\nrel[\"boundary\"=\"administrative\"][\"admin_level\"~\"^({levels})$\"][\"name\"]({Box(area)});\nout tags center;", cancellationToken).ConfigureAwait(false);
        return
        [
            .. response.Elements
                .Where(e => e.Type == "relation" && e.Center is { } c && area.Contains(new GeoPoint(c.Lat, c.Lon)))
                .GroupBy(e => int.Parse(e.Tag("admin_level")!, CultureInfo.InvariantCulture), e => e.Id)
                .Select(g => new RegionLevel(g.Key, [.. g.Distinct()]))
                .Where(l => l.Count >= 3)
                .OrderBy(l => l.AdminLevel),
        ];
    }

    private async Task<IReadOnlyList<Region>> DownloadOnlineAsync(GameArea area, RegionLevel level, CancellationToken cancellationToken)
    {
        var outlines = new List<(string, string, Geometry)>();
        foreach (var chunk in level.Relations.Chunk(ChunkSize))
        {
            var response = await overpass.QueryAsync($"[out:json][timeout:90];\nrel(id:{string.Join(',', chunk)});\nout geom;", cancellationToken).ConfigureAwait(false);
            foreach (var relation in response.Elements.Where(e => e.Type == "relation"))
            {
                try
                {
                    outlines.Add(($"relation/{relation.Id}", relation.Tag("name") ?? relation.Id.ToString(CultureInfo.InvariantCulture), OverpassBoundaryParser.ParseGeometry(response, relation.Id)));
                }
                catch (OverpassException)
                {
                    // An outline with a gap: the host sees that this region is missing.
                }
            }
        }

        return await Task.Run(() => RegionBuilder.Build(outlines, area.Projection), cancellationToken).ConfigureAwait(false);
    }

    [Table("regions")]
    internal sealed class RegionSetRow
    {
        [PrimaryKey]
        public string Key { get; set; } = string.Empty;

        public string Json { get; set; } = string.Empty;
    }

    private static string Box(GameArea area) => string.Create(CultureInfo.InvariantCulture,
        $"{area.Bounds.SouthWest.Latitude:F6},{area.Bounds.SouthWest.Longitude:F6},{area.Bounds.NorthEast.Latitude:F6},{area.Bounds.NorthEast.Longitude:F6}");
}
