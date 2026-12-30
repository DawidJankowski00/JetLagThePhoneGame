using System.Globalization;
using System.Text.Json;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Core.Sync;
using TransitGames.Games.RegionRally.Challenges;
using TransitGames.Games.RegionRally.Resources;
using TransitGames.Games.RegionRally.Sync;
using TransitGames.Games.RegionRally.Tools;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Regions;

namespace TransitGames.Games.RegionRally.Tests;

/// <summary>A strip of three rows and several columns of fields; the race goes from the west to the east.</summary>
internal sealed class Table
{
    public static readonly DateTimeOffset Start = new(2027, 5, 3, 8, 0, 0, TimeSpan.Zero);

    private static readonly GameArea Area = GameArea.FromVertices("T", [new(52.2, 21), new(52.2, 21.16), new(52.25, 21.16), new(52.25, 21)]);

    public Table(Action<RegionRallySettings>? change = null)
    {
        Settings = new RegionRallySettings { TimeZoneId = "UTC", Regions = [.. RegionBuilder.Grid(Area, 18)] };
        var (from, to) = RallyRoute.FarthestPair(Settings.Map, Settings.Regions)!.Value;
        Settings.Start = new RallyPoint(from.Id, from.Name, from.Center);
        Settings.Finish = new RallyPoint(to.Id, to.Name, to.Center);
        Settings.Traits = RallyRoute.TraitsOf(Settings.Map, Settings.Regions, [], TransitModes.Rail);
        Settings.ChallengeOrder = [.. RallyChallenges.BuiltIn.Select(c => c.Id)];
        change?.Invoke(Settings);
        Way = RallyRoute.Between(Settings.Map, from.Id, to.Id);
        Session = Create(Teams.First);
        Session.ApplySecret(new TeamSecret(Guid.Parse("11111111-1111-1111-1111-111111111111"), Start));
    }

    public RegionRallySettings Settings { get; }

    public IReadOnlyList<Region> Way { get; }

    public RegionRallySession Session { get; }

    public Board Board => Session.Board;

    public RegionRallySession Create(string team, Guid? id = null)
    {
        var session = (RegionRallySession)new RegionRallyModule().CreateSession(Settings, team, id ?? Guid.NewGuid());
        session.Start(Start);
        session.ApplyStart(Start);
        return session;
    }

    public static DateTimeOffset At(double minute) => Start.AddMinutes(minute);

    public MoveProblem Play(Move move)
    {
        Session.Apply(move);
        return Board.Log.Single(o => o.Move.Id == move.Id).Problem;
    }

    public MoveProblem Enter(string team, double minute, int step) => Play(new EnterMove(Way[step].Id) { Id = Guid.NewGuid(), Team = team, At = At(minute) });

    public MoveProblem Do(string team, double minute, string challenge, bool success = true) =>
        Play(new ResultMove(challenge, Board.Of(team).RegionId, success) { Id = Guid.NewGuid(), Team = team, At = At(minute) });

    /// <summary>Gives the team a card by doing a challenge; the key names the first card of the draw.</summary>
    public string Card(string team, double minute)
    {
        Assert.Equal(MoveProblem.None, Do(team, minute, Board.Slots.First(s => !Board.Of(team).Waits.ContainsKey(s))));
        var draw = Board.PendingDraw(team)!;
        Assert.Equal(MoveProblem.None, Play(new PickMove(draw.Id, draw.Taken, 0) { Id = Guid.NewGuid(), Team = team, At = At(minute + 0.1) }));
        return Board.Of(team).Hand[^1];
    }

    /// <summary>Plays any card: the rival does not know what was drawn, so the board believes the player.</summary>
    public MoveProblem Use(string team, double minute, string key, string card, string? region = null, Guid? id = null) =>
        Play(new PlayMove(key, card, region) { Id = id ?? Guid.NewGuid(), Team = team, At = At(minute) });

    public MoveProblem Choose(string team, double minute, Guid play, string value) => Play(new ChooseMove(play, value) { Id = Guid.NewGuid(), Team = team, At = At(minute) });
}

public class BoardTests
{
    private const string A = Teams.First;
    private const string B = Teams.Second;

    [Fact]
    public void A_region_can_be_left_only_when_it_is_open()
    {
        var table = new Table();
        Assert.Equal(MoveProblem.Locked, table.Enter(A, 5, 1));
        Assert.True(table.Board.Of(A).IsOutside);
        Assert.Equal(1, table.Board.Of(A).Escapes);
        Assert.Equal(MoveProblem.Outside, table.Do(A, 6, table.Board.Slots[0]));
        Assert.Equal(MoveProblem.None, table.Enter(A, 7, 0)); // back
        Assert.Equal(MoveProblem.None, table.Do(A, 8, table.Board.Slots[0]));
        Assert.Equal(MoveProblem.None, table.Enter(A, 9, 1));
        Assert.Equal(table.Way[1].Id, table.Board.Of(A).RegionId);
        Assert.False(table.Board.Of(B).IsHereOpen); // everybody opens for themselves
    }

