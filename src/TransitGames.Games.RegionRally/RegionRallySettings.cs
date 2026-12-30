using System.Text.Json.Serialization;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Core.Timing;
using TransitGames.Games.RegionRally.Challenges;
using TransitGames.Geo.Regions;

namespace TransitGames.Games.RegionRally;

public enum RallyPreset
{
    /// <summary>Districts of a city, one afternoon.</summary>
    City,

    /// <summary>Counties, several days with a break every night.</summary>
    Expedition,
}

/// <summary>What cards ask of a region, computed once by the host.</summary>
public sealed record RegionTraits(string RegionId, bool IsInland, bool HasFastRail, bool IsNorth);

/// <summary>Where the race ends: a station, or the middle of the region when it has none.</summary>
public sealed record RallyPoint(string RegionId, string Name, GeoPoint Location);

/// <summary>Rules of a game, its regions and the order of the challenges. Fixed when the host creates the game.</summary>
public sealed class RegionRallySettings : GameSettings
{
    public const int BoardSize = 5;

    private NightBreak? _clock;
    private RegionSet? _map;
    private Dictionary<string, RallyChallenge>? _challenges;
    private Dictionary<string, RegionTraits>? _traits;

    public RegionRallySettings() => ApplyPreset(RallyPreset.City);

    public RallyPreset Preset { get; set; }

    /// <summary>From the start until the game ends without a winner at the finish, nights included.</summary>
    public TimeSpan GameDuration { get; set; }

    /// <summary>Minutes of the short, medium and long express card.</summary>
    public List<int> ExpressMinutes { get; set; } = [];

    /// <summary>Share of the waiting times written on the challenges.</summary>
    public int RetryPercent { get; set; }

    /// <summary>City: how often both teams may exchange challenges. On an expedition they do it every morning.</summary>
    public TimeSpan ExchangeInterval { get; set; }

    public bool NightBreakEnabled { get; set; }

    public TimeSpan NightBreakStart { get; set; } = new(19, 0, 0);

    public TimeSpan NightBreakEnd { get; set; } = new(7, 0, 0);

    /// <summary>Time zone of the night break: the host's, so that all devices agree.</summary>
    public string TimeZoneId { get; set; } = TimeZoneInfo.Local.Id;

    public List<Region> Regions { get; set; } = [];

    public List<RegionTraits> Traits { get; set; } = [];

    /// <summary>For <see cref="RegionCondition.NameLetter"/>.</summary>
    public string NameLetter { get; set; } = "a";

    public RallyPoint? Start { get; set; }

    public RallyPoint? Finish { get; set; }

    /// <summary>Ids of all challenges in the order they come to the board.</summary>
    public List<string> ChallengeOrder { get; set; } = [];

    /// <summary>Custom challenges (JSON like the built-in <c>rally-challenges.json</c>); null = built-in.</summary>
    public string? CardsJson { get; set; }

    /// <summary>Counts playing time (skips the nights). Do not change the settings after the first use.</summary>
    [JsonIgnore]
    public NightBreak Clock => _clock ??= new NightBreak(NightBreakEnabled, NightBreakStart, NightBreakEnd, NightBreak.FindTimeZone(TimeZoneId));

    /// <summary>The regions with their geometry. Do not change them after the first use.</summary>
    [JsonIgnore]
    public RegionSet Map
    {
        get => _map ??= new RegionSet(Regions);
        init => _map = value;
    }

    /// <summary>In a city the metro and trains, on an expedition express trains; other transport is always free.</summary>
    [JsonIgnore]
    public TransitModes FastRail => Preset == RallyPreset.City ? TransitModes.Subway | TransitModes.Rail : TransitModes.Rail;

    /// <summary>How long a disruption can still be sent back, and a challenge taken by the rival still opens a region.</summary>
    [JsonIgnore]
    public TimeSpan Grace => TimeSpan.FromMinutes(Preset == RallyPreset.City ? 15 : 30);

    public IReadOnlyList<RallyChallenge> LoadChallenges() => CardsJson is null ? RallyChallenges.BuiltIn : RallyChallenges.Parse(CardsJson);

    public RallyChallenge? ChallengeOf(string id) => (_challenges ??= LoadChallenges().ToDictionary(c => c.Id)).GetValueOrDefault(id);

    public RegionTraits TraitsOf(string regionId) => (_traits ??= Traits.ToDictionary(t => t.RegionId)).GetValueOrDefault(regionId) ?? new(regionId, true, true, true);

    /// <summary>A condition no region of this game meets would make a dead card: it asks for the rival's regions instead.</summary>
    public RegionCondition Effective(RegionCondition condition) => condition switch
    {
        RegionCondition.Inland when !Traits.Any(t => t.IsInland) => RegionCondition.RivalOpened,
        RegionCondition.NoFastRail when Traits.All(t => t.HasFastRail) => RegionCondition.RivalOpened,
        _ => condition,
    };

    /// <summary>Waiting time after a failure; null when there is none or it is not counted in minutes.</summary>
    public TimeSpan? RetryAfter(RallyChallenge challenge) => challenge.RetryMinutes is { } minutes
        ? TimeSpan.FromMinutes(Math.Max(3, Math.Round(minutes * RetryPercent / 100.0)))
        : null;

    public void ApplyPreset(RallyPreset preset)
    {
        Preset = preset;
        var expedition = preset == RallyPreset.Expedition;
        GameDuration = expedition ? TimeSpan.FromDays(7) : TimeSpan.FromHours(6);
        ExpressMinutes = expedition ? [30, 45, 60] : [10, 15, 20];
        RetryPercent = expedition ? 100 : 33;
        ExchangeInterval = TimeSpan.FromMinutes(90);
        NightBreakEnabled = expedition;
    }
}
