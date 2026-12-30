using TransitGames.Core.Events;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Core.Sessions;
using TransitGames.Core.Stations;
using TransitGames.Games.HideAndSeek.Curses;
using TransitGames.Games.HideAndSeek.Players;
using TransitGames.Games.HideAndSeek.Questions;
using TransitGames.Games.HideAndSeek.Resources;
using TransitGames.Games.HideAndSeek.Sync;

namespace TransitGames.Games.HideAndSeek;

/// <summary>Why a question cannot be asked now.</summary>
public enum AskBlock
{
    None,
    NotSeeker,

    /// <summary>The hider is still travelling or moving, or it is night, or the game is over.</summary>
    WrongPhase,

    /// <summary>Every question can be asked once per round.</summary>
    AlreadyAsked,

    /// <summary>A task of a curse must be done first.</summary>
    Task,

    /// <summary>A curse forbids questions (or this category) for a time.</summary>
    Cursed,

    /// <summary>The category rests after its last question.</summary>
    Cooldown,

    /// <summary>Only some categories until a radar hits (<see cref="CurseEffect.OnlyUntilHit"/>).</summary>
    Search,
}

public sealed record AskStatus(AskBlock Block, DateTimeOffset? Until = null)
{
    public bool IsAllowed => Block == AskBlock.None;
}

public enum RollBlock
{
    None,
    NotHider,
    WrongPhase,

    /// <summary>The best roll moves the hider, which would make an open question pointless.</summary>
    OpenQuestion,
    NotEnoughCoins,
}

/// <summary>
/// A game of Hide and Seek: one player hides, the others seek together by buying questions. The price goes to the
/// hider, who buys dice that slow the seekers down (in the expert mode the hider draws cards instead). When the hider is found, the next player hides from there. The
/// longest single hiding run wins.
/// <para>
/// The state is the same on every device: it only changes through sync messages (own ones are echoed), applied
/// idempotently. Where the hider is stays on the hider's phone (<see cref="LocalNotes"/>); only answers leave it.
/// </para>
/// </summary>
public sealed partial class HideAndSeekSession : GameSessionBase<HideAndSeekSettings, HideAndSeekState>
{
    public HideAndSeekSession(Guid id, HideAndSeekSettings settings, string localRoleId)
        : base(id, HideAndSeekModule.GameId, settings, localRoleId)
    {
    }

    public HideAndSeekSession(GameSessionSnapshot snapshot, HideAndSeekSettings settings)
        : base(snapshot, settings)
    {
    }

    public GameResult? LegacyResult => State.LegacyResult;

    public Guid LocalPlayerId => LocalDeviceId ?? Guid.Empty;

    public IReadOnlyList<GamePlayer> Players => State.Players;

    public bool IsStarted => State.StartedAt is not null;

    /// <summary>After the start only the players of the start take part; others watch.</summary>
    public bool IsLocalPlayerInGame => !IsStarted || FindPlayer(LocalPlayerId) is not null;

    public IReadOnlyList<HidingRound> Rounds => State.Rounds;

    public HidingRound? CurrentRound => State.Rounds.Count > 0 ? State.Rounds[^1] : null;

    public GamePlayer? Hider => CurrentRound is { } round ? FindPlayer(round.HiderId) : null;

    public bool IsHider => CurrentRound is { } round && round.HiderId == LocalPlayerId;

    public bool IsSeeker => CurrentRound is not null && !IsHider && IsLocalPlayerInGame;

    public Guid NextHiderId => HidingOrder.Next([.. State.Players.Select(p => p.Id)], CurrentRound!.HiderId);

    /// <summary>What only this phone knows (zone, end game, crossed-out stations).</summary>
    public LocalNotes Local => State.Local;

    /// <summary>Questions of the current round, oldest first.</summary>
    public IReadOnlyList<AskedQuestion> Questions => QuestionsOf(CurrentRound?.Index ?? -1);

    public IReadOnlyList<CurseRoll> Rolls => State.Rolls;

    public IReadOnlyList<FindReport> PendingFindReports =>
        CurrentRound is { FoundAt: null } round ? [.. State.FindReports.Where(r => r.Round == round.Index)] : [];

    public GamePlayer? FindPlayer(Guid id) => State.Players.FirstOrDefault(p => p.Id == id);

    public string NameOf(Guid id) => FindPlayer(id)?.Name ?? HideAndSeekStrings.UnknownPlayer;

