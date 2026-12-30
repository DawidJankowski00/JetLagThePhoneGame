using System.Globalization;
using TransitGames.Core.Events;
using TransitGames.Core.Geography;
using TransitGames.Games.StationControl.Challenges;
using TransitGames.Games.StationControl.Resources;

namespace TransitGames.Games.StationControl;

/// <summary>Localized texts built from game data.</summary>
public static class StationControlTexts
{
    public static string Team(string team) => team == Teams.First ? StationControlStrings.TeamFirst : StationControlStrings.TeamSecond;

    public static string Chips(int amount) => string.Format(StationControlStrings.ChipsFormat, amount);

    /// <summary>A change: "Chips: +25".</summary>
    public static string Change(int amount) => string.Format(StationControlStrings.ChipsFormat, Signed(amount));

    public static string Signed(int amount) => amount > 0 ? $"+{amount}" : amount < 0 ? $"−{-amount}" : "0";

    public static string Duration(TimeSpan duration)
    {
        duration = duration < TimeSpan.Zero ? TimeSpan.Zero : duration;
        return duration.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)duration.TotalHours}:{duration.Minutes:00}:{duration.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{duration.Minutes}:{duration.Seconds:00}");
    }

    public static string Minutes(double minutes) =>
        minutes < 60 ? string.Format(StationControlStrings.MinutesFormat, Math.Round(minutes))
        : minutes % 60 == 0 ? string.Format(StationControlStrings.HoursFormat, minutes / 60)
        : string.Format(StationControlStrings.HoursMinutesFormat, (int)minutes / 60, minutes % 60);

    public static string Distance(double meters) => meters >= 1000
        ? string.Format(CultureInfo.CurrentCulture, "{0:0.0} km", meters / 1000)
        : string.Format(CultureInfo.CurrentCulture, "{0:0} m", meters);

    public static string LocalTime(DateTimeOffset at)
    {
        var local = at.ToLocalTime();
        return local.ToString(local.Date == DateTime.Today ? "HH:mm" : "ddd HH:mm", CultureInfo.CurrentCulture);
    }

    public static string Preset(StationControlPreset preset) =>
        preset == StationControlPreset.City ? StationControlStrings.PresetCity : StationControlStrings.PresetExpedition;

    public static string Kind(ChallengeKind kind) => kind switch
    {
        ChallengeKind.Fixed => StationControlStrings.KindFixed,
        ChallengeKind.CallYourShot => StationControlStrings.KindCall,
        ChallengeKind.Multiplier => StationControlStrings.KindMultiplier,
        _ => StationControlStrings.KindSteal,
    };

    /// <summary>What the challenge pays: "27 chips", "3 per answer", "+45%".</summary>
    public static string Reward(StationControlSession session, int site, string team)
    {
        var card = session.CardOf(site);
        var reward = session.Board.RewardOf(site, team);
        return card.Kind switch
        {
            ChallengeKind.Fixed => Chips(reward),
            // What is counted gives the challenge away; the team learns it on the spot.
            ChallengeKind.CallYourShot => Knows(session, site)
                ? string.Format(StationControlStrings.RewardPerLevelFormat, reward, card.LocalizedUnit)
                : string.Format(StationControlStrings.RewardPerLevelHiddenFormat, reward),
            ChallengeKind.Multiplier => string.Format(StationControlStrings.RewardMultiplierFormat, reward),
            _ => string.Format(StationControlStrings.RewardStealFormat, reward),
        };
    }

    /// <summary>The sign on the map: the chips, "?", "×" or "«»".</summary>
    public static string Symbol(StationControlSession session, int site, string team) => session.CardOf(site).Kind switch
    {
        ChallengeKind.Fixed => session.Board.RewardOf(site, team).ToString(CultureInfo.CurrentCulture),
        ChallengeKind.CallYourShot => "?",
        ChallengeKind.Multiplier => "×",
        _ => "«»", // arrows are missing in the font of the map
    };

    /// <summary>The team has read the challenge, or it is over: until then only its place is shown.</summary>
    private static bool Knows(StationControlSession session, int site) =>
        session.Board.AttemptOf(site, session.LocalTeam) is not null || session.Board.StateOf(site) != SiteState.Open;

    /// <summary>The title of a challenge, or its place while the team has not read it.</summary>
    private static string Name(StationControlSession session, int site) => Knows(session, site)
        ? session.CardOf(site).LocalizedTitle
        : string.Format(StationControlStrings.ChallengeAtFormat, session.SiteOf(site).Place);

    public static string Problem(MoveProblem problem) =>
        StationControlStrings.ResourceManager.GetString("Problem_" + problem, StationControlStrings.Culture) ?? problem.ToString();

    public static string Headline(StationControlSession session, DateTimeOffset now)
    {
        var (a, b) = (session.Board.Score(Teams.First), session.Board.Score(Teams.Second));
        var over = session.Phase(now) == StationControlPhase.Over;
        return session.Board.Leader is { } leader
            ? string.Format(over ? StationControlStrings.HeadlineWonFormat : StationControlStrings.HeadlineLeadsFormat, Team(leader), Math.Max(a.Stations, b.Stations), Math.Min(a.Stations, b.Stations))
            : string.Format(over ? StationControlStrings.HeadlineDrawFormat : StationControlStrings.HeadlineEvenFormat, a.Stations);
    }

    /// <summary>One line about a move for the log of the game; null for moves nobody needs to read about.</summary>
    public static (string Icon, string Title, string Detail, string Type, GeoPoint? Point)? Describe(StationControlSession session, MoveOutcome outcome)
    {
        var move = outcome.Move;
        var team = Team(move.Team);
        switch (move)
        {
            case ClaimMove claim when session.StationOf(claim.StationId) is { } station:
                var noGps = claim.HasGps ? string.Empty : " · " + StationControlStrings.NoGps;
                return (outcome.Taken ? "🔄" : "🚉",
                    string.Format(outcome.Taken ? StationControlStrings.LogTakenFormat : claim.SeenLead > 0 ? StationControlStrings.LogRaisedFormat : StationControlStrings.LogClaimedFormat, team, station.Name),
                    Change(outcome.Chips) + noGps,
                    outcome.Taken ? StationControlEventTypes.Taken : StationControlEventTypes.Claimed,
                    station.Location);
            case TollMove toll when session.StationOf(toll.StationId) is { } station:
                return ("💸", string.Format(StationControlStrings.LogTollFormat, team, station.Name),
                    string.Format(StationControlStrings.LogTollDetailFormat, outcome.RivalChips) + (toll.HasGps ? string.Empty : " · " + StationControlStrings.NoGps),
                    StationControlEventTypes.Toll, station.Location);
            case OpenMove open:
                return ("📍", string.Format(StationControlStrings.LogOpenedFormat, team, session.SiteOf(open.Site).Place), Knows(session, open.Site) ? session.CardOf(open.Site).LocalizedTitle : string.Empty,
                    StationControlEventTypes.ChallengeOpened, session.SiteOf(open.Site).Location);
            case BeginMove begin:
                return ("⏱️", string.Format(StationControlStrings.LogBeganFormat, team, Name(session, begin.Site)),
                    begin.Level > 0 && Knows(session, begin.Site) ? string.Format(StationControlStrings.LevelFormat, begin.Level, session.CardOf(begin.Site).LocalizedUnit) : string.Empty,
                    StationControlEventTypes.ChallengeStarted, session.SiteOf(begin.Site).Location);
            case ResultMove { Success: true } result:
                return ("✅", string.Format(StationControlStrings.LogDoneFormat, team, Name(session, result.Site)),
                    Change(outcome.Chips) + (outcome.RivalChips < 0 ? " · " + StationControlStrings.LogStolen : string.Empty) + NewOnes(session, outcome),
                    StationControlEventTypes.ChallengeDone, session.SiteOf(result.Site).Location);
            case ResultMove result:
                return ("🚧", string.Format(StationControlStrings.LogFailedFormat, team, Name(session, result.Site)),
                    outcome.Revealed is null ? StationControlStrings.LogRewardUp : StationControlStrings.LogRemoved + NewOnes(session, outcome),
                    StationControlEventTypes.ChallengeFailed, session.SiteOf(result.Site).Location);
            case SwapMove swap:
                return ("♻️", string.Format(StationControlStrings.LogSwappedFormat, session.SiteOf(swap.Site).Place), NewOnes(session, outcome).TrimStart(' ', '·'),
                    StationControlEventTypes.ChallengeSwapped, null);
            case AdjustMove adjust:
                return ("🔧", string.Format(StationControlStrings.LogAdjustedFormat, team, Signed(adjust.Amount)), adjust.Reason, StationControlEventTypes.Adjusted, null);
            case LinkMove link:
                return ("🛤️", string.Format(link.Connected ? StationControlStrings.LogLinkedFormat : StationControlStrings.LogUnlinkedFormat, session.StationOf(link.A)?.Name, session.StationOf(link.B)?.Name),
                    string.Empty, StationControlEventTypes.LinkChanged, null);
            default:
                return null;
        }
    }

    internal static GameEvent? EventFor(StationControlSession session, MoveOutcome outcome) => Describe(session, outcome) is { } entry
        ? GameEvent.Create(session.Id, outcome.Move.At, entry.Type, entry.Title, entry.Detail, entry.Point, outcome.Move.IsHostMove ? null : outcome.Move.Team)
        : null;

    internal static string Undone(StationControlSession session, MoveOutcome outcome) => outcome.Move switch
    {
        ClaimMove claim => string.Format(StationControlStrings.UndoneStationFormat, session.StationOf(claim.StationId)?.Name),
        TollMove toll => string.Format(StationControlStrings.UndoneStationFormat, session.StationOf(toll.StationId)?.Name),
        ResultMove { Site: var site } => string.Format(StationControlStrings.UndoneChallengeFormat, session.CardOf(site).LocalizedTitle),
        _ => StationControlStrings.UndoneOther,
    };

    private static string NewOnes(StationControlSession session, MoveOutcome outcome) => outcome.Revealed is { Count: > 0 } sites
        ? " · " + string.Format(StationControlStrings.LogNewFormat, string.Join(", ", sites.Select(s => session.SiteOf(s).Place)))
        : string.Empty;
}
