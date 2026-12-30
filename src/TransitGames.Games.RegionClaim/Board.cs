using TransitGames.Core.Games;

namespace TransitGames.Games.RegionClaim;

public enum RegionState
{
    Free,

    /// <summary>Held, and the rival can still steal it.</summary>
    Claimed,

    /// <summary>The challenge was done: it stays with its team.</summary>
    Sealed,

    /// <summary>Both teams failed: nobody can change it any more, though there is no seal.</summary>
    Stuck,
}

public sealed record RegionStatus(RegionState State, string? Holder, DateTimeOffset? Since)
{
    public static RegionStatus Free { get; } = new(RegionState.Free, null, null);
}

public enum AttemptState
{
    Open,
    Succeeded,
    Failed,

    /// <summary>The region was sealed meanwhile.</summary>
    Gone,
}

/// <summary>The one try of a team at the challenge of a region.</summary>
public sealed record Attempt(string RegionId, string Team, AttemptState State, DateTimeOffset OpenedAt, DateTimeOffset? ClockAt = null, DateTimeOffset? EndedAt = null);

public enum MoveProblem
{
    None,
    NotStarted,

    /// <summary>Everybody starts here, so for a while nobody can claim it.</summary>
    StartRegion,
    Night,
    GameOver,
    UnknownRegion,

    /// <summary>Somebody holds it already; entering changes nothing.</summary>
    AlreadyClaimed,

    /// <summary>A free region has to be claimed before its challenge is opened.</summary>
    NotClaimed,

    /// <summary>The region is sealed or nobody can change it any more.</summary>
    Closed,

    /// <summary>The team has had its try.</summary>
    AlreadyTried,

    /// <summary>Another phone of the team did it first.</summary>
    TeammateWasFirst,
    NotOpened,
    OverBudget,
}

/// <summary>What became of a move.</summary>
/// <param name="Changed">Regions gained by the team: 1 for a claim or steal.</param>
/// <param name="Stolen">The region belonged to the rival before.</param>
public sealed record MoveOutcome(Move Move, MoveProblem Problem, int Changed = 0, bool Stolen = false, bool LeadChanged = false)
{
    public bool IsApplied => Problem == MoveProblem.None;
}

public sealed class TeamScore
{
    public int Regions { get; internal set; }

    public int Seals { get; internal set; }

    public double AreaKm2 { get; internal set; }

    public int Stolen { get; internal set; }

    public int Failed { get; internal set; }

    public int Spent { get; internal set; }
}

/// <summary>A region that changed, for the replay at the end.</summary>
public sealed record HistoryPoint(DateTimeOffset At, string RegionId, RegionStatus Status, int First, int Second);

