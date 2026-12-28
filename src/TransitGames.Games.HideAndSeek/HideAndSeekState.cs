using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Games.HideAndSeek.Curses;
using TransitGames.Games.HideAndSeek.Questions;

namespace TransitGames.Games.HideAndSeek;

public enum HideAndSeekPhase
{
    /// <summary>Before the host starts the game: players join.</summary>
    Setup,

    /// <summary>The hider travels; the seekers wait.</summary>
    Hiding,

    /// <summary>The hider's clock runs and the seekers may ask.</summary>
    Seeking,

    /// <summary>The hider moves to another place; the clock stands still and nobody may ask.</summary>
    Relocating,

    /// <summary>The nightly pause: all clocks stand still and no positions are sent.</summary>
    NightBreak,
    GameOver,
}

public sealed record GamePlayer(Guid Id, string Name);

public sealed class HidingRound
{
    public int Index { get; set; }
    public Guid HiderId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FoundAt { get; set; }

    /// <summary>Where the hider was found; the next one leaves from there.</summary>
    public GeoPoint? FoundPoint { get; set; }

    /// <summary>The host confirmed the find because the hider's phone did not.</summary>
    public bool Forced { get; set; }
}

/// <summary>Dice the hider bought and the curse they gave.</summary>
public sealed class CurseRoll
{
    public Guid Id { get; set; }
    public int Round { get; set; }
    public DateTimeOffset At { get; set; }
    public List<int> Dice { get; set; } = [];
    public string CurseId { get; set; } = string.Empty;

    /// <summary>Tasks: when the seekers reported them as done.</summary>
    public DateTimeOffset? DoneAt { get; set; }

    /// <summary>Tasks: the last failed attempt.</summary>
    public DateTimeOffset? FailedAt { get; set; }
}

public sealed record FindReport(Guid Id, int Round, Guid SeekerId, DateTimeOffset At);

/// <summary>State of a game, the same on every device (built from the same messages) except <see cref="Local"/>.</summary>
public sealed class HideAndSeekState
{
    /// <summary>In hiding order.</summary>
    public List<GamePlayer> Players { get; set; } = [];
    public DateTimeOffset? StartedAt { get; set; }
    public List<HidingRound> Rounds { get; set; } = [];
    public List<AskedQuestion> Questions { get; set; } = [];
    public List<CurseRoll> Rolls { get; set; } = [];
    public List<FindReport> FindReports { get; set; } = [];

    /// <summary>The host ended the game before its time limit.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    public LocalNotes Local { get; set; } = new();

    /// <summary>Result of a game played under older rules (see <see cref="HideAndSeekSettings.IsLegacy"/>).</summary>
    public GameResult? LegacyResult { get; set; }
}

/// <summary>What only this phone knows. Never part of a message: the zone would give the hider away.</summary>
public sealed class LocalNotes
{
    /// <summary>Hider: centre of the hiding zone, fixed when the hiding time (or a move) ends.</summary>
    public GeoPoint? ZoneCenter { get; set; }

    public string? ZoneStation { get; set; }

    /// <summary>Hider: the seekers entered the zone; from now on the hider may not move.</summary>
    public DateTimeOffset? EndgameAt { get; set; }

    /// <summary>Hider: start of the walk recorded for a question.</summary>
    public DateTimeOffset? TraceStartedAt { get; set; }

    /// <summary>Seekers: stations crossed out by hand.</summary>
    public HashSet<string> StruckStations { get; set; } = [];
}

/// <summary>A curse that still matters, and until when (null: until the seekers did it).</summary>
public sealed record ActiveCurse(CurseRoll Roll, CurseDefinition Curse, DateTimeOffset? Until);

/// <summary>One hiding run in the standings.</summary>
public sealed record HidingRun(GamePlayer Hider, int Round, TimeSpan Time, bool IsRunning);
