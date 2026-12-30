using System.Text;
using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Geo.Overpass;

namespace TransitGames.Geo.Places;

/// <summary>A kind of place with the tags it has in OpenStreetMap (Overpass filters like <c>["leisure"="park"]</c>).</summary>
public sealed record PlaceKind(string Id, params string[] Filters);

/// <summary>A place found near a station.</summary>
public sealed record NearbyPlace(string Kind, string? Name, GeoPoint Location);

/// <summary>
/// Real places of several kinds within a walk of chosen stations. Asks only around these stations, so it stays quick for
/// a whole voivodeship too. Only the stations of the game are sent, never a player's position.
/// </summary>
public sealed class PlacesNearStations(IOverpassClient overpass)
{
    /// <exception cref="OverpassException">No Overpass server answered.</exception>
    public async Task<IReadOnlyList<NearbyPlace>> FindAsync(
        IReadOnlyCollection<Station> stations, IReadOnlyList<PlaceKind> kinds, int radiusMeters, CancellationToken cancellationToken = default)
    {
        var query = Query(stations, kinds, radiusMeters);
        return query is null ? [] : Parse(await overpass.QueryAsync(query, cancellationToken).ConfigureAwait(false), kinds);
    }

    /// <summary>Null when no station comes from OpenStreetMap.</summary>
    public static string? Query(IReadOnlyCollection<Station> stations, IReadOnlyList<PlaceKind> kinds, int radiusMeters)
    {
        var ids = stations
            .Where(s => s.Id.StartsWith("osm:", StringComparison.Ordinal))
            .Select(s => s.Id["osm:".Length..].Split('/'))
            .GroupBy(p => p[0], p => p[1])
            .Select(g => $"{(g.Key == "relation" ? "rel" : g.Key)}(id:{string.Join(',', g)});")
            .ToList();
        if (ids.Count == 0 || kinds.Count == 0)
        {
            return null;
        }

        var sb = new StringBuilder("[out:json][timeout:80];\n(").AppendJoin("", ids).Append(")->.s;\n(\n");
        foreach (var filter in kinds.SelectMany(k => k.Filters))
        {
            sb.Append($"  nwr(around.s:{radiusMeters}){filter};\n");
        }

        return sb.Append(");\nout center tags 4000;").ToString();
    }

    internal static IReadOnlyList<NearbyPlace> Parse(OverpassResponse response, IReadOnlyList<PlaceKind> kinds)
    {
        var places = new List<NearbyPlace>();
        foreach (var element in response.Elements)
        {
            GeoPoint? point = element.Lat is { } lat && element.Lon is { } lon ? new GeoPoint(lat, lon)
                : element.Center is { } c ? new GeoPoint(c.Lat, c.Lon)
                : null;
            if (point is { } location)
            {
                places.AddRange(kinds.Where(k => k.Filters.Any(f => Matches(element, f))).Select(k => new NearbyPlace(k.Id, element.Tag("name"), location)));
            }
        }

        return places;
    }

    /// <summary>Checks the same filter on the answer: <c>["key"="value"]</c> or <c>["key"]</c>, one or more.</summary>
    private static bool Matches(OverpassElement element, string filter) =>
        filter.Split(']', StringSplitOptions.RemoveEmptyEntries).All(part =>
        {
            var sides = part.TrimStart('[').Split('=');
            var value = element.Tag(sides[0].Trim('"'));
            return value is not null && (sides.Length == 1 || value == sides[1].Trim('"'));
        });
}