/// <summary>
/// The state of the game, computed from its moves in time order. A move that is impossible at its place in the order
/// changes nothing and carries the reason.
/// </summary>
public sealed class Board
{
    private readonly RegionClaimSettings _settings;
    private readonly DateTimeOffset _startedAt;
    private readonly string? _startRegion;
    private readonly Dictionary<string, double> _areas;
    private readonly Dictionary<string, RegionStatus> _regions = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Region, string Team), Attempt> _attempts = [];
    private readonly Dictionary<string, TeamScore> _teams = Teams.All.ToDictionary(t => t, _ => new TeamScore());
    private readonly List<MoveOutcome> _log = [];
    private readonly List<HistoryPoint> _history = [];

    public Board(RegionClaimSettings settings, DateTimeOffset startedAt, IEnumerable<Move> moves, string? startRegion = null)
    {
        _settings = settings;
        _startedAt = startedAt;
        _startRegion = startRegion;
        EndsAt = settings.Clock.EndOfGame(startedAt, settings.EffectiveDuration);
        _areas = settings.Regions.ToDictionary(r => r.Id, r => r.AreaKm2, StringComparer.Ordinal);
        foreach (var move in moves)
        {
            var leader = LeaderByRegions;
            var outcome = Apply(move);
            _log.Add(outcome with { LeadChanged = LeaderByRegions is { } now && now != leader && _history.Any(h => h.First != h.Second && (h.First > h.Second) != (now == Teams.First)) });
        }
    }

    public DateTimeOffset EndsAt { get; }

    /// <summary>
    /// Until then the region of the start is nobody's: both teams stand in it, and a race of milliseconds would decide.
    /// </summary>
    public DateTimeOffset StartRegionFreeAt => _startedAt + _settings.EffectiveDuration / 10;

    /// <summary>Every move with what became of it, in time order.</summary>
    public IReadOnlyList<MoveOutcome> Log => _log;

    /// <summary>Every change of a region, in time order.</summary>
    public IReadOnlyList<HistoryPoint> History => _history;

    public TeamScore Score(string team) => _teams[team];

    public RegionStatus StatusOf(string regionId) => _regions.GetValueOrDefault(regionId, RegionStatus.Free);

    public Attempt? AttemptOf(string regionId, string team) => _attempts.GetValueOrDefault((regionId, team));

    /// <summary>Challenges the team has opened and not finished; it may have several and travel in between.</summary>
    public IReadOnlyList<Attempt> OpenAttempts(string team) =>
        [.. _attempts.Values.Where(a => a.Team == team && a.State == AttemptState.Open).OrderBy(a => a.OpenedAt)];

    public DateTimeOffset? DeadlineOf(Attempt attempt) =>
        attempt.ClockAt is { } from && _settings.TimeLimitOf(_settings.CardOf(attempt.RegionId)) is { } limit ? _settings.Clock.Add(from, limit) : null;

    public int BudgetLeft(string team) => _settings.Budget - _teams[team].Spent;

    /// <summary>More regions, then the larger area together; null when even that is equal.</summary>
    public string? Leader => LeaderByRegions
        ?? (Math.Abs(_teams[Teams.First].AreaKm2 - _teams[Teams.Second].AreaKm2) < 0.005 ? null
            : _teams[Teams.First].AreaKm2 > _teams[Teams.Second].AreaKm2 ? Teams.First : Teams.Second);

    private string? LeaderByRegions => _teams[Teams.First].Regions.CompareTo(_teams[Teams.Second].Regions) switch { > 0 => Teams.First, < 0 => Teams.Second, _ => null };

    /// <summary>What would become of a move made now, without making it.</summary>
    public MoveProblem Check(Move move) => ProblemOf(move);

    private MoveOutcome Apply(Move move)
    {
        if (ProblemOf(move) is not MoveProblem.None and var problem)
        {
            return new MoveOutcome(move, problem);
        }

        switch (move)
        {
            case EnterMove enter:
                Set(enter.RegionId, new RegionStatus(RegionState.Claimed, move.Team, move.At), move.At);
                return new MoveOutcome(move, MoveProblem.None, Changed: 1);

            case OpenMove open:
                _attempts[(open.RegionId, move.Team)] = new Attempt(open.RegionId, move.Team, AttemptState.Open, move.At, _settings.CardOf(open.RegionId).ClockOnOpen ? move.At : null);
                return new MoveOutcome(move, MoveProblem.None);

            case ClockMove clock:
                _attempts[(clock.RegionId, move.Team)] = _attempts[(clock.RegionId, move.Team)] with { ClockAt = move.At };
                return new MoveOutcome(move, MoveProblem.None);

            case ResultMove result:
                return Finish(result);

            case SpendMove spend:
                _teams[move.Team].Spent += spend.Amount;
                return new MoveOutcome(move, MoveProblem.None);

            case CorrectMove correct:
                Set(correct.RegionId, correct.Holder is null ? RegionStatus.Free : new RegionStatus(correct.Sealed ? RegionState.Sealed : RegionState.Claimed, correct.Holder, move.At), move.At);
                if (correct.Sealed)
                {
                    CloseAttempts(correct.RegionId, move.At);
                }

                return new MoveOutcome(move, MoveProblem.None);

            default:
                throw new InvalidOperationException($"Unknown move {move.GetType().Name}.");
        }
    }

    private MoveOutcome Finish(ResultMove result)
    {
        var key = (result.RegionId, result.Team);
        var status = StatusOf(result.RegionId);
        if (result.Success)
        {
            var stolen = status.Holder != result.Team;
            _attempts[key] = _attempts[key] with { State = AttemptState.Succeeded, EndedAt = result.At };
            CloseAttempts(result.RegionId, result.At);
            if (stolen)
            {
                _teams[result.Team].Stolen++;
            }

            Set(result.RegionId, new RegionStatus(RegionState.Sealed, result.Team, stolen ? result.At : status.Since), result.At);
            return new MoveOutcome(result, MoveProblem.None, stolen ? 1 : 0, stolen);
        }

        _teams[result.Team].Failed++;
        _attempts[key] = _attempts[key] with { State = AttemptState.Failed, EndedAt = result.At };
        if (AttemptOf(result.RegionId, Teams.Rival(result.Team))?.State == AttemptState.Failed)
        {
            Set(result.RegionId, status with { State = RegionState.Stuck }, result.At);
        }

        return new MoveOutcome(result, MoveProblem.None);
    }

    private MoveProblem ProblemOf(Move move)
    {
        if (move.At < _startedAt || !_teams.ContainsKey(move.Team))
        {
            return MoveProblem.NotStarted;
        }

        if (move is CorrectMove correct)
        {
            return !_areas.ContainsKey(correct.RegionId) || (correct.Holder is { } holder && !_teams.ContainsKey(holder)) ? MoveProblem.UnknownRegion : MoveProblem.None;
        }

        if (move.At >= EndsAt)
        {
            return MoveProblem.GameOver;
        }

        if (_settings.Clock.At(move.At) is not null)
        {
            return MoveProblem.Night;
        }

        return move switch
        {
            EnterMove m => !_areas.ContainsKey(m.RegionId) ? MoveProblem.UnknownRegion
                : StatusOf(m.RegionId).State != RegionState.Free ? MoveProblem.AlreadyClaimed
                : m.RegionId == _startRegion && m.At < StartRegionFreeAt ? MoveProblem.StartRegion
                : MoveProblem.None,
            OpenMove m => StatusOf(m.RegionId).State switch
            {
                RegionState.Free => MoveProblem.NotClaimed,
                RegionState.Sealed or RegionState.Stuck => MoveProblem.Closed,
                _ => AttemptOf(m.RegionId, m.Team) switch { null => MoveProblem.None, { State: AttemptState.Open } => MoveProblem.TeammateWasFirst, _ => MoveProblem.AlreadyTried },
            },
            ClockMove m => AttemptOf(m.RegionId, m.Team) is not { State: AttemptState.Open } attempt ? MoveProblem.NotOpened : attempt.ClockAt is null ? MoveProblem.None : MoveProblem.TeammateWasFirst,
            ResultMove m => AttemptOf(m.RegionId, m.Team) switch
            {
                { State: AttemptState.Open } => StatusOf(m.RegionId).State == RegionState.Claimed ? MoveProblem.None : MoveProblem.Closed,
                { State: AttemptState.Gone } => MoveProblem.Closed,
                null => MoveProblem.NotOpened,
                _ => MoveProblem.AlreadyTried,
            },
            SpendMove m => _teams[m.Team].Spent + m.Amount > _settings.Budget || _teams[m.Team].Spent + m.Amount < 0 ? MoveProblem.OverBudget : MoveProblem.None,
            _ => MoveProblem.None,
        };
    }

    private void CloseAttempts(string regionId, DateTimeOffset at)
    {
        foreach (var team in Teams.All)
        {
            if (AttemptOf(regionId, team) is { State: AttemptState.Open } open)
            {
                _attempts[(regionId, team)] = open with { State = AttemptState.Gone, EndedAt = at };
            }
        }
    }

    private void Set(string regionId, RegionStatus status, DateTimeOffset at)
    {
        Count(StatusOf(regionId), -1);
        Count(status, 1);
        _regions[regionId] = status;
        _history.Add(new HistoryPoint(at, regionId, status, _teams[Teams.First].Regions, _teams[Teams.Second].Regions));

        void Count(RegionStatus counted, int sign)
        {
            if (counted.Holder is { } holder)
            {
                _teams[holder].Regions += sign;
                _teams[holder].AreaKm2 += sign * _areas[regionId];
                _teams[holder].Seals += counted.State == RegionState.Sealed ? sign : 0;
            }
        }
    }
}
