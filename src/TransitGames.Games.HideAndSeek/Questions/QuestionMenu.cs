using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using TransitGames.Core.Games;
using TransitGames.Geo.Weather;

namespace TransitGames.Games.HideAndSeek.Questions;

/// <summary>Categories of the menu. Each has one price and one cooldown (<see cref="Precise"/> has none).</summary>
public enum QuestionCategory
{
    Compare,
    Radar,
    Photo,
    Task,
    Precise,

    /// <summary>Expert mode only, like <see cref="Weather"/>.</summary>
    Thermometer,
    Weather,
}

/// <summary>What a question means, i.e. how its answer is worked out and what it rules out on the map.</summary>
public enum QuestionKind
{
    /// <summary>Only the hider can answer; nothing is computed.</summary>
    Manual,

    /// <summary>North (yes) or south of the seekers.</summary>
    Latitude,

    /// <summary>East (yes) or west of the seekers.</summary>
    Longitude,

    /// <summary>Higher than the seekers, from the altitude of both phones (a hint only: GPS altitude is rough).</summary>
    Altitude,

    /// <summary>In the same administrative region (<see cref="MenuQuestion.Level"/>).</summary>
    SameRegion,

    /// <summary>The same nearest place (<see cref="MenuQuestion.Place"/>).</summary>
    SameNearest,

    /// <summary>Closer than the seekers to the nearest place.</summary>
    CloserToPlace,

    /// <summary>Closer than the seekers to the edge of the game area.</summary>
    CloserToEdge,

    /// <summary>The name of the hider's nearest station has more letters.</summary>
    LongerStationName,

    /// <summary>The name of the hider's nearest station comes earlier in the alphabet.</summary>
    EarlierStationName,

    /// <summary>Within a distance of the seekers.</summary>
    Radar,

    /// <summary>Walking time to the nearest station (a hint from the straight line).</summary>
    WalkToStation,

    /// <summary>The same nearest parallel, counted in steps of <see cref="MenuQuestion.StepDegrees"/>.</summary>
    SameParallel,

    /// <summary>The same nearest meridian.</summary>
    SameMeridian,

    /// <summary>The names of the nearest stations begin with the same letter.</summary>
    SameInitial,

    /// <summary>Closer to the seekers now than when they set off (<see cref="QuestionSpec.From"/>).</summary>
    CameCloser,

    /// <summary>More of a <see cref="MenuQuestion.Weather"/> value than where the seekers are.</summary>
    MoreWeather,
}

/// <summary>How the hider answers.</summary>
public enum AnswerInput
{
    /// <summary>One of <see cref="MenuQuestion.Options"/>, or yes/no.</summary>
    Choice,
    Text,
    Photo,
    Sound,

    /// <summary>A walk recorded by the app, sent as a shape without its place.</summary>
    Trace,
}

/// <summary>Whether a question belongs to the menu of the expert mode.</summary>
public enum ExpertUse
{
    /// <summary>Only without the expert mode.</summary>
    No,
    Also,
    Only,
}

/// <summary>A question of the menu. Texts are per language.</summary>
public sealed record MenuQuestion
{
    public required string Id { get; init; }

    public required QuestionCategory Category { get; init; }

    public QuestionKind Kind { get; init; }

    public AnswerInput Input { get; init; }

    public Dictionary<string, string> Text { get; init; } = [];

    /// <summary>A condition the answer must meet, e.g. what has to be visible in a photo.</summary>
    public Dictionary<string, string> Rule { get; init; } = [];

    /// <summary>Answers per language, "yes" first; empty = yes/no.</summary>
    public Dictionary<string, List<string>> Options { get; init; } = [];

    /// <summary>Only in this preset (the menu then has another question in its place in the other one).</summary>
    public HideAndSeekPreset? Preset { get; init; }

    public ExpertUse Expert { get; init; }

    /// <summary>Place category of <see cref="QuestionKind.SameNearest"/> and <see cref="QuestionKind.CloserToPlace"/>.</summary>
    public string? Place { get; init; }

    /// <summary>OpenStreetMap admin levels of <see cref="QuestionKind.SameRegion"/>, the first that exists counts.</summary>
    public List<int> Level { get; init; } = [];

    /// <summary>Position among the radar questions (index into the radii of the settings).</summary>
    public int? RadarIndex { get; init; }

    /// <summary>Position among the thermometers (index into the distances of the settings).</summary>
    public int? ThermometerIndex { get; init; }

    /// <summary>Distance between the lines of <see cref="QuestionKind.SameParallel"/> and <see cref="QuestionKind.SameMeridian"/>.</summary>
    public double StepDegrees { get; init; } = 1;

    public WeatherValue Weather { get; init; }

    /// <summary>The app draws where in the zone the photo is taken and which way the camera looks.</summary>
    public bool IsRandomSpot { get; init; }

    /// <summary>A photo the hider can take without moving, so also once the seekers are in the zone.</summary>
    public bool IsInPlace { get; init; }

    [JsonIgnore]
    public string LocalizedText => Localize(Text) ?? Id;

    [JsonIgnore]
    public string? LocalizedRule => Localize(Rule);

    /// <summary>The choices in the current language; null = yes/no.</summary>
    [JsonIgnore]
    public IReadOnlyList<string>? LocalizedOptions => Localize(Options);

    /// <summary>It takes leaving the hiding place, so it is impossible once the seekers are in the zone.</summary>
    [JsonIgnore]
    public bool NeedsMoving => Category is QuestionCategory.Photo or QuestionCategory.Task && !IsInPlace;

    internal static T? Localize<T>(IReadOnlyDictionary<string, T> texts)
        where T : class =>
        texts.TryGetValue(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, out var text) ? text
        : texts.TryGetValue("pl", out var polish) ? polish
        : texts.Values.FirstOrDefault();
}

/// <summary>The question menu (<c>Questions/menu.json</c>): prices per category and the questions of one preset.</summary>
public sealed class QuestionMenu
{
    private static readonly Lazy<MenuFile> File = new(Load);
    private readonly Dictionary<string, MenuQuestion> _questions;

    private QuestionMenu(IReadOnlyDictionary<QuestionCategory, int> prices, IEnumerable<MenuQuestion> questions)
    {
        Prices = prices;
        Questions = [.. questions];
        _questions = Questions.ToDictionary(q => q.Id, StringComparer.Ordinal);
    }

    public IReadOnlyDictionary<QuestionCategory, int> Prices { get; }

    /// <summary>In the order of the menu.</summary>
    public IReadOnlyList<MenuQuestion> Questions { get; }

    public static QuestionMenu For(HideAndSeekPreset preset, bool expert = false) =>
        new(File.Value.Prices, File.Value.Questions.Where(q => (q.Preset is null || q.Preset == preset) && q.Expert != (expert ? ExpertUse.No : ExpertUse.Only)));

    /// <summary>In the order of the menu.</summary>
    public IEnumerable<QuestionCategory> Categories => Questions.Select(q => q.Category).Distinct();

    public MenuQuestion? Find(string id) => _questions.GetValueOrDefault(id);

    public IEnumerable<MenuQuestion> In(QuestionCategory category) => Questions.Where(q => q.Category == category);

    private static MenuFile Load()
    {
        using var stream = typeof(QuestionMenu).Assembly.GetManifestResourceStream("menu.json")
            ?? throw new InvalidOperationException("The question menu is missing.");
        return JsonSerializer.Deserialize<MenuFile>(stream, GameJson.Options)
            ?? throw new InvalidOperationException("The question menu is empty.");
    }

    private sealed record MenuFile(Dictionary<QuestionCategory, int> Prices, List<MenuQuestion> Questions);
}
