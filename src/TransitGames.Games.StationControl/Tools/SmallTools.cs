using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Games.StationControl.Resources;

namespace TransitGames.Games.StationControl.Tools;

/// <summary>
/// "Three stops": the ticket waits at one of them. After the first choice an empty one is shown, and the choice may be
/// changed.
/// </summary>
public sealed class ThreeStopsGame(Random random)
{
    public const int Stops = 3;

    private readonly int _ticket = random.Next(Stops);
    private readonly bool _low = random.Next(2) == 0;

    public int? Chosen { get; private set; }

    public int? Empty { get; private set; }

    public void Choose(int stop)
    {
        if (Chosen is null)
        {
            var empty = Enumerable.Range(0, Stops).Where(s => s != stop && s != _ticket).ToList();
            (Chosen, Empty) = (stop, _low ? empty[0] : empty[^1]);
        }
    }

    /// <summary>The final choice: true when the ticket is there.</summary>
    public bool Decide(int stop) => stop == _ticket;
}

/// <summary>"Twelve steps": a way over a grid of tiles from the bottom row up, never over the same tile twice.</summary>
public static class StepsPath
{
    public const int Columns = 5;
    public const int Rows = 8;
    public const int Steps = 12;

    public static IReadOnlyList<(int Column, int Row)> Create(Random random)
    {
        while (true)
        {
            var path = new List<(int Column, int Row)> { (random.Next(Columns), 0) };
            while (path.Count < Steps)
            {
                var (column, row) = path[^1];
                var next = new[] { (column, row + 1), (column - 1, row), (column + 1, row), (column - 1, row + 1), (column + 1, row + 1) }
                    .Where(t => t.Item1 is >= 0 and < Columns && t.Item2 < Rows && !path.Contains(t))
                    .ToList();
                if (next.Count == 0)
                {
                    break;
                }

                path.Add(next[random.Next(next.Count)]);
            }

            if (path.Count == Steps)
            {
                return path;
            }
        }
    }
}

public sealed record QuizQuestion(string Text, IReadOnlyList<string> Answers, int Correct);

/// <summary>"Hot seat": questions made of the stations of the game, so nobody can know them from anywhere else.</summary>
public sealed class StationQuiz
{
    /// <summary>Closer than this the answer could not be known even with a map at hand.</summary>
    private const double MinDifference = 0.15;

    private readonly IReadOnlyList<Station> _stations;
    private readonly Random _random;
    private readonly double _spanLatitude;
    private readonly double _spanLongitude;

    public StationQuiz(IReadOnlyList<Station> stations, Random random)
    {
        _stations = [.. stations.DistinctBy(s => s.Name)];
        _random = random;
        _spanLatitude = Span(_stations.Select(s => s.Location.Latitude));
        _spanLongitude = Span(_stations.Select(s => s.Location.Longitude));
    }

    public QuizQuestion Next()
    {
        for (var attempt = 0; ; attempt++)
        {
            var picked = _random.GetItems([.. _stations], 3);
            var (a, b, c) = (picked[0], picked[1], picked[2]);
            var easy = attempt > 200; // hardly any stations: take what there is
            if (a.Name == b.Name || (!easy && (a.Name == c.Name || b.Name == c.Name)))
            {
                if (attempt < 1000)
                {
                    continue;
                }
            }

            switch (_random.Next(3))
            {
                case 0 when easy || Math.Abs(a.Location.Latitude - b.Location.Latitude) > _spanLatitude * MinDifference:
                    return new(StationControlStrings.QuizNorth, [a.Name, b.Name], a.Location.Latitude > b.Location.Latitude ? 0 : 1);
                case 1 when easy || Math.Abs(a.Location.Longitude - b.Location.Longitude) > _spanLongitude * MinDifference:
                    return new(StationControlStrings.QuizEast, [a.Name, b.Name], a.Location.Longitude > b.Location.Longitude ? 0 : 1);
                case 2 when !easy:
                    var (toA, toB) = (c.Location.DistanceTo(a.Location), c.Location.DistanceTo(b.Location));
                    if (Math.Min(toA, toB) < Math.Max(toA, toB) * 0.7)
                    {
                        return new(string.Format(StationControlStrings.QuizNearerFormat, c.Name), [a.Name, b.Name], toA < toB ? 0 : 1);
                    }

                    break;
            }
        }
    }

    private static double Span(IEnumerable<double> values)
    {
        var all = values.DefaultIfEmpty(0).ToList();
        return all.Max() - all.Min();
    }
}

public enum Warmth
{
    Found,
    Warmer,
    Colder,

    /// <summary>The first reading, or hardly any movement.</summary>
    Same,
}

/// <summary>"Warmer, colder": says only whether the thing got nearer since the last change.</summary>
public sealed class HotColdGame(GeoPoint target)
{
    public const double FoundMeters = 35;

    /// <summary>Less than this is noise of the GPS.</summary>
    private const double StepMeters = 20;

    private double? _last;

    public Warmth Move(GeoPoint point)
    {
        var distance = point.DistanceTo(target);
        if (distance <= FoundMeters)
        {
            return Warmth.Found;
        }

        if (_last is not { } last)
        {
            _last = distance;
            return Warmth.Same;
        }

        if (Math.Abs(distance - last) < StepMeters)
        {
            return Warmth.Same;
        }

        _last = distance;
        return distance < last ? Warmth.Warmer : Warmth.Colder;
    }
}

public static class Estimates
{
    /// <summary>"A human measure": allowed error of the guess.</summary>
    public const double MeasureTolerance = 0.15;

    /// <summary>Shorter distances would measure the GPS and not the players.</summary>
    public const double MinMeasureMeters = 150;

    /// <summary>"A clock in the head": allowed error.</summary>
    public static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(1);

    public static bool IsMeasureRight(double guess, double real) => real > 0 && Math.Abs(guess - real) <= real * MeasureTolerance;

    public static bool IsClockRight(int minutes, TimeSpan measured) => (measured - TimeSpan.FromMinutes(minutes)).Duration() <= ClockTolerance;
}

/// <summary>"Seven stops": names of stations to be guessed from one word each.</summary>
public static class WordList
{
    public const int Count = 7;
    public const int Needed = 5;

    public static IReadOnlyList<string> Create(IReadOnlyList<Station> stations, Random random) =>
        [.. stations.Select(s => s.Name).Distinct().OrderBy(n => n, StringComparer.Ordinal).OrderBy(_ => random.Next()).Take(Count)];
}
