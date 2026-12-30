using NetTopologySuite.Geometries;
using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Games.HideAndSeek.Spatial;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Places;
using TransitGames.Geo.Projection;

namespace TransitGames.Games.HideAndSeek.Questions;

/// <summary>
/// What a question means on the map. <see cref="YesRegion"/> and <see cref="Suggest"/> describe the same rule, so the
/// answer suggested for a position never rules that position out.
/// </summary>
public sealed class QuestionGeometry(GameArea area, IReadOnlyList<Station> stations)
{
    /// <summary>Straight line to walking distance, and walking speed, for the time to the station.</summary>
    private const double DetourFactor = 1.3;
    private const double MetersPerMinute = 80;

    /// <summary>The weather at the edge of its grid also holds further out: more than any zone reaches beyond the area.</summary>
    private const double WeatherMarginDegrees = 0.1;

    /// <summary>GPS altitudes closer than this say nothing about who is higher.</summary>
    private const double AltitudeNoiseMeters = 15;

    private readonly LocalProjection _projection = area.Projection;

    /// <summary>
    /// Where the hider would answer "yes" (local metric coordinates), or null when the question says nothing about the
    /// map — because of its kind, or because the seekers had no position or no data.
    /// </summary>
    public Geometry? YesRegion(MenuQuestion question, QuestionSpec spec)
    {
        if (spec.Seekers is not { } seekers)
        {
            return null;
        }

        var here = _projection.Project(seekers);
        switch (question.Kind)
        {
            case QuestionKind.Latitude:
                return Beyond(seekers, north: true);
            case QuestionKind.Longitude:
                return Beyond(seekers, north: false);
            case QuestionKind.Radar when spec.RadiusMeters is { } radius:
                return GeoOps.Circle(here, radius);
            case QuestionKind.SameRegion when spec.Places is [{ AreaGeoJson: { } outline }]:
                return _projection.Project(GeoJson.ReadPolygonal(outline));
            case QuestionKind.SameNearest when Nearest(spec.Places, here) is { } nearest:
                return Cells(spec.Places!.Select(p => (p.Id, p.Location)))[nearest.Place.Id];
            case QuestionKind.CloserToPlace when Nearest(spec.Places, here) is { } nearest:
                return GeoOps.Union(spec.Places!.Select(p => GeoOps.Circle(_projection.Project(p.Location), nearest.Distance)));
            case QuestionKind.CloserToEdge:
                return area.LocalGeometry.Boundary.Buffer(Math.Max(1, EdgeDistance(here)), GeoOps.CircleQuadrantSegments);
            case QuestionKind.SameParallel:
                return Strip(Line(seekers.Latitude, question.StepDegrees), question.StepDegrees, north: true);
            case QuestionKind.SameMeridian:
                return Strip(Line(seekers.Longitude, question.StepDegrees), question.StepDegrees, north: false);
            case QuestionKind.CameCloser when spec.From is { } from && _projection.Project(from) is var start && start.Distance(here) > 1:
                return CloserTo(here, start);
            case QuestionKind.MoreWeather when spec.Weather is { } weather:
                return GeoOps.Union(weather.Above(weather.ValueAt(seekers), WeatherMarginDegrees).Select(s => Rectangle(s.South, s.West, s.North, s.East, steps: 1)));
            case QuestionKind.LongerStationName or QuestionKind.EarlierStationName or QuestionKind.SameInitial when spec.StationName is { } name && stations.Count > 0:
                var cells = Cells(stations.Select(s => (s.Id, s.Location)));
                return GeoOps.Union(stations.Where(s => Matches(question.Kind, s.Name, name)).Select(s => cells[s.Id]));
            default:
                return null;
        }
    }

