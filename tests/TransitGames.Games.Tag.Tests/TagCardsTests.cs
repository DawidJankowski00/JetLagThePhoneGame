using System.Text.Json;
using TransitGames.Games.Tag.Cards;
using TransitGames.Games.Tag.Coins;
using TransitGames.Games.Tag.PowerUps;
using TransitGames.Games.Tag.Sync;

namespace TransitGames.Games.Tag.Tests;

public class TagCardsTests
{
    private static readonly DateTimeOffset Start = TagTable.Start;

    private static TagTable Started(int players = 2)
    {
        var table = new TagTable(players);
        table.StartGame(runner: table.Ids[0]);
        return table;
    }

    [Fact]
    public void A_curse_works_and_pays_only_when_taken()
    {
        var table = Started();
        var runner = table.Ids[0];

        var drawn = table.Draw("cu-double", Start.AddMinutes(5));
        Assert.Equal(1000, table.Host.Balance(runner));
        Assert.Empty(table.Host.ActiveCurses(runner, Start.AddMinutes(6)));
        Assert.Equal(RideDenial.UndecidedCurse, table.Runner.QuoteRide(TransportMode.Bus, 5, Start.AddMinutes(6)).Denial);

        table.Resolve(drawn, completed: true, Start.AddMinutes(7));

        foreach (var device in table.Devices)
        {
            var curse = Assert.Single(device.ActiveCurses(runner, Start.AddMinutes(51)));
            Assert.Equal(("cu-double", Start.AddMinutes(52)), (curse.Card.Id, curse.ExpiresAt!.Value)); // 45 min from taking it
            Assert.Empty(device.ActiveCurses(runner, Start.AddMinutes(52)));
            Assert.Equal(1500, device.Balance(runner));
        }
    }

    [Fact]
    public void Turn_curses_expire_at_the_catch_whole_game_curses_follow_the_player()
    {
        var table = Started();
        table.Take("cu-turn", Start.AddMinutes(5));
        table.Take("cu-game", Start.AddMinutes(6));
        var curses = table.Host.ActiveCurses(table.Ids[0], Start.AddMinutes(7));
        Assert.Equal(["cu-turn", "cu-game"], curses.Select(c => c.Card.Id));
        Assert.Equal([null, Start.AddHours(2)], curses.Select(c => c.ExpiresAt));

        table.Catch(Start.AddMinutes(40));
        Assert.Equal("cu-game", Assert.Single(table.Host.ActiveCurses(table.Ids[0], Start.AddMinutes(41))).Card.Id);

        table.Catch(Start.AddMinutes(80)); // runs again: the whole-game curse bites
        Assert.Equal(RideDenial.TransportBanned, table.Runner.QuoteRide(TransportMode.Train, 5, Start.AddMinutes(81)).Denial);
        Assert.True(table.Runner.QuoteRide(TransportMode.Metro, 5, Start.AddMinutes(81)).IsAllowed); // the turn curse is gone
    }

    [Fact]
    public void A_no_draw_curse_blocks_drawing_while_it_lasts()
    {
        var table = Started();
        table.Take("cu-nodraw", Start.AddMinutes(5));

        Assert.Equal(DrawBlock.Cursed, table.Runner.DrawBlockReason(Start.AddMinutes(24)));
        Assert.Equal(DrawBlock.None, table.Runner.DrawBlockReason(Start.AddMinutes(25)));
    }

    [Fact]
    public void Honour_curses_are_listed_without_a_restriction()
    {
        var table = Started();
        table.Take("cu-honour", Start.AddMinutes(5));

        var curse = Assert.Single(table.Host.ActiveCurses(table.Ids[0], Start.AddMinutes(6)));
        Assert.Null(TagTexts.Restriction(curse.Card.Restriction));
        Assert.Empty(table.Host.ActiveRestrictions(table.Ids[0], Start.AddMinutes(6)));
    }

    [Fact]
    public void One_card_at_a_time_and_completing_a_challenge_pays_once()
    {
        var table = Started();
        var drawn = table.Draw("ch-free", Start.AddMinutes(5));

        Assert.Equal(DrawBlock.ActiveCard, table.Runner.DrawBlockReason(Start.AddMinutes(6)));
        Assert.True(table.Runner.QuoteRide(TransportMode.Bus, 5, Start.AddMinutes(6)).IsAllowed); // a challenge may travel along
        table.Resolve(drawn, true, Start.AddMinutes(15));
        table.Resolve(drawn, true, Start.AddMinutes(15)); // retried

        Assert.Equal(1300, table.Host.Balance(table.Ids[0]));
        Assert.Equal(DrawBlock.None, table.Runner.DrawBlockReason(Start.AddMinutes(16)));
    }

