using System.Text.Json;
using System.Text.Json.Serialization;
using TransitGames.Core.Games;

namespace TransitGames.Games.RegionRally.Challenges;

/// <summary>A part of a challenge done in the app; <see cref="None"/>: the players judge themselves.</summary>
public enum RallyTool
{
    None,

    /// <summary>A drawn list to tick off, and the time.</summary>
    Checklist,

    /// <summary>A riddle with four answers and one try.</summary>
    Riddle,

    /// <summary>A clue, then the name of a thing to find within a minute.</summary>
    Clue,

    /// <summary>A number only one of the two may see.</summary>
    SecretNumber,

    /// <summary>A point nearby to find without a map.</summary>
    SecretPoint,

    /// <summary>One entry drawn from each list.</summary>
    Draw,

    /// <summary>A photo with four answers; the rivals have to find the right one.</summary>
    AskRivals,

    /// <summary>A countdown.</summary>
    Timer,
}

/// <summary>What has to happen after a failure before the team may try again.</summary>
public enum RetryRule
{
    /// <summary>The waiting time, or at once when the card has none.</summary>
    Wait,

    /// <summary>Somewhere else, as the card says. The app only reminds of it.</summary>
    Elsewhere,

    /// <summary>Never.</summary>
    Never,

    NextDay,
}

/// <summary>A challenge as written in <c>rally-challenges.json</c>.</summary>
public sealed record RallyChallenge
{
    public required string Id { get; init; }

    /// <summary>Cards drawn for it, 1 to 6; one of them is kept.</summary>
    public required int Cards { get; init; }

    public required Dictionary<string, string> Title { get; init; }

    public required Dictionary<string, string> Text { get; init; }

    /// <summary>Can be done in any region: the board always has at least two of these.</summary>
    public bool Anywhere { get; init; }

    public RetryRule Retry { get; init; }

    public int? RetryMinutes { get; init; }

    /// <summary>What "elsewhere" means.</summary>
    public Dictionary<string, string>? RetryText { get; init; }

    /// <summary>The team that comes second within the time of grace is rewarded too.</summary>
    public bool RewardsBoth { get; init; }

    /// <summary>A reminder about trains, water or people in the picture.</summary>
    public Dictionary<string, string>? Safety { get; init; }

    public RallyTool Tool { get; init; }

    /// <summary>Time of the tool; for a <see cref="RallyTool.SecretNumber"/> of minutes how far off it may be.</summary>
    public int? Minutes { get; init; }

    /// <summary><see cref="RallyTool.SecretNumber"/>: the range.</summary>
    public int? Least { get; init; }

    public int? Most { get; init; }

    /// <summary><see cref="RallyTool.Checklist"/>: how many of the list are needed.</summary>
    public int? Needed { get; init; }

    public List<RallyList>? Lists { get; init; }

    [JsonIgnore]
    public string LocalizedTitle => CardText.Pick(Title);

    [JsonIgnore]
    public string LocalizedBody => CardText.Pick(Text);

    [JsonIgnore]
    public string LocalizedRetry => CardText.Pick(RetryText);

    [JsonIgnore]
    public string LocalizedSafety => CardText.Pick(Safety);
}

/// <param name="Count">How many different entries are drawn.</param>
public sealed record RallyList(Dictionary<string, string> Name, Dictionary<string, List<string>> Entries, int Count = 1);

public static class RallyChallenges
{
    /// <summary>The board never has fewer that can be done anywhere.</summary>
    public const int LeastAnywhere = 2;

    private static readonly Lazy<IReadOnlyList<RallyChallenge>> BuiltInCards = new(() => Parse(Read("rally-challenges.json")));

    public static IReadOnlyList<RallyChallenge> BuiltIn => BuiltInCards.Value;

    /// <exception cref="JsonException">Not a set of challenges, with the reason.</exception>
    public static IReadOnlyList<RallyChallenge> Parse(string json)
    {
        var cards = JsonSerializer.Deserialize<List<RallyChallenge>>(json, GameJson.Options) ?? [];
        if (cards.Count < RegionRallySettings.BoardSize * 2 || cards.Count(c => c.Anywhere) < RegionRallySettings.BoardSize)
        {
            throw new JsonException("At least ten challenges are needed, five of them with \"anywhere\".");
        }

        foreach (var card in cards)
        {
            var problem = cards.Count(c => c.Id == card.Id) > 1 ? "the id is used twice"
                : card.Title.Count == 0 || card.Text.Count == 0 ? "title or text is missing"
                : card.Cards is < 1 or > 6 ? "cards must be 1 to 6"
                : card.Tool is RallyTool.Draw or RallyTool.Checklist && card.Lists is not { Count: > 0 } ? "lists are missing"
                : card.Tool == RallyTool.SecretNumber && !(card.Least < card.Most) ? "least and most are missing"
                : null;
            if (problem is not null)
            {
                throw new JsonException($"{card.Id}: {problem}.");
            }
        }

        return cards;
    }

    internal static string Read(string name)
    {
        using var reader = new StreamReader(typeof(RallyChallenges).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }
}
