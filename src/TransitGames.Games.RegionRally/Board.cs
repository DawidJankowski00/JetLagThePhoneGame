using TransitGames.Core.Games;
using TransitGames.Games.RegionRally.Challenges;

namespace TransitGames.Games.RegionRally;

/// <summary>
/// The state of the game, computed from its moves in time order up to a moment. A move that is impossible at its place in
/// the order changes nothing and carries the reason.
/// </summary>
public sealed class Board
{
    private static readonly TimeSpan CoinEvery = TimeSpan.FromHours(1);
    private static readonly TimeSpan CityVote = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan MorningVote = TimeSpan.FromHours(1);

    private readonly RegionRallySettings _settings;
    private readonly DateTimeOffset _startedAt;
    private readonly Dictionary<string, TeamStatus> _teams = Teams.All.ToDictionary(t => t, _ => new TeamStatus());
    private readonly string?[] _slots = new string?[RegionRallySettings.BoardSize];
    private readonly List<string> _queue;
    private readonly Dictionary<string, DateTimeOffset> _left = new(StringComparer.Ordinal);
    private readonly Dictionary<(int Round, string Team), List<string>> _votes = [];
    private readonly Dictionary<string, string> _shown = new(StringComparer.Ordinal);
    private readonly List<RewardDraw> _draws = [];
    private readonly List<Effect> _effects = [];
    private readonly List<MoveOutcome> _log = [];
    private readonly List<Fact> _facts = [];
    private DateTimeOffset _end;

    public Board(RegionRallySettings settings, DateTimeOffset startedAt, IEnumerable<Move> moves, DateTimeOffset now)
    {
        _settings = settings;
        _startedAt = startedAt;
        _end = settings.Clock.EndOfGame(startedAt, settings.GameDuration);
        _queue = [.. settings.ChallengeOrder];
        for (var i = 0; i < _slots.Length; i++)
        {
            Fill(i);
        }

        foreach (var team in _teams.Values)
        {
            team.RegionId = settings.Start?.RegionId ?? string.Empty;
            team.EnteredAt = startedAt;
            team.Path.Add(new Visit(team.RegionId, startedAt, settings.Start?.Location));
        }

        foreach (var move in moves)
        {
            AdvanceTo(move.At);
            var problem = ProblemOf(move);
            if (problem == MoveProblem.None)
            {
                Apply(move);
            }
            else if (problem == MoveProblem.Locked && move is EnterMove enter && !_teams[move.Team].IsOutside)
            {
                _teams[move.Team].IsOutside = true;
                _teams[move.Team].Escapes++;
                Tell(move, FactKind.Escaped, enter.RegionId);
            }

            _log.Add(new MoveOutcome(move, problem));
        }

        AdvanceTo(now);
    }

    /// <summary>The latest end; earlier when a team reaches the finish.</summary>
    public DateTimeOffset EndsAt => _end;

    /// <summary>The team that reached the finish; null while nobody has.</summary>
    public string? Winner { get; private set; }

    public IReadOnlyList<MoveOutcome> Log => _log;

    public IReadOnlyList<Fact> Facts => _facts;

    /// <summary>The five challenges, row by row.</summary>
    public IReadOnlyList<string> Slots => [.. _slots.OfType<string>()];

    /// <summary>Row changed last; cards about "the new challenge" mean this one.</summary>
    public int NewestSlot { get; private set; }

    public IReadOnlyList<Effect> Effects => _effects;

    public TeamStatus Of(string team) => _teams[team];

    /// <summary>Reward the team has to choose from, oldest first.</summary>
    public RewardDraw? PendingDraw(string team) => _draws.FirstOrDefault(d => d.Team == team && d.Taken < d.Rounds);

    /// <summary>A card of the team (or of the rival) that waits for its choice.</summary>
    public Effect? PendingChoice(string team) => _effects.FirstOrDefault(e => e.ChoiceOf == team && OptionsOf(e).Count > 0);

    /// <summary>What can still be chosen: the rival may have played a card meanwhile.</summary>
    public IReadOnlyList<string> OptionsOf(Effect effect) => effect.Choice is not { } choice ? []
        : effect.Card.Kind == CardKind.ChosenBag ? [.. choice.Where(_teams[effect.Against].Hand.Contains)]
        : [.. choice.Where(_queue.Contains)];

    /// <summary>Disruptions still working against the team.</summary>
    public IEnumerable<Effect> Against(string team) => _effects.Where(e => !e.IsOver && e.Against == team);

