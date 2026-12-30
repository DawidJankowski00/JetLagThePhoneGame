using TransitGames.Core.Events;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Core.Sessions;
using TransitGames.Core.Stations;
using TransitGames.Core.Sync;
using TransitGames.Games.StationControl.Challenges;
using TransitGames.Games.StationControl.Resources;

namespace TransitGames.Games.StationControl;

public static class StationControlEventTypes
{
    public const string GameStarted = "sc.started";
    public const string Claimed = "sc.claimed";
    public const string Taken = "sc.taken";
    public const string Toll = "sc.toll";
    public const string ChallengeOpened = "sc.challenge.opened";
    public const string ChallengeStarted = "sc.challenge.started";
    public const string ChallengeDone = "sc.challenge.done";
    public const string ChallengeFailed = "sc.challenge.failed";
    public const string ChallengeSwapped = "sc.challenge.swapped";
    public const string Adjusted = "sc.adjusted";
    public const string LinkChanged = "sc.link";

    /// <summary>A move of the own team turned out to be impossible when an earlier one arrived.</summary>
    public const string Undone = "sc.undone";
}

public enum StationControlPhase
{
    Setup,
    Playing,
    Night,
    Over,
}

public sealed class StationControlState
{
    public DateTimeOffset? StartedAt { get; set; }

    public GeoPoint? StartPoint { get; set; }

    public List<Move> Moves { get; set; } = [];

    // ---- Only on this phone ----------------------------------------------------------------------------------

    /// <summary>"I am riding": one chip goes on every free station passed.</summary>
    public bool IsRiding { get; set; }

    /// <summary>The last station the phone was at, or the player chose without GPS.</summary>
    public string? LastStationId { get; set; }

    /// <summary>Challenge → how far its tool in the app has got (see <see cref="StationControlSession.ToolProgress"/>).</summary>
    public Dictionary<int, string> Tools { get; set; } = [];
}

/// <summary>
/// A game as this phone knows it: the moves received so far and the board computed from them. Messages may come in any order
/// and more than once.
/// </summary>
public sealed class StationControlSession : GameSessionBase<StationControlSettings, StationControlState>
{
    private static readonly DateTimeOffset NotStarted = new(9000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly EventTimeline<Move> _timeline;
    private Board? _board;

    public StationControlSession(Guid id, StationControlSettings settings, string role)
        : base(id, StationControlModule.GameId, settings, role) => _timeline = new EventTimeline<Move>(State.Moves);

    public StationControlSession(GameSessionSnapshot snapshot, StationControlSettings settings)
        : base(snapshot, settings) => _timeline = new EventTimeline<Move>(State.Moves);

    /// <summary>A move changed the game, with what became of it.</summary>
    public event EventHandler<MoveOutcome>? Moved;

    public string LocalTeam => LocalRoleId;

    public string RivalTeam => Teams.Rival(LocalRoleId);

    public bool IsStarted => State.StartedAt is not null;

    public GeoPoint? StartPoint => State.StartPoint;

    public bool IsRiding => State.IsRiding;

    public string? LastStationId => State.LastStationId;

    /// <summary>The current standing; before the start an empty board.</summary>
    public Board Board => _board ??= ComputeBoard();

    /// <summary>Replaced as a whole and never changed, so the screen can read it while messages arrive.</summary>
    private Board ComputeBoard() => new(Settings, State.StartedAt ?? NotStarted, State.Moves);

    public Station? StationOf(string id) => Settings.Stations.FirstOrDefault(s => s.Id == id);

    public ChallengeSite SiteOf(int site) => Settings.Challenges[site];

    public ChallengeCard CardOf(int site) => Settings.CardOf(Settings.Challenges[site]);

    public StationControlPhase Phase(DateTimeOffset now) =>
        !IsStarted ? StationControlPhase.Setup
        : now >= Board.EndsAt || Status == SessionStatus.Finished ? StationControlPhase.Over
        : Settings.Clock.At(now) is not null ? StationControlPhase.Night
        : StationControlPhase.Playing;

    /// <summary>Positions are shown to the rival only while the game is on.</summary>
    public bool SharesLocation(DateTimeOffset now) => Phase(now) == StationControlPhase.Playing;

    public DateTimeOffset? NightEndsAt(DateTimeOffset now) => Settings.Clock.At(now)?.End;

    // ---- Creating moves --------------------------------------------------------------------------------------

    /// <summary>Chips down to hold the station with <paramref name="lead"/>.</summary>
    public ClaimMove CreateClaim(string stationId, int lead, DateTimeOffset now, bool hasGps) =>
        new(stationId, Board.CostOfLead(LocalTeam, stationId, lead), Board.LeadOf(LocalTeam, stationId), hasGps) { Id = Guid.NewGuid(), At = now, Team = LocalTeam };

    public TollMove CreateToll(string stationId, DateTimeOffset now, bool hasGps) => new(stationId, hasGps) { Id = Guid.NewGuid(), At = now, Team = LocalTeam };

    public OpenMove CreateOpen(int site, DateTimeOffset now) => new(site) { Id = Guid.NewGuid(), At = now, Team = LocalTeam };

    public BeginMove CreateBegin(int site, int level, DateTimeOffset now) => new(site, level) { Id = Guid.NewGuid(), At = now, Team = LocalTeam };

    public ResultMove CreateResult(int site, bool success, DateTimeOffset now) => new(site, success) { Id = Guid.NewGuid(), At = now, Team = LocalTeam };

    // ---- Applying messages -----------------------------------------------------------------------------------

    public void ApplyStart(DateTimeOffset at, GeoPoint? startPoint)
    {
        if (IsStarted)
        {
            return;
        }

        Mutate(s =>
        {
            (s.StartedAt, s.StartPoint) = (at, startPoint);
            _board = ComputeBoard();
        });
        Raise(GameEvent.Create(Id, at, StationControlEventTypes.GameStarted, StationControlStrings.EventStarted, location: startPoint));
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
        if (outcome.IsApplied && StationControlTexts.EventFor(this, outcome) is { } entry)
        {
            Raise(entry);
        }

        // An earlier move of somebody else arrived late: some of ours may not have been possible after all.
        var wasApplied = before.Where(o => o.IsApplied && o.Move.Team == LocalTeam).Select(o => o.Move.Id).ToHashSet();
        foreach (var undone in board.Log.Where(o => !o.IsApplied && wasApplied.Contains(o.Move.Id)))
        {
            Raise(GameEvent.Create(Id, move.At, StationControlEventTypes.Undone, StationControlTexts.Undone(this, undone), StationControlTexts.Problem(undone.Problem), actorRoleId: LocalTeam));
        }

        NotifyChanged();
        Moved?.Invoke(this, outcome);
    }

    // ---- Only on this phone ----------------------------------------------------------------------------------

    public void SetRiding(bool isRiding)
    {
        if (State.IsRiding != isRiding)
        {
            Mutate(s => s.IsRiding = isRiding);
        }
    }

    /// <summary>
    /// What was already tried in the tool of a challenge. It is kept, so leaving the screen or restarting the app gives no
    /// second look and no new tries.
    /// </summary>
    public string? ToolProgress(int site) => State.Tools.GetValueOrDefault(site);

    public void SaveToolProgress(int site, string progress) => Mutate(s => s.Tools[site] = progress);

    public void SetLastStation(string? stationId)
    {
        if (State.LastStationId != stationId)
        {
            Mutate(s => s.LastStationId = stationId);
        }
    }
}
