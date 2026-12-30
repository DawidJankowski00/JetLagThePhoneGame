using TransitGames.Core.Stations;
using TransitGames.Games.StationControl.Challenges;
using TransitGames.Geo.Network;

namespace TransitGames.Games.StationControl;

public static class Teams
{
    public const string First = "team-1";
    public const string Second = "team-2";

    public static IReadOnlyList<string> All { get; } = [First, Second];

    public static string Rival(string team) => team == First ? Second : First;
}

/// <summary>Who holds a station and with how many chips more than the rival.</summary>
public sealed record StationHold(string Team, int Lead, DateTimeOffset Since);

public enum MoveProblem
{
    None,
    NotStarted,
    Night,
    GameOver,
    UnknownStation,

    /// <summary>The team has not enough chips (any more).</summary>
    NotEnoughChips,

    /// <summary>The rival holds the station with at least as many chips.</summary>
    TooFewForRival,

    /// <summary>The team already holds it with the biggest lead.</summary>
    AtLimit,

    /// <summary>Another phone of the team did it first.</summary>
    TeammateWasFirst,

    /// <summary>A toll is only for a team without chips, at a station of the rival.</summary>
    NoTollHere,

    /// <summary>The challenge is not (or no longer) there for this team.</summary>
    ChallengeGone,

    /// <summary>The team is still doing another challenge.</summary>
    AnotherChallenge,
    BadLevel,
}

/// <summary>What became of a move.</summary>
/// <param name="Chips">Change of the team's chips.</param>
/// <param name="RivalChips">Change of the rival's chips.</param>
/// <param name="Taken">The station belonged to the rival before.</param>
public sealed record MoveOutcome(Move Move, MoveProblem Problem, int Chips = 0, int RivalChips = 0, bool Taken = false, IReadOnlyList<int>? Revealed = null)
{
    public bool IsApplied => Problem == MoveProblem.None;
}

public enum AttemptState
{
    /// <summary>Read, not started.</summary>
    Opened,
    Running,
    Succeeded,
    Failed,

    /// <summary>The rival did it first, or the host replaced it.</summary>
    Gone,
}

/// <summary>A team at a challenge. Every team has one try at each.</summary>
public sealed record Attempt(int Site, string Team, AttemptState State, DateTimeOffset OpenedAt, DateTimeOffset? BeganAt = null, int Level = 0, DateTimeOffset? EndedAt = null);

public enum SiteState
{
    Hidden,
    Open,
    Done,
    Removed,
}

public sealed class TeamScore
{
    public int Chips { get; internal set; }

    public int Stations { get; internal set; }

    public int ChallengesDone { get; internal set; }

    public int ChallengesFailed { get; internal set; }

    /// <summary>Stations taken from the rival.</summary>
    public int Taken { get; internal set; }
}

/// <summary>The standing after a move, for the chart at the end.</summary>
public sealed record ScorePoint(DateTimeOffset At, int FirstStations, int SecondStations, int FirstChips, int SecondChips, string? ChallengeBy = null);

/// <summary>
/// The state of the game, computed from its moves in time order. A move that is impossible at its place in the order
/// changes nothing and carries the reason.
/// </summary>
public sealed class Board
{
    /// <summary>Two phones of a team in one train report the same toll at nearly the same time.</summary>
    private static readonly TimeSpan SameRide = TimeSpan.FromMinutes(3);

    private readonly StationControlSettings _settings;
    private readonly DateTimeOffset _startedAt;
    private readonly Dictionary<string, StationHold> _holds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TeamScore> _teams = Teams.All.ToDictionary(t => t, _ => new TeamScore());
    private readonly HashSet<string> _stations;
    private readonly SiteState[] _sites;
    private readonly Dictionary<(int Site, string Team), Attempt> _attempts = [];
    private readonly List<MoveOutcome> _log = [];
    private readonly List<ScorePoint> _history = [];
    private readonly List<TollMove> _tolls = [];
    private readonly HashSet<(string, string)> _added = [];
    private readonly HashSet<(string, string)> _removed = [];
    private int _nextSite;
    private NetworkGraph? _network;

    public Board(StationControlSettings settings, DateTimeOffset startedAt, IEnumerable<Move> moves)
    {
        _settings = settings;
        _startedAt = startedAt;
        EndsAt = settings.Clock.EndOfGame(startedAt, settings.GameDuration);
        _stations = [.. settings.Stations.Select(s => s.Id)];
        _sites = new SiteState[settings.Challenges.Count];
        foreach (var team in _teams.Values)
        {
            team.Chips = settings.EffectiveStartingChips;
        }

        Reveal(StationControlSettings.FirstChallenges);
        Record(startedAt);
        foreach (var move in moves)
        {
            var outcome = Apply(move);
            _log.Add(outcome);
            if (outcome.IsApplied)
            {
                Record(move.At, move is ResultMove { Success: true } ? move.Team : null);
            }
        }
    }

