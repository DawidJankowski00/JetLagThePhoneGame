using System.Text.Json.Serialization;
using TransitGames.Core.Games;
using TransitGames.Core.Timing;
using TransitGames.Games.RegionClaim.Challenges;
using TransitGames.Geo.Regions;

namespace TransitGames.Games.RegionClaim;

public enum RegionClaimPreset
{
    /// <summary>Districts of a city, one afternoon.</summary>
    City,

    /// <summary>Counties, voivodeships or countries, several days with a break every night.</summary>
    Expedition,
}

/// <summary>Rules of a game, its regions and the challenge sealed in each. Fixed when the host creates the game.</summary>
public sealed class RegionClaimSettings : GameSettings
{
    private NightBreak? _clock;
    private RegionSet? _map;
    private Dictionary<string, RegionChallenge>? _cards;
    private Dictionary<string, RegionAssignment>? _byRegion;

    public RegionClaimSettings() => ApplyPreset(RegionClaimPreset.City);

    public RegionClaimPreset Preset { get; set; }

    /// <summary>Time from the start to the end of the game, nights included; null = by the number of regions.</summary>
    public TimeSpan? GameDuration { get; set; }

    /// <summary>
    /// The game is even when the free regions run out after some two thirds of it: with less time claiming and moving on
    /// always wins, with more sealing everything does (tools/RegionClaimSim).
    /// </summary>
    [JsonIgnore]
    public TimeSpan EffectiveDuration => GameDuration ?? (Preset == RegionClaimPreset.Expedition
        ? TimeSpan.FromDays(Math.Clamp((int)Math.Ceiling(Regions.Count / 9.0), 2, 7))
        : TimeSpan.FromHours(Math.Clamp((int)Math.Round(Regions.Count * 0.4), 3, 10)));

    /// <summary>A free region is claimed after this time in it (zero: at once).</summary>
    public TimeSpan ClaimDelay { get; set; }

    /// <summary>Share of the time limits written on the cards.</summary>
    public int TimeLimitPercent { get; set; }

    /// <summary>Money of a team for shortcuts: taxis and scooters in a city, express trains and flights on an expedition.</summary>
    public int Budget { get; set; }

    public string Currency { get; set; } = "zł";

    public bool NightBreakEnabled { get; set; }

    public TimeSpan NightBreakStart { get; set; } = new(17, 30, 0);

    public TimeSpan NightBreakEnd { get; set; } = new(7, 30, 0);

    /// <summary>Time zone of the night break: the host's, so that all devices agree.</summary>
    public string TimeZoneId { get; set; } = TimeZoneInfo.Local.Id;

    public List<Region> Regions { get; set; } = [];

    public List<RegionAssignment> Challenges { get; set; } = [];

    /// <summary>Custom deck (JSON like the built-in <c>region-challenges.json</c>); null = built-in.</summary>
    public string? CardsJson { get; set; }

    /// <summary>Counts playing time (skips the nights). Do not change the settings after the first use.</summary>
    [JsonIgnore]
    public NightBreak Clock => _clock ??= new NightBreak(NightBreakEnabled, NightBreakStart, NightBreakEnd, NightBreak.FindTimeZone(TimeZoneId));

    /// <summary>The regions with their geometry. Do not change them after the first use.</summary>
    [JsonIgnore]
    public RegionSet Map => _map ??= new RegionSet(Regions);

    public IReadOnlyList<RegionChallenge> LoadCards() => CardsJson is null ? RegionDeck.BuiltIn : RegionDeck.Parse(CardsJson);

    public RegionAssignment AssignmentOf(string regionId) => (_byRegion ??= Challenges.ToDictionary(c => c.RegionId))[regionId];

    public RegionChallenge CardOf(string regionId) => (_cards ??= LoadCards().ToDictionary(c => c.Id))[AssignmentOf(regionId).CardId];

    public TimeSpan? TimeLimitOf(RegionChallenge card) => card.TimeLimitMinutes is { } minutes
        ? TimeSpan.FromMinutes(card.ExactTime ? minutes : Math.Max(5, Math.Round(minutes * TimeLimitPercent / 100.0)))
        : null;

    public void ApplyPreset(RegionClaimPreset preset)
    {
        Preset = preset;
        var expedition = preset == RegionClaimPreset.Expedition;
        GameDuration = null;
        ClaimDelay = TimeSpan.FromMinutes(expedition ? 0 : 5);
        TimeLimitPercent = expedition ? 100 : 50;
        Budget = expedition ? 400 : 60;
        NightBreakEnabled = expedition;
    }
}
