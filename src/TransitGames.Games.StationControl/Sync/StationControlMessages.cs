using System.Text.Json;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Core.Sessions;
using TransitGames.Core.Sync;

namespace TransitGames.Games.StationControl.Sync;

public sealed record StartPayload(DateTimeOffset At, GeoPoint? StartPoint);

/// <summary>Messages of the game: the start and the moves. All go to everybody.</summary>
public static class StationControlMessages
{
    public const string Start = "sc.start";
    public const string MoveType = "sc.move";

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

public sealed class StationControlMessageHandler : IGameMessageHandler
{
    public string GameId => StationControlModule.GameId;

    public void Handle(IGameSession session, SyncMessage message)
    {
        if (session is not StationControlSession game)
        {
            return;
        }

        switch (message.Type)
        {
            case StationControlMessages.Start when Read<StartPayload>(message) is { } start:
                game.ApplyStart(start.At, start.StartPoint);
                break;

            // The server stamps the sender's team: nobody can move for the rival.
            case StationControlMessages.MoveType when Read<Move>(message) is { } move && (move.IsHostMove || move.Team == message.SenderRoleId):
                game.Apply(move);
                break;
        }
    }

    private static T? Read<T>(SyncMessage message) => JsonSerializer.Deserialize<T>(message.PayloadJson, GameJson.Options);
}
