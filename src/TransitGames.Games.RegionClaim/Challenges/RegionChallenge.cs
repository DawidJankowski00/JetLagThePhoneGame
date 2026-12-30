using System.Text.Json;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Geo.Places;
using TransitGames.Geo.Regions;

namespace TransitGames.Games.RegionClaim.Challenges;

/// <summary>A part of a challenge done in the app; <see cref="None"/>: the players judge themselves.</summary>
public enum RegionTool
{
    None,

    /// <summary>Shows what was drawn for this team from the lists of the card.</summary>
    Draw,

    /// <summary>Adds up three kinds of points to a hundred against the clock.</summary>
    Hundred,

    /// <summary>Hides the time and asks for it afterwards.</summary>
    NoClock,

    /// <summary>Leads to points on the map and checks them with GPS.</summary>
    Points,

    /// <summary>Checks with GPS that the phone is at the border of two regions.</summary>
    Border,
}

/// <summary>A challenge as written in <c>region-challenges.json</c>.</summary>
public sealed record RegionChallenge
{
    public required string Id { get; init; }

    public required Dictionary<string, string> Title { get; init; }

    public required Dictionary<string, string> Text { get; init; }

    /// <summary>What the region has to have: a kind of <see cref="RegionPlaces"/>, or "kind:2" for at least two.</summary>
    public List<string> Needs { get; init; } = [];

    /// <summary>Only in regions up to this size, for challenges done on foot across them.</summary>
    public double? MaxKm2 { get; init; }

    public int? TimeLimitMinutes { get; init; }

    /// <summary>The time belongs to the rules and is not shortened in a short game.</summary>
    public bool ExactTime { get; init; }

    /// <summary>The clock runs from the moment the challenge is opened; otherwise the team starts it.</summary>
    public bool ClockOnOpen { get; init; }

    /// <summary>When the clock starts, e.g. "when you enter the shop".</summary>
    public Dictionary<string, string>? ClockFrom { get; init; }

    public RegionTool Tool { get; init; }

    /// <summary><see cref="RegionTool.Draw"/>: one entry is drawn from every list.</summary>
    public List<DrawList>? Lists { get; init; }

    public string LocalizedTitle => CardText.Pick(Title);

    public string LocalizedBody => CardText.Pick(Text);

    public string LocalizedClockFrom => CardText.Pick(ClockFrom);
}

/// <param name="Count">How many different entries are drawn.</param>
public sealed record DrawList(Dictionary<string, string> Name, Dictionary<string, List<string>> Entries, int Count = 1);

/// <summary>Kinds of places challenges ask for.</summary>
public static class RegionPlaces
{
    /// <summary>Trains and trams: their stops are known well enough to name the outermost ones.</summary>
    public const string RailStop = "railstop";

    /// <summary>The one kind even a large region may lack.</summary>
    public const string Underpass = "underpass";

    public static IReadOnlyList<PlaceKind> All { get; } =
    [
        new(RailStop, "[\"railway\"=\"tram_stop\"][\"name\"]", "[\"railway\"=\"station\"][\"name\"]", "[\"railway\"=\"halt\"][\"name\"]"),
        new("shop", "[\"shop\"=\"supermarket\"]", "[\"shop\"=\"convenience\"]"),
        new("bigshop", "[\"shop\"=\"supermarket\"]", "[\"shop\"=\"mall\"]", "[\"shop\"=\"doityourself\"]"),
        new("florist", "[\"shop\"=\"florist\"]"),
        new("park", "[\"leisure\"=\"park\"][\"name\"]"),
        new("heritage", "[\"historic\"=\"castle\"][\"name\"]", "[\"historic\"=\"manor\"][\"name\"]", "[\"historic\"=\"monument\"][\"name\"]", "[\"historic\"=\"church\"][\"name\"]", "[\"historic\"=\"building\"][\"name\"]"),
        new(Underpass, "[\"highway\"=\"footway\"][\"tunnel\"=\"yes\"]"),
        new("plaque", "[\"memorial\"=\"plaque\"]", "[\"historic\"=\"memorial\"][\"name\"]", "[\"tourism\"=\"information\"][\"information\"=\"board\"]"),
        new("library", "[\"amenity\"=\"library\"]"),
    ];

    public static (string Kind, int Count) Parse(string need)
    {
        var parts = need.Split(':');
        return (parts[0], parts.Length > 1 && int.TryParse(parts[1], out var count) ? count : 1);
    }
}

public static class RegionDeck
{
    private static readonly Lazy<IReadOnlyList<RegionChallenge>> BuiltInCards = new(() =>
    {
        using var reader = new StreamReader(typeof(RegionDeck).Assembly.GetManifestResourceStream("region-challenges.json")!);
        return Parse(reader.ReadToEnd());
    });

