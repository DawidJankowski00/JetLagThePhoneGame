using TransitGames.Core.Events;
using TransitGames.Core.Geography;
using TransitGames.Core.Sessions;
using TransitGames.Games.Tag.Cards;
using TransitGames.Games.Tag.Coins;
using TransitGames.Games.Tag.Destinations;
using TransitGames.Games.Tag.Players;
using TransitGames.Games.Tag.PowerUps;
using TransitGames.Games.Tag.Resources;
using TransitGames.Games.Tag.Sync;

namespace TransitGames.Games.Tag;

/// <summary>An active curse of a player and when it runs out (null: when the player is caught).</summary>
public sealed record ActiveCurse(DrawnCard Drawn, CardDefinition Card, DateTimeOffset? ExpiresAt);

/// <summary>Why the runner may not draw a card now.</summary>
public enum DrawBlock
{
    None,
    NotRunner,
    WrongPhase,

    /// <summary>A challenge is still in progress, or a disruption waits for a decision (one card at a time).</summary>
    ActiveCard,

    /// <summary>Cards are drawn on foot, so a veto never starts in the middle of a ride.</summary>
    Riding,

    /// <summary>The penalty after a veto.</summary>
    Veto,

    /// <summary>A curse forbids drawing.</summary>
    Cursed,
}

/// <summary>
/// A game of Tag: one runner, the other players chase and see the runner live. The runner pays for rides by the
/// minute, earns coins with cards, may buy power-ups and wins by reaching their own destination. A catch passes the
/// run to the next player in the order drawn at the start; everybody keeps their coins. When the time runs out, the
/// player whose destination is nearest to the runner wins.
/// <para>
/// The state is the same on every device: it only changes through sync messages (own ones are echoed), applied
/// idempotently. Randomness (running order, cards) is drawn by the sending device and carried in the
/// message. Players are identified by their online device id.
/// </para>
/// </summary>
public sealed class TagSession : GameSessionBase<TagSettings, TagState>
{
    private CardDeck? _deck;
    private GeoPoint? _ownPosition;

    /// <summary>A request for the chasers' positions older than this is not answered any more.</summary>
    public static readonly TimeSpan LocateTimeout = TimeSpan.FromMinutes(10);

    public TagSession(Guid id, TagSettings settings, string localRoleId)
        : base(id, TagModule.GameId, settings, localRoleId)
    {
    }

    public TagSession(GameSessionSnapshot snapshot, TagSettings settings)
        : base(snapshot, settings)
    {
    }

    public CardDeck Deck => _deck ??= Settings.LoadCards();

    public Core.Games.GameResult? LegacyResult => State.LegacyResult;

    /// <summary>This device's player (offline tests: <see cref="Guid.Empty"/>).</summary>
    public Guid LocalPlayerId => LocalDeviceId ?? Guid.Empty;

    public TagPlayer? LocalPlayer => FindPlayer(LocalPlayerId);

    public bool IsStarted => State.StartedAt is not null;

    public DateTimeOffset? StartedAt => State.StartedAt;

    public GeoPoint? StartPoint => State.StartPoint;

    /// <summary>The time limit; one that falls into a night break is moved to the evening it started.</summary>
    public DateTimeOffset? GameEndsAt
    {
        get
        {
            if (State.StartedAt is not { } start)
            {
                return null;
            }

            var end = start + Settings.GameDuration;
            return Settings.Clock.At(end.AddTicks(-1)) is { } night && night.Start > start ? night.Start : end;
        }
    }

    public IReadOnlyList<TagPlayer> Players => State.Players;

    public IReadOnlyList<TagTurn> Turns => State.Turns;

    public TagTurn? CurrentTurn => State.Turns.Count > 0 ? State.Turns[^1] : null;

    public TagPlayer? Runner => CurrentTurn is { } turn ? FindPlayer(turn.RunnerId) : null;

    public bool IsLocalRunner => CurrentTurn is { } turn && turn.RunnerId == LocalPlayerId && State.End is null;

    /// <summary>Before the start: whether this device's player is in the game (after the start only the roster plays).</summary>
    public bool IsLocalPlayerInGame => !IsStarted || LocalPlayer is not null;

    public DateTimeOffset? HeadStartEndsAt => CurrentTurn is { } turn ? Settings.Clock.Add(turn.StartedAt, Settings.HeadStart) : null;

    public TagGameEnd? End => State.End;

    public IReadOnlyDictionary<Guid, TagDestination> PendingDestinations => State.PendingDestinations;

    public IReadOnlyList<CoinTransaction> Transactions => State.Transactions;

    public IReadOnlyList<TagRide> Rides => State.Rides;

    public IReadOnlyList<DrawnCard> DrawnCards => State.Cards;

    public IReadOnlyList<BoughtPowerUp> PowerUps => State.PowerUps;

    /// <summary>The coins this player is saving for (only on this device).</summary>
    public CoinGoal? Goal => State.Goal;

    public void SetGoal(CoinGoal? goal) => Mutate(s => s.Goal = goal);

