using System.Text.Json;
using NetTopologySuite.Geometries;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Core.Sync;
using TransitGames.Games.Tag.Coins;
using TransitGames.Games.Tag.PowerUps;
using TransitGames.Games.Tag.Sync;
using TransitGames.Geo.Projection;

namespace TransitGames.Games.Tag.Tests;

internal static class TagTestData
{
    public static readonly DateTimeOffset Start = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);
    public static readonly GeoPoint Center = new(52.2297, 21.0122);
    public static readonly LocalProjection Projection = LocalProjection.CenteredOn(Center);

    /// <summary>A small deck whose cards the tests draw by id.</summary>
    public const string DeckJson = """
        { "cards": [
          { "id": "ch-timed", "type": "challenge", "reward": 500, "timeLimitMinutes": 10, "title": "Timed", "description": "Do it fast." },
          { "id": "ch-free", "type": "challenge", "reward": 300, "title": "Free", "description": "Any time." },
          { "id": "ch-count", "type": "challenge", "reward": 100, "maxCount": 5, "title": "Count", "description": "Per item." },
          { "id": "cu-turn", "type": "curse", "reward": 400, "duration": "untilEndOfTurn",
            "restriction": { "kind": "onlyTransport", "modes": ["bus", "tram"] }, "title": "Surface", "description": "Buses and trams only." },
          { "id": "cu-game", "type": "curse", "reward": 600, "duration": "wholeGame",
            "restriction": { "kind": "banTransport", "modes": ["train"] }, "title": "No trains", "description": "No trains." },
          { "id": "cu-double", "type": "curse", "reward": 500, "duration": "minutes:45",
            "restriction": { "kind": "fareMultiplier", "factor": 2 }, "title": "Double", "description": "Fares x2." },
          { "id": "cu-nodraw", "type": "curse", "reward": 200, "duration": "minutes:20", "restriction": { "kind": "noDraw" },
            "title": "Locked", "description": "No drawing." },
          { "id": "cu-veto", "type": "curse", "reward": 700, "duration": "untilEndOfTurn", "restriction": { "kind": "vetoMultiplier", "factor": 3 },
            "title": "Long veto", "description": "Vetoes x3." },
          { "id": "cu-honour", "type": "curse", "reward": 100, "title": "Backwards", "description": "Sit backwards." }
        ] }
        """;

    public static GeoPoint At(double east, double north) => Projection.Unproject(new Coordinate(east, north));

    public static TagSettings Settings(Action<TagSettings>? change = null)
    {
        var settings = new TagSettings
        {
            GameDuration = TimeSpan.FromHours(2),
            HeadStart = TimeSpan.FromMinutes(30),
            VetoDuration = TimeSpan.FromMinutes(30),
            PowerUpDuration = TimeSpan.FromMinutes(10),
            StartingCoins = 1000,
            RewardPercent = 100,
            TimeZoneId = "UTC",
            CardsJson = DeckJson,
            StartedAt = Start.AddMinutes(-10), // the lobby opened before the start
        };
        change?.Invoke(settings);
        return settings;
    }

    /// <summary>What the app does with a message: JSON round trip, the game's handler, then the role change it carries.</summary>
    public static void Deliver(TagSession session, SyncMessage message)
    {
        var json = JsonSerializer.Deserialize<SyncMessage>(JsonSerializer.Serialize(message, GameJson.Options), GameJson.Options)!;
        new TagMessageHandler().Handle(session, json);
        if (json.RoleChange is { } change)
        {
            session.ApplyRoleChange(change, json.Timestamp);
        }
    }
}

/// <summary>An online game on several phones: device 0 is the host; every message reaches every device.</summary>
internal sealed class TagTable
{
    public static readonly DateTimeOffset Start = TagTestData.Start;