    [Fact]
    public void A_done_challenge_leaves_the_board_for_both_and_the_slower_team_gets_no_reward()
    {
        var table = new Table();
        var first = table.Board.Slots[1];
        Assert.Equal(MoveProblem.None, table.Do(A, 5, first));
        Assert.DoesNotContain(first, table.Board.Slots);
        Assert.Equal(RegionRallySettings.BoardSize, table.Board.Slots.Distinct().Count());
        Assert.NotNull(table.Board.PendingDraw(A));
        Assert.Equal(MoveProblem.None, table.Do(B, 10, first));
        Assert.True(table.Board.Of(B).IsHereOpen);
        Assert.Null(table.Board.PendingDraw(B));
        Assert.Contains(table.Board.Facts, f => f.Kind == FactKind.DoneSecond && f.Team == B);

        var late = new Table();
        late.Do(A, 5, first);
        Assert.Equal(MoveProblem.NotOnBoard, late.Do(B, 5 + late.Settings.Grace.TotalMinutes + 1, first));
    }

    [Fact]
    public void An_earlier_move_that_arrives_late_takes_the_reward_over()
    {
        var table = new Table();
        var challenge = table.Board.Slots[0];
        table.Do(A, 10, challenge);
        Assert.NotNull(table.Board.PendingDraw(A));
        table.Do(B, 8, challenge); // was in a tunnel
        Assert.Null(table.Board.PendingDraw(A));
        Assert.NotNull(table.Board.PendingDraw(B));
        Assert.True(table.Board.Of(A).IsHereOpen);
    }

    [Fact]
    public void After_a_failure_the_team_waits_and_a_riddle_has_one_try()
    {
        var table = new Table(s =>
        {
            s.RetryPercent = 100;
            s.ChallengeOrder = ["skipping-stone", "bridge-riddle", "four-dogs", "sound-of-place", "lonely-platform", "word-for-word", "travellers-list"];
        });
        table.Do(A, 1, "skipping-stone", false);
        Assert.Equal(MoveProblem.MustWait, table.Do(A, 5, "skipping-stone"));
        Assert.Equal(MoveProblem.None, table.Do(B, 5.5, "skipping-stone", false)); // the rival has its own waiting time
        Assert.Equal(MoveProblem.None, table.Do(A, 6, "skipping-stone"));
        table.Do(A, 7, "bridge-riddle", false);
        Assert.Equal(MoveProblem.MustWait, table.Do(A, 300, "bridge-riddle"));
    }

    [Fact]
    public void The_board_always_has_two_challenges_for_any_region()
    {
        // The worst order: all that need a special place first.
        var table = new Table(s => s.ChallengeOrder = [.. RallyChallenges.BuiltIn.OrderBy(c => c.Anywhere).Select(c => c.Id)]);
        for (var i = 0; i < 60; i++)
        {
            Assert.True(table.Board.Slots.Count(s => table.Session.ChallengeOf(s)!.Anywhere) >= 2);
            Assert.Equal(5, table.Board.Slots.Distinct().Count());
            table.Do(A, i + 1, table.Board.Slots.First(s => table.Session.ChallengeOf(s)!.Anywhere));
        }
    }

    [Fact]
    public void One_card_of_every_round_is_kept_and_a_hand_holds_five()
    {
        var table = new Table();
        for (var i = 0; i < 5; i++)
        {
            table.Card(A, 10 * i + 1);
        }

        table.Do(A, 60, table.Board.Slots[0]);
        var draw = table.Board.PendingDraw(A)!;
        PickMove Pick(int? index, double minute) => new(draw.Id, 0, index) { Id = Guid.NewGuid(), Team = A, At = Table.At(minute) };
        Assert.Equal(MoveProblem.HandFull, table.Play(Pick(0, 61)));
        Assert.Equal(MoveProblem.None, table.Play(new DiscardMove(table.Board.Of(A).Hand[0]) { Id = Guid.NewGuid(), Team = A, At = Table.At(62) }));
        Assert.Equal(MoveProblem.None, table.Play(Pick(0, 63)));
        Assert.Equal(MoveProblem.TeammateWasFirst, table.Play(Pick(0, 64)));
        Assert.Equal(5, table.Board.Of(A).Hand.Count);
        Assert.Null(table.Board.PendingDraw(A));
    }

