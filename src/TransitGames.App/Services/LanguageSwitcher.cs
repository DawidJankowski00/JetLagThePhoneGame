using TransitGames.UI.Settings;

namespace TransitGames.App.Services;

/// <summary>Changes the language at once: all pages are built again, because they read their texts when they are created.</summary>
public sealed class LanguageSwitcher(AppPreferences preferences, IServiceProvider services)
{
    /// <summary>The language the texts are not in now.</summary>
    public static string Other => AppPreferences.CurrentLanguage == AppPreferences.LanguagePolish ? AppPreferences.LanguageEnglish : AppPreferences.LanguagePolish;

    public void Switch(string language)
    {
        preferences.Language = language;
        var window = Application.Current!.Windows[0];

        // Not inside the event of a control that is about to go away.
        window.Dispatcher.Dispatch(() =>
        {
            preferences.ApplyLanguage();
            window.Page = services.GetRequiredService<AppShell>();
        });
    }
}
