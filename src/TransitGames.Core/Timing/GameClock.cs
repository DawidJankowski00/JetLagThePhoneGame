namespace TransitGames.Core.Timing;

/// <summary>
/// The clock of games whose moves are ordered by time (<see cref="Sync.EventTimeline{T}"/>): the phone's clock corrected
/// to the server's. Everything measured on the phone itself (GPS fixes, recordings) stays on <see cref="IClock"/>.
/// </summary>
public sealed class GameClock(IClock device) : IClock
{
    private long _offsetTicks;

    /// <summary>How far the server's clock is ahead of the phone's (zero until the first connection).</summary>
    public TimeSpan Offset => TimeSpan.FromTicks(Interlocked.Read(ref _offsetTicks));

    public DateTimeOffset UtcNow => device.UtcNow + Offset;

    /// <summary>
    /// Takes over the server's time from one question: the answer was made about half way between asking and receiving.
    /// </summary>
    public void Synchronize(DateTimeOffset asked, DateTimeOffset serverTime, DateTimeOffset received) =>
        Interlocked.Exchange(ref _offsetTicks, (serverTime - (asked + (received - asked) / 2)).Ticks);
}