    /// <summary>Who runs after the next catch.</summary>
    public Guid NextRunnerId => RunnerSelection.Next([.. State.Players.Select(p => p.Id)], CurrentTurn!.RunnerId);

    public TagPlayer? FindPlayer(Guid id) => State.Players.FirstOrDefault(p => p.Id == id);

    public TagPhase Phase(DateTimeOffset now) =>
        State.End is not null || Status == SessionStatus.Finished ? TagPhase.GameOver
        : CurrentTurn is not { } turn ? TagPhase.Setup
        : now >= GameEndsAt ? TagPhase.TimeUp
        : Settings.Clock.At(now) is not null ? TagPhase.NightBreak
        : now < HeadStartEndsAt ? TagPhase.HeadStart
        : TagPhase.Chase;

    /// <summary>The game is on: head start or chase, not at night.</summary>
    public bool IsInPlay(DateTimeOffset now) => Phase(now) is TagPhase.HeadStart or TagPhase.Chase;

    /// <summary>When the current night break ends (null: there is none now).</summary>
    public DateTimeOffset? NightBreakEndsAt(DateTimeOffset now) => Settings.Clock.At(now)?.End;

    /// <summary>
    /// Whether this device may send its position now: only the runner, only while the game is on, and not in stealth.
    /// </summary>
    public bool SharesLocation(DateTimeOffset now) => IsLocalRunner && IsInPlay(now) && StealthEndsAt(now) is null;

    /// <summary>The chasers may not chase (e.g. confirm a catch) during the head start.</summary>
    public bool IsChaseLocked(DateTimeOffset now) => Phase(now) == TagPhase.HeadStart;

    /// <summary>The runner's device knows where it is; used for the locations of its own timeline entries only.</summary>
    public void UpdateOwnPosition(GeoPoint point) => _ownPosition = point;

    // ---- Coins -----------------------------------------------------------------------------------------------

    public int Balance(Guid playerId) => State.Transactions.Where(t => t.PlayerId == playerId).Sum(t => t.Amount);

    public IEnumerable<CoinTransaction> TransactionsOf(Guid playerId) => State.Transactions.Where(t => t.PlayerId == playerId);

    // ---- Cards and curses ------------------------------------------------------------------------------------

    public CardDefinition? CardOf(DrawnCard drawn) => Deck.Find(drawn.CardId);

    /// <summary>Coins the card pays in this game: scaled by the settings, doubled when drawn so.</summary>
    public int RewardOf(DrawnCard drawn, int count = 1) =>
        CardOf(drawn) is not { } card ? 0
        : Settings.RewardOf(card) * (card.MaxCount is { } max ? Math.Clamp(count, 0, max) : 1) * (drawn.Doubled ? 2 : 1);

    /// <summary>When a challenge can no longer be completed (null: no time limit).</summary>
    public DateTimeOffset? ChallengeDeadline(DrawnCard drawn) =>
        CardOf(drawn)?.TimeLimitMinutes is { } minutes ? Settings.Clock.Add(drawn.DrawnAt, TimeSpan.FromMinutes(minutes)) : null;

    /// <summary>The card in the runner's hand: a challenge in progress or a curse to take or veto.</summary>
    public DrawnCard? ActiveCard(DateTimeOffset now) =>
        CurrentTurn is not { EndedAt: null } turn ? null
        : State.Cards.LastOrDefault(c => c.Turn == turn.Index && c.Status == DrawnCardStatus.Active && !(ChallengeDeadline(c) <= now));

    /// <summary>Curses taken by <paramref name="playerId"/> that work at <paramref name="now"/>, with their expiry.</summary>
    public IReadOnlyList<ActiveCurse> ActiveCurses(Guid playerId, DateTimeOffset now)
    {
        var result = new List<ActiveCurse>();
        if (State.End is not null)
        {
            return result;
        }

        foreach (var drawn in State.Cards.Where(c => c.Type == CardType.Curse && c.Status == DrawnCardStatus.Completed && c.PlayerId == playerId))
        {
            if (CardOf(drawn) is not { } card || drawn.ResolvedAt is not { } taken || taken > now)
            {
                continue;
            }

            var duration = card.CurseDuration;
            DateTimeOffset? expires = duration.Kind switch
            {
                CurseDurationKind.Minutes => Settings.Clock.Add(taken, TimeSpan.FromMinutes(duration.Minutes)),
                CurseDurationKind.WholeGame => GameEndsAt,
                _ => null,
            };
            var active = duration.Kind == CurseDurationKind.UntilEndOfTurn
                ? CurrentTurn is { EndedAt: null } turn && turn.Index == drawn.Turn
                : now < expires;
            if (active)
            {
                result.Add(new ActiveCurse(drawn, card, expires));
            }
        }

        return result;
    }

    /// <summary>Handicaps the app enforces on <paramref name="playerId"/> now.</summary>
    public IReadOnlyList<CardRestriction> ActiveRestrictions(Guid playerId, DateTimeOffset now) =>
        [.. ActiveCurses(playerId, now).Select(c => c.Card.Restriction).OfType<CardRestriction>()];

