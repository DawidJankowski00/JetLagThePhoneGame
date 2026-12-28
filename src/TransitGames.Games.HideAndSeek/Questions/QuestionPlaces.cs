using TransitGames.Core.Geography;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Places;

namespace TransitGames.Games.HideAndSeek.Questions;

/// <summary>Makes the places of a question small enough for one message (the server refuses long ones).</summary>
public static class QuestionPlaces
{
    private const int MaxPlaces = 2000;
    private const int MaxOutlinePoints = 3000;

    /// <summary>Only what the comparison needs: short ids and positions to about a meter. Null when there are too many.</summary>
    public static IReadOnlyList<Place>? Compact(IReadOnlyList<Place> places) => places.Count is 0 or > MaxPlaces
        ? null
        : [.. places.Select((p, i) => new Place(
            i.ToString(System.Globalization.CultureInfo.InvariantCulture),
            string.Empty,
            new GeoPoint(Math.Round(p.Location.Latitude, 5), Math.Round(p.Location.Longitude, 5))))];

    /// <summary>The outline of a region as the only place of the question; coarser for larger regions.</summary>
    public static IReadOnlyList<Place>? Region(GameArea region, int adminLevel)
    {
        for (var tolerance = adminLevel <= 4 ? 200.0 : adminLevel <= 6 ? 50 : 10; tolerance <= 2000; tolerance *= 2)
        {
            var outline = region.Simplify(tolerance).Geometry;
            if (outline.NumPoints <= MaxOutlinePoints)
            {
                var center = outline.InteriorPoint;
                return [new Place(string.Empty, region.Name, new GeoPoint(center.Y, center.X), GeoJson.Write(outline))];
            }
        }

        return null;
    }
}
