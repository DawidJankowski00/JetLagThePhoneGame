using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Prepared;
using NetTopologySuite.Operation.Distance;
using TransitGames.Core.Geography;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Projection;

namespace TransitGames.Geo.Regions;

/// <summary>A part of a game area: a district, a county, a country, a field of a grid.</summary>
/// <param name="GeoJson">Polygon or MultiPolygon in WGS84; neighbours share their border exactly.</param>
/// <param name="Center">A point inside, near the middle.</param>
public sealed record Region(string Id, string Name, string GeoJson, double AreaKm2, GeoPoint Center);

/// <summary>The regions of a game with their geometry parsed: which one is here, and which ones border on each other.</summary>
public sealed class RegionSet
{
    /// <summary>Borders this close touch, also when the source did not share them exactly.</summary>
    private const double TouchMeters = 60;

    /// <summary>Some 150 metres, in degrees.</summary>
    private const double LeastBorder = 0.0015;

    private readonly Dictionary<string, (Region Region, Geometry Geometry, IPreparedGeometry Prepared)> _regions;
    private readonly Dictionary<string, IReadOnlyList<Region>> _neighbours = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<Region>> _adjacent = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private Dictionary<string, Dictionary<string, double>>? _shared;

    public RegionSet(IEnumerable<Region> regions) => _regions = regions
        .Select(r => (Region: r, Geometry: Areas.GeoJson.ReadPolygonal(r.GeoJson)))
        .ToDictionary(x => x.Region.Id, x => (x.Region, x.Geometry, PreparedGeometryFactory.Prepare(x.Geometry)), StringComparer.Ordinal);

    public Region? Get(string id) => _regions.TryGetValue(id, out var found) ? found.Region : null;

    /// <summary>In WGS84 (X = lon, Y = lat).</summary>
    public Geometry GeometryOf(string id) => _regions[id].Geometry;

    /// <summary>The region at the point; null outside all of them, or when the border is nearer than <paramref name="marginMeters"/>.</summary>
    public Region? Find(GeoPoint point, double marginMeters = 0)
    {
        var at = GeometryFactories.Wgs84.CreatePoint(new Coordinate(point.Longitude, point.Latitude));
        foreach (var (region, geometry, prepared) in _regions.Values)
        {
            if (prepared.Covers(at))
            {
                return marginMeters <= 0 || MetersTo(geometry.Boundary, at) >= marginMeters ? region : null;
            }
        }

        return null;
    }

    /// <summary>Metres from the point to the nearest border of the region.</summary>
    public double DistanceToBorder(string id, GeoPoint point) =>
        MetersTo(GeometryOf(id).Boundary, GeometryFactories.Wgs84.CreatePoint(new Coordinate(point.Longitude, point.Latitude)));

    public IReadOnlyList<Region> Neighbours(string id)
    {
        lock (_gate)
        {
            if (!_neighbours.TryGetValue(id, out var found))
            {
                var own = GeometryOf(id);
                var near = own.EnvelopeInternal.Copy();
                near.ExpandBy(0.002);
                _neighbours[id] = found =
                [
                    .. _regions.Values
                        .Where(r => r.Region.Id != id && near.Intersects(r.Geometry.EnvelopeInternal) && MetersTo(r.Geometry, own) <= TouchMeters)
                        .Select(r => r.Region)
                        .OrderBy(r => r.Name, StringComparer.CurrentCulture),
                ];
            }

            return found;
        }
    }

    /// <summary>
    /// Neighbours with a border one can cross; those that only meet in a corner are left out. Regions of one set share their
    /// borders point by point, which is quick to compare; only a region without any such border is measured.
    /// </summary>
    public IReadOnlyList<Region> Adjacent(string id)
    {
        lock (_gate)
        {
            _shared ??= FindSharedBorders();
            if (!_adjacent.TryGetValue(id, out var found))
            {
                var across = _shared.GetValueOrDefault(id);
                _adjacent[id] = found = across is null
                    ? Neighbours(id)
                    : [.. across.Where(a => a.Value > LeastBorder).Select(a => _regions[a.Key].Region).OrderBy(r => r.Name, StringComparer.CurrentCulture)];
            }

            return found;
        }
    }

    /// <summary>Region → the ones across its border with the length of it in degrees.</summary>
    private Dictionary<string, Dictionary<string, double>> FindSharedBorders()
    {
        var edges = new Dictionary<(long, long, long, long), string>();
        var shared = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
        foreach (var (id, (_, geometry, _)) in _regions)
        {
            var boundary = geometry.Boundary;
            for (var part = 0; part < boundary.NumGeometries; part++)
            {
                var points = boundary.GetGeometryN(part).Coordinates;
                for (var i = 1; i < points.Length; i++)
                {
                    var (a, b) = (Key(points[i - 1]), Key(points[i]));
                    var edge = a.CompareTo(b) < 0 ? (a.Item1, a.Item2, b.Item1, b.Item2) : (b.Item1, b.Item2, a.Item1, a.Item2);
                    if (!edges.TryAdd(edge, id) && edges[edge] is var other && other != id)
                    {
                        Add(id, other, points[i - 1].Distance(points[i]));
                        Add(other, id, points[i - 1].Distance(points[i]));
                    }
                }
            }
        }

        return shared;

        static (long, long) Key(Coordinate c) => ((long)Math.Round(c.X * 1e6), (long)Math.Round(c.Y * 1e6));

        void Add(string from, string to, double length)
        {
            var across = shared.TryGetValue(from, out var known) ? known : shared[from] = new(StringComparer.Ordinal);
            across[to] = across.GetValueOrDefault(to) + length;
        }
    }

    private static double MetersTo(Geometry a, Geometry b)
    {
        var points = DistanceOp.NearestPoints(a, b);
        return new GeoPoint(points[0].Y, points[0].X).DistanceTo(new GeoPoint(points[1].Y, points[1].X));
    }
}

/// <summary>Area on the sphere: right for a district as well as for a country.</summary>
public static class SphericalArea
{
    private const double EarthRadiusKm = 6371.0088;

    public static double Km2(Geometry wgs84)
    {
        var total = 0.0;
        for (var i = 0; i < wgs84.NumGeometries; i++)
        {
            if (wgs84.GetGeometryN(i) is Polygon polygon)
            {
                total += Ring(polygon.ExteriorRing) - polygon.InteriorRings.Sum(Ring);
            }
        }

        return total;
    }

    private static double Ring(LineString ring)
    {
        var points = ring.Coordinates;
        var sum = 0.0;
        for (var i = 0; i < points.Length - 1; i++)
        {
            sum += Radians(points[i + 1].X - points[i].X) * (2 + Math.Sin(Radians(points[i].Y)) + Math.Sin(Radians(points[i + 1].Y)));
        }

        return Math.Abs(sum) * EarthRadiusKm * EarthRadiusKm / 2;
    }

    private static double Radians(double degrees) => degrees * Math.PI / 180;
}
