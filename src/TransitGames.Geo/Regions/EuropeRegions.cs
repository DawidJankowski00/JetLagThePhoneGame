using System.Globalization;
using System.Text.Json;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Utilities;
using TransitGames.Core.Games;
using TransitGames.Geo.Areas;

namespace TransitGames.Geo.Regions;

/// <summary>
/// Countries of Europe, bundled with the app (Natural Earth 1:50m, public domain). The borders are drawn for a map of the
/// continent: near one they can be a few kilometres off.
/// </summary>
public static class EuropeRegions
{
    private static readonly Lazy<IReadOnlyList<Country>> Countries = new(() =>
    {
        using var stream = typeof(EuropeRegions).Assembly.GetManifestResourceStream("europe.json")!;
        return JsonSerializer.Deserialize<List<Country>>(stream, GameJson.Options)!;
    });

    /// <summary>Left out at first: no ordinary train journey there now. The host can switch them on.</summary>
    public static IReadOnlySet<string> OffAtFirst { get; } = new HashSet<string> { "country/UA", "country/BY" };

    /// <summary>Named in the current language.</summary>
    public static IReadOnlyList<Region> All()
    {
        var polish = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pl";
        return
        [
            .. Countries.Value.Select(c =>
            {
                var outline = GeometryFixer.Fix(GeoJson.ReadPolygonal(c.Geometry.GetRawText()));
                var largest = Enumerable.Range(0, outline.NumGeometries).Select(outline.GetGeometryN).MaxBy(g => g.Area)!;
                Geometry center = largest.Covers(largest.Centroid) ? largest.Centroid : largest.InteriorPoint;
                return new Region(c.Id, polish ? c.Pl : c.En, GeoJson.Write(outline), Math.Round(SphericalArea.Km2(outline)), new(center.Coordinate.Y, center.Coordinate.X));
            }).OrderBy(r => r.Name, StringComparer.CurrentCulture),
        ];
    }

    private sealed record Country(string Id, string Pl, string En, JsonElement Geometry);
}
