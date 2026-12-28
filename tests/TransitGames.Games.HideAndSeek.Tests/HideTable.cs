using System.Text.Json;
using NetTopologySuite.Geometries;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Core.Sync;
using TransitGames.Games.HideAndSeek.Questions;
using TransitGames.Games.HideAndSeek.Sync;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Places;
using TransitGames.Geo.Projection;

namespace TransitGames.Games.HideAndSeek.Tests;

/// <summary>A synthetic 10 × 10 km game area; positions are given in metres east/north of its centre.</summary>
internal static class World
{
    public static readonly GameArea Area = CreateArea();

    public static readonly IReadOnlyList<Station> Stations = CreateStations();

    public static LocalProjection Projection => Area.Projection;

    public static GeoPoint At(double east, double north) => Projection.Unproject(new Coordinate(east, north));

    public static Place PlaceAt(string id, double east, double north) => new(id, id, At(east, north));

    public static bool Contains(Geometry local, GeoPoint point) =>
        local.Covers(GeometryFactories.Local.CreatePoint(Projection.Project(point)));

    /// <summary>A grid of stations every 1.5 km, with names of different length and initial.</summary>
    private static List<Station> CreateStations()
    {
        var stations = new List<Station>();
        for (var east = -4500; east <= 4500; east += 1500)
        {
            for (var north = -4500; north <= 4500; north += 1500)
            {
                var i = stations.Count;
                stations.Add(new Station { Id = "s" + i, Name = (char)('A' + i * 7 % 26) + new string('a', 3 + i * 5 % 11), Location = At(east, north) });
            }
        }

        return stations;
    }

    private static GameArea CreateArea()
    {
        var projection = LocalProjection.CenteredOn(new GeoPoint(52.23, 21.01));
        var square = GeometryFactories.Local.ToGeometry(new Envelope(-5000, 5000, -5000, 5000));
        return GameArea.Create("Test", projection.Unproject(square), GameAreaSource.Drawn);
    }
}

/// <summary>An online game on several phones: device 0 is the host; every message reaches every device.</summary>
internal sealed class HideTable
{
    public static readonly DateTimeOffset Start = new(2026, 9, 1, 8, 0, 0, TimeSpan.Zero);

    public HideTable(int players = 3, Action<HideAndSeekSettings>? change = null)
    {
        IGameModule module = new HideAndSeekModule();
        var settings = new HideAndSeekSettings
        {
            Area = World.Area.ToDefinition(),
            Stations = [.. World.Stations],
            TimeZoneId = "UTC",
            StartedAt = Start.AddMinutes(-10),
        };
        change?.Invoke(settings);
        var json = module.SerializeSettings(settings);
        var sessionId = Guid.NewGuid();
        Ids = [.. Enumerable.Range(1, players).Select(i => new Guid(i, 0, 0, new byte[8]))];
        Devices = [.. Ids.Select((id, i) =>
        {
            var session = (HideAndSeekSession)module.CreateSession(module.DeserializeSettings(json), HideAndSeekRoles.Seeker, sessionId);
            session.InitializeDevice(id, isHost: i == 0);
            session.Start(settings.StartedAt!.Value);
            return session;
        })];
    }

    public IReadOnlyList<Guid> Ids { get; }

    public IReadOnlyList<HideAndSeekSession> Devices { get; }

    public HideAndSeekSession Host => Devices[0];

    public HideAndSeekSession Hider => Devices.Single(d => d.IsHider);

    public HideAndSeekSession Seeker => Devices.First(d => d.IsSeeker);

    /// <summary>End of the hiding time of the first round.</summary>
    public DateTimeOffset SeekingStart => Start + Host.Settings.HidingTime;

    public void Send(SyncMessage message) => Devices.ToList().ForEach(d => Deliver(d, message));

    /// <summary>What the app does with a message: JSON round trip, the game's handler, then the role change it carries.</summary>
    public static void Deliver(HideAndSeekSession session, SyncMessage message)
    {
        var json = JsonSerializer.Deserialize<SyncMessage>(JsonSerializer.Serialize(message, GameJson.Options), GameJson.Options)!;
        new HideAndSeekMessageHandler().Handle(session, json);
        if (json.RoleChange is { } change)
        {
            session.ApplyRoleChange(change, json.Timestamp);
        }
    }

    /// <summary>Player 1 hides first, then 2, 3...</summary>
    public HideTable StartGame()
    {
        Send(HideAndSeekMessages.StartGame(Host, new StartPayload(Start, [.. Ids.Select((id, i) => new GamePlayer(id, "P" + (i + 1)))])));
        return this;
    }

    public AskedQuestion Ask(string questionId, DateTimeOffset at, QuestionSpec? spec = null)
    {
        Send(HideAndSeekMessages.AskQuestion(Seeker, Seeker.CreateQuestion(spec ?? new QuestionSpec(questionId), at)));
        return Seeker.Questions[^1];
    }

    public void Answer(AskedQuestion asked, DateTimeOffset at, HiderAnswer? answer = null) =>
        Send(HideAndSeekMessages.AnswerQuestion(Hider, new AnswerPayload(asked.Id, answer ?? HiderAnswer.Yes, at)));

    public void AskAndAnswer(string questionId, DateTimeOffset at, HiderAnswer? answer = null) =>
        Answer(Ask(questionId, at), at.AddMinutes(1), answer);

    /// <summary>A roll that gives <paramref name="curseId"/>, whatever the dice would say; the coins do not matter.</summary>
    public CurseRoll Roll(string curseId, DateTimeOffset at, params int[] dice)
    {
        Send(HideAndSeekMessages.RollDice(Hider, new RollPayload(Hider.CurrentRound!.Index, Guid.NewGuid(), dice.Length == 0 ? [1] : dice, curseId, at)));
        return Hider.Rolls[^1];
    }

    public void Find(DateTimeOffset at, GeoPoint? point = null) =>
        Send(HideAndSeekMessages.ConfirmFind(Hider, Hider.CreateFound(at, point ?? World.At(100, 100))));
}
