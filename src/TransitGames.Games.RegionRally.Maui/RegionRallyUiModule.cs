using Microsoft.Extensions.Logging;
using TransitGames.Core.Games;
using TransitGames.Games.RegionRally.Maui.Pages;
using TransitGames.Games.RegionRally.Maui.Services;
using TransitGames.Games.RegionRally.Maui.ViewModels;
using TransitGames.Games.RegionRally.Maui.Views;
using TransitGames.Geo.Regions;
using TransitGames.UI.Games;
using TransitGames.UI.Services;

namespace TransitGames.Games.RegionRally.Maui;

public sealed class RegionRallyUiModule : GameUiModule<RegionRallyModule>
{
    public const string MainRoute = "region-rally-game";
    public const string ChallengesRoute = "region-rally-challenges";
    public const string HandRoute = "region-rally-hand";
    public const string ToolRoute = "region-rally-tool";
    public const string QuestionRoute = "region-rally-question";
    public const string ResultsRoute = "region-rally-results";

    public override string GameId => RegionRallyModule.GameId;

    public override IReadOnlyList<GameRoute> Routes { get; } =
    [
        new(MainRoute, typeof(RegionRallyPage)),
        new(ChallengesRoute, typeof(ChallengesPage)),
        new(HandRoute, typeof(HandPage)),
        new(ToolRoute, typeof(RallyToolPage)),
        new(QuestionRoute, typeof(QuestionPage)),
        new(ResultsRoute, typeof(RegionRallyResultsPage)),
    ];

    public override string GetGameRoute(string roleId) => MainRoute;

    public override string EventIcon(string eventType) => eventType switch
    {
        RallyEventTypes.Started => "🚦",
        RallyEventTypes.Entered => "🚏",
        RallyEventTypes.Escaped or RallyEventTypes.Border => "🔔",
        RallyEventTypes.Done => "✅",
        RallyEventTypes.Failed => "❌",
        RallyEventTypes.Opened => "🔓",
        RallyEventTypes.Played => "🎴",
        RallyEventTypes.Cards => "🔀",
        RallyEventTypes.Exchange => "🗓️",
        RallyEventTypes.Finished => "🏁",
        RallyEventTypes.Question => "📷",
        RallyEventTypes.Undone => "↩️",
        RallyEventTypes.Other => "•",
        _ => base.EventIcon(eventType),
    };

    public override View? CreateSettingsView(GameSettings settings, IServiceProvider services) =>
        settings is RegionRallySettings typed
            ? new RegionRallySettingsView(new RegionRallySettingsViewModel(
                typed,
                services.GetRequiredService<RegionService>(),
                services.GetRequiredService<IDialogService>(),
                services.GetRequiredService<ITextFilePicker>(),
                services.GetRequiredService<ILogger<RegionRallySettingsViewModel>>()))
            : null;

    public override Task<bool> PrepareAsync(GameSettings settings, IServiceProvider services) =>
        services.GetRequiredService<RallyPreparer>().PrepareAsync((RegionRallySettings)settings);

    protected override void RegisterUiServices(IServiceCollection services)
    {
        services.AddSingleton<RegionRallyController>();
        services.AddTransient<RallyPreparer>();
        services.AddTransient<RegionRallyViewModel>();
        services.AddTransient<RegionRallyResultsViewModel>();
    }
}
