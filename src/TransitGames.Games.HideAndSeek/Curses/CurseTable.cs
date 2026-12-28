using System.Text.Json;
using System.Text.Json.Serialization;
using TransitGames.Core.Games;
using TransitGames.Games.HideAndSeek.Questions;

namespace TransitGames.Games.HideAndSeek.Curses;

/// <summary>What the app does with a curse (shown to players as a disruption).</summary>
public enum CurseEffect
{
    /// <summary>The seekers may not ask until they report the task as done.</summary>
    TaskBeforeQuestion,

    /// <summary>A duty the app only reminds of until the seekers report it as done.</summary>
    Duty,

    /// <summary>No questions at all for a time.</summary>
    NoQuestions,

    /// <summary>No questions of <see cref="CurseDefinition.Categories"/> for a time.</summary>
    NoCategories,

    /// <summary>The seekers' map is covered for a time.</summary>
    NoMap,

    /// <summary>The next <see cref="CurseDefinition.Count"/> questions pay double.</summary>
    DoublePay,

    /// <summary>A rule for a time, on the seekers' honour.</summary>
    HonourTime,

    /// <summary>The hider may move to another hiding place.</summary>
    Relocate,
}

public sealed record CurseDefinition
{
    public required string Id { get; init; }

    /// <summary>The sum of the dice that gives this curse; the last one also covers every higher sum.</summary>
    public required int Sum { get; init; }

    public required CurseEffect Effect { get; init; }

    public Dictionary<string, string> Title { get; init; } = [];

    public Dictionary<string, string> Text { get; init; } = [];

    /// <summary>Length of timed effects.</summary>
    public int Minutes { get; init; }

    /// <summary>The length follows <see cref="HideAndSeekSettings.CurseTimePercent"/>.</summary>
    public bool IsScaled { get; init; }

    /// <summary>After a failed attempt at a task: minutes before the next one (0 = try again at once).</summary>
    public int RetryMinutes { get; init; }

    public int Count { get; init; }

    public List<QuestionCategory> Categories { get; init; } = [];

    [JsonIgnore]
    public bool IsTask => Effect is CurseEffect.TaskBeforeQuestion or CurseEffect.Duty;

    [JsonIgnore]
    public string LocalizedTitle => MenuQuestion.Localize(Title) ?? Id;

    /// <summary>The text for this game, with the length filled in for <c>{0}</c>.</summary>
    public string LocalizedText(HideAndSeekSettings settings) =>
        string.Format(MenuQuestion.Localize(Text) ?? string.Empty, HideAndSeekTexts.Minutes(
            Effect == CurseEffect.Relocate ? settings.RelocationTime : settings.CurseTime(this)));
}

/// <summary>The curses by the sum of the dice, configurable as JSON (<c>Curses/curses.json</c>). The higher the sum, the worse for the seekers.</summary>
public sealed class CurseTable
{
    private readonly IReadOnlyList<CurseDefinition> _curses;

    private CurseTable(IEnumerable<CurseDefinition> curses) => _curses = [.. curses.OrderBy(c => c.Sum)];

    public static CurseTable BuiltIn { get; } = LoadBuiltIn();

    public IReadOnlyList<CurseDefinition> Curses => _curses;

    public CurseDefinition ForSum(int sum) => _curses.LastOrDefault(c => c.Sum <= sum) ?? _curses[0];

    public static CurseTable Parse(string json)
    {
        var curses = JsonSerializer.Deserialize<TableFile>(json, GameJson.Options)?.Curses ?? [];
        if (curses.Count == 0 || curses[..].Min(c => c.Sum) != 1
            || curses.GroupBy(c => c.Id).Any(g => g.Count() > 1) || curses.GroupBy(c => c.Sum).Any(g => g.Count() > 1))
        {
            throw new JsonException("A curse table needs unique ids and sums, starting with 1.");
        }

        foreach (var curse in curses)
        {
            var timed = curse.Effect is CurseEffect.NoQuestions or CurseEffect.NoCategories or CurseEffect.NoMap or CurseEffect.HonourTime;
            if (curse.Title.Values.All(string.IsNullOrWhiteSpace) || curse.Text.Values.All(string.IsNullOrWhiteSpace)
                || timed != curse.Minutes > 0
                || curse.Effect == CurseEffect.NoCategories != curse.Categories.Count > 0
                || curse.Effect == CurseEffect.DoublePay != curse.Count > 0)
            {
                throw new JsonException($"Curse '{curse.Id}' is incomplete for its effect.");
            }
        }

        return new CurseTable(curses);
    }

    private static CurseTable LoadBuiltIn()
    {
        using var stream = typeof(CurseTable).Assembly.GetManifestResourceStream("curses.json")
            ?? throw new InvalidOperationException("The curse table is missing.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    private sealed record TableFile(List<CurseDefinition> Curses);
}
