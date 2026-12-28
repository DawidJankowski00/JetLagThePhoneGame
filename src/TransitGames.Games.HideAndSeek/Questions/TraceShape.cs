using TransitGames.Core.Geography;

namespace TransitGames.Games.HideAndSeek.Questions;

/// <summary>
/// The shape of a walk: x (east) and y (north) in whole meters from its start. The seekers see how the hider walked,
/// not where; no coordinates leave the phone.
/// </summary>
public static class TraceShape
{
    private const int MaxPoints = 200;
    private const double MetersPerDegree = 111_320;

    public static IReadOnlyList<double> From(IReadOnlyList<GeoPoint> walk)
    {
        if (walk.Count < 2)
        {
            return [];
        }

        var start = walk[0];
        var perLongitude = MetersPerDegree * Math.Cos(start.Latitude * Math.PI / 180);
        var step = (walk.Count - 1) / (double)Math.Min(MaxPoints - 1, walk.Count - 1);
        var shape = new List<double>();
        for (var i = 0.0; i < walk.Count - 0.5; i += step)
        {
            var point = walk[(int)Math.Round(i)];
            shape.Add(Math.Round((point.Longitude - start.Longitude) * perLongitude));
            shape.Add(Math.Round((point.Latitude - start.Latitude) * MetersPerDegree));
        }

        return shape;
    }

    public static double Length(IReadOnlyList<double> shape)
    {
        var length = 0.0;
        for (var i = 2; i + 1 < shape.Count; i += 2)
        {
            length += Math.Sqrt(Math.Pow(shape[i] - shape[i - 2], 2) + Math.Pow(shape[i + 1] - shape[i - 1], 2));
        }

        return length;
    }
}
