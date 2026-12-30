using System.Text.Json;
using TransitGames.Core.Events;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Games.RegionClaim.Challenges;
using TransitGames.Games.RegionClaim.Sync;
using TransitGames.Games.RegionClaim.Tools;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Places;
using TransitGames.Geo.Regions;

namespace TransitGames.Games.RegionClaim.Tests;

/// <summary>Nine fields of a grid; R(0) … R(8).</summary>
internal sealed class Table
{
    public static readonly DateTimeOffset Start = new(2027, 5, 3, 8, 0, 0, TimeSpan.Zero);

    public static readonly GameArea Area = GameArea.FromVertices("T", [new(52.2, 21), new(52.2, 21.08), new(52.25, 21.08), new(52.25, 21)]);

    public Table(Action<RegionClaimSettings>? change = null)
    {
        Settings = new RegionClaimSettings { TimeZoneId = "UTC", Regions = [.. RegionBuilder.Grid(Area, 9)], TimeLimitPercent = 100, GameDuration = TimeSpan.FromHours(5) };
        Settings.Challenges = [.. Settings.Regions.Select((r, i) => new RegionAssignment(r.Id, i == 0 ? "two-courts" : i == 8 ? "name-day" : "mirror"))];
        change?.Invoke(Settings);
        Session = Create(Teams.First);
    }

    public RegionClaimSettings Settings { get; }

    public RegionClaimSession Session { get; }

    public Board Board => Session.Board;

    public string R(int i) => Settings.Regions[i].Id;

    public RegionClaimSession Create(string team)
    {
        var session = (RegionClaimSession)new RegionClaimModule().CreateSession(Settings, team, Guid.NewGuid());
        session.Start(Start);
        session.ApplyStart(Start);
        return session;
    }

    public MoveProblem Play(Move move)
    {
        Session.Apply(move);
        return Board.Log.Single(o => o.Move.Id == move.Id).Problem;
    }

    public MoveProblem Enter(string team, double minute, int region) => Play(new EnterMove(R(region)) { Id = Guid.NewGuid(), Team = team, At = Start.AddMinutes(minute) });

    public MoveProblem Open(string team, double minute, int region) => Play(new OpenMove(R(region)) { Id = Guid.NewGuid(), Team = team, At = Start.AddMinutes(minute) });

    public MoveProblem Result(string team, double minute, int region, bool success) => Play(new ResultMove(R(region), success) { Id = Guid.NewGuid(), Team = team, At = Start.AddMinutes(minute) });
}

public class BoardTests
{
    private const string A = Teams.First;
    private const string B = Teams.Second;

    [Fact]
    public void The_first_one_in_claims_and_the_rival_changes_nothing_by_entering()
    {
        var table = new Table();
        Assert.Equal(MoveProblem.None, table.Enter(A, 1, 0));
        Assert.Equal(MoveProblem.AlreadyClaimed, table.Enter(B, 2, 0));
        Assert.Equal((RegionState.Claimed, A), (table.Board.StatusOf(table.R(0)).State, table.Board.StatusOf(table.R(0)).Holder));
        Assert.Equal((1, 0), (table.Board.Score(A).Regions, table.Board.Score(B).Regions));
    }

    [Fact]
    public void Doing_the_challenge_seals_the_region_for_good()
    {
        var table = new Table();
        Assert.Equal(MoveProblem.NotClaimed, table.Open(A, 0.5, 0));
        table.Enter(A, 1, 0);
        table.Open(A, 2, 0);
        Assert.Equal(MoveProblem.None, table.Result(A, 20, 0, true));

        Assert.Equal((RegionState.Sealed, 1, 1), (table.Board.StatusOf(table.R(0)).State, table.Board.Score(A).Regions, table.Board.Score(A).Seals));
        Assert.Equal(MoveProblem.Closed, table.Open(B, 21, 0));
    }

    [Fact]
    public void A_steal_moves_the_region_and_seals_it()
    {
        var table = new Table();
        table.Enter(A, 1, 0);
        table.Open(A, 2, 0);
        table.Open(B, 3, 0);
        table.Result(B, 20, 0, true);

        Assert.Equal(new RegionStatus(RegionState.Sealed, B, Table.Start.AddMinutes(20)), table.Board.StatusOf(table.R(0)));
        Assert.Equal((0, 1, 1), (table.Board.Score(A).Regions, table.Board.Score(B).Regions, table.Board.Score(B).Stolen));
        Assert.Equal(AttemptState.Gone, table.Board.AttemptOf(table.R(0), A)!.State);
        Assert.Equal(MoveProblem.Closed, table.Result(A, 21, 0, true));
    }