    public IReadOnlyList<AskedQuestion> QuestionsOf(int round) => [.. State.Questions.Where(q => q.Round == round).OrderBy(q => q.AskedAt)];

    public MenuQuestion? MenuOf(AskedQuestion asked) => Settings.Menu.Find(asked.Spec.QuestionId);

    // ---- Time ------------------------------------------------------------------------------------------------

    public DateTimeOffset? GameEndsAt =>
        State.EndedAt ?? (State.StartedAt is { } start ? Settings.Clock.EndOfGame(start, Settings.GameDuration) : null);

    public DateTimeOffset HidingEndsAt(HidingRound round) => Settings.Clock.Add(round.StartedAt, Settings.HidingTime);

    /// <summary>Until when the hider may move after the best roll (null: not moving).</summary>
    public DateTimeOffset? RelocationEndsAt(DateTimeOffset now) =>
        CurrentRound is { FoundAt: null } round && Relocations(round.Index).LastOrDefault() is { Start: var start, End: var end } && start <= now && now < end ? end : null;

    public HideAndSeekPhase Phase(DateTimeOffset now) =>
        Status == SessionStatus.Finished || State.EndedAt is not null ? HideAndSeekPhase.GameOver
        : CurrentRound is not { } round ? HideAndSeekPhase.Setup
        : now >= GameEndsAt ? HideAndSeekPhase.GameOver
        : Settings.Clock.At(now) is not null ? HideAndSeekPhase.NightBreak
        : now < HidingEndsAt(round) ? HideAndSeekPhase.Hiding
        : RelocationEndsAt(now) is not null ? HideAndSeekPhase.Relocating
        : HideAndSeekPhase.Seeking;

    /// <summary>The seekers' positions go to the hider while the round is on, not at night.</summary>
    public bool SharesLocation(DateTimeOffset now) =>
        IsSeeker && Phase(now) is HideAndSeekPhase.Hiding or HideAndSeekPhase.Seeking or HideAndSeekPhase.Relocating;

    /// <summary>
    /// The hider's score in a round: playing time from the end of the hiding time until the find (or the end of the
    /// game, or now), without moves to another place and without answers that came late.
    /// </summary>
    public TimeSpan HiddenFor(HidingRound round, DateTimeOffset now)
    {
        var end = round.FoundAt ?? Earliest(now, GameEndsAt, FinishedAt);
        var start = HidingEndsAt(round);
        if (end <= start)
        {
            return TimeSpan.Zero;
        }

        var pauses = Relocations(round.Index)
            .Concat(QuestionsOf(round.Index).Select(q => (Start: AnswerDeadline(q), End: q.AnsweredAt ?? end)))
            .Select(p => (p.Start, End: p.End < end ? p.End : end))
            .Where(p => p.Start < p.End)
            .OrderBy(p => p.Start);
        var total = Settings.Clock.Between(start, end);
        var counted = start;
        foreach (var pause in pauses)
        {
            var from = pause.Start > counted ? pause.Start : counted;
            if (pause.End > from)
            {
                total -= Settings.Clock.Between(from, pause.End);
                counted = pause.End;
            }
        }

        return total;
    }

    /// <summary>All runs, the longest first.</summary>
    public IReadOnlyList<HidingRun> Runs(DateTimeOffset now) =>
        [.. State.Rounds
            .Select(r => new HidingRun(FindPlayer(r.HiderId) ?? new GamePlayer(r.HiderId, HideAndSeekStrings.UnknownPlayer), r.Index, ScoreOf(r, now),
                !IsOver(r, now), IsOver(r, now) ? BonusOf(r) : TimeSpan.Zero))
            .OrderByDescending(r => r.Time)
            .ThenBy(r => r.Round)];

    /// <summary>Best run of every player, the longest first; players who have not hidden yet have none.</summary>
    public IReadOnlyList<(GamePlayer Player, HidingRun? Best)> Standings(DateTimeOffset now)
    {
        var runs = Runs(now);
        return [.. State.Players
            .Select(p => (Player: p, Best: runs.FirstOrDefault(r => r.Hider.Id == p.Id)))
            .OrderByDescending(s => s.Best?.Time ?? TimeSpan.MinValue)];
    }