    public static IReadOnlyList<RegionChallenge> BuiltIn => BuiltInCards.Value;

    /// <exception cref="JsonException">Not a deck, with the reason.</exception>
    public static IReadOnlyList<RegionChallenge> Parse(string json)
    {
        var cards = JsonSerializer.Deserialize<List<RegionChallenge>>(json, GameJson.Options) ?? [];
        if (!cards.Any(c => c.Needs.Count == 0 && c.MaxKm2 is null))
        {
            throw new JsonException("At least one card must fit any region (no \"needs\", no \"maxKm2\").");
        }

        foreach (var card in cards)
        {
            var problem = cards.Count(c => c.Id == card.Id) > 1 ? "the id is used twice"
                : card.Title.Count == 0 || card.Text.Count == 0 ? "title or text is missing"
                : card.Needs.FirstOrDefault(n => RegionPlaces.All.All(p => p.Id != RegionPlaces.Parse(n).Kind)) is { } unknown ? $"unknown place \"{unknown}\""
                : card.Tool == RegionTool.Draw && card.Lists is not { Count: > 0 } ? "lists are missing"
                : null;
            if (problem is not null)
            {
                throw new JsonException($"{card.Id}: {problem}.");
            }
        }

        return cards;
    }
}

/// <summary>The sealed challenge of a region.</summary>
/// <param name="Points">Points to reach, for <see cref="RegionTool.Points"/>.</param>
public sealed record RegionAssignment(string RegionId, string CardId, List<NamedPoint>? Points = null);

public sealed record NamedPoint(string Name, GeoPoint Location);

public static class RegionAssigner
{
    /// <summary>
    /// Gives every region a card it has the places for. A card comes again only when no other fits.
    /// </summary>
    /// <param name="places">Places by region; null: the regions are so large that they have nearly everything.</param>
    public static List<RegionAssignment> Assign(
        IReadOnlyList<Region> regions, IReadOnlyList<RegionChallenge> deck, IReadOnlyDictionary<string, IReadOnlyList<NearbyPlace>>? places, Random random)
    {
        var fitting = regions.ToDictionary(r => r.Id, r => deck.Where(c => Fits(c, r, places?.GetValueOrDefault(r.Id) ?? (places is null ? null : []))).ToList());
        var used = deck.ToDictionary(c => c.Id, _ => 0);
        var result = new List<RegionAssignment>();

        // The region with the smallest choice first, and rare cards before those that fit anywhere.
        foreach (var region in regions.OrderBy(r => fitting[r.Id].Count).ThenBy(_ => random.Next()))
        {
            var card = fitting[region.Id].OrderBy(c => used[c.Id]).ThenBy(c => random.Next(3) == 0 ? 0 : fitting.Values.Count(f => f.Contains(c))).ThenBy(_ => random.Next()).First();
            used[card.Id]++;
            result.Add(new RegionAssignment(region.Id, card.Id, PointsFor(card, region, places?.GetValueOrDefault(region.Id) ?? [])));
        }

        return result;
    }

    private static bool Fits(RegionChallenge card, Region region, IReadOnlyList<NearbyPlace>? places) =>
        (card.MaxKm2 is not { } most || region.AreaKm2 <= most)
        && (places is null
            ? card.Needs.All(n => RegionPlaces.Parse(n).Kind != RegionPlaces.Underpass)
            : card.Needs.Select(RegionPlaces.Parse).All(n => places.Count(p => p.Kind == n.Kind) >= n.Count));

    /// <summary>The middle of the region, or its outermost stops when the card asks for stops.</summary>
    private static List<NamedPoint>? PointsFor(RegionChallenge card, Region region, IReadOnlyList<NearbyPlace> places)
    {
        if (card.Tool != RegionTool.Points)
        {
            return null;
        }

        var stops = places.Where(p => p.Kind == RegionPlaces.RailStop).OrderByDescending(p => p.Location.Latitude).ToList();
        return card.Needs.Any(n => RegionPlaces.Parse(n).Kind == RegionPlaces.RailStop) && stops.Count >= 2
            ? [new(WithoutPlatform(stops[0].Name!), stops[0].Location), new(WithoutPlatform(stops[^1].Name!), stops[^1].Location)]
            : [new(region.Name, region.Center)];
    }

    /// <summary>"Park Olszyna 04" is a platform of the stop "Park Olszyna".</summary>
    private static string WithoutPlatform(string name) =>
        name.Length > 3 && name[^3] == ' ' && char.IsDigit(name[^2]) && char.IsDigit(name[^1]) ? name[..^3] : name;
}
