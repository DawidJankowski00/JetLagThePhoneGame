using TransitGames.Games.Tag.Cards;
using TransitGames.Games.Tag.Coins;
using TransitGames.Games.Tag.PowerUps;
using TransitGames.Games.Tag.Sync;

namespace TransitGames.Games.Tag.Tests;

public class TagCoinsTests
{
    private static readonly DateTimeOffset Start = TagTable.Start;

    private static TagTable Started(Action<TagSettings>? change = null)
    {
        var table = new TagTable(players: 2, change);
        table.StartGame(runner: table.Ids[0]);
        return table;
    }

    [Theory]
    [InlineData(TransportMode.Bus, 12, 60)]
    [InlineData(TransportMode.Train, 58, 580)]
    [InlineData(TransportMode.HighSpeedTrain, 38, 950)]
    [InlineData(TransportMode.Bike, 25, 25)]
    public void Rides_cost_a_rate_per_minute_paid_up_front(TransportMode mode, int minutes, int fare)
    {
        var table = Started();

        table.Ride(mode, minutes, Start.AddMinutes(1));

        Assert.Equal(1000 - fare, table.Devices[1].Balance(table.Ids[0]));
        var ride = Assert.Single(table.Devices[1].Rides);
        Assert.Equal((minutes, fare, false), (ride.Minutes, ride.Fare, ride.IsOpen));
        Assert.Single(table.Host.TransactionsOf(table.Ids[0]), t => t.Kind == CoinTransactionKind.Ride); // nothing settled afterwards
    }

    [Fact]
    public void A_ride_that_cannot_be_paid_in_full_cannot_start()
    {
        var table = Started(s => s.StartingCoins = 100);
        var runner = table.Runner;

        Assert.True(runner.QuoteRide(TransportMode.Bus, 20, Start.AddMinutes(1)).IsAllowed);
        Assert.Equal(RideDenial.NotEnoughCoins, runner.QuoteRide(TransportMode.Bus, 21, Start.AddMinutes(1)).Denial);
        Assert.Throws<InvalidOperationException>(() => runner.CreateRideStart(TransportMode.Bus, 21, Start.AddMinutes(1)));
        Assert.Throws<InvalidOperationException>(() => runner.CreateRideStart(TransportMode.Bus, 0, Start.AddMinutes(1)));
    }

    [Fact]
    public void Chasers_ride_for_free()
    {
        var table = Started();

        Assert.All(table.Chasers, c => Assert.Throws<InvalidOperationException>(() => c.CreateRideStart(TransportMode.Bus, 5, Start.AddMinutes(1))));
    }

    [Fact]
    public void Fare_curses_multiply_and_transport_curses_forbid()
    {
        var table = Started();
        table.Take("cu-double", Start.AddMinutes(1));
        table.Take("cu-turn", Start.AddMinutes(2)); // buses and trams only
        var runner = table.Runner;

        Assert.Equal(100, runner.QuoteRide(TransportMode.Bus, 10, Start.AddMinutes(3)).Fare);
        Assert.Equal(RideDenial.TransportBanned, runner.QuoteRide(TransportMode.Metro, 10, Start.AddMinutes(3)).Denial);
        Assert.Equal(50, runner.QuoteRide(TransportMode.Bus, 10, Start.AddMinutes(46)).Fare); // expired
        var factors = new[] { 2, 1.5 }.Select(f => new CardRestriction { Kind = RestrictionKind.FareMultiplier, Factor = f });
        Assert.Equal(105, FareCalculator.Fare(new TagSettings(), TransportMode.Tram, 7, factors));
    }

    [Fact]
    public void The_host_corrects_a_balance_with_a_reason()
    {
        var table = Started();

        var id = Guid.NewGuid();
        table.Send(TagMessages.AdjustCoins(table.Host, new AdjustPayload(id, table.Ids[1], -40, "Skrót przez park", Start.AddMinutes(5))));
        table.Send(TagMessages.AdjustCoins(table.Host, new AdjustPayload(id, table.Ids[1], -40, "Skrót przez park", Start.AddMinutes(5)))); // retried

        Assert.Equal(960, table.Devices[1].Balance(table.Ids[1]));
        var entry = Assert.Single(table.Devices[1].TransactionsOf(table.Ids[1]), t => t.Kind == CoinTransactionKind.HostAdjustment);
        Assert.Equal("Skrót przez park", entry.Note);
    }

    [Fact]
    public void Every_coin_operation_is_a_transaction()
    {
        var table = Started();
        table.Ride(TransportMode.Bus, 10, Start.AddMinutes(1));
        table.Buy(PowerUpKind.DoubleCard, Start.AddMinutes(12));
        table.Resolve(table.Draw("ch-free", Start.AddMinutes(15)), true, Start.AddMinutes(20));
        table.Take("cu-honour", Start.AddMinutes(21));
        table.Catch(Start.AddMinutes(40));

        Assert.Equal(
            [CoinTransactionKind.Start, CoinTransactionKind.Start, CoinTransactionKind.Ride, CoinTransactionKind.PowerUp,
             CoinTransactionKind.Challenge, CoinTransactionKind.Curse],
            table.Host.Transactions.Select(t => t.Kind));
        Assert.Equal(1000 - 50 - 50 + 600 + 100, table.Host.Balance(table.Ids[0]));
    }
}
