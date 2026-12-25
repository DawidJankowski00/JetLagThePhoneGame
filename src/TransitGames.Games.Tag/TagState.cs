using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Games.Tag.Cards;
using TransitGames.Games.Tag.Coins;
using TransitGames.Games.Tag.PowerUps;

namespace TransitGames.Games.Tag;

public enum TagPhase
{
    /// <summary>Before the host starts the game: players join and pick destinations.</summary>
    Setup,

    /// <summary>Start of a turn: the runner gets away, the chasers wait.</summary>
    HeadStart,
    Chase,

    /// <summary>The nightly pause: nobody moves, pays, draws or catches, and no positions are sent.</summary>
    NightBreak,

    /// <summary>The time limit passed; waiting for the runner's position to settle the game.</summary>
    TimeUp,
    GameOver,
}

public enum TurnEndReason
{
    Caught,
    ReachedDestination,
    TimeUp,
}

public enum GameEndReason
{
    /// <summary>The runner reached their destination and wins.</summary>
    ReachedDestination,

    /// <summary>The time limit passed: the destination nearest to the runner wins.</summary>
    TimeUp,
}

/// <summary>Where the runner's position at the end of the game comes from.</summary>
public enum EndPointSource
{
    /// <summary>The runner's GPS at the end.</summary>
    Gps,

    /// <summary>The last position the chasers received (the runner's phone did not answer).</summary>
    LastKnown,

    /// <summary>Marked on the map by the host.</summary>
    Manual,
}

public enum CoinTransactionKind
{
    Start,
    Ride,
    PowerUp,
    Challenge,
    Curse,
    HostAdjustment,
}

public enum DrawnCardStatus
{
    /// <summary>In the runner's hand: a challenge to do, or a disruption to take or veto.</summary>
    Active,

    /// <summary>The challenge was done, or the disruption taken; the coins are paid and the card is out of the game.</summary>
    Completed,

    /// <summary>Refused or failed: a time penalty; the card goes back to the deck.</summary>
    Vetoed,

    /// <summary>The turn ended before it was decided; the card goes back to the deck.</summary>
    Void,
}

public sealed record TagDestination(GeoPoint Location, string Name);

public sealed class TagPlayer
{
    /// <summary>The player's device id in the online game.</summary>
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;
    public TagDestination? Destination { get; set; }
}

public sealed class TagTurn
{
    public int Index { get; set; }
    public Guid RunnerId { get; set; }
    public DateTimeOffset StartedAt { get; set; }

    /// <summary>The game's start point, then the place of each catch.</summary>
    public GeoPoint StartPoint { get; set; }

    public DateTimeOffset? EndedAt { get; set; }
    public TurnEndReason? EndReason { get; set; }
    public Guid? CatcherId { get; set; }

    /// <summary>The host confirmed the catch because the runner's phone did not.</summary>
    public bool Forced { get; set; }
}

/// <summary>One change of a player's coins; the balance is the sum of them.</summary>
public sealed class CoinTransaction
{
    public Guid Id { get; set; }
    public Guid PlayerId { get; set; }
    public DateTimeOffset At { get; set; }
    public int Amount { get; set; }
    public CoinTransactionKind Kind { get; set; }
    public int Turn { get; set; }
    public string? Note { get; set; }

    /// <summary>The ride or drawn card the transaction belongs to.</summary>
    public Guid? RefId { get; set; }
}

public sealed class TagRide
{
    public Guid Id { get; set; }
    public Guid PlayerId { get; set; }
    public int Turn { get; set; }
    public TransportMode Mode { get; set; }
    public DateTimeOffset StartedAt { get; set; }

    /// <summary>Length by the timetable, typed by the runner; the fare is paid for it whatever happens on the way.</summary>
    public int Minutes { get; set; }

    public int Fare { get; set; }
    public DateTimeOffset? EndedAt { get; set; }

    public bool IsOpen => EndedAt is null;
}

public sealed class DrawnCard
{
    public Guid Id { get; set; }
    public string CardId { get; set; } = string.Empty;
    public CardType Type { get; set; }
    public Guid PlayerId { get; set; }
    public int Turn { get; set; }
    public DateTimeOffset DrawnAt { get; set; }
    public DrawnCardStatus Status { get; set; }

    /// <summary>When it was done, taken, vetoed or voided. A disruption works from this moment.</summary>
    public DateTimeOffset? ResolvedAt { get; set; }

    /// <summary>Drawn with <see cref="PowerUpKind.DoubleCard"/>: twice the coins, twice the veto.</summary>
    public bool Doubled { get; set; }
}

public sealed class BoughtPowerUp
{
    public Guid Id { get; set; }
    public PowerUpKind Kind { get; set; }
    public Guid PlayerId { get; set; }
    public int Turn { get; set; }
    public DateTimeOffset At { get; set; }
    public int Price { get; set; }
}

/// <summary>A chaser's answer to <see cref="PowerUpKind.LocateChasers"/>: where they were at one moment.</summary>
public sealed class ChaserSighting
{
    public Guid PowerUpId { get; set; }
    public Guid PlayerId { get; set; }
    public GeoPoint Point { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>The coins the local player is saving for, e.g. a ride. Only on this device, never sent.</summary>
public sealed record CoinGoal(int Amount, string Label);

public sealed class CatchRequest
{
    public Guid Id { get; set; }
    public Guid ChaserId { get; set; }
    public int Turn { get; set; }
    public DateTimeOffset At { get; set; }
}

public sealed class TagGameEnd
{
    public DateTimeOffset At { get; set; }
    public GameEndReason Reason { get; set; }
    public Guid RunnerId { get; set; }
    public GeoPoint? RunnerPoint { get; set; }
    public EndPointSource Source { get; set; }
}

/// <summary>State of a game of Tag, the same on every device (built from the same messages) except <see cref="Goal"/>.</summary>
public sealed class TagState
{
    /// <summary>Destinations picked before the start (by the players themselves or the host), by player id.</summary>
    public Dictionary<Guid, TagDestination> PendingDestinations { get; set; } = [];

    /// <summary>In running order: after a catch the next one runs.</summary>
    public List<TagPlayer> Players { get; set; } = [];
    public DateTimeOffset? StartedAt { get; set; }
    public GeoPoint? StartPoint { get; set; }
    public List<TagTurn> Turns { get; set; } = [];
    public List<CoinTransaction> Transactions { get; set; } = [];
    public List<TagRide> Rides { get; set; } = [];
    public List<DrawnCard> Cards { get; set; } = [];
    public List<BoughtPowerUp> PowerUps { get; set; } = [];
    public List<ChaserSighting> ChaserSightings { get; set; } = [];
    public List<CatchRequest> CatchRequests { get; set; } = [];
    public TagGameEnd? End { get; set; }

    public CoinGoal? Goal { get; set; }

    /// <summary>Result of a game played under older rules (see <see cref="TagSettings.IsLegacy"/>).</summary>
    public GameResult? LegacyResult { get; set; }
}