    [Fact]
    public void Expresses_run_out_and_passes_ask_for_their_condition()
    {
        var table = new Table();
        var (one, two, three) = (table.Card(A, 1), table.Card(A, 2), table.Card(A, 3));
        Assert.Equal(MoveProblem.None, table.Use(A, 5, one, "express-short"));
        Assert.True(table.Board.Of(A).IsOnExpress(Table.At(14)));
        Assert.False(table.Board.Of(A).IsOnExpress(Table.At(16)));
        Assert.Equal(MoveProblem.AlreadyActive, table.Use(A, 6, two, "express-long"));
        table.Enter(A, 20, 1);
        Assert.Equal(MoveProblem.Condition, table.Use(A, 21, two, "pass-rival"));
        table.Do(B, 22, table.Board.Slots[0]);
        table.Enter(B, 23, 1);
        table.Do(B, 24, table.Board.Slots[0]);
        Assert.Equal(MoveProblem.None, table.Use(A, 25, two, "pass-rival"));
        Assert.True(table.Board.Of(A).IsHereOpen);
        Assert.Equal(MoveProblem.AlreadyOpen, table.Use(A, 26, three, "pass-any"));
    }

    [Fact]
    public void A_condition_no_region_meets_is_replaced()
    {
        // Without stations every region counts as one with fast trains.
        var table = new Table();
        Assert.Equal(RegionCondition.RivalOpened, table.Settings.Effective(RegionCondition.NoFastRail));
        Assert.False(table.Board.Meets(A, RegionCondition.NoFastRail, table.Way[0].Id));
        table.Do(B, 1, table.Board.Slots[0]);
        Assert.True(table.Board.Meets(A, RegionCondition.NoFastRail, table.Way[0].Id));
    }

    [Fact]
    public void A_multiplier_repeats_the_whole_draw_in_that_region_only()
    {
        var table = new Table();
        var key = table.Card(A, 1);
        table.Do(B, 2, table.Board.Slots[0]);
        Assert.Equal(MoveProblem.None, table.Use(A, 3, key, "triple"));
        table.Do(A, 4, table.Board.Slots[0]);
        Assert.Equal(3, table.Board.PendingDraw(A)!.Rounds);
        Assert.Null(table.Board.Of(A).Multiplier);
    }

    [Fact]
    public void Cards_are_taken_lost_and_sent_back()
    {
        var table = new Table();
        var (mine, back) = (table.Card(A, 1), table.Card(B, 2));
        var other = table.Card(B, 3);
        Assert.Equal(MoveProblem.None, table.Use(A, 4, mine, "swapped-bag"));
        Assert.Single(table.Board.Of(A).Hand);
        var left = Assert.Single(table.Board.Of(B).Hand);
        Assert.Equal(MoveProblem.None, table.Use(B, 5, left, "return"));

        // The card came back, and one of the (now empty) hand of A could not be taken.
        Assert.Empty(table.Board.Of(A).Hand);
        Assert.Equal(left == back ? other : back, Assert.Single(table.Board.Of(B).Hand));

        var late = new Table();
        var card = late.Card(A, 1);
        var (b1, b2) = (late.Card(B, 2), late.Card(B, 3));
        late.Use(A, 4, card, "lost-bag");
        Assert.Single(late.Board.Of(B).Hand);
        Assert.Equal(MoveProblem.NothingToReturn, late.Use(B, 40, late.Board.Of(B).Hand[0], "return"));
        Assert.NotEqual(b1, b2);
    }

    [Fact]
    public void Looking_at_a_hand_waits_for_the_choice()
    {
        var table = new Table();
        var mine = table.Card(A, 1);
        var (b1, b2) = (table.Card(B, 2), table.Card(B, 3));
        var play = Guid.NewGuid();
        table.Use(A, 4, mine, "chosen-bag", id: play);
        Assert.Equal([b1, b2], table.Board.PendingChoice(A)!.Choice!);
        Assert.Equal([b1, b2], table.Board.OwedTo(A));
        Assert.Equal(MoveProblem.TeammateWasFirst, table.Choose(B, 5, play, b1));
        Assert.Equal(MoveProblem.None, table.Choose(A, 5, play, b2));
        Assert.Equal(b2, Assert.Single(table.Board.Of(A).Hand));
        Assert.Null(table.Board.PendingChoice(A));

        // Nothing is left to choose when the rival has played everything meanwhile.
        var second = new Table();
        mine = second.Card(A, 1);
        b1 = second.Card(B, 2);
        second.Use(A, 3, mine, "chosen-bag");
        second.Use(B, 4, b1, "lost-bag");
        second.Play(new DiscardMove(b1) { Id = Guid.NewGuid(), Team = B, At = Table.At(5) });
        Assert.Null(second.Board.PendingChoice(A));
    }