    /// <summary>The next moment something happens by itself.</summary>
    public DateTimeOffset? NextByItself => _effects.Where(e => !e.IsOver && e.NextCoin is not null).Select(e => e.NextCoin).Min();

    /// <summary>What a played or taken card turned out to be.</summary>
    public string? Shown(string key) => _shown.GetValueOrDefault(key);

    /// <summary>
    /// Cards the rival took from the team, or may look at: the phone of the team has to say what they are.
    /// </summary>
    public IEnumerable<string> OwedTo(string rival)
    {
        var own = Teams.Rival(rival);
        return _teams[rival].Hand
            .Concat(_effects.Where(e => e.Card.Kind == CardKind.ChosenBag && e.ChoiceOf == rival && e.Choice is not null).SelectMany(e => e.Choice!))
            .Where(k => CardKey.Parse(k)?.DrawnBy == own && !_shown.ContainsKey(k)).Distinct();
    }

    /// <summary>
    /// Regions still to open on the way with the fewest of them, the present one and the one of the finish included.
    /// </summary>
    public int RegionsLeft(string team)
    {
        var status = _teams[team];
        if (_settings.Finish is not { } finish || status.RegionId.Length == 0)
        {
            return 0;
        }

        // Every closed region costs one, an open one nothing.
        var best = new Dictionary<string, int>(StringComparer.Ordinal) { [status.RegionId] = Cost(status.RegionId) };
        var queue = new PriorityQueue<string, int>();
        queue.Enqueue(status.RegionId, best[status.RegionId]);
        while (queue.TryDequeue(out var region, out var cost))
        {
            if (region == finish.RegionId)
            {
                return cost;
            }

            foreach (var next in _settings.Map.Get(region) is null ? [] : _settings.Map.Adjacent(region))
            {
                var total = cost + Cost(next.Id);
                if (total < best.GetValueOrDefault(next.Id, int.MaxValue))
                {
                    best[next.Id] = total;
                    queue.Enqueue(next.Id, total);
                }
            }
        }

        return best.Values.Max() + 1; // no way over land: somewhere behind

        int Cost(string id) => status.Opened.ContainsKey(id) ? 0 : 1;
    }

    /// <summary>
    /// The winner, or who would win now: fewer regions left, then nearer to the finish, then earlier in the region.
    /// </summary>
    public string? Leader
    {
        get
        {
            if (Winner is not null)
            {
                return Winner;
            }

            var order = RegionsLeft(Teams.First).CompareTo(RegionsLeft(Teams.Second));
            order = order != 0 ? order : Math.Round(ToFinish(Teams.First), 1).CompareTo(Math.Round(ToFinish(Teams.Second), 1));
            order = order != 0 ? order : _teams[Teams.First].EnteredAt.CompareTo(_teams[Teams.Second].EnteredAt);
            return order switch { < 0 => Teams.First, > 0 => Teams.Second, _ => null };
        }
    }

    /// <summary>Kilometres from the middle of the region the team is in.</summary>
    public double ToFinish(string team) =>
        _settings.Finish is { } finish && _settings.Map.Get(_teams[team].RegionId) is { } here
            ? here.Id == finish.RegionId ? 0 : here.Center.DistanceTo(finish.Location) / 1000 : 0;

    /// <summary>Which try at the challenge this is, from 0; the tools draw anew for every try.</summary>
    public int AttemptOf(string team, string challengeId) => _log.Count(o => o.IsApplied && o.Move is ResultMove m && m.Team == team && m.ChallengeId == challengeId);

    /// <summary>What would become of a move made now, without making it.</summary>
    public MoveProblem Check(Move move) => ProblemOf(move);

    public bool Meets(string team, RegionCondition condition, string regionId)
    {
        var traits = _settings.TraitsOf(regionId);
        return _settings.Effective(condition) switch
        {
            RegionCondition.RivalOpened => _teams[Teams.Rival(team)].Opened.ContainsKey(regionId),
            RegionCondition.Inland => traits.IsInland,
            RegionCondition.NoFastRail => !traits.HasFastRail,
            RegionCondition.North => traits.IsNorth,
            RegionCondition.South => !traits.IsNorth,
            RegionCondition.NameLetter => _settings.Map.Get(regionId)?.Name.EndsWith(_settings.NameLetter, StringComparison.OrdinalIgnoreCase) == true,
            _ => true,
        };
    }

