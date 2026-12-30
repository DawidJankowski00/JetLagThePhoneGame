using TransitGames.Core.Geography;
using TransitGames.Core.Stations;

namespace TransitGames.Geo.Network;

/// <summary>The cheapest way between two stations; <paramref name="Stations"/> starts with the first one.</summary>
public sealed record NetworkPath(IReadOnlyList<Station> Stations, int Cost, double Meters);

/// <summary>The stations of a game with the links between them, and walks between stations next to each other.</summary>
public sealed class NetworkGraph
{
    /// <summary>Changing between two stations this close on foot does not pass any other station.</summary>
    public const double WalkMeters = 300;

    private static readonly IReadOnlyList<Edge> NoEdges = [];

    private readonly Dictionary<string, Station> _stations;
    private readonly Dictionary<string, List<Edge>> _edges = new(StringComparer.Ordinal);

    public NetworkGraph(IEnumerable<Station> stations, IEnumerable<StationLink> links)
    {
        _stations = stations.ToDictionary(s => s.Id, StringComparer.Ordinal);
        Links = [.. links.Where(l => l.A != l.B && _stations.ContainsKey(l.A) && _stations.ContainsKey(l.B))];
        foreach (var link in Links)
        {
            Connect(link.A, link.B, isWalk: false);
        }

        if (Links.Count == 0)
        {
            return;
        }

        // Sorted by latitude, so only a narrow band has to be compared.
        var sorted = _stations.Values.OrderBy(s => s.Location.Latitude).ToList();
        for (var i = 0; i < sorted.Count; i++)
        {
            for (var j = i + 1; j < sorted.Count && (sorted[j].Location.Latitude - sorted[i].Location.Latitude) * 111_000 <= WalkMeters; j++)
            {
                if (sorted[i].Location.DistanceTo(sorted[j].Location) <= WalkMeters)
                {
                    Connect(sorted[i].Id, sorted[j].Id, isWalk: true);
                }
            }
        }
    }

    public IReadOnlyList<StationLink> Links { get; }

    /// <summary>False when nothing is known about the lines: the game then works on bare stations.</summary>
    public bool HasLinks => Links.Count > 0;

    /// <summary>Next stations on the lines of this one.</summary>
    public IReadOnlyList<Station> Neighbours(string stationId) =>
        [.. EdgesOf(stationId).Where(e => !e.IsWalk).Select(e => _stations[e.To]).OrderBy(s => s.Name, StringComparer.CurrentCulture)];

    /// <summary>Lines ends have one neighbour, big interchanges many.</summary>
    public int Degree(string stationId) => EdgesOf(stationId).Count(e => !e.IsWalk);

    /// <summary>
    /// The way with the lowest sum of <paramref name="cost"/> over all stations on it except the first; of equally cheap
    /// ones the shortest. Null when there is none.
    /// </summary>
    public NetworkPath? Cheapest(string from, string to, Func<Station, int> cost)
    {
        if (!_stations.ContainsKey(from) || !_stations.ContainsKey(to))
        {
            return null;
        }

        var best = new Dictionary<string, (int Cost, double Meters, string? Previous)>(StringComparer.Ordinal) { [from] = (0, 0, null) };
        var done = new HashSet<string>(StringComparer.Ordinal);
        var queue = new PriorityQueue<string, (int, double)>();
        queue.Enqueue(from, (0, 0));
        while (queue.TryDequeue(out var id, out _))
        {
            if (!done.Add(id))
            {
                continue;
            }

            var here = best[id];
            if (id == to)
            {
                var path = new List<Station>();
                for (var step = id; step is not null; step = best[step].Previous)
                {
                    path.Add(_stations[step]);
                }

                path.Reverse();
                return new NetworkPath(path, here.Cost, here.Meters);
            }

            foreach (var edge in EdgesOf(id))
            {
                var next = (Cost: here.Cost + cost(_stations[edge.To]), Meters: here.Meters + edge.Meters);
                if (!best.TryGetValue(edge.To, out var known) || next.Cost < known.Cost || (next.Cost == known.Cost && next.Meters < known.Meters))
                {
                    best[edge.To] = (next.Cost, next.Meters, id);
                    queue.Enqueue(edge.To, next);
                }
            }
        }

        return null;
    }

    private IReadOnlyList<Edge> EdgesOf(string id) => _edges.TryGetValue(id, out var edges) ? edges : NoEdges;

    private void Connect(string a, string b, bool isWalk)
    {
        var meters = _stations[a].Location.DistanceTo(_stations[b].Location);
        Add(a, b);
        Add(b, a);

        void Add(string from, string to)
        {
            if (!_edges.TryGetValue(from, out var list))
            {
                _edges[from] = list = [];
            }

            if (list.All(e => e.To != to))
            {
                list.Add(new Edge(to, meters, isWalk));
            }
        }
    }

    private sealed record Edge(string To, double Meters, bool IsWalk);
}