    [Fact]
    public void A_ticket_check_takes_the_hand_and_opens_the_region()
    {
        var table = new Table();
        table.Card(B, 1);
        table.Card(B, 2);
        var back = table.Card(B, 3);
        var mine = table.Card(A, 4);
        table.Enter(A, 5, 1);
        Assert.Equal(MoveProblem.None, table.Use(A, 6, mine, "ticket-check"));
        Assert.True(table.Board.Of(A).IsHereOpen);
        Assert.Equal(3, table.Board.Of(A).Hand.Count);
        Assert.Empty(table.Board.Of(B).Hand);
        Assert.Equal(MoveProblem.NoSuchCard, table.Use(B, 7, back, "return")); // gone with the rest
    }

    [Fact]
    public void Regions_can_be_guarded_by_a_roof_a_companion_and_diverted_cargo()
    {
        var table = new Table();
        var keys = Enumerable.Range(0, 4).Select(i => table.Card(A, 1 + i)).ToList();
        Assert.Equal(MoveProblem.RivalIsThere, table.Use(A, 10, keys[0], "diverted-cargo", table.Way[0].Id));
        Assert.Equal(MoveProblem.None, table.Use(A, 10, keys[0], "diverted-cargo", table.Way[1].Id));
        Assert.Equal(MoveProblem.None, table.Use(A, 11, keys[1], "companion", table.Way[2].Id));
        table.Do(B, 12, table.Board.Slots[0]);
        table.Enter(B, 13, 1);
        var draws = table.Board.PendingDraw(A);
        table.Do(B, 14, table.Board.Slots[0]);
        Assert.Null(draws);
        Assert.NotNull(table.Board.PendingDraw(A)); // the reward of B

        table.Enter(A, 15, 1);
        table.Do(A, 16, table.Board.Slots[0]);
        table.Enter(A, 17, 2);
        table.Enter(B, 18, 2);
        table.Do(B, 19, table.Board.Slots[0]);
        Assert.Equal(MoveProblem.Locked, table.Enter(B, 20, 3)); // A is still there
        table.Enter(B, 21, 2);
        table.Do(A, 22, table.Board.Slots[0]);
        Assert.Equal(MoveProblem.None, table.Enter(A, 23, 3));
        Assert.Equal(MoveProblem.None, table.Enter(B, 24, 3));
    }

    [Fact]
    public void A_leaky_roof_throws_a_coin_every_hour_even_when_nobody_moves()
    {
        var table = new Table();
        var key = table.Card(A, 1);
        for (var i = 0; i < 4; i++)
        {
            table.Card(B, 2 + i);
        }

        table.Use(A, 10, key, "leaky-roof", table.Way[1].Id);
        table.Enter(B, 20, 1);
        Assert.Equal(Table.At(80), table.Board.NextByItself);
        table.Session.Tick(Table.At(79));
        Assert.DoesNotContain(table.Board.Facts, f => f.Kind is FactKind.CardLost or FactKind.CardKept);
        table.Session.Tick(Table.At(261));
        var coins = table.Board.Facts.Where(f => f.Kind is FactKind.CardLost or FactKind.CardKept).ToList();
        Assert.Equal(4, coins.Count);
        Assert.Equal(4 - coins.Count(c => c.Kind == FactKind.CardLost), table.Board.Of(B).Hand.Count);
    }

    [Fact]
    public void Challenges_can_be_closed_switched_repeated_and_shared()
    {
        var table = new Table();
        var keys = Enumerable.Range(0, 4).Select(i => table.Card(A, 1 + i)).ToList();
        var newest = table.Board.Slots[table.Board.NewestSlot];
        table.Use(A, 10, keys[0], "closed-track");
        Assert.Equal(MoveProblem.ClosedByRival, table.Do(B, 11, newest));

        var play = Guid.NewGuid();
        table.Use(A, 12, keys[1], "switch-track", id: play);
        var wanted = table.Board.PendingChoice(A)!.Choice![2];
        Assert.Equal(MoveProblem.None, table.Choose(A, 13, play, wanted));
        Assert.Equal(wanted, table.Board.Slots[table.Board.NewestSlot]);

        table.Use(A, 14, keys[2], "trainee");
        table.Use(A, 15, keys[3], "shared-coach");
        table.Enter(A, 16, 1);
        var done = table.Board.Slots[0];
        table.Do(B, 17, done);
        Assert.NotNull(table.Board.PendingDraw(A)); // shared
        Assert.Equal(MoveProblem.None, table.Do(A, 200, done)); // repeated much later
        Assert.True(table.Board.Of(A).IsHereOpen);
        Assert.Equal(MoveProblem.NotOnBoard, table.Do(A, 201, done));
    }

