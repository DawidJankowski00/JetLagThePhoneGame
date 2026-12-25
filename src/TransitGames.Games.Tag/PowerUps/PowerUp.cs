namespace TransitGames.Games.Tag.PowerUps;

/// <summary>What the runner can buy besides rides.</summary>
public enum PowerUpKind
{
    /// <summary>The next card pays twice as much, and vetoing it costs twice the time.</summary>
    DoubleCard,

    /// <summary>Every chaser's phone answers once with its position.</summary>
    LocateChasers,

    /// <summary>The runner's position is not sent for a while.</summary>
    Stealth,

    /// <summary>The chasers must stay where they are for a while.</summary>
    FreezeChasers,
}

/// <summary>Why a power-up cannot be bought now.</summary>
public enum PowerUpDenial
{
    None,

    /// <summary>Not the runner, or the game is not in play (freezing also makes no sense during the head start).</summary>
    WrongPhase,

    /// <summary>The same power-up still works (or a doubled card waits to be drawn or done).</summary>
    AlreadyActive,
    NotEnoughCoins,
}

public sealed record PowerUpQuote(PowerUpKind Kind, int Price, PowerUpDenial Denial)
{
    public bool IsAllowed => Denial == PowerUpDenial.None;
}
