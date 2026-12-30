using System.Globalization;

namespace TransitGames.Core.Games;

/// <summary>Texts of card decks: language code → text.</summary>
public static class CardText
{
    /// <summary>In the current language, otherwise English, otherwise Polish.</summary>
    public static string Pick(IReadOnlyDictionary<string, string>? texts) =>
        texts is not null
        && (texts.TryGetValue(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, out var text) || texts.TryGetValue("en", out text) || texts.TryGetValue("pl", out text))
            ? text
            : string.Empty;
}