    /// <summary>The disruption a "return to sender" would send back.</summary>
    public Effect? Returnable(string team, DateTimeOffset at) => _effects.LastOrDefault(e =>
        e.Against == team && e.Card.CanBeReturned && !e.WasReturned && _settings.Clock.Add(e.At, _settings.Grace) >= at
        && (!e.IsOver || e.Cards.Count > 0 || e.Choice is not null));

    /// <summary>The next challenges behind the board, for the card that lets a team look at them.</summary>
    public IReadOnlyList<string> Upcoming(int count) => [.. _queue.Where(c => Keeps(NewestSlot, c)).Take(count)];

    /// <summary>The board still has enough challenges for any region with this one in the row.</summary>
    private bool Keeps(int slot, string challenge) =>
        _slots.Where((s, i) => i != slot).Append(challenge).Count(c => c is not null && _settings.ChallengeOf(c)?.Anywhere == true) >= RallyChallenges.LeastAnywhere;

    /// <summary>All draws of the game with how many cards were on the conveyor.</summary>
    public RewardDraw? DrawOf(string id) => _draws.FirstOrDefault(d => d.Id == id);

    // ---- Exchange --------------------------------------------------------------------------------------------

    /// <summary>
    /// The exchange open at the moment: from the evening until an hour after the morning start, or in a city some minutes
    /// every hour and a half.
    /// </summary>
    public ExchangeRound? ExchangeAt(DateTimeOffset at)
    {
        if (at < _startedAt || at >= _end)
        {
            return null;
        }

        if (!_settings.NightBreakEnabled)
        {
            var number = (int)((at - _startedAt) / _settings.ExchangeInterval);
            var opens = _startedAt + number * _settings.ExchangeInterval;
            var closes = opens + (CityVote < _settings.ExchangeInterval ? CityVote : _settings.ExchangeInterval);
            return number > 0 && at < closes ? new ExchangeRound(number, opens, closes) : null;
        }

        var night = _settings.Clock.At(at) ?? _settings.Clock.At(at - MorningVote);
        return night is { } period && period.End > _startedAt
            ? new ExchangeRound((int)Math.Floor((period.Start - DateTimeOffset.UnixEpoch).TotalDays), period.Start, period.End + MorningVote) : null;
    }

    public bool HasVoted(string team, int round) => _votes.ContainsKey((round, team));

    public IReadOnlyList<string>? VoteOf(string team, int round) => _votes.GetValueOrDefault((round, team));

    // ---- Moves -----------------------------------------------------------------------------------------------

    private MoveProblem ProblemOf(Move move)
    {
        if (move.At < _startedAt || !_teams.TryGetValue(move.Team, out var team))
        {
            return MoveProblem.NotStarted;
        }

        if (move is CorrectMove correct)
        {
            return _settings.Map.Get(correct.RegionId) is null || !_teams.ContainsKey(correct.Target) ? MoveProblem.UnknownRegion : MoveProblem.None;
        }

        if (Winner is not null || move.At >= _end)
        {
            return MoveProblem.GameOver;
        }

        var isNight = _settings.Clock.At(move.At) is not null;
        if (move is ArriveMove)
        {
            return !isNight ? MoveProblem.VoteClosed : team.RestsUntil > move.At ? MoveProblem.TeammateWasFirst : MoveProblem.None;
        }

        // The last ride of the day may end after dark; cards already won are taken and votes given at any hour.
        if (move is not (EnterMove or PickMove or DiscardMove or ChooseMove or VoteMove) && (isNight || team.RestsUntil > move.At))
        {
            return MoveProblem.Night;
        }

        return move switch
        {
            EnterMove m => _settings.Map.Get(m.RegionId) is null ? MoveProblem.UnknownRegion
                : m.RegionId == team.RegionId ? (team.IsOutside ? MoveProblem.None : MoveProblem.AlreadyHere)
                : !team.IsHereOpen || team.IsOutside || CompanionOf(move.Team) is not null ? MoveProblem.Locked
                : MoveProblem.None,
            ResultMove m => ProblemOf(m, team),
            PickMove m => _draws.FirstOrDefault(d => d.Id == m.DrawId && d.Team == m.Team) is not { } draw || m.Round > draw.Taken || m.Index < 0 || m.Index >= draw.Count ? MoveProblem.NoSuchCard
                : m.Round < draw.Taken ? MoveProblem.TeammateWasFirst
                : m.Index is not null && team.Hand.Count >= RallyDeck.HandLimit ? MoveProblem.HandFull
                : MoveProblem.None,
            DiscardMove m => team.Hand.Contains(m.Card) ? MoveProblem.None : MoveProblem.NoSuchCard,
            PlayMove m => ProblemOf(m, team),
            ChooseMove m => _effects.FirstOrDefault(e => e.PlayId == m.PlayId) is not { Choice: { } choice } effect || effect.ChoiceOf != m.Team ? MoveProblem.TeammateWasFirst
                : !choice.Contains(m.Value) || (effect.Card.Kind == CardKind.ChosenBag && !_teams[Teams.Rival(m.Team)].Hand.Contains(m.Value)) ? MoveProblem.NoSuchCard
                : MoveProblem.None,
            AlightMove => team.IsOnExpress(move.At) ? MoveProblem.None : MoveProblem.TeammateWasFirst,
            VoteMove m => ExchangeAt(move.At)?.Number != m.Round || m.Challenges.Count > 3 ? MoveProblem.VoteClosed
                : HasVoted(m.Team, m.Round) ? MoveProblem.TeammateWasFirst : MoveProblem.None,
            FinishMove => team.RegionId != _settings.Finish?.RegionId ? MoveProblem.NotAtFinish
                : team.IsOutside ? MoveProblem.Outside
                : !team.IsHereOpen ? MoveProblem.Locked : MoveProblem.None,
            _ => MoveProblem.None,
        };
    }

