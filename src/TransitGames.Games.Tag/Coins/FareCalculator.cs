using TransitGames.Games.Tag.Cards;

namespace TransitGames.Games.Tag.Coins;

/// <summary>Means of transport the runner pays for. Walking and running are free and are not rides.</summary>
public enum TransportMode
{
    Bus,
    Tram,
    Metro,
    Train,
    HighSpeedTrain,
    Ferry,
    Plane,

    /// <summary>A bike or a scooter.</summary>
    Bike,
}

/// <summary>Why a ride cannot start.</summary>
public enum RideDenial
{
    None,

    /// <summary>After a veto the runner may only walk.</summary>
    Veto,

    /// <summary>A drawn disruption must be taken or vetoed first.</summary>
    UndecidedCurse,

    /// <summary>A disruption forbids this means of transport.</summary>
    TransportBanned,

    /// <summary>The ride would arrive after the night break has started.</summary>
    NightBreak,
    NotEnoughCoins,
}

/// <param name="Minutes">Timetable length of the ride.</param>
/// <param name="Fare">The whole fare, paid when the ride starts.</param>
public sealed record FareQuote(TransportMode Mode, int Minutes, int Fare, RideDenial Denial)
{
    public bool IsAllowed => Denial == RideDenial.None;
}

/// <summary>
/// Fares: a rate per minute of the timetable, paid up front. Delays cost nothing extra and getting off early gives
/// nothing back. The runner's device computes the fare once and sends it.
/// </summary>
public static class FareCalculator
{
    /// <summary>Longest ride that can be typed in (guards against typing errors).</summary>
    public const int MaxMinutes = 24 * 60;

    /// <summary>Absorbs floating-point noise before rounding up (2.0000000001 coins is 2, not 3).</summary>
    private const double Epsilon = 1e-9;

    public static IReadOnlyDictionary<TransportMode, int> DefaultRates { get; } = new Dictionary<TransportMode, int>
    {
        [TransportMode.Bus] = 5,
        [TransportMode.Tram] = 5,
        [TransportMode.Metro] = 5,
        [TransportMode.Train] = 10,
        [TransportMode.HighSpeedTrain] = 25,
        [TransportMode.Ferry] = 10,
        [TransportMode.Plane] = 100,
        [TransportMode.Bike] = 1,
    };

    public static int Rate(TagSettings settings, TransportMode mode) =>
        settings.FaresPerMinute.TryGetValue(mode, out var rate) ? rate : DefaultRates[mode];

    /// <summary>Whether active restrictions allow <paramref name="mode"/>.</summary>
    public static bool IsAllowed(TransportMode mode, IEnumerable<CardRestriction> restrictions) =>
        restrictions.All(r => r.Kind switch
        {
            RestrictionKind.BanTransport => !r.Modes.Contains(mode),
            RestrictionKind.OnlyTransport => r.Modes.Contains(mode),
            _ => true,
        });

    /// <summary>Product of the factors of all active restrictions of <paramref name="kind"/> (1 without any).</summary>
    public static double Multiplier(IEnumerable<CardRestriction> restrictions, RestrictionKind kind = RestrictionKind.FareMultiplier) =>
        restrictions.Where(r => r.Kind == kind).Aggregate(1.0, (product, r) => product * r.Factor);

    public static int Fare(TagSettings settings, TransportMode mode, int minutes, IEnumerable<CardRestriction> restrictions) =>
        (int)Math.Ceiling(Rate(settings, mode) * Math.Max(1, minutes) * Multiplier(restrictions) - Epsilon);
}
