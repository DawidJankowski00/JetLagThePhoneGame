using System.Text.Json.Serialization;
using TransitGames.Core.Games;
using TransitGames.Games.Tag.Cards;
using TransitGames.Games.Tag.Coins;
using TransitGames.Games.Tag.Destinations;
using TransitGames.Games.Tag.PowerUps;
using TransitGames.Games.Tag.Timing;

namespace TransitGames.Games.Tag;

/// <summary>Ready-made sets of times and prices; every value can still be changed afterwards.</summary>
public enum TagPreset
{
    /// <summary>One city, one afternoon.</summary>
    City,

    /// <summary>Several days between cities, with a break every night.</summary>
    Expedition,
}

/// <summary>
/// Rules of a game of Tag. Fixed when the host creates the game; everything decided later (players, their order,
/// destinations, start point) travels in sync messages. A new instance has the values of <see cref="TagPreset.City"/>.
/// </summary>
public sealed class TagSettings : GameSettings
{
    /// <summary>1 = teams and targets (no version stored), 2 = pings and turn bonus, 3 = these rules; see Legacy.</summary>
    public const int CurrentRulesVersion = 3;

    private NightBreak? _clock;

    public TagSettings() => ApplyPreset(TagPreset.City);

    public int RulesVersion { get; set; } = CurrentRulesVersion;

    /// <summary>A game played under older rules, migrated for the history: read-only, only its stored result is shown.</summary>
    public bool IsLegacy { get; set; }

    public TagPreset Preset { get; set; }

    /// <summary>Time from the start to the end of the game, nights included.</summary>
    public TimeSpan GameDuration { get; set; }

    /// <summary>At the start of every turn the chasers wait this long.</summary>
    public TimeSpan HeadStart { get; set; }

    /// <summary>After a veto the runner may only walk, and draws no card, for this long.</summary>
    public TimeSpan VetoDuration { get; set; }

    /// <summary>How long <see cref="PowerUpKind.Stealth"/> and <see cref="PowerUpKind.FreezeChasers"/> work.</summary>
    public TimeSpan PowerUpDuration { get; set; }

    /// <summary>Coins every player has at the start; nobody gets more without drawing cards.</summary>
    public int StartingCoins { get; set; }

    /// <summary>Coins per minute of a ride.</summary>
    public Dictionary<TransportMode, int> FaresPerMinute { get; set; } = new(FareCalculator.DefaultRates);

    public Dictionary<PowerUpKind, int> PowerUpPrices { get; set; } = [];

    /// <summary>Rewards of the deck are written for <see cref="TagPreset.Expedition"/>; shorter games pay a share of them.</summary>
    public int RewardPercent { get; set; }

    public bool NightBreakEnabled { get; set; }

    /// <summary>Local time the night break starts (hours of the day).</summary>
    public TimeSpan NightBreakStart { get; set; } = TimeSpan.FromHours(20);

    public TimeSpan NightBreakEnd { get; set; } = TimeSpan.FromHours(6);

    /// <summary>Time zone of the night break: the host's, so that all devices agree.</summary>
    public string TimeZoneId { get; set; } = TimeZoneInfo.Local.Id;

    public DestinationMode DestinationMode { get; set; } = DestinationMode.SelfPick;

    /// <summary>Drawn destinations: minimum distance from the start.</summary>
    public double DestinationMinDistanceMeters { get; set; }

    /// <summary>Drawn destinations: maximum distance from the start (0 = no limit).</summary>
    public double DestinationMaxDistanceMeters { get; set; }

    /// <summary>Drawn destinations: minimum distance between two of them.</summary>
    public double DestinationMinSpacingMeters { get; set; }

    /// <summary>The runner has reached their destination within this distance (then confirms it).</summary>
    public double DestinationRadiusMeters { get; set; }

    /// <summary>Custom deck (JSON, same format as the built-in <c>Cards/cards.json</c>); null = built-in.</summary>
    public string? CardsJson { get; set; }

    [JsonIgnore]
    public DestinationRules DestinationRules =>
        new(DestinationMinDistanceMeters, DestinationMaxDistanceMeters, DestinationMinSpacingMeters);

    /// <summary>Counts playing time (skips the nights). Do not change the settings after the first use.</summary>
    [JsonIgnore]
    public NightBreak Clock => _clock ??= new NightBreak(NightBreakEnabled, NightBreakStart, NightBreakEnd, FindTimeZone(TimeZoneId));

    public CardDeck LoadCards() => CardsJson is null ? CardDeck.BuiltIn : CardDeck.Parse(CardsJson);

    public int PriceOf(PowerUpKind kind) => PowerUpPrices.TryGetValue(kind, out var price) ? price : ExpeditionPrices[kind];

    /// <summary>Coins for one card (or one counted item of it), rounded to 5 and never rounded down to nothing.</summary>
    public int RewardOf(CardDefinition card) =>
        card.Reward == 0 || RewardPercent == 100
            ? card.Reward
            : Math.Max(1, card.Reward * RewardPercent < 500
                ? (int)Math.Round(card.Reward * RewardPercent / 100.0, MidpointRounding.AwayFromZero)
                : 5 * (int)Math.Round(card.Reward * RewardPercent / 500.0, MidpointRounding.AwayFromZero));

    /// <summary>Sets every time, price and distance of the preset; fares, destination mode and deck stay.</summary>
    public void ApplyPreset(TagPreset preset)
    {
        Preset = preset;
        var expedition = preset == TagPreset.Expedition;
        GameDuration = TimeSpan.FromHours(expedition ? 72 : 3);
        HeadStart = TimeSpan.FromMinutes(expedition ? 45 : 15);
        VetoDuration = TimeSpan.FromMinutes(expedition ? 30 : 10);
        PowerUpDuration = TimeSpan.FromMinutes(expedition ? 10 : 5);
        StartingCoins = expedition ? 2000 : 150;
        RewardPercent = expedition ? 100 : 20;
        PowerUpPrices = ExpeditionPrices.ToDictionary(p => p.Key, p => expedition ? p.Value : p.Value / 5);
        NightBreakEnabled = expedition;
        DestinationMinDistanceMeters = expedition ? 50_000 : 2000;
        DestinationMaxDistanceMeters = expedition ? 0 : 10_000;
        DestinationMinSpacingMeters = expedition ? 50_000 : 1000;
        DestinationRadiusMeters = expedition ? 250 : 100;
    }

    private static readonly IReadOnlyDictionary<PowerUpKind, int> ExpeditionPrices = new Dictionary<PowerUpKind, int>
    {
        [PowerUpKind.DoubleCard] = 250,
        [PowerUpKind.LocateChasers] = 1000,
        [PowerUpKind.Stealth] = 1500,
        [PowerUpKind.FreezeChasers] = 2000,
    };

    private static TimeZoneInfo FindTimeZone(string id) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.Local;
}
