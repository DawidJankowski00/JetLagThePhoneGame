using Microsoft.Extensions.Logging;
using TransitGames.Core.Games;
using TransitGames.Games.RegionClaim.Maui.Pages;
using TransitGames.Games.RegionClaim.Maui.Services;
using TransitGames.Games.RegionClaim.Maui.ViewModels;
using TransitGames.Games.RegionClaim.Maui.Views;
using TransitGames.Games.RegionClaim.Resources;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Regions;
using TransitGames.UI.Games;
using TransitGames.UI.Services;

namespace TransitGames.Games.RegionClaim.Maui;

public sealed class RegionClaimUiModule : GameUiModule<RegionClaimModule>
{
    public const string MainRoute = "region-claim-game";
    public const string ResultsRoute = "region-claim-results";
    public const string ToolRoute = "region-claim-tool";

    public override string GameId => RegionClaimModule.GameId;

    public override IReadOnlyList<GameRoute> Routes { get; } =
    [
        new(MainRoute, typeof(RegionClaimPage)),
        new(ResultsRoute, typeof(RegionClaimResultsPage)),
        new(ToolRoute, typeof(RegionToolPage)),
    ];

    public override string GetGameRoute(string roleId) => MainRoute;

    public override bool UsesStations => false;

    public override IReadOnlyDictionary<string, Func<GameArea>> ReadyAreas => new Dictionary<string, Func<GameArea>>
    {
        [RegionClaimStrings.EuropeArea] = () => RegionBuilder.AreaOf(RegionClaimStrings.EuropeArea, [.. EuropeRegions.All().Where(r => !EuropeRegions.OffAtFirst.Contains(r.Id))]),
    };

    public override string EventIcon(string eventType) => eventType switch
    {
        RegionClaimEventTypes.GameStarted => "🚦",
        RegionClaimEventTypes.Claimed => "📌",
        RegionClaimEventTypes.Opened => "📨",
        RegionClaimEventTypes.ClockStarted => "⏱️",
        RegionClaimEventTypes.SealedRegion => "🔒",
        RegionClaimEventTypes.Stolen => "🔀",
        RegionClaimEventTypes.Failed => "🚧",
        RegionClaimEventTypes.Spent => "🎫",
        RegionClaimEventTypes.Corrected => "🔧",
        RegionClaimEventTypes.Undone => "↩️",
        _ => base.EventIcon(eventType),
    };

    public override View? CreateSettingsView(GameSettings settings, IServiceProvider services) =>
        settings is RegionClaimSettings typed
            ? new RegionClaimSettingsView(new RegionClaimSettingsViewModel(
                typed,
                services.GetRequiredService<RegionService>(),
                services.GetRequiredService<IDialogService>(),
                services.GetRequiredService<ITextFilePicker>(),
                services.GetRequiredService<ILogger<RegionClaimSettingsViewModel>>()))
            : null;

    public override Task<bool> PrepareAsync(GameSettings settings, IServiceProvider services) =>
        services.GetRequiredService<RegionPreparer>().PrepareAsync((RegionClaimSettings)settings);

    protected override void RegisterUiServices(IServiceCollection services)
    {
        services.AddSingleton<RegionClaimController>();
        services.AddTransient<RegionPreparer>();
        services.AddTransient<RegionClaimViewModel>();
        services.AddTransient<RegionClaimResultsViewModel>();
    }
}
