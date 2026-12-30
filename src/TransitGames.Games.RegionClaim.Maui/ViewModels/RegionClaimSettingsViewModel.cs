using System.Runtime.CompilerServices;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TransitGames.Core.Games;
using TransitGames.Games.RegionClaim.Challenges;
using TransitGames.Games.RegionClaim.Resources;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Regions;
using TransitGames.UI.Regions;
using TransitGames.UI.Services;
using TransitGames.UI.ViewModels;

namespace TransitGames.Games.RegionClaim.Maui.ViewModels;

/// <summary>Edits <see cref="RegionClaimSettings"/> in place (new-game wizard), first of all how the area is divided.</summary>
public sealed partial class RegionClaimSettingsViewModel : ObservableObject
{
    private readonly RegionClaimSettings _settings;
    private readonly IDialogService _dialogs;
    private readonly ITextFilePicker _files;
    private readonly ILogger<RegionClaimSettingsViewModel> _logger;

    public RegionClaimSettingsViewModel(RegionClaimSettings settings, RegionService regions, IDialogService dialogs, ITextFilePicker files, ILogger<RegionClaimSettingsViewModel> logger)
    {
        _settings = settings;
        _dialogs = dialogs;
        _files = files;
        _logger = logger;
        settings.Regions = [];
        var area = GameArea.FromDefinition(settings.Area!);
        var isEurope = settings.Area!.Name == RegionClaimStrings.EuropeArea;
        if (isEurope || area.AreaSquareKilometers > 2500)
        {
            settings.ApplyPreset(RegionClaimPreset.Expedition);
        }

        if (isEurope)
        {
            (settings.Currency, settings.Budget) = ("€", 400);
        }

        UpdateDeck();
        Division = new RegionDivisionViewModel(area, isEurope, regions, dialogs, files, logger);
        Division.RegionsChanged += (_, _) => OnRegionsChanged();
    }

    public RegionDivisionViewModel Division { get; }

    [ObservableProperty]
    public partial string LengthText { get; set; } = string.Empty;

    public IReadOnlyList<SettingsChoice<RegionClaimPreset>> Presets { get; } =
        [.. Enum.GetValues<RegionClaimPreset>().Select(p => new SettingsChoice<RegionClaimPreset>(p, RegionClaimTexts.Preset(p)))];

    /// <summary>Zero = by the number of regions.</summary>
    public IReadOnlyList<SettingsChoice<TimeSpan>> Durations { get; } =
        [new(TimeSpan.Zero, RegionClaimStrings.SettingsAuto), .. new[] { 2, 3, 4, 5, 6, 7, 8, 10, 24, 48, 72, 96, 120, 144, 168 }.Select(h => new SettingsChoice<TimeSpan>(TimeSpan.FromHours(h), RegionClaimTexts.Length(TimeSpan.FromHours(h))))];

    public IReadOnlyList<SettingsChoice<TimeSpan>> Delays { get; } =
        [new(TimeSpan.Zero, RegionClaimStrings.SettingsAtOnce), .. new[] { 1, 2, 3, 5, 8, 10 }.Select(m => new SettingsChoice<TimeSpan>(TimeSpan.FromMinutes(m), RegionClaimTexts.Length(TimeSpan.FromMinutes(m))))];

    public SettingsChoice<RegionClaimPreset>? SelectedPreset
    {
        get => Presets.First(p => p.Value == _settings.Preset);
        set
        {
            if (value is not null && value.Value != _settings.Preset)
            {
                _settings.ApplyPreset(value.Value);
                OnPropertyChanged(string.Empty); // all of them
                OnRegionsChanged();
            }
        }
    }

    public SettingsChoice<TimeSpan>? SelectedDuration
    {
        get => Durations.MinBy(d => (d.Value - (_settings.GameDuration ?? TimeSpan.Zero)).Duration());
        set => Set(value, v => _settings.GameDuration = v == TimeSpan.Zero ? null : v);
    }

    public SettingsChoice<TimeSpan>? SelectedDelay
    {
        get => Delays.MinBy(d => (d.Value - _settings.ClaimDelay).Duration());
        set => Set(value, v => _settings.ClaimDelay = v);
    }

    public string Budget
    {
        get => _settings.Budget.ToString(System.Globalization.CultureInfo.CurrentCulture);
        set
        {
            if (int.TryParse(value, out var amount) && amount is >= 0 and <= 100_000)
            {
                _settings.Budget = amount;
            }
        }
    }

    public string BudgetTitle => string.Format(RegionClaimStrings.SettingsBudgetFormat, _settings.Currency);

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

    [ObservableProperty]
    public partial string DeckText { get; set; } = string.Empty;

    private void OnRegionsChanged()
    {
        _settings.Regions = [.. Division.Chosen];
        LengthText = _settings.Regions.Count == 0 ? string.Empty : string.Format(RegionClaimStrings.SettingsLengthFormat, RegionClaimTexts.Length(_settings.EffectiveDuration));
    }

    [RelayCommand]
    private async Task LoadDeckAsync()
    {
        if (await _files.PickAsync(RegionClaimStrings.SettingsDeckLoad) is not { } file)
        {
            return;
        }

        try
        {
            RegionDeck.Parse(file.Content);
            _settings.CardsJson = file.Content;
            UpdateDeck();
        }
        catch (JsonException ex)
        {
            _logger.LogInformation(ex, "Invalid deck file {File}", file.FileName);
            await _dialogs.AlertAsync(RegionClaimStrings.SettingsDeck, string.Format(RegionClaimStrings.SettingsDeckInvalidFormat, ex.Message));
        }
    }

    [RelayCommand]
    private void ResetDeck()
    {
        _settings.CardsJson = null;
        UpdateDeck();
    }

    private void UpdateDeck() =>
        DeckText = string.Format(_settings.CardsJson is null ? RegionClaimStrings.SettingsDeckBuiltInFormat : RegionClaimStrings.SettingsDeckCustomFormat, _settings.LoadCards().Count);

    /// <summary>A picker reports null while its items change; that is not a choice.</summary>
    private void Set<T>(SettingsChoice<T>? choice, Action<T> apply, [CallerMemberName] string? property = null)
    {
        if (choice is not null)
        {
            apply(choice.Value);
            OnPropertyChanged(property);
            OnRegionsChanged();
        }
    }
}
