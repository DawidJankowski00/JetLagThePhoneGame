using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Overpass;
using TransitGames.Geo.Regions;
using TransitGames.UI.Resources;
using TransitGames.UI.Services;
using Region = TransitGames.Geo.Regions.Region; // MAUI has a shape of the same name

namespace TransitGames.UI.Regions;

/// <summary>A region in the list, switched on or off for the game.</summary>
public sealed partial class RegionItem(Region region, bool isOn, Action changed) : ObservableObject
{
    public Region Region { get; } = region;

    public string Detail => string.Format(System.Globalization.CultureInfo.CurrentCulture, Region.AreaKm2 < 100 ? "{0:0.0} km²" : "{0:N0} km²", Region.AreaKm2);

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

/// <summary>
/// How the area of a game is divided into regions: asks the map which levels there are, takes the most fitting one and
/// lets the host switch single regions off. Shared by the games played on regions.
/// </summary>
public sealed partial class RegionDivisionViewModel : ObservableObject
{
    /// <summary>What plays well; the levels nearest to it are offered as recommended.</summary>
    private const int FewRegions = 12;
    private const int ManyRegions = 35;

    private readonly GameArea _area;
    private readonly RegionService _regions;
    private readonly IDialogService _dialogs;
    private readonly ITextFilePicker _files;
    private readonly ILogger _logger;

    /// <param name="isEurope">The area is the ready one of all countries.</param>
    public RegionDivisionViewModel(GameArea area, bool isEurope, RegionService regions, IDialogService dialogs, ITextFilePicker files, ILogger logger)
    {
        (_area, IsEurope, _regions, _dialogs, _files, _logger) = (area, isEurope, regions, dialogs, files, logger);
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
    public partial string RegionsText { get; set; } = UiStrings.RegionsNoRegions;

    /// <summary>Asks which divisions the map has here and takes the most fitting one at once.</summary>
    private async Task LoadDivisionsAsync()
    {
        var grid = new Division(UiStrings.RegionsDivisionGrid, async () =>
        {
            var counts = new[] { 9, 12, 16, 20, 25, 30 };
            return await _dialogs.ChooseAsync(UiStrings.RegionsDivisionGrid, counts.Select(c => (int?)c).ToList(), c => string.Format(UiStrings.RegionsDivisionGridFormat, c)) is { } count
                ? RegionBuilder.Grid(_area, count)
                : [];
        });
        if (IsEurope)
        {
            Divisions = [new(UiStrings.RegionsDivisionCountries, () => Task.Run<IReadOnlyList<Region>>(EuropeRegions.All))];
            await ChooseAsync(Divisions[0]);
            return;
        }

        try
        {
            BusyText = UiStrings.RegionsBusyLevels;
            var levels = await _regions.FindLevelsAsync(_area);
            var best = levels.Where(l => l.Count is >= FewRegions and <= ManyRegions).MinBy(l => Math.Abs(l.Count - 20)) ?? levels.Where(l => l.Count > ManyRegions).MinBy(l => l.Count);
            Divisions =
            [
                .. levels.Where(l => l.Count <= 200).Select(l => new Division(
                    string.Format(UiStrings.RegionsDivisionLevelFormat, LevelName(l.AdminLevel), l.Count) + (l == best ? " ★" : string.Empty), () => _regions.DownloadAsync(_area, l))),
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
            RegionsText = UiStrings.RegionsDivisionsFailed;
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
            BusyText = UiStrings.RegionsBusyRegions;
            if (await division.Load() is { Count: > 0 } regions)
            {
                SetRegions(regions);
            }
        }
        catch (OverpassException ex)
        {
            _logger.LogWarning(ex, "Downloading regions failed");
            await _dialogs.AlertAsync(UiStrings.RegionsTitle, UiStrings.RegionsDivisionsFailed);
        }
        finally
        {
            BusyText = null;
        }
    }

    [RelayCommand]
    private async Task LoadFileAsync()
    {
        if (await _files.PickAsync(UiStrings.RegionsDivisionFile) is not { } file)
        {
            return;
        }

        try
        {
            SetRegions(RegionBuilder.FromGeoJson(file.Content));
        }
        catch (GeoJsonFormatException ex)
        {
            await _dialogs.AlertAsync(UiStrings.RegionsDivisionFile, ex.Message);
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
        var count = Chosen.Count();
        RegionsText = string.Format(UiStrings.RegionsCountFormat, count, Items.Count)
            + (count is < FewRegions or > ManyRegions ? "\n" + string.Format(UiStrings.RegionsHintFormat, FewRegions, ManyRegions) : string.Empty);
        RegionsChanged?.Invoke(this, EventArgs.Empty);
    }

    private static string LevelName(int level) =>
        UiStrings.ResourceManager.GetString("RegionsLevel" + level, UiStrings.Culture) ?? string.Format(UiStrings.RegionsLevelFormat, level);
}