    [Fact]
    public void Everybody_has_one_try_and_after_two_failures_nothing_changes()
    {
        var table = new Table();
        table.Enter(A, 1, 0);
        table.Open(A, 2, 0);
        table.Result(A, 3, 0, false);
        Assert.Equal(MoveProblem.AlreadyTried, table.Open(A, 4, 0));
        Assert.Equal((RegionState.Claimed, A), (table.Board.StatusOf(table.R(0)).State, table.Board.StatusOf(table.R(0)).Holder));

        table.Open(B, 5, 0);
        table.Result(B, 6, 0, false);
        Assert.Equal((RegionState.Stuck, A), (table.Board.StatusOf(table.R(0)).State, table.Board.StatusOf(table.R(0)).Holder));
        Assert.Equal((1, 0), (table.Board.Score(A).Regions, table.Board.Score(A).Seals));
    }

    [Fact]
    public void Several_challenges_can_be_open_and_the_clock_runs_from_its_moment()
    {
        var table = new Table();
        table.Enter(A, 1, 0);
        table.Enter(A, 2, 1);
        table.Open(A, 3, 0);
        table.Open(A, 4, 1);
        Assert.Equal(2, table.Board.OpenAttempts(A).Count);
        Assert.Null(table.Board.DeadlineOf(table.Board.AttemptOf(table.R(0), A)!));

        table.Play(new ClockMove(table.R(0)) { Id = Guid.NewGuid(), Team = A, At = Table.Start.AddMinutes(10) });
        Assert.Equal(Table.Start.AddMinutes(70), table.Board.DeadlineOf(table.Board.AttemptOf(table.R(0), A)!));

        // Another card starts its clock by itself.
        table.Enter(A, 11, 8);
        table.Open(A, 12, 8);
        Assert.Equal(Table.Start.AddMinutes(42), table.Board.DeadlineOf(table.Board.AttemptOf(table.R(8), A)!));
    }

    [Fact]
    public void Equal_numbers_are_decided_by_area()
    {
        var table = new Table(s => s.Regions[1] = s.Regions[1] with { AreaKm2 = s.Regions[0].AreaKm2 + 1 });
        table.Enter(A, 1, 0);
        table.Enter(B, 2, 1);
        Assert.Equal(B, table.Board.Leader);
        Assert.Null(new Table().Board.Leader);
    }

    [Fact]
    public void The_budget_cannot_be_overdrawn()
    {
        var table = new Table(s => s.Budget = 60);
        var minute = 0;
        Assert.Equal(MoveProblem.None, Spend(45));
        Assert.Equal(MoveProblem.OverBudget, Spend(16));
        Assert.Equal(MoveProblem.None, Spend(-5));
        Assert.Equal(20, table.Board.BudgetLeft(A));
        Assert.Equal(MoveProblem.OverBudget, Spend(-100));

        MoveProblem Spend(int amount) => table.Play(new SpendMove(amount, "taxi") { Id = Guid.NewGuid(), Team = A, At = Table.Start.AddMinutes(++minute) });
    }

    [Fact]
    public void Nothing_counts_at_night_or_after_the_end_but_the_host_can_correct()
    {
        var table = new Table(s => (s.NightBreakEnabled, s.GameDuration) = (true, TimeSpan.FromHours(30)));
        Assert.Equal(MoveProblem.Night, table.Enter(A, 10 * 60, 0));
        Assert.Equal(MoveProblem.GameOver, table.Enter(A, 30 * 60, 0));
        Assert.False(table.Session.SharesLocation(Table.Start.AddHours(10)));
        Assert.Equal(MoveProblem.None, table.Play(new CorrectMove(table.R(0), B, true) { Id = Guid.NewGuid(), Team = A, At = Table.Start.AddHours(31) }));
        Assert.Equal((1, 1), (table.Board.Score(B).Regions, table.Board.Score(B).Seals));
        table.Play(new CorrectMove(table.R(0), null, false) { Id = Guid.NewGuid(), Team = A, At = Table.Start.AddHours(32) });
        Assert.Equal((0, 0, 0.0), (table.Board.Score(B).Regions, table.Board.Score(B).Seals, Math.Round(table.Board.Score(B).AreaKm2, 6)));
    }

