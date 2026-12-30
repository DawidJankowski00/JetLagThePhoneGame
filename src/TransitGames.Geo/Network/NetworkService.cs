using TransitGames.Core.Stations;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Overpass;

namespace TransitGames.Geo.Network;

/// <summary>Which stations of a game follow each other on the lines, from OpenStreetMap.</summary>
public sealed class NetworkService(IOverpassClient overpass)
{
    /// <summary>Empty when the map has no lines for these stations.</summary>
    /// <exception cref="OverpassException">No Overpass server answered.</exception>
    public async Task<IReadOnlyList<StationLink>> DownloadAsync(GameArea area, IReadOnlyList<Station> stations, CancellationToken cancellationToken = default)
    {
        var modes = stations.Aggregate(TransitModes.None, (m, s) => m | s.Modes);
        if (modes == TransitModes.None)
        {
            modes = TransitModes.Default;
        }

        var (southWest, northEast) = area.Bounds;
        var response = await overpass.QueryAsync(OverpassQueries.Routes(southWest, northEast, modes), cancellationToken).ConfigureAwait(false);
        return await Task.Run(() => NetworkBuilder.Build(response, stations), cancellationToken).ConfigureAwait(false);
    }
}
