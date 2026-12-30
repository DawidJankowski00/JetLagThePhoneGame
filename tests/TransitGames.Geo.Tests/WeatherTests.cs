using System.Text.Json;
using TransitGames.Core.Geography;
using TransitGames.Geo.Weather;

namespace TransitGames.Geo.Tests;

public class WeatherTests
{
    private static string Answer(int places) => "[" + string.Join(',', Enumerable.Range(0, places).Select(i =>
        $$"""{"latitude":52,"current":{"time":"2026-12-30T07:45","temperature_2m":{{i}}.5,"relative_humidity_2m":91,"wind_speed_10m":13.3,"cloud_cover":100,"pressure_msl":1011.7} }""")) + "]";

    [Fact]
    public void Reads_all_values_of_the_grid()
    {
        using var json = JsonDocument.Parse(Answer(100));
        var grids = WeatherService.Parse(json.RootElement, 52, 20, 53, 21);
        Assert.Equal(5, grids.Count);
        Assert.Equal(99.5, grids[WeatherValue.Temperature].Values[^1]);
        Assert.Equal(1011.7, grids[WeatherValue.Pressure].ValueAt(new GeoPoint(52.5, 20.5)), 6);
        Assert.True(grids[WeatherValue.Temperature].ValueAt(new GeoPoint(52.9, 20.5)) > grids[WeatherValue.Temperature].ValueAt(new GeoPoint(52.1, 20.5))); // rows go north
        Assert.True(grids[WeatherValue.Temperature].ValueAt(new GeoPoint(52.5, 20.9)) > grids[WeatherValue.Temperature].ValueAt(new GeoPoint(52.5, 20.1))); // columns go east
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{\"error\":true}")]
    [InlineData("[{\"latitude\":52}]")]
    public void An_unexpected_answer_is_an_error(string text)
    {
        using var json = JsonDocument.Parse(text);
        Assert.Throws<JsonException>(() => WeatherService.Parse(json.RootElement, 52, 20, 53, 21));
    }
}
