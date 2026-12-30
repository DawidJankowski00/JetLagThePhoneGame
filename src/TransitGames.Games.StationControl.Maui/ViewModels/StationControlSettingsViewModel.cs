using System.Runtime.CompilerServices;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TransitGames.Games.StationControl.Challenges;
using TransitGames.Games.StationControl.Resources;
using TransitGames.UI.Services;
using TransitGames.UI.ViewModels;

namespace TransitGames.Games.StationControl.Maui.ViewModels;

/// <summary>Edits <see cref="StationControlSettings"/> in place (new-game wizard).</summary>
public sealed partial class StationControlSettingsViewModel : ObservableObject
{
    private readonly StationControlSettings _settings;
    private readonly IDialogService _dialogs;
    private readonly ITextFilePicker _files;
    private readonly ILogger<StationControlSettingsViewModel> _logger;

    public StationControlSettingsViewModel(StationControlSettings settings, IDialogService dialogs, ITextFilePicker files, ILogger<StationControlSettingsViewModel> logger)
    {
        _settings = settings;
        _dialogs = dialogs;
        _files = files;
        _logger = logger;
        UpdateDeck();
    }

    public IReadOnlyList<SettingsChoice<StationControlPreset>> Presets { get; } =
        [.. Enum.GetValues<StationControlPreset>().Select(p => new SettingsChoice<StationControlPreset>(p, StationControlTexts.Preset(p)))];

    public IReadOnlyList<SettingsChoice<TimeSpan>> Durations { get; } =
        [.. new[] { 1, 2, 3, 4, 5, 6, 8, 10, 24, 48, 72, 96, 120 }.Select(h => new SettingsChoice<TimeSpan>(TimeSpan.FromHours(h), h < 24 ? StationControlTexts.Minutes(h * 60) : string.Format(StationControlStrings.DaysFormat, h / 24)))];

    /// <summary>0 = by the number of stations.</summary>
    public IReadOnlyList<SettingsChoice<int>> Chips { get; } =
        [new(0, StationControlStrings.SettingsAuto), .. new[] { 5, 10, 15, 20, 25, 30, 40, 50, 75, 100 }.Select(n => new SettingsChoice<int>(n, StationControlTexts.Chips(n)))];

    public IReadOnlyList<SettingsChoice<int>> Leads { get; } = [.. Enumerable.Range(1, 5).Select(n => new SettingsChoice<int>(n, n.ToString()))];

    public IReadOnlyList<SettingsChoice<int>> Rewards { get; } =
        [new(0, StationControlStrings.SettingsAuto), .. new[] { 20, 30, 40, 50, 75, 100, 150 }.Select(n => new SettingsChoice<int>(n, $"{n}%"))];

    public IReadOnlyList<SettingsChoice<int>> Radii { get; } =
        [.. new[] { 75, 100, 150, 200, 300, 400, 600 }.Select(n => new SettingsChoice<int>(n, StationControlTexts.Distance(n)))];

    public SettingsChoice<StationControlPreset>? SelectedPreset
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

    public SettingsChoice<TimeSpan>? SelectedDuration
    {
        get => Durations.MinBy(d => (d.Value - _settings.GameDuration).Duration());
        set => Set(value, v => _settings.GameDuration = v);
    }

    public SettingsChoice<int>? SelectedChips
    {
        get => Chips.First(c => c.Value == (_settings.StartingChips ?? 0));
        set => Set(value, v => _settings.StartingChips = v == 0 ? null : v);
    }

    public SettingsChoice<int>? SelectedLead
    {
        get => Leads.First(c => c.Value == _settings.MaxLead);
        set => Set(value, v => _settings.MaxLead = v);
    }

    public SettingsChoice<int>? SelectedReward
    {
        get => Rewards.First(c => c.Value == (_settings.RewardPercent ?? 0));
        set => Set(value, v => _settings.RewardPercent = v == 0 ? null : v);
    }

    public SettingsChoice<int>? SelectedRadius
    {
        get => Radii.MinBy(c => Math.Abs(c.Value - _settings.StationRadiusMeters));
        set => Set(value, v => _settings.StationRadiusMeters = v);
    }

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

    /// <summary>What the automatic values come to with the chosen stations.</summary>
    public string ValuesText
    {
        get
        {
            var rewards = _settings.LoadCards().Where(c => c.Kind == ChallengeKind.Fixed).Select(_settings.BaseReward).ToList();
            return string.Format(StationControlStrings.SettingsValuesFormat, _settings.Stations.Count, _settings.EffectiveStartingChips, rewards.Min(), rewards.Max());
        }
    }

    [ObservableProperty]
    public partial string DeckText { get; set; } = string.Empty;

    [RelayCommand]
    private async Task LoadDeckAsync()
    {
        if (await _files.PickAsync(StationControlStrings.SettingsDeckLoad) is not { } file)
        {
            return;
        }

        try
        {
            ChallengeDeck.Parse(file.Content);
            _settings.CardsJson = file.Content;
            UpdateDeck();
        }
        catch (JsonException ex)
        {
            _logger.LogInformation(ex, "Invalid deck file {File}", file.FileName);
            await _dialogs.AlertAsync(StationControlStrings.SettingsDeck, string.Format(StationControlStrings.SettingsDeckInvalidFormat, ex.Message));
        }
    }

    [RelayCommand]
    private void ResetDeck()
    {
        _settings.CardsJson = null;
        UpdateDeck();
    }

    private void UpdateDeck()
    {
        DeckText = string.Format(_settings.CardsJson is null ? StationControlStrings.SettingsDeckBuiltInFormat : StationControlStrings.SettingsDeckCustomFormat, _settings.LoadCards().Count);
        OnPropertyChanged(nameof(ValuesText));
    }

    /// <summary>A picker reports null while its items change; that is not a choice.</summary>
    private void Set<T>(SettingsChoice<T>? choice, Action<T> apply, [CallerMemberName] string? property = null)
    {
        if (choice is not null)
        {
            apply(choice.Value);
            OnPropertyChanged(property);
            OnPropertyChanged(nameof(ValuesText));
        }
    }
}
