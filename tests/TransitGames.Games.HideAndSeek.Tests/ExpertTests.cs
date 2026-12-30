using TransitGames.Core.Sessions;
using TransitGames.Core.Games;
using TransitGames.Games.HideAndSeek.Cards;
using TransitGames.Games.HideAndSeek.Curses;
using TransitGames.Games.HideAndSeek.Questions;
using TransitGames.Games.HideAndSeek.Sync;

namespace TransitGames.Games.HideAndSeek.Tests;

public class ExpertTests
{
    private static readonly HiderAnswer Photo = new(Media: new(Guid.NewGuid(), "image/jpeg"));

    private static HideTable Expert(Action<HideAndSeekSettings>? change = null) => new HideTable(change: s =>
    {
        s.ApplyExpertMode(true);
        change?.Invoke(s);
    }).StartGame();

    /// <summary>Puts cards into the hider's hand the way the game does it: as a draw that is kept.</summary>
    private static IReadOnlyList<HandCard> Give(HideTable table, DateTimeOffset at, params (string Id, int Minutes)[] cards)
    {
        var held = cards.Select(c => new HandCard(Guid.NewGuid(), c.Id, c.Minutes)).ToList();
        foreach (var device in table.Devices)
        {
            device.CurrentRound!.Draws.Add(new CardDraw(Guid.Empty, held, held.Count));
        }

        table.Send(HideAndSeekMessages.KeepCards(table.Hider, table.Hider.CreateKeep([.. held.Select(c => c.Id)], [], at)));
        return held;
    }

    private static void Play(HideTable table, HandCard card, DateTimeOffset at, IReadOnlyList<Guid>? discarded = null, HandCard? target = null, QuestionSpec? swapped = null, int? number = null) =>
        table.Send(HideAndSeekMessages.PlayCard(table.Hider, table.Hider.CreatePlay(card, at, new Random(3), discarded, target, swapped, number)));

    private static void AnswerWithCards(HideTable table, AskedQuestion asked, DateTimeOffset at, HiderAnswer answer) =>
        table.Send(HideAndSeekMessages.AnswerQuestion(table.Hider, table.Hider.CreateAnswer(asked, answer, at, new Random(1))));

    private static void AssertSame(HideTable table)
    {
        foreach (var device in table.Devices)
        {
            Assert.Equal(table.Host.Hand, device.Hand);
            Assert.Equal(table.Host.CurrentRound!.Discarded, device.CurrentRound!.Discarded);
            Assert.Equal(table.Host.CurrentRound.Draws.Select(d => d.Id), device.CurrentRound.Draws.Select(d => d.Id));
            Assert.Equal(table.Host.Questions.Select(q => (q.Id, q.Answer)), device.Questions.Select(q => (q.Id, q.Answer)));
        }
    }

    [Theory]
    [InlineData(HideAndSeekPreset.City)]
    [InlineData(HideAndSeekPreset.Expedition)]
    public void The_expert_menu_has_53_complete_questions(HideAndSeekPreset preset)
    {
        var settings = new HideAndSeekSettings();
        settings.ApplyExpertMode(true);
        settings.ApplyPreset(preset);
        var menu = settings.Menu;
        Assert.Equal(53, menu.Questions.Count);
        Assert.Equal(
            [(QuestionCategory.Compare, 21), (QuestionCategory.Radar, 5), (QuestionCategory.Photo, 20), (QuestionCategory.Thermometer, 2), (QuestionCategory.Weather, 5)],
            menu.Categories.Order().Select(c => (c, menu.In(c).Count())));
        Assert.All(menu.In(QuestionCategory.Radar), q => Assert.NotNull(settings.RadarRadius(q)));
        Assert.All(menu.In(QuestionCategory.Thermometer), q => Assert.NotNull(settings.ThermometerDistance(q)));
        Assert.Equal(5, menu.In(QuestionCategory.Weather).Select(q => q.Weather).Distinct().Count());
        Assert.All(menu.Questions, q => Assert.True(q.Category == QuestionCategory.Photo ? q.Input == AnswerInput.Photo : q.Input == AnswerInput.Choice, q.Id));

        // Switching it off brings the normal menu back.
        settings.ApplyExpertMode(false);
        Assert.Equal(76, settings.Menu.Questions.Count);
        Assert.Equal(9, settings.RadarRadiiMeters.Count);
    }