    /// <summary>
    /// The leader, once nobody can beat them any more: neither the player hiding now nor the next one (who first needs
    /// the hiding time) has enough playing time left. Null while the game is open. In the expert mode cards can always
    /// change it, so only the end decides.
    /// </summary>
    public GamePlayer? DecidedWinner(DateTimeOffset now)
    {
        if (CurrentRound is not { FoundAt: null } round || GameEndsAt is not { } end || Phase(now) is HideAndSeekPhase.Setup || Runs(now) is not [var best, ..])
        {
            return null;
        }

        if (now >= end)
        {
            return best.Hider;
        }

        if (IsExpert)
        {
            return null;
        }

        var left = Settings.Clock.Between(now, end);
        var hiderCan = best.Round != round.Index && HiddenFor(round, now) + left > best.Time;
        var nextCan = left - Settings.HidingTime > best.Time;
        return best.Time > TimeSpan.Zero && !hiderCan && !nextCan ? best.Hider : null;
    }

    private IEnumerable<(DateTimeOffset Start, DateTimeOffset End)> Relocations(int round) =>
        State.Rolls.Where(r => r.Round == round && CurseOf(r).Effect == CurseEffect.Relocate)
            .Select(r => (r.At, Settings.Clock.Add(r.At, Settings.RelocationTime)));

    private static DateTimeOffset Earliest(DateTimeOffset first, params DateTimeOffset?[] others) =>
        others.OfType<DateTimeOffset>().Append(first).Min();

    // ---- Coins -----------------------------------------------------------------------------------------------

    /// <summary>Coins of the hider of a round: everybody starts at zero.</summary>
    public int Coins(int round) =>
        QuestionsOf(round).Sum(PriceOf) - State.Rolls.Where(r => r.Round == round).Sum(r => r.Dice.Count * Settings.DiePrice);

    /// <summary>What a question paid (double after some curses).</summary>
    public int PriceOf(AskedQuestion asked)
    {
        if (MenuOf(asked) is not { } question)
        {
            return 0;
        }

        return Settings.Menu.Prices.GetValueOrDefault(question.Category) * (IsDoubled(asked) ? 2 : 1);
    }

    /// <summary>Every such curse covers the next few questions after it.</summary>
    private bool IsDoubled(AskedQuestion asked) => State.Rolls
        .Where(r => r.Round == asked.Round && r.At <= asked.AskedAt && CurseOf(r) is { Effect: CurseEffect.DoublePay })
        .Any(r => QuestionsOf(asked.Round).Where(q => q.AskedAt >= r.At).Take(CurseOf(r).Count).Any(q => q.Id == asked.Id));

    // ---- Questions -------------------------------------------------------------------------------------------

    public DateTimeOffset AnswerDeadline(AskedQuestion asked) =>
        Settings.Clock.Add(asked.AskedAt, MenuOf(asked) is { } question ? Settings.TimeToAnswer(question) : Settings.AnswerTime);

    /// <summary>The open question whose time runs out first.</summary>
    public AskedQuestion? MostUrgentQuestion => Questions.Where(q => !q.IsAnswered).MinBy(AnswerDeadline);

    public AskStatus CanAsk(MenuQuestion question, DateTimeOffset now)
    {
        if (!IsSeeker)
        {
            return new(AskBlock.NotSeeker);
        }

        if (Phase(now) != HideAndSeekPhase.Seeking)
        {
            return new(AskBlock.WrongPhase);
        }

        var curses = ActiveCurses(now);
        var search = curses.FirstOrDefault(c => c.Curse.Effect == CurseEffect.OnlyUntilHit)?.Curse;
        if (IsAsked(question) && (search is null || question.Category != QuestionCategory.Radar || Questions.Any(q => !q.IsAnswered && q.Spec.QuestionId == question.Id)))
        {
            return new(AskBlock.AlreadyAsked);
        }

        if (search?.Categories.Contains(question.Category) == false)
        {
            return new(AskBlock.Search);
        }

        if (curses.FirstOrDefault(c => c.Curse.Effect == CurseEffect.TaskBeforeQuestion) is { } task)
        {
            return new(AskBlock.Task, RetryAt(task.Roll, now));
        }

        var ban = curses
            .Where(c => c.Curse.Effect == CurseEffect.NoQuestions || c.Curse.Effect == CurseEffect.NoCategories && c.Curse.Categories.Contains(question.Category))
            .Max(c => c.Until);
        if (ban is not null)
        {
            return new(AskBlock.Cursed, ban);
        }

        return CooldownEndsAt(question.Category, now) is { } until ? new(AskBlock.Cooldown, until) : new(AskBlock.None);
    }

