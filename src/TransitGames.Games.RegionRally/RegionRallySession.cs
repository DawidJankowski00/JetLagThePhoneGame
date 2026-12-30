using TransitGames.Core.Events;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Core.Sessions;
using TransitGames.Core.Sync;
using TransitGames.Games.RegionRally.Challenges;
using TransitGames.Games.RegionRally.Resources;

namespace TransitGames.Games.RegionRally;

public enum RallyPhase
{
    Setup,
    Playing,
    Night,
    Over,
}

/// <summary>The secret of a team; when two phones made one at once, the earlier counts.</summary>
public sealed record TeamSecret(Guid Value, DateTimeOffset At);

/// <summary>A picture for the rivals with four answers, one of them right.</summary>
public sealed record RallyQuestion(Guid Id, string Team, string ChallengeId, DateTimeOffset At, MediaRef Photo, List<string> Options, int Right)
{
    /// <summary>What the rivals answered; null = nothing yet.</summary>
    public int? Answer { get; init; }
}

public sealed class RegionRallyState
{
    public DateTimeOffset? StartedAt { get; set; }

    public List<Move> Moves { get; set; } = [];

    /// <summary>Only on phones of the own team.</summary>
    public TeamSecret? Secret { get; set; }

    /// <summary>Card key → card, said by the phone of its former owner.</summary>
    public Dictionary<string, string> Revealed { get; set; } = [];

    public List<RallyQuestion> Questions { get; set; } = [];

    /// <summary>Only on this phone: challenge → how far its tool has got.</summary>
    public Dictionary<string, string> Tools { get; set; } = [];
}

