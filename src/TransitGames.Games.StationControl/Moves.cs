using System.Text.Json.Serialization;
using TransitGames.Core.Sync;

namespace TransitGames.Games.StationControl;

/// <summary>
/// Something a team (or the host) did. The list of moves in time order is the whole game: <see cref="Board"/> is computed
/// from it, so phones that received the moves in a different order still agree.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "move")]
[JsonDerivedType(typeof(ClaimMove), "claim")]
[JsonDerivedType(typeof(TollMove), "toll")]
[JsonDerivedType(typeof(OpenMove), "open")]
[JsonDerivedType(typeof(BeginMove), "begin")]
[JsonDerivedType(typeof(ResultMove), "result")]
[JsonDerivedType(typeof(SwapMove), "swap")]
[JsonDerivedType(typeof(AdjustMove), "adjust")]
[JsonDerivedType(typeof(LinkMove), "link")]
public abstract record Move : ITimelineEvent
{
    public required Guid Id { get; init; }

    public required DateTimeOffset At { get; init; }

    /// <summary>The team it belongs to (see <see cref="Teams"/>).</summary>
    public required string Team { get; init; }

    /// <summary>Moves of the host for everybody; all others may only come from a phone of <see cref="Team"/>.</summary>
    [JsonIgnore]
    public virtual bool IsHostMove => false;
}

/// <summary>Chips put on a station: a free one, one of the team's own, or one taken from the rival.</summary>
/// <param name="Chips">Chips the team is ready to put down; what would exceed the biggest lead stays with it.</param>
/// <param name="SeenLead">
/// The team's own chips on the station as the player saw them. When a teammate's phone was first, there are more by now and
/// the move does nothing, so two phones in one train do not pay twice.
/// </param>
public sealed record ClaimMove(string StationId, int Chips, int SeenLead, bool HasGps = true) : Move;

/// <summary>A team without chips rides through a station of the rival and pays its lead to the rival.</summary>
public sealed record TollMove(string StationId, bool HasGps = true) : Move;

/// <summary>The team is at the place of a challenge and reads it.</summary>
public sealed record OpenMove(int Site) : Move;

/// <summary>The team starts the challenge: its time runs, and a called level cannot be changed any more.</summary>
public sealed record BeginMove(int Site, int Level = 0) : Move;

public sealed record ResultMove(int Site, bool Success) : Move;

/// <summary>A challenge that cannot be done (closed, flooded...) is replaced; the host does it when both teams agree.</summary>
public sealed record SwapMove(int Site) : Move
{
    public override bool IsHostMove => true;
}

public sealed record AdjustMove(int Amount, string Reason) : Move
{
    public override bool IsHostMove => true;
}

/// <summary>The map data was wrong: these two stations do (or do not) follow each other.</summary>
public sealed record LinkMove(string A, string B, bool Connected) : Move
{
    public override bool IsHostMove => true;
}