    /// <summary>Asked in this round and not taken away by a card.</summary>
    public bool IsAsked(MenuQuestion question) => Questions.Any(q => q.Spec.QuestionId == question.Id && q.Answer is not { IsWithdrawn: true });

    public DateTimeOffset? CooldownEndsAt(QuestionCategory category, DateTimeOffset now)
    {
        if (category == QuestionCategory.Precise || Questions.LastOrDefault(q => MenuOf(q)?.Category == category) is not { } last)
        {
            return null;
        }

        var end = Settings.Clock.Add(last.AskedAt, Settings.CategoryCooldown);
        return end > now ? end : null;
    }

    public AskPayload CreateQuestion(QuestionSpec spec, DateTimeOffset now)
    {
        var question = Settings.Menu.Find(spec.QuestionId) ?? throw new ArgumentException($"Unknown question '{spec.QuestionId}'.", nameof(spec));
        return CanAsk(question, now) is { IsAllowed: false } status
            ? throw new InvalidOperationException($"Cannot ask now: {status.Block}.")
            : new AskPayload(CurrentRound!.Index, Guid.NewGuid(), spec, now);
    }

    /// <summary>The hider answers; once the seekers are in the zone, anything that needs moving is impossible.</summary>
    public bool CanAnswer(AskedQuestion asked) => IsHider && !asked.IsAnswered && asked.Round == CurrentRound!.Index;

    public bool MustRefuse(MenuQuestion question) => Local.EndgameAt is not null && question.NeedsMoving;

    /// <summary>
    /// Answers that still say something about the map: those since the hider last moved to another place.
    /// </summary>
    public IReadOnlyList<(MenuQuestion Question, AskedQuestion Asked)> MapAnswers()
    {
        var round = CurrentRound?.Index ?? -1;
        var since = Relocations(round).Select(r => (DateTimeOffset?)r.Start).LastOrDefault();
        return [.. Questions
            .Where(q => q.IsAnswered && !(q.AskedAt < since))
            .Select(q => (Question: MenuOf(q), Asked: q))
            .Where(x => x.Question is not null)
            .Select(x => (x.Question!, x.Asked))];
    }

    // ---- Curses ----------------------------------------------------------------------------------------------

    public CurseDefinition CurseOf(CurseRoll roll) =>
        (IsExpert ? Settings.Deck.Find(roll.CurseId)?.Curse : null) ?? Settings.Curses.Curses.FirstOrDefault(c => c.Id == roll.CurseId) ?? Settings.Curses.ForSum(roll.Dice.Sum());

    public RollBlock CanRoll(int dice, DateTimeOffset now) =>
        !IsHider ? RollBlock.NotHider
        : Phase(now) != HideAndSeekPhase.Seeking ? RollBlock.WrongPhase
        : Questions.Any(q => !q.IsAnswered) ? RollBlock.OpenQuestion
        : dice < 1 || dice * Settings.DiePrice > Coins(CurrentRound!.Index) ? RollBlock.NotEnoughCoins
        : RollBlock.None;

    public RollPayload CreateRoll(int dice, DateTimeOffset now, Random random)
    {
        if (CanRoll(dice, now) is var block and not RollBlock.None)
        {
            throw new InvalidOperationException($"Cannot roll now: {block}.");
        }

        var values = Enumerable.Range(0, dice).Select(_ => random.Next(1, 7)).ToList();
        return new RollPayload(CurrentRound!.Index, Guid.NewGuid(), values, Settings.Curses.ForSum(values.Sum()).Id, now);
    }