    /// <summary>How long vetoing <paramref name="drawn"/> at <paramref name="at"/> costs.</summary>
    public TimeSpan VetoDurationFor(DrawnCard drawn, DateTimeOffset at) =>
        Settings.VetoDuration * (drawn.Doubled ? 2 : 1)
        * FareCalculator.Multiplier(ActiveRestrictions(drawn.PlayerId, at), RestrictionKind.VetoMultiplier);

    /// <summary>
    /// Until when the runner may only walk after a veto in this turn. A challenge that ran out of time counts as
    /// vetoed at its deadline — or, when that was during a ride, at the end of the ride.
    /// </summary>
    public DateTimeOffset? VetoEndsAt(DateTimeOffset now)
    {
        if (CurrentTurn is not { EndedAt: null } turn)
        {
            return null;
        }

        DateTimeOffset? last = null;
        foreach (var card in State.Cards.Where(c => c.Turn == turn.Index))
        {
            var from = card.Status switch
            {
                DrawnCardStatus.Vetoed => card.ResolvedAt,
                DrawnCardStatus.Active when ChallengeDeadline(card) is { } deadline && deadline <= now => AfterRide(deadline),
                _ => null,
            };
            if (from is { } start && Settings.Clock.Add(start, VetoDurationFor(card, start)) is var end && end > now && !(end <= last))
            {
                last = end;
            }
        }

        return last;

        DateTimeOffset? AfterRide(DateTimeOffset at) =>
            State.Rides.LastOrDefault(r => r.Turn == turn.Index && r.StartedAt <= at && !(r.EndedAt <= at)) is { } ride ? ride.EndedAt : at;
    }

    public DrawBlock DrawBlockReason(DateTimeOffset now) =>
        !IsLocalRunner ? DrawBlock.NotRunner
        : !IsInPlay(now) ? DrawBlock.WrongPhase
        : ActiveCard(now) is not null ? DrawBlock.ActiveCard
        : OpenRide(LocalPlayerId) is not null ? DrawBlock.Riding
        : VetoEndsAt(now) is not null ? DrawBlock.Veto
        : ActiveRestrictions(LocalPlayerId, now).Any(r => r.Kind == RestrictionKind.NoDraw) ? DrawBlock.Cursed
        : DrawBlock.None;

    public CardDrawPayload CreateDraw(DateTimeOffset now, Random random)
    {
        if (DrawBlockReason(now) is var block and not DrawBlock.None)
        {
            throw new InvalidOperationException($"Cannot draw now: {block}.");
        }

        var used = State.Cards.Where(c => c.Status == DrawnCardStatus.Completed).Select(c => c.CardId).ToHashSet();
        var lastVetoed = State.Cards.LastOrDefault(c => c.Status is DrawnCardStatus.Vetoed or DrawnCardStatus.Active)?.CardId;
        return new CardDrawPayload(CurrentTurn!.Index, Guid.NewGuid(), Deck.Draw(used, random, lastVetoed).Id, HasPendingDouble, now);
    }

    /// <summary>A challenge can be reported as done (also during a ride); a curse can be taken.</summary>
    public bool CanComplete(DrawnCard drawn, DateTimeOffset now) => IsLocalRunner && IsInPlay(now) && ActiveCard(now)?.Id == drawn.Id;

    /// <summary>A veto means walking, so it has to wait for the end of a ride.</summary>
    public bool CanVeto(DrawnCard drawn, DateTimeOffset now) => CanComplete(drawn, now) && OpenRide(LocalPlayerId) is null;

    // ---- Power-ups -------------------------------------------------------------------------------------------

    /// <summary>A bought <see cref="PowerUpKind.DoubleCard"/> waits for the next card of this turn.</summary>
    public bool HasPendingDouble =>
        CurrentTurn is { EndedAt: null } turn
        && State.PowerUps.Count(p => p.Turn == turn.Index && p.Kind == PowerUpKind.DoubleCard) > State.Cards.Count(c => c.Turn == turn.Index && c.Doubled);

    /// <summary>Until when the runner's position is hidden (null: it is not).</summary>
    public DateTimeOffset? StealthEndsAt(DateTimeOffset now) => PowerUpEndsAt(PowerUpKind.Stealth, now);

    /// <summary>Until when the chasers must stand still (null: they may move).</summary>
    public DateTimeOffset? FreezeEndsAt(DateTimeOffset now) => PowerUpEndsAt(PowerUpKind.FreezeChasers, now);

    public PowerUpQuote QuotePowerUp(PowerUpKind kind, DateTimeOffset now)
    {
        var price = Settings.PriceOf(kind);
        var denial = !IsLocalRunner || !IsInPlay(now) || kind == PowerUpKind.FreezeChasers && Phase(now) != TagPhase.Chase ? PowerUpDenial.WrongPhase
            : IsStillActive(kind, now) ? PowerUpDenial.AlreadyActive
            : price > Balance(LocalPlayerId) ? PowerUpDenial.NotEnoughCoins
            : PowerUpDenial.None;
        return new PowerUpQuote(kind, price, denial);
    }

