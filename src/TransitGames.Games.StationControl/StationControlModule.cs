using Microsoft.Extensions.DependencyInjection;
using TransitGames.Core.Events;
using TransitGames.Core.Games;
using TransitGames.Core.Notifications;
using TransitGames.Core.Sessions;
using TransitGames.Core.Sync;
using TransitGames.Games.StationControl.Resources;
using TransitGames.Games.StationControl.Sync;

namespace TransitGames.Games.StationControl;

public sealed class StationControlModule : GameModule<StationControlSettings, StationControlSession>
{
    public const string GameId = "station-control";

    private static readonly TimeSpan NightWarning = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan EndWarning = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan ChallengeWarning = TimeSpan.FromMinutes(2);

    public override string Id => GameId;
    public override string DisplayName => StationControlStrings.GameName;
    public override string Description => StationControlStrings.GameDescription;
    public override string Icon => "🚉";
    public override int MinPlayers => 2;
    public override bool RequiresOnline => true;

    public override IReadOnlyList<GameRole> Roles =>
    [
        new(Teams.First, StationControlStrings.TeamFirst, StationControlStrings.TeamDescription),
        new(Teams.Second, StationControlStrings.TeamSecond, StationControlStrings.TeamDescription),
    ];

    /// <summary>
    /// Both teams see each other: guarding stations, racing to a challenge and bluffing all depend on it. In the other games
    /// sharing stays one-way.
    /// </summary>
    public override LocationSharingPolicy LocationSharing { get; } =
        new([new LocationSharingRule(Teams.First, Teams.Second), new LocationSharingRule(Teams.Second, Teams.First)]);

    protected override bool IsLocationShared(StationControlSession session, DateTimeOffset now) => session.SharesLocation(now);

    protected override StationControlSession CreateSession(StationControlSettings settings, string localRoleId, Guid sessionId) => new(sessionId, settings, localRoleId);

    protected override StationControlSession RestoreSession(GameSessionSnapshot snapshot, StationControlSettings settings) => new(snapshot, settings);

    public override void RegisterServices(IServiceCollection services) => services.AddSingleton<IGameMessageHandler, StationControlMessageHandler>();

    protected override IReadOnlyList<GameNotification> PlanNotifications(StationControlSession session, bool isOnline, DateTimeOffset now)
    {
        if (session.Phase(now) is not (StationControlPhase.Playing or StationControlPhase.Night))
        {
            return [];
        }

        var plan = new List<GameNotification>();
        var end = session.Board.EndsAt;
        if (session.Board.RunningAttempt(session.LocalTeam) is { } attempt && session.Board.DeadlineOf(attempt) is { } deadline && deadline - ChallengeWarning > now)
        {
            plan.Add(new("challenge", session.CardOf(attempt.Site).LocalizedTitle, StationControlStrings.NotifyChallengeTime, deadline - ChallengeWarning));
        }

        if ((session.Settings.Clock.At(now) ?? session.Settings.Clock.Next(now)) is { } night && night.Start < end)
        {
            if (night.Start - NightWarning > now)
            {
                plan.Add(new("night.soon", StationControlStrings.NotifyNightSoonTitle, StationControlStrings.NotifyNightSoonBody, night.Start - NightWarning));
            }

            if (night.End > now && night.End < end)
            {
                plan.Add(new("night.end", StationControlStrings.NotifyNightEndTitle, StationControlStrings.NotifyNightEndBody, night.End));
            }
        }

        if (end - EndWarning > now)
        {
            plan.Add(new("end.soon", StationControlStrings.NotifyEndSoonTitle, StationControlStrings.NotifyEndSoonBody, end - EndWarning));
        }

        if (end > now)
        {
            plan.Add(new("end", StationControlStrings.PhaseOver, StationControlStrings.NotifyEndBody, end));
        }

        return plan;
    }

    /// <summary>What the rival did to us, and moves of ours that turned out to be impossible.</summary>
    public override GameNotification? NotificationFor(GameEvent gameEvent, string localRoleId)
    {
        var isRival = gameEvent.ActorRoleId is { } actor && actor != localRoleId;
        return gameEvent.Type switch
        {
            StationControlEventTypes.GameStarted => new("started", gameEvent.Title, StationControlStrings.NotifyStartedBody),
            StationControlEventTypes.Undone => new("undone." + gameEvent.Id, gameEvent.Title, gameEvent.Details ?? string.Empty),
            StationControlEventTypes.Taken or StationControlEventTypes.ChallengeDone or StationControlEventTypes.ChallengeFailed when isRival =>
                new(gameEvent.Type, gameEvent.Title, gameEvent.Details ?? string.Empty),
            _ => null,
        };
    }

    protected override GameResult DescribeResult(StationControlSession session, DateTimeOffset now)
    {
        if (!session.IsStarted)
        {
            return new GameResult(StationControlStrings.ResultNotStarted, []);
        }

        var board = session.Board;
        return new GameResult(
            StationControlTexts.Headline(session, now),
            [.. Teams.All.Select(t => new GameResultLine(
                StationControlTexts.Team(t),
                string.Format(StationControlStrings.ResultLineFormat, board.Score(t).Stations, board.Score(t).Chips, board.Score(t).ChallengesDone)))]);
    }
}
