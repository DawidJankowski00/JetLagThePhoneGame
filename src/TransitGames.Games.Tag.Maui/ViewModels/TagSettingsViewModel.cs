using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TransitGames.Games.Tag.Cards;
using TransitGames.Games.Tag.Coins;
using TransitGames.Games.Tag.Destinations;
using TransitGames.Games.Tag.PowerUps;
using TransitGames.Games.Tag.Resources;
using TransitGames.UI.Services;

namespace TransitGames.Games.Tag.Maui.ViewModels;

public sealed record SettingsChoice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// Edits <see cref="TagSettings"/> in place (new-game wizard): the kind of game (sets everything), times, night break,
/// coins, ticket and kiosk prices, how destinations are chosen, and the card deck.
/// </summary>
public sealed partial class TagSettingsViewModel : ObservableObject
{
    private const int MaxPrice = 100_000;

    private readonly TagSettings _settings;
    private readonly IDialogService _dialogs;
    private readonly ITextFilePicker _files;
    private readonly ILogger<TagSettingsViewModel> _logger;

    public TagSettingsViewModel(TagSettings settings, IDialogService dialogs, ITextFilePicker files, ILogger<TagSettingsViewModel> logger)
    {
        _settings = settings;
        _dialogs = dialogs;
        _files = files;
        _logger = logger;
        UpdateDeck();
    }

    public IReadOnlyList<SettingsChoice<TagPreset>> Presets { get; } =
        [.. Enum.GetValues<TagPreset>().Select(p => new SettingsChoice<TagPreset>(p, TagTexts.Preset(p)))];

    public IReadOnlyList<SettingsChoice<TimeSpan>> GameDurations { get; } = Minutes(60, 120, 180, 240, 300, 360, 480, 720, 1440, 2880, 4320);
    public IReadOnlyList<SettingsChoice<TimeSpan>> HeadStarts { get; } = Minutes(5, 10, 15, 20, 30, 45, 60);
    public IReadOnlyList<SettingsChoice<TimeSpan>> VetoDurations { get; } = Minutes(5, 10, 15, 20, 30, 45);
    public IReadOnlyList<SettingsChoice<TimeSpan>> PowerUpDurations { get; } = Minutes(3, 5, 10, 15, 20);
    public IReadOnlyList<SettingsChoice<int>> Coins { get; } =
        [.. new[] { 50, 100, 150, 200, 300, 500, 1000, 1500, 2000, 3000 }.Select(n => new SettingsChoice<int>(n, TagTexts.Coins(n)))];
    public IReadOnlyList<SettingsChoice<int>> RewardPercents { get; } =
        [.. new[] { 10, 20, 30, 50, 75, 100 }.Select(n => new SettingsChoice<int>(n, $"{n}%"))];
    public IReadOnlyList<SettingsChoice<double>> DestinationRadii { get; } = Meters(50, 100, 150, 250, 500);
    public IReadOnlyList<SettingsChoice<double>> MinDistances { get; } = Meters(0, 500, 1000, 2000, 3000, 5000, 20_000, 50_000, 100_000);
    public IReadOnlyList<SettingsChoice<double>> MaxDistances { get; } =
        [new(0, TagStrings.SettingsNoLimit), .. Meters(3000, 5000, 8000, 10_000, 15_000, 20_000, 100_000, 300_000)];
    public IReadOnlyList<SettingsChoice<double>> Spacings { get; } = Meters(0, 300, 500, 1000, 2000, 3000, 20_000, 50_000, 100_000);
    public IReadOnlyList<SettingsChoice<DestinationMode>> DestinationModes { get; } =
        [.. Enum.GetValues<DestinationMode>().Select(m => new SettingsChoice<DestinationMode>(m, TagTexts.DestinationMode(m)))];

    /// <summary>Choosing a kind of game resets every value below it.</summary>
    public SettingsChoice<TagPreset>? SelectedPreset
    {
        get => Presets.First(p => p.Value == _settings.Preset);
        set
        {
            if (value is not null && value.Value != _settings.Preset)
            {
                _settings.ApplyPreset(value.Value);
                OnPropertyChanged(string.Empty); // all of them
            }
        }
    }