    [Fact]
    public void A_new_timetable_replaces_all_and_the_rival_keeps_one()
    {
        var table = new Table();
        var key = table.Card(A, 1);
        var before = table.Board.Slots;
        var play = Guid.NewGuid();
        table.Use(A, 2, key, "timetable", id: play);
        Assert.Empty(before.Intersect(table.Board.Slots));
        Assert.Equal(MoveProblem.None, table.Choose(B, 3, play, before[3]));
        Assert.Contains(before[3], table.Board.Slots);
        Assert.Equal(5, table.Board.Slots.Distinct().Count());
    }

    [Fact]
    public void Only_challenges_named_by_both_are_exchanged()
    {
        var table = new Table();
        var slots = table.Board.Slots;
        VoteMove Vote(string team, double minute, params string[] ids) => new(1, [.. ids]) { Id = Guid.NewGuid(), Team = team, At = Table.At(minute) };
        Assert.Equal(MoveProblem.VoteClosed, table.Play(Vote(A, 60, slots[0])));
        Assert.Equal(MoveProblem.None, table.Play(Vote(A, 91, slots[0], slots[1], slots[2])));
        Assert.Equal(slots, table.Board.Slots);
        Assert.Equal(MoveProblem.TeammateWasFirst, table.Play(Vote(A, 92, slots[3])));
        Assert.Equal(MoveProblem.None, table.Play(Vote(B, 93, slots[1], slots[2], slots[4])));
        Assert.Contains(slots[0], table.Board.Slots);
        Assert.DoesNotContain(slots[1], table.Board.Slots);
        Assert.DoesNotContain(slots[2], table.Board.Slots);
        Assert.Contains(slots[4], table.Board.Slots);
    }

    [Fact]
    public void Nights_stop_the_game_and_a_late_arrival_starts_later()
    {
        var table = new Table(s =>
        {
            s.ApplyPreset(RallyPreset.Expedition);
            s.TimeZoneId = "UTC";
        });
        const double Evening = 11 * 60; // 19:00
        Assert.Equal(MoveProblem.Night, table.Do(A, Evening + 5, table.Board.Slots[0]));
        Assert.Equal(MoveProblem.None, table.Play(new ArriveMove { Id = Guid.NewGuid(), Team = A, At = Table.At(Evening + 40) }));
        Assert.Equal(Table.At(Evening + 12 * 60 + 40), table.Board.Of(A).RestsUntil);
        var round = table.Board.ExchangeAt(Table.At(Evening + 60))!;
        Assert.Equal(MoveProblem.None, table.Play(new VoteMove(round.Number, []) { Id = Guid.NewGuid(), Team = B, At = Table.At(Evening + 61) }));
        Assert.Equal(MoveProblem.None, table.Do(B, Evening + 12 * 60 + 5, table.Board.Slots[0]));
        Assert.Equal(MoveProblem.Night, table.Do(A, Evening + 12 * 60 + 5, table.Board.Slots[0]));
        Assert.Equal(MoveProblem.None, table.Do(A, Evening + 12 * 60 + 41, table.Board.Slots[0]));
    }

    [Fact]
    public void The_first_team_at_the_finish_with_its_region_open_wins()
    {
        var table = new Table();
        FinishMove Finish(string team, double minute) => new() { Id = Guid.NewGuid(), Team = team, At = Table.At(minute) };
        Assert.Equal(MoveProblem.NotAtFinish, table.Play(Finish(A, 1)));
        for (var i = 0; i < table.Way.Count; i++)
        {
            if (i > 0)
            {
                Assert.Equal(MoveProblem.None, table.Enter(A, 10 * i, i));
            }

            Assert.Equal(table.Way.Count - i, table.Board.RegionsLeft(A));
            if (i == table.Way.Count - 1)
            {
                Assert.Equal(MoveProblem.Locked, table.Play(Finish(A, 10 * i + 1)));
            }

            table.Do(A, 10 * i + 2, table.Board.Slots[0]);
        }

        Assert.Equal(A, table.Board.Leader);
        Assert.Null(table.Board.Winner);
        Assert.Equal(MoveProblem.None, table.Play(Finish(A, 200)));
        Assert.Equal(A, table.Board.Winner);
        Assert.Equal(Table.At(200), table.Board.EndsAt);
        Assert.Equal(MoveProblem.GameOver, table.Do(B, 201, table.Board.Slots[0]));
    }

