using Microsoft.Extensions.Logging;
using TransitGames.Core.Geography;
using TransitGames.Core.Location;
using TransitGames.Core.Sessions;
using TransitGames.Core.Sync;
using TransitGames.Core.Timing;
using TransitGames.Games.Tag.Coins;
using TransitGames.Games.Tag.PowerUps;
using TransitGames.Games.Tag.Sync;
using TransitGames.Geo.Areas;
using TransitGames.UI.Services;

namespace TransitGames.Games.Tag.Maui.Services;

/// <summary>Why the host could not start the game.</summary>
public enum StartProblem
{
    None,
    TooFewPlayers,
    MissingDestinations,

    /// <summary>The game's stations do not allow drawing fair destinations (distance and spacing rules).</summary>
    DrawFailed,
}

/// <summary>The runner's position as the chasers last saw it.</summary>
public sealed record RunnerSighting(GeoPoint Point, DateTimeOffset At);

/// <summary>
/// Shared by the Tag screens: the current session, its area and every action, published through
/// <see cref="IGameSyncService"/> (the state changes when the message comes back — at once for own messages).
/// Also the runner's geofence (reaching the own destination is announced once per turn; the runner confirms it) and
/// the chasers' answer to a bought request for their positions: one fix per request, sent by the phone itself.
/// </summary>
public sealed class TagController
{
    private readonly GameSessionManager _sessions;
    private readonly IGameSyncService _sync;
    private readonly ILocationTracker _location;
    private readonly OnlineSessionCoordinator _online;
    private readonly IClock _clock;
    private readonly ILogger<TagController> _logger;
    private readonly HashSet<string> _announced = [];
    private readonly HashSet<Guid> _answering = [];
    private TagSession? _observed;
    private (Guid SessionId, GameArea Area)? _area;
    private string? _settling;

    public TagController(
        GameSessionManager sessions,
        IGameSyncService sync,
        ILocationTracker location,
        OnlineSessionCoordinator online,
        IClock clock,
        ILogger<TagController> logger)
    {
        _sessions = sessions;
        _sync = sync;
        _location = location;
        _online = online;
        _clock = clock;
        _logger = logger;
        _location.LocationChanged += OnLocationChanged;
        _sessions.CurrentChanged += (_, _) => Observe();
        Observe();
    }

    /// <summary>Raised (on any thread) when the runner enters the radius of their destination, once per turn.</summary>
    public event EventHandler? DestinationInReach;

    public TagSession? Session => _sessions.Current as TagSession;

    public DateTimeOffset Now => _clock.UtcNow;

    public GeoPoint? LastLocation => _location.LastLocation?.Point;

    /// <summary>Players connected to the online game (the roster before the start).</summary>
    public IReadOnlyList<SyncPeer> Peers => _sync.Peers;

    public GameArea? Area
    {
        get
        {
            if (Session is not { Settings.Area: { } definition } session)
            {
                return null;
            }

            if (_area?.SessionId != session.Id)
            {
                _area = (session.Id, GameArea.FromDefinition(definition));
            }

            return _area.Value.Area;
        }
    }

    /// <summary>The newest position of the runner this device received (chasers only; the runner's own device has GPS).</summary>
    public RunnerSighting? LastRunnerSighting =>
        _online.Players.Where(p => p.RoleId == TagRoles.Runner).MaxBy(p => p.Timestamp) is { } ping
            ? new RunnerSighting(ping.Point, ping.Timestamp)
            : null;

    /// <summary>This device's position: the running tracker's last fix, a fresh fix, or null.</summary>
    public async Task<GeoPoint?> CurrentLocationAsync()
    {
        if (_location.LastLocation is { } last && Now - last.Timestamp < TimeSpan.FromMinutes(2))
        {
            return last.Point;
        }

        try
        {
            return (await _location.GetCurrentLocationAsync())?.Point ?? _location.LastLocation?.Point;
        }
        catch (Exception ex) when (ex is FeatureNotSupportedException or FeatureNotEnabledException or PermissionException)
        {
            _logger.LogInformation(ex, "No location available");
            return _location.LastLocation?.Point;
        }
    }

    // ---- Setup -----------------------------------------------------------------------------------------------

    public Task SetDestinationAsync(Guid playerId, GeoPoint point, string name) =>
        Session is { } session && session.CanSetDestination(playerId)
            ? Publish(s => TagMessages.SetDestination(s, new DestinationPayload(playerId, point, name), Now))
            : Task.CompletedTask;

    /// <summary>The host starts the game with everybody who joined; the running order is drawn here.</summary>
    public async Task<StartProblem> StartGameAsync(GeoPoint startPoint)
    {
        if (Session is not { IsHost: true, IsStarted: false } session)
        {
            return StartProblem.None;
        }

        var roster = Peers.Select(p => (p.DeviceId, p.Name)).ToList();
        if (roster.Count < 2)
        {
            return StartProblem.TooFewPlayers;
        }

        var start = session.CreateStart(Now, startPoint, roster, Random.Shared);
        if (start is null)
        {
            return session.Settings.DestinationMode == Destinations.DestinationMode.RandomStations
                ? StartProblem.DrawFailed
                : StartProblem.MissingDestinations;
        }

        await Publish(s => TagMessages.StartGame(s, start));
        return StartProblem.None;
    }

    // ---- Runner ----------------------------------------------------------------------------------------------

    public Task StartRideAsync(TransportMode mode, int minutes) =>
        Session is { } session && session.OpenRide(session.LocalPlayerId) is null && session.QuoteRide(mode, minutes, Now).IsAllowed
            ? Publish(s => TagMessages.StartRide(s, s.CreateRideStart(mode, minutes, Now)))
            : Task.CompletedTask;

