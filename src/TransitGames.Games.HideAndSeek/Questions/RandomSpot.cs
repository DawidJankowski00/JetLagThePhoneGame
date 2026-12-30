using TransitGames.Core.Geography;

namespace TransitGames.Games.HideAndSeek.Questions;

/// <summary>
/// Where a "random place" photo is taken: a direction and a distance from the middle of the zone, and the way the
/// camera looks. It follows from the id of the question, so nobody can draw it again by restarting the app.
/// </summary>
/// <param name="Direction">Index into the eight directions, clockwise from north.</param>
/// <param name="Facing">Index into the eight directions.</param>
public sealed record RandomSpot(int Direction, double DistanceMeters, int Facing)
{
    public const int Directions = 8;

    private const double MetersPerDegree = 111_320;

    public static RandomSpot For(Guid questionId, double zoneRadiusMeters)
    {
        // An own mix of the id: the same on every platform.
        var hash = questionId.ToByteArray().Aggregate(2166136261u, (h, b) => (h ^ b) * 16777619u);
        var share = Math.Sqrt((hash >> 6) % 1000 / 1000.0); // evenly over the area, not crowded in the middle
        return new((int)(hash % Directions), Math.Max(10, Math.Floor(share * zoneRadiusMeters / 10) * 10), (int)((hash >> 3) % Directions));
    }

    public GeoPoint From(GeoPoint center)
    {
        var angle = Direction * Math.PI / 4;
        return new GeoPoint(
            center.Latitude + DistanceMeters * Math.Cos(angle) / MetersPerDegree,
            center.Longitude + DistanceMeters * Math.Sin(angle) / (MetersPerDegree * Math.Cos(center.Latitude * Math.PI / 180)));
    }

    /// <summary>The direction from one point to another, as an index into the eight directions.</summary>
    public static int DirectionTo(GeoPoint from, GeoPoint to)
    {
        var angle = Math.Atan2((to.Longitude - from.Longitude) * Math.Cos(from.Latitude * Math.PI / 180), to.Latitude - from.Latitude);
        return ((int)Math.Round(angle / (Math.PI / 4)) + Directions) % Directions;
    }
}
