using System.Security.Cryptography;
using System.Text;

namespace TransitGames.Games.RegionRally;

public enum CardKind
{
    /// <summary>A ride on fast trains for some minutes, from anywhere.</summary>
    Express,

    /// <summary>A ride on fast trains without a time limit, begun in a region with the condition.</summary>
    ExpressFrom,

    /// <summary>Opens the region the team is in, without a challenge.</summary>
    Pass,

    /// <summary>The next reward is drawn several times over.</summary>
    Multiplier,

    /// <summary>Sends a disruption back to the one who played it.</summary>
    Return,

    /// <summary>All five challenges are replaced; the rival may keep one.</summary>
    Timetable,

    // Disruptions.
    Reservation,
    SwitchTrack,
    ClosedTrack,
    SwappedBag,
    ChosenBag,
    LostBag,
    LeakyRoof,
    TicketCheck,
    SharedCoach,
    DivertedCargo,
    DelayedExpress,
    Trainee,
    Companion,
}

/// <summary>What a region has to be like for a card to work in it.</summary>
public enum RegionCondition
{
    Any,

    /// <summary>The most frequent one: it helps the team that is behind.</summary>
    RivalOpened,

    /// <summary>Not at the edge of the game area.</summary>
    Inland,
    NoFastRail,
    North,
    South,

    /// <summary>The name ends with the letter chosen for this game.</summary>
    NameLetter,
}

/// <param name="Copies">In the deck of sixty.</param>
/// <param name="Length">Express: 1 = short, 2 = medium, 3 = long. Multiplier: how many times.</param>
public sealed record RallyCard(string Id, CardKind Kind, int Copies, RegionCondition Condition = RegionCondition.Any, int Length = 0)
{
    public bool IsDisruption => Kind >= CardKind.Reservation;

    /// <summary>Aimed at the rival, so it can be sent back.</summary>
    public bool CanBeReturned => IsDisruption && Kind != CardKind.SwitchTrack;

    /// <summary>The player has to point at a region.</summary>
    public bool NeedsRegion => Kind is CardKind.LeakyRoof or CardKind.DivertedCargo or CardKind.DelayedExpress or CardKind.Companion;
}

public static class RallyDeck
{
    public const int HandLimit = 5;

    public static IReadOnlyList<RallyCard> All { get; } =
    [
        new("express-short", CardKind.Express, 5, Length: 1),
        new("express-medium", CardKind.Express, 4, Length: 2),
        new("express-long", CardKind.Express, 3, Length: 3),
        new("express-rival", CardKind.ExpressFrom, 3, RegionCondition.RivalOpened),
        new("express-inland", CardKind.ExpressFrom, 1, RegionCondition.Inland),
        new("express-north", CardKind.ExpressFrom, 1, RegionCondition.North),
        new("express-south", CardKind.ExpressFrom, 1, RegionCondition.South),
        new("pass-any", CardKind.Pass, 1),
        new("pass-rival", CardKind.Pass, 6, RegionCondition.RivalOpened),
        new("pass-inland", CardKind.Pass, 3, RegionCondition.Inland),
        new("pass-norail", CardKind.Pass, 2, RegionCondition.NoFastRail),
        new("pass-north", CardKind.Pass, 2, RegionCondition.North),
        new("pass-south", CardKind.Pass, 2, RegionCondition.South),
        new("pass-letter", CardKind.Pass, 1, RegionCondition.NameLetter),
        new("double", CardKind.Multiplier, 1, RegionCondition.Inland, 2),
        new("triple", CardKind.Multiplier, 1, RegionCondition.RivalOpened, 3),
        new("return", CardKind.Return, 3),
        new("timetable", CardKind.Timetable, 3),
        new("reservation", CardKind.Reservation, 2),
        new("switch-track", CardKind.SwitchTrack, 2),
        new("closed-track", CardKind.ClosedTrack, 2),
        new("swapped-bag", CardKind.SwappedBag, 1),
        new("chosen-bag", CardKind.ChosenBag, 1),
        new("lost-bag", CardKind.LostBag, 1),
        new("leaky-roof", CardKind.LeakyRoof, 1),
        new("ticket-check", CardKind.TicketCheck, 1),
        new("shared-coach", CardKind.SharedCoach, 1),
        new("diverted-cargo", CardKind.DivertedCargo, 1),
        new("delayed-express", CardKind.DelayedExpress, 2),
        new("trainee", CardKind.Trainee, 1),
        new("companion", CardKind.Companion, 1),
    ];

    private static readonly Dictionary<string, RallyCard> ById = All.ToDictionary(c => c.Id);

    public static RallyCard? Find(string? id) => id is not null && ById.TryGetValue(id, out var card) ? card : null;

    /// <summary>
    /// The cards on the conveyor. They follow from the secret of the team that draws, so its phones agree and the rival, who
    /// knows everything else, cannot work them out. Every draw is from the full deck: the rejected cards go back anyway.
    /// </summary>
    public static IReadOnlyList<string> Draw(Guid secret, string drawId, int round, int count)
    {
        var random = RandomFor($"{secret:N}/{drawId}/{round}");
        var deck = All.SelectMany(c => Enumerable.Repeat(c.Id, c.Copies)).ToList();
        var drawn = new List<string>();
        for (var i = 0; i < count; i++)
        {
            var at = random.Next(deck.Count);
            drawn.Add(deck[at]);
            deck.RemoveAt(at);
        }

        return drawn;
    }

    /// <summary>The same on every phone.</summary>
    public static Random RandomFor(string text) => new(BitConverter.ToInt32(SHA256.HashData(Encoding.UTF8.GetBytes(text))));
}

/// <summary>
/// Names a card without telling which one it is: the draw it came from and its place on the conveyor. Everybody knows the
/// keys in a hand; only its owner (and whoever takes the card) knows what is behind them.
/// </summary>
public readonly record struct CardKey(string DrawId, int Round, int Index)
{
    /// <summary>The team whose secret the card follows from.</summary>
    public string DrawnBy => DrawId[..DrawId.IndexOf('/', StringComparison.Ordinal)];

    public override string ToString() => FormattableString.Invariant($"{DrawId}/{Round}/{Index}");

    public static CardKey? Parse(string text)
    {
        var parts = text.Split('/');
        return parts.Length == 4 && int.TryParse(parts[2], out var round) && int.TryParse(parts[3], out var index)
            ? new CardKey(parts[0] + "/" + parts[1], round, index) : null;
    }
}
