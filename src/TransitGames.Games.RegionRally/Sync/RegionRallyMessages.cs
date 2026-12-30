using System.Text.Json;
using TransitGames.Core.Games;
using TransitGames.Core.Sessions;
using TransitGames.Core.Sync;

namespace TransitGames.Games.RegionRally.Sync;

public sealed record StartPayload(DateTimeOffset At);

public sealed record AnswerPayload(Guid QuestionId, int Answer);

/// <summary>
/// Moves go to everybody. The secret the cards follow from goes to the own team only, and the server keeps to that; the
/// rival is told single cards when they change hands.
/// </summary>
public static class RegionRallyMessages
{
    public const string Start = "rr.start";
    public const string MoveType = "rr.move";
    public const string Secret = "rr.secret";
    public const string Reveal = "rr.reveal";
    public const string Question = "rr.question";
    public const string Answer = "rr.answer";

    public static SyncMessage CreateStart(IGameSession session, DateTimeOffset at) => Create(session, Start, new StartPayload(at), at);

    public static SyncMessage CreateMove(IGameSession session, Move move) => Create(session, MoveType, move, move.At, id: move.Id);

    public static SyncMessage CreateSecret(IGameSession session, DateTimeOffset at) =>
        Create(session, Secret, new TeamSecret(Guid.NewGuid(), at), at, SyncAudience.OwnTeam);

    public static SyncMessage CreateReveal(IGameSession session, Dictionary<string, string> cards, DateTimeOffset at) => Create(session, Reveal, cards, at);

    public static SyncMessage CreateQuestion(IGameSession session, RallyQuestion question) => Create(session, Question, question, question.At);

    public static SyncMessage CreateAnswer(IGameSession session, Guid question, int answer, DateTimeOffset at) => Create(session, Answer, new AnswerPayload(question, answer), at);

    private static SyncMessage Create<T>(IGameSession session, string type, T payload, DateTimeOffset at, SyncAudience audience = SyncAudience.Everyone, Guid? id = null) => new()
    {
        Id = id ?? Guid.NewGuid(),
        SessionId = session.Id,
        Type = type,
        SenderRoleId = session.LocalRoleId,
        Timestamp = at,
        Audience = audience,
        PayloadJson = JsonSerializer.Serialize(payload, GameJson.Options),
        SenderDeviceId = session.LocalDeviceId,
    };
}

public sealed class RegionRallyMessageHandler : IGameMessageHandler
{
    public string GameId => RegionRallyModule.GameId;

    public void Handle(IGameSession session, SyncMessage message)
    {
        if (session is not RegionRallySession game)
        {
            return;
        }

        // The server stamps the sender's team: nobody can move, answer or reveal for the rival.
        switch (message.Type)
        {
            case RegionRallyMessages.Start when Read<StartPayload>() is { } start:
                game.ApplyStart(start.At);
                break;
            case RegionRallyMessages.MoveType when Read<Move>() is { } move && (move.IsHostMove || move.Team == message.SenderRoleId):
                game.Apply(move);
                break;
            case RegionRallyMessages.Secret when message.SenderRoleId == game.LocalTeam && Read<TeamSecret>() is { } secret:
                game.ApplySecret(secret);
                break;
            case RegionRallyMessages.Reveal when Read<Dictionary<string, string>>() is { } cards:
                game.ApplyReveal(cards, message.SenderRoleId);
                break;
            case RegionRallyMessages.Question when Read<RallyQuestion>() is { } question && question.Team == message.SenderRoleId:
                game.ApplyQuestion(question);
                break;
            case RegionRallyMessages.Answer when Read<AnswerPayload>() is { } answer:
                game.ApplyAnswer(answer.QuestionId, answer.Answer, message.SenderRoleId);
                break;
        }

        T? Read<T>() => JsonSerializer.Deserialize<T>(message.PayloadJson, GameJson.Options);
    }
}
