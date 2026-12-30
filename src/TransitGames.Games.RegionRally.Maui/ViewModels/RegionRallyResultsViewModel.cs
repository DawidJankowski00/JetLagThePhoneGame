using CommunityToolkit.Mvvm.ComponentModel;
using TransitGames.Core.Games;
using TransitGames.Games.RegionRally.Maui.Services;
using TransitGames.Games.RegionRally.Resources;

namespace TransitGames.Games.RegionRally.Maui.ViewModels;

public sealed record TeamResult(string Name, string ColorKey, string Left, string Detail);

public sealed record LogRow(string Icon, string Time, string Title, string Detail);

/// <summary>The standing, the replay of the race on the map and its log, the newest entry first.</summary>
public sealed partial class RegionRallyResultsViewModel(RegionRallyController game) : ObservableObject
{
    [ObservableProperty]
    public partial string Headline { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<TeamResult> TeamResults { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<LogRow> Log { get; set; } = [];

    /// <summary>What the replay shows now.</summary>
    [ObservableProperty]
    public partial string ReplayText { get; set; } = string.Empty;

    public RegionRallySession? Session => game.Session;

    public void OnAppearing()
    {
        if (Session is not { } session)
        {
            return;
        }

        var board = session.Board;
        Headline = RallyTexts.Headline(session, game.Now);
        TeamResults =
        [
            .. Teams.All.Select(t =>
            {
                var team = board.Of(t);
                return new TeamResult(Teams.NameOf(t), RegionRallyViewModel.TeamColor(t), board.Winner == t ? "🏁" : $"{board.RegionsLeft(t)}",
                    string.Format(RallyStrings.ResultsTeamFormat, team.Opened.Count, team.Challenges, team.Passes, team.Hand.Count));
            }),
        ];
        Log =
        [
            .. board.Facts.Reverse().Select(f => RallyTexts.Describe(session, f) is { } entry ? new LogRow(entry.Icon, RallyTexts.LocalTime(f.At), entry.Title, entry.Detail) : null).OfType<LogRow>(),
        ];
    }
}
