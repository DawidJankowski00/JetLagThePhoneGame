using Microsoft.Extensions.DependencyInjection;
using TransitGames.Core.Events;
using TransitGames.Core.Games;
using TransitGames.Core.Notifications;
using TransitGames.Core.Sessions;
using TransitGames.Core.Sync;
using TransitGames.Games.RegionRally.Resources;
using TransitGames.Games.RegionRally.Sync;

namespace TransitGames.Games.RegionRally;

public sealed class RegionRallyModule : GameModule<RegionRallySettings, RegionRallySession>
{
    public const string GameId = "region-rally";

    private static readonly TimeSpan Warning = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan ExpressWarning = TimeSpan.FromMinutes(3);

    public override string Id => GameId;
    public override string DisplayName => RallyStrings.GameName;
    public override string Description => RallyStrings.GameDescription;
    public override string Icon => "🧳";
    public override int MinPlayers => 2;
    public override bool RequiresOnline => true;

    public override IReadOnlyList<GameRole> Roles =>
    [
        new(Teams.First, Teams.NameOf(Teams.First), RallyStrings.TeamDescription),
        new(Teams.Second, Teams.NameOf(Teams.Second), RallyStrings.TeamDescription),
    ];

    public override LocationSharingPolicy LocationSharing => Teams.SeeEachOther;

    protected override bool IsLocationShared(RegionRallySession session, DateTimeOffset now) => session.SharesLocation(now);

    protected override RegionRallySession CreateSession(RegionRallySettings settings, string localRoleId, Guid sessionId) => new(sessionId, settings, localRoleId);

    protected override RegionRallySession RestoreSession(GameSessionSnapshot snapshot, RegionRallySettings settings) => new(snapshot, settings);

    public override void RegisterServices(IServiceCollection services) => services.AddSingleton<IGameMessageHandler, RegionRallyMessageHandler>();

    protected override IReadOnlyList<GameNotification> PlanNotifications(RegionRallySession session, bool isOnline, DateTimeOffset now)
    {
        if (session.Phase(now) is not (RallyPhase.Playing or RallyPhase.Night))
        {
            return [];
        }

        var board = session.Board;
        var team = board.Of(session.LocalTeam);
        var end = board.EndsAt;
        var plan = team.Waits
            .Where(w => w.Value > now && w.Value < end && board.Slots.Contains(w.Key))
            .Select(w => new GameNotification("again." + w.Key, session.ChallengeOf(w.Key)?.LocalizedTitle ?? w.Key, RallyStrings.NotifyAgainBody, w.Value))
            .ToList();
        if (team.ExpressUntil is { } express && express - ExpressWarning > now)
        {
            plan.Add(new("express", RallyStrings.NotifyExpressTitle, RallyStrings.NotifyExpressBody, express - ExpressWarning));
        }

        if ((session.Settings.Clock.At(now) ?? session.Settings.Clock.Next(now)) is { } night && night.Start < end)
        {
            if (night.Start - Warning > now)
            {
                plan.Add(new("night.soon", RallyStrings.NotifyNightSoonTitle, RallyStrings.NotifyNightSoonBody, night.Start - Warning));
            }

            var morning = team.RestsUntil > night.End ? team.RestsUntil.Value : night.End;
            if (morning > now && morning < end)
            {
                plan.Add(new("night.end", RallyStrings.NotifyNightEndTitle, RallyStrings.NotifyNightEndBody, morning));
            }
        }
        else if (!session.Settings.NightBreakEnabled && session.StartedAt is { } start)
        {
            var round = (int)((now - start) / session.Settings.ExchangeInterval) + 1;
            var opens = start + round * session.Settings.ExchangeInterval;
            if (opens < end)
            {
                plan.Add(new("exchange", RallyStrings.NotifyExchangeTitle, RallyStrings.NotifyExchangeBody, opens));
            }
        }

        if (end - Warning > now)
        {
            plan.Add(new("end.soon", RallyStrings.NotifyEndSoonTitle, RallyStrings.NotifyEndSoonBody, end - Warning));
        }

        if (end > now)
        {
            plan.Add(new("end", RallyStrings.PhaseOver, RallyStrings.NotifyEndBody, end));
        }

        return plan;
    }

    /// <summary>What the rival did, borders crossed with the phone in a pocket, and moves that turned out to be impossible.</summary>
    public override GameNotification? NotificationFor(GameEvent gameEvent, string localRoleId)
    {
        var isRival = gameEvent.ActorRoleId is { } actor && actor != localRoleId;
        return gameEvent.Type switch
        {
            RallyEventTypes.Started => new("started", gameEvent.Title, RallyStrings.NotifyStartedBody),
            RallyEventTypes.Undone or RallyEventTypes.Finished or RallyEventTypes.Escaped => new(gameEvent.Type, gameEvent.Title, gameEvent.Details ?? string.Empty),
            RallyEventTypes.Border => new("border", gameEvent.Title, gameEvent.Details ?? string.Empty),
            RallyEventTypes.Question when isRival => new("question", RallyStrings.NotifyQuestionTitle, RallyStrings.NotifyQuestionBody),
            RallyEventTypes.Entered when !isRival => new("entered", gameEvent.Title, gameEvent.Details ?? string.Empty),
            RallyEventTypes.Opened or RallyEventTypes.Played or RallyEventTypes.Cards when isRival => new(gameEvent.Type, gameEvent.Title, gameEvent.Details ?? string.Empty),
            RallyEventTypes.Cards => new(gameEvent.Type, gameEvent.Title, gameEvent.Details ?? string.Empty),
            _ => null,
        };
    }

    protected override GameResult DescribeResult(RegionRallySession session, DateTimeOffset now) => !session.IsStarted
        ? new GameResult(RallyStrings.ResultNotStarted, [])
        : new GameResult(RallyTexts.Headline(session, now),
        [
            .. Teams.All.Select(t => new GameResultLine(Teams.NameOf(t), string.Format(
                RallyStrings.ResultLineFormat, session.Board.Of(t).Opened.Count, session.Board.Of(t).Challenges, session.Board.RegionsLeft(t)))),
        ]);
}
