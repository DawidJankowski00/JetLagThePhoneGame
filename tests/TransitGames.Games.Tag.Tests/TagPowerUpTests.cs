using TransitGames.Games.Tag.PowerUps;
using TransitGames.Games.Tag.Sync;

namespace TransitGames.Games.Tag.Tests;

public class TagPowerUpTests
{
    private static readonly DateTimeOffset Start = TagTable.Start;

    private static TagTable Started(int coins = 5000)
    {
        var table = new TagTable(players: 3, s => s.StartingCoins = coins);
        table.StartGame(runner: table.Ids[0]);
        return table;
    }

    [Fact]
    public void A_doubled_card_pays_twice_and_only_the_next_one()
    {
        var table = Started();
        var price = table.Host.Settings.PriceOf(PowerUpKind.DoubleCard);
        table.Buy(PowerUpKind.DoubleCard, Start.AddMinutes(1));
        Assert.Equal(PowerUpDenial.AlreadyActive, table.Runner.QuotePowerUp(PowerUpKind.DoubleCard, Start.AddMinutes(2)).Denial);

        table.Resolve(table.Draw("ch-free", Start.AddMinutes(2)), true, Start.AddMinutes(3));
        table.Resolve(table.Draw("ch-free", Start.AddMinutes(4)), true, Start.AddMinutes(5));

        Assert.Equal(5000 - price + 600 + 300, table.Devices[2].Balance(table.Ids[0]));
        Assert.True(table.Runner.QuotePowerUp(PowerUpKind.DoubleCard, Start.AddMinutes(6)).IsAllowed);
    }

    [Fact]
    public void Stealth_stops_sending_the_position_for_its_duration()
    {
        var table = Started();

        table.Buy(PowerUpKind.Stealth, Start.AddMinutes(35));

        Assert.False(table.Runner.SharesLocation(Start.AddMinutes(44)));
        Assert.True(table.Runner.SharesLocation(Start.AddMinutes(45)));
        Assert.Equal(Start.AddMinutes(45), table.Devices[1].StealthEndsAt(Start.AddMinutes(40)));
    }

    [Fact]
    public void Frozen_chasers_cannot_catch_and_freezing_needs_a_running_chase()
    {
        var table = Started();
        Assert.Equal(PowerUpDenial.WrongPhase, table.Runner.QuotePowerUp(PowerUpKind.FreezeChasers, Start.AddMinutes(10)).Denial);

        table.Buy(PowerUpKind.FreezeChasers, Start.AddMinutes(35));

        Assert.False(table.Devices[1].CanRequestCatch(Start.AddMinutes(44)));
        Assert.True(table.Devices[1].CanRequestCatch(Start.AddMinutes(45)));
        table.Catch(Start.AddMinutes(50));
        Assert.Null(table.Runner.FreezeEndsAt(Start.AddMinutes(51)));
    }

    [Fact]
    public void Chasers_answer_a_paid_request_once_and_only_for_themselves()
    {
        var table = Started();
        var (first, second) = (table.Devices[1], table.Devices[2]);
        Assert.Null(first.LocateRequestToAnswer(Start.AddMinutes(34)));
        table.Send(TagMessages.ReportChaser(first, new ChaserSightingPayload(Guid.NewGuid(), table.Ids[1], TagTestData.Center, Start))); // nobody paid
        table.Buy(PowerUpKind.LocateChasers, Start.AddMinutes(35));

        var request = first.LocateRequestToAnswer(Start.AddMinutes(36))!;
        table.Send(TagMessages.ReportChaser(first, new ChaserSightingPayload(request.Id, table.Ids[1], TagTestData.At(5, 5), Start.AddMinutes(36))));
        table.Send(TagMessages.ReportChaser(first, new ChaserSightingPayload(request.Id, table.Ids[2], TagTestData.At(9, 9), Start.AddMinutes(36)))); // not theirs

        var seen = Assert.Single(table.Runner.ChaserSightings);
        Assert.Equal((table.Ids[1], TagTestData.At(5, 5)), (seen.PlayerId, seen.Point));
        Assert.Null(first.LocateRequestToAnswer(Start.AddMinutes(37)));
        Assert.NotNull(second.LocateRequestToAnswer(Start.AddMinutes(37)));
        Assert.Null(second.LocateRequestToAnswer(Start.AddMinutes(45))); // too old to be useful
        Assert.Null(table.Runner.LocateRequestToAnswer(Start.AddMinutes(37)));
    }

    [Fact]
    public void Power_ups_cost_coins_and_are_for_the_runner_only()
    {
        var table = Started(coins: 100);

        Assert.Equal(PowerUpDenial.NotEnoughCoins, table.Runner.QuotePowerUp(PowerUpKind.Stealth, Start.AddMinutes(1)).Denial);
        Assert.Equal(PowerUpDenial.WrongPhase, table.Devices[1].QuotePowerUp(PowerUpKind.DoubleCard, Start.AddMinutes(1)).Denial);
        Assert.Throws<InvalidOperationException>(() => table.Runner.CreatePowerUp(PowerUpKind.Stealth, Start.AddMinutes(1)));
    }

    [Fact]
    public void The_saving_goal_stays_on_the_device_and_ends_with_the_turn()
    {
        var table = Started();
        table.Runner.SetGoal(new CoinGoal(900, "Train"));

        Assert.Null(table.Devices[1].Goal);
        table.Catch(Start.AddMinutes(40));
        Assert.Null(table.Host.Goal);
    }
}