    public PowerUpPayload CreatePowerUp(PowerUpKind kind, DateTimeOffset now)
    {
        var quote = QuotePowerUp(kind, now);
        return quote.IsAllowed
            ? new PowerUpPayload(CurrentTurn!.Index, Guid.NewGuid(), kind, quote.Price, now)
            : throw new InvalidOperationException($"Cannot buy {kind}: {quote.Denial}.");
    }

    /// <summary>The runner's request for positions this chaser's phone should answer now (once per request).</summary>
    public BoughtPowerUp? LocateRequestToAnswer(DateTimeOffset now) =>
        LocalPlayer is null || IsLocalRunner || !IsInPlay(now) ? null
        : State.PowerUps.LastOrDefault(p => p.Kind == PowerUpKind.LocateChasers && p.Turn == CurrentTurn!.Index && now - p.At < LocateTimeout
            && !State.ChaserSightings.Any(s => s.PowerUpId == p.Id && s.PlayerId == LocalPlayerId));

    /// <summary>Answers to the newest request of this turn.</summary>
    public IReadOnlyList<ChaserSighting> ChaserSightings =>
        CurrentTurn is { EndedAt: null } turn && State.PowerUps.LastOrDefault(p => p.Kind == PowerUpKind.LocateChasers && p.Turn == turn.Index) is { } request
            ? [.. State.ChaserSightings.Where(s => s.PowerUpId == request.Id)]
            : [];

    private bool IsStillActive(PowerUpKind kind, DateTimeOffset now) => kind switch
    {
        PowerUpKind.DoubleCard => HasPendingDouble,
        PowerUpKind.LocateChasers => false,
        _ => PowerUpEndsAt(kind, now) is not null,
    };

    private DateTimeOffset? PowerUpEndsAt(PowerUpKind kind, DateTimeOffset now) =>
        CurrentTurn is { EndedAt: null } turn && State.PowerUps.LastOrDefault(p => p.Turn == turn.Index && p.Kind == kind) is { } bought
            && Settings.Clock.Add(bought.At, Settings.PowerUpDuration) is var end && end > now
            ? end
            : null;

    // ---- Rides -----------------------------------------------------------------------------------------------

    public TagRide? OpenRide(Guid playerId) => State.Rides.LastOrDefault(r => r.PlayerId == playerId && r.IsOpen);

    /// <summary>What a ride of <paramref name="minutes"/> by the timetable costs the local runner now, and whether it may start.</summary>
    public FareQuote QuoteRide(TransportMode mode, int minutes, DateTimeOffset now)
    {
        var restrictions = ActiveRestrictions(LocalPlayerId, now);
        var fare = FareCalculator.Fare(Settings, mode, minutes, restrictions);

        // The game's last evening has no morning after it: a ride may run into the end of the game.
        var tooLate = Settings.Clock.Next(now) is { } night && night.Start < GameEndsAt && now.AddMinutes(minutes) > night.Start;
        var denial = VetoEndsAt(now) is not null ? RideDenial.Veto
            : ActiveCard(now) is { Type: CardType.Curse } ? RideDenial.UndecidedCurse
            : !FareCalculator.IsAllowed(mode, restrictions) ? RideDenial.TransportBanned
            : tooLate ? RideDenial.NightBreak
            : fare > Balance(LocalPlayerId) ? RideDenial.NotEnoughCoins
            : RideDenial.None;
        return new FareQuote(mode, minutes, fare, denial);
    }

    public RideStartPayload CreateRideStart(TransportMode mode, int minutes, DateTimeOffset now)
    {
        if (!IsLocalRunner || !IsInPlay(now) || OpenRide(LocalPlayerId) is not null || minutes is < 1 or > FareCalculator.MaxMinutes)
        {
            throw new InvalidOperationException("Only the runner can start a ride, one at a time.");
        }

        var quote = QuoteRide(mode, minutes, now);
        return quote.IsAllowed
            ? new RideStartPayload(CurrentTurn!.Index, Guid.NewGuid(), mode, minutes, quote.Fare, now)
            : throw new InvalidOperationException($"The ride is not allowed: {quote.Denial}.");
    }

    // ---- Catch, arrival, end ---------------------------------------------------------------------------------

    /// <summary>A chaser may ask the runner to confirm a catch once the head start is over and unless frozen.</summary>
    public bool CanRequestCatch(DateTimeOffset now) =>
        !IsLocalRunner && LocalPlayer is not null && Phase(now) == TagPhase.Chase && FreezeEndsAt(now) is null;

    /// <summary>The runner confirms a catch; the host may force it when the runner's phone does not.</summary>
    public bool CanConfirmCatch(DateTimeOffset now) => (IsLocalRunner || IsHost) && Phase(now) == TagPhase.Chase;

