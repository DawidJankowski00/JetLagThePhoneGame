using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TransitGames.Games.HideAndSeek.Cards;
using TransitGames.Games.HideAndSeek.Curses;
using TransitGames.Games.HideAndSeek.Maui.Services;
using TransitGames.Games.HideAndSeek.Resources;
using TransitGames.UI.Effects;
using TransitGames.UI.Services;

namespace TransitGames.Games.HideAndSeek.Maui.ViewModels;

/// <summary>How a card looks: a luggage tag with a sign, a word and the colour of its kind.</summary>
public static class CardLook
{
    private static readonly Color BonusColor = Color.FromArgb("#FFFFC857");

    public static Color ColorOf(CardDefinition card) => card.IsBonus ? BonusColor : card.Kind == CardKind.Curse ? EffectColors.Coral : EffectColors.Mint;

    /// <summary>The length of a bonus (unknown until the end for a random one), or a sign.</summary>
    public static string SignOf(CardDefinition card, HandCard held) => card.Kind switch
    {
        CardKind.Bonus => $"+{held.Minutes}",
        CardKind.RandomBonus => "+?",
        CardKind.Refusal => "🚫",
        CardKind.Swap => "🔀",
        CardKind.Copy => "🎫",
        CardKind.Trade => "♻️",
        CardKind.Room => "🧳",
        _ => "⚠️",
    };

    public static string TitleOf(CardDefinition card, HandCard held) =>
        card.Kind == CardKind.Bonus ? $"{card.LocalizedTitle} +{HideAndSeekTexts.Minutes(TimeSpan.FromMinutes(held.Minutes))}" : card.LocalizedTitle;

    public static string TextOf(CardDefinition card, HideAndSeekSettings settings) =>
        string.Join("\n", new[] { card.Curse?.LocalizedText(settings) ?? card.LocalizedText, CostOf(card) }.Where(t => !string.IsNullOrEmpty(t)));

    private static string? CostOf(CardDefinition card) => card.DiscardAll ? HideAndSeekStrings.CardCostAll
        : card.Discard > 0 ? string.Format(HideAndSeekStrings.CardCostFormat, card.Discard)
        : null;
}

public sealed partial class CardTile(HandCard held, CardDefinition card) : ObservableObject
{
    public HandCard Held => held;

    public CardDefinition Card => card;

    public string Sign { get; } = CardLook.SignOf(card, held);

    public string Title => card.LocalizedTitle;

    public Color Color { get; } = CardLook.ColorOf(card);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Outline), nameof(Offset))]
    public partial bool IsSelected { get; set; }

    public Color Outline => IsSelected ? EffectColors.Disruption : Colors.Transparent;

    public double Offset => IsSelected ? -6 : 0;
}

public sealed record DeckRow(string Count, string Title, string Text, Color Color);

/// <summary>
/// The hider's cards in the expert mode: choosing from a draw, making room, and playing. Everybody can read the deck.
/// </summary>
public sealed partial class HandViewModel : ObservableObject
{
    private readonly HideAndSeekController _game;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly PageTicker _ticker;
    private CardTile? _paying;
    private string _shown = string.Empty;

    public HandViewModel(HideAndSeekController game, IDialogService dialogs, INavigationService navigation)
    {
        _game = game;
        _dialogs = dialogs;
        _navigation = navigation;
        _ticker = new PageTicker(game, static () => { }, Refresh);
    }

    [ObservableProperty]
    public partial bool IsHider { get; set; }

    [ObservableProperty]
    public partial bool IsChoosing { get; set; }

    /// <summary>A card is about to be played and still has to be paid for.</summary>
    [ObservableProperty]
    public partial bool IsPaying { get; set; }

    /// <summary>What to do now: choose from a draw or pay for a card.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTask))]
    public partial string? TaskText { get; set; }

    public bool HasTask => TaskText is not null;

    /// <summary>What the drawn card tapped last does.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetail))]
    public partial string? DetailText { get; set; }

    public bool HasDetail => DetailText is not null;

    [ObservableProperty]
    public partial string ConfirmText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool CanConfirm { get; set; }

