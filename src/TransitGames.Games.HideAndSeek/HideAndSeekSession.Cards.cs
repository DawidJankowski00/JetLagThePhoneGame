using TransitGames.Core.Events;
using TransitGames.Core.Geography;
using TransitGames.Games.HideAndSeek.Cards;
using TransitGames.Games.HideAndSeek.Curses;
using TransitGames.Games.HideAndSeek.Questions;
using TransitGames.Games.HideAndSeek.Resources;
using TransitGames.Games.HideAndSeek.Sync;

namespace TransitGames.Games.HideAndSeek;

/// <summary>Why a card cannot be played now.</summary>
public enum PlayBlock
{
    None,
    NotHider,
    WrongPhase,

    /// <summary>A bonus is not played: it counts when the round ends.</summary>
    Bonus,

    /// <summary>First choose from the cards already drawn.</summary>
    OpenDraw,

    /// <summary>It needs a question waiting for an answer.</summary>
    NoQuestion,

    /// <summary>The hider moves away with it, which would make an open question pointless.</summary>
    OpenQuestion,

    /// <summary>No other question of the category is left.</summary>
    NothingToSwap,

    /// <summary>No other card to copy, or too few to pay with.</summary>
    TooFewCards,

    /// <summary>The same disruption is still on.</summary>
    StillActive,
}

/// <summary>Expert mode: cards of the hider instead of coins and dice, and the seekers' thermometer.</summary>
public sealed partial class HideAndSeekSession
{
    public bool IsExpert => Settings.ExpertMode;

    /// <summary>The hand of this round. Only the hider's screen shows what is in it.</summary>
    public IReadOnlyList<HandCard> Hand => CurrentRound?.Hand ?? [];

    /// <summary>Drawn cards the hider has to choose from first.</summary>
    public CardDraw? OpenDraw => CurrentRound is { FoundAt: null, Draws: [var first, ..] } ? first : null;

    public int HandLimit => Settings.HandLimit + (CurrentRound?.ExtraRoom ?? 0);

    // ---- Score -----------------------------------------------------------------------------------------------

    /// <summary>
    /// Bonuses in the hand of a round. A copy card that was never played counts as a copy of the best bonus.
    /// </summary>
    public TimeSpan BonusOf(HidingRound round)
    {
        var best = round.Hand.Select(c => c.Minutes).DefaultIfEmpty().Max();
        return TimeSpan.FromMinutes(round.Hand.Sum(c => Settings.Deck.Find(c.CardId)?.Kind == CardKind.Copy ? best : c.Minutes));
    }

    /// <summary>What a round is worth: the hidden time, and the bonuses once it is over.</summary>
    public TimeSpan ScoreOf(HidingRound round, DateTimeOffset now) =>
        HiddenFor(round, now) + (IsOver(round, now) ? BonusOf(round) : TimeSpan.Zero);

    private bool IsOver(HidingRound round, DateTimeOffset now) => round.FoundAt is not null || Phase(now) == HideAndSeekPhase.GameOver;

    // ---- Drawing ---------------------------------------------------------------------------------------------

    /// <summary>
    /// What a question brings the hider: how many cards are drawn and how many of them stay. A "no" doubles both,
    /// except for photos and the weather, which are not guesses.
    /// </summary>
    public (int Draw, int Keep) RewardFor(AskedQuestion asked, HiderAnswer answer)
    {
        if (answer.IsWithdrawn || MenuOf(asked) is not { } question)
        {
            return (0, 0);
        }

        var before = State.Rolls.Where(r => r.Round == asked.Round && r.At <= asked.AskedAt).ToList();
        var searching = before.Any(r => CurseOf(r).Effect == CurseEffect.OnlyUntilHit && !IsHitBetween(r.At, asked.AskedAt));
        var (draw, keep) = question.Category switch
        {
            QuestionCategory.Photo => (1, 1),
            QuestionCategory.Weather => (2, 1),
            _ => answer.IsYes == false && !searching ? (4, 2) : (2, 1),
        };
        if (IsDoubled(asked))
        {
            (draw, keep) = (draw * 2, keep * 2);
        }

        if (before.Any(r => CurseOf(r).Effect == CurseEffect.KeepMore))
        {
            (draw, keep) = question.Category == QuestionCategory.Photo ? (0, 0) : (draw, Math.Min(draw, keep + 1));
        }

        return (draw, keep);
    }