    /// <summary>Catch requests of the current turn, newest first.</summary>
    public IReadOnlyList<CatchRequest> PendingCatchRequests =>
        CurrentTurn is { EndedAt: null } turn ? [.. State.CatchRequests.Where(r => r.Turn == turn.Index).OrderByDescending(r => r.At)] : [];

    public CatchPayload CreateCatch(DateTimeOffset now, Guid? catcherId, GeoPoint point) =>
        CanConfirmCatch(now)
            ? new CatchPayload(CurrentTurn!.Index, now, catcherId, point, Forced: !IsLocalRunner)
            : throw new InvalidOperationException("A catch can only be confirmed by the runner or the host after the head start.");

    public bool IsAtOwnDestination(GeoPoint point) =>
        LocalPlayer?.Destination is { } destination && destination.Location.DistanceTo(point) <= Settings.DestinationRadiusMeters;

    public bool CanReportArrival(GeoPoint point, DateTimeOffset now) =>
        IsLocalRunner && IsInPlay(now) && IsAtOwnDestination(point);

    public ArrivedPayload CreateArrival(DateTimeOffset now) => new(CurrentTurn!.Index, now);

    /// <summary>The runner (GPS) or the host (last known position / map) settles a game whose time ran out.</summary>
    public bool CanSettleTimeUp(DateTimeOffset now) => Phase(now) == TagPhase.TimeUp && (IsLocalRunner || IsHost);

    // ---- Setup -----------------------------------------------------------------------------------------------

    /// <summary>Whether the local device may set the destination of <paramref name="playerId"/> before the start.</summary>
    public bool CanSetDestination(Guid playerId) => !IsStarted && Settings.DestinationMode switch
    {
        DestinationMode.SelfPick => playerId == LocalPlayerId,
        DestinationMode.HostSets => IsHost,
        _ => false,
    };

    /// <summary>
    /// The start the host sends: the joined players (roster), their destinations (picked, or drawn now from the game's
    /// stations) and the running order drawn at random; the first one starts.
    /// </summary>
    /// <returns>The payload, or null when a player has no destination or the stations do not allow a fair draw.</returns>
    public StartPayload? CreateStart(DateTimeOffset now, GeoPoint startPoint, IReadOnlyList<(Guid Id, string Name)> roster, Random random)
    {
        if (IsStarted || !IsHost || roster.Count < 2)
        {
            return null;
        }

        IReadOnlyList<TagDestination?> destinations;
        if (Settings.DestinationMode == DestinationMode.RandomStations)
        {
            var candidates = Settings.Stations.Where(s => s.IsEnabled).Select(s => new DestinationCandidate(s.Id, s.Name, s.Location)).ToList();
            var drawn = DestinationGenerator.Draw(candidates, startPoint, roster.Count, Settings.DestinationRules, random);
            if (drawn is null)
            {
                return null;
            }

            destinations = [.. drawn.Select(d => new TagDestination(d.Location, d.Name))];
        }
        else
        {
            destinations = [.. roster.Select(p => State.PendingDestinations.GetValueOrDefault(p.Id))];
            if (destinations.Any(d => d is null))
            {
                return null;
            }
        }

        var players = roster.Select((p, i) => new StartPlayer(p.Id, p.Name, destinations[i]!.Location, destinations[i]!.Name)).ToList();
        return new StartPayload(now, startPoint, RunnerSelection.DrawOrder(players, random));
    }

    // ---- Applying messages -----------------------------------------------------------------------------------

    public void ApplyDestination(DestinationPayload payload)
    {
        if (IsStarted)
        {
            return;
        }

        Mutate(s => s.PendingDestinations[payload.PlayerId] = new TagDestination(payload.Location, payload.Name));
    }

    public void ApplyStart(StartPayload start)
    {
        if (IsStarted || start.Players.Count < 2)
        {
            return;
        }

        Mutate(s =>
        {
            s.StartedAt = start.StartedAt;
            s.StartPoint = start.StartPoint;
            s.Players = [.. start.Players.Select(p => new TagPlayer
            {
                Id = p.Id,
                Name = p.Name,
                Destination = p.Destination is { } location ? new TagDestination(location, p.DestinationName ?? string.Empty) : null,
            })];
            s.Turns.Add(new TagTurn { Index = 0, RunnerId = start.Players[0].Id, StartedAt = start.StartedAt, StartPoint = start.StartPoint });
            foreach (var player in s.Players)
            {
                AddTransaction(s, player.Id, start.StartedAt, Settings.StartingCoins, CoinTransactionKind.Start, 0);
            }
        });

        Raise(GameEvent.Create(Id, start.StartedAt, TagEventTypes.GameStarted, TagStrings.EventGameStarted, location: start.StartPoint));
        RaiseTurnStarted(CurrentTurn!);
    }

