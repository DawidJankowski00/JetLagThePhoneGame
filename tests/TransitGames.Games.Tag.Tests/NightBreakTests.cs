using TransitGames.Games.Tag.Coins;
using TransitGames.Games.Tag.PowerUps;
using TransitGames.Core.Timing;

namespace TransitGames.Games.Tag.Tests;

public class NightBreakTests
{
    /// <summary>12:00 UTC on the first day.</summary>
    private static readonly DateTimeOffset Start = TagTable.Start;

    private static readonly NightBreak Night = new(true, TimeSpan.FromHours(20), TimeSpan.FromHours(6), TimeZoneInfo.Utc);

    private static TagTable Expedition(double hours = 72)
    {
        var table = new TagTable(players: 3, s => (s.GameDuration, s.NightBreakEnabled) = (TimeSpan.FromHours(hours), true));
        table.StartGame(runner: table.Ids[0]);
        return table;
    }

    [Fact]
    public void The_clock_skips_the_nights()
    {
        Assert.Equal(Start.AddHours(8), Night.Add(Start, TimeSpan.FromHours(8))); // exactly until the evening
        Assert.Equal(Start.AddHours(19), Night.Add(Start.AddHours(7), TimeSpan.FromHours(2)));
        Assert.Equal(Start.AddHours(18.5), Night.Add(Start.AddHours(10), TimeSpan.FromMinutes(30))); // from the middle of the night
        Assert.Equal(Start.AddHours(24 + 19), Night.Add(Start.AddHours(7), TimeSpan.FromHours(1 + 14 + 1))); // two nights
    }

    [Fact]
    public void Playing_time_between_two_moments_leaves_out_the_nights()
    {
        Assert.Equal(TimeSpan.FromHours(8 + 2), Night.Between(Start, Start.AddHours(20)));
        Assert.Equal(TimeSpan.FromHours(1), Night.Between(Start.AddHours(12), Start.AddHours(19))); // from the middle of a night
        Assert.Equal(TimeSpan.Zero, Night.Between(Start.AddHours(9), Start.AddHours(17)));
        Assert.Equal(TimeSpan.Zero, Night.Between(Start.AddHours(2), Start));
        Assert.Equal(Start.AddHours(43), Night.Add(Start, Night.Between(Start, Start.AddHours(43))));
    }

    [Fact]
    public void Breaks_follow_local_time_across_a_change_of_the_clocks()
    {
        var warsaw = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");
        var night = new NightBreak(true, TimeSpan.FromHours(20), TimeSpan.FromHours(6), warsaw);

        var period = night.Next(new DateTimeOffset(2026, 10, 24, 12, 0, 0, TimeSpan.Zero))!.Value; // clocks go back that night

        Assert.Equal(TimeSpan.FromHours(11), period.End - period.Start);
        Assert.Equal((20, 6), (TimeZoneInfo.ConvertTime(period.Start, warsaw).Hour, TimeZoneInfo.ConvertTime(period.End, warsaw).Hour));
    }

    [Fact]
    public void Without_a_break_the_clock_just_adds()
    {
        var none = new NightBreak(false, TimeSpan.FromHours(20), TimeSpan.FromHours(6), TimeZoneInfo.Utc);

        Assert.Equal(Start.AddHours(30), none.Add(Start, TimeSpan.FromHours(30)));
        Assert.Null(none.At(Start.AddHours(10)));
    }

    [Fact]
    public void At_night_nobody_rides_draws_buys_catches_or_is_seen()
    {
        var table = Expedition();
        var night = Start.AddHours(9);
        var runner = table.Runner;

        Assert.Equal(TagPhase.NightBreak, runner.Phase(night));
        Assert.Equal(DrawBlock.WrongPhase, runner.DrawBlockReason(night));
        Assert.False(runner.QuotePowerUp(PowerUpKind.Stealth, night).IsAllowed);
        Assert.Throws<InvalidOperationException>(() => runner.CreateRideStart(TransportMode.Bus, 5, night));
        Assert.False(runner.CanConfirmCatch(night));
        Assert.False(table.Devices[1].CanRequestCatch(night));
        Assert.False(runner.SharesLocation(night));
        Assert.Equal(TagPhase.Chase, runner.Phase(Start.AddHours(18)));
    }

    [Fact]
    public void Head_starts_and_vetoes_go_on_in_the_morning()
    {
        var table = Expedition();
        table.Catch(Start.AddHours(8).AddMinutes(-10));
        Assert.Equal(Start.AddHours(18).AddMinutes(20), table.Host.HeadStartEndsAt); // 10 min in the evening, 20 in the morning

        table.Veto("ch-free", Start.AddHours(8).AddMinutes(-5));
        Assert.Equal(Start.AddHours(18).AddMinutes(25), table.Runner.VetoEndsAt(Start.AddHours(12)));
    }

    [Fact]
    public void A_ride_must_arrive_before_the_night()
    {
        var runner = Expedition().Runner;
        var evening = Start.AddHours(8).AddMinutes(-30);

        Assert.True(runner.QuoteRide(TransportMode.Bus, 30, evening).IsAllowed);
        Assert.Equal(RideDenial.NightBreak, runner.QuoteRide(TransportMode.Bus, 31, evening).Denial);
    }

    [Theory]
    [InlineData(72, 72)] // noon on the fourth day
    [InlineData(66, 56)] // six in the morning: the evening before decides
    [InlineData(60, 56)] // midnight: the same
    [InlineData(56, 56)]
    public void A_time_limit_at_night_moves_to_the_evening(double hours, double expected)
    {
        var table = Expedition(hours);

        Assert.Equal(Start.AddHours(expected), table.Host.GameEndsAt);
        Assert.Equal(TagPhase.TimeUp, table.Host.Phase(Start.AddHours(expected)));
    }

    [Fact]
    public void On_the_last_evening_a_ride_may_run_into_the_end()
    {
        var runner = Expedition(8).Runner;

        Assert.True(runner.QuoteRide(TransportMode.Bus, 40, Start.AddHours(7.5)).IsAllowed);
    }
}
