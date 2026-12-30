using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Plugin.Maui.Audio;
using TransitGames.Core.Games;
using TransitGames.Games.HideAndSeek.Maui.Media;
using TransitGames.Games.HideAndSeek.Maui.Pages;
using TransitGames.Games.HideAndSeek.Maui.Services;
using TransitGames.Games.HideAndSeek.Maui.ViewModels;
using TransitGames.Games.HideAndSeek.Maui.Views;
using TransitGames.UI.Games;
using TransitGames.UI.Services;

namespace TransitGames.Games.HideAndSeek.Maui;

public sealed class HideAndSeekUiModule : GameUiModule<HideAndSeekModule>
{
    public const string MainRoute = "hideandseek-game";
    public const string MenuRoute = "hideandseek-menu";
    public const string AnswerRoute = "hideandseek-answer";
    public const string DiceRoute = "hideandseek-dice";
    public const string HandRoute = "hideandseek-hand";
    public const string NotebookRoute = "hideandseek-notebook";
    public const string ResultsRoute = "hideandseek-results";

    public override string GameId => HideAndSeekModule.GameId;

    public override IReadOnlyList<GameRoute> Routes { get; } =
    [
        new(MainRoute, typeof(HideAndSeekGamePage)),
        new(MenuRoute, typeof(QuestionMenuPage)),
        new(AnswerRoute, typeof(AnswerPage)),
        new(DiceRoute, typeof(DicePage)),
        new(HandRoute, typeof(HandPage)),
        new(NotebookRoute, typeof(NotebookPage)),
        new(ResultsRoute, typeof(ResultsPage)),
    ];

    public override string GetGameRoute(string roleId) => MainRoute;

    public override string EventIcon(string eventType) => eventType switch
    {
        HideAndSeekEvents.GameStarted => "🚦",
        HideAndSeekEvents.RoundStarted => "🔄",
        HideAndSeekEvents.CurseRolled => "🎲",
        HideAndSeekEvents.TaskReported => "✅",
        HideAndSeekEvents.ThermometerStarted => "🌡️",
        HideAndSeekEvents.CardPlayed => "🧳",
        HideAndSeekEvents.FindReported => "✋",
        HideAndSeekEvents.EndgameStarted => "🔦",
        HideAndSeekEvents.GameEnded => "🏆",
        _ => base.EventIcon(eventType),
    };

    public override View? CreateSettingsView(GameSettings settings, IServiceProvider services) =>
        settings is HideAndSeekSettings typed
            ? new HideAndSeekSettingsView(new HideAndSeekSettingsViewModel(
                typed,
                services.GetRequiredService<IDialogService>(),
                services.GetRequiredService<ITextFilePicker>(),
                services.GetRequiredService<ILogger<HideAndSeekSettingsViewModel>>()))
            : null;

    protected override void RegisterUiServices(IServiceCollection services)
    {
        services.TryAddSingleton(MediaPicker.Default);
        services.TryAddSingleton(AudioManager.Current);
        services.AddSingleton<HideAndSeekController>();
        services.AddSingleton<GameMedia>();
        services.AddSingleton<PhotoTaker>();
        services.AddSingleton<SoundRecorder>();
        services.AddTransient<HideAndSeekGameViewModel>();
        services.AddTransient<QuestionMenuViewModel>();
        services.AddTransient<AnswerViewModel>();
        services.AddTransient<DiceViewModel>();
        services.AddTransient<HandViewModel>();
        services.AddTransient<NotebookViewModel>();
        services.AddTransient<ResultsViewModel>();
    }
}
