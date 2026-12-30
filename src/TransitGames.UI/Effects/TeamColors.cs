using TransitGames.Core.Games;

namespace TransitGames.UI.Effects;

/// <summary>Colours of the teams in the effects; lighter than on the map, because the background is dark.</summary>
public static class TeamColors
{
    public static readonly Color First = Color.FromArgb("#FFFFB74D");
    public static readonly Color Second = Color.FromArgb("#FF4DD0C0");
    public static readonly Color Dark = Color.FromArgb("#FF0B2A2A");

    public static Color Of(string team) => team == Teams.First ? First : Second;
}