    /// <summary>Curses of the current round that still bind the seekers.</summary>
    public IReadOnlyList<ActiveCurse> ActiveCurses(DateTimeOffset now)
    {
        if (CurrentRound is not { FoundAt: null } round || Phase(now) == HideAndSeekPhase.GameOver)
        {
            return [];
        }

        var result = new List<ActiveCurse>();
        foreach (var roll in State.Rolls.Where(r => r.Round == round.Index && r.At <= now))
        {
            var curse = CurseOf(roll);
            DateTimeOffset? until = curse.Effect == CurseEffect.Relocate ? Settings.Clock.Add(roll.At, Settings.RelocationTime)
                : curse.Minutes > 0 ? Settings.Clock.Add(roll.At, Settings.CurseTime(curse))
                : null;
            var active = curse.IsTask ? roll.DoneAt is null
                : curse.Effect == CurseEffect.OnlyUntilHit ? !IsHitBetween(roll.At, now)
                : curse.Effect == CurseEffect.KeepMore ? true
                : curse.Effect == CurseEffect.DoublePay ? Questions.Count(q => q.AskedAt >= roll.At) < curse.Count
                : now < until;
            if (active)
            {
                result.Add(new ActiveCurse(roll, curse, until));
            }
        }

        return result;
    }

    /// <summary>After a failed attempt: when the seekers may try again (null: now).</summary>
    public DateTimeOffset? RetryAt(CurseRoll roll, DateTimeOffset now) =>
        roll.FailedAt is { } failed && Settings.Clock.Add(failed, TimeSpan.FromMinutes(CurseOf(roll).RetryMinutes)) is var retry && retry > now ? retry : null;

    // ---- Finding ---------------------------------------------------------------------------------------------

    public bool CanReportFind(DateTimeOffset now) => IsSeeker && Phase(now) == HideAndSeekPhase.Seeking;

    /// <summary>The hider confirms the find; the host may do it when the hider's phone does not.</summary>
    public bool CanConfirmFind(DateTimeOffset now) => (IsHider || IsHost) && Phase(now) == HideAndSeekPhase.Seeking;

    public FoundPayload CreateFound(DateTimeOffset now, GeoPoint? point) =>
        CanConfirmFind(now)
            ? new FoundPayload(CurrentRound!.Index, now, point, Forced: !IsHider)
            : throw new InvalidOperationException("Only the hider or the host confirms a find, while the seekers may search.");

    // ---- Hider's own phone -----------------------------------------------------------------------------------

    /// <summary>The station a zone around <paramref name="center"/> would have; null: no station within its radius.</summary>
    public Station? StationInZone(GeoPoint center) =>
        Settings.Stations.Where(s => s.Location.DistanceTo(center) <= Settings.ZoneRadiusMeters).MinBy(s => s.Location.DistanceTo(center));

    /// <summary>While travelling, the hider may fix the zone early (and change it until the time ends).</summary>
    public bool CanChooseZone(DateTimeOffset now) => IsHider && Phase(now) is HideAndSeekPhase.Hiding or HideAndSeekPhase.Relocating;

    /// <summary>
    /// Fixes the zone around <paramref name="center"/>. A zone without a station is not allowed: it is then centred on
    /// the nearest station, where the hider has to go.
    /// </summary>
    public void SetZone(GeoPoint center)
    {
        if (!IsHider)
        {
            return;
        }

        var station = StationInZone(center);
        if (station is null && Settings.Stations.MinBy(s => s.Location.DistanceTo(center)) is { } nearest)
        {
            (station, center) = (nearest, nearest.Location);
        }

        Mutate(s => (s.Local.ZoneCenter, s.Local.ZoneStation) = (center, station?.Name));
    }

    public bool IsInZone(GeoPoint point) => Local.ZoneCenter is { } center && center.DistanceTo(point) <= Settings.ZoneRadiusMeters;

    /// <summary>A seeker was seen at <paramref name="point"/>: inside the zone the end game begins (true the first time).</summary>
    public bool NoticeSeeker(GeoPoint point, DateTimeOffset now)
    {
        if (!IsHider || Local.EndgameAt is not null || Phase(now) != HideAndSeekPhase.Seeking || !IsInZone(point))
        {
            return false;
        }

        Mutate(s => s.Local.EndgameAt = now);
        Raise(GameEvent.Create(Id, now, HideAndSeekEvents.EndgameStarted, HideAndSeekStrings.EventEndgame, actorRoleId: HideAndSeekRoles.Hider));
        return true;
    }

    public void SetTraceStart(DateTimeOffset? at) => Mutate(s => s.Local.TraceStartedAt = at);

    public void ToggleStation(string stationId) => Mutate(s =>
    {
        if (!s.Local.StruckStations.Remove(stationId))
        {
            s.Local.StruckStations.Add(stationId);
        }
    });

    // ---- Start and messages ----------------------------------------------------------------------------------

