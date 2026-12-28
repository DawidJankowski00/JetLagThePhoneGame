namespace TransitGames.Games.HideAndSeek.Players;

/// <summary>The order in which players hide: drawn once at the start, then the next one after every find.</summary>
public static class HidingOrder
{
    public static IReadOnlyList<T> Draw<T>(IReadOnlyList<T> players, Random random)
    {
        if (players.Count < 2)
        {
            throw new ArgumentException("Hide and Seek needs at least two players.", nameof(players));
        }

        var order = players.ToArray();
        random.Shuffle(order);
        return order;
    }

    public static Guid Next(IReadOnlyList<Guid> order, Guid hider) => order[(order.ToList().IndexOf(hider) + 1) % order.Count];
}