    [Fact]
    public void The_deck_is_complete_in_both_languages()
    {
        var deck = CardDeck.BuiltIn;
        Assert.Equal(4, deck.Find("refusal")!.Count);
        Assert.Contains(deck.Cards, c => c.DiscardAll && c.Curse!.Effect == CurseEffect.Relocate);
        foreach (var card in deck.Cards)
        {
            foreach (var texts in card.Curse is { } curse ? new[] { curse.Title, curse.Text } : [card.Title, card.Text])
            {
                Assert.All(["pl", "en"], language => Assert.False(string.IsNullOrWhiteSpace(texts[language]), card.Id));
            }

            Assert.Equal(card.Curse is { AsksHider: true }, card.Curse?.Text["pl"].Contains("{1}") == true);
            Assert.False(card.Curse is not null && CurseTable.BuiltIn.Curses.Any(c => c.Id == card.Id), $"{card.Id} is also in the dice table");
        }
    }

    [Fact]
    public void A_wrong_guess_brings_twice_as_many_cards()
    {
        var table = Expert();
        var t = table.SeekingStart;
        (int, int) Reward(string id, HiderAnswer answer, DateTimeOffset at) => table.Hider.RewardFor(new AskedQuestion { Id = Guid.NewGuid(), Round = 0, Spec = new QuestionSpec(id), AskedAt = at }, answer);

        foreach (var guess in new[] { "cmp-initial", "radar-1", "thermo-1" })
        {
            Assert.Equal((2, 1), Reward(guess, HiderAnswer.Yes, t));
            Assert.Equal((4, 2), Reward(guess, HiderAnswer.No, t));
        }

        Assert.Equal((2, 1), Reward("weather-wind", HiderAnswer.No, t));
        Assert.Equal((1, 1), Reward("photo-random", Photo, t));
        Assert.Equal((1, 1), Reward("photo-random", HiderAnswer.CannotDo, t));

        table.Roll("combined", t.AddMinutes(1));
        Assert.Equal((4, 3), Reward("radar-1", HiderAnswer.No, t.AddMinutes(2)));
        Assert.Equal((0, 0), Reward("photo-random", Photo, t.AddMinutes(2)));
        Assert.Equal((4, 2), Reward("radar-1", HiderAnswer.No, t)); // asked before
    }

    [Fact]
    public void Cards_are_drawn_with_the_answer_and_the_hider_keeps_some()
    {
        var table = Expert();
        var t = table.SeekingStart;
        AnswerWithCards(table, table.Ask("cmp-initial", t), t.AddMinutes(1), HiderAnswer.No);
        var draw = table.Hider.OpenDraw!;
        Assert.Equal((4, 2), (draw.Cards.Count, draw.Keep));
        AssertSame(table);

        Guid[] all = [.. draw.Cards.Select(c => c.Id)];
        Assert.False(table.Hider.CanKeep(all[..3], []));
        Assert.False(table.Seeker.CanKeep(all[..2], []));
        Assert.False(table.Hider.CanKeep([Guid.NewGuid()], []));
        var keep = HideAndSeekMessages.KeepCards(table.Hider, table.Hider.CreateKeep(all[1..3], [], t.AddMinutes(2)));
        table.Send(keep);
        table.Send(keep); // a second delivery changes nothing
        Assert.Equal(all[1..3], table.Host.Hand.Select(c => c.Id));
        Assert.Equal(2, table.Host.CurrentRound!.Discarded.Count);
        Assert.Null(table.Hider.OpenDraw);
        AssertSame(table);
    }

    [Fact]
    public void The_hand_has_a_limit()
    {
        var table = Expert();
        var t = table.SeekingStart;
        var held = Give(table, t, ("bonus-10", 2), ("bonus-10", 2), ("bonus-15", 3), ("bonus-20", 4), ("swap", 0), ("room", 0));
        AnswerWithCards(table, table.Ask("photo-street", t), t.AddMinutes(1), Photo);
        var card = Assert.Single(table.Hider.OpenDraw!.Cards);
        Assert.False(table.Hider.CanKeep([card.Id], []));
        Assert.True(table.Hider.CanKeep([card.Id], [held[0].Id]));
        Assert.True(table.Hider.CanKeep([], []));
        Assert.Equal(PlayBlock.OpenDraw, table.Hider.CanPlay(held[5], t));
        table.Send(HideAndSeekMessages.KeepCards(table.Hider, table.Hider.CreateKeep([card.Id], [held[0].Id], t.AddMinutes(1))));

        Play(table, held[5], t.AddMinutes(2));
        Assert.Equal(7, table.Hider.HandLimit);
        var extra = table.Hider.OpenDraw!;
        table.Send(HideAndSeekMessages.KeepCards(table.Hider, table.Hider.CreateKeep([extra.Cards[0].Id], [], t.AddMinutes(3))));
        Assert.Equal(6, table.Hider.Hand.Count);
        AssertSame(table);
    }

