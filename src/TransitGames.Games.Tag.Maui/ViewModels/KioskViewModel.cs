using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TransitGames.Games.Tag.Coins;
using TransitGames.Games.Tag.Maui.Services;
using TransitGames.Games.Tag.PowerUps;
using TransitGames.Games.Tag.Resources;
using TransitGames.UI.Services;

namespace TransitGames.Games.Tag.Maui.ViewModels;

/// <summary>Something the kiosk sells.</summary>
public sealed record KioskRow(string Icon, string Title, string Detail, string Price, ICommand Buy, bool IsAvailable)
{
    public bool HasDetail => Detail.Length > 0;

    public double Opacity => IsAvailable ? 1 : 0.45;
}

/// <summary>Where the runner spends coins: tickets by the minute and extras. A purchase leads back to the game.</summary>
public sealed partial class KioskViewModel : ObservableObject
{
    private readonly TagController _game;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;

    public KioskViewModel(TagController game, IDialogService dialogs, INavigationService navigation)
    {
        _game = game;
        _dialogs = dialogs;
        _navigation = navigation;
    }

    [ObservableProperty]
    public partial string BalanceText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<KioskRow> Tickets { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<KioskRow> Extras { get; set; } = [];

    public void OnAppearing()
    {
        if (_game.Session is not { } session)
        {
            return;
        }

        var now = _game.Now;
        BalanceText = string.Format(TagStrings.KioskBalanceFormat, TagTexts.Coins(session.Balance(session.LocalPlayerId)));
        Tickets = [.. Enum.GetValues<TransportMode>().Select(mode =>
        {
            var minute = session.QuoteRide(mode, 1, now);
            return new KioskRow(
                Icon(mode),
                TagTexts.Transport(mode),
                string.Empty,
                string.Format(TagStrings.PricePerMinuteFormat, minute.Fare),
                new AsyncRelayCommand(() => BuyTicketAsync(mode)),
                minute.IsAllowed);
        })];
        Extras = [.. Enum.GetValues<PowerUpKind>().Select(kind =>
        {
            var quote = session.QuotePowerUp(kind, now);
            return new KioskRow(
                Icon(kind),
                TagTexts.PowerUp(kind),
                TagTexts.PowerUpDetail(kind, session.Settings.PowerUpDuration),
                TagTexts.Coins(quote.Price),
                new AsyncRelayCommand(() => BuyPowerUpAsync(kind)),
                quote.IsAllowed);
        })];
    }

    private async Task BuyTicketAsync(TransportMode mode)
    {
        if (_game.Session is not { } session)
        {
            return;
        }

        // Bans and vetoes do not depend on the length: say so before asking for it.
        if (session.QuoteRide(mode, 1, _game.Now) is { IsAllowed: false, Denial: not RideDenial.NotEnoughCoins } refused)
        {
            await _dialogs.AlertAsync(TagStrings.RideDeniedTitle, Reason(session, refused));
            return;
        }

        var text = await _dialogs.PromptAsync(TagTexts.Transport(mode), TagStrings.RideMinutesPrompt, keyboard: Keyboard.Numeric);
        if (text is null)
        {
            return;
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.CurrentCulture, out var minutes) || minutes is < 1 or > FareCalculator.MaxMinutes)
        {
            await _dialogs.AlertAsync(TagTexts.Transport(mode), TagStrings.RideMinutesInvalid);
            return;
        }

        var quote = session.QuoteRide(mode, minutes, _game.Now);
        if (!quote.IsAllowed)
        {
            await _dialogs.AlertAsync(TagStrings.RideDeniedTitle, Reason(session, quote));
            return;
        }

        var left = session.Balance(session.LocalPlayerId) - quote.Fare;
        if (await _dialogs.ConfirmAsync(TagTexts.Transport(mode), string.Format(TagStrings.RideConfirmFormat, TagTexts.Transport(mode), TagTexts.Minutes(minutes), quote.Fare, left)))
        {
            await _game.StartRideAsync(mode, minutes);
            await _navigation.GoBackAsync();
        }
    }

    private async Task BuyPowerUpAsync(PowerUpKind kind)
    {
        if (_game.Session is not { } session)
        {
            return;
        }

        var quote = session.QuotePowerUp(kind, _game.Now);
        if (!quote.IsAllowed)
        {
            await _dialogs.AlertAsync(TagTexts.PowerUp(kind), quote.Denial switch
            {
                PowerUpDenial.AlreadyActive => TagStrings.PowerUpDeniedActive,
                PowerUpDenial.NotEnoughCoins => string.Format(TagStrings.PowerUpDeniedCoinsFormat, quote.Price, session.Balance(session.LocalPlayerId)),
                _ => TagStrings.PowerUpDeniedPhase,
            });
            return;
        }

        var detail = TagTexts.PowerUpDetail(kind, session.Settings.PowerUpDuration);
        if (await _dialogs.ConfirmAsync(TagTexts.PowerUp(kind), string.Format(TagStrings.PowerUpBuyFormat, detail, quote.Price)))
        {
            await _game.BuyPowerUpAsync(kind);
            await _navigation.GoBackAsync();
        }
    }

    private string Reason(TagSession session, FareQuote quote) => quote.Denial switch
    {
        RideDenial.Veto => string.Format(TagStrings.RideDeniedVetoFormat, TagTexts.LocalTime(session.VetoEndsAt(_game.Now) ?? _game.Now)),
        RideDenial.UndecidedCurse => TagStrings.RideDeniedCurse,
        RideDenial.TransportBanned => TagStrings.RideDeniedBanned,
        RideDenial.NightBreak => string.Format(TagStrings.RideDeniedNightFormat, TagTexts.LocalTime(session.Settings.Clock.Next(_game.Now)?.Start ?? _game.Now)),
        _ => string.Format(TagStrings.RideDeniedCoinsFormat, quote.Fare, session.Balance(session.LocalPlayerId)),
    };

    private static string Icon(TransportMode mode) => mode switch
    {
        TransportMode.Bus => "🚌",
        TransportMode.Tram => "🚋",
        TransportMode.Metro => "🚇",
        TransportMode.Train => "🚆",
        TransportMode.HighSpeedTrain => "🚄",
        TransportMode.Ferry => "⛴️",
        TransportMode.Plane => "✈️",
        _ => "🚲",
    };

    private static string Icon(PowerUpKind kind) => kind switch
    {
        PowerUpKind.DoubleCard => "✌️",
        PowerUpKind.LocateChasers => "🔭",
        PowerUpKind.Stealth => "🚇",
        _ => "🚦",
    };
}
