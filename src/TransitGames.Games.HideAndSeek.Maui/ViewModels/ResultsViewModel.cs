using CommunityToolkit.Mvvm.ComponentModel;
using TransitGames.Games.HideAndSeek.Maui.Effects;
using TransitGames.Games.HideAndSeek.Maui.Services;
using TransitGames.Games.HideAndSeek.Resources;
using TransitGames.UI.Maps;

namespace TransitGames.Games.HideAndSeek.Maui.ViewModels;

public sealed record RoundRow(string Title, string Detail);

/// <summary>The standings as platforms (best run of every player) and the history of rounds. A running run counts live.</summary>
public sealed partial class ResultsViewModel : ObservableObject
{
    private readonly HideAndSeekController _game;
    private readonly PageTicker _ticker;

    public ResultsViewModel(HideAndSeekController game)
    {
        _game = game;
        _ticker = new PageTicker(game, Refresh, Refresh);
    }

    [ObservableProperty]
    public partial string Headline { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<PlatformsScene.Platform> Platforms { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<RoundRow> Rounds { get; set; } = [];

    public void OnAppearing() => _ticker.Start();

    public void OnDisappearing() => _ticker.Stop();

    private void Refresh()
    {
        if (_game.Session is not { } session)
        {
            return;
        }

        var now = _game.Now;
        Headline = HideAndSeekTexts.Headline(session, now);
        var standings = session.Standings(now);
        var longest = Math.Max(1, standings.Max(s => s.Best?.Time.TotalSeconds) ?? 1);
        var order = session.Players.Select(p => p.Id).ToList();
        var platforms = standings.Select(s => new PlatformsScene.Platform(
            s.Player.Id == session.LocalPlayerId ? $"{s.Player.Name} ({HideAndSeekStrings.You})" : s.Player.Name,
            s.Best is { } best ? HideAndSeekTexts.Duration(best.Time) : "–",
            (float)((s.Best?.Time.TotalSeconds ?? 0) / longest),
            MapPalette.PlayerColor(order.IndexOf(s.Player.Id)),
            s.Best?.IsRunning == true)).ToList();
        if (!platforms.SequenceEqual(Platforms))
        {
            Platforms = platforms;
        }

        var rounds = session.Rounds.Reverse().Select(r => new RoundRow(
            string.Format(HideAndSeekStrings.RoundRowFormat, r.Index + 1, session.NameOf(r.HiderId)),
            string.Format(HideAndSeekStrings.RoundRowDetailsFormat, HideAndSeekTexts.Duration(session.ScoreOf(r, now)), session.QuestionsOf(r.Index).Count, session.Rolls.Count(x => x.Round == r.Index))
                + (session.IsExpert && r.FoundAt is not null ? " · " + string.Format(HideAndSeekStrings.ResultsBonusFormat, HideAndSeekTexts.Minutes(session.BonusOf(r))) : string.Empty)
                + (r.Forced ? " · " + HideAndSeekStrings.EventFoundForced : string.Empty))).ToList();
        if (!rounds.SequenceEqual(Rounds))
        {
            Rounds = rounds;
        }
    }
}