    [Theory]
    [InlineData(3, 1300)]
    [InlineData(0, 1000)]
    [InlineData(9, 1500)] // at most five count
    public void Challenges_paid_per_item_multiply_the_reward(int count, int balance)
    {
        var table = Started();

        table.Resolve(table.Draw("ch-count", Start.AddMinutes(5)), true, Start.AddMinutes(10), count);

        Assert.Equal(balance, table.Host.Balance(table.Ids[0]));
    }

    [Theory]
    [InlineData("ch-free")]
    [InlineData("cu-turn")]
    public void After_a_veto_the_runner_only_walks_and_draws_nothing(string card)
    {
        var table = Started();

        table.Veto(card, Start.AddMinutes(8));

        var runner = table.Runner;
        Assert.Equal(Start.AddMinutes(38), runner.VetoEndsAt(Start.AddMinutes(9)));
        Assert.Equal(DrawBlock.Veto, runner.DrawBlockReason(Start.AddMinutes(37)));
        Assert.Equal(RideDenial.Veto, runner.QuoteRide(TransportMode.Bus, 5, Start.AddMinutes(37)).Denial);
        Assert.Equal(DrawBlock.None, runner.DrawBlockReason(Start.AddMinutes(38)));
        Assert.True(runner.QuoteRide(TransportMode.Bus, 5, Start.AddMinutes(38)).IsAllowed);
        Assert.Equal(1000, table.Host.Balance(table.Ids[0]));
        Assert.Empty(table.Host.ActiveCurses(table.Ids[0], Start.AddMinutes(9)));
    }

    [Fact]
    public void Doubling_and_curses_make_a_veto_longer()
    {
        var table = Started();
        table.Take("cu-veto", Start.AddMinutes(1)); // ×3
        table.Buy(PowerUpKind.DoubleCard, Start.AddMinutes(2)); // ×2

        var drawn = table.Draw("ch-free", Start.AddMinutes(3));

        Assert.Equal(TimeSpan.FromMinutes(180), table.Runner.VetoDurationFor(drawn, Start.AddMinutes(3)));
    }

    [Fact]
    public void A_challenge_that_runs_out_of_time_counts_as_vetoed_at_its_deadline()
    {
        var table = Started();
        var drawn = table.Draw("ch-timed", Start.AddMinutes(5)); // 10 min

        Assert.False(table.Runner.CanComplete(drawn, Start.AddMinutes(15)));
        table.Resolve(drawn, true, Start.AddMinutes(16)); // too late

        Assert.Equal(1000, table.Host.Balance(table.Ids[0]));
        Assert.Null(table.Runner.ActiveCard(Start.AddMinutes(16)));
        Assert.Equal(Start.AddMinutes(45), table.Runner.VetoEndsAt(Start.AddMinutes(16)));
    }

    [Fact]
    public void A_deadline_during_a_ride_starts_the_veto_when_the_ride_ends()
    {
        var table = Started();
        var drawn = table.Draw("ch-timed", Start.AddMinutes(5));
        var runner = table.Runner;
        table.Send(TagMessages.StartRide(runner, runner.CreateRideStart(TransportMode.Bus, 20, Start.AddMinutes(10))));

        Assert.False(runner.CanVeto(drawn, Start.AddMinutes(12))); // nobody walks out of a moving bus
        Assert.Equal(DrawBlock.Riding, runner.DrawBlockReason(Start.AddMinutes(20)));
        table.Send(TagMessages.EndRide(runner, new RideEndPayload(runner.OpenRide(runner.LocalPlayerId)!.Id, Start.AddMinutes(30))));

        Assert.Equal(Start.AddMinutes(60), runner.VetoEndsAt(Start.AddMinutes(31)));
    }

    [Fact]
    public void A_catch_ends_the_veto_and_returns_the_card_to_the_deck()
    {
        var table = Started();
        table.Veto("ch-free", Start.AddMinutes(35));
        table.Catch(Start.AddMinutes(36));
        var held = table.Draw("ch-count", Start.AddMinutes(37));

        table.Catch(Start.AddMinutes(70));

        Assert.Null(table.Runner.VetoEndsAt(Start.AddMinutes(71)));
        Assert.Equal(DrawnCardStatus.Void, table.Host.DrawnCards.Single(c => c.Id == held.Id).Status);
        Assert.Equal(DrawBlock.None, table.Runner.DrawBlockReason(Start.AddMinutes(71)));
    }

