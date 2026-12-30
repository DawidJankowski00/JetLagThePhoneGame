using System.Text.Json.Serialization;
using TransitGames.Core.Games;
using TransitGames.Core.Timing;
using TransitGames.Games.HideAndSeek.Cards;
using TransitGames.Games.HideAndSeek.Curses;
using TransitGames.Games.HideAndSeek.Questions;

namespace TransitGames.Games.HideAndSeek;

/// <summary>Ready-made sets of times and distances; every value can still be changed afterwards.</summary>
public enum HideAndSeekPreset
{
    /// <summary>One city, one day.</summary>
    City,

    /// <summary>A whole country, several days, with a break every night.</summary>
    Expedition,
}

/// <summary>
/// Rules of a game of Hide and Seek. Fixed when the host creates the game. Prices of questions belong to the menu
/// (<see cref="QuestionMenu"/>) and are the same in every preset: what matters for the balance is how many questions
/// pay for one die, not how long the game takes.
/// </summary>
public sealed class HideAndSeekSettings : GameSettings
{
    /// <summary>1 = one round with cards (no version stored), 2 = these rules; see Legacy.</summary>
    public const int CurrentRulesVersion = 2;

    private NightBreak? _clock;
    private QuestionMenu? _menu;
    private CurseTable? _curses;

    public HideAndSeekSettings() => ApplyPreset(HideAndSeekPreset.City);

    public int RulesVersion { get; set; } = CurrentRulesVersion;

    /// <summary>A game played under older rules, kept for the history: read-only, only its stored result is shown.</summary>
    public bool IsLegacy { get; set; }

    public HideAndSeekPreset Preset { get; set; }

    /// <summary>
    /// Instead of coins and dice the hider collects cards, a wrong guess of the seekers brings twice as many, and the
    /// menu has other questions. Change it with <see cref="ApplyExpertMode"/>.
    /// </summary>
    public bool ExpertMode { get; set; }

    /// <summary>Time from the start to the end of the game, nights included.</summary>
    public TimeSpan GameDuration { get; set; }

    /// <summary>How long a hider travels before the clock starts and the seekers may ask.</summary>
    public TimeSpan HidingTime { get; set; }

    /// <summary>The hider stays within this distance of the place where the hiding time ended.</summary>
    public double ZoneRadiusMeters { get; set; }

    /// <summary>Between two questions of the same category (precise questions have no cooldown).</summary>
    public TimeSpan CategoryCooldown { get; set; }

    /// <summary>Time to answer; after that the hider's clock stands still until the answer.</summary>
    public TimeSpan AnswerTime { get; set; }

    /// <summary>Time to answer photo requests and tasks.</summary>
    public TimeSpan PhotoTime { get; set; }

    /// <summary>Time to move to another hiding place after the best roll.</summary>
    public TimeSpan RelocationTime { get; set; }

    /// <summary>Length of long curses in percent of the table, which is written for <see cref="HideAndSeekPreset.Expedition"/>.</summary>
    public int CurseTimePercent { get; set; }

    public int DiePrice { get; set; } = 50;

    /// <summary>Radii of the radar questions, in the order of the menu (the last radar question is free to choose).</summary>
    public List<double> RadarRadiiMeters { get; set; } = [];

    /// <summary>How far the seekers travel with a thermometer (expert mode), in the order of the menu.</summary>
    public List<double> ThermometerMeters { get; set; } = [];

    /// <summary>Length of the bonuses on cards in percent of the deck, which is written for <see cref="HideAndSeekPreset.Expedition"/>.</summary>
    public int BonusTimePercent { get; set; } = 100;

    /// <summary>How many cards the hider can hold.</summary>
    public int HandLimit { get; set; } = 6;

    public bool NightBreakEnabled { get; set; }

    public TimeSpan NightBreakStart { get; set; } = new(17, 30, 0);

    public TimeSpan NightBreakEnd { get; set; } = new(7, 30, 0);

