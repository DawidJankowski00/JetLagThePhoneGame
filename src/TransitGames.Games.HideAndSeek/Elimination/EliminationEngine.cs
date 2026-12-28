using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Prepared;
using TransitGames.Core.Stations;
using TransitGames.Games.HideAndSeek.Questions;
using TransitGames.Games.HideAndSeek.Spatial;
using TransitGames.Geo.Areas;

namespace TransitGames.Games.HideAndSeek.Elimination;

/// <summary>A station and whether the hider's zone can still contain it.</summary>
public sealed record StationStatus(Station Station, bool IsPossible);

/// <summary>What the answers of a round leave of the game area.</summary>
public sealed class EliminationResult
{
    /// <summary>Where the hider can be (WGS84): what the answers left, near stations that are still possible.</summary>
    public required Geometry PossibleWgs84 { get; init; }

    /// <summary>The rest of the game area (WGS84), drawn darkened.</summary>
    public required Geometry EliminatedWgs84 { get; init; }

    public required Geometry PossibleLocal { get; init; }

    public required IReadOnlyList<StationStatus> Stations { get; init; }

    public int RemainingStations => Stations.Count(s => s.IsPossible);

    public int TotalStations => Stations.Count;
}

/// <summary>
/// Computes the possible hiding area from the answers: a pure function of the question list.
/// <para>
/// An answer is about the moment it was given, and the hider may walk around the zone afterwards. The zone has a
/// radius r and contains a station, so the hider is never further than 2r from where they answered, nor from that
/// station. Every answer therefore rules out only what is more than 2r away from its region. The exception is a radar
/// no wider than that: it is asked inside the zone, where the hider may not move any more, so it counts exactly.
/// </para>
/// </summary>
public static class EliminationEngine
{
    /// <summary>Station circles are only drawn: fewer corners keep a whole country fast.</summary>
    private const int StationSegments = 8;

    public static EliminationResult Compute(
        GameArea area,
        IReadOnlyList<Station> stations,
        double zoneRadiusMeters,
        IEnumerable<(MenuQuestion Question, AskedQuestion Asked)> questions,
        IReadOnlyCollection<string>? struckStations = null)
    {
        var geometry = new QuestionGeometry(area, stations);
        var reach = 2 * zoneRadiusMeters;
        var possible = area.LocalGeometry;
        foreach (var (question, asked) in questions)
        {
            if (asked.Answer?.IsYes is not { } yes || geometry.YesRegion(question, asked.Spec) is not { } region)
            {
                continue;
            }

            var exact = yes ? GeoOps.Intersection(area.LocalGeometry, region) : GeoOps.Difference(area.LocalGeometry, region);
            var isExact = question.Kind == QuestionKind.Radar && asked.Spec.RadiusMeters <= reach;
            possible = GeoOps.Intersection(possible, isExact ? exact : exact.Buffer(reach, StationSegments));
            if (possible.IsEmpty)
            {
                break;
            }
        }

        var prepared = PreparedGeometryFactory.Prepare(possible);
        var statuses = new List<StationStatus>(stations.Count);
        var zones = new List<Geometry>();
        foreach (var station in stations)
        {
            var zone = GeoOps.Factory.CreatePoint(area.Projection.Project(station.Location)).Buffer(reach, StationSegments);
            var isPossible = struckStations?.Contains(station.Id) != true && !possible.IsEmpty && prepared.Intersects(zone);
            statuses.Add(new StationStatus(station, isPossible));
            if (isPossible)
            {
                zones.Add(zone);
            }
        }

        var candidate = GeoOps.Intersection(possible, GeoOps.Union(zones));
        return new EliminationResult
        {
            PossibleLocal = candidate,
            PossibleWgs84 = area.Projection.Unproject(candidate),
            EliminatedWgs84 = area.Projection.Unproject(GeoOps.Difference(area.LocalGeometry, candidate)),
            Stations = statuses,
        };
    }
}
