using System.Globalization;

namespace TransitGames.UI.Settings;

public enum ThemePreference
{
    System,
    Light,
    Dark,
}

/// <summary>User-level app preferences (not tied to a game), stored in platform preferences.</summary>
public sealed class AppPreferences
{
    public const string LanguageSystem = "";
    public const string LanguagePolish = "pl";
    public const string LanguageEnglish = "en";

    private const string LanguageKey = "app.language";
    private const string ThemeKey = "app.theme";
    private const string NotificationsKey = "app.notifications";

    private readonly IPreferences _preferences;

    public AppPreferences(IPreferences preferences) => _preferences = preferences;

    /// <summary>"" = follow the device: Polish on Polish devices, English on all others.</summary>
    public string Language
    {
        get => _preferences.Get(LanguageKey, LanguageSystem);
        set => _preferences.Set(LanguageKey, value);
    }

    public ThemePreference Theme
    {
        get => Enum.TryParse<ThemePreference>(_preferences.Get(ThemeKey, nameof(ThemePreference.System)), out var t)
            ? t
            : ThemePreference.System;
        set => _preferences.Set(ThemeKey, value.ToString());
    }

    /// <summary>Game notifications (reminders and news from the other team); on by default.</summary>
    public bool NotificationsEnabled
    {
        get => _preferences.Get(NotificationsKey, true);
        set => _preferences.Set(NotificationsKey, value);
    }

    /// <summary>The language of the texts now: <see cref="LanguagePolish"/> or <see cref="LanguageEnglish"/>.</summary>
    public static string CurrentLanguage =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == LanguagePolish ? LanguagePolish : LanguageEnglish;

    /// <summary>
    /// Applies the language. Pages read their texts when they are created, so it comes before the first one or is
    /// followed by building them again. Only the defaults are set, never the culture of one thread: that way a change
    /// reaches every thread at once.
    /// </summary>
    public void ApplyLanguage()
    {
        (CultureInfo.DefaultThreadCurrentCulture, CultureInfo.DefaultThreadCurrentUICulture) = (null, null);
        if (Language is { Length: > 0 } language)
        {
            // Dates and numbers follow the chosen language too, so a Polish screen does not show "9/29/2026 2:39 PM".
            var culture = CultureInfo.GetCultureInfo(language);
            (CultureInfo.DefaultThreadCurrentCulture, CultureInfo.DefaultThreadCurrentUICulture) = (culture, culture);
        }
        else
        {
            CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo(CurrentLanguage);
        }
    }

    public void ApplyTheme(Application application) =>
        application.UserAppTheme = Theme switch
        {
            ThemePreference.Light => AppTheme.Light,
            ThemePreference.Dark => AppTheme.Dark,
            _ => AppTheme.Unspecified,
        };
}