    private MoveProblem ProblemOf(ResultMove move, TeamStatus team)
    {
        if (team.IsOutside)
        {
            return MoveProblem.Outside;
        }

        if (move.RegionId != team.RegionId)
        {
            return MoveProblem.WrongRegion;
        }

        if (team.Waits.TryGetValue(move.ChallengeId, out var until) && until > move.At)
        {
            return MoveProblem.MustWait;
        }

        if (team.Repeats.Contains(move.ChallengeId))
        {
            return MoveProblem.None;
        }

        var isOnBoard = _slots.Contains(move.ChallengeId);
        if (isOnBoard && _effects.Any(e => !e.IsOver && e.Card.Kind == CardKind.ClosedTrack && e.Against == move.Team && e.ChallengeId == move.ChallengeId))
        {
            return MoveProblem.ClosedByRival;
        }

        return isOnBoard || (move.Success && _left.TryGetValue(move.ChallengeId, out var left) && _settings.Clock.Add(left, _settings.Grace) >= move.At)
            ? MoveProblem.None : MoveProblem.NotOnBoard;
    }

    private MoveProblem ProblemOf(PlayMove move, TeamStatus team)
    {
        if (!team.Hand.Contains(move.Card) || RallyDeck.Find(move.CardId) is not { } card || (_shown.TryGetValue(move.Card, out var known) && known != move.CardId))
        {
            return MoveProblem.NoSuchCard;
        }

        var rival = _teams[Teams.Rival(move.Team)];
        if (card.NeedsRegion && (move.RegionId is null || _settings.Map.Get(move.RegionId) is null))
        {
            return MoveProblem.UnknownRegion;
        }

        switch (card.Kind)
        {
            case CardKind.Express or CardKind.ExpressFrom:
                return team.IsOnExpress(move.At) ? MoveProblem.AlreadyActive
                    : _effects.Any(e => !e.IsOver && e.Card.Kind == CardKind.DelayedExpress && e.Against == move.Team && e.RegionId == team.RegionId) ? MoveProblem.ExpressDelayed
                    : Meets(move.Team, card.Condition, team.RegionId) ? MoveProblem.None : MoveProblem.Condition;
            case CardKind.Pass:
                return team.IsOutside ? MoveProblem.Outside
                    : team.IsHereOpen ? MoveProblem.AlreadyOpen
                    : Meets(move.Team, card.Condition, team.RegionId) ? MoveProblem.None : MoveProblem.Condition;
            case CardKind.Multiplier:
                return team.Multiplier is not null ? MoveProblem.AlreadyActive
                    : Meets(move.Team, card.Condition, team.RegionId) ? MoveProblem.None : MoveProblem.Condition;
            case CardKind.Return:
                return Returnable(move.Team, move.At) is null ? MoveProblem.NothingToReturn : MoveProblem.None;
            case CardKind.SwappedBag or CardKind.ChosenBag or CardKind.LostBag:
                return rival.Hand.Count == 0 ? MoveProblem.RivalHasNoCards : MoveProblem.None;
            case CardKind.LeakyRoof or CardKind.DivertedCargo:
                return rival.RegionId == move.RegionId ? MoveProblem.RivalIsThere : MoveProblem.None;
            case CardKind.ClosedTrack:
                return _effects.Any(e => !e.IsOver && e.Card.Kind == CardKind.ClosedTrack && e.ChallengeId == _slots[NewestSlot]) ? MoveProblem.AlreadyActive : MoveProblem.None;
            default:
                return MoveProblem.None;
        }
    }

