using TransitGames.Core.Geography;
using TransitGames.Core.Stations;

namespace TransitGames.Games.StationControl;

/// <summary>
/// Which stations a phone passed between two GPS fixes. A fast train covers hundreds of metres between them, so the whole
/// way counts and not only the points.
/// </summary>
public static class PassDetector
{
    /// <summary>After a longer gap the straight line says nothing about the way (a tunnel, a phone that slept).</summary>
    public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(2);

    private const double MaxGapMeters = 6000;

    /// <summary>The station the phone is at: the nearest within the radius.</summary>
    public static Station? StationAt(GeoPoint point, IEnumerable<Station> stations, double radiusMeters) =>
        Near(point, point, stations, radiusMeters).Select(x => x.Station).FirstOrDefault();

    /// <summary>Stations within the radius of the way, in the order in which they were passed.</summary>
    public static IReadOnlyList<Station> Passed(
        GeoPoint? from, DateTimeOffset? fromAt, GeoPoint to, DateTimeOffset at, IEnumerable<Station> stations, double radiusMeters)
    {
        var start = from is { } f && fromAt is { } t && at - t <= MaxGap && f.DistanceTo(to) <= MaxGapMeters ? f : to;
        return [.. Near(start, to, stations, radiusMeters).OrderBy(x => x.Along).ThenBy(x => x.Distance).Select(x => x.Station)];
    }

    /// <summary>Stations by their distance from the segment; <c>Along</c> says how far on it (0–1) they are passed.</summary>
    private static IEnumerable<(Station Station, double Distance, double Along)> Near(GeoPoint a, GeoPoint b, IEnumerable<Station> stations, double radius)
    {
        var scale = Math.Cos(a.Latitude * Math.PI / 180);
        var (dx, dy) = ((b.Longitude - a.Longitude) * scale, b.Latitude - a.Latitude);
        var length = dx * dx + dy * dy;
        return stations.Select(station =>
            {
                var (px, py) = ((station.Location.Longitude - a.Longitude) * scale, station.Location.Latitude - a.Latitude);
                var along = length == 0 ? 0 : Math.Clamp((px * dx + py * dy) / length, 0, 1);
                var nearest = new GeoPoint(a.Latitude + dy * along, a.Longitude + (b.Longitude - a.Longitude) * along);
                return (station, nearest.DistanceTo(station.Location), along);
            })
            .Where(x => x.Item2 <= radius)
            .OrderBy(x => x.Item2);
    }
}
