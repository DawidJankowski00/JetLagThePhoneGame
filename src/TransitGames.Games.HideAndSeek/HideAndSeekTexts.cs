using System.Globalization;
using TransitGames.Games.HideAndSeek.Questions;
using TransitGames.Games.HideAndSeek.Resources;

namespace TransitGames.Games.HideAndSeek;

/// <summary>Localized texts built from game data.</summary>
public static class HideAndSeekTexts
{
    /// <summary>"1:23:45".</summary>
    public static string Duration(TimeSpan duration) => duration < TimeSpan.Zero
        ? "0:00:00"
        : string.Create(CultureInfo.InvariantCulture, $"{(int)duration.TotalHours}:{duration.Minutes:00}:{duration.Seconds:00}");

    /// <summary>"4:05", with hours when needed.</summary>
    public static string Countdown(TimeSpan left) =>
        left.TotalHours >= 1 ? Duration(left)
        : string.Create(CultureInfo.InvariantCulture, $"{Math.Max(0, left.Minutes)}:{Math.Max(0, left.Seconds):00}");

    /// <summary>"45 min", "2 h", "2 h 30 min".</summary>
    public static string Minutes(TimeSpan time)
    {
        var minutes = (int)Math.Round(time.TotalMinutes);
        return minutes < 60 ? string.Format(HideAndSeekStrings.MinutesFormat, minutes)
            : minutes % 60 == 0 ? string.Format(HideAndSeekStrings.HoursFormat, minutes / 60)
            : string.Format(HideAndSeekStrings.HoursMinutesFormat, minutes / 60, minutes % 60);
    }

    public static string Distance(double meters) => meters < 1000
        ? string.Format(CultureInfo.CurrentCulture, "{0:0} m", meters)
        : string.Format(CultureInfo.CurrentCulture, "{0:0.#} km", meters / 1000);

    /// <summary>"17:30", or with the day when it is not today.</summary>
    public static string LocalTime(DateTimeOffset at)
    {
        var local = at.ToLocalTime();
        return local.ToString(local.Date == DateTime.Today ? "HH:mm" : "ddd HH:mm", CultureInfo.CurrentCulture);
    }

    public static string Coins(int amount) => string.Format(HideAndSeekStrings.CoinsFormat, amount);

    public static string Preset(HideAndSeekPreset preset) =>
        preset == HideAndSeekPreset.Expedition ? HideAndSeekStrings.PresetExpedition : HideAndSeekStrings.PresetCity;

    public static string Category(QuestionCategory category) =>
        HideAndSeekStrings.ResourceManager.GetString("Category_" + category, HideAndSeekStrings.Culture) ?? category.ToString();

    /// <summary>The question as the seekers ask it; a radar with its radius.</summary>
    public static string Question(MenuQuestion question, double? radiusMeters) => question.Kind switch
    {
        QuestionKind.Radar => string.Format(HideAndSeekStrings.RadarFormat, radiusMeters is { } radius ? Distance(radius) : HideAndSeekStrings.RadarAny),
        QuestionKind.CameCloser => string.Format(HideAndSeekStrings.ThermometerFormat, Distance(radiusMeters ?? 0)),
        _ => question.LocalizedText,
    };

    /// <summary>The question before it is asked.</summary>
    public static string Question(MenuQuestion question, HideAndSeekSettings settings) => Question(question, DistanceOf(question, settings));

    public static string Question(MenuQuestion question, QuestionSpec spec) => Question(question, spec.RadiusMeters);

    /// <summary>The distance a question is about: radius of a radar, length of a thermometer.</summary>
    public static double? DistanceOf(MenuQuestion question, HideAndSeekSettings settings) => settings.RadarRadius(question) ?? settings.ThermometerDistance(question);

    /// <summary>"north-east" for an index into the eight directions.</summary>
    public static string Direction(int index) => HideAndSeekStrings.Directions.Split('|')[index];

    /// <summary>"yes: 1 of 2, no: 2 of 4": how many cards a question brings the hider.</summary>
    public static string Reward(QuestionCategory category) => category switch
    {
        QuestionCategory.Photo => string.Format(HideAndSeekStrings.RewardFormat, 1, 1),
        QuestionCategory.Weather => string.Format(HideAndSeekStrings.RewardFormat, 1, 2),
        _ => string.Format(HideAndSeekStrings.RewardGuessFormat, string.Format(HideAndSeekStrings.RewardFormat, 1, 2), string.Format(HideAndSeekStrings.RewardFormat, 2, 4)),
    };

    public static IReadOnlyList<string> Options(MenuQuestion question) =>
        question.LocalizedOptions ?? [HideAndSeekStrings.AnswerYes, HideAndSeekStrings.AnswerNo];

    public static string Answer(MenuQuestion question, HiderAnswer? answer) => answer switch
    {
        null => HideAndSeekStrings.AnswerPending,
        { Impossible: true } => HideAndSeekStrings.AnswerImpossible,
        { Refused: true } => HideAndSeekStrings.AnswerRefused,
        { Replaced: true } => HideAndSeekStrings.AnswerReplaced,
        { Option: { } option } => Options(question).ElementAtOrDefault(option) ?? option.ToString(CultureInfo.CurrentCulture),
        { Text: { Length: > 0 } text } => text,
        { Media: not null } => question.Input == AnswerInput.Sound ? HideAndSeekStrings.AnswerSound : HideAndSeekStrings.AnswerPhoto,
        { Trace: not null } => HideAndSeekStrings.AnswerTrace,
        _ => HideAndSeekStrings.AnswerDone,
    };

    /// <summary>One line about the outcome, or about the standing while the game is on.</summary>
    public static string Headline(HideAndSeekSession session, DateTimeOffset now)
    {
        if (!session.IsStarted)
        {
            return HideAndSeekStrings.ResultNotStarted;
        }

        var best = session.Runs(now).FirstOrDefault(r => r.Time > TimeSpan.Zero);
        var over = session.Phase(now) == HideAndSeekPhase.GameOver;
        return best is null ? over ? HideAndSeekStrings.ResultNobody : HideAndSeekStrings.ResultOpen
            : string.Format(over ? HideAndSeekStrings.ResultWinnerFormat : HideAndSeekStrings.ResultLeaderFormat, best.Hider.Name, Duration(best.Time));
    }
}