    public DateTimeOffset EndsAt { get; }

    /// <summary>Every move with what became of it, in time order.</summary>
    public IReadOnlyList<MoveOutcome> Log => _log;

    public IReadOnlyList<ScorePoint> History => _history;

    public IReadOnlyDictionary<string, StationHold> Holds => _holds;

    /// <summary>The network with the host's corrections.</summary>
    public NetworkGraph Network => _network ??= _added.Count + _removed.Count == 0
        ? _settings.Network
        : new NetworkGraph(_settings.Stations, _settings.Links.Where(l => !_removed.Contains(Pair(l.A, l.B))).Concat(_added.Select(l => new StationLink(l.Item1, l.Item2, TransitModes.None))));

    public TeamScore Score(string team) => _teams[team];

    public StationHold? HoldOf(string stationId) => _holds.GetValueOrDefault(stationId);

    /// <summary>The team's own chips on the station.</summary>
    public int LeadOf(string team, string stationId) => HoldOf(stationId) is { } hold && hold.Team == team ? hold.Lead : 0;

    public SiteState StateOf(int site) => site >= 0 && site < _sites.Length ? _sites[site] : SiteState.Hidden;

    /// <summary>Challenges on the map now.</summary>
    public IReadOnlyList<int> OpenSites => [.. Enumerable.Range(0, _sites.Length).Where(i => _sites[i] == SiteState.Open)];

    public Attempt? AttemptOf(int site, string team) => _attempts.GetValueOrDefault((site, team));

    /// <summary>The challenge the team is doing right now.</summary>
    public Attempt? RunningAttempt(string team) => _attempts.Values.FirstOrDefault(a => a.Team == team && a.State == AttemptState.Running);

    /// <summary>A team that failed cannot try again.</summary>
    public bool IsAvailable(int site, string team) => StateOf(site) == SiteState.Open && AttemptOf(site, team)?.State != AttemptState.Failed;

    /// <summary>
    /// What the challenge pays the team: chips, chips per level or a percentage. Half more when the rival has failed at it.
    /// </summary>
    public int RewardOf(int site, string team)
    {
        var reward = _settings.BaseReward(_settings.CardOf(_settings.Challenges[site]));
        return AttemptOf(site, Teams.Rival(team))?.State == AttemptState.Failed
            ? (int)Math.Round(reward * 1.5, MidpointRounding.AwayFromZero)
            : reward;
    }

    /// <summary>Chips a success would bring now: to the team, and taken from the rival.</summary>
    public (int Own, int Rival) PayoutOf(int site, string team, int level)
    {
        var reward = RewardOf(site, team);
        switch (_settings.CardOf(_settings.Challenges[site]).Kind)
        {
            case ChallengeKind.CallYourShot:
                return (reward * level, 0);
            case ChallengeKind.Multiplier:
                return (Percent(_teams[team].Chips, reward), 0);
            case ChallengeKind.Steal:
                var stolen = Percent(_teams[Teams.Rival(team)].Chips, reward);
                return (stolen, -stolen);
            default:
                return (reward, 0);
        }
    }

    /// <summary>When the running attempt of the team ends; null without a limit.</summary>
    public DateTimeOffset? DeadlineOf(Attempt attempt) =>
        attempt.BeganAt is { } began && _settings.TimeLimitOf(_settings.CardOf(_settings.Challenges[attempt.Site])) is { } limit
            ? _settings.Clock.Add(began, limit)
            : null;

    /// <summary>Chips the team needs to pass the station: nothing on its own, one on a free one, one more than the rival.</summary>
    public int CostToPass(string team, string stationId) => HoldOf(stationId) switch
    {
        null => 1,
        { } hold when hold.Team == team => 0,
        { } hold => hold.Lead + 1,
    };

    /// <summary>Chips needed so that the team holds the station with <paramref name="lead"/>.</summary>
    public int CostOfLead(string team, string stationId, int lead) => HoldOf(stationId) switch
    {
        null => lead,
        { } hold when hold.Team == team => lead - hold.Lead,
        { } hold => hold.Lead + lead,
    };

