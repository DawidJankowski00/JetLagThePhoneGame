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

    private readonly Dictionary<string, (Region Region, Geometry Geometry, IPreparedGeometry Prepared)> _regions;
    private readonly Dictionary<string, IReadOnlyList<Region>> _neighbours = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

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
