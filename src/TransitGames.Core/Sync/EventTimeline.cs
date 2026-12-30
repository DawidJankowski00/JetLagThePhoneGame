namespace TransitGames.Core.Sync;

/// <summary>Something a player did, placed on the common time axis of a game (see <see cref="EventTimeline{T}"/>).</summary>
public interface ITimelineEvent
{
    Guid Id { get; }

    /// <summary>When it happened, in server time (<see cref="Timing.GameClock"/>).</summary>
    DateTimeOffset At { get; }
}

/// <summary>
/// The moves of a game in which both teams act at once. Messages arrive in a different order on every phone (one of
/// them may have been in a tunnel), so the state is never changed by a message directly: the message is put in its
/// place on the axis and the state is computed from the whole axis again. The order is the time, then the id, so it is
/// the same everywhere.
/// </summary>
public sealed class EventTimeline<T>
    where T : ITimelineEvent
{
    private readonly List<T> _events;
    private readonly HashSet<Guid> _ids;

    /// <param name="events">The stored list; it is kept sorted and changed in place.</param>
    public EventTimeline(List<T> events)
    {
        _events = events;
        _ids = [.. events.Select(e => e.Id)];
        _events.Sort(Compare);
    }

    public IReadOnlyList<T> Events => _events;

    /// <summary>Puts the event in its place; false when it is already there.</summary>
    public bool Add(T item)
    {
        if (!_ids.Add(item.Id))
        {
            return false;
        }

        var index = _events.Count;
        while (index > 0 && Compare(_events[index - 1], item) > 0)
        {
            index--;
        }

        _events.Insert(index, item);
        return true;
    }

    private static int Compare(T a, T b) => a.At.CompareTo(b.At) is not 0 and var byTime ? byTime : a.Id.CompareTo(b.Id);
}