    /// <summary>The leading team; null when everything is equal: stations, then chips, then challenges done.</summary>
    public string? Leader
    {
        get
        {
            var (a, b) = (_teams[Teams.First], _teams[Teams.Second]);
            var order = a.Stations.CompareTo(b.Stations) is not 0 and var stations ? stations
                : a.Chips.CompareTo(b.Chips) is not 0 and var chips ? chips
                : a.ChallengesDone.CompareTo(b.ChallengesDone);
            return order switch { > 0 => Teams.First, < 0 => Teams.Second, _ => null };
        }
    }

    /// <summary>What would become of a move made now, without making it.</summary>
    public MoveProblem Check(Move move) => ProblemOf(move);

    private MoveOutcome Apply(Move move)
    {
        if (ProblemOf(move) is not MoveProblem.None and var problem)
        {
            return new MoveOutcome(move, problem);
        }

        var team = _teams[move.Team];
        var rival = _teams[Teams.Rival(move.Team)];
        switch (move)
        {
            case ClaimMove claim:
                var hold = HoldOf(claim.StationId);
                var own = LeadOf(move.Team, claim.StationId);
                var against = hold is not null && hold.Team != move.Team ? hold.Lead : 0;
                var lead = Math.Min(own + claim.Chips - against, _settings.MaxLead);
                var paid = lead - own + against;
                team.Chips -= paid;
                if (own == 0)
                {
                    team.Stations++;
                }

                if (against > 0)
                {
                    rival.Stations--;
                    team.Taken++;
                }

                _holds[claim.StationId] = new StationHold(move.Team, lead, own > 0 ? hold!.Since : move.At);
                return new MoveOutcome(move, MoveProblem.None, -paid, Taken: against > 0);

            case TollMove toll:
                var price = HoldOf(toll.StationId)!.Lead;
                team.Chips -= price;
                rival.Chips += price;
                _tolls.Add(toll);
                return new MoveOutcome(move, MoveProblem.None, -price, price);

            case OpenMove open:
                _attempts[(open.Site, move.Team)] = new Attempt(open.Site, move.Team, AttemptState.Opened, move.At);
                return new MoveOutcome(move, MoveProblem.None);

            case BeginMove begin:
                _attempts[(begin.Site, move.Team)] = _attempts[(begin.Site, move.Team)] with { State = AttemptState.Running, BeganAt = move.At, Level = begin.Level };
                return new MoveOutcome(move, MoveProblem.None);

            case ResultMove result:
                return Finish(result, team, rival);

            case SwapMove swap:
                Close(swap.Site, SiteState.Removed, move.At);
                return new MoveOutcome(move, MoveProblem.None, Revealed: Reveal(1));

            case AdjustMove adjust:
                team.Chips += adjust.Amount;
                return new MoveOutcome(move, MoveProblem.None, adjust.Amount);

            case LinkMove link:
                (link.Connected ? _added : _removed).Add(Pair(link.A, link.B));
                (link.Connected ? _removed : _added).Remove(Pair(link.A, link.B));
                _network = null;
                return new MoveOutcome(move, MoveProblem.None);

            default:
                throw new InvalidOperationException($"Unknown move {move.GetType().Name}.");
        }
    }

    private MoveOutcome Finish(ResultMove result, TeamScore team, TeamScore rival)
    {
        var key = (result.Site, result.Team);
        var attempt = _attempts[key];
        if (result.Success)
        {
            var (gain, loss) = PayoutOf(result.Site, result.Team, attempt.Level);
            team.Chips += gain;
            rival.Chips += loss;
            team.ChallengesDone++;
            _attempts[key] = attempt with { State = AttemptState.Succeeded, EndedAt = result.At };
            Close(result.Site, SiteState.Done, result.At);
            return new MoveOutcome(result, MoveProblem.None, gain, loss, Revealed: Reveal(2));
        }

        team.ChallengesFailed++;
        _attempts[key] = attempt with { State = AttemptState.Failed, EndedAt = result.At };
        if (AttemptOf(result.Site, Teams.Rival(result.Team))?.State != AttemptState.Failed)
        {
            return new MoveOutcome(result, MoveProblem.None);
        }

        // Nobody can do it any more: it makes room for another one.
        Close(result.Site, SiteState.Removed, result.At);
        return new MoveOutcome(result, MoveProblem.None, Revealed: Reveal(1));
    }