    /// <summary>Random games, every order of arrival, with repeats: the same board on every phone, and no broken rule.</summary>
    [Fact]
    public void Any_order_of_arrival_gives_the_same_game()
    {
        var random = new Random(7);
        for (var game = 0; game < 25; game++)
        {
            var table = new Table();
            for (var i = 0; i < 120; i++)
            {
                var team = random.Next(2) == 0 ? A : B;
                var status = table.Board.Of(team);
                var at = Table.At(i * 2.5 + random.NextDouble());
                var step = Math.Max(0, table.Way.ToList().FindIndex(r => r.Id == status.RegionId));
                var id = Guid.NewGuid();
                Move move = random.Next(10) switch
                {
                    < 2 => new EnterMove(table.Way[Math.Clamp(step + random.Next(-1, 3), 0, table.Way.Count - 1)].Id) { Id = id, Team = team, At = at },
                    < 5 => new ResultMove(table.Board.Slots[random.Next(5)], status.RegionId, random.Next(4) > 0) { Id = id, Team = team, At = at },
                    5 when table.Board.PendingChoice(team) is { } choice => new ChooseMove(choice.PlayId, table.Board.OptionsOf(choice)[random.Next(table.Board.OptionsOf(choice).Count)]) { Id = id, Team = team, At = at },
                    < 8 when table.Board.PendingDraw(team) is { } draw => new PickMove(draw.Id, draw.Taken, random.Next(draw.Count)) { Id = id, Team = team, At = at },
                    _ when status.Hand.Count > 0 => new PlayMove(status.Hand[random.Next(status.Hand.Count)], RallyDeck.All[random.Next(RallyDeck.All.Count)].Id, table.Way[random.Next(table.Way.Count)].Id) { Id = id, Team = team, At = at },
                    _ => new FinishMove { Id = id, Team = team, At = at },
                };
                table.Play(move);
                Assert.True(table.Board.Slots.Distinct().Count() == 5);
                Assert.True(table.Board.Slots.Count(s => table.Session.ChallengeOf(s)!.Anywhere) >= 2);
                var hands = Teams.All.SelectMany(t => table.Board.Of(t).Hand).ToList();
                Assert.Equal(hands.Count, hands.Distinct().Count());
            }

            var moves = table.Board.Log.Select(o => o.Move).ToList();
            var other = table.Create(B, table.Session.Id);
            foreach (var move in moves.Concat(moves.Take(20)).OrderBy(_ => random.Next()))
            {
                other.Apply(JsonSerializer.Deserialize<Move>(JsonSerializer.Serialize(move, GameJson.Options), GameJson.Options)!);
            }

            Assert.Equal(Describe(table.Board), Describe(other.Board));
        }

        static string Describe(Board board) => string.Join('\n',
        [
            string.Join(' ', board.Slots), board.Winner ?? "-", .. board.Facts.Select(f => $"{f.Id} {f.Kind} {f.ChallengeId}"), .. board.Log.Select(o => o.Problem.ToString()),
            .. Teams.All.Select(t => $"{board.Of(t).RegionId} {string.Join(' ', board.Of(t).Hand)} {string.Join(' ', board.Of(t).Opened.Keys)}"),
        ]);
    }
}

public class SecretTests
{
    private const string A = Teams.First;
    private const string B = Teams.Second;

    private static SyncMessage From(string team, SyncMessage message) => message with { SenderRoleId = team };

    [Fact]
    public void Only_the_own_team_knows_its_cards_until_they_change_hands()
    {
        var table = new Table();
        var id = Guid.NewGuid();
        var (mine, mate, rival) = (table.Create(A, id), table.Create(A, id), table.Create(B, id));
        var handler = new RegionRallyMessageHandler();
        void Send(RegionRallySession from, SyncMessage message)
        {
            // What the server does: the secret stays in the team.
            foreach (var to in new[] { mine, mate, rival }.Where(s => message.Audience == SyncAudience.Everyone || s.LocalTeam == from.LocalTeam))
            {
                handler.Handle(to, From(from.LocalTeam, message));
            }
        }

        Send(mine, RegionRallyMessages.CreateSecret(mine, Table.At(-5)));
        Send(mate, RegionRallyMessages.CreateSecret(mate, Table.At(-4))); // too late, the first counts
        Send(rival, RegionRallyMessages.CreateSecret(rival, Table.At(-5)));
        Assert.False(rival.Conveyor("team-1/x", 0) is not null);

        string Draw(RegionRallySession who, double minute)
        {
            Send(who, RegionRallyMessages.CreateMove(who, who.CreateResult(who.Board.Slots[0], true, Table.At(minute))));
            var draw = who.Board.PendingDraw(who.LocalTeam)!;
            Send(who, RegionRallyMessages.CreateMove(who, new PickMove(draw.Id, 0, 0) { Id = Guid.NewGuid(), Team = who.LocalTeam, At = Table.At(minute + 1) }));
            return who.Board.Of(who.LocalTeam).Hand[^1];
        }

        var key = Draw(mine, 1);
        Assert.NotNull(mine.CardOf(key));
        Assert.Equal(mine.CardOf(key), mate.CardOf(key));
        Assert.Null(rival.CardOf(key));
        Assert.Single(rival.Board.Of(A).Hand); // but it knows how many

        // The rival takes it: now the phone of the former owner says what it is.
        var weapon = Draw(rival, 3);
        Send(rival, RegionRallyMessages.CreateMove(rival, rival.CreatePlay(weapon, "swapped-bag", Table.At(5))));
        Assert.Null(rival.CardOf(key));
        var owed = mine.Owed();
        Assert.Equal(key, Assert.Single(owed).Key);
        Send(mine, RegionRallyMessages.CreateReveal(mine, owed, Table.At(6)));
        Assert.Equal(mine.CardOf(key), rival.CardOf(key));
        Assert.Empty(mine.Owed());
    }

