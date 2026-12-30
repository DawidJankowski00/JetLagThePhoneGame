using System.Text.Json;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Games.RegionRally.Challenges;

namespace TransitGames.Games.RegionRally.Tools;

/// <param name="Answers">By language; the first one is right, the app shuffles them.</param>
public sealed record Riddle(Dictionary<string, string> Question, Dictionary<string, List<string>> Answers);

public sealed record DrawnRiddle(string Question, IReadOnlyList<string> Answers, int Right);

/// <summary>
/// What the tools of the challenges draw. Everything follows from the random numbers given, which belong to the game, the team and
/// the number of the try (<see cref="SeedOf"/>): opening a tool again shows the same.
/// </summary>
public static class RallyTools
{
    /// <summary>A secret point counts as found this near.</summary>
    public const double PointMeters = 30;

    private static readonly Lazy<List<Riddle>> Riddles = new(() => JsonSerializer.Deserialize<List<Riddle>>(RallyChallenges.Read("rally-riddles.json"), GameJson.Options)!);
    private static readonly Lazy<List<ClueJson>> Clues = new(() => JsonSerializer.Deserialize<List<ClueJson>>(RallyChallenges.Read("rally-clues.json"), GameJson.Options)!);

    public static int RiddleCount => Riddles.Value.Count;

    public static int ClueCount => Clues.Value.Count;

    public static Random SeedOf(Guid session, string team, string challenge, int attempt) => RallyDeck.RandomFor($"{session:N}/{team}/{challenge}/{attempt}");

    public static DrawnRiddle DrawRiddle(Random random)
    {
        var riddle = Riddles.Value[random.Next(Riddles.Value.Count)];
        var answers = Local(riddle.Answers);
        var order = Enumerable.Range(0, answers.Count).OrderBy(_ => random.Next()).ToList();
        return new DrawnRiddle(CardText.Pick(riddle.Question), [.. order.Select(i => answers[i])], order.IndexOf(0));
    }

    public static (string Clue, string Thing) DrawClue(Random random)
    {
        var clue = Clues.Value[random.Next(Clues.Value.Count)];
        return (CardText.Pick(clue.Clue), CardText.Pick(clue.Thing));
    }

    public static int DrawNumber(RallyChallenge challenge, Random random) => random.Next(challenge.Least!.Value, challenge.Most!.Value + 1);

    /// <summary>Drawn by position, so both languages of a team show the same.</summary>
    public static IReadOnlyList<(string Name, IReadOnlyList<string> Entries)> DrawLists(RallyChallenge challenge, Random random) =>
    [
        .. (challenge.Lists ?? []).Select(list =>
        {
            var picked = Enumerable.Range(0, list.Entries.Values.Min(e => e.Count)).OrderBy(_ => random.Next()).Take(list.Count).ToList();
            var entries = Local(list.Entries);
            return (CardText.Pick(list.Name), (IReadOnlyList<string>)[.. picked.Select(i => entries[i])]);
        }),
    ];

    /// <summary>250 to 400 metres away in any direction.</summary>
    public static GeoPoint DrawPoint(GeoPoint here, Random random)
    {
        var (meters, angle) = (250 + random.NextDouble() * 150, random.NextDouble() * 2 * Math.PI);
        return new GeoPoint(
            here.Latitude + Math.Cos(angle) * meters / 111_320,
            here.Longitude + Math.Sin(angle) * meters / (111_320 * Math.Cos(here.Latitude * Math.PI / 180)));
    }

    /// <summary>Compass bearing in degrees, 0 = north.</summary>
    public static double Bearing(GeoPoint from, GeoPoint to)
    {
        var east = (to.Longitude - from.Longitude) * Math.Cos(from.Latitude * Math.PI / 180);
        return (Math.Atan2(east, to.Latitude - from.Latitude) * 180 / Math.PI + 360) % 360;
    }

    private static List<string> Local(Dictionary<string, List<string>> texts) =>
        texts.TryGetValue(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, out var own) || texts.TryGetValue("en", out own) ? own : texts.Values.First();

    private sealed record ClueJson(Dictionary<string, string> Clue, Dictionary<string, string> Thing);
}