    public SettingsChoice<TimeSpan>? SelectedGameDuration
    {
        get => Closest(GameDurations, _settings.GameDuration);
        set => Set(value, v => _settings.GameDuration = v);
    }

    public SettingsChoice<TimeSpan>? SelectedHeadStart
    {
        get => Closest(HeadStarts, _settings.HeadStart);
        set => Set(value, v => _settings.HeadStart = v);
    }

    public SettingsChoice<TimeSpan>? SelectedVeto
    {
        get => Closest(VetoDurations, _settings.VetoDuration);
        set => Set(value, v => _settings.VetoDuration = v);
    }

    public SettingsChoice<TimeSpan>? SelectedPowerUpDuration
    {
        get => Closest(PowerUpDurations, _settings.PowerUpDuration);
        set => Set(value, v => _settings.PowerUpDuration = v);
    }

    public SettingsChoice<int>? SelectedStartingCoins
    {
        get => Coins.MinBy(c => Math.Abs(c.Value - _settings.StartingCoins));
        set => Set(value, v => _settings.StartingCoins = v);
    }

    public SettingsChoice<int>? SelectedRewardPercent
    {
        get => RewardPercents.MinBy(c => Math.Abs(c.Value - _settings.RewardPercent));
        set => Set(value, v => _settings.RewardPercent = v);
    }

    public SettingsChoice<DestinationMode>? SelectedDestinationMode
    {
        get => DestinationModes.First(m => m.Value == _settings.DestinationMode);
        set
        {
            Set(value, v => _settings.DestinationMode = v);
            OnPropertyChanged(nameof(IsRandomDestinations));
        }
    }

    public SettingsChoice<double>? SelectedDestinationRadius
    {
        get => Closest(DestinationRadii, _settings.DestinationRadiusMeters);
        set => Set(value, v => _settings.DestinationRadiusMeters = v);
    }

    public SettingsChoice<double>? SelectedMinDistance
    {
        get => Closest(MinDistances, _settings.DestinationMinDistanceMeters);
        set => Set(value, v => _settings.DestinationMinDistanceMeters = v);
    }

    public SettingsChoice<double>? SelectedMaxDistance
    {
        get => Closest(MaxDistances, _settings.DestinationMaxDistanceMeters);
        set => Set(value, v => _settings.DestinationMaxDistanceMeters = v);
    }

    public SettingsChoice<double>? SelectedSpacing
    {
        get => Closest(Spacings, _settings.DestinationMinSpacingMeters);
        set => Set(value, v => _settings.DestinationMinSpacingMeters = v);
    }

    public bool IsRandomDestinations => _settings.DestinationMode == DestinationMode.RandomStations;

    public bool NightBreakEnabled
    {
        get => _settings.NightBreakEnabled;
        set
        {
            _settings.NightBreakEnabled = value;
            OnPropertyChanged();
        }
    }

    public TimeSpan NightBreakStart
    {
        get => _settings.NightBreakStart;
        set => _settings.NightBreakStart = value;
    }

    public TimeSpan NightBreakEnd
    {
        get => _settings.NightBreakEnd;
        set => _settings.NightBreakEnd = value;
    }

    public string FaresText => string.Join('\n', Enum.GetValues<TransportMode>().Select(FareText));

    public string PowerUpsText => string.Join('\n', Enum.GetValues<PowerUpKind>().Select(PriceText));

    [ObservableProperty]
    public partial string DeckText { get; set; } = string.Empty;

    [RelayCommand]
    private async Task EditFaresAsync()
    {
        if (await EditPriceAsync(TagStrings.SettingsRateChange, TagStrings.SettingsRateNewPrompt, Enum.GetValues<TransportMode>(), FareText, m => FareCalculator.Rate(_settings, m)) is { } edited)
        {
            _settings.FaresPerMinute[edited.Item] = edited.Price;
            OnPropertyChanged(nameof(FaresText));
        }
    }

