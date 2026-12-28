using System.Windows.Input;

namespace TransitGames.UI.ViewModels;

/// <summary>A line of a game's info panel (coins, zone, disruption, player...).</summary>
public sealed record InfoRow(string Icon, string Title, string Detail);

/// <summary>A button of a game's action panel; the set depends on the role and the phase.</summary>
public sealed record PanelAction(string Text, ICommand Command, bool IsPrimary = false, bool IsEnabled = true)
{
    public bool IsSecondary => !IsPrimary;
}

/// <summary>An item of a picker in the settings of a game.</summary>
public sealed record SettingsChoice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}