    [Fact]
    public void A_refused_question_brings_no_cards_and_can_be_asked_again()
    {
        var table = Expert();
        var t = table.SeekingStart;
        var card = Give(table, t, ("refusal", 0))[0];
        Assert.Equal(PlayBlock.NoQuestion, table.Hider.CanPlay(card, t));
        var asked = table.Ask("cmp-initial", t);
        Play(table, card, t.AddMinutes(1));

        Assert.True(table.Seeker.Questions[0].Answer!.Refused);
        Assert.Null(table.Hider.OpenDraw);
        Assert.Empty(table.Hider.Hand);
        var question = table.Seeker.MenuOf(asked)!;
        Assert.Equal(AskBlock.Cooldown, table.Seeker.CanAsk(question, t.AddMinutes(9)).Block);
        Assert.True(table.Seeker.CanAsk(question, t.AddMinutes(10)).IsAllowed);
        AssertSame(table);
    }

    [Fact]
    public void A_swapped_question_is_another_one_of_the_category()
    {
        var table = Expert();
        var t = table.SeekingStart;
        var card = Give(table, t, ("swap", 0))[0];
        var asked = table.Ask("radar-1", t);
        var options = table.Hider.SwapOptions(asked);
        Assert.Equal(["radar-2", "radar-3", "radar-4", "radar-5"], options.Select(o => o.Id));
        Assert.Throws<ArgumentNullException>(() => table.Hider.CreatePlay(card, t, new Random(1)));
        Play(table, card, t.AddMinutes(4), swapped: new QuestionSpec("radar-3", World.At(0, 0), RadiusMeters: 2000));

        var open = table.Seeker.MostUrgentQuestion!;
        Assert.Equal("radar-3", open.Spec.QuestionId);
        Assert.Equal(t.AddMinutes(9), table.Hider.AnswerDeadline(open)); // the time starts again
        Assert.True(table.Seeker.Questions[0].Answer!.Replaced);
        Assert.False(table.Seeker.IsAsked(table.Seeker.MenuOf(asked)!));
        AnswerWithCards(table, open, t.AddMinutes(5), HiderAnswer.Yes);
        Assert.Equal(2, table.Hider.OpenDraw!.Cards.Count);
        AssertSame(table);
    }

    [Fact]
    public void Copies_and_trades()
    {
        var table = Expert();
        var t = table.SeekingStart;
        var held = Give(table, t, ("copy", 0), ("bonus-60", 12), ("trade-large", 0), ("bonus-10", 2), ("bonus-15", 3));
        Assert.Equal(PlayBlock.Bonus, table.Hider.CanPlay(held[1], t));
        Play(table, held[0], t, target: held[1]);
        Assert.Equal(TimeSpan.FromMinutes(12 + 12 + 2 + 3), table.Hider.BonusOf(table.Hider.CurrentRound!));
        Assert.True(table.Hider.Hand[^1].IsCopy);

        Assert.Throws<ArgumentException>(() => table.Hider.CreatePlay(held[2], t, new Random(1), [held[3].Id]));
        Assert.Throws<ArgumentException>(() => table.Hider.CreatePlay(held[2], t, new Random(1), [held[3].Id, held[2].Id]));
        Play(table, held[2], t, [held[3].Id, held[4].Id]);
        Assert.Equal(["bonus-60", "bonus-60"], table.Hider.Hand.Select(c => c.CardId));
        Assert.Equal((3, 3), (table.Hider.OpenDraw!.Cards.Count, table.Hider.OpenDraw.Keep));
        AssertSame(table);
    }

    [Fact]
    public void Bonuses_count_when_the_round_is_over()
    {
        var table = Expert();
        var t = table.SeekingStart;
        Give(table, t, ("bonus-30", 6), ("bonus-random", 10), ("copy", 0));
        Assert.Equal(TimeSpan.FromMinutes(30), table.Seeker.Runs(t.AddMinutes(30))[0].Time);
        table.Find(t.AddMinutes(30));

        // 6 + 10, and the copy that was never played counts as the best of them.
        Assert.All(table.Devices, d => Assert.Equal((TimeSpan.FromMinutes(56), TimeSpan.FromMinutes(26)), (d.Runs(t.AddHours(1))[0].Time, d.Runs(t.AddHours(1))[0].Bonus)));
        Assert.Empty(table.Hider.Hand); // the next hider starts with nothing
        Assert.Null(table.Hider.DecidedWinner(table.Hider.GameEndsAt!.Value.AddMinutes(-1)));
        Assert.Equal("P2", table.Hider.DecidedWinner(table.Hider.GameEndsAt!.Value)!.Name); // hidden until the end
    }