    public void ApplyRideStart(RideStartPayload payload)
    {
        if (CurrentTurn is not { } turn || payload.Turn != turn.Index || turn.EndedAt is not null
            || State.Rides.Any(r => r.Id == payload.RideId))
        {
            return;
        }

        Mutate(s =>
        {
            s.Rides.Add(new TagRide
            {
                Id = payload.RideId,
                PlayerId = turn.RunnerId,
                Turn = turn.Index,
                Mode = payload.Mode,
                StartedAt = payload.At,
                Minutes = payload.Minutes,
                Fare = payload.Fare,
            });
            AddTransaction(s, turn.RunnerId, payload.At, -payload.Fare, CoinTransactionKind.Ride, turn.Index, TagTexts.Transport(payload.Mode), payload.RideId);
        });

        Raise(GameEvent.Create(
            Id,
            payload.At,
            TagEventTypes.RideStarted,
            string.Format(TagStrings.EventRideStartedFormat, TagTexts.Transport(payload.Mode)),
            string.Format(TagStrings.RideSummaryFormat, TagTexts.Minutes(payload.Minutes), payload.Fare),
            OwnLocation(turn.RunnerId),
            TagRoles.Runner));
    }

    public void ApplyRideEnd(RideEndPayload payload)
    {
        if (State.Rides.FirstOrDefault(r => r.Id == payload.RideId) is not { IsOpen: true } ride)
        {
            return;
        }

        Mutate(_ => ride.EndedAt = payload.At);
        Raise(GameEvent.Create(
            Id,
            payload.At,
            TagEventTypes.RideEnded,
            string.Format(TagStrings.EventRideEndedFormat, TagTexts.Transport(ride.Mode)),
            location: OwnLocation(ride.PlayerId),
            actorRoleId: TagRoles.Runner));
    }

    public void ApplyCardDraw(CardDrawPayload payload)
    {
        if (CurrentTurn is not { } turn || payload.Turn != turn.Index || turn.EndedAt is not null
            || State.Cards.Any(c => c.Id == payload.DrawId) || Deck.Find(payload.CardId) is not { } card)
        {
            return;
        }

        Mutate(s => s.Cards.Add(new DrawnCard
        {
            Id = payload.DrawId,
            CardId = card.Id,
            Type = card.Type,
            PlayerId = turn.RunnerId,
            Turn = turn.Index,
            DrawnAt = payload.At,
            Doubled = payload.Doubled,
        }));

        var format = card.Type == CardType.Curse ? TagStrings.EventCurseDrawnFormat : TagStrings.EventChallengeDrawnFormat;
        Raise(GameEvent.Create(
            Id, payload.At, TagEventTypes.CardDrawn, string.Format(format, card.LocalizedTitle) + (payload.Doubled ? " ×2" : string.Empty),
            card.LocalizedDescription, OwnLocation(turn.RunnerId), TagRoles.Runner));
    }

    public void ApplyCardResolve(CardResolvePayload payload)
    {
        // A challenge past its deadline is already vetoed by the clock.
        if (State.Cards.FirstOrDefault(c => c.Id == payload.DrawId) is not { Status: DrawnCardStatus.Active } drawn
            || CardOf(drawn) is not { } card
            || ChallengeDeadline(drawn) is { } deadline && payload.At > deadline)
        {
            return;
        }

        var isCurse = card.Type == CardType.Curse;
        var reward = payload.Completed ? RewardOf(drawn, payload.Count) : 0;
        Mutate(s =>
        {
            drawn.Status = payload.Completed ? DrawnCardStatus.Completed : DrawnCardStatus.Vetoed;
            drawn.ResolvedAt = payload.At;
            if (reward > 0)
            {
                AddTransaction(s, drawn.PlayerId, payload.At, reward, isCurse ? CoinTransactionKind.Curse : CoinTransactionKind.Challenge, drawn.Turn, card.LocalizedTitle, drawn.Id);
            }
        });

        Raise(payload.Completed
            ? GameEvent.Create(
                Id, payload.At, isCurse ? TagEventTypes.CurseTaken : TagEventTypes.ChallengeCompleted,
                string.Format(isCurse ? TagStrings.EventCurseTakenFormat : TagStrings.EventChallengeCompletedFormat, card.LocalizedTitle),
                string.Format(TagStrings.CoinsGainedFormat, reward), OwnLocation(drawn.PlayerId), TagRoles.Runner)
            : GameEvent.Create(
                Id, payload.At, TagEventTypes.CardVetoed, string.Format(TagStrings.EventCardVetoedFormat, card.LocalizedTitle),
                string.Format(TagStrings.VetoLengthFormat, TagTexts.Minutes((int)Math.Round(VetoDurationFor(drawn, payload.At).TotalMinutes))),
                OwnLocation(drawn.PlayerId), TagRoles.Runner));
    }