    private void Apply(Move move)
    {
        var team = _teams[move.Team];
        switch (move)
        {
            case EnterMove m when m.RegionId == team.RegionId:
                team.IsOutside = false;
                Tell(move, FactKind.CameBack, m.RegionId);
                break;

            case EnterMove m:
                MoveTo(move.Team, m.RegionId, move.At, m.Point);
                _facts.Add(new Fact($"{move.Id:N}:{FactKind.Entered}", move.At, move.Team, FactKind.Entered, m.RegionId, IsManual: !m.HasGps));
                break;

            case ResultMove { Success: false } m:
                var failed = _settings.ChallengeOf(m.ChallengeId);
                team.Waits[m.ChallengeId] = failed?.Retry switch
                {
                    RetryRule.Never => DateTimeOffset.MaxValue,
                    RetryRule.NextDay => _settings.Clock.Next(move.At)?.End ?? DateTimeOffset.MaxValue,
                    _ => failed is not null && _settings.RetryAfter(failed) is { } wait ? _settings.Clock.Add(move.At, wait) : move.At,
                };
                Tell(move, FactKind.Failed, m.RegionId, m.ChallengeId);
                break;

            case ResultMove m:
                Succeed(m, team);
                break;

            case PickMove m:
                var index = _draws.FindIndex(d => d.Id == m.DrawId);
                _draws[index] = _draws[index] with { Taken = m.Round + 1 };
                if (m.Index is { } picked)
                {
                    team.Hand.Add(new CardKey(m.DrawId, m.Round, picked).ToString());
                }

                Tell(move, m.Index is null ? FactKind.PickedNone : FactKind.Picked, count: _draws[index].Count);
                break;

            case DiscardMove m:
                team.Hand.Remove(m.Card);
                Tell(move, FactKind.Discarded);
                break;

            case PlayMove m:
                Play(m, team);
                break;

            case ChooseMove m:
                Choose(m);
                break;

            case AlightMove:
                (team.ExpressUntil, team.ExpressOpen) = (null, false);
                Tell(move, FactKind.Alighted, team.RegionId);
                break;

            case VoteMove m:
                Vote(m);
                break;

            case ArriveMove:
                var night = _settings.Clock.At(move.At)!.Value;
                team.RestsUntil = night.End + (move.At - night.Start);
                Tell(move, FactKind.ArrivedLate, count: (int)Math.Round((move.At - night.Start).TotalMinutes));
                break;

            case FinishMove m:
                Winner = move.Team;
                _end = move.At;
                _facts.Add(new Fact($"{move.Id:N}:{FactKind.Finished}", move.At, move.Team, FactKind.Finished, team.RegionId, IsManual: !m.HasGps));
                break;

            case CorrectMove m:
                var target = _teams[m.Target];
                target.IsOutside = false;
                if (target.RegionId != m.RegionId)
                {
                    MoveTo(m.Target, m.RegionId, move.At, null);
                }

                if (!m.Opened)
                {
                    target.Opened.Remove(m.RegionId);
                }
                else
                {
                    target.Opened.TryAdd(m.RegionId, move.At);
                }

                _facts.Add(new Fact($"{move.Id:N}:{FactKind.Corrected}", move.At, m.Target, FactKind.Corrected, m.RegionId, Count: m.Opened ? 1 : 0));
                break;
        }
    }

    private void MoveTo(string name, string regionId, DateTimeOffset at, Core.Geography.GeoPoint? point)
    {
        var team = _teams[name];
        foreach (var companion in _effects.Where(e => !e.IsOver && e.Card.Kind == CardKind.Companion && e.From == name && e.RegionId == team.RegionId))
        {
            companion.IsOver = true;
        }

        (team.RegionId, team.EnteredAt) = (regionId, at);
        team.Path.Add(new Visit(regionId, at, point));
        foreach (var roof in _effects.Where(e => !e.IsOver && e.Card.Kind == CardKind.LeakyRoof && e.Against == name))
        {
            roof.NextCoin = roof.RegionId == regionId ? _settings.Clock.Add(at, CoinEvery) : null;
        }
    }

