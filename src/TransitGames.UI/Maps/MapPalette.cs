using MapsuiColor = Mapsui.Styles.Color;

namespace TransitGames.UI.Maps;

/// <summary>Map layer colours, read from the app resources (TransitGames.UI/Themes/Colors.xaml, keys "Map*").</summary>
public static class MapPalette
{
    public const string PossibleArea = "MapPossibleArea";
    public const string EliminatedArea = "MapEliminatedArea";
    public const string GameAreaOutline = "MapGameAreaOutline";
    public const string Station = "MapStation";
    public const string StationExcluded = "MapStationExcluded";
    public const string HidingZone = "MapHidingZone";
    public const string OwnPosition = "MapOwnPosition";
    public const string Target = "MapTarget";
    public const string TargetCaptured = "MapTargetCaptured";
    public const string TargetZone = "MapTargetZone";
    public const string FinalTarget = "MapFinalTarget";
    public const string Track = "MapTrack";
    public const string Teammate = "MapTeammate";
    public const string Opponent = "MapOpponent";

    /// <summary>Lines of the network that belong to nobody.</summary>
    public const string Network = "MapNetwork";

    /// <summary>The way worked out for the player.</summary>
    public const string Route = "MapRoute";

    /// <summary>Colours of two teams playing for the same stations.</summary>
    public static IReadOnlyList<string> TeamColors { get; } = ["MapTeam1", "MapTeam2"];

    /// <summary>Colours that tell players apart (Tag: destinations and win zones); more players start over.</summary>
    public static IReadOnlyList<string> PlayerColors { get; } =
        ["MapPlayer1", "MapPlayer2", "MapPlayer3", "MapPlayer4", "MapPlayer5", "MapPlayer6"];

    public static string PlayerColor(int index) => PlayerColors[Math.Max(0, index) % PlayerColors.Count];

    public static MapsuiColor Get(string key, double? alpha = null)
    {
        var color = Application.Current?.Resources.TryGetValue(key, out var value) == true && value is Color c
            ? c
            : Colors.Magenta; // missing key: loud on purpose
        return new MapsuiColor(
            (int)(color.Red * 255),
            (int)(color.Green * 255),
            (int)(color.Blue * 255),
            (int)((alpha ?? color.Alpha) * 255));
    }
}