    [Fact]
    public void The_region_of_the_start_belongs_to_nobody_for_a_while()
    {
        var table = new Table();
        var board = new Board(table.Settings, Table.Start, [Move(5), Move(31)], table.R(0));
        Assert.Equal([MoveProblem.StartRegion, MoveProblem.None], board.Log.Select(o => o.Problem));

        EnterMove Move(double minute) => new(table.R(0)) { Id = Guid.NewGuid(), Team = A, At = Table.Start.AddMinutes(minute) };
    }

    [Fact]
    public void A_change_of_the_lead_is_noticed_once()
    {
        var table = new Table();
        table.Enter(A, 1, 0);
        table.Enter(B, 2, 1);
        table.Enter(B, 3, 2);
        table.Enter(B, 4, 3);
        Assert.Equal([false, false, true, false], table.Board.Log.Select(o => o.LeadChanged));
    }
}

public class OrderTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Any_order_of_arrival_gives_the_same_game(int seed)
    {
        var random = new Random(seed);
        var table = new Table();
        var moves = RandomMoves(table, random, 250);
        moves.ForEach(table.Session.Apply);
        Assert.Contains(table.Board.Log, o => !o.IsApplied);
        Assert.Contains(table.Board.Log, o => o.Stolen);
        foreach (var team in Teams.All)
        {
            var held = table.Settings.Regions.Where(r => table.Board.StatusOf(r.Id).Holder == team).ToList();
            Assert.Equal(held.Count, table.Board.Score(team).Regions);
            Assert.Equal(held.Sum(r => r.AreaKm2), table.Board.Score(team).AreaKm2, 6);
        }

        for (var round = 0; round < 5; round++)
        {
            var other = table.Create(Teams.Second);
            foreach (var move in moves.Concat(moves.Take(20)).OrderBy(_ => random.Next()))
            {
                other.Apply(move);
            }

            Assert.Equal(Describe(table), Describe(table, other.Board));
        }
    }

    [Fact]
    public void A_late_entry_of_the_rival_takes_the_region_back_and_says_so()
    {
        var table = new Table();
        var events = new List<GameEvent>();
        table.Session.EventRaised += (_, e) => events.Add(e);
        table.Enter(Teams.First, 10, 0);
        table.Open(Teams.First, 11, 0);
        table.Enter(Teams.Second, 9, 0); // sent from a tunnel

        Assert.Equal(Teams.Second, table.Board.StatusOf(table.R(0)).Holder);
        Assert.Single(events, e => e.Type == RegionClaimEventTypes.Undone);
        Assert.Equal(AttemptState.Open, table.Board.AttemptOf(table.R(0), Teams.First)!.State); // the opened challenge now is a steal
    }

    [Fact]
    public void Moves_survive_saving_and_the_wire_and_nobody_moves_for_the_rival()
    {
        var table = new Table();
        RandomMoves(table, new Random(9), 80).ForEach(table.Session.Apply);
        table.Session.SaveToolProgress(table.R(2), "x");
        var restored = (RegionClaimSession)new RegionClaimModule().RestoreSession(table.Session.CreateSnapshot(Table.Start.AddHours(9)));
        Assert.Equal(Describe(table), Describe(table, restored.Board));
        Assert.Equal("x", restored.ToolProgress(table.R(2)));

        var other = table.Create(Teams.Second);
        var handler = new RegionClaimMessageHandler();
        foreach (var move in table.Board.Log.Select(o => o.Move))
        {
            handler.Handle(other, RegionClaimMessages.CreateMove(other, move) with { SenderRoleId = Teams.Rival(move.Team) });
            Assert.Empty(other.Board.Log);
        }

        foreach (var move in table.Board.Log.Select(o => o.Move))
        {
            handler.Handle(other, RegionClaimMessages.CreateMove(other, move) with { SenderRoleId = move.Team });
        }

        Assert.Equal(Describe(table), Describe(table, other.Board));
    }

    [Fact]
    public void The_rival_never_learns_what_a_challenge_is()
    {
        var table = new Table();
        table.Enter(Teams.Second, 1, 0);
        table.Open(Teams.Second, 2, 0);
        table.Result(Teams.Second, 3, 0, false);
        var title = table.Session.CardOf(table.R(0)).LocalizedTitle;
        Assert.All(Lines(false), l => Assert.DoesNotContain(title, l));
        Assert.Contains(Lines(true), l => l.Contains(title)); // after the game
        table.Open(Teams.First, 4, 0);
        Assert.Contains(Lines(false), l => l.Contains(title));

        IEnumerable<string> Lines(bool all) => table.Board.Log.Select(o => RegionClaimTexts.Describe(table.Session, o, all)!.Value).Select(d => d.Title + d.Detail);
    }

    private static List<Move> RandomMoves(Table table, Random random, int count)
    {
        var moves = new List<Move>();
        for (var i = 0; i < count; i++)
        {
            var region = table.R(random.Next(9));
            var (id, team, at) = (Guid.NewGuid(), Teams.All[random.Next(2)], Table.Start.AddMinutes(random.Next(0, 320)));
            moves.Add(random.Next(9) switch
            {
                < 2 => new EnterMove(region) { Id = id, Team = team, At = at },
                < 5 => new OpenMove(region) { Id = id, Team = team, At = at },
                < 8 => new ResultMove(region, random.Next(2) == 0) { Id = id, Team = team, At = at },
                _ => new SpendMove(random.Next(-5, 30), "") { Id = id, Team = team, At = at },
            });
        }

        // One sure steal.
        moves.Add(new EnterMove(table.R(8)) { Id = Guid.NewGuid(), Team = Teams.First, At = Table.Start });
        moves.Add(new OpenMove(table.R(8)) { Id = Guid.NewGuid(), Team = Teams.Second, At = Table.Start.AddSeconds(1) });
        moves.Add(new ResultMove(table.R(8), true) { Id = Guid.NewGuid(), Team = Teams.Second, At = Table.Start.AddSeconds(2) });
        return moves;
    }

    private static string Describe(Table table, Board? board = null)
    {
        board ??= table.Board;
        return JsonSerializer.Serialize(new
        {
            Regions = table.Settings.Regions.Select(r => (object)new { S = board.StatusOf(r.Id), A = board.AttemptOf(r.Id, Teams.First), B = board.AttemptOf(r.Id, Teams.Second) }),
            Scores = Teams.All.Select(t => new { board.Score(t).Regions, board.Score(t).Seals, board.Score(t).Stolen, board.Score(t).Spent, Area = Math.Round(board.Score(t).AreaKm2, 3) }),
            Log = board.Log.Select(o => new { o.Move.Id, o.Problem, o.LeadChanged }),
            board.History,
        }, GameJson.Options);
    }
}

