using System.Text.Json;
using TransitGames.Core.Events;
using TransitGames.Core.Games;
using TransitGames.Core.Sync;
using TransitGames.Games.StationControl.Sync;
using static TransitGames.Games.StationControl.Tests.Table;

namespace TransitGames.Games.StationControl.Tests;

/// <summary>Both teams act at once and messages arrive late: every phone must still see the same game.</summary>
public class OrderTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Any_order_of_arrival_gives_the_same_game(int seed)
    {
        var random = new Random(seed);
        var moves = RandomMoves(random, 300);
        var table = new Table();
        foreach (var move in moves)
        {
            table.Session.Apply(move);
        }

        Assert.Contains(table.Board.Log, o => !o.IsApplied);
        Assert.True(table.Board.Score(Teams.First).Stations + table.Board.Score(Teams.Second).Stations > 5);
        for (var round = 0; round < 5; round++)
        {
            var other = table.Create(Teams.Second);
            foreach (var move in moves.Concat(moves.Take(20)).OrderBy(_ => random.Next()))
            {
                other.Apply(move);
            }

            Assert.Equal(Describe(table.Board), Describe(other.Board));
        }
    }

    [Fact]
    public void The_books_balance_after_any_game()
    {
        for (var seed = 10; seed < 30; seed++)
        {
            var table = new Table();
            foreach (var move in RandomMoves(new Random(seed), 200))
            {
                table.Session.Apply(move);
            }

            var board = table.Board;
            foreach (var team in Teams.All)
            {
                Assert.Equal(board.Holds.Values.Count(h => h.Team == team), board.Score(team).Stations);
                Assert.Equal(
                    20 + board.Log.Where(o => o.Move.Team == team).Sum(o => o.Chips) + board.Log.Where(o => o.Move.Team != team).Sum(o => o.RivalChips),
                    board.Score(team).Chips);
            }

            Assert.All(board.Holds.Values, h => Assert.InRange(h.Lead, 1, 5));
        }
    }

    [Fact]
    public void A_late_move_of_the_rival_undoes_ours_and_gives_the_chips_back()
    {
        var table = new Table();
        var events = new List<GameEvent>();
        table.Session.EventRaised += (_, e) => events.Add(e);
        table.Play(Claim(Teams.First, 10, 0, 2));
        Assert.Equal(18, table.Board.Score(Teams.First).Chips);

        table.Play(Claim(Teams.Second, 9, 0, 4)); // sent from a tunnel, arrives later

        Assert.Equal((20, Teams.Second), (table.Board.Score(Teams.First).Chips, table.Board.HoldOf("S0")!.Team));
        Assert.Contains(events, e => e.Type == StationControlEventTypes.Undone);
    }

    [Fact]
    public void Moves_survive_saving_and_the_wire()
    {
        var table = new Table();
        foreach (var move in RandomMoves(new Random(7), 60))
        {
            table.Session.Apply(move);
        }

        table.Session.SaveToolProgress(3, "0123");
        var module = new StationControlModule();
        var restored = (StationControlSession)module.RestoreSession(table.Session.CreateSnapshot(At(500)));
        Assert.Equal(Describe(table.Board), Describe(restored.Board));
        Assert.Equal("0123", restored.ToolProgress(3));

        var other = table.Create(Teams.Second);
        var handler = new StationControlMessageHandler();
        foreach (var move in table.Board.Log.Select(o => o.Move))
        {
            handler.Handle(other, StationControlMessages.CreateMove(other, move) with { SenderRoleId = move.Team });
        }

        Assert.Equal(Describe(table.Board), Describe(other.Board));
    }

    [Fact]
    public void The_log_does_not_give_away_a_challenge_the_team_has_not_read()
    {
        var table = new Table();
        table.Play(Open(Teams.Second, 1, 1));
        table.Play(Begin(Teams.Second, 2, 1, 7));
        var title = table.Session.CardOf(1).LocalizedTitle;
        Assert.All(Lines(), l => Assert.DoesNotContain(title, l));
        Assert.DoesNotContain(table.Session.CardOf(1).LocalizedUnit, StationControlTexts.Reward(table.Session, 1, Teams.First));

        table.Play(Open(Teams.First, 3, 1));
        Assert.Contains(Lines(), l => l.Contains(title));

        IEnumerable<string> Lines() => table.Board.Log.Select(o => StationControlTexts.Describe(table.Session, o)!.Value).Select(d => d.Title + d.Detail);
    }

    [Fact]
    public void Nobody_moves_for_the_rival()
    {
        var table = new Table();
        var message = StationControlMessages.CreateMove(table.Session, Claim(Teams.First, 1, 0, 1)) with { SenderRoleId = Teams.Second };
        new StationControlMessageHandler().Handle(table.Session, message);
        Assert.Empty(table.Board.Holds);
        Assert.Equal(SyncAudience.Everyone, message.Audience);
    }

    private static List<Move> RandomMoves(Random random, int count)
    {
        var moves = new List<Move>();
        for (var i = 0; i < count; i++)
        {
            var team = Teams.All[random.Next(2)];
            var minute = random.Next(0, 290) + (random.Next(4) == 0 ? 0 : random.NextDouble());
            var site = random.Next(10);
            moves.Add(random.Next(10) switch
            {
                < 5 => Claim(team, minute, random.Next(10), random.Next(1, 8), random.Next(3)),
                5 => Toll(team, minute, random.Next(10)),
                6 => Open(team, minute, site),
                7 => Begin(team, minute, site, random.Next(6)),
                _ => Result(team, minute, site, random.Next(3) > 0),
            });
        }

        // Some whole challenges, so that not only claims happen.
        for (var site = 0; site < 8; site++)
        {
            var team = Teams.All[random.Next(2)];
            moves.AddRange([Open(team, site * 30, site), Begin(team, site * 30 + 1, site, 2), Result(team, site * 30 + 5, site, random.Next(2) == 0)]);
        }

        return moves;
    }

    private static string Describe(Board board) => JsonSerializer.Serialize(
        new
        {
            Holds = board.Holds.OrderBy(h => h.Key, StringComparer.Ordinal).Select(h => (object)new { h.Key, h.Value }),
            Scores = Teams.All.Select(board.Score),
            board.OpenSites,
            Log = board.Log.Select(o => new { o.Move.Id, o.Problem, o.Chips, o.RivalChips }),
            board.History,
        },
        GameJson.Options);
}