    private bool IsHitBetween(DateTimeOffset from, DateTimeOffset to) =>
        Questions.Any(q => q.AskedAt >= from && q.AnsweredAt <= to && q.Answer?.IsYes == true && MenuOf(q)?.Category == QuestionCategory.Radar);

    /// <summary>Takes cards from the deck of the round; it is shuffled again when too few are left.</summary>
    public CardDraw? CreateDraw(int count, int keep, Random random)
    {
        if (!IsExpert || count <= 0 || CurrentRound is not { } round)
        {
            return null;
        }

        var held = round.Hand.Where(c => !c.IsCopy).Concat(round.Draws.SelectMany(d => d.Cards)).Select(c => c.CardId).ToList();
        var deck = Remaining(held.Concat(round.Discarded));
        var shuffled = deck.Count < count;
        if (shuffled)
        {
            deck = Remaining(held);
        }

        var cards = new List<HandCard>();
        for (var i = 0; i < count && deck.Count > 0; i++)
        {
            var index = random.Next(deck.Count);
            var card = deck[index];
            deck.RemoveAt(index);
            var pips = card.Kind == CardKind.RandomBonus ? random.Next(1, 7) : 1;
            cards.Add(new HandCard(Guid.NewGuid(), card.Id, card.IsBonus ? Settings.BonusMinutes(card.Minutes * pips) : 0));
        }

        return new CardDraw(Guid.NewGuid(), cards, Math.Min(keep, cards.Count), shuffled);

        List<CardDefinition> Remaining(IEnumerable<string> gone)
        {
            var counts = gone.GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
            return [.. Settings.Deck.Cards.SelectMany(c => Enumerable.Repeat(c, Math.Max(0, c.Count - counts.GetValueOrDefault(c.Id))))];
        }
    }

    public AnswerPayload CreateAnswer(AskedQuestion asked, HiderAnswer answer, DateTimeOffset at, Random random)
    {
        var (draw, keep) = IsExpert ? RewardFor(asked, answer) : default;
        return new AnswerPayload(asked.Id, answer, at, CreateDraw(draw, keep, random));
    }

    /// <summary>Whether the hider may keep these cards of the open draw when they throw away <paramref name="discarded"/> from the hand.</summary>
    public bool CanKeep(IReadOnlyCollection<Guid> kept, IReadOnlyCollection<Guid> discarded) =>
        IsHider && OpenDraw is { } draw
        && kept.Count <= draw.Keep && kept.All(id => draw.Cards.Any(c => c.Id == id))
        && discarded.All(id => Hand.Any(c => c.Id == id))
        && Hand.Count - discarded.Count + kept.Count <= HandLimit;

    public KeepPayload CreateKeep(IReadOnlyList<Guid> kept, IReadOnlyList<Guid> discarded, DateTimeOffset now) =>
        CanKeep(kept, discarded)
            ? new KeepPayload(CurrentRound!.Index, OpenDraw!.Id, kept, discarded, now)
            : throw new InvalidOperationException("These cards cannot be kept.");

    // ---- Playing ---------------------------------------------------------------------------------------------

    public PlayBlock CanPlay(HandCard held, DateTimeOffset now)
    {
        if (!IsHider)
        {
            return PlayBlock.NotHider;
        }

        if (Settings.Deck.Find(held.CardId) is not { IsBonus: false } card)
        {
            return PlayBlock.Bonus;
        }

        if (OpenDraw is not null)
        {
            return PlayBlock.OpenDraw;
        }

        if (Phase(now) != HideAndSeekPhase.Seeking)
        {
            return PlayBlock.WrongPhase;
        }

        var others = Hand.Count - 1;
        return card.Kind switch
        {
            CardKind.Refusal => MostUrgentQuestion is null ? PlayBlock.NoQuestion : PlayBlock.None,
            CardKind.Swap => MostUrgentQuestion is not { } open ? PlayBlock.NoQuestion : SwapOptions(open).Count == 0 ? PlayBlock.NothingToSwap : PlayBlock.None,
            CardKind.Copy => CopyTargets(held).Count == 0 ? PlayBlock.TooFewCards : PlayBlock.None,
            CardKind.Curse when card.Curse!.Effect == CurseEffect.Relocate && Questions.Any(q => !q.IsAnswered) => PlayBlock.OpenQuestion,
            CardKind.Curse when card.Curse!.Effect is CurseEffect.OnlyUntilHit or CurseEffect.KeepMore && ActiveCurses(now).Any(c => c.Curse.Effect == card.Curse.Effect) => PlayBlock.StillActive,
            _ => others < card.Discard ? PlayBlock.TooFewCards : PlayBlock.None,
        };
    }

