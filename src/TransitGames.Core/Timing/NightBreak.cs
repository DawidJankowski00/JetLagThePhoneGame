namespace TransitGames.Core.Timing;

/// <summary>One night: from the evening the game pauses until it goes on in the morning.</summary>
public readonly record struct BreakPeriod(DateTimeOffset Start, DateTimeOffset End);

/// <summary>
/// The daily pause of long games and the clock that skips it: head starts, cooldowns, penalties and time limits all
/// count playing time only. The hours are local to the time zone of the host, carried in the
/// settings, so every device pauses at the same moment.
/// </summary>
public sealed class NightBreak
{
    private readonly bool _enabled;
    private readonly TimeSpan _start;
    private readonly TimeSpan _end;
    private readonly TimeZoneInfo _zone;

    public NightBreak(bool enabled, TimeSpan start, TimeSpan end, TimeZoneInfo zone)
    {
        _enabled = enabled && start != end;
        _start = start;
        _end = end;
        _zone = zone;
    }

    /// <summary>The break <paramref name="at"/> falls into (its end is already playing time), or null.</summary>
    public BreakPeriod? At(DateTimeOffset at)
    {
        foreach (var period in Around(at))
        {
            if (period.Start <= at && at < period.End)
            {
                return period;
            }
        }

        return null;
    }

    /// <summary>The first break starting at or after <paramref name="at"/>.</summary>
    public BreakPeriod? Next(DateTimeOffset at)
    {
        foreach (var period in Around(at))
        {
            if (period.Start >= at)
            {
                return period;
            }
        }

        return null;
    }

    /// <summary>When <paramref name="duration"/> of playing time has passed since <paramref name="from"/>.</summary>
    public DateTimeOffset Add(DateTimeOffset from, TimeSpan duration)
    {
        var cursor = At(from) is { } now ? now.End : from;
        while (Next(cursor) is { } next && cursor + duration > next.Start)
        {
            duration -= next.Start - cursor;
            cursor = next.End;
        }

        return cursor + duration;
    }

    /// <summary>Playing time between two moments (zero when <paramref name="to"/> is not later).</summary>
    public TimeSpan Between(DateTimeOffset from, DateTimeOffset to)
    {
        var total = TimeSpan.Zero;
        var cursor = At(from) is { } now ? now.End : from;
        while (cursor < to)
        {
            var next = Next(cursor);
            if (next is not { } night || night.Start >= to)
            {
                return total + (to - cursor);
            }

            total += night.Start - cursor;
            cursor = night.End;
        }

        return total;
    }

    /// <summary>
    /// A time limit that falls into a night is moved to the evening before it — unless the game started that night.
    /// </summary>
    public DateTimeOffset EndOfGame(DateTimeOffset start, TimeSpan duration)
    {
        var end = start + duration;
        return At(end.AddTicks(-1)) is { } night && night.Start > start ? night.Start : end;
    }

    public static TimeZoneInfo FindTimeZone(string id) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.Local;

    private IEnumerable<BreakPeriod> Around(DateTimeOffset at)
    {
        if (!_enabled)
        {
            yield break;
        }

        var day = TimeZoneInfo.ConvertTime(at, _zone).Date;
        for (var offset = -1; offset <= 2; offset++)
        {
            var date = day.AddDays(offset);
            yield return new BreakPeriod(ToInstant(date + _start), ToInstant((_end > _start ? date : date.AddDays(1)) + _end));
        }
    }

    private DateTimeOffset ToInstant(DateTime local)
    {
        // The hour skipped in spring does not exist: use the one after it.
        var valid = _zone.IsInvalidTime(local) ? local.AddHours(1) : local;
        return new DateTimeOffset(valid, _zone.GetUtcOffset(valid));
    }
}