public class DeckTests
{
    private static readonly IReadOnlyList<RegionChallenge> Deck = RegionDeck.BuiltIn;

    [Fact]
    public void Thirty_six_cards_in_both_languages()
    {
        Assert.Equal(36, Deck.Count);
        Assert.All(Deck, c => Assert.All(new[] { c.Title, c.Text }.Concat(c.ClockFrom is null ? [] : [c.ClockFrom]), t => Assert.True(t["pl"].Length > 0 && t["en"].Length > 0)));
        Assert.All(Deck, c => Assert.Equal(c.TimeLimitMinutes is null, c.ClockFrom is null));
        Assert.All(Deck.SelectMany(c => c.Lists ?? []), l => Assert.True(l.Entries["pl"].Count == l.Entries["en"].Count && l.Entries["pl"].Count > l.Count));
    }

    [Theory]
    [InlineData("""[{"id":"a","needs":["zoo"],"title":{"pl":"a"},"text":{"pl":"a"}},{"id":"b","title":{"pl":"a"},"text":{"pl":"a"}}]""")]
    [InlineData("""[{"id":"a","needs":["shop"],"title":{"pl":"a"},"text":{"pl":"a"}}]""")]
    [InlineData("[]")]
    public void A_broken_deck_is_refused(string json) => Assert.Throws<JsonException>(() => RegionDeck.Parse(json));

    [Fact]
    public void Cards_go_only_where_their_places_are_and_do_not_repeat()
    {
        var regions = RegionBuilder.Grid(Table.Area, 25);
        for (var seed = 0; seed < 20; seed++)
        {
            var random = new Random(seed);
            var places = regions.ToDictionary(r => r.Id, r => (IReadOnlyList<NearbyPlace>)[.. RegionPlaces.All.Where(_ => random.Next(3) > 0).SelectMany(k => Enumerable.Range(0, random.Next(1, 4)).Select(i => new NearbyPlace(k.Id, $"{k.Id}{i}", r.Center)))]);
            var assigned = RegionAssigner.Assign(regions, Deck, places, random);

            Assert.Equal(regions.Select(r => r.Id).Order(), assigned.Select(a => a.RegionId).Order());
            Assert.Equal(assigned.Count, assigned.Select(a => a.CardId).Distinct().Count());
            Assert.All(assigned, a => Assert.All(Deck.First(c => c.Id == a.CardId).Needs.Select(RegionPlaces.Parse), n => Assert.True(places[a.RegionId].Count(p => p.Kind == n.Kind) >= n.Count)));
            Assert.All(assigned, a => Assert.Equal(Deck.First(c => c.Id == a.CardId).Tool == RegionTool.Points, a.Points is not null));
        }
    }

