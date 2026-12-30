using System.Globalization;
using System.Text.Json;
using TransitGames.Core.Games;

namespace TransitGames.Games.StationControl.Challenges;

public enum ChallengeKind
{
    /// <summary>A set number of chips.</summary>
    Fixed,

    /// <summary>The team names a level first: level × rate, nothing below it.</summary>
    CallYourShot,

    /// <summary>A percentage of the team's own chips on top.</summary>
    Multiplier,

    /// <summary>A percentage of the rival's chips.</summary>
    Steal,
}

/// <summary>A part of a challenge played in the app; <see cref="None"/>: the players judge themselves.</summary>
public enum ChallengeTool
{
    None,
    Steps,
    ThreeStops,
    HotCold,
    Code,
    Measure,
    Quiz,
    HeadClock,
    Words,
}

/// <summary>A challenge as written in <c>challenges.json</c>. Rewards are those of <see cref="StationControlPreset.Expedition"/>.</summary>
public sealed record ChallengeCard
{
    public required string Id { get; init; }

    public required ChallengeKind Kind { get; init; }

    /// <summary>Language code → text.</summary>
    public required Dictionary<string, string> Title { get; init; }

    public required Dictionary<string, string> Text { get; init; }

    /// <summary>Fixed: chips. Call your shot: chips per level. Multiplier and steal: percent.</summary>
    public required int Reward { get; init; }

    /// <summary>Kinds of places it can be done at (see <see cref="ChallengePlaces"/>), the best first.</summary>
    public required List<string> Places { get; init; }

    public int? TimeLimitMinutes { get; init; }

    /// <summary>The time belongs to the rules of the challenge and is not shortened in a short game.</summary>
    public bool ExactTime { get; init; }

    public ChallengeTool Tool { get; init; }

    /// <summary>Call your shot: the highest level that can be named.</summary>
    public int? MaxLevel { get; init; }

    /// <summary>Call your shot: what is counted, e.g. "answers".</summary>
    public Dictionary<string, string>? Unit { get; init; }

    public string LocalizedTitle => Pick(Title);

    public string LocalizedText => Pick(Text);

    public string LocalizedUnit => Unit is null ? string.Empty : Pick(Unit);

    private static string Pick(Dictionary<string, string> texts) =>
        texts.TryGetValue(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, out var text) || texts.TryGetValue("en", out text) || texts.TryGetValue("pl", out text)
            ? text
            : string.Empty;
}

public static class ChallengeDeck
{
    private static readonly Lazy<IReadOnlyList<ChallengeCard>> BuiltInCards = new(() =>
    {
        using var stream = typeof(ChallengeDeck).Assembly.GetManifestResourceStream("challenges.json")!;
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    });

    public static IReadOnlyList<ChallengeCard> BuiltIn => BuiltInCards.Value;

    /// <exception cref="JsonException">Not a deck, with the reason.</exception>
    public static IReadOnlyList<ChallengeCard> Parse(string json)
    {
        var cards = JsonSerializer.Deserialize<List<ChallengeCard>>(json, GameJson.Options) ?? [];
        if (cards.Count(c => c.Kind == ChallengeKind.Fixed) < StationControlSettings.FirstChallenges)
        {
            throw new JsonException($"At least {StationControlSettings.FirstChallenges} cards of kind \"fixed\" are needed.");
        }

        foreach (var card in cards)
        {
            var problem = cards.Count(c => c.Id == card.Id) > 1 ? "the id is used twice"
                : card.Reward <= 0 ? "reward must be positive"
                : card.Title.Count == 0 || card.Text.Count == 0 ? "title or text is missing"
                : card.Places.Count == 0 ? "places are missing"
                : card.Places.FirstOrDefault(p => !ChallengePlaces.IsKnown(p)) is { } unknown ? $"unknown place \"{unknown}\""
                : card.Kind == ChallengeKind.CallYourShot && card.MaxLevel is not > 0 ? "maxLevel is missing"
                : card.Kind == ChallengeKind.Steal && card.Reward > 100 ? "more than 100% cannot be stolen"
                : null;
            if (problem is not null)
            {
                throw new JsonException($"{card.Id}: {problem}.");
            }
        }

        return cards;
    }
}
