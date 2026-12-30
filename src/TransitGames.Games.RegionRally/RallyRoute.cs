using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Geo.Projection;
using TransitGames.Geo.Regions;

namespace TransitGames.Games.RegionRally;

/// <summary>The last places to get off before a border, on the straight way the phone is going.</summary>
/// <param name="Next">The region behind the border.</param>
/// <param name="LastStop">Null when no known stop lies on the way.</param>
public sealed record BorderAhead(Region? Next, double Meters, Station? LastStop, int StopsLeft);

/// <summary>Everything about the way from the start to the finish.</summary>
public static class RallyRoute
{
    /// <summary>
    /// The two regions with the most others between them; of several such pairs the one farthest apart.
    /// </summary>
    public static (Region Start, Region Finish)? FarthestPair(RegionSet map, IReadOnlyList<Region> regions)
    {
        (Region, Region)? best = null;
        var (steps, distance) = (-1, -1.0);
        foreach (var from in regions)
        {
            foreach (var (id, count) in StepsFrom(map, from.Id))
            {
                var to = map.Get(id)!;
                var apart = from.Center.DistanceTo(to.Center);
                if (count > steps || (count == steps && apart > distance))
                {
                    (best, steps, distance) = ((from, to), count, apart);
                }
            }
        }

        return best;
    }

    /// <summary>The shortest way over borders, both ends included; empty when there is none.</summary>
    public static IReadOnlyList<Region> Between(RegionSet map, string from, string to)
    {
        var steps = StepsFrom(map, to);
        if (!steps.TryGetValue(from, out var left))
        {
            return [];
        }

        var goal = map.Get(to)!.Center;
        var way = new List<Region> { map.Get(from)! };
        while (left-- > 0)
        {
            way.Add(map.Adjacent(way[^1].Id).Where(n => steps.GetValueOrDefault(n.Id, int.MaxValue) == left).MinBy(n => n.Center.DistanceTo(goal))!);
        }

        return way;
    }

    public static Dictionary<string, int> StepsFrom(RegionSet map, string from)
    {
        var steps = new Dictionary<string, int>(StringComparer.Ordinal) { [from] = 0 };
        var queue = new Queue<string>([from]);
        while (queue.TryDequeue(out var here))
        {
            foreach (var next in map.Adjacent(here))
            {
                if (steps.TryAdd(next.Id, steps[here] + 1))
                {
                    queue.Enqueue(next.Id);
                }
            }
        }

        return steps;
    }

    /// <summary>What the cards ask about each region.</summary>
    public static List<RegionTraits> TraitsOf(RegionSet map, IReadOnlyList<Region> regions, IReadOnlyList<Station> stations, TransitModes fastRail)
    {
        var withRail = stations.Where(s => (s.Modes & fastRail) != 0).Select(s => map.Find(s.Location)?.Id).OfType<string>().ToHashSet();
        var middle = regions.Select(r => r.Center.Latitude).Order().ElementAt(regions.Count / 2);
        var outside = NetTopologySuite.Operation.Union.UnaryUnionOp.Union([.. regions.Select(r => map.GeometryOf(r.Id))]).Boundary;

        // Without stations nobody knows; then no region counts as one without fast trains.
        return [.. regions.Select(r => new RegionTraits(r.Id, map.GeometryOf(r.Id).Boundary.Intersection(outside).Length < 1e-4, stations.Count == 0 || withRail.Contains(r.Id), r.Center.Latitude >= middle))];
    }

    /// <summary>The last letter of names nearest to a third of the regions.</summary>
    public static string LetterFor(IReadOnlyList<Region> regions) => regions
        .Where(r => r.Name.Length > 0 && char.IsLetter(r.Name[^1]))
        .GroupBy(r => char.ToLowerInvariant(r.Name[^1]))
        .OrderBy(g => Math.Abs(g.Count() / (double)regions.Count - 1 / 3.0)).ThenBy(g => g.Key)
        .Select(g => g.Key.ToString()).FirstOrDefault() ?? "a";

    /// <summary>
    /// Follows the present direction to the border. Stops count when they lie near that line, within
    /// <paramref name="corridorMeters"/>.
    /// </summary>
    public static BorderAhead? Ahead(RegionSet map, string regionId, GeoPoint before, GeoPoint here, IReadOnlyList<Station> stations, double corridorMeters)
    {
        if (map.Get(regionId) is null || before.DistanceTo(here) < 10 || map.Find(here)?.Id != regionId)
        {
            return null;
        }

        var step = before.DistanceTo(here);
        var (dLat, dLon) = ((here.Latitude - before.Latitude) / step, (here.Longitude - before.Longitude) / step);
        GeoPoint At(double meters) => new(here.Latitude + dLat * meters, here.Longitude + dLon * meters);

        // First in big steps, then halving: exact enough and never misses a border by more than the step.
        const double Step = 200;
        var far = Step;
        while (far < 80_000 && map.Find(At(far))?.Id == regionId)
        {
            far += Step;
        }

        var near = far - Step;
        for (var i = 0; i < 6; i++)
        {
            var middle = (near + far) / 2;
            (near, far) = map.Find(At(middle))?.Id == regionId ? (middle, far) : (near, middle);
        }

        var stops = stations
            .Select(s => (Station: s, Along: Along(s.Location), Aside: Aside(s.Location)))
            .Where(s => s.Along > 0 && s.Along <= near && s.Aside <= corridorMeters && map.Find(s.Station.Location)?.Id == regionId)
            .OrderBy(s => s.Along).ToList();
        return new BorderAhead(map.Find(At(far + 50)), near, stops.Count > 0 ? stops[^1].Station : null, stops.Count);

        double Along(GeoPoint p) => Cross(p).Along;
        double Aside(GeoPoint p) => Math.Abs(Cross(p).Aside);
        (double Along, double Aside) Cross(GeoPoint p)
        {
            var east = Math.Cos(here.Latitude * Math.PI / 180) * 111_320;
            var (x, y) = ((p.Longitude - here.Longitude) * east, (p.Latitude - here.Latitude) * 111_320);
            var (ux, uy) = (dLon * east, dLat * 111_320);
            return (x * ux + y * uy, x * uy - y * ux);
        }
    }
}
