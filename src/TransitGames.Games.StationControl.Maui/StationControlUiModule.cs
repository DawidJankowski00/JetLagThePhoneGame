using Microsoft.Extensions.Logging;
using TransitGames.Core.Games;
using TransitGames.Games.StationControl.Maui.Pages;
using TransitGames.Games.StationControl.Maui.Services;
using TransitGames.Games.StationControl.Maui.ViewModels;
using TransitGames.Games.StationControl.Maui.Views;
using TransitGames.UI.Games;
using TransitGames.UI.Services;

namespace TransitGames.Games.StationControl.Maui;

public sealed class StationControlUiModule : GameUiModule<StationControlModule>
{
    public const string MainRoute = "station-control-game";
    public const string ResultsRoute = "station-control-results";
    public const string ToolRoute = "station-control-tool";

    public override string GameId => StationControlModule.GameId;

    public override IReadOnlyList<GameRoute> Routes { get; } =
    [
        new(MainRoute, typeof(StationControlPage)),
        new(ResultsRoute, typeof(StationControlResultsPage)),
        new(ToolRoute, typeof(ToolPage)),
    ];

    public override string GetGameRoute(string roleId) => MainRoute;

    public override string EventIcon(string eventType) => eventType switch
    {
        StationControlEventTypes.GameStarted => "🚦",
        StationControlEventTypes.Claimed => "🚉",
        StationControlEventTypes.Taken => "🔄",
        StationControlEventTypes.Toll => "💸",
        StationControlEventTypes.ChallengeOpened => "📍",
        StationControlEventTypes.ChallengeStarted => "⏱️",
        StationControlEventTypes.ChallengeDone => "✅",
        StationControlEventTypes.ChallengeFailed => "🚧",
        StationControlEventTypes.ChallengeSwapped => "♻️",
        StationControlEventTypes.Adjusted => "🔧",
        StationControlEventTypes.LinkChanged => "🛤️",
        StationControlEventTypes.Undone => "↩️",
        _ => base.EventIcon(eventType),
    };

    public override View? CreateSettingsView(GameSettings settings, IServiceProvider services) =>
        settings is StationControlSettings typed
            ? new StationControlSettingsView(new StationControlSettingsViewModel(
                typed,
                services.GetRequiredService<IDialogService>(),
                services.GetRequiredService<ITextFilePicker>(),
                services.GetRequiredService<ILogger<StationControlSettingsViewModel>>()))
            : null;

    public override Task<bool> PrepareAsync(GameSettings settings, IServiceProvider services) =>
        services.GetRequiredService<GamePreparer>().PrepareAsync((StationControlSettings)settings);

    protected override void RegisterUiServices(IServiceCollection services)
    {
        services.AddSingleton<StationControlController>();
        services.AddSingleton<SoundBox>();
        services.AddTransient<GamePreparer>();
        services.AddTransient<StationControlViewModel>();
        services.AddTransient<StationControlResultsViewModel>();
    }
}