    /// <summary>Time zone of the night break: the host's, so that all devices agree.</summary>
    public string TimeZoneId { get; set; } = TimeZoneInfo.Local.Id;

    /// <summary>Custom curse table (JSON, same format as the built-in <c>Curses/curses.json</c>); null = built-in.</summary>
    public string? CursesJson { get; set; }

    /// <summary>Counts playing time (skips the nights). Do not change the settings after the first use.</summary>
    [JsonIgnore]
    public NightBreak Clock => _clock ??= new NightBreak(NightBreakEnabled, NightBreakStart, NightBreakEnd, NightBreak.FindTimeZone(TimeZoneId));

    [JsonIgnore]
    public QuestionMenu Menu => _menu ??= QuestionMenu.For(Preset, ExpertMode);

    [JsonIgnore]
    public CurseTable Curses => _curses ??= CursesJson is { Length: > 0 } json ? CurseTable.Parse(json) : CurseTable.BuiltIn;

    [JsonIgnore]
    public CardDeck Deck => CardDeck.BuiltIn;

    public TimeSpan TimeToAnswer(MenuQuestion question) =>
        question.Category is QuestionCategory.Photo or QuestionCategory.Task ? PhotoTime : AnswerTime;

    /// <summary>Length of the timed part of a curse in this game.</summary>
    public TimeSpan CurseTime(CurseDefinition curse) =>
        TimeSpan.FromMinutes(curse.IsScaled ? Math.Max(1, Math.Round(curse.Minutes * CurseTimePercent / 100.0)) : curse.Minutes);

    /// <summary>Radius of a radar question; null for the one the seekers choose themselves.</summary>
    public double? RadarRadius(MenuQuestion question) =>
        question.RadarIndex is { } index && index < RadarRadiiMeters.Count ? RadarRadiiMeters[index] : null;

    public double? ThermometerDistance(MenuQuestion question) =>
        question.ThermometerIndex is { } index && index < ThermometerMeters.Count ? ThermometerMeters[index] : null;

    /// <summary>What a bonus card is worth here.</summary>
    public int BonusMinutes(int minutes) => (int)Math.Max(1, Math.Round(minutes * BonusTimePercent / 100.0));

    public void ApplyExpertMode(bool isOn)
    {
        ExpertMode = isOn;
        _menu = null;
        var expedition = Preset == HideAndSeekPreset.Expedition;

        // Fewer radars in the expert mode: neither the smallest, nor the largest, nor one to choose.
        RadarRadiiMeters = (expedition, isOn) switch
        {
            (true, true) => [400, 8000, 16_000, 40_000, 80_000],
            (true, false) => [30, 150, 800, 1500, 5000, 8000, 16_000, 40_000, 80_000],
            (false, true) => [250, 1000, 2000, 3000, 5000],
            (false, false) => [30, 100, 250, 500, 1000, 2000, 3000, 5000, 10_000],
        };
        ThermometerMeters = expedition ? [40_000, 80_000] : [2000, 4000];
        BonusTimePercent = expedition ? 100 : 20;
    }

    public void ApplyPreset(HideAndSeekPreset preset)
    {
        Preset = preset;
        var expedition = preset == HideAndSeekPreset.Expedition;
        GameDuration = expedition ? TimeSpan.FromDays(4) : TimeSpan.FromHours(6);
        HidingTime = TimeSpan.FromMinutes(expedition ? 150 : 45);
        ZoneRadiusMeters = expedition ? 800 : 400;
        CategoryCooldown = TimeSpan.FromMinutes(expedition ? 30 : 10);
        AnswerTime = TimeSpan.FromMinutes(5);
        PhotoTime = TimeSpan.FromMinutes(expedition ? 20 : 10);
        RelocationTime = TimeSpan.FromMinutes(expedition ? 45 : 15);
        CurseTimePercent = expedition ? 100 : 33;
        NightBreakEnabled = expedition;
        ApplyExpertMode(ExpertMode);
    }
}