    public StartPayload? CreateStart(DateTimeOffset now, IReadOnlyList<GamePlayer> roster, Random random) =>
        IsStarted || !IsHost || roster.Count < 2 ? null : new StartPayload(now, HidingOrder.Draw(roster, random));

    public void ApplyStart(StartPayload payload)
    {
        if (IsStarted || payload.Players.Count < 2)
        {
            return;
        }

        Mutate(s =>
        {
            s.StartedAt = payload.At;
            s.Players = [.. payload.Players];
        });
        Raise(GameEvent.Create(Id, payload.At, HideAndSeekEvents.GameStarted, HideAndSeekStrings.EventGameStarted));
        StartRound(payload.Players[0].Id, payload.At, null);
    }

    public void ApplyQuestion(AskPayload payload, Guid? senderId)
    {
        if (CurrentRound is not { FoundAt: null } round || payload.Round != round.Index || senderId == round.HiderId
            || State.Questions.Any(q => q.Id == payload.Id) || Settings.Menu.Find(payload.Spec.QuestionId) is not { } question)
        {
            return;
        }

        var asked = new AskedQuestion { Id = payload.Id, Round = payload.Round, Spec = payload.Spec, AskedAt = payload.At };
        Mutate(s =>
        {
            s.Questions.Add(asked);
            if (question.Kind == QuestionKind.CameCloser)
            {
                round.Thermometer = null;
            }
        });
        Raise(GameEvent.Create(
            Id,
            payload.At,
            HideAndSeekEvents.QuestionAsked,
            HideAndSeekTexts.Category(question.Category),
            HideAndSeekTexts.Question(question, payload.Spec),
            payload.Spec.Seekers,
            HideAndSeekRoles.Seeker,
            new Dictionary<string, string> { ["questionId"] = payload.Id.ToString() }));
    }

    public void ApplyAnswer(AnswerPayload payload, Guid? senderId)
    {
        var index = State.Questions.FindIndex(q => q.Id == payload.QuestionId);
        if (index < 0 || State.Questions[index] is not { IsAnswered: false } asked || MenuOf(asked) is not { } question
            || State.Rounds.FirstOrDefault(r => r.Index == asked.Round)?.HiderId != senderId)
        {
            return;
        }

        Mutate(s =>
        {
            s.Questions[index] = asked with { Answer = payload.Answer, AnsweredAt = payload.At };
            if (CurrentRound is { FoundAt: null } round && round.Index == asked.Round)
            {
                AddDraw(round, payload.Draw);
            }
        });
        Raise(GameEvent.Create(
            Id,
            payload.At,
            HideAndSeekEvents.QuestionAnswered,
            HideAndSeekTexts.Question(question, asked.Spec),
            HideAndSeekTexts.Answer(question, payload.Answer),
            actorRoleId: HideAndSeekRoles.Hider,
            data: new Dictionary<string, string> { ["questionId"] = asked.Id.ToString() }));
    }

    public void ApplyRoll(RollPayload payload, Guid? senderId)
    {
        if (CurrentRound is not { FoundAt: null } round || payload.Round != round.Index || senderId != round.HiderId
            || payload.Dice.Count == 0 || State.Rolls.Any(r => r.Id == payload.Id))
        {
            return;
        }

        var roll = new CurseRoll { Id = payload.Id, Round = payload.Round, At = payload.At, Dice = [.. payload.Dice], CurseId = payload.CurseId };
        var curse = CurseOf(roll);
        AddRoll(roll, curse, string.Format(HideAndSeekStrings.EventCurseFormat, curse.LocalizedTitle, payload.Dice.Sum()));
    }

    private void AddRoll(CurseRoll roll, CurseDefinition curse, string title)
    {
        Mutate(s =>
        {
            s.Rolls.Add(roll);
            if (curse.Effect == CurseEffect.Relocate)
            {
                (s.Local.ZoneCenter, s.Local.ZoneStation, s.Local.EndgameAt) = (null, null, null);
                s.Local.StruckStations.Clear();
            }
        });
        Raise(GameEvent.Create(
            Id, roll.At, HideAndSeekEvents.CurseRolled, title,
            curse.LocalizedText(Settings, roll.Number), actorRoleId: HideAndSeekRoles.Hider));
    }