    /// <summary>The rival who sits in the same region with the card that holds the team there.</summary>
    private Effect? CompanionOf(string team) => _effects.FirstOrDefault(e =>
        !e.IsOver && e.Card.Kind == CardKind.Companion && e.Against == team && e.RegionId == _teams[team].RegionId && _teams[e.From].RegionId == e.RegionId && !_teams[e.From].IsOutside);

    public bool IsHeldByCompanion(string team) => CompanionOf(team) is not null;

    private void Succeed(ResultMove move, TeamStatus team)
    {
        var challenge = _settings.ChallengeOf(move.ChallengeId);
        var isRepeat = team.Repeats.Remove(move.ChallengeId);
        var slot = Array.IndexOf(_slots, move.ChallengeId);
        var isFirst = isRepeat || slot >= 0;
        var wasOpen = team.IsHereOpen;
        team.Challenges++;
        team.Waits.Remove(move.ChallengeId);
        Tell(move, isFirst ? FactKind.Done : FactKind.DoneSecond, move.RegionId, move.ChallengeId, count: challenge?.Cards ?? 1);
        if (slot >= 0 && !isRepeat)
        {
            Replace(slot, move.At);
            Tell(move, FactKind.NewChallenge, challengeId: _slots[slot]);
        }

        Open(move, move.Team, move.RegionId);
        if (isFirst || challenge?.RewardsBoth == true)
        {
            var times = 1;
            if (team.Multiplier is { } multiplier && multiplier.RegionId == move.RegionId)
            {
                times = multiplier.Times;
                team.Multiplier = null;
            }

            var diverted = _effects.FirstOrDefault(e => !e.IsOver && e.Card.Kind == CardKind.DivertedCargo && e.Against == move.Team && e.RegionId == move.RegionId);
            Reward(diverted?.From ?? move.Team, move, challenge?.Cards ?? 1, times);
            if (!wasOpen && _effects.FirstOrDefault(e => !e.IsOver && e.Card.Kind == CardKind.SharedCoach && e.Against == move.Team) is { } shared)
            {
                shared.IsOver = true;
                Open(move, shared.From, move.RegionId);
                if (diverted?.From != shared.From)
                {
                    Reward(shared.From, move, challenge?.Cards ?? 1, 1);
                }
            }
        }

        if (_effects.FirstOrDefault(e => !e.IsOver && e.Card.Kind == CardKind.Trainee && e.Against == move.Team) is { } trainee)
        {
            trainee.IsOver = true;
            _teams[trainee.From].Repeats.Add(move.ChallengeId);
        }
    }

    private void Reward(string team, ResultMove move, int count, int times) =>
        _draws.Add(new RewardDraw($"{team}/{move.Id:N}", team, move.ChallengeId, count, times, 0, move.At));

    private void Open(Move move, string team, string regionId)
    {
        if (_teams[team].Opened.TryAdd(regionId, move.At))
        {
            _facts.Add(new Fact($"{move.Id:N}:{FactKind.Opened}:{team}", move.At, team, FactKind.Opened, regionId));
        }
    }

    private void Play(PlayMove move, TeamStatus team)
    {
        var card = RallyDeck.Find(move.CardId)!;
        team.Hand.Remove(move.Card);
        _shown[move.Card] = move.CardId;
        Tell(move, FactKind.Played, move.RegionId ?? team.RegionId, cardId: card.Id);
        switch (card.Kind)
        {
            case CardKind.Express:
                team.ExpressUntil = _settings.Clock.Add(move.At, TimeSpan.FromMinutes(_settings.ExpressMinutes[card.Length - 1]));
                return;
            case CardKind.ExpressFrom:
                team.ExpressOpen = true;
                return;
            case CardKind.Pass:
                team.Passes++;
                Open(move, move.Team, team.RegionId);

                // "The next region the rival opens" counts with a pass too, only there is no reward to share.
                if (_effects.FirstOrDefault(e => !e.IsOver && e.Card.Kind == CardKind.SharedCoach && e.Against == move.Team) is { } shared)
                {
                    shared.IsOver = true;
                    Open(move, shared.From, team.RegionId);
                }

                return;
            case CardKind.Multiplier:
                team.Multiplier = (team.RegionId, card.Length);
                return;
            case CardKind.Return:
                SendBack(move, Returnable(move.Team, move.At)!);
                return;
        }

        var effect = new Effect
        {
            PlayId = move.Id,
            Card = card,
            From = move.Team,
            At = move.At,
            RegionId = card.NeedsRegion ? move.RegionId : card.Kind == CardKind.TicketCheck ? team.RegionId : null,
            ChallengeId = card.Kind == CardKind.ClosedTrack ? _slots[NewestSlot] : null,
            Note = move.Note,
            Until = card.Kind == CardKind.Reservation ? move.Until ?? move.At.AddMinutes(30) : null,
            Photo = move.Photo,
        };
        _effects.Add(effect);
        Work(move, effect, move.Id);
    }

