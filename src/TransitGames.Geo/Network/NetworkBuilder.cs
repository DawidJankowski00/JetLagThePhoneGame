using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Geo.Overpass;
using TransitGames.Geo.Stations;

namespace TransitGames.Geo.Network;

/// <summary>
/// Turns the routes of OpenStreetMap (ordered lists of stops) into links between the stations of a game.
/// </summary>
public static class NetworkBuilder
{
    /// <summary>A stop belongs to a station of the same name this close: long platforms, station nodes at the entrance.</summary>
    private const double SameNameMeters = 700;

    /// <summary>Without a matching name only a station right there counts.</summary>
    private const double AnyNameMeters = 200;

    /// <summary>A direct link is a shortcut when the way with stops is at most this much longer.</summary>
    private const double ShortcutFactor = 1.15;

    public static IReadOnlyList<StationLink> Build(OverpassResponse response, IReadOnlyList<Station> stations)
    {
        var matcher = new StopMatcher(stations);
        var stops = response.Elements
            .Where(e => e.Type is "node" or "way")
            .Select(e => (Key: (e.Type, e.Id), Element: e, Point: PointOf(e)))
            .Where(x => x.Point is not null)
            .DistinctBy(x => x.Key)
            .ToDictionary(x => x.Key, x => (x.Element, Point: x.Point!.Value));

        var links = new Dictionary<(string, string), TransitModes>();
        foreach (var route in response.Elements.Where(e => e.Type == "relation"))
        {
            var mode = ModeOf(route.Tag("route"));
            if (mode == TransitModes.None || route.Members is not { } members)
            {
                continue;
            }

            // Newer routes list a stop and a platform for every call, older ones only one of them.
            var calls = members.Where(m => m.Role.StartsWith("stop", StringComparison.Ordinal) || (m.Type == "node" && m.Role.Length == 0)).ToList();
            if (calls.Count(m => stops.ContainsKey((m.Type, m.Ref))) < 2)
            {
                calls = [.. members.Where(m => m.Role.StartsWith("platform", StringComparison.Ordinal))];
            }

            string? previous = null;
            foreach (var call in calls)
            {
                if (!stops.TryGetValue((call.Type, call.Ref), out var stop) || matcher.Find(stop.Point, OverpassStationParser.StationName(stop.Element), mode) is not { } station)
                {
                    continue; // outside the area, or a station the host switched off: the ride goes on
                }

                if (previous is not null && previous != station.Id)
                {
                    var key = string.CompareOrdinal(previous, station.Id) < 0 ? (previous, station.Id) : (station.Id, previous);
                    links[key] = links.GetValueOrDefault(key) | mode;
                }

                previous = station.Id;
            }
        }

        return RemoveShortcuts(links, stations.ToDictionary(s => s.Id, s => s.Location));
    }

    /// <summary>
    /// An express train makes a link A–D although it runs through B and C. Such a link goes away when the stations in
    /// between are joined by trains of the same kind along nearly the same way; the longest links are checked first.
    /// </summary>
    private static List<StationLink> RemoveShortcuts(Dictionary<(string A, string B), TransitModes> links, Dictionary<string, GeoPoint> points)
    {
        var result = new Dictionary<(string A, string B), TransitModes>();
        foreach (var mode in (TransitModes[])[TransitModes.Rail, TransitModes.Subway, TransitModes.Tram, TransitModes.Bus])
        {
            var edges = links.Where(l => (l.Value & mode) != 0).Select(l => l.Key).ToHashSet();
            var near = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (var (a, b) in edges)
            {
                Of(a).Add(b);
                Of(b).Add(a);
            }

            foreach (var (a, b) in edges.OrderByDescending(e => points[e.A].DistanceTo(points[e.B])).ThenBy(e => e.A, StringComparer.Ordinal).ThenBy(e => e.B, StringComparer.Ordinal))
            {
                near[a].Remove(b);
                near[b].Remove(a);
                if (!IsReachable(a, b, points[a].DistanceTo(points[b]) * ShortcutFactor))
                {
                    near[a].Add(b);
                    near[b].Add(a);
                    result[(a, b)] = result.GetValueOrDefault((a, b)) | mode;
                }
            }

            HashSet<string> Of(string id) => near.TryGetValue(id, out var set) ? set : near[id] = new HashSet<string>(StringComparer.Ordinal);

            bool IsReachable(string from, string to, double limit)
            {
                var best = new Dictionary<string, double>(StringComparer.Ordinal) { [from] = 0 };
                var queue = new PriorityQueue<string, double>();
                queue.Enqueue(from, 0);
                while (queue.TryDequeue(out var id, out var length))
                {
                    if (id == to)
                    {
                        return true;
                    }

                    if (length > best[id])
                    {
                        continue;
                    }

                    foreach (var next in near[id])
                    {
                        var total = length + points[id].DistanceTo(points[next]);
                        if (total + points[next].DistanceTo(points[to]) <= limit && total < best.GetValueOrDefault(next, double.MaxValue))
                        {
                            best[next] = total;
                            queue.Enqueue(next, total);
                        }
                    }
                }

                return false;
            }
        }

        return [.. result.OrderBy(l => l.Key.A, StringComparer.Ordinal).ThenBy(l => l.Key.B, StringComparer.Ordinal).Select(l => new StationLink(l.Key.A, l.Key.B, l.Value))];
    }

    private static TransitModes ModeOf(string? route) => route switch
    {
        "train" or "light_rail" or "railway" => TransitModes.Rail,
        "subway" or "monorail" => TransitModes.Subway,
        "tram" => TransitModes.Tram,
        "bus" or "trolleybus" => TransitModes.Bus,
        _ => TransitModes.None,
    };

    private static GeoPoint? PointOf(OverpassElement e) =>
        e.Lat is { } lat && e.Lon is { } lon ? new GeoPoint(lat, lon)
        : e.Center is { } c ? new GeoPoint(c.Lat, c.Lon)
        : null;

    private sealed class StopMatcher(IReadOnlyList<Station> stations)
    {
        private readonly List<(Station Station, string Name)> _stations = [.. stations.Select(s => (s, StationDeduplicator.NormalizeName(s.Name)))];

        public Station? Find(GeoPoint point, string? name, TransitModes mode)
        {
            var wanted = name is null ? null : StationDeduplicator.NormalizeName(name);
            Station? best = null;
            var bestDistance = double.MaxValue;
            foreach (var (station, stationName) in _stations)
            {
                if (Math.Abs(station.Location.Latitude - point.Latitude) * 111_000 > SameNameMeters)
                {
                    continue;
                }

                var distance = station.Location.DistanceTo(point);
                var sameName = wanted == stationName;
                var fits = station.Modes == TransitModes.None || (station.Modes & mode) != 0;
                if (distance > (sameName ? SameNameMeters : fits ? AnyNameMeters : 0))
                {
                    continue;
                }

                // The same name wins over a nearer station.
                var rank = distance + (sameName ? 0 : SameNameMeters);
                if (rank < bestDistance)
                {
                    (best, bestDistance) = (station, rank);
                }
            }

            return best;
        }
    }
}