    [Fact]
    public void Fog_leaves_photos_and_radars_until_a_hit()
    {
        var table = Expert();
        var t = table.SeekingStart;
        Play(table, Give(table, t, ("fog", 0))[0], t);
        AskBlock Block(string id, int minutes) => table.Seeker.CanAsk(table.Seeker.Settings.Menu.Find(id)!, t.AddMinutes(minutes)).Block;
        Assert.Equal(AskBlock.Search, Block("cmp-initial", 1));
        Assert.Equal(AskBlock.None, Block("photo-street", 1));

        var radar = table.Ask("radar-1", t.AddMinutes(1));
        Assert.Equal(AskBlock.AlreadyAsked, Block("radar-1", 20)); // not while it is open
        AnswerWithCards(table, radar, t.AddMinutes(2), HiderAnswer.No);
        Assert.Equal((2, 1), (table.Hider.OpenDraw!.Cards.Count, table.Hider.OpenDraw.Keep)); // no penalty
        Assert.Equal(AskBlock.None, Block("radar-1", 11));

        AnswerWithCards(table, table.Ask("radar-1", t.AddMinutes(11)), t.AddMinutes(12), HiderAnswer.Yes);
        Assert.Equal(AskBlock.None, Block("cmp-initial", 13));
        Assert.Equal(AskBlock.AlreadyAsked, Block("radar-1", 30));
        AssertSame(table);
    }

    [Fact]
    public void Curses_from_cards_cost_cards_and_bind_the_seekers()
    {
        var table = Expert();
        var t = table.SeekingStart;
        var held = Give(table, t, ("red-signal", 0), ("bonus-10", 2), ("vehicles", 0), ("stopping-train", 0), ("change-trains", 0), ("bonus-20", 4));
        Play(table, held[2], t, number: 99);
        Assert.Equal(40, table.Seeker.Rolls[0].Number);
        Assert.Contains("40", table.Seeker.CurseOf(table.Seeker.Rolls[0]).LocalizedText(table.Seeker.Settings, table.Seeker.Rolls[0].Number));
        Assert.Equal(AskBlock.Task, table.Seeker.CanAsk(table.Seeker.Settings.Menu.Find("radar-1")!, t.AddMinutes(1)).Block);
        table.Send(HideAndSeekMessages.ReportTask(table.Seeker, new TaskPayload(table.Seeker.Rolls[0].Id, true, t.AddMinutes(2))));

        Play(table, held[0], t.AddMinutes(3), [held[1].Id, held[5].Id]);
        Assert.Equal(new AskStatus(AskBlock.Cursed, t.AddMinutes(3 + 15)), table.Seeker.CanAsk(table.Seeker.Settings.Menu.Find("radar-1")!, t.AddMinutes(4)));

        // The seekers report the stops; each is a card.
        Play(table, held[3], t.AddMinutes(4), [Give(table, t.AddMinutes(4), ("bonus-10", 2))[0].Id]);
        var roll = table.Seeker.Rolls[^1];
        table.Send(HideAndSeekMessages.ReportTask(table.Seeker, new TaskPayload(roll.Id, true, t.AddMinutes(9), table.Seeker.CreateDraw(3, 3, new Random(1)))));
        Assert.Equal((3, 3), (table.Hider.OpenDraw!.Cards.Count, table.Hider.OpenDraw.Keep));
        table.Send(HideAndSeekMessages.KeepCards(table.Hider, table.Hider.CreateKeep([.. table.Hider.OpenDraw.Cards.Select(c => c.Id)], [], t.AddMinutes(10))));

        Play(table, held[4], t.AddMinutes(20));
        Assert.Empty(table.Hider.Hand);
        Assert.Equal(HideAndSeekPhase.Relocating, table.Seeker.Phase(t.AddMinutes(21)));
        AssertSame(table);
    }

