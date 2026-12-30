using TransitGames.Core.Events;
using TransitGames.Core.Games;
using TransitGames.Core.Sessions;
using TransitGames.Core.Sync;
using TransitGames.Games.RegionClaim.Challenges;
using TransitGames.Games.RegionClaim.Resources;
using TransitGames.Geo.Regions;

namespace TransitGames.Games.RegionClaim;

public static class RegionClaimEventTypes
{
    public const string GameStarted = "rc.started";
    public const string Claimed = "rc.claimed";
    public const string Opened = "rc.opened";
    public const string ClockStarted = "rc.clock";
    public const string SealedRegion = "rc.sealed";
    public const string Stolen = "rc.stolen";
    public const string Failed = "rc.failed";
    public const string Spent = "rc.spent";
    public const string Corrected = "rc.corrected";

    /// <summary>A move of the own team turned out to be impossible when an earlier one arrived.</summary>
    public const string Undone = "rc.undone";
}

public enum RegionClaimPhase
{
    Setup,
    Playing,
    Night,
    Over,
}

public sealed class RegionClaimState
{
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>Where everybody set off; not to be claimed at first.</summary>
    public string? StartRegionId { get; set; }

    public List<Move> Moves { get; set; } = [];

    /// <summary>Only on this phone: region → how far the tool of its challenge has got.</summary>
    public Dictionary<string, string> Tools { get; set; } = [];
}

/// <summary>A game as this phone knows it: the moves received so far and the board computed from them.</summary>
public sealed class RegionClaimSession : GameSessionBase<RegionClaimSettings, RegionClaimState>
{
    private static readonly DateTimeOffset NotStarted = new(9000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly EventTimeline<Move> _timeline;
    private Board? _board;

    public RegionClaimSession(Guid id, RegionClaimSettings settings, string role)
        : base(id, RegionClaimModule.GameId, settings, role) => _timeline = new EventTimeline<Move>(State.Moves);

    public RegionClaimSession(GameSessionSnapshot snapshot, RegionClaimSettings settings)
        : base(snapshot, settings) => _timeline = new EventTimeline<Move>(State.Moves);

    /// <summary>A move took its place in the game, with what became of it.</summary>
    public event EventHandler<MoveOutcome>? Moved;

    public string LocalTeam => LocalRoleId;

    public string RivalTeam => Teams.Rival(LocalRoleId);

    public bool IsStarted => State.StartedAt is not null;

    public DateTimeOffset? StartedAt => State.StartedAt;

    /// <summary>Replaced as a whole and never changed, so the screen can read it while messages arrive.</summary>
    public Board Board => _board ??= ComputeBoard();

    public Region? RegionOf(string id) => Settings.Map.Get(id);

    public string NameOf(string id) => RegionOf(id)?.Name ?? id;

    public RegionChallenge CardOf(string regionId) => Settings.CardOf(regionId);

    /// <summary>The team has opened the challenge, or the game is over and there is nothing left to hide.</summary>
    public bool KnowsChallenge(string regionId, DateTimeOffset now) =>
        Board.AttemptOf(regionId, LocalTeam) is not null || Phase(now) == RegionClaimPhase.Over;

    public RegionClaimPhase Phase(DateTimeOffset now) =>
        !IsStarted ? RegionClaimPhase.Setup
        : now >= Board.EndsAt || Status == SessionStatus.Finished ? RegionClaimPhase.Over
        : Settings.Clock.At(now) is not null ? RegionClaimPhase.Night
        : RegionClaimPhase.Playing;

    /// <summary>Positions are shown to the rival only while the game is on.</summary>
    public bool SharesLocation(DateTimeOffset now) => Phase(now) == RegionClaimPhase.Playing;

    public DateTimeOffset? NightEndsAt(DateTimeOffset now) => Settings.Clock.At(now)?.End;

    public EnterMove CreateEnter(string regionId, DateTimeOffset at, bool hasGps) => new(regionId, hasGps) { Id = Guid.NewGuid(), At = at, Team = LocalTeam };

    public OpenMove CreateOpen(string regionId, DateTimeOffset at) => new(regionId) { Id = Guid.NewGuid(), At = at, Team = LocalTeam };

    public ClockMove CreateClock(string regionId, DateTimeOffset at) => new(regionId) { Id = Guid.NewGuid(), At = at, Team = LocalTeam };

    public ResultMove CreateResult(string regionId, bool success, DateTimeOffset at) => new(regionId, success) { Id = Guid.NewGuid(), At = at, Team = LocalTeam };

    public SpendMove CreateSpend(int amount, string note, DateTimeOffset at) => new(amount, note) { Id = Guid.NewGuid(), At = at, Team = LocalTeam };

    public string? StartRegionId => State.StartRegionId;

    public void ApplyStart(DateTimeOffset at, string? startRegionId = null)
    {
        if (IsStarted)
        {
            return;
        }

        Mutate(s =>
        {
            (s.StartedAt, s.StartRegionId) = (at, startRegionId);
            _board = ComputeBoard();
        });
        Raise(GameEvent.Create(Id, at, RegionClaimEventTypes.GameStarted, RegionClaimStrings.EventStarted));
    }

    /// <summary>Puts the move in its place in time and computes the game again.</summary>
    public void Apply(Move move)
    {
        var before = Board.Log;
        if (!_timeline.Add(move))
        {
            return;
        }

        var board = _board = ComputeBoard();
        var outcome = board.Log.First(o => o.Move.Id == move.Id);
        if (outcome.IsApplied && RegionClaimTexts.EventFor(this, outcome) is { } entry)
        {
            Raise(entry);
        }

        var wasApplied = before.Where(o => o.IsApplied && o.Move.Team == LocalTeam).Select(o => o.Move.Id).ToHashSet();
        foreach (var undone in board.Log.Where(o => !o.IsApplied && wasApplied.Contains(o.Move.Id)))
        {
            Raise(GameEvent.Create(Id, move.At, RegionClaimEventTypes.Undone, RegionClaimTexts.Undone(this, undone), RegionClaimTexts.Problem(undone.Problem), actorRoleId: LocalTeam));
        }

        NotifyChanged();
        Moved?.Invoke(this, outcome);
    }

    /// <summary>What was already tried in the tool of a challenge; opening it again gives no second look.</summary>
    public string? ToolProgress(string regionId) => State.Tools.GetValueOrDefault(regionId);

    public void SaveToolProgress(string regionId, string progress) => Mutate(s => s.Tools[regionId] = progress);

    private Board ComputeBoard() => new(Settings, State.StartedAt ?? NotStarted, State.Moves, State.StartRegionId);
}