    [Fact]
    public void Only_the_runner_draws()
    {
        var table = Started();

        Assert.All(table.Chasers, c => Assert.Equal(DrawBlock.NotRunner, c.DrawBlockReason(Start.AddMinutes(1))));
        var payload = table.Runner.CreateDraw(Start.AddMinutes(1), new Random(2));
        Assert.NotNull(table.Runner.Deck.Find(payload.CardId));
    }

    [Fact]
    public void Done_cards_leave_the_deck_vetoed_ones_come_back_later()
    {
        var deck = CardDeck.Parse(TagTestData.DeckJson);
        var random = new Random(1);
        var all = deck.Cards.Select(c => c.Id).ToList();

        var used = all.Take(all.Count - 2).ToList(); // two cards left
        var drawn = Enumerable.Range(0, 50).Select(_ => deck.Draw(used, random).Id).Distinct();
        Assert.Equal(all.Skip(all.Count - 2).Order(), drawn.Order());
        Assert.All(Enumerable.Range(0, 20), _ => Assert.Equal(all[^1], deck.Draw(used, random, lastVetoedId: all[^2]).Id));
        Assert.NotNull(deck.Draw(all, random)); // exhausted: reshuffled
    }

    [Fact]
    public void The_built_in_deck_has_challenges_and_enforceable_curses()
    {
        var deck = CardDeck.BuiltIn;

        Assert.Contains(deck.Cards, c => c.Type == CardType.Challenge);
        Assert.Contains(deck.Cards, c => c.Restriction?.Kind == RestrictionKind.OnlyTransport);
        Assert.Contains(deck.Cards, c => c.Restriction?.Kind == RestrictionKind.FareMultiplier && c.CurseDuration.Kind == CurseDurationKind.Minutes);
        Assert.Contains(deck.Cards, c => c.Restriction?.Kind == RestrictionKind.VetoMultiplier);
        Assert.Contains(deck.Cards, c => c.MaxCount > 1);
        Assert.Contains(deck.Cards, c => c.Type == CardType.Curse && c.Restriction is null);
        Assert.All(deck.Cards, c => Assert.True(c.Title.ContainsKey("pl") && c.Title.ContainsKey("en") && c.Description.ContainsKey("pl") && c.Description.ContainsKey("en"), c.Id));
        Assert.All(deck.Cards, c => Assert.False(string.IsNullOrWhiteSpace(c.LocalizedTitle)));
    }

    [Theory]
    [InlineData("""{ "cards": [] }""")]
    [InlineData("""{ "cards": [ { "id": "a", "type": "curse", "title": "T", "description": "D", "duration": "forever" } ] }""")]
    [InlineData("""{ "cards": [ { "id": "a", "type": "curse", "title": "T", "description": "D", "restriction": { "kind": "banTransport" } } ] }""")]
    [InlineData("""{ "cards": [ { "id": "a", "type": "challenge", "title": "T", "description": "D", "duration": "wholeGame" } ] }""")]
    [InlineData("""{ "cards": [ { "id": "a", "type": "challenge", "title": "T", "description": "D", "reward": -1 } ] }""")]
    [InlineData("""{ "cards": [ { "id": "a", "type": "challenge", "title": "T", "description": "D", "maxCount": 0 } ] }""")]
    [InlineData("""{ "cards": [ { "id": "a", "type": "curse", "title": "T", "description": "D", "maxCount": 2 } ] }""")]
    [InlineData("""{ "things": [] }""")]
    public void Invalid_decks_are_rejected(string json) =>
        Assert.Throws<JsonException>(() => CardDeck.Parse(json));

    [Theory]
    [InlineData("untilEndOfTurn", CurseDurationKind.UntilEndOfTurn, 0)]
    [InlineData("wholeGame", CurseDurationKind.WholeGame, 0)]
    [InlineData("minutes:45", CurseDurationKind.Minutes, 45)]
    public void Curse_durations_parse_and_print(string text, CurseDurationKind kind, int minutes)
    {
        Assert.True(CurseDuration.TryParse(text, out var duration));
        Assert.Equal(new CurseDuration(kind, minutes), duration);
        Assert.Equal(text, duration.ToString());
    }
}
