using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Geo.Network;
using TransitGames.Geo.Overpass;
using TransitGames.Geo.Places;

namespace TransitGames.Geo.Tests;

public class NetworkTests
{
    private static readonly IReadOnlyList<Station> Stations = [.. "ABCDE".Select((c, i) => TestData.Station($"osm:node/{100 + i}", c.ToString(), At(i)))];

    [Fact]
    public void Stops_in_order_become_links_and_the_express_does_not_skip_stations()
    {
        var links = NetworkBuilder.Build(Answer("train", [0, 1, 2, 3], [0, 3]), Stations);
        Assert.Equal(["A–B", "B–C", "C–D"], Names(links));
    }

    [Fact]
    public void A_metro_is_no_shortcut_of_the_tram_above_it()
    {
        var response = Answer("tram", [0, 1, 2, 3]);
        response.Elements.AddRange(Answer("subway", [0, 3]).Elements.Where(e => e.Type == "relation"));
        var links = NetworkBuilder.Build(response, [.. Stations.Select(s => s with { Modes = TransitModes.Default })]);
        Assert.Equal(["A–B", "A–D", "B–C", "C–D"], Names(links));
    }

    [Fact]
    public void A_station_that_is_not_in_the_game_is_passed_without_a_stop() =>
        Assert.Equal(["A–C"], Names(NetworkBuilder.Build(Answer("train", [0, 1, 2]), [.. Stations.Where(s => s.Name is not "B")])));

    [Fact]
    public void Routes_with_platforms_only_work_too()
    {
        var response = Answer("train", [0, 1, 2]);
        foreach (var member in response.Elements.Where(e => e.Members is not null).SelectMany(e => e.Members!))
        {
            member.Role = "platform";
        }

        Assert.Equal(["A–B", "B–C"], Names(NetworkBuilder.Build(response, Stations)));
    }

    [Fact]
    public void The_cheapest_way_avoids_expensive_stations_and_then_takes_the_shortest()
    {
        var links = new[] { Link("A", "B"), Link("B", "C"), Link("C", "E"), Link("A", "D"), Link("D", "E") };
        var graph = new NetworkGraph(Stations, links);
        Assert.Equal("ADE", Way(graph.Cheapest(Id("A"), Id("E"), _ => 1)!));
        Assert.Equal("ABCE", Way(graph.Cheapest(Id("A"), Id("E"), s => s.Name == "D" ? 5 : 1)!));
        Assert.Equal(3, graph.Cheapest(Id("A"), Id("E"), s => s.Name == "D" ? 5 : 1)!.Cost);
        Assert.Equal((2, 1), (graph.Degree(Id("A")), new NetworkGraph(Stations, links.Take(1)).Degree(Id("A"))));
        Assert.Null(new NetworkGraph(Stations, links.Take(1)).Cheapest(Id("A"), Id("E"), _ => 1));

        static string Way(NetworkPath path) => string.Concat(path.Stations.Select(s => s.Name));
    }

    [Fact]
    public void Stations_next_to_each_other_are_joined_on_foot()
    {
        var near = TestData.Station("osm:node/200", "A2", TestData.Offset(At(0), 0, 200), TransitModes.Tram);
        var graph = new NetworkGraph([.. Stations, near], [Link("A", "B")]);
        Assert.Equal(["A2", "A", "B"], graph.Cheapest(near.Id, Id("B"), _ => 1)!.Stations.Select(s => s.Name));
        Assert.Equal(0, graph.Degree(near.Id));
    }

    [Fact]
    public void Places_are_asked_for_around_stations_and_sorted_into_kinds()
    {
        PlaceKind[] kinds = [new("park", "[\"leisure\"=\"park\"][\"name\"]"), new("bakery", "[\"shop\"=\"bakery\"]")];
        var query = PlacesNearStations.Query([.. Stations.Take(2)], kinds, 500)!;
        Assert.Contains("node(id:100,101)", query);
        Assert.Contains("nwr(around.s:500)[\"shop\"=\"bakery\"];", query);
        Assert.Null(PlacesNearStations.Query([Stations[0] with { Id = "custom:1" }], kinds, 500));

        var response = new OverpassResponse
        {
            Elements = [TestData.Node(1, At(0), ("leisure", "park"), ("name", "X")), TestData.Node(2, At(0), ("leisure", "park")), TestData.Node(3, At(1), ("shop", "bakery"))],
        };
        Assert.Equal([("park", "X"), ("bakery", null)], PlacesNearStations.Parse(response, kinds).Select(p => (p.Kind, p.Name)));
    }

    private static GeoPoint At(int i) => TestData.Offset(TestData.Center, i * 1500, 0);

    private static string Id(string name) => Stations.First(s => s.Name == name).Id;

    private static StationLink Link(string a, string b) => new(Id(a), Id(b), TransitModes.Rail);

    private static IEnumerable<string> Names(IEnumerable<StationLink> links) =>
        links.Select(l => string.Join('–', new[] { l.A, l.B }.Select(id => Stations.First(s => s.Id == id).Name).Order())).Order();

    private static OverpassResponse Answer(string route, params int[][] lines) => new()
    {
        Elements =
        [
            .. Enumerable.Range(0, 5).Select(i => TestData.Node(i + 1, TestData.Offset(At(i), 40, 10), ("name", "ABCDE"[i].ToString()))),
            .. lines.Select((stops, i) => new OverpassElement
            {
                Type = "relation",
                Id = 1000 + i,
                Tags = new() { ["type"] = "route", ["route"] = route },
                Members = [.. stops.Select(s => new OverpassMember { Type = "node", Ref = s + 1, Role = "stop" })],
            }),
        ],
    };
}
