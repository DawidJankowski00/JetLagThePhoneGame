namespace TransitGames.Games.Tag.Players;

/// <summary>
/// The order in which players run. The host's device draws it once at the start and sends it as the order of the
/// players; from then on every catch simply passes the run to the next one, whoever made the catch.
/// </summary>
public static class RunnerSelection
{
    public static IReadOnlyList<T> DrawOrder<T>(IReadOnlyList<T> players, Random random)
    {
        if (players.Count < 2)
        {
            throw new ArgumentException("Tag needs at least two players.", nameof(players));
        }

        var order = players.ToArray();
        random.Shuffle(order);
        return order;
    }

    /// <summary>The player after <paramref name="runner"/>; after the last one the first runs again.</summary>
    public static Guid Next(IReadOnlyList<Guid> order, Guid runner)
    {
        var index = order.ToList().IndexOf(runner);
        return order[(index + 1) % order.Count];
    }
}
