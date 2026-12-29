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
/// radius r and contains a station, so every place the hider ever answers from is at most 2r from that station and
/// at most 2r from any other such place. An answer therefore rules out the stations and places more than 2r away from
/// its region. The exception is a radar no wider than that: it is asked inside the zone, where the hider may not move
/// any more, so it counts exactly for where the hider is now.
/// </para>
/// <para>The zone of a station at the edge reaches beyond the game area, so the hider can be there too.</para>
/// </summary>
public static class EliminationEngine
{
    /// <summary>Few corners keep a whole country fast...</summary>
    private const int CircleSegments = 8;

    /// <summary>...but a circle with corners is a little too small; this makes up for it, so nothing is ruled out wrongly.</summary>
    private const double CornerSlack = 1.01;

    public static EliminationResult Compute(
        GameArea area,
        IReadOnlyList<Station> stations,
        double zoneRadiusMeters,
        IEnumerable<(MenuQuestion Question, AskedQuestion Asked)> questions,
        IReadOnlyCollection<string>? struckStations = null)
    {
        var geometry = new QuestionGeometry(area, stations);
        var reach = 2 * zoneRadiusMeters;
        Geometry Widen(Geometry g) => g.Buffer(reach * CornerSlack, CircleSegments);

        var domain = Widen(area.LocalGeometry);
        var stationArea = domain; // where the station of the zone can be
        var hiderArea = domain; // where the hider can be now
        foreach (var (question, asked) in questions)
        {
            if (asked.Answer?.IsYes is not { } yes || geometry.YesRegion(question, asked.Spec) is not { } region)
            {
                continue;
            }

            var answered = yes ? GeoOps.Intersection(domain, region) : GeoOps.Difference(domain, region);
            var widened = Widen(answered);
            stationArea = GeoOps.Intersection(stationArea, widened);
            var isExact = question.Kind == QuestionKind.Radar && asked.Spec.RadiusMeters <= reach;
            hiderArea = GeoOps.Intersection(hiderArea, isExact ? answered : widened);
            if (hiderArea.IsEmpty)
            {
                break;
            }
        }

        stationArea = GeoOps.Intersection(stationArea, Widen(hiderArea));
        var prepared = PreparedGeometryFactory.Prepare(stationArea);
        var statuses = new List<StationStatus>(stations.Count);
        var zones = new List<Geometry>();
        foreach (var station in stations)
        {
            var point = GeoOps.Factory.CreatePoint(area.Projection.Project(station.Location));
            var isPossible = struckStations?.Contains(station.Id) != true && prepared.Intersects(point);
            statuses.Add(new StationStatus(station, isPossible));
            if (isPossible)
            {
                zones.Add(Widen(point));
            }
        }

        var candidate = GeoOps.Intersection(hiderArea, GeoOps.Union(zones));
        return new EliminationResult
        {
            PossibleLocal = candidate,
            PossibleWgs84 = area.Projection.Unproject(candidate),
            EliminatedWgs84 = area.Projection.Unproject(GeoOps.Difference(area.LocalGeometry, candidate)),
            Stations = statuses,
        };
    }
}
