using System.Runtime.CompilerServices;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TransitGames.Games.HideAndSeek.Curses;
using TransitGames.Games.HideAndSeek.Resources;
using TransitGames.UI.Services;
using TransitGames.UI.ViewModels;

namespace TransitGames.Games.HideAndSeek.Maui.ViewModels;

/// <summary>Edits <see cref="HideAndSeekSettings"/> in place (new-game wizard). The kind of game sets everything below it.</summary>
public sealed partial class HideAndSeekSettingsViewModel : ObservableObject
{
    private readonly HideAndSeekSettings _settings;
    private readonly IDialogService _dialogs;
    private readonly ITextFilePicker _files;
    private readonly ILogger<HideAndSeekSettingsViewModel> _logger;

    public HideAndSeekSettingsViewModel(HideAndSeekSettings settings, IDialogService dialogs, ITextFilePicker files, ILogger<HideAndSeekSettingsViewModel> logger)
    {
        _settings = settings;
        _dialogs = dialogs;
        _files = files;
        _logger = logger;
        UpdateCurses();
    }

    public IReadOnlyList<SettingsChoice<HideAndSeekPreset>> Presets { get; } =
        [.. Enum.GetValues<HideAndSeekPreset>().Select(p => new SettingsChoice<HideAndSeekPreset>(p, HideAndSeekTexts.Preset(p)))];

    public IReadOnlyList<SettingsChoice<TimeSpan>> GameDurations { get; } = Minutes(120, 180, 240, 300, 360, 480, 600, 1440, 2880, 4320, 5760, 7200);
    public IReadOnlyList<SettingsChoice<TimeSpan>> HidingTimes { get; } = Minutes(15, 20, 30, 45, 60, 90, 120, 150, 180);
    public IReadOnlyList<SettingsChoice<double>> ZoneRadii { get; } =
        [.. new[] { 200, 300, 400, 500, 800, 1000 }.Select(m => new SettingsChoice<double>(m, HideAndSeekTexts.Distance(m)))];
    public IReadOnlyList<SettingsChoice<TimeSpan>> Cooldowns { get; } = Minutes(5, 10, 15, 20, 30, 45);
    public IReadOnlyList<SettingsChoice<TimeSpan>> AnswerTimes { get; } = Minutes(3, 5, 10);
    public IReadOnlyList<SettingsChoice<TimeSpan>> PhotoTimes { get; } = Minutes(5, 10, 15, 20, 30);
    public IReadOnlyList<SettingsChoice<TimeSpan>> RelocationTimes { get; } = Minutes(10, 15, 20, 30, 45, 60);
    public IReadOnlyList<SettingsChoice<int>> CursePercents { get; } = [.. new[] { 20, 33, 50, 75, 100 }.Select(n => new SettingsChoice<int>(n, $"{n}%"))];
    public IReadOnlyList<SettingsChoice<int>> DiePrices { get; } = [.. new[] { 30, 40, 50, 60, 80 }.Select(n => new SettingsChoice<int>(n, HideAndSeekTexts.Coins(n)))];

    public SettingsChoice<HideAndSeekPreset>? SelectedPreset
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

    public SettingsChoice<TimeSpan>? SelectedHidingTime
    {
        get => Closest(HidingTimes, _settings.HidingTime);
        set => Set(value, v => _settings.HidingTime = v);
    }

    public SettingsChoice<double>? SelectedZoneRadius
    {
        get => ZoneRadii.MinBy(r => Math.Abs(r.Value - _settings.ZoneRadiusMeters));
        set => Set(value, v => _settings.ZoneRadiusMeters = v);
    }

    public SettingsChoice<TimeSpan>? SelectedCooldown
    {
        get => Closest(Cooldowns, _settings.CategoryCooldown);
        set => Set(value, v => _settings.CategoryCooldown = v);
    }

    public SettingsChoice<TimeSpan>? SelectedAnswerTime
    {
        get => Closest(AnswerTimes, _settings.AnswerTime);
        set => Set(value, v => _settings.AnswerTime = v);
    }

    public SettingsChoice<TimeSpan>? SelectedPhotoTime
    {
        get => Closest(PhotoTimes, _settings.PhotoTime);
        set => Set(value, v => _settings.PhotoTime = v);
    }

    public SettingsChoice<TimeSpan>? SelectedRelocationTime
    {
        get => Closest(RelocationTimes, _settings.RelocationTime);
        set => Set(value, v => _settings.RelocationTime = v);
    }

    public SettingsChoice<int>? SelectedCursePercent
    {
        get => CursePercents.MinBy(c => Math.Abs(c.Value - _settings.CurseTimePercent));
        set => Set(value, v => _settings.CurseTimePercent = v);
    }

    public SettingsChoice<int>? SelectedDiePrice
    {
        get => DiePrices.MinBy(c => Math.Abs(c.Value - _settings.DiePrice));
        set => Set(value, v => _settings.DiePrice = v);
    }

    public bool ExpertMode
    {
        get => _settings.ExpertMode;
        set
        {
            if (value != _settings.ExpertMode)
            {
                _settings.ApplyExpertMode(value);
                OnPropertyChanged(string.Empty);
            }
        }
    }

    /// <summary>Coins, dice and their table exist only without the expert mode.</summary>
    public bool HasDice => !_settings.ExpertMode;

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
    public partial string CursesText { get; set; } = string.Empty;

    [RelayCommand]
    private async Task LoadCursesAsync()
    {
        if (await _files.PickAsync(HideAndSeekStrings.SettingsCurses) is not { } file)
        {
            return;
        }

        try
        {
            CurseTable.Parse(file.Content);
            _settings.CursesJson = file.Content;
            UpdateCurses(file.FileName);
        }
        catch (JsonException ex)
        {
            _logger.LogInformation(ex, "Invalid table {File}", file.FileName);
            await _dialogs.AlertAsync(HideAndSeekStrings.SettingsCurses, string.Format(HideAndSeekStrings.SettingsCursesInvalidFormat, ex.Message));
        }
    }

    [RelayCommand]
    private void ResetCurses()
    {
        _settings.CursesJson = null;
        UpdateCurses();
    }

    private void UpdateCurses(string? fileName = null) =>
        CursesText = _settings.CursesJson is null ? HideAndSeekStrings.SettingsCursesBuiltIn : string.Format(HideAndSeekStrings.SettingsCursesCustomFormat, fileName ?? "JSON");

    private static IReadOnlyList<SettingsChoice<TimeSpan>> Minutes(params int[] values) =>
        [.. values.Select(m => TimeSpan.FromMinutes(m)).Select(t => new SettingsChoice<TimeSpan>(t, HideAndSeekTexts.Minutes(t)))];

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
}
