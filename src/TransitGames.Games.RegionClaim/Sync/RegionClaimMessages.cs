using System.Text.Json;
using TransitGames.Core.Games;
using TransitGames.Core.Sessions;
using TransitGames.Core.Sync;

namespace TransitGames.Games.RegionClaim.Sync;

public sealed record StartPayload(DateTimeOffset At, string? StartRegionId = null);

/// <summary>
/// Messages of the game: the start and the moves. All go to everybody; a move never says what a challenge is, so the rival
/// only learns that one was opened and how it ended.
/// </summary>
public static class RegionClaimMessages
{
    public const string Start = "rc.start";
    public const string MoveType = "rc.move";

    public static SyncMessage CreateStart(IGameSession session, StartPayload payload) => Create(session, Start, payload, payload.At, Guid.NewGuid());

    public static SyncMessage CreateMove(IGameSession session, Move move) => Create(session, MoveType, move, move.At, move.Id);

    private static SyncMessage Create<T>(IGameSession session, string type, T payload, DateTimeOffset at, Guid id) => new()
    {
        Id = id,
        SessionId = session.Id,
        Type = type,
        SenderRoleId = session.LocalRoleId,
        Timestamp = at,
        Audience = SyncAudience.Everyone,
        PayloadJson = JsonSerializer.Serialize(payload, GameJson.Options),
        SenderDeviceId = session.LocalDeviceId,
    };
}

public sealed class RegionClaimMessageHandler : IGameMessageHandler
{
    public string GameId => RegionClaimModule.GameId;

    public void Handle(IGameSession session, SyncMessage message)
    {
        if (session is not RegionClaimSession game)
        {
            return;
        }

        switch (message.Type)
        {
            case RegionClaimMessages.Start when JsonSerializer.Deserialize<StartPayload>(message.PayloadJson, GameJson.Options) is { } start:
                game.ApplyStart(start.At, start.StartRegionId);
                break;

            // The server stamps the sender's team: nobody can move for the rival.
            case RegionClaimMessages.MoveType when JsonSerializer.Deserialize<Move>(message.PayloadJson, GameJson.Options) is { } move && (move.IsHostMove || move.Team == message.SenderRoleId):
                game.Apply(move);
                break;
        }
    }
}
