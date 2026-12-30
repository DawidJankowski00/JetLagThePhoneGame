using Microsoft.Extensions.Logging;
using TransitGames.Games.StationControl.Challenges;
using TransitGames.Games.StationControl.Resources;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Network;
using TransitGames.Geo.Overpass;
using TransitGames.Geo.Places;
using TransitGames.UI.Services;

namespace TransitGames.Games.StationControl.Maui.Services;

/// <summary>What the host's phone does before the game is created: the lines, the places of the challenges, a summary.</summary>
public sealed class GamePreparer(NetworkService network, PlacesNearStations places, IDialogService dialogs, ILogger<GamePreparer> logger)
{
    public async Task<bool> PrepareAsync(StationControlSettings settings)
    {
        var skipped = 0;
        settings.SetNetwork([]);
        try
        {
            settings.SetNetwork(await network.DownloadAsync(GameArea.FromDefinition(settings.Area!), settings.Stations));
            if (settings.Links.Count > 0)
            {
                // Closed stations stay on the map for years; no train stops there.
                var before = settings.Stations.Count;
                settings.Stations = [.. settings.Stations.Where(s => settings.Network.Degree(s.Id) > 0)];
                skipped = before - settings.Stations.Count;
                settings.SetNetwork(settings.Links);
            }
        }
        catch (OverpassException ex)
        {
            logger.LogWarning(ex, "Downloading the lines failed");
        }

        if (settings.Links.Count == 0 && !await dialogs.ConfirmAsync(StationControlStrings.PrepareTitle, StationControlStrings.PrepareNoLines, StationControlStrings.PrepareContinue, StationControlStrings.PrepareBack))
        {
            return false;
        }

        var random = Random.Shared;
        var searched = ChallengeSiteBuilder.StationsToSearch(settings.Stations, random);
        IReadOnlyList<NearbyPlace> found = [];
        try
        {
            found = await places.FindAsync(searched, ChallengePlaces.OnTheMap, ChallengeSiteBuilder.RadiusMeters);
        }
        catch (OverpassException ex)
        {
            logger.LogWarning(ex, "Downloading places for the challenges failed");
            if (!await dialogs.ConfirmAsync(StationControlStrings.PrepareTitle, StationControlStrings.PrepareNoPlaces, StationControlStrings.PrepareContinue, StationControlStrings.PrepareBack))
            {
                return false;
            }
        }

        settings.Challenges = ChallengeSiteBuilder.Build(settings.LoadCards(), settings.Stations, settings.Network, searched, found, random);
        if (settings.Challenges.Count < StationControlSettings.FirstChallenges)
        {
            await dialogs.AlertAsync(StationControlStrings.PrepareTitle, StationControlStrings.PrepareNoChallenges);
            return false;
        }

        return await dialogs.ConfirmAsync(
            StationControlStrings.PrepareTitle,
            string.Format(StationControlStrings.PrepareSummaryFormat, settings.Stations.Count, settings.Links.Count, settings.EffectiveStartingChips, settings.MaxLead)
                + (skipped > 0 ? "\n\n" + string.Format(StationControlStrings.PrepareSkippedFormat, skipped) : string.Empty),
            StationControlStrings.PrepareCreate,
            StationControlStrings.PrepareBack);
    }
}