    /// <summary>What the card does at once.</summary>
    private void Work(Move move, Effect effect, Guid coin)
    {
        var (own, rival) = (_teams[effect.From], _teams[effect.Against]);
        switch (effect.Card.Kind)
        {
            case CardKind.Timetable:
                var before = Slots;
                foreach (var gone in before)
                {
                    Leave(gone, move.At);
                }

                Array.Clear(_slots);
                for (var i = 0; i < _slots.Length; i++)
                {
                    Fill(i, before);
                }

                (effect.Choice, effect.ChoiceOf, effect.IsOver) = (before, effect.Against, true);
                Tell(move, FactKind.NewTimetable, count: _slots.Length);
                break;

            case CardKind.SwitchTrack:
                (effect.Choice, effect.ChoiceOf, effect.IsOver) = (Upcoming(5), effect.From, true);
                break;

            case CardKind.SwappedBag:
            case CardKind.LostBag:
                if (rival.Hand.Count > 0)
                {
                    var taken = rival.Hand[RallyDeck.RandomFor($"{coin:N}").Next(rival.Hand.Count)];
                    Take(effect, rival, effect.Card.Kind == CardKind.SwappedBag ? own : null, taken);
                    _facts.Add(new Fact($"{move.Id:N}:taken", move.At, effect.Against, effect.Card.Kind == CardKind.SwappedBag ? FactKind.CardsTaken : FactKind.CardLost, Count: 1));
                }

                effect.IsOver = true;
                break;

            case CardKind.ChosenBag:
                effect.IsOver = true;
                if (rival.Hand.Count > 0)
                {
                    (effect.Choice, effect.ChoiceOf) = ([.. rival.Hand], effect.From);
                }

                break;

            case CardKind.TicketCheck:
                var count = rival.Hand.Count;
                foreach (var key in rival.Hand.ToList())
                {
                    Take(effect, rival, own, key);
                }

                if (count > 0)
                {
                    _facts.Add(new Fact($"{move.Id:N}:taken", move.At, effect.Against, FactKind.CardsTaken, Count: count));
                }

                Open(move, effect.From, own.RegionId);
                effect.IsOver = true;
                break;

            case CardKind.LeakyRoof:
                effect.NextCoin = rival.RegionId == effect.RegionId ? _settings.Clock.Add(move.At, CoinEvery) : null;
                break;
        }
    }

    private static void Take(Effect effect, TeamStatus from, TeamStatus? to, string key)
    {
        from.Hand.Remove(key);
        to?.Hand.Add(key);
        effect.Cards.Add(key);
    }

    /// <summary>What was taken goes back, and the same happens to the one who played the card.</summary>
    private void SendBack(PlayMove move, Effect effect)
    {
        effect.WasReturned = true;
        var (sender, victim) = (_teams[effect.From], _teams[effect.Against]);
        foreach (var key in effect.Cards)
        {
            // A card played meanwhile is gone.
            if (sender.Hand.Remove(key) || effect.Card.Kind == CardKind.LostBag)
            {
                victim.Hand.Add(key);
            }
        }

        if (effect.Card.Kind == CardKind.TicketCheck && sender.RegionId == effect.RegionId && sender.Opened.GetValueOrDefault(effect.RegionId!) == effect.At)
        {
            sender.Opened.Remove(effect.RegionId!);
        }

        effect.Cards.Clear();
        (effect.Choice, effect.ChoiceOf) = (null, null);
        effect.From = move.Team;
        Tell(move, FactKind.SentBack, cardId: effect.Card.Id);
        if (effect.Card.Kind != CardKind.Timetable)
        {
            Work(move, effect, move.Id);
        }
    }