    /// <summary>The answer for a hider at <paramref name="hider"/>, or null when only the hider can know. The hider always confirms it.</summary>
    public HiderAnswer? Suggest(MenuQuestion question, QuestionSpec spec, GeoPoint hider, double? hiderAltitude)
    {
        var there = _projection.Project(hider);
        if (question.Kind == QuestionKind.WalkToStation)
        {
            return NearestStation(hider) is { } goal
                ? new HiderAnswer(Text: HideAndSeekTexts.Minutes(TimeSpan.FromMinutes(Math.Ceiling(_projection.Project(goal.Location).Distance(there) * DetourFactor / MetersPerMinute))))
                : null;
        }

        if (spec.Seekers is not { } seekers)
        {
            return null;
        }

        var here = _projection.Project(seekers);
        bool? yes = question.Kind switch
        {
            QuestionKind.Latitude => hider.Latitude > seekers.Latitude,
            QuestionKind.Longitude => hider.Longitude > seekers.Longitude,
            QuestionKind.Altitude when spec.AltitudeMeters is { } a && hiderAltitude is { } b && Math.Abs(a - b) >= AltitudeNoiseMeters => b > a,
            QuestionKind.Radar when spec.RadiusMeters is { } radius => there.Distance(here) <= radius,
            QuestionKind.SameRegion when spec.Places is [{ AreaGeoJson: { } outline }] =>
                _projection.Project(GeoJson.ReadPolygonal(outline)).Covers(GeometryFactories.Local.CreatePoint(there)),
            QuestionKind.SameNearest when Nearest(spec.Places, here) is { } mine && Nearest(spec.Places, there) is { } theirs => mine.Place.Id == theirs.Place.Id,
            QuestionKind.CloserToPlace when Nearest(spec.Places, here) is { } mine && Nearest(spec.Places, there) is { } theirs => theirs.Distance < mine.Distance,
            QuestionKind.CloserToEdge => EdgeDistance(there) < EdgeDistance(here),
            QuestionKind.SameParallel => Line(hider.Latitude, question.StepDegrees) == Line(seekers.Latitude, question.StepDegrees),
            QuestionKind.SameMeridian => Line(hider.Longitude, question.StepDegrees) == Line(seekers.Longitude, question.StepDegrees),
            QuestionKind.CameCloser when spec.From is { } from => there.Distance(here) < there.Distance(_projection.Project(from)),
            QuestionKind.MoreWeather when spec.Weather is { } weather => weather.ValueAt(hider) > weather.ValueAt(seekers),
            QuestionKind.LongerStationName or QuestionKind.EarlierStationName or QuestionKind.SameInitial when spec.StationName is { } name && NearestStation(hider) is { } station =>
                Matches(question.Kind, station.Name, name),
            _ => null,
        };
        return yes is { } known ? known ? HiderAnswer.Yes : HiderAnswer.No : null;
    }

    public Station? NearestStation(GeoPoint point)
    {
        var p = _projection.Project(point);
        return stations.MinBy(s => _projection.Project(s.Location).Distance(p));
    }

    private static bool Matches(QuestionKind kind, string hiderStation, string seekerStation) => kind switch
    {
        QuestionKind.LongerStationName => hiderStation.Count(char.IsLetter) > seekerStation.Count(char.IsLetter),
        QuestionKind.SameInitial => string.Compare(hiderStation, 0, seekerStation, 0, 1, StringComparison.InvariantCultureIgnoreCase) == 0,
        _ => string.Compare(hiderStation, seekerStation, StringComparison.InvariantCultureIgnoreCase) < 0,
    };

    /// <summary>The number of the nearest parallel or meridian.</summary>
    private static double Line(double degrees, double step) => Math.Floor(degrees / step + 0.5);

    /// <summary>Everything that has this parallel or meridian as its nearest one, around the game area.</summary>
    private Polygon Strip(double line, double step, bool north)
    {
        const double Margin = 1;
        const int Steps = 64;
        var (southWest, northEast) = area.Bounds;
        var (from, to) = ((line - 0.5) * step, (line + 0.5) * step);
        return north
            ? Rectangle(from, southWest.Longitude - Margin, to, northEast.Longitude + Margin, Steps)
            : Rectangle(southWest.Latitude - Margin, from, northEast.Latitude + Margin, to, Steps);
    }

