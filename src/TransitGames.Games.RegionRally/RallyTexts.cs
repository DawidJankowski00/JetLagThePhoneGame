using System.Globalization;
using TransitGames.Core.Events;
using TransitGames.Core.Games;
using TransitGames.Games.RegionRally.Challenges;
using TransitGames.Games.RegionRally.Resources;

namespace TransitGames.Games.RegionRally;

public static class RallyEventTypes
{
    public const string Started = "rr.started";
    public const string Entered = "rr.entered";
    public const string Escaped = "rr.escaped";
    public const string Done = "rr.done";
    public const string Failed = "rr.failed";
    public const string Opened = "rr.opened";
    public const string Played = "rr.played";
    public const string Cards = "rr.cards";
    public const string Exchange = "rr.exchange";
    public const string Finished = "rr.finished";
    public const string Other = "rr.other";
    public const string Undone = "rr.undone";
    public const string Border = "rr.border";
    public const string Question = "rr.question";
}

/// <summary>Localized texts built from game data.</summary>
public static class RallyTexts
{
    private static string Get(string name) => RallyStrings.ResourceManager.GetString(name, RallyStrings.Culture) ?? name;

    public static string Duration(TimeSpan duration)
    {
        duration = duration < TimeSpan.Zero ? TimeSpan.Zero : duration;
        return duration.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)duration.TotalHours}:{duration.Minutes:00}:{duration.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{duration.Minutes}:{duration.Seconds:00}");
    }

    public static string Length(TimeSpan time) =>
        time.TotalHours >= 48 && time.TotalHours % 24 == 0 ? string.Format(RallyStrings.DaysFormat, time.TotalDays)
        : time.TotalMinutes % 60 == 0 ? string.Format(RallyStrings.HoursFormat, time.TotalHours)
        : string.Format(RallyStrings.MinutesFormat, Math.Round(time.TotalMinutes));

    public static string Distance(double meters) => meters >= 1000
        ? string.Format(CultureInfo.CurrentCulture, "{0:0.0} km", meters / 1000)
        : string.Format(CultureInfo.CurrentCulture, "{0:0} m", meters);

    public static string LocalTime(DateTimeOffset at)
    {
        var local = at.ToLocalTime();
        return local.ToString(local.Date == DateTime.Today ? "HH:mm" : "ddd HH:mm", CultureInfo.CurrentCulture);
    }

    public static string Problem(MoveProblem problem) => problem == MoveProblem.None ? string.Empty : Get("Problem_" + problem);

    public static string Condition(RegionCondition condition, RegionRallySettings settings) =>
        string.Format(Get("Condition_" + settings.Effective(condition)), settings.NameLetter);

    public static string CardName(RallyCard card, RegionRallySettings settings) => card.Kind switch
    {
        CardKind.Express => string.Format(RallyStrings.Card_Express, settings.ExpressMinutes[card.Length - 1]),
        CardKind.Multiplier => string.Format(RallyStrings.Card_Multiplier, card.Length),
        _ => Get("Card_" + card.Kind),
    };

    public static string CardText(RallyCard card, RegionRallySettings settings) => card.Kind switch
    {
        CardKind.Express => string.Format(Get("CardText_Express"), settings.ExpressMinutes[card.Length - 1]),
        CardKind.ExpressFrom or CardKind.Pass => string.Format(Get("CardText_" + card.Kind), Condition(card.Condition, settings)),
        CardKind.Multiplier => string.Format(Get("CardText_Multiplier"), Condition(card.Condition, settings), card.Length),
        _ => Get("CardText_" + card.Kind),
    };

    /// <summary>What a disruption means for the team it is played against.</summary>
    public static string CardHit(RallyCard card) => Get("CardHit_" + card.Kind);

    public static string CardIcon(RallyCard card) => card.Kind switch
    {
        CardKind.Express or CardKind.ExpressFrom => "🚄",
        CardKind.Pass => "🎟️",
        CardKind.Multiplier => "✖️",
        CardKind.Return => "↩️",
        CardKind.Timetable => "🗓️",
        _ => "🚧",
    };

    /// <summary>What a failure costs: "15 min", "in another region", "only one try".</summary>
    public static string Retry(RallyChallenge challenge, RegionRallySettings settings) => challenge.Retry switch
    {
        RetryRule.Never => RallyStrings.RetryNever,
        RetryRule.NextDay => RallyStrings.RetryNextDay,
        RetryRule.Elsewhere => string.Format(RallyStrings.RetryElsewhereFormat, challenge.LocalizedRetry),
        _ => settings.RetryAfter(challenge) is { } wait ? string.Format(RallyStrings.RetryWaitFormat, Length(wait)) : RallyStrings.RetryAtOnce,
    };

    public static string Headline(RegionRallySession session, DateTimeOffset now)
    {
        var board = session.Board;
        if (board.Winner is { } winner)
        {
            return string.Format(RallyStrings.HeadlineFinishedFormat, Teams.NameOf(winner));
        }

        if (board.Leader is not { } leader)
        {
            return RallyStrings.HeadlineEven;
        }

        return string.Format(session.Phase(now) == RallyPhase.Over ? RallyStrings.HeadlineNearerFormat : RallyStrings.HeadlineLeadsFormat,
            Teams.NameOf(leader), board.RegionsLeft(leader), board.RegionsLeft(Teams.Rival(leader)));
    }

    /// <summary>One line about a fact for the log; null = not worth a line.</summary>
    public static (string Icon, string Title, string Detail, string Type)? Describe(RegionRallySession session, Fact fact)
    {
        var team = Teams.NameOf(fact.Team);
        var region = session.NameOf(fact.RegionId);
        var challenge = fact.ChallengeId is { } id ? session.ChallengeOf(id)?.LocalizedTitle ?? id : string.Empty;
        var card = RallyDeck.Find(fact.CardId) is { } known ? CardName(known, session.Settings) : string.Empty;
        string Line(string format) => string.Format(format, team, region, challenge, card, fact.Count);
        return fact.Kind switch
        {
            FactKind.Entered => ("🚏", Line(RallyStrings.LogEntered), fact.IsManual ? RallyStrings.NoGps : string.Empty, RallyEventTypes.Entered),
            FactKind.Escaped => ("🔔", Line(RallyStrings.LogEscaped), string.Empty, RallyEventTypes.Escaped),
            FactKind.CameBack => ("↪️", Line(RallyStrings.LogCameBack), string.Empty, RallyEventTypes.Other),
            FactKind.Done => ("✅", Line(RallyStrings.LogDone), Line(RallyStrings.LogDoneDetail), RallyEventTypes.Done),
            FactKind.DoneSecond => ("☑️", Line(RallyStrings.LogDone), RallyStrings.LogDoneSecond, RallyEventTypes.Done),
            FactKind.Failed => ("❌", Line(RallyStrings.LogFailed), region, RallyEventTypes.Failed),
            FactKind.Opened => ("🔓", Line(RallyStrings.LogOpened), string.Empty, RallyEventTypes.Opened),
            FactKind.NewChallenge => ("🆕", Line(RallyStrings.LogNewChallenge), string.Empty, RallyEventTypes.Other),
            FactKind.Picked => ("🧳", Line(RallyStrings.LogPicked), string.Empty, RallyEventTypes.Other),
            FactKind.PickedNone => ("🧳", Line(RallyStrings.LogPickedNone), string.Empty, RallyEventTypes.Other),
            FactKind.Discarded => ("🗑️", Line(RallyStrings.LogDiscarded), string.Empty, RallyEventTypes.Other),
            FactKind.Played => (CardIcon(RallyDeck.Find(fact.CardId)!), Line(RallyStrings.LogPlayed), region, RallyEventTypes.Played),
            FactKind.SentBack => ("↩️", Line(RallyStrings.LogSentBack), string.Empty, RallyEventTypes.Played),
            FactKind.CardsTaken => ("🔀", Line(RallyStrings.LogCardsTaken), string.Empty, RallyEventTypes.Cards),
            FactKind.CardLost => ("💧", Line(RallyStrings.LogCardLost), string.Empty, RallyEventTypes.Cards),
            FactKind.CardKept => ("🪙", Line(RallyStrings.LogCardKept), string.Empty, RallyEventTypes.Other),
            FactKind.NewTimetable => ("🗓️", RallyStrings.LogNewTimetable, string.Empty, RallyEventTypes.Exchange),
            FactKind.ChallengeKept => ("📎", Line(RallyStrings.LogChallengeKept), string.Empty, RallyEventTypes.Exchange),
            FactKind.Voted => ("🗳️", Line(RallyStrings.LogVoted), string.Empty, RallyEventTypes.Other),
            FactKind.Exchanged => ("🔄", Line(RallyStrings.LogExchanged), string.Empty, RallyEventTypes.Exchange),
            FactKind.ArrivedLate => ("🌙", Line(RallyStrings.LogArrivedLate), string.Empty, RallyEventTypes.Other),
            FactKind.Finished => ("🏁", Line(RallyStrings.LogFinished), fact.IsManual ? RallyStrings.NoGps : string.Empty, RallyEventTypes.Finished),
            FactKind.Corrected => ("🔧", Line(RallyStrings.LogCorrected), fact.Count == 1 ? RallyStrings.StateOpen : RallyStrings.StateLocked, RallyEventTypes.Other),
            _ => null,
        };
    }

    internal static GameEvent? EventFor(RegionRallySession session, Fact fact)
    {
        if (Describe(session, fact) is not { } entry)
        {
            return null;
        }

        var point = fact.RegionId is { } region ? session.Settings.Map.Get(region)?.Center : null;
        return GameEvent.Create(session.Id, fact.At, entry.Type, entry.Title, entry.Detail, point, fact.Team);
    }
}
