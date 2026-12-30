using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Network;
using TransitGames.Geo.Overpass;
using TransitGames.Geo.Places;
using TransitGames.Geo.Stations;
using TransitGames.Geo.Weather;

namespace TransitGames.Geo;

public static class GeoServiceCollectionExtensions
{
    /// <summary>Overpass client, station catalog, OSM boundaries, places (POI) and weather. Requires <c>AddTransitGamesCore</c>.</summary>
    public static IServiceCollection AddTransitGamesGeo(this IServiceCollection services, OverpassOptions? options = null)
    {
        options ??= new OverpassOptions { IsReachable = OverpassOptions.TryConnectAsync };
        services.TryAddSingleton(options);

        // The per-request timeout is handled by OverpassClient so it can fall back to the next endpoint.
        services.AddHttpClient<IOverpassClient, OverpassClient>(http => http.Timeout = Timeout.InfiniteTimeSpan);
        services.TryAddTransient<StationCatalog>();
        services.TryAddTransient<BoundaryService>();
        services.TryAddTransient<NetworkService>();
        services.TryAddTransient<Regions.RegionService>();
        services.TryAddTransient<Regions.PlacesInRegions>();
        services.TryAddTransient<PlacesNearStations>();
        services.TryAddTransient<PlaceCatalog>();
        services.TryAddSingleton(_ => new WeatherService(new HttpClient { Timeout = TimeSpan.FromSeconds(20) }));
        return services;
    }
}
