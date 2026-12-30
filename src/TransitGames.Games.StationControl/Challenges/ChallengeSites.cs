using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Geo.Network;
using TransitGames.Geo.Places;

namespace TransitGames.Games.StationControl.Challenges;

/// <summary>A challenge at a real place. The host puts them in the order in which they come into the game.</summary>
/// <param name="StationId">The nearest station of the game.</param>
/// <param name="Target">Only for "warmer, colder": the thing to find; the marker shows the station.</param>
public sealed record ChallengeSite(string CardId, string StationId, GeoPoint Location, string Place, GeoPoint? Target = null);

/// <summary>Kinds of places in the deck.</summary>
public static class ChallengePlaces
{
    /// <summary>At the station itself.</summary>
    public const string Station = "station";

    /// <summary>A station with many lines.</summary>
    public const string Hub = "hub";

    /// <summary>The last station of a line.</summary>
    public const string Terminus = "terminus";

    public static IReadOnlyList<PlaceKind> OnTheMap { get; } =
    [
        new("park", "[\"leisure\"=\"park\"][\"name\"]"),
        new("square", "[\"place\"=\"square\"][\"name\"]"),
        new("bakery", "[\"shop\"=\"bakery\"]"),
        new("zoo", "[\"tourism\"=\"zoo\"]"),
        new("monument", "[\"historic\"=\"monument\"][\"name\"]", "[\"historic\"=\"memorial\"][\"memorial\"=\"statue\"][\"name\"]", "[\"tourism\"=\"artwork\"][\"artwork_type\"=\"sculpture\"][\"name\"]"),
        new("mural", "[\"tourism\"=\"artwork\"][\"artwork_type\"=\"mural\"]"),
        new("bridge", "[\"man_made\"=\"bridge\"]", "[\"bridge\"=\"yes\"][\"highway\"=\"footway\"]"),
        new("viewpoint", "[\"tourism\"=\"viewpoint\"]"),
    ];

    public static bool IsKnown(string kind) => kind is Station or Hub or Terminus || OnTheMap.Any(k => k.Id == kind);
}

/// <summary>Finds a place for every card of the deck, spread over the network.</summary>
public static class ChallengeSiteBuilder
{
    /// <summary>A challenge is at most this far from a station.</summary>
    public const int RadiusMeters = 1000;

    /// <summary>Stations around which places are looked for: enough to choose from, light for the map server.</summary>
    public const int MaxSearchedStations = 60;

    /// <summary>The deck is laid out this many times, at other places, so a long game does not run out of challenges.</summary>
    private const int Rounds = 2;

    /// <summary>Stations to look around: drawn, but no two close to each other while others are left.</summary>
    public static IReadOnlyList<Station> StationsToSearch(IReadOnlyList<Station> stations, Random random) =>
        [.. Spread(stations, MaxSearchedStations, random)];

    /// <param name="searched">The stations <paramref name="places"/> were looked for around.</param>
    public static List<ChallengeSite> Build(
        IReadOnlyList<ChallengeCard> deck, IReadOnlyList<Station> stations, NetworkGraph network,
        IReadOnlyList<Station> searched, IReadOnlyList<NearbyPlace> places, Random random)
    {
        var near = places
            .Select(p => (Place: p, Station: searched.MinBy(s => s.Location.DistanceTo(p.Location))))
            .Where(x => x.Station is not null)
            .GroupBy(x => x.Place.Kind)
            .ToDictionary(g => g.Key, g => g.Select(x => (x.Place, Station: x.Station!)).ToList());
        var hubs = stations.OrderByDescending(s => network.Degree(s.Id)).ThenBy(_ => random.Next()).Take(Math.Max(3, stations.Count / 10)).ToList();
        var ends = stations.Where(s => network.Degree(s.Id) == 1).ToList();
        var used = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new List<ChallengeSite>();
        for (var round = 0; round < Rounds; round++)
        {
            // The rare places choose first, or their stations would be taken by cards that fit anywhere.
            var placed = new List<ChallengeSite>();
            foreach (var card in deck.OrderBy(c => c.Places.Contains(ChallengePlaces.Station) ? 1 : 0).ThenBy(_ => random.Next()))
            {
                if (Place(card) is { } site)
                {
                    placed.Add(site);
                    used[site.StationId] = used.GetValueOrDefault(site.StationId) + 1;
                }
            }

            result.AddRange(Order(placed, deck, random, isFirst: round == 0));
        }

        return result;

        ChallengeSite? Place(ChallengeCard card)
        {
            foreach (var kind in card.Places)
            {
                var options = kind switch
                {
                    ChallengePlaces.Station => stations.Select(s => At(s)),
                    ChallengePlaces.Hub => hubs.Select(s => At(s)),
                    ChallengePlaces.Terminus => ends.Select(s => At(s)),
                    _ => near.GetValueOrDefault(kind, []).Select(x => card.Tool == ChallengeTool.HotCold
                        ? new ChallengeSite(card.Id, x.Station.Id, x.Station.Location, x.Station.Name, x.Place.Location)
                        : new ChallengeSite(card.Id, x.Station.Id, x.Place.Location, x.Place.Name ?? x.Station.Name)),
                };

                // The least used station, of those the one farthest from the challenges already there.
                var candidates = options.OrderBy(_ => random.Next()).Take(40).ToList();
                if (candidates.Count > 0)
                {
                    return candidates
                        .OrderBy(s => used.GetValueOrDefault(s.StationId))
                        .ThenByDescending(s => result.TakeLast(6).Select(r => r.Location.DistanceTo(s.Location)).DefaultIfEmpty(0).Min())
                        .First();
                }
            }

            return null;

            ChallengeSite At(Station s) => new(card.Id, s.Id, s.Location, s.Name);
        }
    }

    /// <summary>The first challenges pay a set reward: multiplying or stealing means nothing before anybody has earned.</summary>
    private static IEnumerable<ChallengeSite> Order(List<ChallengeSite> sites, IReadOnlyList<ChallengeCard> deck, Random random, bool isFirst)
    {
        var kinds = deck.ToDictionary(c => c.Id, c => c.Kind);
        var shuffled = sites.OrderBy(_ => random.Next()).ToList();
        if (!isFirst)
        {
            return shuffled;
        }

        var first = shuffled.Where(s => kinds[s.CardId] == ChallengeKind.Fixed).Take(StationControlSettings.FirstChallenges).ToList();
        return first.Concat(shuffled.Except(first));
    }

    private static List<Station> Spread(IReadOnlyList<Station> stations, int count, Random random)
    {
        var left = stations.OrderBy(_ => random.Next()).ToList();
        if (left.Count <= count)
        {
            return left;
        }

        var chosen = new List<Station> { left[0] };
        var distance = left.Select(s => s.Location.DistanceTo(chosen[0].Location)).ToArray();
        while (chosen.Count < count)
        {
            var farthest = Array.IndexOf(distance, distance.Max());
            chosen.Add(left[farthest]);
            for (var i = 0; i < left.Count; i++)
            {
                distance[i] = Math.Min(distance[i], left[i].Location.DistanceTo(left[farthest].Location));
            }
        }

        return chosen;
    }
}