/// <summary>A game as this phone knows it: the moves received so far and the board computed from them.</summary>
public sealed class RegionRallySession : GameSessionBase<RegionRallySettings, RegionRallyState>
{
    private static readonly DateTimeOffset NotStarted = new(9000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly EventTimeline<Move> _timeline;
    private readonly Lock _gate = new();
    private Board? _board;
    private DateTimeOffset _now;

    public RegionRallySession(Guid id, RegionRallySettings settings, string role)
        : base(id, RegionRallyModule.GameId, settings, role) => _timeline = new EventTimeline<Move>(State.Moves);

    public RegionRallySession(GameSessionSnapshot snapshot, RegionRallySettings settings)
        : base(snapshot, settings)
    {
        _timeline = new EventTimeline<Move>(State.Moves);
        _now = State.Moves.Count > 0 ? State.Moves[^1].At : State.StartedAt ?? default;
    }

    /// <summary>Something happened that was not known before, in the order of the game.</summary>
    public event EventHandler<IReadOnlyList<Fact>>? Happened;

    /// <summary>A question of the rivals came, or an answer to an own one.</summary>
    public event EventHandler<RallyQuestion>? Asked;

    public string LocalTeam => LocalRoleId;

    public string RivalTeam => Teams.Rival(LocalRoleId);

    public bool IsStarted => State.StartedAt is not null;

    public DateTimeOffset? StartedAt => State.StartedAt;

    public bool HasSecret => State.Secret is not null;

    public IReadOnlyList<RallyQuestion> Questions => State.Questions;

    /// <summary>Replaced as a whole and never changed, so the screen can read it while messages arrive.</summary>
    public Board Board
    {
        get
        {
            lock (_gate)
            {
                return _board ??= ComputeBoard();
            }
        }
    }

    public string NameOf(string? regionId) => regionId is null ? string.Empty : Settings.Map.Get(regionId)?.Name ?? regionId;

    public RallyChallenge? ChallengeOf(string id) => Settings.ChallengeOf(id);

    public RallyPhase Phase(DateTimeOffset now) =>
        !IsStarted ? RallyPhase.Setup
        : now >= Board.EndsAt || Status == SessionStatus.Finished ? RallyPhase.Over
        : Settings.Clock.At(now) is not null || Board.Of(LocalTeam).RestsUntil > now ? RallyPhase.Night
        : RallyPhase.Playing;

    public DateTimeOffset? NightEndsAt(DateTimeOffset now) =>
        Board.Of(LocalTeam).RestsUntil is { } rest && rest > now ? rest : Settings.Clock.At(now)?.End;

    /// <summary>Positions are shown to the rival only while the game is on.</summary>
    public bool SharesLocation(DateTimeOffset now) => Phase(now) == RallyPhase.Playing;

    /// <summary>What is behind a card key, if this phone may know it.</summary>
    public RallyCard? CardOf(string key)
    {
        if (Board.Shown(key) is { } shown)
        {
            return RallyDeck.Find(shown);
        }

        return CardKey.Parse(key) is { } parsed && parsed.DrawnBy == LocalTeam && Conveyor(parsed.DrawId, parsed.Round) is { } drawn && parsed.Index < drawn.Count
            ? drawn[parsed.Index]
            : RallyDeck.Find(State.Revealed.GetValueOrDefault(key));
    }

    /// <summary>The cards of a round of an own draw; null when they are the rival's or the secret has not arrived.</summary>
    public IReadOnlyList<RallyCard>? Conveyor(string drawId, int round) =>
        State.Secret is { } secret && Board.DrawOf(drawId) is { } draw && draw.Team == LocalTeam
            ? [.. RallyDeck.Draw(secret.Value, drawId, round, draw.Count).Select(id => RallyDeck.Find(id)!)]
            : null;

    /// <summary>What this phone has to tell the rival about cards that changed hands.</summary>
    public Dictionary<string, string> Owed() => Board.OwedTo(RivalTeam)
        .Where(k => !State.Revealed.ContainsKey(k))
        .Select(k => (Key: k, Card: CardOf(k)))
        .Where(x => x.Card is not null)
        .ToDictionary(x => x.Key, x => x.Card!.Id);

    public string? ToolProgress(string challengeId) => State.Tools.GetValueOrDefault(challengeId);

    public void SaveToolProgress(string challengeId, string progress) => Mutate(s => s.Tools[challengeId] = progress);

    // ---- Own moves -------------------------------------------------------------------------------------------

    /// <summary>
    /// The time of a move made now. An answer to something must not stand before it, also when the clock was just corrected or
    /// the rival's phone runs a little ahead.
    /// </summary>
    public DateTimeOffset NextAt(DateTimeOffset now) =>
        State.Moves.Count > 0 && State.Moves[^1].At is var last && last >= now && last - now < TimeSpan.FromMinutes(1) ? last.AddMilliseconds(1) : now;

    public EnterMove CreateEnter(string regionId, DateTimeOffset at, bool hasGps, GeoPoint? point) => new(regionId, hasGps, point) { Id = Guid.NewGuid(), At = at, Team = LocalTeam };

    public ResultMove CreateResult(string challengeId, bool success, DateTimeOffset at) =>
        new(challengeId, Board.Of(LocalTeam).RegionId, success) { Id = Guid.NewGuid(), At = at, Team = LocalTeam };

    public PlayMove CreatePlay(string key, string cardId, DateTimeOffset at, string? regionId = null, string? note = null, DateTimeOffset? until = null, MediaRef? photo = null) =>
        new(key, cardId, regionId, note, until, photo) { Id = Guid.NewGuid(), At = at, Team = LocalTeam };

    // ---- Messages --------------------------------------------------------------------------------------------

    public void ApplyStart(DateTimeOffset at)
    {
        if (IsStarted)
        {
            return;
        }

        // The board first: the screen asks for it as soon as the game counts as started.
        State.StartedAt = at;
        Recompute(at);
        Raise(GameEvent.Create(Id, at, RallyEventTypes.Started, RallyStrings.EventStarted));
        NotifyChanged();
    }

    public void ApplySecret(TeamSecret secret)
    {
        if (State.Secret is not { } known || secret.At < known.At || (secret.At == known.At && secret.Value.CompareTo(known.Value) < 0))
        {
            Mutate(s => s.Secret = secret);
        }
    }

    public void ApplyReveal(IReadOnlyDictionary<string, string> cards, string from) => Mutate(s =>
    {
        // Only the team that drew a card knows it.
        foreach (var (key, card) in cards.Where(c => CardKey.Parse(c.Key)?.DrawnBy == from))
        {
            s.Revealed.TryAdd(key, card);
        }
    });

    public void ApplyQuestion(RallyQuestion question)
    {
        if (State.Questions.All(q => q.Id != question.Id))
        {
            Mutate(s => s.Questions.Add(question with { Answer = null }));
            Raise(GameEvent.Create(Id, question.At, RallyEventTypes.Question, RallyStrings.EventQuestion, ChallengeOf(question.ChallengeId)?.LocalizedTitle, actorRoleId: question.Team));
            Asked?.Invoke(this, question);
        }
    }

    public void ApplyAnswer(Guid questionId, int answer, string from)
    {
        var index = State.Questions.FindIndex(q => q.Id == questionId);
        if (index >= 0 && State.Questions[index] is { Answer: null } question && question.Team != from)
        {
            Mutate(s => s.Questions[index] = question with { Answer = answer });
            Asked?.Invoke(this, State.Questions[index]);
        }
    }

    /// <summary>Puts the move in its place in time and computes the game again.</summary>
    public void Apply(Move move)
    {
        var before = Board;
        if (!_timeline.Add(move))
        {
            return;
        }

        Announce(before, Recompute(move.At > _now ? move.At : _now), move.At);
        NotifyChanged();
    }

    /// <summary>Some things happen without a move: a coin under the leaky roof, the departure of a reserved train.</summary>
    public void Tick(DateTimeOffset now)
    {
        if (!IsStarted || Board.NextByItself is not { } next || next > now)
        {
            return;
        }

        var before = Board;
        Announce(before, Recompute(now), now);
        NotifyChanged();
    }

    /// <summary>A warning of this phone before a border that may not be crossed yet.</summary>
    public void WarnOfBorder(string title, string detail, DateTimeOffset at) =>
        Raise(GameEvent.Create(Id, at, RallyEventTypes.Border, title, detail, actorRoleId: LocalTeam));

    private void Announce(Board before, Board after, DateTimeOffset at)
    {
        var known = before.Facts.Select(f => f.Id).ToHashSet();
        var news = after.Facts.Where(f => !known.Contains(f.Id)).ToList();
        foreach (var fact in news)
        {
            if (RallyTexts.EventFor(this, fact) is { } entry)
            {
                Raise(entry);
            }
        }

        var wasApplied = before.Log.Where(o => o.IsApplied && o.Move.Team == LocalTeam).Select(o => o.Move.Id).ToHashSet();
        foreach (var undone in after.Log.Where(o => !o.IsApplied && wasApplied.Contains(o.Move.Id)))
        {
            Raise(GameEvent.Create(Id, at, RallyEventTypes.Undone, RallyStrings.Undone, RallyTexts.Problem(undone.Problem), actorRoleId: LocalTeam));
        }

        if (news.Count > 0)
        {
            Happened?.Invoke(this, news);
        }
    }

    private Board Recompute(DateTimeOffset now)
    {
        lock (_gate)
        {
            _now = now > _now ? now : _now;
            return _board = ComputeBoard();
        }
    }

    private Board ComputeBoard() => new(Settings, State.StartedAt ?? NotStarted, State.Moves, _now);
}