    [ObservableProperty]
    public partial string HandText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DeckText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<CardTile> Drawn { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<CardTile> Hand { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<DeckRow> Deck { get; set; } = [];

    public void OnAppearing()
    {
        if (_game.Session is { } session)
        {
            var deck = session.Settings.Deck;
            DeckText = string.Format(HideAndSeekStrings.DeckFormat, deck.Size);
            Deck = [.. deck.Cards.Select(c => new DeckRow(
                $"{c.Count}×",
                CardLook.TitleOf(c, new HandCard(Guid.Empty, c.Id, session.Settings.BonusMinutes(c.Minutes))),
                CardLook.TextOf(c, session.Settings),
                CardLook.ColorOf(c)))];
        }

        _shown = string.Empty;
        _ticker.Start();
    }

    public void OnDisappearing() => _ticker.Stop();

    private void Refresh()
    {
        if (_game.Session is not { } session)
        {
            return;
        }

        IsHider = session.IsHider;
        var key = $"{session.IsHider}|{session.OpenDraw?.Id}|{string.Join(',', session.Hand.Select(c => c.Id))}";
        if (key == _shown)
        {
            return;
        }

        _shown = key;
        _paying = null;
        IReadOnlyList<CardTile> Tiles(IEnumerable<HandCard> cards) =>
            session.IsHider ? [.. cards.Select(c => (Held: c, Card: session.Settings.Deck.Find(c.CardId))).Where(x => x.Card is not null).Select(x => new CardTile(x.Held, x.Card!))] : [];
        Hand = Tiles(session.Hand);
        Drawn = Tiles(session.OpenDraw?.Cards ?? []);
        DetailText = null;
        if (session.OpenDraw is { } draw && draw.Keep >= draw.Cards.Count && Drawn.Count > 0)
        {
            // Nothing to choose from: all of them are kept unless the hider takes one back.
            foreach (var tile in Drawn)
            {
                tile.IsSelected = true;
            }

            DetailText = Describe(Drawn[^1], session);
        }

        HandText = string.Format(HideAndSeekStrings.HandFormat, session.Hand.Count, session.HandLimit, BonusText(session));
        UpdateTask();
    }

    /// <summary>The bonuses the hider already knows; "+ ?" when a die decides about more.</summary>
    public static string BonusText(HideAndSeekSession session)
    {
        bool Is(HandCard card, CardKind kind) => session.Settings.Deck.Find(card.CardId)?.Kind == kind;
        var known = TimeSpan.FromMinutes(session.Hand.Where(c => Is(c, CardKind.Bonus)).Sum(c => c.Minutes));
        return HideAndSeekTexts.Minutes(known) + (session.Hand.Any(c => Is(c, CardKind.RandomBonus) || Is(c, CardKind.Copy)) ? " + ?" : string.Empty);
    }

    private void UpdateTask()
    {
        IsPaying = _paying is not null;
        if (_game.Session is not { IsHider: true } session)
        {
            (IsChoosing, TaskText) = (false, null);
            return;
        }

        var thrown = Hand.Count(t => t.IsSelected);
        if (session.OpenDraw is { } draw)
        {
            var kept = Drawn.Count(t => t.IsSelected);
            var tooMany = Hand.Count - thrown + kept - session.HandLimit;
            IsChoosing = true;
            TaskText = string.Format(HideAndSeekStrings.HandChooseFormat, draw.Keep, draw.Cards.Count)
                + (tooMany > 0 ? "\n" + string.Format(HideAndSeekStrings.HandFullFormat, tooMany) : string.Empty);
            ConfirmText = string.Format(HideAndSeekStrings.HandKeepFormat, kept);
            CanConfirm = kept <= draw.Keep && tooMany <= 0;
        }
        else if (_paying is { } paying)
        {
            IsChoosing = false;
            TaskText = string.Format(HideAndSeekStrings.HandPayFormat, paying.Title, paying.Card.Discard);
            ConfirmText = HideAndSeekStrings.CardPlay;
            CanConfirm = thrown == paying.Card.Discard;
        }
        else
        {
            (IsChoosing, TaskText) = (false, null);
        }
    }

    [RelayCommand]
    private void ToggleDrawn(CardTile tile)
    {
        // Choosing one more than allowed replaces the first choice: with "1 of 2" a tap simply changes the card.
        if (!tile.IsSelected && _game.Session?.OpenDraw is { } draw && Drawn.Count(t => t.IsSelected) >= draw.Keep && Drawn.FirstOrDefault(t => t.IsSelected) is { } first)
        {
            first.IsSelected = false;
        }

        tile.IsSelected = !tile.IsSelected;
        DetailText = _game.Session is { } session ? Describe(tile, session) : null;
        UpdateTask();
    }

    private static string Describe(CardTile tile, HideAndSeekSession session) =>
        $"{CardLook.TitleOf(tile.Card, tile.Held)}: {CardLook.TextOf(tile.Card, session.Settings)}";

    [RelayCommand]
    private async Task TapHandAsync(CardTile tile)
    {
        if (_game.Session is not { } session)
        {
            return;
        }

        if (session.OpenDraw is not null || _paying is not null)
        {
            if (tile != _paying)
            {
                tile.IsSelected = !tile.IsSelected;
                UpdateTask();
            }

            return;
        }

        var title = CardLook.TitleOf(tile.Card, tile.Held);
        var text = CardLook.TextOf(tile.Card, session.Settings);
        if (Describe(session.CanPlay(tile.Held, _game.Now)) is { } block)
        {
            await _dialogs.AlertAsync(title, tile.Card.IsBonus ? text : $"{text}\n\n{block}");
            return;
        }

        if (!await _dialogs.ConfirmAsync(title, text, HideAndSeekStrings.CardPlay, HideAndSeekStrings.Cancel))
        {
            return;
        }

        if (tile.Card is { Discard: > 0, DiscardAll: false } && session.Hand.Count - 1 > tile.Card.Discard)
        {
            _paying = tile;
            UpdateTask();
            return;
        }

        await PlayAsync(tile, tile.Card.Discard > 0 ? [.. Hand.Where(t => t != tile).Select(t => t.Held.Id)] : []);
    }

    [RelayCommand]
    private async Task ConfirmAsync()
    {
        if (!CanConfirm || _game.Session is not { } session)
        {
            return;
        }

        IReadOnlyList<Guid> thrown = [.. Hand.Where(t => t.IsSelected).Select(t => t.Held.Id)];
        if (session.OpenDraw is not { } draw)
        {
            if (_paying is { } paying)
            {
                await PlayAsync(paying, thrown);
            }

            return;
        }

        IReadOnlyList<Guid> kept = [.. Drawn.Where(t => t.IsSelected).Select(t => t.Held.Id)];
        if ((kept.Count == draw.Keep || await _dialogs.ConfirmAsync(HideAndSeekStrings.HandTitle, string.Format(HideAndSeekStrings.HandKeepFewerFormat, kept.Count, draw.Keep)))
            && session.CanKeep(kept, thrown))
        {
            await _game.KeepAsync(kept, thrown);
        }
    }

    [RelayCommand]
    private void CancelPaying()
    {
        _paying = null;
        foreach (var tile in Hand)
        {
            tile.IsSelected = false;
        }

        UpdateTask();
    }

    private async Task PlayAsync(CardTile tile, IReadOnlyList<Guid> discarded)
    {
        if (_game.Session is not { } session)
        {
            return;
        }

        HandCard? target = null;
        if (tile.Card.Kind == CardKind.Copy)
        {
            var targets = session.CopyTargets(tile.Held);
            var names = targets.Select(t => CardLook.TitleOf(session.Settings.Deck.Find(t.CardId)!, t)).ToList();
            if (await _dialogs.ChooseAsync(HideAndSeekStrings.CardCopyWhich, [.. names.Distinct()], HideAndSeekStrings.Cancel) is not { } name || names.IndexOf(name) is not (>= 0 and var index))
            {
                return;
            }

            target = targets[index];
        }

        int? number = null;
        if (tile.Card.Curse is { AsksHider: true } curse)
        {
            var text = await _dialogs.PromptAsync(tile.Title, string.Format(HideAndSeekStrings.CardNumberFormat, curse.MaxNumber), keyboard: Keyboard.Numeric);
            if (!int.TryParse(text, out var value) || value < 1 || value > curse.MaxNumber)
            {
                CancelPaying();
                return;
            }

            number = value;
        }

        if (await _game.PlayAsync(tile.Held, discarded, target, number) && tile.Card.Kind is CardKind.Curse or CardKind.Refusal or CardKind.Swap)
        {
            await _navigation.GoBackAsync(); // what it does shows on the map screen
        }
    }

    internal static string? Describe(PlayBlock block) => block switch
    {
        PlayBlock.None => null,
        PlayBlock.OpenDraw => HideAndSeekStrings.CardBlockDraw,
        PlayBlock.NoQuestion => HideAndSeekStrings.CardBlockNoQuestion,
        PlayBlock.OpenQuestion => HideAndSeekStrings.DiceOpenQuestion,
        PlayBlock.NothingToSwap => HideAndSeekStrings.CardBlockNothingToSwap,
        PlayBlock.TooFewCards => HideAndSeekStrings.CardBlockTooFew,
        PlayBlock.StillActive => HideAndSeekStrings.CardBlockActive,
        _ => HideAndSeekStrings.BlockWrongPhase,
    };
}
