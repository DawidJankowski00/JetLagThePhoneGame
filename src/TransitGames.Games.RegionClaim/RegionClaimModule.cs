using Microsoft.Extensions.DependencyInjection;
using TransitGames.Core.Events;
using TransitGames.Core.Games;
using TransitGames.Core.Notifications;
using TransitGames.Core.Sessions;
using TransitGames.Core.Sync;
using TransitGames.Games.RegionClaim.Resources;
using TransitGames.Games.RegionClaim.Sync;

namespace TransitGames.Games.RegionClaim;

public sealed class RegionClaimModule : GameModule<RegionClaimSettings, RegionClaimSession>
{
    public const string GameId = "region-claim";

    private static readonly TimeSpan Warning = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan ChallengeWarning = TimeSpan.FromMinutes(2);

    public override string Id => GameId;
    public override string DisplayName => RegionClaimStrings.GameName;
    public override string Description => RegionClaimStrings.GameDescription;
    public override string Icon => "📌";
    public override int MinPlayers => 2;
    public override bool RequiresOnline => true;

    public override IReadOnlyList<GameRole> Roles =>
    [
        new(Teams.First, Teams.NameOf(Teams.First), RegionClaimStrings.TeamDescription),
        new(Teams.Second, Teams.NameOf(Teams.Second), RegionClaimStrings.TeamDescription),
    ];

    public override LocationSharingPolicy LocationSharing => Teams.SeeEachOther;

    protected override bool IsLocationShared(RegionClaimSession session, DateTimeOffset now) => session.SharesLocation(now);

    protected override RegionClaimSession CreateSession(RegionClaimSettings settings, string localRoleId, Guid sessionId) => new(sessionId, settings, localRoleId);

    protected override RegionClaimSession RestoreSession(GameSessionSnapshot snapshot, RegionClaimSettings settings) => new(snapshot, settings);

    public override void RegisterServices(IServiceCollection services) => services.AddSingleton<IGameMessageHandler, RegionClaimMessageHandler>();

    protected override IReadOnlyList<GameNotification> PlanNotifications(RegionClaimSession session, bool isOnline, DateTimeOffset now)
    {
        if (session.Phase(now) is not (RegionClaimPhase.Playing or RegionClaimPhase.Night))
        {
            return [];
        }

        var end = session.Board.EndsAt;
        var plan = session.Board.OpenAttempts(session.LocalTeam)
            .Select(a => (Attempt: a, Deadline: session.Board.DeadlineOf(a)))
            .Where(x => x.Deadline - ChallengeWarning > now)
            .Select(x => new GameNotification("challenge." + x.Attempt.RegionId, session.CardOf(x.Attempt.RegionId).LocalizedTitle, RegionClaimStrings.NotifyChallengeTime, x.Deadline!.Value - ChallengeWarning))
            .ToList();
        if ((session.Settings.Clock.At(now) ?? session.Settings.Clock.Next(now)) is { } night && night.Start < end)
        {
            if (night.Start - Warning > now)
            {
                plan.Add(new("night.soon", RegionClaimStrings.NotifyNightSoonTitle, RegionClaimStrings.NotifyNightSoonBody, night.Start - Warning));
            }

            if (night.End > now && night.End < end)
            {
                plan.Add(new("night.end", RegionClaimStrings.NotifyNightEndTitle, RegionClaimStrings.NotifyNightEndBody, night.End));
            }
        }

        if (end - Warning > now)
        {
            plan.Add(new("end.soon", RegionClaimStrings.NotifyEndSoonTitle, RegionClaimStrings.NotifyEndSoonBody, end - Warning));
        }

        if (end > now)
        {
            plan.Add(new("end", RegionClaimStrings.PhaseOver, RegionClaimStrings.NotifyEndBody, end));
        }

        return plan;
    }

    /// <summary>What the rival did, own claims made with the phone in a pocket, and moves that turned out to be impossible.</summary>
    public override GameNotification? NotificationFor(GameEvent gameEvent, string localRoleId)
    {
        var isRival = gameEvent.ActorRoleId is { } actor && actor != localRoleId;
        return gameEvent.Type switch
        {
            RegionClaimEventTypes.GameStarted => new("started", gameEvent.Title, RegionClaimStrings.NotifyStartedBody),
            RegionClaimEventTypes.Undone => new("undone." + gameEvent.Id, gameEvent.Title, gameEvent.Details ?? string.Empty),
            RegionClaimEventTypes.Claimed => new(isRival ? "rival.claimed" : "claimed", gameEvent.Title, isRival ? string.Empty : RegionClaimStrings.NotifyClaimedBody),
            RegionClaimEventTypes.SealedRegion or RegionClaimEventTypes.Stolen or RegionClaimEventTypes.Failed when isRival => new(gameEvent.Type, gameEvent.Title, string.Empty),
            _ => null,
        };
    }

    protected override GameResult DescribeResult(RegionClaimSession session, DateTimeOffset now) => !session.IsStarted
        ? new GameResult(RegionClaimStrings.ResultNotStarted, [])
        : new GameResult(RegionClaimTexts.Headline(session, now),
        [
            .. Teams.All.Select(t => new GameResultLine(Teams.NameOf(t), string.Format(
                RegionClaimStrings.ResultLineFormat, session.Board.Score(t).Regions, session.Board.Score(t).Seals, RegionClaimTexts.Area(session.Board.Score(t).AreaKm2)))),
        ]);
}
