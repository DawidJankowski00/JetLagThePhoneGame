using System.Security.Cryptography;

namespace TransitGames.Games.StationControl.Tools;

/// <summary>
/// Everything drawn in a tool follows from the game, the challenge and the team, so opening it again does not draw anew.
/// </summary>
public static class ToolSeed
{
    public static Random For(Guid sessionId, int site, string team)
    {
        var hash = SHA256.HashData([.. sessionId.ToByteArray(), .. BitConverter.GetBytes(site), .. System.Text.Encoding.UTF8.GetBytes(team)]);
        return new Random(BitConverter.ToInt32(hash));
    }
}
