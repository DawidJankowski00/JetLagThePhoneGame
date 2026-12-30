using NetTopologySuite.Geometries;
using TransitGames.Core.Geography;
using TransitGames.Core.Persistence;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Overpass;
using TransitGames.Geo.Projection;
using TransitGames.Geo.Regions;

namespace TransitGames.Geo.Tests;

public class RegionTests
{
    private static readonly DateTimeOffset Start = new(2027, 5, 3, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Simplified_neighbours_keep_one_border_without_gaps()
    {
        // Two squares whose common border wiggles by a metre.
        var wiggle = Enumerable.Range(0, 101).Select(i => TestData.Offset(TestData.Center, i % 2, i * 50)).ToList();
        var regions = RegionBuilder.Build(
            [("a", "A", Shape([.. wiggle, At(-5000, 5000), At(-5000, 0)])), ("b", "B", Shape([.. wiggle, At(5000, 5000), At(5000, 0)]))],
            LocalProjection.CenteredOn(TestData.Center));

        var (a, b) = (GeoJson.ReadPolygonal(regions[0].GeoJson), GeoJson.ReadPolygonal(regions[1].GeoJson));
        Assert.True(a.NumPoints < 20);
        Assert.InRange(a.Intersection(b).Area / a.Area, 0, 1e-6);
        Assert.IsType<Polygon>(a.Union(b)); // no hole or slit between them
        Assert.InRange(regions[0].AreaKm2, 24.8, 25.2);
    }

    [Fact]
    public void A_grid_covers_the_area_with_fields_of_one_size()
    {
        var area = TestData.Area();
        var fields = RegionBuilder.Grid(area, 16);
        Assert.InRange(fields.Count, 12, 25);
        Assert.InRange(fields.Sum(f => f.AreaKm2) / area.AreaSquareKilometers, 0.85, 1.01);
        Assert.Contains(fields, f => f.Name == "A1");
        Assert.Equal(fields.Count, fields.Select(f => f.Id).Distinct().Count());
    }

    [Fact]
    public void A_region_is_found_and_the_border_belongs_to_nobody()
    {
        var set = new RegionSet(RegionBuilder.Grid(TestData.Area(), 4));
        var region = set.Find(TestData.Offset(TestData.Center, 800, 800))!;
        Assert.NotNull(region);
        Assert.Null(set.Find(TestData.Offset(TestData.Center, 800, 800), 100_000));
        Assert.Null(set.Find(new GeoPoint(50, 10)));
        Assert.NotEmpty(set.Neighbours(region.Id));
        Assert.DoesNotContain(set.Neighbours(region.Id), n => n.Id == region.Id);
    }

    [Fact]
    public void Regions_come_from_a_file_with_their_names()
    {
        var regions = RegionBuilder.FromGeoJson("""
            {"type":"FeatureCollection","features":[
              {"type":"Feature","properties":{"name":"Stare"},"geometry":{"type":"Polygon","coordinates":[[[21,52],[21.1,52],[21.1,52.1],[21,52.1],[21,52]]]}},
              {"type":"Feature","properties":{"name":"Stare"},"geometry":{"type":"Polygon","coordinates":[[[21.1,52],[21.2,52],[21.2,52.1],[21.1,52.1],[21.1,52]]]}},
              {"type":"Feature","properties":{},"geometry":{"type":"Polygon","coordinates":[[[21.2,52],[21.3,52],[21.3,52.1],[21.2,52.1],[21.2,52]]]}}]}
            """);
        Assert.Equal(["3", "Stare (1)", "Stare (2)"], regions.Select(r => r.Name));
        Assert.Single(new RegionSet(regions).Neighbours(regions[1].Id));
        Assert.Throws<GeoJsonFormatException>(() => RegionBuilder.FromGeoJson("""{"type":"Point","coordinates":[1,2]}"""));
    }

    [Fact]
    public async Task Levels_count_only_units_with_their_middle_inside()
    {
        var overpass = new FakeOverpass(new OverpassResponse
        {
            Elements =
            [
                .. Enumerable.Range(0, 4).Select(i => Unit(i, 9, TestData.Offset(TestData.Center, i * 200, 0))),
                Unit(10, 9, TestData.Offset(TestData.Center, 50_000, 0)),
                Unit(11, 8, TestData.Center),
            ],
        });
        var path = Path.Combine(Path.GetTempPath(), $"regions-{Guid.NewGuid():N}.db");
        await using (var database = new AppDatabase(new DatabaseOptions(path)))
        {
            // The second time it comes from the phone.
            for (var i = 0; i < 2; i++)
            {
                var level = Assert.Single(await new RegionService(overpass, database).FindLevelsAsync(TestData.Area()));
                Assert.Equal((9, 4), (level.AdminLevel, level.Count));
            }
        }

        Assert.Equal(1, overpass.Queries);
        File.Delete(path);

        static OverpassElement Unit(long id, int level, GeoPoint at) =>
            new() { Type = "relation", Id = id, Center = new OverpassPoint(at.Latitude, at.Longitude), Tags = new() { ["name"] = "U" + id, ["admin_level"] = level.ToString() } };
    }

    [Fact]
    public void Europe_has_its_countries_with_sensible_sizes()
    {
        var countries = EuropeRegions.All().ToDictionary(r => r.Id);
        Assert.InRange(countries.Count, 40, 50);
        Assert.InRange(countries["country/PL"].AreaKm2, 300_000, 325_000);
        Assert.InRange(countries["country/FR"].AreaKm2, 530_000, 570_000); // without the overseas parts
        Assert.True(countries.ContainsKey("country/VA"));
        var set = new RegionSet(countries.Values);
        Assert.Equal("country/PL", set.Find(new GeoPoint(52.23, 21.01))!.Id);
        Assert.Contains(set.Neighbours("country/PL"), n => n.Id == "country/CZ");
        Assert.DoesNotContain(set.Neighbours("country/PL"), n => n.Id == "country/AT");
    }

    [Fact]
    public void A_region_is_entered_after_two_fixes_and_the_stay_asked_for()
    {
        var set = new RegionSet(RegionBuilder.Grid(TestData.Area(), 4));
        var (here, there) = (TestData.Offset(TestData.Center, 900, 900), TestData.Offset(TestData.Center, -900, 900));
        var (first, second) = (set.Find(here)!.Id, set.Find(there)!.Id);
        Assert.NotEqual(first, second);

        var quick = new RegionTracker(set, TimeSpan.Zero);
        Assert.Null(quick.Update(here, 10, Start));
        Assert.Equal(first, quick.Update(here, 10, Start.AddSeconds(5)));
        Assert.Null(quick.Update(here, 10, Start.AddSeconds(10))); // only once

        var slow = new RegionTracker(set, TimeSpan.FromMinutes(2));
        slow.Update(here, 10, Start);
        Assert.Null(slow.Update(here, 10, Start.AddSeconds(60)));
        Assert.Equal((first, Start.AddMinutes(2)), slow.Pending);
        Assert.Null(slow.Update(there, 10, Start.AddSeconds(90))); // the corner of another region starts again
        Assert.Null(slow.Update(here, 10, Start.AddSeconds(130)));
        Assert.Equal(first, slow.Update(here, 10, Start.AddSeconds(251)));
    }

    [Fact]
    public void A_jump_at_the_border_does_not_end_the_stay()
    {
        var set = new RegionSet(RegionBuilder.Grid(TestData.Area(), 4));
        var here = TestData.Offset(TestData.Center, 900, 900);
        var tracker = new RegionTracker(set, TimeSpan.FromMinutes(2));
        tracker.Update(here, 10, Start);
        var border = Enumerable.Range(0, 900).Select(i => TestData.Offset(TestData.Center, 900 - i, 900)).First(p => set.Find(p, 20) is null);
        Assert.Null(tracker.Update(border, 20, Start.AddSeconds(60)));
        Assert.NotNull(tracker.Update(here, 10, Start.AddSeconds(125)));
    }

    private static GeoPoint At(double east, double north) => TestData.Offset(TestData.Center, east, north);

    private static Polygon Shape(IReadOnlyList<GeoPoint> points) =>
        GeometryFactories.Wgs84.CreatePolygon([.. points.Append(points[0]).Select(p => new Coordinate(p.Longitude, p.Latitude))]);

    private sealed class FakeOverpass(OverpassResponse response) : IOverpassClient
    {
        public int Queries { get; private set; }

        public Task<OverpassResponse> QueryAsync(string query, CancellationToken cancellationToken = default)
        {
            Queries++;
            return Task.FromResult(response);
        }
    }
}