    public void ApplyPowerUp(PowerUpPayload payload)
    {
        if (CurrentTurn is not { } turn || payload.Turn != turn.Index || turn.EndedAt is not null || State.PowerUps.Any(p => p.Id == payload.Id))
        {
            return;
        }

        Mutate(s =>
        {
            s.PowerUps.Add(new BoughtPowerUp { Id = payload.Id, Kind = payload.Kind, PlayerId = turn.RunnerId, Turn = turn.Index, At = payload.At, Price = payload.Price });
            AddTransaction(s, turn.RunnerId, payload.At, -payload.Price, CoinTransactionKind.PowerUp, turn.Index, TagTexts.PowerUp(payload.Kind), payload.Id);
        });
        Raise(GameEvent.Create(
            Id,
            payload.At,
            TagEventTypes.PowerUpBought,
            string.Format(TagStrings.EventPowerUpFormat, TagTexts.PowerUp(payload.Kind)),
            TagTexts.PowerUpForChasers(payload.Kind, Settings.PowerUpDuration),
            OwnLocation(turn.RunnerId),
            TagRoles.Runner));
    }

    /// <summary>A chaser's phone answered a bought request; answers nobody paid for are ignored.</summary>
    public void ApplyChaserSighting(ChaserSightingPayload payload)
    {
        if (CurrentTurn is not { EndedAt: null } turn || payload.PlayerId == turn.RunnerId || FindPlayer(payload.PlayerId) is null
            || !State.PowerUps.Any(p => p.Id == payload.PowerUpId && p.Kind == PowerUpKind.LocateChasers && p.Turn == turn.Index)
            || State.ChaserSightings.Any(s => s.PowerUpId == payload.PowerUpId && s.PlayerId == payload.PlayerId))
        {
            return;
        }

        Mutate(s => s.ChaserSightings.Add(new ChaserSighting { PowerUpId = payload.PowerUpId, PlayerId = payload.PlayerId, Point = payload.Point, At = payload.At }));
    }

    public void ApplyCatchRequest(CatchRequestPayload payload)
    {
        if (CurrentTurn is not { } turn || payload.Turn != turn.Index || turn.EndedAt is not null
            || State.CatchRequests.Any(r => r.Id == payload.RequestId))
        {
            return;
        }

        Mutate(s => s.CatchRequests.Add(new CatchRequest { Id = payload.RequestId, ChaserId = payload.ChaserId, Turn = payload.Turn, At = payload.At }));
        Raise(GameEvent.Create(
            Id,
            payload.At,
            TagEventTypes.CatchRequested,
            string.Format(TagStrings.EventCatchRequestedFormat, NameOf(payload.ChaserId)),
            actorRoleId: TagRoles.Chaser));
    }

    public void ApplyCatch(CatchPayload payload)
    {
        if (CurrentTurn is not { } turn || payload.Turn != turn.Index || turn.EndedAt is not null || State.End is not null)
        {
            return; // already handled (e.g. the host forced it while the runner confirmed)
        }

        var caught = turn.RunnerId;
        var survived = payload.At - turn.StartedAt;
        var nextRunner = NextRunnerId;
        Mutate(s =>
        {
            turn.EndedAt = payload.At;
            turn.EndReason = TurnEndReason.Caught;
            turn.CatcherId = payload.CatcherId;
            turn.Forced = payload.Forced;
            CloseTurn(s, turn, payload.At);

            var next = new TagTurn { Index = turn.Index + 1, RunnerId = nextRunner, StartedAt = payload.At, StartPoint = payload.Point };
            s.Turns.Add(next);
            s.Goal = null;
        });

        Raise(GameEvent.Create(
            Id,
            payload.At,
            TagEventTypes.Caught,
            payload.CatcherId is { } catcher
                ? string.Format(TagStrings.EventCaughtByFormat, NameOf(caught), NameOf(catcher), TagTexts.Duration(survived))
                : string.Format(TagStrings.EventCaughtFormat, NameOf(caught), TagTexts.Duration(survived)),
            payload.Forced ? TagStrings.EventCatchForced : null,
            payload.Point));
        RaiseTurnStarted(CurrentTurn!);
    }

    public void ApplyArrived(ArrivedPayload payload)
    {
        if (CurrentTurn is not { } turn || payload.Turn != turn.Index || turn.EndedAt is not null || State.End is not null)
        {
            return;
        }

        var destination = FindPlayer(turn.RunnerId)?.Destination;
        Mutate(s =>
        {
            turn.EndedAt = payload.At;
            turn.EndReason = TurnEndReason.ReachedDestination;
            CloseTurn(s, turn, payload.At);
            s.End = new TagGameEnd
            {
                At = payload.At,
                Reason = GameEndReason.ReachedDestination,
                RunnerId = turn.RunnerId,
                RunnerPoint = destination?.Location,
                Source = EndPointSource.Gps,
            };
        });

        Raise(GameEvent.Create(
            Id, payload.At, TagEventTypes.Arrived, string.Format(TagStrings.EventArrivedFormat, NameOf(turn.RunnerId)), destination?.Name, destination?.Location, TagRoles.Runner));
        RaiseGameEnded();
    }

