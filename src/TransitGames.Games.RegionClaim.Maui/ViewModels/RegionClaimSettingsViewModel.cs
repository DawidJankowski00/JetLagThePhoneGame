using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TransitGames.Core.Games;
using TransitGames.Games.RegionClaim.Challenges;
using TransitGames.Games.RegionClaim.Resources;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Overpass;
using TransitGames.Geo.Regions;
using TransitGames.UI.Services;
using TransitGames.UI.ViewModels;

namespace TransitGames.Games.RegionClaim.Maui.ViewModels;

/// <summary>A region in the list, switched on or off for the game.</summary>
public sealed partial class RegionItem(Region region, bool isOn, Action changed) : ObservableObject
{
    public Region Region { get; } = region;

    public string Detail => RegionClaimTexts.Area(Region.AreaKm2);

    public bool IsOn
    {
        get => isOn;
        set
        {
            if (SetProperty(ref isOn, value))
            {
                changed();
            }
        }
    }
}

/// <summary>A way to divide the area: a level of administration, a grid or the countries of Europe.</summary>
public sealed record Division(string Label, Func<Task<IReadOnlyList<Region>>> Load);

/// <summary>Edits <see cref="RegionClaimSettings"/> in place (new-game wizard), first of all how the area is divided.</summary>
public sealed partial class RegionClaimSettingsViewModel : ObservableObject
{
    /// <summary>What plays well; the levels nearest to it are offered as recommended.</summary>
    private const int FewRegions = 12;
    private const int ManyRegions = 35;

    private readonly RegionClaimSettings _settings;
    private readonly GameArea _area;
    private readonly RegionService _regions;
    private readonly IDialogService _dialogs;
    private readonly ITextFilePicker _files;
    private readonly ILogger<RegionClaimSettingsViewModel> _logger;

    public RegionClaimSettingsViewModel(RegionClaimSettings settings, RegionService regions, IDialogService dialogs, ITextFilePicker files, ILogger<RegionClaimSettingsViewModel> logger)
    {
        _settings = settings;
        _area = GameArea.FromDefinition(settings.Area!);
        _regions = regions;
        _dialogs = dialogs;
        _files = files;
        _logger = logger;
        settings.Regions = [];
        IsEurope = settings.Area!.Name == RegionClaimStrings.EuropeArea;
        if (IsEurope || _area.AreaSquareKilometers > 2500)
        {
            settings.ApplyPreset(RegionClaimPreset.Expedition);
        }

        if (IsEurope)
        {
            (settings.Currency, settings.Budget) = ("€", 400);
        }

        UpdateDeck();
        _ = LoadDivisionsAsync();
    }

    public bool IsEurope { get; }