    /// <summary>Questions that can take the place of <paramref name="open"/>.</summary>
    public IReadOnlyList<MenuQuestion> SwapOptions(AskedQuestion open) => MenuOf(open) is not { } question
        ? []
        : [.. Settings.Menu.In(question.Category).Where(q => q.Id != question.Id && !IsAsked(q))];

    public IReadOnlyList<HandCard> CopyTargets(HandCard held) =>
        [.. Hand.Where(c => c.Id != held.Id && Settings.Deck.Find(c.CardId)?.Kind != CardKind.Copy)];

    /// <param name="discarded">The cards it costs (ignored when it costs the whole hand).</param>
    /// <param name="target">The card to copy.</param>
    /// <param name="swapped">The question that takes the place of the open one.</param>
    /// <param name="number">For curses with <see cref="CurseDefinition.MaxNumber"/>.</param>
    public PlayPayload CreatePlay(
        HandCard held, DateTimeOffset now, Random random, IReadOnlyList<Guid>? discarded = null, HandCard? target = null, QuestionSpec? swapped = null, int? number = null)
    {
        if (CanPlay(held, now) is var block and not PlayBlock.None)
        {
            throw new InvalidOperationException($"Cannot play this card now: {block}.");
        }

        var card = Settings.Deck.Find(held.CardId)!;
        discarded = card.DiscardAll ? [.. Hand.Where(c => c.Id != held.Id).Select(c => c.Id)] : discarded ?? [];
        if (!card.DiscardAll && (discarded.Count != card.Discard || discarded.Contains(held.Id) || discarded.Distinct().Count() != discarded.Count))
        {
            throw new ArgumentException($"The card costs {card.Discard} others.", nameof(discarded));
        }

        var copy = card.Kind == CardKind.Copy ? target ?? throw new ArgumentNullException(nameof(target)) : null;
        return new PlayPayload(
            CurrentRound!.Index,
            Guid.NewGuid(),
            held.Id,
            discarded,
            now,
            QuestionId: card.Kind is CardKind.Refusal or CardKind.Swap ? MostUrgentQuestion!.Id : null,
            Swapped: card.Kind == CardKind.Swap ? swapped ?? throw new ArgumentNullException(nameof(swapped)) : null,
            Copy: copy is null ? null : copy with { Id = Guid.NewGuid(), IsCopy = true },
            Draw: CreateDraw(card.Draw, card.Draw, random),
            Number: card.Curse is { AsksHider: true, MaxNumber: var max } ? Math.Clamp(number ?? 1, 1, max) : null);
    }

    public void ApplyKeep(KeepPayload payload, Guid? senderId)
    {
        if (CurrentRound is not { FoundAt: null } round || payload.Round != round.Index || senderId != round.HiderId
            || round.Draws.FirstOrDefault(d => d.Id == payload.DrawId) is not { } draw)
        {
            return;
        }

        Mutate(_ =>
        {
            round.Draws.Remove(draw);
            Discard(round, payload.Discarded);
            round.Hand.AddRange(draw.Cards.Where(c => payload.Kept.Contains(c.Id)));
            round.Discarded.AddRange(draw.Cards.Where(c => !payload.Kept.Contains(c.Id)).Select(c => c.CardId));
        });
    }

