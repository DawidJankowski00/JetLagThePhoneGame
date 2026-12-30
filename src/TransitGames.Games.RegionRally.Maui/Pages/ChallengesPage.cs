using TransitGames.Games.RegionRally.Challenges;
using TransitGames.Games.RegionRally.Maui.Services;
using TransitGames.Games.RegionRally.Maui.Views;
using TransitGames.Games.RegionRally.Resources;
using TransitGames.UI.Effects;
using TransitGames.UI.Services;

namespace TransitGames.Games.RegionRally.Maui.Pages;

/// <summary>
/// The challenges as a departure board: the platform is the number of cards. A tapped row unfolds; during an exchange the
/// rows can be marked to go.
/// </summary>
public sealed class ChallengesPage : LivePage
{
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly HashSet<string> _marked = [];
    private string? _open;

    public ChallengesPage(RegionRallyController game, IDialogService dialogs, INavigationService navigation)
        : base(game)
    {
        (_dialogs, _navigation) = (dialogs, navigation);
        Title = RallyStrings.ChallengesTitle;
    }

    protected override string KeyOf(RegionRallySession session, DateTimeOffset now)
    {
        var board = session.Board;
        var team = board.Of(session.LocalTeam);
        var round = board.ExchangeAt(now)?.Number;
        return string.Join('|', string.Join(',', board.Slots), string.Join(',', team.Repeats), _open, string.Join(',', _marked), session.Phase(now), team.RegionId, team.IsOutside, team.IsHereOpen,
            round, round is { } r && board.HasVoted(session.LocalTeam, r), string.Join(',', board.Slots.Select(s => Wait(team, s, now))), board.Against(session.LocalTeam).Count(),
            RegionRallyController.OpenQuestion(session)?.Id);
    }

