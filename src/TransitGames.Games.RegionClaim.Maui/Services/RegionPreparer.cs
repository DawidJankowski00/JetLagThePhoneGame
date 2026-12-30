using Microsoft.Extensions.Logging;
using TransitGames.Games.RegionClaim.Challenges;
using TransitGames.Games.RegionClaim.Resources;
using TransitGames.Geo.Overpass;
using TransitGames.Geo.Places;
using TransitGames.Geo.Regions;
using TransitGames.UI.Services;

namespace TransitGames.Games.RegionClaim.Maui.Services;

/// <summary>What the host's phone does before the game is created: places for the challenges, a card for every region.</summary>
public sealed class RegionPreparer(PlacesInRegions places, IDialogService dialogs, ILogger<RegionPreparer> logger)
{
    /// <summary>Fewer would be over before it gets interesting.</summary>
    public const int LeastRegions = 4;

    /// <summary>Regions this large on average have nearly everything a card asks for.</summary>
    private const double LargeKm2 = 150;

    public async Task<bool> PrepareAsync(RegionClaimSettings settings)
    {
        if (settings.Regions.Count < LeastRegions)
        {
            await dialogs.AlertAsync(RegionClaimStrings.PrepareTitle, string.Format(RegionClaimStrings.PrepareFewFormat, LeastRegions));
            return false;
        }

        IReadOnlyDictionary<string, IReadOnlyList<NearbyPlace>>? found = null;
        if (settings.Regions.Average(r => r.AreaKm2) < LargeKm2)
        {
            try
            {
                found = await places.FindAsync(settings.Regions, RegionPlaces.All);
            }
            catch (OverpassException ex)
            {
                logger.LogWarning(ex, "Downloading places for the challenges failed");
                if (!await dialogs.ConfirmAsync(RegionClaimStrings.PrepareTitle, RegionClaimStrings.PrepareNoPlaces, RegionClaimStrings.PrepareContinue, RegionClaimStrings.PrepareBack))
                {
                    return false;
                }

                found = new Dictionary<string, IReadOnlyList<NearbyPlace>>();
            }
        }

        settings.Challenges = RegionAssigner.Assign(settings.Regions, settings.LoadCards(), found, Random.Shared);
        return await dialogs.ConfirmAsync(
            RegionClaimStrings.PrepareTitle,
            string.Format(RegionClaimStrings.PrepareSummaryFormat, settings.Regions.Count, RegionClaimTexts.Length(settings.EffectiveDuration), settings.Budget, settings.Currency)
                + (settings.Regions.Count > settings.LoadCards().Count ? "\n\n" + RegionClaimStrings.PrepareRepeats : string.Empty),
            RegionClaimStrings.PrepareCreate,
            RegionClaimStrings.PrepareBack);
    }
}
