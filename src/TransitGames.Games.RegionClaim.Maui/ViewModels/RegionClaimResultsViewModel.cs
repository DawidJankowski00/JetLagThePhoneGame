using CommunityToolkit.Mvvm.ComponentModel;
using TransitGames.Core.Games;
using TransitGames.Games.RegionClaim.Maui.Services;
using TransitGames.Games.RegionClaim.Resources;

namespace TransitGames.Games.RegionClaim.Maui.ViewModels;

public sealed record TeamResult(string Name, string ColorKey, int Regions, string Detail);

public sealed record LogRow(string Icon, string Time, string Title, string Detail);

/// <summary>The standing, the replay of the whole game on the map and its log, the newest entry first.</summary>
public sealed partial class RegionClaimResultsViewModel(RegionClaimController game) : ObservableObject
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

    public RegionClaimSession? Session => game.Session;

    public void OnAppearing()
    {
        if (Session is not { } session)
        {
            return;
        }

        var now = game.Now;
        var isOver = session.Phase(now) == RegionClaimPhase.Over;
        Headline = RegionClaimTexts.Headline(session, now);
        TeamResults =
        [
            .. Teams.All.Select(t =>
            {
                var score = session.Board.Score(t);
                return new TeamResult(Teams.NameOf(t), RegionClaimViewModel.TeamColor(t), score.Regions,
                    string.Format(RegionClaimStrings.ResultsTeamFormat, score.Seals, score.Stolen, RegionClaimTexts.Area(score.AreaKm2), score.Spent, session.Settings.Currency));
            }),
        ];
        Log =
        [
            .. session.Board.Log.Reverse().Select(o =>
            {
                var time = RegionClaimTexts.LocalTime(o.Move.At);
                return RegionClaimTexts.Describe(session, o, isOver) is not { } entry ? null
                    : o.IsApplied ? new LogRow(entry.Icon, time, entry.Title, entry.Detail)
                    : new LogRow("↩️", time, entry.Title, RegionClaimStrings.LogRejected + " " + RegionClaimTexts.Problem(o.Problem));
            }).OfType<LogRow>(),
        ];
    }
}
