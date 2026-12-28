using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TransitGames.Games.HideAndSeek.Curses;
using TransitGames.Games.HideAndSeek.Maui.Services;
using TransitGames.Games.HideAndSeek.Resources;
using TransitGames.UI.Services;

namespace TransitGames.Games.HideAndSeek.Maui.ViewModels;

public sealed record CurseRow(string Sum, string Title, string Text);

/// <summary>The hider buys dice here; everybody can read the table of disruptions.</summary>
public sealed partial class DiceViewModel : ObservableObject
{
    /// <summary>More dice only add to sums that are already at the end of the table.</summary>
    private const int MaxDice = 10;
    private const int GoodSum = 17;

    private readonly HideAndSeekController _game;
    private readonly INavigationService _navigation;
    private readonly PageTicker _ticker;
    private int _affordable;

    public DiceViewModel(HideAndSeekController game, INavigationService navigation)
    {
        _game = game;
        _navigation = navigation;
        _ticker = new PageTicker(game, Refresh, Refresh);
    }

    [ObservableProperty]
    public partial bool IsHider { get; set; }

    [ObservableProperty]
    public partial int Coins { get; set; }

    [ObservableProperty]
    public partial int Dice { get; set; }

    [ObservableProperty]
    public partial string DiceText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string OddsText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBlock), nameof(CanRoll))]
    public partial string? BlockText { get; set; }

    public bool HasBlock => BlockText is not null;

    public bool CanRoll => BlockText is null;

    [ObservableProperty]
    public partial IReadOnlyList<CurseRow> Curses { get; set; } = [];

    public void OnAppearing()
    {
        if (_game.Session is { } session)
        {
            var all = session.Settings.Curses.Curses;
            Curses = [.. all.Select((c, i) => new CurseRow(
                i == all.Count - 1 ? $"{c.Sum}+" : all[i + 1].Sum - c.Sum > 1 ? $"{c.Sum}–{all[i + 1].Sum - 1}" : $"{c.Sum}",
                c.LocalizedTitle,
                c.LocalizedText(session.Settings)))];
        }

        _ticker.Start();
        Dice = Math.Max(1, _affordable); // all of them: a higher sum is always worse for the seekers
        Refresh();
    }

    public void OnDisappearing() => _ticker.Stop();

    private void Refresh()
    {
        if (_game.Session is not { } session)
        {
            return;
        }

        IsHider = session.IsHider;
        Coins = session.CurrentRound is { } round ? session.Coins(round.Index) : 0;
        _affordable = Math.Min(MaxDice, Coins / session.Settings.DiePrice);
        Dice = Math.Clamp(Dice, 1, Math.Max(1, _affordable));
        DiceText = string.Format(HideAndSeekStrings.DiceCountFormat, Dice, HideAndSeekTexts.Coins(Dice * session.Settings.DiePrice));
        var best = session.Settings.Curses.Curses[^1].Sum;
        OddsText = string.Format(HideAndSeekStrings.DiceOddsFormat, Dice, Math.Min(Dice * 6, 60), GoodSum, DiceOdds.AtLeast(Dice, GoodSum), best, DiceOdds.AtLeast(Dice, best));
        BlockText = session.CanRoll(Dice, _game.Now) switch
        {
            RollBlock.NotEnoughCoins => string.Format(HideAndSeekStrings.DiceTooExpensiveFormat, HideAndSeekTexts.Coins(session.Settings.DiePrice)),
            RollBlock.OpenQuestion => HideAndSeekStrings.DiceOpenQuestion,
            RollBlock.WrongPhase => HideAndSeekStrings.BlockWrongPhase,
            _ => null,
        };
    }

    [RelayCommand]
    private void More()
    {
        Dice++;
        Refresh();
    }

    [RelayCommand]
    private void Fewer()
    {
        Dice--;
        Refresh();
    }

    /// <summary>The roll itself plays on the map screen.</summary>
    [RelayCommand]
    private async Task RollAsync()
    {
        if (CanRoll)
        {
            _ticker.Stop();
            await _game.RollAsync(Dice);
            await _navigation.GoBackAsync();
        }
    }
}