    [Fact]
    public void Nobody_moves_or_reveals_for_the_other_team()
    {
        var table = new Table();
        var handler = new RegionRallyMessageHandler();
        handler.Handle(table.Session, From(B, RegionRallyMessages.CreateMove(table.Session, table.Session.CreateResult(table.Board.Slots[0], true, Table.At(1)))));
        Assert.Empty(table.Board.Log);
        handler.Handle(table.Session, From(B, RegionRallyMessages.CreateReveal(table.Session, new() { ["team-1/x/0/0"] = "pass-any" }, Table.At(1))));
        Assert.Null(table.Session.CardOf("team-1/x/0/0"));
        handler.Handle(table.Session, From(B, RegionRallyMessages.CreateReveal(table.Session, new() { ["team-2/x/0/0"] = "pass-any" }, Table.At(1))));
        Assert.Equal("pass-any", table.Session.CardOf("team-2/x/0/0")!.Id);
    }

    [Fact]
    public void A_question_to_the_rivals_is_answered_once()
    {
        var table = new Table();
        var question = new RallyQuestion(Guid.NewGuid(), A, "drawn-monument", Table.At(1), new MediaRef(Guid.NewGuid(), OnlineMedia.Jpeg), ["a", "b", "c", "d"], 2);
        table.Session.ApplyQuestion(question);
        table.Session.ApplyAnswer(question.Id, 1, A); // not by oneself
        Assert.Null(table.Session.Questions[0].Answer);
        table.Session.ApplyAnswer(question.Id, 2, B);
        table.Session.ApplyAnswer(question.Id, 3, B);
        Assert.Equal(2, table.Session.Questions[0].Answer);
    }

    [Fact]
    public void The_game_survives_a_restart()
    {
        var table = new Table();
        var key = table.Card(A, 1);
        var module = new RegionRallyModule();
        var again = (RegionRallySession)module.RestoreSession(table.Session.CreateSnapshot(Table.At(5)));
        Assert.Equal(table.Session.CardOf(key), again.CardOf(key));
        Assert.Equal(table.Board.Slots, again.Board.Slots);
        Assert.Equal(table.Board.Facts, again.Board.Facts);
    }
}

public class RouteTests
{
    [Fact]
    public void The_race_goes_across_the_whole_area()
    {
        var table = new Table();
        Assert.True(table.Way.Count >= 5);
        Assert.Equal(table.Settings.Start!.RegionId, table.Way[0].Id);
        Assert.Equal(table.Settings.Finish!.RegionId, table.Way[^1].Id);
        for (var i = 1; i < table.Way.Count; i++)
        {
            Assert.Contains(table.Way[i], table.Settings.Map.Adjacent(table.Way[i - 1].Id));
        }

        Assert.Contains(table.Settings.Traits, t => t.IsInland);
        Assert.Contains(table.Settings.Traits, t => !t.IsInland);
        Assert.InRange(table.Settings.Traits.Count(t => t.IsNorth), 6, 12);
    }

    [Fact]
    public void The_last_stop_before_the_border_is_found_on_the_way()
    {
        var table = new Table();
        var region = table.Way[0];
        var next = table.Way[1];
        var here = region.Center;
        double Part(double f, double from, double to) => from + (to - from) * f;
        GeoPoint On(double f) => new(Part(f, here.Latitude, next.Center.Latitude), Part(f, here.Longitude, next.Center.Longitude));
        Station Stop(string name, GeoPoint at) => new() { Id = name, Name = name, Location = at, Modes = TransitModes.Rail };
        var stops = new[] { Stop("behind", On(-0.2)), Stop("one", On(0.15)), Stop("two", On(0.35)), Stop("over", On(0.8)) };
        var ahead = RallyRoute.Ahead(table.Settings.Map, region.Id, On(-0.05), here, stops, 300)!;
        Assert.Equal(next.Id, ahead.Next!.Id);
        Assert.Equal(("two", 2), (ahead.LastStop!.Name, ahead.StopsLeft));
        Assert.InRange(ahead.Meters, 0.4 * here.DistanceTo(next.Center), 0.6 * here.DistanceTo(next.Center));
    }
}

