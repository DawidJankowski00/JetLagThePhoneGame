using TransitGames.Core.Sync;

namespace TransitGames.Games.RegionRally;

public enum MoveProblem
{
    None,
    NotStarted,
    Night,
    GameOver,
    UnknownRegion,
    AlreadyHere,

    /// <summary>The team left a region before opening it, or while a companion holds it there. It has to go back.</summary>
    Locked,

    /// <summary>The team is outside the region it has to open.</summary>
    Outside,

    /// <summary>The move names another region than the one the team is in.</summary>
    WrongRegion,
    AlreadyOpen,

    /// <summary>The challenge is not on the board and left it long ago.</summary>
    NotOnBoard,

    /// <summary>The time after a failure is not over, or there is only one try.</summary>
    MustWait,

    /// <summary>The rival closed this challenge for the team.</summary>
    ClosedByRival,

    /// <summary>Another phone of the team did it first.</summary>
    TeammateWasFirst,
    HandFull,
    NoSuchCard,

    /// <summary>The region does not meet the condition of the card.</summary>
    Condition,

    /// <summary>A card of the same kind is still working.</summary>
    AlreadyActive,

    /// <summary>No fast trains here because of a card of the rival.</summary>
    ExpressDelayed,
    RivalHasNoCards,
    RivalIsThere,

    /// <summary>There is no disruption that can still be sent back.</summary>
    NothingToReturn,
    VoteClosed,
    NotAtFinish,
}

/// <summary>What became of a move.</summary>
public sealed record MoveOutcome(Move Move, MoveProblem Problem)
{
    public bool IsApplied => Problem == MoveProblem.None;
}

public enum FactKind
{
    Entered,

    /// <summary>Left a region that was not open.</summary>
    Escaped,
    CameBack,
    Done,

    /// <summary>The rival was faster; the region opens all the same, without a reward.</summary>
    DoneSecond,
    Failed,
    Opened,
    NewChallenge,
    Picked,
    PickedNone,
    Discarded,
    Played,
    SentBack,
    CardsTaken,
    CardLost,

    /// <summary>The coin under the leaky roof fell well.</summary>
    CardKept,
    NewTimetable,
    ChallengeKept,
    Voted,
    Exchanged,
    Alighted,
    ArrivedLate,
    Finished,
    Corrected,
}

/// <summary>Something that happened in the game, for the log, the notifications and the animations.</summary>
/// <param name="Id">The same whenever the game is computed again.</param>
/// <param name="Count">Cards, challenges or minutes, depending on the kind.</param>
public sealed record Fact(string Id, DateTimeOffset At, string Team, FactKind Kind, string? RegionId = null, string? ChallengeId = null, string? CardId = null, int Count = 0, bool IsManual = false);

/// <summary>Cards on the conveyor, waiting to be taken: from every round one.</summary>
/// <param name="Taken">Rounds already decided.</param>
public sealed record RewardDraw(string Id, string Team, string ChallengeId, int Count, int Rounds, int Taken, DateTimeOffset At);

/// <summary>A disruption with what it still does.</summary>
public sealed class Effect
{
    public required Guid PlayId { get; init; }

    public required RallyCard Card { get; init; }

    public required string From { get; set; }

    public required DateTimeOffset At { get; init; }

    public string Against => Core.Games.Teams.Rival(From);

    public string? RegionId { get; init; }

    public string? ChallengeId { get; init; }

    public string? Note { get; init; }

    public DateTimeOffset? Until { get; init; }

    public MediaRef? Photo { get; init; }

    /// <summary>It has done what it could.</summary>
    public bool IsOver { get; set; }

    public bool WasReturned { get; set; }

    /// <summary>Waiting for the player to choose from these: challenges or card keys.</summary>
    public IReadOnlyList<string>? Choice { get; set; }

    /// <summary>Who chooses.</summary>
    public string? ChoiceOf { get; set; }

    /// <summary>Cards that changed hands or were lost, in case it is sent back.</summary>
    public List<string> Cards { get; } = [];

    internal DateTimeOffset? NextCoin { get; set; }

    internal int Coins { get; set; }
}

public sealed record Visit(string RegionId, DateTimeOffset At, Core.Geography.GeoPoint? Point);

/// <summary>Everything about one team. The hand holds keys: what they are may be a secret.</summary>
public sealed class TeamStatus
{
    /// <summary>The region the team is in, or has to go back to.</summary>
    public string RegionId { get; internal set; } = string.Empty;

    public DateTimeOffset EnteredAt { get; internal set; }

    /// <summary>It crossed the border too early and nothing counts until it is back.</summary>
    public bool IsOutside { get; internal set; }

    public int Escapes { get; internal set; }

    public List<Visit> Path { get; } = [];

    /// <summary>Regions open for the team.</summary>
    public Dictionary<string, DateTimeOffset> Opened { get; } = new(StringComparer.Ordinal);

    public List<string> Hand { get; } = [];

    /// <summary>Challenge → when it may be tried again.</summary>
    public Dictionary<string, DateTimeOffset> Waits { get; } = new(StringComparer.Ordinal);

    public DateTimeOffset? ExpressUntil { get; internal set; }

    /// <summary>On an express without a time limit.</summary>
    public bool ExpressOpen { get; internal set; }

    public (string RegionId, int Times)? Multiplier { get; internal set; }

    /// <summary>Challenges of the rival the team may repeat anywhere, once.</summary>
    public List<string> Repeats { get; } = [];

    /// <summary>Morning start after a late arrival.</summary>
    public DateTimeOffset? RestsUntil { get; internal set; }

    public int Challenges { get; internal set; }

    public int Passes { get; internal set; }

    public bool IsHereOpen => Opened.ContainsKey(RegionId);

    public bool IsOnExpress(DateTimeOffset now) => ExpressOpen || ExpressUntil > now;
}

/// <summary>A time in which both teams name challenges they want gone.</summary>
public sealed record ExchangeRound(int Number, DateTimeOffset Opens, DateTimeOffset Closes);
