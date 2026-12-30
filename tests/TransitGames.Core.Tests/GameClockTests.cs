using TransitGames.Core.Timing;

namespace TransitGames.Core.Tests;

public class GameClockTests
{
    [Fact]
    public void Follows_the_server_and_splits_the_way_of_the_answer()
    {
        var device = new FixedClock { UtcNow = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero) };
        var clock = new GameClock(device);
        Assert.Equal(device.UtcNow, clock.UtcNow);

        // Asked at 12:00:00, answered "12:05:01", received at 12:00:02 → the server is 5 minutes ahead.
        clock.Synchronize(device.UtcNow, device.UtcNow.AddMinutes(5).AddSeconds(1), device.UtcNow.AddSeconds(2));
        Assert.Equal(TimeSpan.FromMinutes(5), clock.Offset);
        Assert.Equal(device.UtcNow.AddMinutes(5), clock.UtcNow);
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; }
    }
}