    public void ApplyEnd(EndPayload payload)
    {
        if (CurrentTurn is not { } turn || State.End is not null || GameEndsAt is not { } endsAt)
        {
            return;
        }

        // The game ends at the time limit, whenever the message was sent.
        var at = payload.At < endsAt ? payload.At : endsAt;
        Mutate(s =>
        {
            if (turn.EndedAt is null)
            {
                turn.EndedAt = at;
                turn.EndReason = TurnEndReason.TimeUp;
                CloseTurn(s, turn, at);
            }

            s.End = new TagGameEnd { At = at, Reason = GameEndReason.TimeUp, RunnerId = turn.RunnerId, RunnerPoint = payload.Point, Source = payload.Source };
        });

        Raise(GameEvent.Create(
            Id,
            at,
            TagEventTypes.TimeUp,
            TagStrings.EventTimeUp,
            TagTexts.PointSource(payload.Source))); // the place is on the game end entry
        RaiseGameEnded();
    }

    public void ApplyAdjust(AdjustPayload payload)
    {
        if (!IsStarted || FindPlayer(payload.PlayerId) is null || payload.Amount == 0 || State.Transactions.Any(t => t.Id == payload.Id))
        {
            return;
        }

        Mutate(s => s.Transactions.Add(new CoinTransaction
        {
            Id = payload.Id,
            PlayerId = payload.PlayerId,
            At = payload.At,
            Amount = payload.Amount,
            Kind = CoinTransactionKind.HostAdjustment,
            Turn = CurrentTurn?.Index ?? 0,
            Note = payload.Reason,
        }));
        Raise(GameEvent.Create(
            Id,
            payload.At,
            TagEventTypes.CoinsAdjusted,
            string.Format(TagStrings.EventCoinsAdjustedFormat, NameOf(payload.PlayerId), TagTexts.SignedCoins(payload.Amount)),
            payload.Reason));
    }

    // ---- Results ---------------------------------------------------------------------------------------------

    public TagResults Results(DateTimeOffset now) => TagScoring.Results(this, now);

    public string NameOf(Guid playerId) => FindPlayer(playerId)?.Name ?? TagStrings.UnknownPlayer;

    // ---- Helpers ---------------------------------------------------------------------------------------------

    /// <summary>The end of a turn closes its open ride and returns an undecided card to the deck.</summary>
    private static void CloseTurn(TagState state, TagTurn turn, DateTimeOffset at)
    {
        foreach (var ride in state.Rides.Where(r => r.Turn == turn.Index && r.IsOpen))
        {
            ride.EndedAt = at;
        }

        foreach (var card in state.Cards.Where(c => c.Turn == turn.Index && c.Status == DrawnCardStatus.Active))
        {
            card.Status = DrawnCardStatus.Void;
            card.ResolvedAt = at;
        }
    }

    private static void AddTransaction(
        TagState state, Guid playerId, DateTimeOffset at, int amount, CoinTransactionKind kind, int turn, string? note = null, Guid? refId = null) =>
        state.Transactions.Add(new CoinTransaction
        {
            Id = Guid.NewGuid(),
            PlayerId = playerId,
            At = at,
            Amount = amount,
            Kind = kind,
            Turn = turn,
            Note = note,
            RefId = refId,
        });

    /// <summary>Own GPS for entries about the local player (never sent; other devices log them without a place).</summary>
    private GeoPoint? OwnLocation(Guid playerId) => playerId == LocalPlayerId ? _ownPosition : null;

    private void RaiseTurnStarted(TagTurn turn)
    {
        var localRole = turn.RunnerId == LocalPlayerId ? TagRoles.Runner : TagRoles.Chaser;
        Raise(GameEvent.Create(
            Id,
            turn.StartedAt,
            TagEventTypes.TurnStarted,
            string.Format(TagStrings.EventTurnStartedFormat, turn.Index + 1, NameOf(turn.RunnerId)),
            location: turn.StartPoint,
            data: new Dictionary<string, string> { [GameEventData.LocalRole] = localRole }));
    }

    private void RaiseGameEnded()
    {
        if (State.End is not { } end)
        {
            return;
        }

        var results = TagScoring.Results(this, end.At);
        Raise(GameEvent.Create(
            Id,
            end.At,
            TagEventTypes.GameEnded,
            TagTexts.Headline(results),
            location: end.RunnerPoint,
            data: new Dictionary<string, string> { [GameEventData.LocalRole] = string.Empty }));
    }
}

public static class TagEventTypes
{
    public const string GameStarted = "tag.game.started";
    public const string TurnStarted = "tag.turn.started";
    public const string Caught = "tag.caught";
    public const string CatchRequested = "tag.catch.requested";
    public const string RideStarted = "tag.ride.started";
    public const string RideEnded = "tag.ride.ended";
    public const string CardDrawn = "tag.card.drawn";
    public const string ChallengeCompleted = "tag.challenge.completed";
    public const string CurseTaken = "tag.curse.taken";
    public const string CardVetoed = "tag.card.vetoed";
    public const string PowerUpBought = "tag.powerup";
    public const string Arrived = "tag.arrived";
    public const string TimeUp = "tag.timeup";
    public const string GameEnded = "tag.game.ended";
    public const string CoinsAdjusted = "tag.coins.adjusted";
}
