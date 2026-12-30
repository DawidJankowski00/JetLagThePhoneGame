using TransitGames.Core.Stations;
using TransitGames.Games.RegionRally.Resources;
using TransitGames.UI.Services;

namespace TransitGames.Games.RegionRally.Maui.Services;

/// <summary>What the host's phone does before the game is created: the ends of the race, what cards ask of regions, the order of challenges.</summary>
public sealed class RallyPreparer(IDialogService dialogs)
{
    /// <summary>A shorter race would be decided by the first card.</summary>
    public const int LeastOnTheWay = 4;

    public async Task<bool> PrepareAsync(RegionRallySettings settings)
    {
        if (settings.Start is not { } start || settings.Finish is not { } finish)
        {
            await dialogs.AlertAsync(RallyStrings.PrepareTitle, RallyStrings.PrepareNoRoute);
            return false;
        }

        var way = await Task.Run(() => RallyRoute.Between(settings.Map, start.RegionId, finish.RegionId));
        if (way.Count < LeastOnTheWay)
        {
            await dialogs.AlertAsync(RallyStrings.PrepareTitle, way.Count == 0 ? RallyStrings.PrepareNoWay : string.Format(RallyStrings.PrepareShortFormat, way.Count, LeastOnTheWay));
            return false;
        }

        await Task.Run(() =>
        {
            settings.Traits = RallyRoute.TraitsOf(settings.Map, settings.Regions, settings.Stations, settings.FastRail);
            settings.NameLetter = RallyRoute.LetterFor(settings.Regions);
            settings.Start = PointIn(settings, start.RegionId);
            settings.Finish = PointIn(settings, finish.RegionId);
        });
        settings.ChallengeOrder = [.. settings.LoadChallenges().OrderBy(_ => Random.Shared.Next()).Select(c => c.Id)];
        return await dialogs.ConfirmAsync(
            RallyStrings.PrepareTitle,
            string.Format(RallyStrings.PrepareSummaryFormat, settings.Start!.Name, settings.Finish!.Name, way.Count, RallyTexts.Length(settings.GameDuration)),
            RallyStrings.PrepareCreate,
            RallyStrings.PrepareBack);
    }

    /// <summary>The station nearest to the middle, a railway station if there is one.</summary>
    private static RallyPoint PointIn(RegionRallySettings settings, string regionId)
    {
        var region = settings.Map.Get(regionId)!;
        var station = settings.Stations.Where(s => settings.Map.Find(s.Location)?.Id == regionId)
            .OrderByDescending(s => (s.Modes & TransitModes.Rail) != 0).ThenByDescending(s => (s.Modes & settings.FastRail) != 0)
            .ThenBy(s => s.Location.DistanceTo(region.Center)).FirstOrDefault();
        return station is null ? new RallyPoint(regionId, region.Name, region.Center) : new RallyPoint(regionId, station.Name, station.Location);
    }
}