    public void ApplyTask(TaskPayload payload)
    {
        if (State.Rolls.FirstOrDefault(r => r.Id == payload.RollId) is not { DoneAt: null } roll || !CurseOf(roll).IsTask)
        {
            return;
        }

        Mutate(_ =>
        {
            if (payload.Done)
            {
                roll.DoneAt = payload.At;
                if (CurrentRound is { FoundAt: null } round && round.Index == roll.Round)
                {
                    AddDraw(round, payload.Draw);
                }
            }
            else
            {
                roll.FailedAt = payload.At;
            }
        });
        Raise(GameEvent.Create(
            Id, payload.At, HideAndSeekEvents.TaskReported,
            string.Format(payload.Done ? HideAndSeekStrings.EventTaskDoneFormat : HideAndSeekStrings.EventTaskFailedFormat, CurseOf(roll).LocalizedTitle),
            actorRoleId: HideAndSeekRoles.Seeker));
    }

    public void ApplyFindReport(FindReport report)
    {
        if (CurrentRound is not { FoundAt: null } round || report.Round != round.Index || State.FindReports.Any(r => r.Id == report.Id))
        {
            return;
        }

        Mutate(s => s.FindReports.Add(report));
        Raise(GameEvent.Create(
            Id, report.At, HideAndSeekEvents.FindReported, string.Format(HideAndSeekStrings.EventFindReportFormat, NameOf(report.SeekerId)), actorRoleId: HideAndSeekRoles.Seeker));
    }

    public void ApplyFound(FoundPayload payload)
    {
        if (CurrentRound is not { FoundAt: null } round || payload.Round != round.Index || State.EndedAt is not null || payload.At >= GameEndsAt)
        {
            return;
        }

        var next = NextHiderId;
        Mutate(_ => (round.FoundAt, round.FoundPoint, round.Forced) = (payload.At, payload.Point, payload.Forced));
        Raise(GameEvent.Create(
            Id,
            payload.At,
            GameEventTypes.Caught,
            string.Format(HideAndSeekStrings.EventFoundFormat, NameOf(round.HiderId), HideAndSeekTexts.Duration(ScoreOf(round, payload.At))),
            payload.Forced ? HideAndSeekStrings.EventFoundForced : null,
            payload.Point));
        StartRound(next, payload.At, payload.Point);
    }

    public void ApplyEnd(EndPayload payload)
    {
        if (!IsStarted || State.EndedAt is not null)
        {
            return;
        }

        // Later than the time limit changes nothing: the game had ended by itself.
        var at = payload.At < GameEndsAt ? payload.At : GameEndsAt!.Value;
        Mutate(s => s.EndedAt = at);
        Raise(GameEvent.Create(
            Id, at, HideAndSeekEvents.GameEnded, HideAndSeekTexts.Headline(this, at), data: new Dictionary<string, string> { [GameEventData.LocalRole] = string.Empty }));
    }

    private void StartRound(Guid hiderId, DateTimeOffset at, GeoPoint? from)
    {
        var round = new HidingRound { Index = State.Rounds.Count, HiderId = hiderId, StartedAt = at };
        Mutate(s =>
        {
            s.Rounds.Add(round);
            s.Local = new LocalNotes();
        });
        Raise(GameEvent.Create(
            Id,
            at,
            HideAndSeekEvents.RoundStarted,
            string.Format(HideAndSeekStrings.EventRoundFormat, round.Index + 1, NameOf(hiderId)),
            location: from,
            data: new Dictionary<string, string>
            {
                [GameEventData.LocalRole] = hiderId == LocalPlayerId ? HideAndSeekRoles.Hider : HideAndSeekRoles.Seeker,
            }));
    }
}

public static class HideAndSeekEvents
{
    public const string GameStarted = "hs.game.started";
    public const string RoundStarted = "hs.round.started";
    public const string QuestionAsked = GameEventTypes.QuestionAsked;
    public const string QuestionAnswered = GameEventTypes.QuestionAnswered;
    public const string CurseRolled = "hs.curse";
    public const string TaskReported = "hs.task";
    public const string FindReported = "hs.find.reported";
    public const string ThermometerStarted = "hs.thermometer.started";

    /// <summary>A card without an effect on the seekers.</summary>
    public const string CardPlayed = "hs.card.played";

    /// <summary>Only on the hider's phone: the seekers do not know that they are in the zone.</summary>
    public const string EndgameStarted = "hs.endgame";
    public const string GameEnded = "hs.game.ended";
}
