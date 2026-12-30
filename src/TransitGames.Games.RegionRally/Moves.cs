using System.Text.Json.Serialization;
using TransitGames.Core.Geography;
using TransitGames.Core.Sync;

namespace TransitGames.Games.RegionRally;

/// <summary>
/// Something a team (or the host) did. All moves are public and in time order they are the whole game: <see cref="Board"/>
/// is computed from them. What is secret, the cards drawn, never stands in a move until it is played.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "move")]
[JsonDerivedType(typeof(EnterMove), "enter")]
[JsonDerivedType(typeof(ResultMove), "result")]
[JsonDerivedType(typeof(PickMove), "pick")]
[JsonDerivedType(typeof(DiscardMove), "discard")]
[JsonDerivedType(typeof(PlayMove), "play")]
[JsonDerivedType(typeof(ChooseMove), "choose")]
[JsonDerivedType(typeof(AlightMove), "alight")]
[JsonDerivedType(typeof(VoteMove), "vote")]
[JsonDerivedType(typeof(ArriveMove), "arrive")]
[JsonDerivedType(typeof(FinishMove), "finish")]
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

/// <summary>The team crossed into a region.</summary>
public sealed record EnterMove(string RegionId, bool HasGps = true, GeoPoint? Point = null) : Move;

/// <summary>A challenge of the board was done or failed in a region.</summary>
public sealed record ResultMove(string ChallengeId, string RegionId, bool Success) : Move;

/// <summary>One card is taken from the conveyor; without an index all of them go back.</summary>
public sealed record PickMove(string DrawId, int Round, int? Index) : Move;

public sealed record DiscardMove(string Card) : Move;

/// <param name="Card">Key of the card in the hand.</param>
/// <param name="CardId">What it is: from now on everybody knows.</param>
/// <param name="Note">Reservation: the departure.</param>
/// <param name="Until">Reservation: when it leaves.</param>
/// <param name="Photo">Ticket check: the rival in the picture.</param>
public sealed record PlayMove(string Card, string CardId, string? RegionId = null, string? Note = null, DateTimeOffset? Until = null, MediaRef? Photo = null) : Move;

/// <summary>
/// Answer to a card that shows something first: the challenge put on the board, the card taken, the challenge kept.
/// </summary>
public sealed record ChooseMove(Guid PlayId, string Value) : Move;

/// <summary>The team left the fast train; what is left of the time is lost.</summary>
public sealed record AlightMove : Move;

/// <summary>Up to three challenges the team wants gone. They go only if the rival names them too.</summary>
public sealed record VoteMove(int Round, List<string> Challenges) : Move;

/// <summary>The last ride of the day ended after the night had begun: the team starts later by as much.</summary>
public sealed record ArriveMove : Move;

public sealed record FinishMove(bool HasGps = true) : Move;

/// <summary>The host settles where a team is and whether the region is open for it.</summary>
public sealed record CorrectMove(string Target, string RegionId, bool Opened) : Move
{
    public override bool IsHostMove => true;
}