    public ObservableCollection<RegionItem> Items { get; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<Division> Divisions { get; set; } = [];

    /// <summary>The outlines of the regions switched on, for the small map.</summary>
    public event EventHandler? RegionsChanged;

    public GameArea Area => _area;

    public IEnumerable<Region> Chosen => Items.Where(i => i.IsOn).Select(i => i.Region);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    public partial string? BusyText { get; set; }

    public bool IsBusy => BusyText is not null;

    [ObservableProperty]
    public partial string RegionsText { get; set; } = RegionClaimStrings.SettingsNoRegions;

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

    /// <summary>Asks which divisions the map has here and takes the most fitting one at once.</summary>
    private async Task LoadDivisionsAsync()
    {
        var grid = new Division(RegionClaimStrings.DivisionGrid, async () =>
        {
            var counts = new[] { 9, 12, 16, 20, 25, 30 };
            return await _dialogs.ChooseAsync(RegionClaimStrings.DivisionGrid, counts.Select(c => (int?)c).ToList(), c => string.Format(RegionClaimStrings.DivisionGridFormat, c)) is { } count
                ? RegionBuilder.Grid(_area, count)
                : [];
        });
        if (IsEurope)
        {
            Divisions = [new(RegionClaimStrings.DivisionCountries, () => Task.Run<IReadOnlyList<Region>>(EuropeRegions.All))];
            await ChooseAsync(Divisions[0]);
            return;
        }

        try
        {
            BusyText = RegionClaimStrings.BusyLevels;
            var levels = await _regions.FindLevelsAsync(_area);
            var best = levels.Where(l => l.Count is >= FewRegions and <= ManyRegions).MinBy(l => Math.Abs(l.Count - 20)) ?? levels.Where(l => l.Count > ManyRegions).MinBy(l => l.Count);
            Divisions =
            [
                .. levels.Where(l => l.Count <= 200).Select(l => new Division(
                    string.Format(RegionClaimStrings.DivisionLevelFormat, LevelName(l.AdminLevel), l.Count) + (l == best ? " ★" : string.Empty), () => _regions.DownloadAsync(_area, l))),
                grid,
            ];
            BusyText = null;
            if (best is not null)
            {
                await ChooseAsync(Divisions[levels.Where(l => l.Count <= 200).ToList().IndexOf(best)]);
            }
        }
        catch (OverpassException ex)
        {
            _logger.LogWarning(ex, "Looking for divisions failed");
            Divisions = [grid];
            RegionsText = RegionClaimStrings.DivisionsFailed;
        }
        finally
        {
            BusyText = null;
        }
    }

    [RelayCommand]
    private async Task ChooseAsync(Division division)
    {
        try
        {
            BusyText = RegionClaimStrings.BusyRegions;
            if (await division.Load() is { Count: > 0 } regions)
            {
                SetRegions(regions);
            }
        }
        catch (OverpassException ex)
        {
            _logger.LogWarning(ex, "Downloading regions failed");
            await _dialogs.AlertAsync(RegionClaimStrings.SettingsRegions, RegionClaimStrings.DivisionsFailed);
        }
        finally
        {
            BusyText = null;
        }
    }

    [RelayCommand]
    private async Task LoadFileAsync()
    {
        if (await _files.PickAsync(RegionClaimStrings.DivisionFile) is not { } file)
        {
            return;
        }

        try
        {
            SetRegions(RegionBuilder.FromGeoJson(file.Content));
        }
        catch (GeoJsonFormatException ex)
        {
            await _dialogs.AlertAsync(RegionClaimStrings.DivisionFile, ex.Message);
        }
    }

    private void SetRegions(IReadOnlyList<Region> regions)
    {
        Items.Clear();
        foreach (var region in regions)
        {
            Items.Add(new RegionItem(region, !EuropeRegions.OffAtFirst.Contains(region.Id), OnChosenChanged));
        }

        OnChosenChanged();
    }

    private void OnChosenChanged()
    {
        _settings.Regions = [.. Chosen];
        RegionsText = string.Format(RegionClaimStrings.SettingsRegionsFormat, _settings.Regions.Count, Items.Count, RegionClaimTexts.Length(_settings.EffectiveDuration))
            + (_settings.Regions.Count is < FewRegions or > ManyRegions ? "\n" + string.Format(RegionClaimStrings.SettingsRegionsHintFormat, FewRegions, ManyRegions) : string.Empty);
        RegionsChanged?.Invoke(this, EventArgs.Empty);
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

    private static string LevelName(int level) =>
        RegionClaimStrings.ResourceManager.GetString("Level_" + level, RegionClaimStrings.Culture) ?? string.Format(RegionClaimStrings.LevelFormat, level);

    /// <summary>A picker reports null while its items change; that is not a choice.</summary>
    private void Set<T>(SettingsChoice<T>? choice, Action<T> apply, [CallerMemberName] string? property = null)
    {
        if (choice is not null)
        {
            apply(choice.Value);
            OnPropertyChanged(property);
            if (Items.Count > 0)
            {
                OnChosenChanged();
            }
        }
    }
}
