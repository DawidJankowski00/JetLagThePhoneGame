using NetTopologySuite.Geometries;
using TransitGames.Core.Geography;
using TransitGames.Geo.Projection;

namespace TransitGames.Games.Tag.Destinations;

/// <summary>Where a player's destination is the nearest one: a runner standing there when time runs out makes that player win.</summary>
public sealed record WinZone(Guid PlayerId, Geometry Wgs84);

/// <summary>
/// The map split between the destinations, for display. Straight lines on a flat projection: over a whole continent
/// the border can be off by a little, so results are always computed from geodesic distances (<see cref="TagScoring"/>).
/// </summary>
public static class WinZones
{
    private const double SamePlaceMeters = 1;

    /// <summary>One zone per player with a destination, inside a circle around all of them; empty for fewer than two.</summary>
    public static IReadOnlyList<WinZone> Compute(IEnumerable<TagPlayer> players)
    {
        var sites = players.Where(p => p.Destination is not null).Select(p => (p.Id, p.Destination!.Location)).ToList();
        if (sites.Count < 2)
        {
            return [];
        }

        var projection = LocalProjection.CenteredOn(new GeoPoint(sites.Average(s => s.Location.Latitude), sites.Average(s => s.Location.Longitude)));
        var points = sites.Select(s => projection.Project(s.Location)).ToList();
        var center = new Coordinate(points.Average(p => p.X), points.Average(p => p.Y));
        var radius = Math.Max(500, points.Max(p => p.Distance(center)) * 1.3);
        var circle = GeometryFactories.Local.CreatePoint(center).Buffer(radius, 24);

        var zones = new List<WinZone>();
        for (var i = 0; i < points.Count; i++)
        {
            Geometry zone = circle;
            for (var j = 0; j < points.Count && !zone.IsEmpty; j++)
            {
                if (j != i && points[i].Distance(points[j]) > SamePlaceMeters)
                {
                    zone = zone.Intersection(CloserTo(points[i], points[j], radius * 4));
                }
            }

            if (zone is Polygon { IsEmpty: false })
            {
                zones.Add(new WinZone(sites[i].Id, projection.Unproject(zone)));
            }
        }

        return zones;
    }

    /// <summary>The half-plane nearer to <paramref name="own"/> than to <paramref name="other"/>, as a large rectangle.</summary>
    private static Polygon CloserTo(Coordinate own, Coordinate other, double size)
    {
        var distance = own.Distance(other);
        var (dx, dy) = ((own.X - other.X) / distance, (own.Y - other.Y) / distance);
        var (mx, my) = ((own.X + other.X) / 2, (own.Y + other.Y) / 2);
        Coordinate Corner(double along, double towards) => new(mx - dy * along + dx * towards, my + dx * along + dy * towards);
        var first = Corner(-size, 0);
        return GeometryFactories.Local.CreatePolygon([first, Corner(size, 0), Corner(size, size), Corner(-size, size), first.Copy()]);
    }
}
