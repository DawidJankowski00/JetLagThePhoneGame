using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using TransitGames.Core.Events;
using TransitGames.Core.Games;
using TransitGames.Core.Notifications;
using TransitGames.Core.Persistence;
using TransitGames.Core.Sessions;
using TransitGames.Core.Sync;
using TransitGames.Games.HideAndSeek.Legacy;
using TransitGames.Games.HideAndSeek.Resources;
using TransitGames.Games.HideAndSeek.Sync;

namespace TransitGames.Games.HideAndSeek;

public sealed class HideAndSeekModule : GameModule<HideAndSeekSettings, HideAndSeekSession>
{
    public const string GameId = "hide-and-seek";

    /// <summary>How long before the end of the hiding time the hider is reminded.</summary>
    private static readonly TimeSpan HidingWarning = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan AnswerWarning = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan NightWarning = TimeSpan.FromMinutes(30);

    public override string Id => GameId;
    public override string DisplayName => HideAndSeekStrings.GameName;
    public override string Description => HideAndSeekStrings.GameDescription;
    public override string Icon => "🔍";
    public override int MinPlayers => 2;

    /// <summary>Rounds, coins and photos need one shared state.</summary>
    public override bool RequiresOnline => true;

    /// <summary>Everybody joins as a seeker; the start draws who hides first.</summary>
    public override string? InitialRoleId => HideAndSeekRoles.Seeker;

    public override IReadOnlyList<GameRole> Roles =>
    [
        new(HideAndSeekRoles.Hider, HideAndSeekStrings.RoleHider, HideAndSeekStrings.RoleHiderDescription),
        new(HideAndSeekRoles.Seeker, HideAndSeekStrings.RoleSeeker, HideAndSeekStrings.RoleSeekerDescription),
    ];

    /// <summary>The hider sees the seekers live; the hider's location is never shared.</summary>
    public override LocationSharingPolicy LocationSharing { get; } =
        new([new LocationSharingRule(HideAndSeekRoles.Hider, HideAndSeekRoles.Seeker)]);

    protected override bool IsLocationShared(HideAndSeekSession session, DateTimeOffset now) => session.SharesLocation(now);

    protected override HideAndSeekSession CreateSession(HideAndSeekSettings settings, string localRoleId, Guid sessionId) =>
        new(sessionId, settings, localRoleId);

    protected override HideAndSeekSession RestoreSession(GameSessionSnapshot snapshot, HideAndSeekSettings settings) =>
        new(snapshot, settings);

    public override void RegisterServices(IServiceCollection services)
    {
        services.AddSingleton<IGameMessageHandler, HideAndSeekMessageHandler>();
        services.AddSingleton<IGameSessionMigration, CardRoundMigration>();
    }

    /// <summary>End of the hiding time and of a move, answers running late, the night break and the time limit.</summary>
    protected override IReadOnlyList<GameNotification> PlanNotifications(HideAndSeekSession session, bool isOnline, DateTimeOffset now)
    {
        if (session.Status != SessionStatus.Running || session.CurrentRound is not { } round || session.Phase(now) == HideAndSeekPhase.GameOver
            || session.GameEndsAt is not { } end)
        {
            return [];
        }

        var plan = new List<GameNotification>();
        void Add(string key, string title, string body, DateTimeOffset at)
        {
            if (at > now && at < end)
            {
                plan.Add(new(key, title, body, at));
            }
        }

        var hidingEnd = session.HidingEndsAt(round);
        if (session.IsHider)
        {
            Add($"r{round.Index}.hiding.soon", HideAndSeekStrings.NotifyHidingSoonTitle, HideAndSeekStrings.NotifyHidingSoonBody, hidingEnd - HidingWarning);
            foreach (var question in session.Questions.Where(q => !q.IsAnswered))
            {
                Add("answer." + question.Id, HideAndSeekStrings.NotifyAnswerSoonTitle, HideAndSeekStrings.NotifyAnswerSoonBody, session.AnswerDeadline(question) - AnswerWarning);
            }
        }

        Add($"r{round.Index}.hiding.end", HideAndSeekStrings.NotifyHidingOverTitle,
            session.IsHider ? HideAndSeekStrings.NotifyHidingOverHider : HideAndSeekStrings.NotifyHidingOverSeeker, hidingEnd);
        if (session.RelocationEndsAt(now) is { } moved)
        {
            Add("relocation.end", HideAndSeekStrings.NotifyMovedTitle, session.IsHider ? HideAndSeekStrings.NotifyHidingOverHider : HideAndSeekStrings.NotifyMovedSeeker, moved);
        }

        if ((session.Settings.Clock.At(now) ?? session.Settings.Clock.Next(now)) is { } night)
        {
            Add("night.soon", HideAndSeekStrings.NotifyNightSoonTitle, HideAndSeekStrings.NotifyNightSoonBody, night.Start - NightWarning);
            Add("night.start", HideAndSeekStrings.NotifyNightStartTitle, string.Format(HideAndSeekStrings.NotifyNightStartFormat, HideAndSeekTexts.LocalTime(night.End)), night.Start);
            Add("night.end", HideAndSeekStrings.NotifyNightEndTitle, HideAndSeekStrings.NotifyNightEndBody, night.End);
        }

        plan.Add(new("timeup", HideAndSeekStrings.NotifyTimeUpTitle, HideAndSeekStrings.NotifyTimeUpBody, end));
        return plan;
    }