    /// <summary>A rectangle in degrees; more <paramref name="steps"/> make long sides follow the bent parallels.</summary>
    private Polygon Rectangle(double south, double west, double north, double east, int steps)
    {
        var line = Enumerable.Range(0, steps).Select(i => (double)i / steps).ToList();
        var ring = line.Select(t => new GeoPoint(south, west + (east - west) * t))
            .Concat(line.Select(t => new GeoPoint(south + (north - south) * t, east)))
            .Concat(line.Select(t => new GeoPoint(north, east + (west - east) * t)))
            .Concat(line.Select(t => new GeoPoint(north + (south - north) * t, west)))
            .Select(_projection.Project)
            .ToList();
        ring.Add(ring[0].Copy());
        return GeometryFactories.Local.CreatePolygon([.. ring]);
    }

    /// <summary>Everything closer to <paramref name="end"/> than to <paramref name="start"/>, far beyond the game area.</summary>
    private Polygon CloserTo(Coordinate end, Coordinate start)
    {
        var around = new Envelope(area.LocalGeometry.EnvelopeInternal);
        around.ExpandToInclude(start);
        around.ExpandToInclude(end);
        var reach = 2 * around.Diameter + 100_000;
        var length = start.Distance(end);
        var (dx, dy) = ((end.X - start.X) / length * reach, (end.Y - start.Y) / length * reach);
        var (x, y) = ((start.X + end.X) / 2, (start.Y + end.Y) / 2);
        Coordinate[] ring = [new(x - dy, y + dx), new(x + dy, y - dx), new(x + dy + dx, y - dx + dy), new(x - dy + dx, y + dx + dy), new(x - dy, y + dx)];
        return GeometryFactories.Local.CreatePolygon(ring);
    }

    private double EdgeDistance(Coordinate point) => area.LocalGeometry.Boundary.Distance(GeometryFactories.Local.CreatePoint(point));

    private IReadOnlyDictionary<string, Geometry> Cells(IEnumerable<(string Id, GeoPoint Location)> sites) =>
        GeoOps.VoronoiCells([.. sites.Select(s => (s.Id, _projection.Project(s.Location)))], area.LocalGeometry.EnvelopeInternal);

    private (Place Place, double Distance)? Nearest(IReadOnlyList<Place>? places, Coordinate point) =>
        places is not { Count: > 0 } ? null : places.Select(p => (p, _projection.Project(p.Location).Distance(point))).MinBy(x => x.Item2);

    /// <summary>
    /// Everything north or east of a point, around the game area. The line follows the parallel or meridian: across a
    /// country it is clearly bent in metric coordinates.
    /// </summary>
    private Polygon Beyond(GeoPoint from, bool north)
    {
        const int Steps = 64;
        const double Margin = 1;
        var (southWest, northEast) = area.Bounds;
        var line = Enumerable.Range(0, Steps + 1).Select(i => (double)i / Steps).ToList();
        IEnumerable<GeoPoint> ring;
        if (north)
        {
            var (west, east) = (Math.Min(southWest.Longitude, from.Longitude) - Margin, Math.Max(northEast.Longitude, from.Longitude) + Margin);
            var top = Math.Max(northEast.Latitude, from.Latitude) + Margin;
            ring = line.Select(t => new GeoPoint(from.Latitude, west + (east - west) * t)).Concat(line.Select(t => new GeoPoint(top, east + (west - east) * t)));
        }
        else
        {
            var (south, up) = (Math.Min(southWest.Latitude, from.Latitude) - Margin, Math.Max(northEast.Latitude, from.Latitude) + Margin);
            var right = Math.Max(northEast.Longitude, from.Longitude) + Margin;
            ring = line.Select(t => new GeoPoint(up + (south - up) * t, from.Longitude)).Concat(line.Select(t => new GeoPoint(south + (up - south) * t, right)));
        }

        var points = ring.Select(_projection.Project).ToList();
        points.Add(points[0].Copy());
        return GeometryFactories.Local.CreatePolygon([.. points]);
    }
}
