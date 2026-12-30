using System.Globalization;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Games.RegionClaim.Challenges;
using TransitGames.Geo.Regions;

namespace TransitGames.Games.RegionClaim.Tools;

/// <summary>"A hundred": three kinds of points, with sums from the app.</summary>
public sealed class HundredGame(Random random)
{
    public const int Goal = 100;
    public const int LeastOfEach = 20;
    public const int SumPoints = 3;
    public const int TwisterPoints = 5;

    public int Squats { get; private set; }

    public int Sums { get; private set; }

    public int Twisters { get; private set; }

    public (string Text, int Result) Sum { get; private set; } = Next(random);

    private int _answers;

    public int Total => Squats + Sums + Twisters;

    public bool IsDone => Total >= Goal && Squats >= LeastOfEach && Sums >= LeastOfEach && Twisters >= LeastOfEach;

    public void AddSquats(int count) => Squats += count;

    public void AddTwister() => Twisters += TwisterPoints;

    /// <summary>A wrong result gives nothing, but the next sum all the same.</summary>
    public bool Answer(int result)
    {
        var isRight = result == Sum.Result;
        Sums += isRight ? SumPoints : 0;
        _answers++;
        Sum = Next(random);
        return isRight;
    }

    /// <summary>Kept so that closing the app neither loses the points nor brings back sums already answered.</summary>
    public string Save() => string.Create(CultureInfo.InvariantCulture, $"{Squats} {Sums} {Twisters} {_answers}");

    public void Load(string saved)
    {
        var parts = saved.Split(' ').Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray();
        (Squats, Sums, Twisters) = (parts[0], parts[1], parts[2]);
        for (; _answers < parts[3]; _answers++)
        {
            Sum = Next(random);
        }
    }

    private static (string, int) Next(Random random)
    {
        var (a, b, c) = (random.Next(6, 20), random.Next(3, 10), random.Next(11, 60));
        return random.Next(2) == 0 ? ($"{a} × {b} + {c}", a * b + c) : ($"{a} × {b} − {c / 3}", a * b - c / 3);
    }
}

public static class RegionToolRules
{
    /// <summary>"Without a watch": allowed error of the guess.</summary>
    public static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(5);

    /// <summary>The guess is a time of day; the difference is taken over midnight too.</summary>
    public static bool IsTimeRight(TimeSpan guess, TimeSpan real)
    {
        var difference = (guess - real).Duration();
        return (difference > TimeSpan.FromHours(12) ? TimeSpan.FromHours(24) - difference : difference) <= ClockTolerance;
    }

    /// <summary>A point counts as reached this near.</summary>
    public const double PointMeters = 100;

    /// <summary>As near to a border as GPS can tell.</summary>
    public const double BorderMeters = 15;

    /// <summary>The neighbour on the other side when the phone stands on the border of the region; otherwise null.</summary>
    public static Region? AcrossBorder(RegionSet regions, string regionId, GeoPoint here) =>
        regions.DistanceToBorder(regionId, here) > BorderMeters ? null
            : regions.Neighbours(regionId).FirstOrDefault(n => regions.DistanceToBorder(n.Id, here) <= BorderMeters * 2);

    /// <summary>What is drawn for the team: a name of each list with its entries. The same every time it is opened.</summary>
    public static IReadOnlyList<(string Name, IReadOnlyList<string> Entries)> Draw(RegionChallenge card, Random random) =>
    [
        .. (card.Lists ?? []).Select(list =>
        {
            // Drawn by position, so both languages of a team show the same.
            var length = list.Entries.Values.Min(e => e.Count);
            var picked = Enumerable.Range(0, length).OrderBy(_ => random.Next()).Take(list.Count).ToList();
            var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            var entries = list.Entries.TryGetValue(culture, out var own) || list.Entries.TryGetValue("en", out own) ? own : list.Entries.Values.First();
            return (CardText.Pick(list.Name), (IReadOnlyList<string>)[.. picked.Select(i => entries[i])]);
        }),
    ];

    /// <summary>A number for <see cref="ToolSeed"/> that belongs to the region and is the same on every phone.</summary>
    public static int SeedOf(RegionClaimSettings settings, string regionId) => settings.Challenges.FindIndex(c => c.RegionId == regionId);
}
