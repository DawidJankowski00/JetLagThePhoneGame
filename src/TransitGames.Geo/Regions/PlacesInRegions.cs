using System.Globalization;
using System.Text;
using TransitGames.Geo.Overpass;
using TransitGames.Geo.Places;

namespace TransitGames.Geo.Regions;

/// <summary>Real places of several kinds, sorted into the regions they lie in. One question for the whole area.</summary>
public sealed class PlacesInRegions(IOverpassClient overpass)
{
    /// <summary>A large city has some 8000 (3 MB).</summary>
    private const int MostPlaces = 15_000;

    /// <exception cref="OverpassException">No Overpass server answered.</exception>
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<NearbyPlace>>> FindAsync(
        IReadOnlyList<Region> regions, IReadOnlyList<PlaceKind> kinds, CancellationToken cancellationToken = default)
    {
        var map = new RegionSet(regions);
        var response = await overpass.QueryAsync(Query(map, regions, kinds), cancellationToken).ConfigureAwait(false);
        return await Task.Run(() =>
        {
            var found = regions.ToDictionary(r => r.Id, _ => new List<NearbyPlace>());
            foreach (var place in PlacesNearStations.Parse(response, kinds))
            {
                if (map.Find(place.Location) is { } region)
                {
                    found[region.Id].Add(place);
                }
            }

            return found.ToDictionary(f => f.Key, f => (IReadOnlyList<NearbyPlace>)f.Value);
        }, cancellationToken).ConfigureAwait(false);
    }

    private static string Query(RegionSet map, IReadOnlyList<Region> regions, IReadOnlyList<PlaceKind> kinds)
    {
        var box = map.GeometryOf(regions[0].Id).EnvelopeInternal.Copy();
        foreach (var region in regions)
        {
            box.ExpandToInclude(map.GeometryOf(region.Id).EnvelopeInternal);
        }

        var bounds = string.Create(CultureInfo.InvariantCulture, $"({box.MinY:F5},{box.MinX:F5},{box.MaxY:F5},{box.MaxX:F5})");
        return new StringBuilder("[out:json][timeout:80];\n(")
            .AppendJoin("", kinds.SelectMany(k => k.Filters).Distinct().Select(f => $"nwr{f}{bounds};\n"))
            .Append(CultureInfo.InvariantCulture, $");\nout center tags {MostPlaces};").ToString();
    }
}
