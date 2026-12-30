using System.Globalization;
using TransitGames.Core.Events;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Games.RegionClaim.Resources;

namespace TransitGames.Games.RegionClaim;

/// <summary>Localized texts built from game data.</summary>
public static class RegionClaimTexts
{
    public static string Duration(TimeSpan duration)
    {
        duration = duration < TimeSpan.Zero ? TimeSpan.Zero : duration;
        return duration.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)duration.TotalHours}:{duration.Minutes:00}:{duration.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{duration.Minutes}:{duration.Seconds:00}");
    }

    /// <summary>Length of a game or a time limit: "20 min", "7 h", "4 days".</summary>
    public static string Length(TimeSpan time) =>
        time.TotalHours >= 48 && time.TotalHours % 24 == 0 ? string.Format(RegionClaimStrings.DaysFormat, time.TotalDays)
        : time.TotalMinutes % 60 == 0 ? string.Format(RegionClaimStrings.HoursFormat, time.TotalHours)
        : string.Format(RegionClaimStrings.MinutesFormat, Math.Round(time.TotalMinutes));

    public static string Distance(double meters) => meters >= 1000
        ? string.Format(CultureInfo.CurrentCulture, "{0:0.0} km", meters / 1000)
        : string.Format(CultureInfo.CurrentCulture, "{0:0} m", meters);

    public static string Area(double km2) => string.Format(CultureInfo.CurrentCulture, km2 < 100 ? "{0:0.0} km²" : "{0:N0} km²", km2);

    public static string LocalTime(DateTimeOffset at)
    {
        var local = at.ToLocalTime();
        return local.ToString(local.Date == DateTime.Today ? "HH:mm" : "ddd HH:mm", CultureInfo.CurrentCulture);
    }

    public static string Preset(RegionClaimPreset preset) => preset == RegionClaimPreset.City ? RegionClaimStrings.PresetCity : RegionClaimStrings.PresetExpedition;

    public static string Problem(MoveProblem problem) =>
        RegionClaimStrings.ResourceManager.GetString("Problem_" + problem, RegionClaimStrings.Culture) ?? problem.ToString();

    /// <summary>"Free", "Amber · can be stolen", "Teal · sealed"...</summary>
    public static string Status(RegionStatus status) => status switch
    {
        { State: RegionState.Free } => RegionClaimStrings.StatusFree,
        { State: RegionState.Claimed } => string.Format(RegionClaimStrings.StatusClaimedFormat, Teams.NameOf(status.Holder!)),
        { State: RegionState.Sealed } => string.Format(RegionClaimStrings.StatusSealedFormat, Teams.NameOf(status.Holder!)),
        _ => string.Format(RegionClaimStrings.StatusStuckFormat, Teams.NameOf(status.Holder!)),
    };

    public static string Headline(RegionClaimSession session, DateTimeOffset now)
    {
        var (a, b) = (session.Board.Score(Teams.First), session.Board.Score(Teams.Second));
        var over = session.Phase(now) == RegionClaimPhase.Over;
        if (session.Board.Leader is not { } leader)
        {
            return string.Format(over ? RegionClaimStrings.HeadlineDrawFormat : RegionClaimStrings.HeadlineEvenFormat, a.Regions);
        }

        return string.Format(over ? RegionClaimStrings.HeadlineWonFormat : RegionClaimStrings.HeadlineLeadsFormat, Teams.NameOf(leader), Math.Max(a.Regions, b.Regions), Math.Min(a.Regions, b.Regions))
            + (a.Regions == b.Regions ? " " + RegionClaimStrings.HeadlineByArea : string.Empty);
    }

    /// <summary>
    /// One line about a move for the log. The rival's challenges stay secret: only that one was opened and how it ended.
    /// </summary>
    /// <param name="showTitles">Titles of all challenges, once the game is over.</param>
    public static (string Icon, string Title, string Detail, string Type, GeoPoint? Point)? Describe(RegionClaimSession session, MoveOutcome outcome, bool showTitles = false)
    {
        var team = Teams.NameOf(outcome.Move.Team);
        string Title(string regionId) => showTitles || session.Board.AttemptOf(regionId, session.LocalTeam) is not null ? session.CardOf(regionId).LocalizedTitle : string.Empty;
        GeoPoint? Point(string regionId) => session.RegionOf(regionId)?.Center;
        return outcome.Move switch
        {
            EnterMove m => ("📌", string.Format(RegionClaimStrings.LogClaimedFormat, team, session.NameOf(m.RegionId)), m.HasGps ? string.Empty : RegionClaimStrings.NoGps, RegionClaimEventTypes.Claimed, Point(m.RegionId)),
            OpenMove m => ("📨", string.Format(RegionClaimStrings.LogOpenedFormat, team, session.NameOf(m.RegionId)), Title(m.RegionId), RegionClaimEventTypes.Opened, Point(m.RegionId)),
            ClockMove m => ("⏱️", string.Format(RegionClaimStrings.LogClockFormat, team, session.NameOf(m.RegionId)), Title(m.RegionId), RegionClaimEventTypes.ClockStarted, Point(m.RegionId)),
            ResultMove { Success: true } m when outcome.Stolen => ("🔀", string.Format(RegionClaimStrings.LogStolenFormat, team, session.NameOf(m.RegionId)), Title(m.RegionId), RegionClaimEventTypes.Stolen, Point(m.RegionId)),
            ResultMove { Success: true } m => ("🔒", string.Format(RegionClaimStrings.LogSealedFormat, team, session.NameOf(m.RegionId)), Title(m.RegionId), RegionClaimEventTypes.SealedRegion, Point(m.RegionId)),
            ResultMove m => ("🚧", string.Format(RegionClaimStrings.LogFailedFormat, team, session.NameOf(m.RegionId)), Title(m.RegionId), RegionClaimEventTypes.Failed, Point(m.RegionId)),
            SpendMove m => ("🎫", string.Format(RegionClaimStrings.LogSpentFormat, team, m.Amount, session.Settings.Currency), m.Note, RegionClaimEventTypes.Spent, null),
            CorrectMove m => ("🔧", string.Format(RegionClaimStrings.LogCorrectedFormat, session.NameOf(m.RegionId)),
                m.Holder is null ? RegionClaimStrings.StatusFree : Status(new RegionStatus(m.Sealed ? RegionState.Sealed : RegionState.Claimed, m.Holder, null)), RegionClaimEventTypes.Corrected, null),
            _ => null,
        };
    }

    internal static GameEvent? EventFor(RegionClaimSession session, MoveOutcome outcome) => Describe(session, outcome) is { } entry
        ? GameEvent.Create(session.Id, outcome.Move.At, entry.Type, entry.Title, entry.Detail, entry.Point, outcome.Move.IsHostMove ? null : outcome.Move.Team)
        : null;

    internal static string Undone(RegionClaimSession session, MoveOutcome outcome) => outcome.Move switch
    {
        EnterMove m => string.Format(RegionClaimStrings.UndoneFormat, session.NameOf(m.RegionId)),
        OpenMove m => string.Format(RegionClaimStrings.UndoneFormat, session.NameOf(m.RegionId)),
        ClockMove m => string.Format(RegionClaimStrings.UndoneFormat, session.NameOf(m.RegionId)),
        ResultMove m => string.Format(RegionClaimStrings.UndoneFormat, session.NameOf(m.RegionId)),
        _ => RegionClaimStrings.UndoneOther,
    };
}
