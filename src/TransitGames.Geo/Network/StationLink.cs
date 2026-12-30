using TransitGames.Core.Stations;

namespace TransitGames.Geo.Network;

/// <summary>Two stations with no other game station between them on some line. The order of the ends has no meaning.</summary>
/// <param name="Modes">What runs there; a metro does not pass the tram stops above it.</param>
public sealed record StationLink(string A, string B, TransitModes Modes)
{
    public bool Joins(string first, string second) => (A == first && B == second) || (A == second && B == first);
}