    /// <summary>News from the others: questions and finds for the hider; answers, curses and rounds for the seekers.</summary>
    public override GameNotification? NotificationFor(GameEvent gameEvent, string localRoleId)
    {
        var hider = localRoleId == HideAndSeekRoles.Hider;
        var details = gameEvent.Details ?? string.Empty;
        return gameEvent.Type switch
        {
            HideAndSeekEvents.QuestionAsked when hider => new("q." + gameEvent.Id, string.Format(HideAndSeekStrings.NotifyQuestionFormat, gameEvent.Title), details),
            HideAndSeekEvents.QuestionAnswered when !hider => new("a." + gameEvent.Id, HideAndSeekStrings.NotifyAnswerTitle, $"{gameEvent.Title} {details}"),
            HideAndSeekEvents.CurseRolled when !hider => new("curse." + gameEvent.Id, gameEvent.Title, details),
            HideAndSeekEvents.FindReported when hider => new("find." + gameEvent.Id, HideAndSeekStrings.NotifyFindTitle, gameEvent.Title),
            HideAndSeekEvents.ThermometerStarted when hider => new("thermo." + gameEvent.Id, gameEvent.Title, details),
            HideAndSeekEvents.EndgameStarted when hider => new("endgame", gameEvent.Title, HideAndSeekStrings.NotifyEndgameBody),
            HideAndSeekEvents.RoundStarted => new("round", HideAndSeekStrings.NotifyRoundTitle, gameEvent.Title),
            HideAndSeekEvents.GameEnded => new("end", HideAndSeekStrings.NotifyGameEndedTitle, gameEvent.Title),
            _ => null,
        };
    }

    protected override GameResult DescribeResult(HideAndSeekSession session, DateTimeOffset now)
    {
        if (session.LegacyResult is { } legacy)
        {
            return legacy;
        }

        if (!session.IsStarted)
        {
            return new GameResult(HideAndSeekTexts.Headline(session, now), []);
        }

        var standings = session.Standings(now).Select((s, i) => new GameResultLine(
            string.Format(HideAndSeekStrings.StandingFormat, i + 1, s.Player.Name),
            s.Best is { } best ? HideAndSeekTexts.Duration(best.Time) : HideAndSeekStrings.NotHiddenYet));
        var rounds = session.Rounds.Select(r => new GameResultLine(
            string.Format(HideAndSeekStrings.RoundRowFormat, r.Index + 1, session.NameOf(r.HiderId)),
            string.Format(
                HideAndSeekStrings.RoundRowDetailsFormat,
                HideAndSeekTexts.Duration(session.ScoreOf(r, now)),
                session.QuestionsOf(r.Index).Count.ToString(CultureInfo.CurrentCulture),
                session.Rolls.Count(x => x.Round == r.Index).ToString(CultureInfo.CurrentCulture))));
        return new GameResult(HideAndSeekTexts.Headline(session, now), [.. standings, .. rounds]);
    }
}

public static class HideAndSeekRoles
{
    public const string Hider = "hider";
    public const string Seeker = "seeker";
}
