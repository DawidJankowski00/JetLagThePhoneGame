namespace TransitGames.Games.HideAndSeek.Curses;

/// <summary>Chances of a roll, shown to the hider before buying dice.</summary>
public static class DiceOdds
{
    private const int Sides = 6;

    /// <summary>The probability that <paramref name="dice"/> dice add up to <paramref name="sum"/> or more.</summary>
    public static double AtLeast(int dice, int sum)
    {
        var chances = new double[] { 1 };
        for (var die = 0; die < dice; die++)
        {
            var next = new double[chances.Length + Sides];
            for (var i = 0; i < chances.Length; i++)
            {
                for (var side = 1; side <= Sides; side++)
                {
                    next[i + side] += chances[i] / Sides;
                }
            }

            chances = next;
        }

        return chances.Skip(Math.Max(0, sum)).Sum();
    }
}