    [RelayCommand]
    private async Task EditPowerUpsAsync()
    {
        if (await EditPriceAsync(TagStrings.SettingsPriceChange, TagStrings.SettingsPriceNewPrompt, Enum.GetValues<PowerUpKind>(), PriceText, _settings.PriceOf) is { } edited)
        {
            _settings.PowerUpPrices[edited.Item] = edited.Price;
            OnPropertyChanged(nameof(PowerUpsText));
        }
    }

    private async Task<(T Item, int Price)?> EditPriceAsync<T>(string title, string prompt, T[] items, Func<T, string> describe, Func<T, int> price)
    {
        var options = items.Select(describe).ToList();
        if (await _dialogs.ChooseAsync(title, options) is not { } choice || options.IndexOf(choice) is not (>= 0 and var index))
        {
            return null;
        }

        var text = await _dialogs.PromptAsync(options[index], prompt, price(items[index]).ToString(CultureInfo.CurrentCulture), Keyboard.Numeric);
        return int.TryParse(text, NumberStyles.None, CultureInfo.CurrentCulture, out var value) && value <= MaxPrice ? (items[index], value) : null;
    }

    [RelayCommand]
    private async Task LoadDeckAsync()
    {
        var file = await _files.PickAsync(TagStrings.SettingsDeckLoad);
        if (file is null)
        {
            return;
        }

        try
        {
            CardDeck.Parse(file.Content);
            _settings.CardsJson = file.Content;
            UpdateDeck(file.FileName);
        }
        catch (JsonException ex)
        {
            _logger.LogInformation(ex, "Invalid deck file {File}", file.FileName);
            await _dialogs.AlertAsync(TagStrings.SettingsDeck, string.Format(TagStrings.SettingsDeckInvalidFormat, ex.Message));
        }
    }

    [RelayCommand]
    private void ResetDeck()
    {
        _settings.CardsJson = null;
        UpdateDeck();
    }

    private string FareText(TransportMode mode) =>
        $"{TagTexts.Transport(mode)}: {string.Format(TagStrings.PricePerMinuteFormat, FareCalculator.Rate(_settings, mode))}";

    private string PriceText(PowerUpKind kind) => $"{TagTexts.PowerUp(kind)}: {TagTexts.Coins(_settings.PriceOf(kind))}";

    private void UpdateDeck(string? fileName = null)
    {
        var deck = _settings.LoadCards();
        var summary = string.Format(
            TagStrings.SettingsDeckSummaryFormat,
            deck.Cards.Count(c => c.Type == CardType.Challenge),
            deck.Cards.Count(c => c.Type == CardType.Curse));
        DeckText = _settings.CardsJson is null
            ? string.Format(TagStrings.SettingsDeckBuiltInFormat, summary)
            : string.Format(TagStrings.SettingsDeckCustomFormat, fileName ?? "JSON", summary);
    }

    private static IReadOnlyList<SettingsChoice<TimeSpan>> Minutes(params int[] values) =>
        [.. values.Select(m => new SettingsChoice<TimeSpan>(TimeSpan.FromMinutes(m), TagTexts.Minutes(m)))];

    private static IReadOnlyList<SettingsChoice<double>> Meters(params int[] values) =>
        [.. values.Select(m => new SettingsChoice<double>(m, TagTexts.Distance(m)))];

    /// <summary>A picker reports null while its items change; that is not a choice.</summary>
    private void Set<T>(SettingsChoice<T>? choice, Action<T> apply, [CallerMemberName] string? property = null)
    {
        if (choice is not null)
        {
            apply(choice.Value);
            OnPropertyChanged(property);
        }
    }

    private static SettingsChoice<TimeSpan>? Closest(IReadOnlyList<SettingsChoice<TimeSpan>> choices, TimeSpan value) =>
        choices.MinBy(c => Math.Abs((c.Value - value).TotalMinutes));

    private static SettingsChoice<double>? Closest(IReadOnlyList<SettingsChoice<double>> choices, double value) =>
        choices.MinBy(c => Math.Abs(c.Value - value));
}
