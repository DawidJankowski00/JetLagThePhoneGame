using System.Text.Json.Serialization;
using TransitGames.Core.Sync;

namespace TransitGames.Games.RegionClaim;

/// <summary>
/// Something a team (or the host) did. The moves in time order are the whole game: <see cref="Board"/> is computed from
/// them, so phones that received them in a different order still agree.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "move")]
[JsonDerivedType(typeof(EnterMove), "enter")]
[JsonDerivedType(typeof(OpenMove), "open")]
[JsonDerivedType(typeof(ClockMove), "clock")]
[JsonDerivedType(typeof(ResultMove), "result")]
[JsonDerivedType(typeof(SpendMove), "spend")]
[JsonDerivedType(typeof(CorrectMove), "correct")]
public abstract record Move : ITimelineEvent
{
    public required Guid Id { get; init; }

    public required DateTimeOffset At { get; init; }

    public required string Team { get; init; }

    /// <summary>Moves of the host for everybody; all others may only come from a phone of <see cref="Team"/>.</summary>
    [JsonIgnore]
    public virtual bool IsHostMove => false;
}

/// <summary>The team is in a region; a free one is claimed by it.</summary>
public sealed record EnterMove(string RegionId, bool HasGps = true) : Move;

/// <summary>The team opens the sealed challenge of a region. Only now it learns what it is.</summary>
public sealed record OpenMove(string RegionId) : Move;

/// <summary>The moment the card names has come (e.g. entering the shop): the time limit runs.</summary>
public sealed record ClockMove(string RegionId) : Move;

public sealed record ResultMove(string RegionId, bool Success) : Move;

/// <summary>Money spent on a shortcut; a negative amount gives some back.</summary>
public sealed record SpendMove(int Amount, string Note) : Move;

/// <summary>The host settles who holds a region, e.g. after a wrong GPS fix at a border.</summary>
/// <param name="Holder">A team, or null for a free region.</param>
public sealed record CorrectMove(string RegionId, string? Holder, bool Sealed) : Move
{
    public override bool IsHostMove => true;
}
