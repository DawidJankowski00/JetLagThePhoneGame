using System.Globalization;
using System.Text.Json;
using TransitGames.Geo.Areas;

namespace TransitGames.Geo.Weather;

/// <summary>The weather could not be loaded.</summary>
public sealed class WeatherException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Present weather over a whole game area from Open-Meteo (open-meteo.com, CC BY 4.0, no key, non-commercial use).
/// Always asks about the same grid of the area, never about the place of a player.
/// </summary>
public sealed class WeatherService(HttpClient http)
{
    public const string Attribution = "Open-Meteo.com (CC BY 4.0)";

    private const int Points = 10;

    /// <summary>Beyond the area, because a hiding zone at its edge reaches out.</summary>
    private const double MarginDegrees = 0.02;

    /// <summary>The service itself has new values every 15 minutes.</summary>
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(15);

    private static readonly (WeatherValue Value, string Name)[] Names =
    [
        (WeatherValue.Temperature, "temperature_2m"),
        (WeatherValue.Humidity, "relative_humidity_2m"),
        (WeatherValue.Wind, "wind_speed_10m"),
        (WeatherValue.Clouds, "cloud_cover"),
        (WeatherValue.Pressure, "pressure_msl"),
    ];

    private readonly SemaphoreSlim _lock = new(1, 1);
    private (string Area, DateTimeOffset At, IReadOnlyDictionary<WeatherValue, WeatherGrid> Grids)? _last;

    public static string UnitOf(WeatherValue value) => value switch
    {
        WeatherValue.Temperature => "°C",
        WeatherValue.Wind => "km/h",
        WeatherValue.Pressure => "hPa",
        _ => "%",
    };

    /// <exception cref="WeatherException">The service did not answer.</exception>
    public async Task<WeatherGrid> GetAsync(GameArea area, WeatherValue value, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_last is not { } last || last.Area != area.Key || DateTimeOffset.UtcNow - last.At > Fresh)
            {
                _last = last = (area.Key, DateTimeOffset.UtcNow, await DownloadAsync(area, cancellationToken).ConfigureAwait(false));
            }

            return last.Grids[value];
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<IReadOnlyDictionary<WeatherValue, WeatherGrid>> DownloadAsync(GameArea area, CancellationToken cancellationToken)
    {
        var (southWest, northEast) = area.Bounds;
        var (south, west, north, east) = (southWest.Latitude - MarginDegrees, southWest.Longitude - MarginDegrees, northEast.Latitude + MarginDegrees, northEast.Longitude + MarginDegrees);
        var points = Enumerable.Range(0, Points * Points)
            .Select(i => (Latitude: south + (north - south) * (i / Points) / (Points - 1), Longitude: west + (east - west) * (i % Points) / (Points - 1)))
            .ToList();
        string List(Func<(double Latitude, double Longitude), double> part) => string.Join(',', points.Select(p => part(p).ToString("0.###", CultureInfo.InvariantCulture)));
        var url = $"https://api.open-meteo.com/v1/forecast?latitude={List(p => p.Latitude)}&longitude={List(p => p.Longitude)}&current={string.Join(',', Names.Select(n => n.Name))}";
        try
        {
            using var response = await http.GetAsync(url, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            return Parse(json.RootElement, south, west, north, east);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new WeatherException("The weather service did not answer.", ex);
        }
    }

    internal static IReadOnlyDictionary<WeatherValue, WeatherGrid> Parse(JsonElement places, double south, double west, double north, double east)
    {
        try
        {
            var current = places.EnumerateArray().Select(p => p.GetProperty("current")).ToList();
            return current.Count != Points * Points
                ? throw new JsonException("Unexpected number of places.")
                : Names.ToDictionary(n => n.Value, n => new WeatherGrid(south, west, north, east, Points, Points, [.. current.Select(c => c.GetProperty(n.Name).GetDouble())]));
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
        {
            throw new JsonException("Unexpected answer of the weather service.", ex);
        }
    }
}
