using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Games.StationControl.Challenges;
using TransitGames.Geo.Network;

namespace TransitGames.Games.StationControl.Tests;

/// <summary>A line of ten stations S0–S9, one kilometre apart, with one challenge of every kind among the first four.</summary>
internal sealed class Table
{
    public static readonly DateTimeOffset Start = new(2027, 5, 3, 8, 0, 0, TimeSpan.Zero);

    private readonly StationControlModule _module = new();

    public Table(Action<StationControlSettings>? change = null)
    {
        Settings = new StationControlSettings
        {
            Stations = [.. Enumerable.Range(0, 10).Select(Station)],
            StartingChips = 20,
            RewardPercent = 100,
            MaxLead = 5,
            TimeZoneId = "UTC",
        };
        Settings.SetNetwork(Enumerable.Range(0, 9).Select(i => new StationLink($"S{i}", $"S{i + 1}", TransitModes.Rail)));
        string[] cards = ["code", "head-clock", "seven-stops", "silent-desk", "board", "dogs", "bakery", "alone", "census", "who"];
        Settings.Challenges = [.. cards.Select((c, i) => new ChallengeSite(c, $"S{i}", Station(i).Location, $"P{i}"))];
        change?.Invoke(Settings);
        Session = Create(Teams.First);
    }

    public StationControlSettings Settings { get; }

    public StationControlSession Session { get; }

    public Board Board => Session.Board;

    public static Station Station(int i) => new() { Id = $"S{i}", Name = $"Stacja {i}", Location = new GeoPoint(52, 21 + i * 0.0146), Modes = TransitModes.Rail };

    public static DateTimeOffset At(double minutes) => Start.AddMinutes(minutes);

    public StationControlSession Create(string team)
    {
        var session = (StationControlSession)_module.CreateSession(Settings, team, Guid.NewGuid());
        session.Start(Start);
        session.ApplyStart(Start, null);
        return session;
    }

    public MoveProblem Play(Move move)
    {
        Session.Apply(move);
        return Board.Log.Single(o => o.Move.Id == move.Id).Problem;
    }

    public static ClaimMove Claim(string team, double minute, int station, int chips, int seen = 0) => new($"S{station}", chips, seen) { Id = Guid.NewGuid(), Team = team, At = At(minute) };

    public static TollMove Toll(string team, double minute, int station) => new($"S{station}") { Id = Guid.NewGuid(), Team = team, At = At(minute) };

    public static OpenMove Open(string team, double minute, int site) => new(site) { Id = Guid.NewGuid(), Team = team, At = At(minute) };

    public static BeginMove Begin(string team, double minute, int site, int level = 0) => new(site, level) { Id = Guid.NewGuid(), Team = team, At = At(minute) };

    public static ResultMove Result(string team, double minute, int site, bool success) => new(site, success) { Id = Guid.NewGuid(), Team = team, At = At(minute) };

    public void Do(string team, double minute, int site, bool success, int level = 0)
    {
        Assert.Equal(MoveProblem.None, Play(Open(team, minute, site)));
        Assert.Equal(MoveProblem.None, Play(Begin(team, minute + 0.1, site, level)));
        Assert.Equal(MoveProblem.None, Play(Result(team, minute + 0.2, site, success)));
    }
}
