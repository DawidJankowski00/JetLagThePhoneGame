using System.Text.Json;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Core.Sessions;
using TransitGames.Core.Sync;
using TransitGames.Games.HideAndSeek.Questions;

namespace TransitGames.Games.HideAndSeek.Sync;

/// <summary>The host starts the game: the players in hiding order (the first one hides now).</summary>
public sealed record StartPayload(DateTimeOffset At, IReadOnlyList<GamePlayer> Players);

public sealed record AskPayload(int Round, Guid Id, QuestionSpec Spec, DateTimeOffset At);

/// <param name="At">When the hider answered — for a photo when it was taken, not when it got through.</param>
public sealed record AnswerPayload(Guid QuestionId, HiderAnswer Answer, DateTimeOffset At);

public sealed record RollPayload(int Round, Guid Id, IReadOnlyList<int> Dice, string CurseId, DateTimeOffset At);

/// <summary>The seekers did (or failed) the task of a curse.</summary>
public sealed record TaskPayload(Guid RollId, bool Done, DateTimeOffset At);

/// <summary>The hider (or, <paramref name="Forced"/>, the host) confirms the find. The next player hides from <paramref name="Point"/>.</summary>
public sealed record FoundPayload(int Round, DateTimeOffset At, GeoPoint? Point, bool Forced);

public sealed record EndPayload(DateTimeOffset At);

/// <summary>
/// Message types of Hide and Seek and builders for them. All go to everybody. The hider's zone and position are never
/// part of a message before the hider is found; answers only reveal what the question asks.
/// </summary>
public static class HideAndSeekMessages
{
    public const string Start = "hs.start";
    public const string Ask = "hs.ask";
    public const string Answer = "hs.reply";
    public const string Roll = "hs.roll";
    public const string Task = "hs.task";
    public const string FindReport = "hs.find.report";
    public const string Found = "hs.round.found";
    public const string End = "hs.end";

    public static SyncMessage StartGame(IGameSession session, StartPayload payload) =>
        Create(session, Start, payload, payload.At) with
        {
            RoleChange = RoleChange.Assign(0, new Dictionary<Guid, string> { [payload.Players[0].Id] = HideAndSeekRoles.Hider }),
        };

    public static SyncMessage AskQuestion(IGameSession session, AskPayload payload) => Create(session, Ask, payload, payload.At);

    public static SyncMessage AnswerQuestion(IGameSession session, AnswerPayload payload) => Create(session, Answer, payload, payload.At);

    public static SyncMessage RollDice(IGameSession session, RollPayload payload) => Create(session, Roll, payload, payload.At);

    public static SyncMessage ReportTask(IGameSession session, TaskPayload payload) => Create(session, Task, payload, payload.At);

    public static SyncMessage ReportFind(IGameSession session, FindReport payload) => Create(session, FindReport, payload, payload.At);

    /// <summary>
    /// Hider and next hider swap roles on the server at once, so the seekers' positions go to the new hider only. The
    /// roles version follows from the round, so a late second confirmation never changes the roles again.
    /// </summary>
    public static SyncMessage ConfirmFind(HideAndSeekSession session, FoundPayload payload) =>
        Create(session, Found, payload, payload.At) with
        {
            RoleChange = RoleChange.Assign(1 + payload.Round, new Dictionary<Guid, string>
            {
                [session.CurrentRound!.HiderId] = HideAndSeekRoles.Seeker,
                [session.NextHiderId] = HideAndSeekRoles.Hider,
            }),
        };

    public static SyncMessage EndGame(IGameSession session, EndPayload payload) => Create(session, End, payload, payload.At);

    public static T Read<T>(SyncMessage message) =>
        JsonSerializer.Deserialize<T>(message.PayloadJson, GameJson.Options)
        ?? throw new JsonException($"Empty payload of {message.Type}.");

    private static SyncMessage Create<T>(IGameSession session, string type, T payload, DateTimeOffset at) => new()
    {
        Id = Guid.NewGuid(),
        SessionId = session.Id,
        Type = type,
        SenderRoleId = session.LocalRoleId,
        Timestamp = at,
        Audience = SyncAudience.Everyone,
        PayloadJson = JsonSerializer.Serialize(payload, GameJson.Options),
        SenderDeviceId = session.LocalDeviceId,
    };
}

/// <summary>Applies Hide and Seek messages (own echoes included) to the session. Every operation is idempotent.</summary>
public sealed class HideAndSeekMessageHandler : IGameMessageHandler
{
    public string GameId => HideAndSeekModule.GameId;

    public void Handle(IGameSession session, SyncMessage message)
    {
        if (session is not HideAndSeekSession game || game.Settings.IsLegacy)
        {
            return;
        }

        switch (message.Type)
        {
            case HideAndSeekMessages.Start:
                game.ApplyStart(HideAndSeekMessages.Read<StartPayload>(message));
                break;
            case HideAndSeekMessages.Ask:
                game.ApplyQuestion(HideAndSeekMessages.Read<AskPayload>(message), message.SenderDeviceId);
                break;
            case HideAndSeekMessages.Answer:
                game.ApplyAnswer(HideAndSeekMessages.Read<AnswerPayload>(message), message.SenderDeviceId);
                break;
            case HideAndSeekMessages.Roll:
                game.ApplyRoll(HideAndSeekMessages.Read<RollPayload>(message), message.SenderDeviceId);
                break;
            case HideAndSeekMessages.Task:
                game.ApplyTask(HideAndSeekMessages.Read<TaskPayload>(message));
                break;
            case HideAndSeekMessages.FindReport:
                game.ApplyFindReport(HideAndSeekMessages.Read<FindReport>(message));
                break;
            case HideAndSeekMessages.Found:
                game.ApplyFound(HideAndSeekMessages.Read<FoundPayload>(message));
                break;
            case HideAndSeekMessages.End:
                game.ApplyEnd(HideAndSeekMessages.Read<EndPayload>(message));
                break;
        }
    }
}
