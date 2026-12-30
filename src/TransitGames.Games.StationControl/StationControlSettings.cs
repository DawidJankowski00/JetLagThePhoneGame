using System.Text.Json.Serialization;
using TransitGames.Core.Games;
using TransitGames.Core.Timing;
using TransitGames.Games.StationControl.Challenges;
using TransitGames.Geo.Network;

namespace TransitGames.Games.StationControl;

/// <summary>Ready-made sets of values; every one can still be changed afterwards.</summary>
public enum StationControlPreset
{
    /// <summary>One city, one afternoon.</summary>
    City,

    /// <summary>Several days on the railway of a voivodeship, with a break every night.</summary>
    Expedition,
}

/// <summary>Rules of a game, its network and its challenges. Fixed when the host creates the game.</summary>
public sealed class StationControlSettings : GameSettings
{
    /// <summary>Challenges on the map at the start.</summary>
    public const int FirstChallenges = 3;

    /// <summary>
    /// A game in a city pays the full rewards of the deck with this many stations. Fewer chips leave the teams stuck for a
    /// quarter of the game (tools/StationControlSim).
    /// </summary>
    private const int FullRewardStations = 150;

    private NightBreak? _clock;
    private NetworkGraph? _network;
    private Dictionary<string, ChallengeCard>? _cards;

    public StationControlSettings() => ApplyPreset(StationControlPreset.City);

    public StationControlPreset Preset { get; set; }

    /// <summary>Time from the start to the end of the game, nights included.</summary>
    public TimeSpan GameDuration { get; set; }

    /// <summary>Chips of a team at the start; null = by the number of stations.</summary>
    public int? StartingChips { get; set; }

    /// <summary>The biggest lead a team can hold a station with.</summary>
    public int MaxLead { get; set; }

    /// <summary>Share of the deck's rewards; null = by the number of stations.</summary>
    public int? RewardPercent { get; set; }

    /// <summary>No new challenges appear above this number (0 = no limit).</summary>
    public int MaxOpenChallenges { get; set; }

    /// <summary>Share of the time limits written on the cards.</summary>
    public int TimeLimitPercent { get; set; }

    /// <summary>A phone this close to a station is at it.</summary>
    public int StationRadiusMeters { get; set; }

    public bool NightBreakEnabled { get; set; }

    public TimeSpan NightBreakStart { get; set; } = new(17, 30, 0);

    public TimeSpan NightBreakEnd { get; set; } = new(7, 30, 0);

    /// <summary>Time zone of the night break: the host's, so that all devices agree.</summary>
    public string TimeZoneId { get; set; } = TimeZoneInfo.Local.Id;

    /// <summary>Which stations follow each other; empty = the game works on bare stations.</summary>
    public List<StationLink> Links { get; set; } = [];

    /// <summary>The challenges in the order in which they appear.</summary>
    public List<ChallengeSite> Challenges { get; set; } = [];

    /// <summary>Custom deck (JSON like the built-in <c>challenges.json</c>); null = built-in.</summary>
    public string? CardsJson { get; set; }

    [JsonIgnore]
    public int EffectiveStartingChips => StartingChips
        ?? (Preset == StationControlPreset.Expedition ? 50 : Math.Max(10, (int)Math.Round(Stations.Count / 3.0)));

    [JsonIgnore]
    public int EffectiveRewardPercent => RewardPercent
        ?? (Preset == StationControlPreset.Expedition ? 100 : Math.Clamp((int)Math.Round(100.0 * Stations.Count / FullRewardStations), 10, 100));

    /// <summary>Counts playing time (skips the nights). Do not change the settings after the first use.</summary>
    [JsonIgnore]
    public NightBreak Clock => _clock ??= new NightBreak(NightBreakEnabled, NightBreakStart, NightBreakEnd, NightBreak.FindTimeZone(TimeZoneId));

    /// <summary>The network as downloaded, before corrections made during the game.</summary>
    [JsonIgnore]
    public NetworkGraph Network => _network ??= new NetworkGraph(Stations, Links);

    public IReadOnlyList<ChallengeCard> LoadCards() => CardsJson is null ? ChallengeDeck.BuiltIn : ChallengeDeck.Parse(CardsJson);

    public ChallengeCard CardOf(ChallengeSite site) => (_cards ??= LoadCards().ToDictionary(c => c.Id))[site.CardId];

    /// <summary>
    /// What a card pays before anybody failed at it: chips (at least 4), chips per level (at least 1) or an unchanged
    /// percentage.
    /// </summary>
    public int BaseReward(ChallengeCard card) => card.Kind switch
    {
        ChallengeKind.Fixed => Math.Max(4, Scale(card.Reward)),
        ChallengeKind.CallYourShot => Math.Max(1, Scale(card.Reward)),
        _ => card.Reward,
    };

    public TimeSpan? TimeLimitOf(ChallengeCard card) => card.TimeLimitMinutes is { } minutes
        ? TimeSpan.FromMinutes(card.ExactTime ? minutes : Math.Max(3, Math.Round(minutes * TimeLimitPercent / 100.0)))
        : null;

    /// <summary>Sets every value of the preset; the network, the challenges and the deck stay.</summary>
    public void ApplyPreset(StationControlPreset preset)
    {
        Preset = preset;
        var expedition = preset == StationControlPreset.Expedition;
        GameDuration = TimeSpan.FromHours(expedition ? 5 * 24 : 5);
        StartingChips = null;
        RewardPercent = null;
        MaxLead = expedition ? 5 : 3;
        MaxOpenChallenges = expedition ? 0 : 8;
        TimeLimitPercent = expedition ? 100 : 50;
        StationRadiusMeters = expedition ? 400 : 150;
        NightBreakEnabled = expedition;
    }

    /// <summary>The network has been replaced by a new download.</summary>
    public void SetNetwork(IEnumerable<StationLink> links)
    {
        Links = [.. links];
        _network = null;
    }

    private int Scale(int reward) => (int)Math.Round(reward * EffectiveRewardPercent / 100.0, MidpointRounding.AwayFromZero);
}
