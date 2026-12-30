using TransitGames.Core.Games;
using CommunityToolkit.Mvvm.ComponentModel;
using TransitGames.Games.StationControl.Maui.Services;
using TransitGames.Games.StationControl.Resources;

namespace TransitGames.Games.StationControl.Maui.ViewModels;

public sealed record TeamResult(string Name, string ColorKey, int Stations, int Chips, string Challenges, int Taken);

public sealed record LogRow(string Icon, string Time, string Title, string Detail);

/// <summary>The standing, the chart of the whole game and its log, the newest entry first.</summary>
public sealed partial class StationControlResultsViewModel(StationControlController game) : ObservableObject
{
    [ObservableProperty]
    public partial string Headline { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<TeamResult> TeamResults { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<LogRow> Log { get; set; } = [];

    public IReadOnlyList<ScorePoint> History { get; private set; } = [];

    public DateTimeOffset End { get; private set; }

    public void OnAppearing()
    {
        if (game.Session is not { } session)
        {
            return;
        }

        var now = game.Now;
        var board = session.Board;
        Headline = StationControlTexts.Headline(session, now);
        TeamResults =
        [
            .. Teams.All.Select((t, i) => new TeamResult(
                StationControlTexts.Team(t), TransitGames.UI.Maps.MapPalette.TeamColors[i], board.Score(t).Stations, board.Score(t).Chips,
                $"{board.Score(t).ChallengesDone} / {board.Score(t).ChallengesDone + board.Score(t).ChallengesFailed}", board.Score(t).Taken)),
        ];
        History = board.History;
        End = now < board.EndsAt ? now : board.EndsAt;
        Log =
        [
            .. board.Log.Reverse().Select(o =>
            {
                var time = StationControlTexts.LocalTime(o.Move.At);
                return StationControlTexts.Describe(session, o) is not { } entry ? null
                    : o.IsApplied ? new LogRow(entry.Icon, time, entry.Title, entry.Detail)
                    : new LogRow("↩️", time, entry.Title, StationControlStrings.LogRejected + " " + StationControlTexts.Problem(o.Problem));
            }).OfType<LogRow>(),
        ];
    }
}