    [Fact]
    public void Countries_get_cards_too_but_none_that_means_walking_across()
    {
        var assigned = RegionAssigner.Assign(EuropeRegions.All(), Deck, null, new Random(1));
        Assert.Equal(EuropeRegions.All().Count, assigned.Count);
        Assert.DoesNotContain(assigned, a => a.CardId is "middle" or "two-ends" && EuropeRegions.All().First(r => r.Id == a.RegionId).AreaKm2 > 100);
    }

    [Fact]
    public void Time_limits_are_halved_in_a_city_except_the_exact_ones()
    {
        var settings = new RegionClaimSettings();
        Assert.Equal(TimeSpan.FromMinutes(15), settings.TimeLimitOf(Deck.First(c => c.Id == "name-day")));
        Assert.Equal(TimeSpan.FromMinutes(15), settings.TimeLimitOf(Deck.First(c => c.Id == "hundred")));
        settings.Regions = [.. RegionBuilder.Grid(Table.Area, 18)];
        Assert.Equal(Math.Round(settings.Regions.Count * 0.4), settings.EffectiveDuration.TotalHours);
        settings.ApplyPreset(RegionClaimPreset.Expedition);
        Assert.Equal(Math.Ceiling(settings.Regions.Count / 9.0), settings.EffectiveDuration.TotalDays);
        Assert.Equal(TimeSpan.FromMinutes(30), settings.TimeLimitOf(Deck.First(c => c.Id == "name-day")));
        Assert.Null(settings.TimeLimitOf(Deck.First(c => c.Id == "mirror")));
    }

    [Fact]
    public void Tools_judge_as_their_cards_say()
    {
        var game = new HundredGame(new Random(1));
        game.AddSquats(80);
        Enumerable.Range(0, 4).ToList().ForEach(_ => game.AddTwister());
        Assert.False(game.IsDone); // a hundred, but no sums
        Assert.False(game.Answer(game.Sum.Result + 1));
        while (game.Sums < HundredGame.LeastOfEach)
        {
            Assert.True(game.Answer(game.Sum.Result));
        }

        Assert.True(game.IsDone);
        var again = new HundredGame(new Random(2));
        again.Load(game.Save());
        Assert.Equal(game.Total, again.Total);

        // Opened again, the app does not repeat the sums already answered.
        var reopened = new HundredGame(new Random(1));
        reopened.Load(game.Save());
        Assert.Equal(game.Sum, reopened.Sum);

        Assert.True(RegionToolRules.IsTimeRight(new TimeSpan(0, 2, 0), new TimeSpan(23, 58, 0)));
        Assert.False(RegionToolRules.IsTimeRight(new TimeSpan(12, 0, 0), new TimeSpan(12, 6, 0)));

        var bouquet = Deck.First(c => c.Id == "bouquet");
        Assert.Equal(RegionToolRules.Draw(bouquet, new Random(3)).SelectMany(d => d.Entries), RegionToolRules.Draw(bouquet, new Random(3)).SelectMany(d => d.Entries));
        Assert.Equal(5, RegionToolRules.Draw(bouquet, new Random(3)).Count);
        Assert.Equal(3, RegionToolRules.Draw(Deck.First(c => c.Id == "prices"), new Random(3)).Single().Entries.Distinct().Count());
    }

    [Fact]
    public void Standing_on_a_border_is_recognized()
    {
        var table = new Table();
        var set = table.Settings.Map;
        var (a, b) = (table.Settings.Regions[0], set.Neighbours(table.Settings.Regions[0].Id)[0]);
        var line = Enumerable.Range(0, 2000).Select(i => new GeoPoint(a.Center.Latitude + (b.Center.Latitude - a.Center.Latitude) * i / 2000, a.Center.Longitude + (b.Center.Longitude - a.Center.Longitude) * i / 2000)).ToList();
        var border = line.First(p => set.DistanceToBorder(a.Id, p) < 5);
        Assert.NotNull(RegionToolRules.AcrossBorder(set, a.Id, border));
        Assert.Null(RegionToolRules.AcrossBorder(set, a.Id, a.Center));
    }
}
