using System.Runtime.CompilerServices;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TransitGames.Games.RegionRally.Challenges;
using TransitGames.Games.RegionRally.Resources;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Regions;
using TransitGames.UI.Regions;
using TransitGames.UI.Services;
using TransitGames.UI.ViewModels;

namespace TransitGames.Games.RegionRally.Maui.ViewModels;

/// <summary>Edits <see cref="RegionRallySettings"/> in place (new-game wizard): the regions and the ends of the race first.</summary>
public sealed partial class RegionRallySettingsViewModel : ObservableObject
{
    private readonly RegionRallySettings _settings;
    private readonly IDialogService _dialogs;
    private readonly ITextFilePicker _files;
    private readonly ILogger<RegionRallySettingsViewModel> _logger;
    private RegionSet? _map;
    private int _version;

    public RegionRallySettingsViewModel(RegionRallySettings settings, RegionService regions, IDialogService dialogs, ITextFilePicker files, ILogger<RegionRallySettingsViewModel> logger)
    {
        (_settings, _dialogs, _files, _logger) = (settings, dialogs, files, logger);
        var area = GameArea.FromDefinition(settings.Area!);
        (settings.Regions, settings.Start, settings.Finish) = ([], null, null);
        if (area.AreaSquareKilometers > 2500)
        {
            settings.ApplyPreset(RallyPreset.Expedition);
        }

        UpdateDeck();
        Division = new RegionDivisionViewModel(area, isEurope: false, regions, dialogs, files, logger);
        Division.RegionsChanged += (_, _) => _ = OnRegionsChangedAsync();
    }

    public RegionDivisionViewModel Division { get; }

    [ObservableProperty]
    public partial IReadOnlyList<SettingsChoice<Region>> Ends { get; set; } = [];

    [ObservableProperty]
    public partial string RouteText { get; set; } = string.Empty;

    public SettingsChoice<Region>? SelectedStart
    {
        get => Ends.FirstOrDefault(e => e.Value.Id == _settings.Start?.RegionId);
        set => SetEnd(value, p => _settings.Start = p);
    }

    public SettingsChoice<Region>? SelectedFinish
    {
        get => Ends.FirstOrDefault(e => e.Value.Id == _settings.Finish?.RegionId);
        set => SetEnd(value, p => _settings.Finish = p);
    }

    public IReadOnlyList<SettingsChoice<RallyPreset>> Presets { get; } =
        [new(RallyPreset.City, RallyStrings.PresetCity), new(RallyPreset.Expedition, RallyStrings.PresetExpedition)];

    public IReadOnlyList<SettingsChoice<TimeSpan>> Durations { get; } =
        [.. new[] { 2, 3, 4, 5, 6, 7, 8, 10, 48, 72, 96, 120, 144, 168 }.Select(h => new SettingsChoice<TimeSpan>(TimeSpan.FromHours(h), RallyTexts.Length(TimeSpan.FromHours(h))))];

    public IReadOnlyList<SettingsChoice<TimeSpan>> Exchanges { get; } =
        [.. new[] { 45, 60, 90, 120 }.Select(m => new SettingsChoice<TimeSpan>(TimeSpan.FromMinutes(m), RallyTexts.Length(TimeSpan.FromMinutes(m))))];

    public SettingsChoice<RallyPreset>? SelectedPreset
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

    public SettingsChoice<TimeSpan>? SelectedExchange
    {
        get => Exchanges.MinBy(d => (d.Value - _settings.ExchangeInterval).Duration());
        set => Set(value, v => _settings.ExchangeInterval = v);
    }

    public bool NightBreakEnabled
    {
        get => _settings.NightBreakEnabled;
        set
        {
            _settings.NightBreakEnabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasNoNight));
        }
    }

    public bool HasNoNight => !NightBreakEnabled;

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

    /// <summary>The race goes between the regions with the most others between them, until the host chooses others.</summary>
    private async Task OnRegionsChangedAsync()
    {
        var version = ++_version;
        var regions = Division.Chosen.ToList();
        _settings.Regions = regions;
        var map = new RegionSet(regions);
        var pair = await Task.Run(() => regions.Count < 2 ? null : RallyRoute.FarthestPair(map, regions));
        if (version != _version)
        {
            return; // switched again meanwhile
        }

        _map = map;
        Ends = [.. regions.Select(r => new SettingsChoice<Region>(r, r.Name))];
        (_settings.Start, _settings.Finish) = pair is { } found ? (PointOf(found.Start), PointOf(found.Finish)) : (null, null);
        OnPropertyChanged(nameof(SelectedStart));
        OnPropertyChanged(nameof(SelectedFinish));
        UpdateRoute();
    }

    private void SetEnd(SettingsChoice<Region>? choice, Action<RallyPoint> apply, [CallerMemberName] string? property = null)
    {
        if (choice is not null)
        {
            apply(PointOf(choice.Value));
            OnPropertyChanged(property);
            UpdateRoute();
        }
    }

    private static RallyPoint PointOf(Region region) => new(region.Id, region.Name, region.Center);

    private void UpdateRoute()
    {
        if (_map is not { } map || _settings.Start is not { } start || _settings.Finish is not { } finish)
        {
            RouteText = string.Empty;
            return;
        }

        var way = RallyRoute.Between(map, start.RegionId, finish.RegionId);
        RouteText = way.Count == 0 ? RallyStrings.PrepareNoWay : string.Format(RallyStrings.SettingsRouteFormat, way.Count, string.Join(" → ", way.Select(r => r.Name)))
            + (way.Count < 5 ? "\n" + RallyStrings.SettingsRouteShort : string.Empty);
    }

    [RelayCommand]
    private void SwapEnds()
    {
        (_settings.Start, _settings.Finish) = (_settings.Finish, _settings.Start);
        OnPropertyChanged(nameof(SelectedStart));
        OnPropertyChanged(nameof(SelectedFinish));
        UpdateRoute();
    }

    [RelayCommand]
    private async Task LoadDeckAsync()
    {
        if (await _files.PickAsync(RallyStrings.SettingsDeckLoad) is not { } file)
        {
            return;
        }

        try
        {
            RallyChallenges.Parse(file.Content);
            _settings.CardsJson = file.Content;
            UpdateDeck();
        }
        catch (JsonException ex)
        {
            _logger.LogInformation(ex, "Invalid deck file {File}", file.FileName);
            await _dialogs.AlertAsync(RallyStrings.SettingsDeck, string.Format(RallyStrings.SettingsDeckInvalidFormat, ex.Message));
        }
    }

    [RelayCommand]
    private void ResetDeck()
    {
        _settings.CardsJson = null;
        UpdateDeck();
    }

    private void UpdateDeck() =>
        DeckText = string.Format(_settings.CardsJson is null ? RallyStrings.SettingsDeckBuiltInFormat : RallyStrings.SettingsDeckCustomFormat, _settings.LoadChallenges().Count);

    /// <summary>A picker reports null while its items change; that is not a choice.</summary>
    private void Set<T>(SettingsChoice<T>? choice, Action<T> apply, [CallerMemberName] string? property = null)
    {
        if (choice is not null)
        {
            apply(choice.Value);
            OnPropertyChanged(property);
        }
    }
}