    public TagTable(int players = 3, Action<TagSettings>? change = null)
    {
        IGameModule module = new TagModule();
        var settings = TagTestData.Settings(change);
        var json = module.SerializeSettings(settings);
        var sessionId = Guid.NewGuid();
        Ids = [.. Enumerable.Range(1, players).Select(i => new Guid(i, 0, 0, new byte[8]))];
        Devices = [.. Ids.Select((id, i) =>
        {
            var session = (TagSession)module.CreateSession(module.DeserializeSettings(json), TagRoles.Chaser, sessionId);
            session.InitializeDevice(id, isHost: i == 0);
            session.Start(settings.StartedAt!.Value);
            return session;
        })];
    }

    public IReadOnlyList<Guid> Ids { get; }

    public IReadOnlyList<TagSession> Devices { get; }

    public TagSession Host => Devices[0];

    public TagSession Of(Guid playerId) => Devices[Ids.ToList().IndexOf(playerId)];

    public TagSession Runner => Devices.Single(d => d.IsLocalRunner);

    public IEnumerable<TagSession> Chasers => Devices.Where(d => !d.IsLocalRunner);

    public string Name(Guid id) => "P" + (Ids.ToList().IndexOf(id) + 1);

    /// <summary>Destination of player i: i + 2 km east of the centre.</summary>
    public GeoPoint DestinationOf(int index) => TagTestData.At(2000 + index * 1000, 0);

    public void Send(SyncMessage message)
    {
        foreach (var device in Devices)
        {
            TagTestData.Deliver(device, message);
        }
    }

    /// <summary>Every player picks a destination, the host starts; with <paramref name="runner"/> the order is by id, from that player on.</summary>
    public void StartGame(Guid? runner = null, int seed = 1, Func<int, GeoPoint>? destinations = null)
    {
        for (var i = 0; i < Devices.Count; i++)
        {
            var device = Devices[i];
            var destination = destinations?.Invoke(i) ?? DestinationOf(i);
            Send(TagMessages.SetDestination(device, new DestinationPayload(Ids[i], destination, "D" + (i + 1)), Start.AddMinutes(-5)));
        }

        var start = Host.CreateStart(Start, TagTestData.Center, [.. Ids.Select(id => (id, Name(id)))], new Random(seed))
            ?? throw new InvalidOperationException("The game could not start.");
        if (runner is { } first)
        {
            var from = Ids.ToList().IndexOf(first);
            start = start with { Players = [.. Enumerable.Range(0, Ids.Count).Select(i => start.Players.Single(p => p.Id == Ids[(from + i) % Ids.Count]))] };
        }

        Send(TagMessages.StartGame(Host, start));
    }

    public void Catch(DateTimeOffset at, Guid? catcher = null, GeoPoint? point = null)
    {
        var runner = Runner;
        Send(TagMessages.ConfirmCatch(runner, runner.CreateCatch(at, catcher, point ?? TagTestData.At(100, 100))));
    }

    /// <summary>The runner draws <paramref name="cardId"/> (whatever the deck would give) and holds it.</summary>
    public DrawnCard Draw(string cardId, DateTimeOffset at)
    {
        var runner = Runner;
        Send(TagMessages.DrawCard(runner, runner.CreateDraw(at, new Random(1)) with { CardId = cardId }));
        return runner.DrawnCards[^1];
    }

    public void Resolve(DrawnCard drawn, bool completed, DateTimeOffset at, int count = 1) =>
        Send(TagMessages.ResolveCard(Runner, new CardResolvePayload(drawn.Id, completed, at, count)));

    /// <summary>Draws a curse and takes it at once.</summary>
    public void Take(string curseId, DateTimeOffset at) => Resolve(Draw(curseId, at), completed: true, at);

    public void Veto(string cardId, DateTimeOffset at) => Resolve(Draw(cardId, at), completed: false, at);

    public void Buy(PowerUpKind kind, DateTimeOffset at) => Send(TagMessages.BuyPowerUp(Runner, Runner.CreatePowerUp(kind, at)));

    public void Ride(TransportMode mode, int minutes, DateTimeOffset at)
    {
        var runner = Runner;
        Send(TagMessages.StartRide(runner, runner.CreateRideStart(mode, minutes, at)));
        Send(TagMessages.EndRide(runner, new RideEndPayload(runner.OpenRide(runner.LocalPlayerId)!.Id, at.AddMinutes(minutes))));
    }
}