    public void ApplyPlay(PlayPayload payload, Guid? senderId)
    {
        if (CurrentRound is not { FoundAt: null } round || payload.Round != round.Index || senderId != round.HiderId
            || round.Hand.FirstOrDefault(c => c.Id == payload.CardId) is not { } held || Settings.Deck.Find(held.CardId) is not { } card)
        {
            return;
        }

        var open = payload.QuestionId is { } id ? State.Questions.FindIndex(q => q.Id == id && !q.IsAnswered) : -1;
        if (card.Kind is CardKind.Refusal or CardKind.Swap && open < 0)
        {
            return;
        }

        Mutate(s =>
        {
            Discard(round, [held.Id, .. payload.Discarded]);
            AddDraw(round, payload.Draw);
            switch (card.Kind)
            {
                case CardKind.Refusal:
                    s.Questions[open] = s.Questions[open] with { Answer = new HiderAnswer(Refused: true), AnsweredAt = payload.At };
                    break;
                case CardKind.Swap when payload.Swapped is { } spec:
                    s.Questions[open] = s.Questions[open] with { Answer = new HiderAnswer(Replaced: true), AnsweredAt = payload.At };
                    s.Questions.Add(new AskedQuestion { Id = payload.Id, Round = round.Index, Spec = spec, AskedAt = payload.At });
                    break;
                case CardKind.Copy when payload.Copy is { } copy:
                    round.Hand.Add(copy);
                    break;
                case CardKind.Room:
                    round.ExtraRoom++;
                    break;
            }
        });

        if (card.Curse is { } curse)
        {
            AddRoll(new CurseRoll { Id = payload.Id, Round = round.Index, At = payload.At, CurseId = card.Id, Number = payload.Number }, curse,
                string.Format(HideAndSeekStrings.EventCurseCardFormat, curse.LocalizedTitle));
            return;
        }

        var isAboutQuestion = open >= 0 && MenuOf(State.Questions[open]) is not null;
        Raise(GameEvent.Create(
            Id,
            payload.At,
            isAboutQuestion ? HideAndSeekEvents.QuestionAnswered : HideAndSeekEvents.CardPlayed,
            isAboutQuestion ? HideAndSeekTexts.Question(MenuOf(State.Questions[open])!, State.Questions[open].Spec) : HideAndSeekStrings.EventCardPlayed,
            isAboutQuestion ? card.LocalizedTitle : null,
            actorRoleId: HideAndSeekRoles.Hider));
    }

    private static void AddDraw(HidingRound round, CardDraw? draw)
    {
        if (draw is null || round.Draws.Any(d => d.Id == draw.Id))
        {
            return;
        }

        if (draw.Shuffled)
        {
            round.Discarded.Clear();
        }

        round.Draws.Add(draw);
    }

    private static void Discard(HidingRound round, IReadOnlyCollection<Guid> ids)
    {
        round.Discarded.AddRange(round.Hand.Where(c => ids.Contains(c.Id) && !c.IsCopy).Select(c => c.CardId));
        round.Hand.RemoveAll(c => ids.Contains(c.Id));
    }

    // ---- Thermometer -----------------------------------------------------------------------------------------

    public ThermometerRun? Thermometer => CurrentRound is { FoundAt: null } round ? round.Thermometer : null;

    /// <summary>How far the seekers still have to go from where they started; zero or less: they can ask.</summary>
    public double ThermometerLeft(ThermometerRun run, GeoPoint here) =>
        (Settings.Menu.Find(run.QuestionId) is { } question ? Settings.ThermometerDistance(question) ?? 0 : 0) - run.From.DistanceTo(here);

    public ThermometerPayload CreateThermometer(MenuQuestion question, GeoPoint from, DateTimeOffset now) =>
        question.Kind == QuestionKind.CameCloser && CanAsk(question, now).IsAllowed
            ? new ThermometerPayload(CurrentRound!.Index, question.Id, from, now)
            : throw new InvalidOperationException("Cannot start a thermometer now.");

    public void ApplyThermometer(ThermometerPayload payload, Guid? senderId)
    {
        if (CurrentRound is not { FoundAt: null } round || payload.Round != round.Index || senderId == round.HiderId
            || Settings.Menu.Find(payload.QuestionId) is not { } question || round.Thermometer?.At >= payload.At)
        {
            return;
        }

        Mutate(_ => round.Thermometer = new ThermometerRun(payload.QuestionId, payload.From, payload.At));
        Raise(GameEvent.Create(
            Id, payload.At, HideAndSeekEvents.ThermometerStarted, HideAndSeekStrings.EventThermometer,
            HideAndSeekTexts.Distance(Settings.ThermometerDistance(question) ?? 0), payload.From, HideAndSeekRoles.Seeker));
    }
}