    public Task EndRideAsync() =>
        Session is { } session && session.OpenRide(session.LocalPlayerId) is { } ride
            ? Publish(s => TagMessages.EndRide(s, new RideEndPayload(ride.Id, Now)))
            : Task.CompletedTask;

    public Task DrawCardAsync() =>
        Session is { } session && session.DrawBlockReason(Now) == DrawBlock.None
            ? Publish(s => TagMessages.DrawCard(s, s.CreateDraw(Now, Random.Shared)))
            : Task.CompletedTask;

    /// <summary>Completes a challenge or takes a disruption (<paramref name="completed"/>), or vetoes the card.</summary>
    public Task ResolveCardAsync(DrawnCard drawn, bool completed, int count = 1) =>
        Session is { } session && (completed ? session.CanComplete(drawn, Now) : session.CanVeto(drawn, Now))
            ? Publish(s => TagMessages.ResolveCard(s, new CardResolvePayload(drawn.Id, completed, Now, count)))
            : Task.CompletedTask;

    public Task BuyPowerUpAsync(PowerUpKind kind) =>
        Session is { } session && session.QuotePowerUp(kind, Now).IsAllowed
            ? Publish(s => TagMessages.BuyPowerUp(s, s.CreatePowerUp(kind, Now)))
            : Task.CompletedTask;

    /// <summary>
    /// Confirms a catch: the runner with their GPS position, the host (forced) with the last position received, or the start of the
    /// turn when there is none. The next turn starts there.
    /// </summary>
    public async Task ConfirmCatchAsync(Guid? catcherId)
    {
        if (Session is not { } session || !session.CanConfirmCatch(Now))
        {
            return;
        }

        var point = session.IsLocalRunner ? await CurrentLocationAsync() : LastRunnerSighting?.Point;
        point ??= session.CurrentTurn!.StartPoint;
        await Publish(s => TagMessages.ConfirmCatch(s, s.CreateCatch(Now, catcherId, point.Value)));
    }

    public async Task ReportArrivalAsync()
    {
        if (Session is { } session && await CurrentLocationAsync() is { } point && session.CanReportArrival(point, Now))
        {
            await Publish(s => TagMessages.ReportArrival(s, s.CreateArrival(Now)));
        }
    }

    /// <summary>
    /// At the time limit the runner's phone settles the game with its GPS position by itself (once); the host can do
    /// it with the last position received or a point on the map when that phone does not answer.
    /// </summary>
    public async Task SettleTimeUpAsync(GeoPoint? point = null, EndPointSource source = EndPointSource.Gps)
    {
        if (Session is not { } session || !session.CanSettleTimeUp(Now))
        {
            return;
        }

        if (source == EndPointSource.Gps)
        {
            var key = session.Id + "/end";
            if (!session.IsLocalRunner || _settling == key)
            {
                return;
            }

            _settling = key;
            point = await CurrentLocationAsync();
        }

        if (point is { } p)
        {
            await Publish(s => TagMessages.EndGame(s, new EndPayload(Now, p, source)));
        }
        else
        {
            _settling = null; // no GPS fix yet: try again on the next tick
        }
    }

    // ---- Chasers and host ------------------------------------------------------------------------------------

    public Task RequestCatchAsync() =>
        Session is { } session && session.CanRequestCatch(Now)
            ? Publish(s => TagMessages.RequestCatch(s, new CatchRequestPayload(s.CurrentTurn!.Index, Guid.NewGuid(), s.LocalPlayerId, Now)))
            : Task.CompletedTask;

    public Task AdjustCoinsAsync(Guid playerId, int amount, string reason) =>
        Session is { IsHost: true, IsStarted: true } && amount != 0
            ? Publish(s => TagMessages.AdjustCoins(s, new AdjustPayload(Guid.NewGuid(), playerId, amount, reason, Now)))
            : Task.CompletedTask;

    // ---- Answering "where are the chasers?" ------------------------------------------------------------------

    private void Observe()
    {
        if (_observed is not null)
        {
            _observed.StateChanged -= OnStateChanged;
        }

        _observed = Session;
        if (_observed is not null)
        {
            _observed.StateChanged += OnStateChanged;
            OnStateChanged(_observed, EventArgs.Empty); // the request may have come while the game was closed
        }
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (_observed?.LocateRequestToAnswer(Now) is not { } request)
        {
            return;
        }

        lock (_answering)
        {
            if (!_answering.Add(request.Id))
            {
                return;
            }
        }

        // Not from here: the session is just being changed. Reading GPS needs the main thread.
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                if (await CurrentLocationAsync() is { } point && Session?.LocateRequestToAnswer(Now)?.Id == request.Id)
                {
                    await Publish(s => TagMessages.ReportChaser(s, new ChaserSightingPayload(request.Id, s.LocalPlayerId, point, Now)));
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Answering the request for the position failed");
            }
            finally
            {
                lock (_answering)
                {
                    _answering.Remove(request.Id); // without a GPS fix the next change of the game tries again
                }
            }
        });
    }

    private void OnLocationChanged(object? sender, LocationSample sample)
    {
        try
        {
            if (Session is not { } session)
            {
                return;
            }

            session.UpdateOwnPosition(sample.Point);
            if (session.CanReportArrival(sample.Point, Now)
                && _announced.Add($"{session.Id}/{session.CurrentTurn!.Index}/arrival"))
            {
                DestinationInReach?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Checking the destination failed");
        }
    }

    private Task Publish(Func<TagSession, SyncMessage> build) =>
        Session is { } session ? _sync.PublishAsync(build(session)) : Task.CompletedTask;
}