    protected override IEnumerable<View> Build(RegionRallySession session, DateTimeOffset now)
    {
        var board = session.Board;
        var team = board.Of(session.LocalTeam);
        var here = session.NameOf(team.RegionId);
        yield return Ui.Text(team.IsHereOpen ? string.Format(RallyStrings.ChallengesOpenFormat, here) : string.Format(RallyStrings.ChallengesLockedFormat, here), 15);

        var round = board.ExchangeAt(now);
        var votes = round is not null && session.Phase(now) != RallyPhase.Over && !board.HasVoted(session.LocalTeam, round.Number);
        if (votes)
        {
            yield return Ui.Card(new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    Ui.Text(RallyStrings.VoteTitle, 17, bold: true),
                    Ui.Text(string.Format(RallyStrings.VoteTextFormat, RallyTexts.LocalTime(round!.Closes)), 13),
                    Ui.Primary(string.Format(RallyStrings.VoteSendFormat, _marked.Count), () => VoteAsync(round.Number)),
                },
            });
        }
        else if (round is not null && board.HasVoted(session.LocalTeam, round.Number) && !board.HasVoted(session.RivalTeam, round.Number))
        {
            yield return Ui.Text(RallyStrings.VoteWaiting, 13);
        }

        _marked.IntersectWith(board.Slots);
        var rows = new VerticalStackLayout { Spacing = 2 };
        foreach (var id in board.Slots.Concat(team.Repeats))
        {
            if (session.ChallengeOf(id) is { } challenge)
            {
                rows.Add(Row(session, team, challenge, team.Repeats.Contains(id), votes, now));
                if (_open == id)
                {
                    rows.Add(Detail(session, team, challenge, now));
                }
            }
        }

        yield return new Border
        {
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            BackgroundColor = EffectColors.Ink,
            Padding = 8,
            Content = rows,
        };
        yield return Ui.Text(RallyStrings.ChallengesHint, 12);
    }

    private Grid Row(RegionRallySession session, TeamStatus team, RallyChallenge challenge, bool isRepeat, bool votes, DateTimeOffset now)
    {
        var row = new Grid { ColumnDefinitions = [new(44), new(), new(GridLength.Auto)], ColumnSpacing = 10, Padding = new Thickness(8, 9), BackgroundColor = Ui.Board };
        row.Add(new Border
        {
            BackgroundColor = EffectColors.Mint,
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 6 },
            HeightRequest = 36,
            VerticalOptions = LayoutOptions.Center,
            Content = new Label { Text = challenge.Cards.ToString(System.Globalization.CultureInfo.CurrentCulture), FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = EffectColors.Ink, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center },
        });
        var state = isRepeat ? RallyStrings.RowRepeat
            : IsClosed(session, challenge.Id) ? RallyStrings.RowClosed
            : Wait(team, challenge.Id, now) is { Length: > 0 } wait ? wait
            : challenge.Anywhere ? RallyStrings.RowAnywhere : string.Empty;
        var words = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { Ui.Text(challenge.LocalizedTitle.ToUpper(System.Globalization.CultureInfo.CurrentCulture), 16, bold: true, color: EffectColors.Paper) } };
        if (state.Length > 0)
        {
            words.Add(Ui.Text(state, 12, color: isRepeat || state == RallyStrings.RowAnywhere ? EffectColors.Mint : EffectColors.Coral));
        }

        row.Add(words, 1);
        if (votes && !isRepeat)
        {
            var mark = new CheckBox { IsChecked = _marked.Contains(challenge.Id), Color = EffectColors.Coral, VerticalOptions = LayoutOptions.Center };
            SemanticProperties.SetDescription(mark, string.Format(RallyStrings.VoteMarkFormat, challenge.LocalizedTitle));
            mark.CheckedChanged += (_, e) =>
            {
                if (!e.Value)
                {
                    _marked.Remove(challenge.Id);
                }
                else if (_marked.Count < 3)
                {
                    _marked.Add(challenge.Id);
                }

                Refresh(force: true);
            };
            row.Add(mark, 2);
        }
        else
        {
            row.Add(new Label { Text = _open == challenge.Id ? "▾" : "›", FontSize = 24, TextColor = EffectColors.Paper, VerticalOptions = LayoutOptions.Center }, 2);
        }

        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) =>
        {
            _open = _open == challenge.Id ? null : challenge.Id;
            Refresh(force: true);
        };
        row.GestureRecognizers.Add(tap);
        SemanticProperties.SetDescription(row, $"{challenge.LocalizedTitle}, {string.Format(RallyStrings.CardsFormat, challenge.Cards)}. {state}");
        return row;
    }

    private VerticalStackLayout Detail(RegionRallySession session, TeamStatus team, RallyChallenge challenge, DateTimeOffset now)
    {
        var box = new VerticalStackLayout { Padding = new Thickness(12, 10), Spacing = 8, BackgroundColor = EffectColors.Paper };
        box.Add(Ui.Text(challenge.LocalizedBody, 15, color: EffectColors.Ink));
        box.Add(Ui.Text(string.Format(RallyStrings.CardsFormat, challenge.Cards) + ". " + RallyTexts.Retry(challenge, session.Settings), 13, bold: true, color: EffectColors.Challenge));
        if (challenge.LocalizedSafety is { Length: > 0 } safety)
        {
            box.Add(Ui.Text("⚠️ " + safety, 13, color: EffectColors.Disruption));
        }

        if (session.Phase(now) != RallyPhase.Playing || team.IsOutside)
        {
            box.Add(Ui.Text(team.IsOutside ? RallyTexts.Problem(MoveProblem.Outside) : RallyTexts.Problem(session.Phase(now) == RallyPhase.Night ? MoveProblem.Night : MoveProblem.GameOver), 13, bold: true, color: EffectColors.Disruption));
            return box;
        }

        var can = session.Board.Check(session.CreateResult(challenge.Id, true, session.NextAt(now)));
        if (can != MoveProblem.None)
        {
            box.Add(Ui.Text(RallyTexts.Problem(can), 13, bold: true, color: EffectColors.Disruption));
            return box;
        }

        if (challenge.Tool != RallyTool.None)
        {
            box.Add(Ui.Primary(RallyStrings.ActionTool, () => _navigation.GoToAsync(RegionRallyUiModule.ToolRoute, new Dictionary<string, object> { ["challenge"] = challenge.Id })));
        }

        // The app judges these itself.
        if (challenge.Tool is not (RallyTool.Riddle or RallyTool.AskRivals or RallyTool.SecretPoint))
        {
            box.Add(Ui.Pair(
                Ui.Secondary(RallyStrings.ActionFailed, () => ReportAsync(challenge, false)),
                Ui.Primary(RallyStrings.ActionDone, () => ReportAsync(challenge, true))));
        }

        return box;
    }

    private async Task ReportAsync(RallyChallenge challenge, bool success)
    {
        if (!await _dialogs.ConfirmAsync(challenge.LocalizedTitle, success ? RallyStrings.DoneQuestion : RallyStrings.FailedQuestion))
        {
            return;
        }

        var problem = await Game.MakeAsync((s, at) => s.CreateResult(challenge.Id, success, at));
        if (problem != MoveProblem.None)
        {
            await _dialogs.AlertAsync(RallyStrings.CannotTitle, RallyTexts.Problem(problem));
        }
        else if (success)
        {
            await _navigation.GoBackAsync(); // the map shows what it brought
        }

        Refresh(force: true);
    }

    private async Task VoteAsync(int round)
    {
        if (!await _dialogs.ConfirmAsync(RallyStrings.VoteTitle, string.Format(RallyStrings.VoteQuestionFormat, _marked.Count)))
        {
            return;
        }

        var problem = await Game.MakeAsync((s, at) => new VoteMove(round, [.. _marked]) { Id = Guid.NewGuid(), At = at, Team = s.LocalTeam });
        if (problem != MoveProblem.None)
        {
            await _dialogs.AlertAsync(RallyStrings.CannotTitle, RallyTexts.Problem(problem));
        }

        Refresh(force: true);
    }

    private static bool IsClosed(RegionRallySession session, string id) =>
        session.Board.Against(session.LocalTeam).Any(e => e.Card.Kind == CardKind.ClosedTrack && e.ChallengeId == id);

    private static string Wait(TeamStatus team, string id, DateTimeOffset now) => !team.Waits.TryGetValue(id, out var until) || until <= now ? string.Empty
        : until == DateTimeOffset.MaxValue ? RallyStrings.RowNoMore
        : string.Format(RallyStrings.RowWaitFormat, RallyTexts.LocalTime(until));
}