public class ContentTests
{
    [Fact]
    public void The_deck_has_sixty_cards_and_every_one_has_its_texts()
    {
        Assert.Equal(60, RallyDeck.All.Sum(c => c.Copies));
        Assert.Equal((18, 17, 17), (RallyDeck.All.Where(c => c.Kind is CardKind.Express or CardKind.ExpressFrom).Sum(c => c.Copies), RallyDeck.All.Where(c => c.Kind == CardKind.Pass).Sum(c => c.Copies), RallyDeck.All.Where(c => c.IsDisruption).Sum(c => c.Copies)));
        var settings = new RegionRallySettings();
        foreach (var language in new[] { "pl", "en" })
        {
            CultureInfo.CurrentUICulture = new CultureInfo(language);
            foreach (var card in RallyDeck.All)
            {
                Assert.DoesNotContain("Card", RallyTexts.CardName(card, settings), StringComparison.Ordinal);
                Assert.DoesNotContain("CardText_", RallyTexts.CardText(card, settings), StringComparison.Ordinal);
                Assert.DoesNotContain("Condition_", RallyTexts.CardText(card, settings), StringComparison.Ordinal);
                Assert.True(!card.IsDisruption || !RallyTexts.CardHit(card).StartsWith("CardHit_", StringComparison.Ordinal), card.Id);
            }

            foreach (var problem in Enum.GetValues<MoveProblem>())
            {
                Assert.DoesNotContain("Problem_", RallyTexts.Problem(problem), StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void Challenges_are_complete_in_both_languages()
    {
        Assert.Equal(37, RallyChallenges.BuiltIn.Count);
        Assert.Equal([4, 17, 9, 4, 2, 1], Enumerable.Range(1, 6).Select(n => RallyChallenges.BuiltIn.Count(c => c.Cards == n)));
        foreach (var card in RallyChallenges.BuiltIn)
        {
            foreach (var texts in new[] { card.Title, card.Text, card.RetryText, card.Safety }.OfType<Dictionary<string, string>>())
            {
                Assert.All(new[] { "pl", "en" }, l => Assert.False(string.IsNullOrWhiteSpace(texts[l])));
            }

            Assert.All(card.Lists ?? [], l => Assert.Equal(l.Entries["pl"].Count, l.Entries["en"].Count));
            Assert.All(card.Lists ?? [], l => Assert.True(l.Entries["pl"].Count >= l.Count));
            Assert.True(card.Retry != RetryRule.Elsewhere || card.RetryText is not null, card.Id);
        }

        Assert.Throws<JsonException>(() => RallyChallenges.Parse("[]"));
    }

    [Fact]
    public void Tools_show_the_same_when_opened_again()
    {
        Assert.Equal((20, 20), (RallyTools.RiddleCount, RallyTools.ClueCount));
        var id = Guid.NewGuid();
        Random Seed(int attempt = 0) => RallyTools.SeedOf(id, Teams.First, "x", attempt);
        for (var i = 0; i < 60; i++)
        {
            var riddle = RallyTools.DrawRiddle(Seed(i));
            Assert.Equal(4, riddle.Answers.Distinct().Count());
            Assert.InRange(riddle.Right, 0, 3);
            Assert.Equal(riddle.Answers, RallyTools.DrawRiddle(Seed(i)).Answers);
        }

        var here = new GeoPoint(52.2, 21);
        var point = RallyTools.DrawPoint(here, Seed());
        Assert.InRange(here.DistanceTo(point), 245, 405);
        Assert.Equal(90, RallyTools.Bearing(here, new GeoPoint(52.2, 21.01)), 0.1);
        var list = RallyChallenges.BuiltIn.First(c => c.Id == "travellers-list");
        Assert.Equal(10, RallyTools.DrawLists(list, Seed()).Single().Entries.Distinct().Count());
        Assert.InRange(RallyTools.DrawNumber(RallyChallenges.BuiltIn.First(c => c.Id == "timed-hideout"), Seed()), 2, 10);
    }

    [Fact]
    public void Draws_keep_the_shares_of_the_deck()
    {
        var secret = Guid.NewGuid();
        var drawn = Enumerable.Range(0, 3000).SelectMany(i => RallyDeck.Draw(secret, $"team-1/{i}", 0, 3)).Select(id => RallyDeck.Find(id)!).ToList();
        Assert.InRange(drawn.Count(c => c.Kind == CardKind.Pass) / (double)drawn.Count, 0.26, 0.31);
        Assert.InRange(drawn.Count(c => c.IsDisruption) / (double)drawn.Count, 0.26, 0.31);
    }
}