    private MoveProblem ProblemOf(Move move)
    {
        if (!_teams.ContainsKey(move.Team))
        {
            return MoveProblem.UnknownStation;
        }

        if (move.At < _startedAt)
        {
            return MoveProblem.NotStarted;
        }

        if (move is AdjustMove)
        {
            return MoveProblem.None; // the host may still settle something afterwards
        }

        if (move.At >= EndsAt)
        {
            return MoveProblem.GameOver;
        }

        if (!move.IsHostMove && _settings.Clock.At(move.At) is not null)
        {
            return MoveProblem.Night;
        }

        var chips = _teams[move.Team].Chips;
        switch (move)
        {
            case ClaimMove claim:
                if (!_stations.Contains(claim.StationId) || claim.Chips <= 0)
                {
                    return MoveProblem.UnknownStation;
                }

                var own = LeadOf(move.Team, claim.StationId);
                if (own > claim.SeenLead)
                {
                    return MoveProblem.TeammateWasFirst;
                }

                if (own >= _settings.MaxLead)
                {
                    return MoveProblem.AtLimit;
                }

                var against = HoldOf(claim.StationId) is { } hold && hold.Team != move.Team ? hold.Lead : 0;
                return claim.Chips <= against ? MoveProblem.TooFewForRival
                    : Math.Min(own + claim.Chips - against, _settings.MaxLead) - own + against > chips ? MoveProblem.NotEnoughChips
                    : MoveProblem.None;

            case TollMove toll:
                return HoldOf(toll.StationId)?.Team != Teams.Rival(move.Team) || chips > 0 ? MoveProblem.NoTollHere
                    : _tolls.Any(t => t.Team == toll.Team && t.StationId == toll.StationId && (toll.At - t.At).Duration() < SameRide) ? MoveProblem.TeammateWasFirst
                    : MoveProblem.None;

            case OpenMove open:
                return StateOf(open.Site) != SiteState.Open ? MoveProblem.ChallengeGone
                    : AttemptOf(open.Site, move.Team) is not null ? MoveProblem.TeammateWasFirst
                    : MoveProblem.None;

            case BeginMove begin:
                if (StateOf(begin.Site) != SiteState.Open || AttemptOf(begin.Site, move.Team) is not { State: AttemptState.Opened or AttemptState.Running } attempt)
                {
                    return MoveProblem.ChallengeGone;
                }

                var card = _settings.CardOf(_settings.Challenges[begin.Site]);
                return attempt.State == AttemptState.Running ? MoveProblem.TeammateWasFirst
                    : RunningAttempt(move.Team) is not null ? MoveProblem.AnotherChallenge
                    : card.Kind == ChallengeKind.CallYourShot && (begin.Level < 1 || begin.Level > card.MaxLevel) ? MoveProblem.BadLevel
                    : MoveProblem.None;

            case ResultMove result:
                return StateOf(result.Site) == SiteState.Open && AttemptOf(result.Site, move.Team) is { State: AttemptState.Running }
                    ? MoveProblem.None
                    : MoveProblem.ChallengeGone;

            case SwapMove swap:
                return StateOf(swap.Site) == SiteState.Open ? MoveProblem.None : MoveProblem.ChallengeGone;

            case LinkMove link:
                return link.A != link.B && _stations.Contains(link.A) && _stations.Contains(link.B) ? MoveProblem.None : MoveProblem.UnknownStation;

            default:
                return MoveProblem.None;
        }
    }

    private void Close(int site, SiteState state, DateTimeOffset at)
    {
        _sites[site] = state;
        foreach (var attempt in _attempts.Values.Where(a => a.Site == site && a.State is (AttemptState.Opened or AttemptState.Running)).ToList())
        {
            _attempts[(site, attempt.Team)] = attempt with { State = AttemptState.Gone, EndedAt = at };
        }
    }

    private List<int> Reveal(int count)
    {
        var revealed = new List<int>();
        var open = _sites.Count(s => s == SiteState.Open);
        while (count-- > 0 && _nextSite < _sites.Length && (_settings.MaxOpenChallenges == 0 || open < _settings.MaxOpenChallenges))
        {
            _sites[_nextSite] = SiteState.Open;
            revealed.Add(_nextSite++);
            open++;
        }

        return revealed;
    }

    private void Record(DateTimeOffset at, string? challengeBy = null)
    {
        var (a, b) = (_teams[Teams.First], _teams[Teams.Second]);
        _history.Add(new ScorePoint(at, a.Stations, b.Stations, a.Chips, b.Chips, challengeBy));
    }

    private static int Percent(int chips, int percent) => chips <= 0 ? 0 : (int)Math.Round(chips * percent / 100.0, MidpointRounding.AwayFromZero);

    private static (string, string) Pair(string a, string b) => string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);
}
