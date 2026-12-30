using TransitGames.Core.Resources;

namespace TransitGames.Core.Games;

/// <summary>The two teams of games in which both sides do the same; the ids are roles, also on the server.</summary>
public static class Teams
{
    public const string First = "team-1";
    public const string Second = "team-2";

    public static IReadOnlyList<string> All { get; } = [First, Second];

    /// <summary>Both teams see each other. In the other games sharing stays one-way.</summary>
    public static LocationSharingPolicy SeeEachOther { get; } = new([new LocationSharingRule(First, Second), new LocationSharingRule(Second, First)]);

    public static string Rival(string team) => team == First ? Second : First;

    public static string NameOf(string team) => team == First ? CoreStrings.TeamFirst : CoreStrings.TeamSecond;
}