    [Fact]
    public void The_deck_never_has_more_cards_than_it_should()
    {
        var table = Expert(s => s.HandLimit = 500);
        var (random, at, shuffled) = (new Random(11), table.SeekingStart, 0);
        for (var i = 0; i < 120; i++)
        {
            var draw = table.Host.CreateDraw(4, 2, random)!;
            shuffled += draw.Shuffled ? 1 : 0;
            foreach (var device in table.Devices)
            {
                if (draw.Shuffled)
                {
                    device.CurrentRound!.Discarded.Clear();
                }

                device.CurrentRound!.Draws.Add(draw);
            }

            // Keep one card every tenth time, so that the hand grows slowly.
            table.Send(HideAndSeekMessages.KeepCards(table.Hider, table.Hider.CreateKeep(i % 10 == 0 && draw.Cards.Count > 0 ? [draw.Cards[0].Id] : [], [], at)));
            var round = table.Hider.CurrentRound!;
            foreach (var group in round.Hand.Select(c => c.CardId).Concat(round.Discarded).GroupBy(id => id))
            {
                Assert.True(group.Count() <= CardDeck.BuiltIn.Find(group.Key)!.Count, group.Key);
            }
        }

        Assert.InRange(shuffled, 3, 20);
        AssertSame(table);
    }

    [Fact]
    public void A_thermometer_is_started_and_read_later()
    {
        var table = Expert();
        var t = table.SeekingStart;
        var question = table.Seeker.Settings.Menu.Find("thermo-1")!;
        table.Send(HideAndSeekMessages.StartThermometer(table.Seeker, table.Seeker.CreateThermometer(question, World.At(-1000, 0), t)));
        var run = table.Hider.Thermometer!;
        Assert.Equal(1000, table.Seeker.ThermometerLeft(run, World.At(0, 0)), 5.0);
        Assert.True(table.Seeker.ThermometerLeft(run, World.At(1010, 0)) <= 0);

        var spec = new QuestionSpec("thermo-1", World.At(1010, 0), RadiusMeters: 2000, From: run.From);
        table.Ask("thermo-1", t.AddMinutes(20), spec);
        Assert.All(table.Devices, d => Assert.Null(d.Thermometer));
        var geometry = new QuestionGeometry(World.Area, World.Stations);
        Assert.Equal(HiderAnswer.Yes, geometry.Suggest(question, spec, World.At(2000, 3000), null));
        Assert.Equal(HiderAnswer.No, geometry.Suggest(question, spec, World.At(-10, 3000), null));
    }

    [Fact]
    public void The_random_spot_is_fixed_and_inside_the_zone()
    {
        var random = new Random(4);
        var spots = Enumerable.Range(0, 2000).Select(_ =>
        {
            var bytes = new byte[16];
            random.NextBytes(bytes);
            return new Guid(bytes);
        }).Select(id => (Id: id, Spot: RandomSpot.For(id, 400))).ToList();
        Assert.All(spots, s => Assert.Equal(s.Spot, RandomSpot.For(s.Id, 400)));
        Assert.All(spots, s => Assert.InRange(s.Spot.DistanceMeters, 10, 400));
        Assert.All(spots, s => Assert.Equal(s.Spot.DistanceMeters, s.Spot.From(World.At(0, 0)).DistanceTo(World.At(0, 0)), 3.0));
        Assert.Equal(8, spots.Select(s => s.Spot.Direction).Distinct().Count());
        Assert.All(spots.GroupBy(s => s.Spot.Direction), g => Assert.InRange(g.Count(), 180, 330));
        Assert.All(spots.GroupBy(s => s.Spot.Facing), g => Assert.InRange(g.Count(), 180, 330));
        Assert.All(Enumerable.Range(0, 8), d => Assert.Equal(d, RandomSpot.DirectionTo(World.At(0, 0), new RandomSpot(d, 300, 0).From(World.At(0, 0)))));
    }

    [Fact]
    public void An_expert_game_survives_a_restart()
    {
        var table = Expert();
        var t = table.SeekingStart;
        Give(table, t, ("bonus-30", 6), ("refusal", 0));
        AnswerWithCards(table, table.Ask("cmp-initial", t), t.AddMinutes(1), HiderAnswer.No);
        IGameModule module = new HideAndSeekModule();
        var restored = (HideAndSeekSession)module.RestoreSession(table.Hider.CreateSnapshot(t.AddMinutes(2)));
        Assert.True(restored.IsExpert);
        Assert.Equal(53, restored.Settings.Menu.Questions.Count);
        Assert.Equal(table.Hider.Hand, restored.Hand);
        Assert.Equal(table.Hider.OpenDraw!.Cards, restored.OpenDraw!.Cards);
    }
}