    private void Choose(ChooseMove move)
    {
        var effect = _effects.First(e => e.PlayId == move.PlayId);
        (effect.Choice, effect.ChoiceOf) = (null, null);
        switch (effect.Card.Kind)
        {
            case CardKind.ChosenBag:
                Take(effect, _teams[effect.Against], _teams[effect.From], move.Value);
                _facts.Add(new Fact($"{move.Id:N}:taken", move.At, effect.Against, FactKind.CardsTaken, Count: 1));
                break;

            case CardKind.SwitchTrack when _queue.Remove(move.Value):
                Leave(_slots[NewestSlot]!, move.At, isDone: false);
                _slots[NewestSlot] = move.Value;
                Tell(move, FactKind.NewChallenge, challengeId: move.Value);
                break;

            case CardKind.Timetable when _queue.Remove(move.Value):
                var row = Array.FindLastIndex(_slots, s => Keeps(Array.IndexOf(_slots, s), move.Value));
                row = row >= 0 ? row : _slots.Length - 1;
                Leave(_slots[row]!, move.At, isDone: false);
                _slots[row] = move.Value;
                _left.Remove(move.Value);
                NewestSlot = row;
                Tell(move, FactKind.ChallengeKept, challengeId: move.Value);
                break;
        }
    }

    private void Vote(VoteMove move)
    {
        _votes[(move.Round, move.Team)] = move.Challenges;
        Tell(move, FactKind.Voted);
        if (!_votes.TryGetValue((move.Round, Teams.Rival(move.Team)), out var others))
        {
            return;
        }

        var gone = move.Challenges.Intersect(others).Where(c => _slots.Contains(c)).ToList();
        foreach (var challenge in gone)
        {
            Replace(Array.IndexOf(_slots, challenge), move.At);
        }

        Tell(move, FactKind.Exchanged, count: gone.Count);
    }

    // ---- Challenges on the board -----------------------------------------------------------------------------

    private void Replace(int slot, DateTimeOffset at)
    {
        var old = _slots[slot]!;
        Leave(old, at);
        _slots[slot] = null;
        Fill(slot, [old]);
    }

    /// <summary>A challenge that left the board comes again after all the others.</summary>
    private void Leave(string challenge, DateTimeOffset at, bool isDone = true)
    {
        _queue.Add(challenge);
        if (isDone)
        {
            _left[challenge] = at;
        }

        foreach (var closed in _effects.Where(e => e.Card.Kind == CardKind.ClosedTrack && e.ChallengeId == challenge))
        {
            closed.IsOver = true;
        }
    }

    /// <summary>The next challenge in the order, or the next that can be done anywhere when the board needs one.</summary>
    private void Fill(int slot, IReadOnlyCollection<string>? except = null)
    {
        var anywhere = _slots.Count(s => s is not null && _settings.ChallengeOf(s)?.Anywhere == true);
        var emptyAfter = _slots.Where((s, i) => i != slot && s is null).Count();
        var mustBeAnywhere = anywhere + emptyAfter < RallyChallenges.LeastAnywhere;
        var at = _queue.FindIndex(c => except?.Contains(c) != true && (!mustBeAnywhere || _settings.ChallengeOf(c)?.Anywhere == true));
        at = at >= 0 ? at : 0;
        if (_queue.Count > 0)
        {
            _slots[slot] = _queue[at];
            _left.Remove(_queue[at]);
            _queue.RemoveAt(at);
            NewestSlot = slot;
        }
    }

    // ---- What happens by itself ------------------------------------------------------------------------------

    /// <summary>Coins under the leaky roof and departures of reserved trains.</summary>
    private void AdvanceTo(DateTimeOffset at)
    {
        var until = at < _end ? at : _end;
        while (_effects.Where(e => !e.IsOver && e.NextCoin <= until).MinBy(e => e.NextCoin) is { } roof)
        {
            var when = roof.NextCoin!.Value;
            var victim = _teams[roof.Against];
            var random = RallyDeck.RandomFor($"{roof.PlayId:N}/{++roof.Coins}");
            var isLost = random.Next(2) == 0 && victim.Hand.Count > 0;
            if (isLost)
            {
                victim.Hand.RemoveAt(random.Next(victim.Hand.Count));
            }

            _facts.Add(new Fact($"{roof.PlayId:N}:coin:{roof.Coins}", when, roof.Against, isLost ? FactKind.CardLost : FactKind.CardKept, roof.RegionId, CardId: roof.Card.Id, Count: 1));
            roof.NextCoin = _settings.Clock.Add(when, CoinEvery);
        }

        foreach (var reserved in _effects.Where(e => e.Card.Kind == CardKind.Reservation && e.Until <= at))
        {
            reserved.IsOver = true;
        }
    }

    private void Tell(Move move, FactKind kind, string? regionId = null, string? challengeId = null, string? cardId = null, int count = 0) =>
        _facts.Add(new Fact($"{move.Id:N}:{kind}", move.At, move.Team, kind, regionId, challengeId, cardId, count));
}
