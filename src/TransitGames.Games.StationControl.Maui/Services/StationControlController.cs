using Microsoft.Extensions.Logging;
using TransitGames.Core.Geography;
using TransitGames.Core.Location;
using TransitGames.Core.Sessions;
using TransitGames.Core.Stations;
using TransitGames.Core.Sync;
using TransitGames.Core.Timing;
using TransitGames.Games.StationControl.Sync;
using TransitGames.UI.Services;

namespace TransitGames.Games.StationControl.Maui.Services;

/// <summary>The phone passes a station that needs a decision: the rival holds it, or the chips have run out.</summary>
public sealed record PassedStation(Station Station, int Cost, bool CanPay);

/// <summary>
/// Shared by the screens of the game: the session and every move, published through <see cref="IGameSyncService"/>. While
/// "we are riding" is on it also watches the way and puts one chip on every free station passed, with the phone in a
/// pocket too.
/// </summary>
public sealed class StationControlController
{
    private readonly GameSessionManager _sessions;
    private readonly IGameSyncService _sync;
    private readonly ILocationTracker _location;
    private readonly OnlineSessionCoordinator _online;
    private readonly GameClock _clock;
    private readonly ILogger<StationControlController> _logger;
    private readonly SemaphoreSlim _passing = new(1, 1);
    private LocationSample? _previous;
    private string? _asked;

    public StationControlController(
        GameSessionManager sessions, IGameSyncService sync, ILocationTracker location, OnlineSessionCoordinator online, GameClock clock,
        ILogger<StationControlController> logger)
    {
        _sessions = sessions;
        _sync = sync;
        _location = location;
        _online = online;
        _clock = clock;
        _logger = logger;
        _location.LocationChanged += OnLocationChanged;
        _sessions.CurrentChanged += (_, _) => (_previous, _asked) = (null, null);
    }

    /// <summary>Raised (on any thread) while riding, once per passing.</summary>
    public event EventHandler<PassedStation>? DecisionNeeded;

    /// <summary>The own position changed (on any thread).</summary>
    public event EventHandler<GeoPoint>? Moved;

    public StationControlSession? Session => _sessions.Current as StationControlSession;

    /// <summary>Server time: the order of the moves depends on it.</summary>
    public DateTimeOffset Now => _clock.UtcNow;

    public GeoPoint? LastLocation => _location.LastLocation is { } last && DateTimeOffset.UtcNow - last.Timestamp < TimeSpan.FromMinutes(3) ? last.Point : null;

    public IReadOnlyList<SyncPeer> Peers => _sync.Peers;

    public IReadOnlyList<RemotePlayer> Players => _online.Players;

    /// <summary>The station the phone is at now.</summary>
    public Station? CurrentStation => Session is { } session && LastLocation is { } here
        ? PassDetector.StationAt(here, session.Settings.Stations, session.Settings.StationRadiusMeters)
        : null;

    public async Task<GeoPoint?> CurrentLocationAsync()
    {
        if (LastLocation is { } last)
        {
            return last;
        }

        try
        {
            return (await _location.GetCurrentLocationAsync())?.Point;
        }
        catch (Exception ex) when (ex is FeatureNotSupportedException or FeatureNotEnabledException or PermissionException)
        {
            _logger.LogInformation(ex, "No location available");
            return null;
        }
    }

    public Task StartAsync(GeoPoint? startPoint) => Session is { IsHost: true, IsStarted: false } session
        ? _sync.PublishAsync(StationControlMessages.CreateStart(session, new StartPayload(Now, startPoint)))
        : Task.CompletedTask;

    /// <summary>Makes the move unless it is impossible; returns the reason then.</summary>
    public async Task<MoveProblem> MakeAsync(Func<StationControlSession, Move> create)
    {
        if (Session is not { } session)
        {
            return MoveProblem.NotStarted;
        }

        var move = create(session);
        var problem = session.Board.Check(move);
        if (problem == MoveProblem.None)
        {
            await _sync.PublishAsync(StationControlMessages.CreateMove(session, move));
            if (move is ClaimMove claim)
            {
                session.SetLastStation(claim.StationId);
            }
            else if (move is TollMove toll)
            {
                session.SetLastStation(toll.StationId);
            }
        }

        return problem;
    }

    private async void OnLocationChanged(object? sender, LocationSample sample)
    {
        if (Session is not { IsStarted: true } session)
        {
            return;
        }

        await _passing.WaitAsync();
        try
        {
            var passed = PassDetector.Passed(_previous?.Point, _previous?.Timestamp, sample.Point, sample.Timestamp, session.Settings.Stations, session.Settings.StationRadiusMeters);
            _previous = sample;
            if (passed.Count == 0)
            {
                _asked = null;
            }

            foreach (var station in passed)
            {
                await PassAsync(session, station);
            }

            Moved?.Invoke(this, sample.Point);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Checking the passed stations failed");
        }
        finally
        {
            _passing.Release();
        }
    }

    private async Task PassAsync(StationControlSession session, Station station)
    {
        session.SetLastStation(station.Id);
        if (!session.IsRiding || session.Phase(Now) != StationControlPhase.Playing)
        {
            return;
        }

        var board = session.Board;
        var cost = board.CostToPass(session.LocalTeam, station.Id);
        if (cost == 0)
        {
            return;
        }

        if (board.HoldOf(station.Id) is null && await MakeAsync(s => s.CreateClaim(station.Id, 1, Now, hasGps: true)) == MoveProblem.None)
        {
            return;
        }

        if (_asked != station.Id)
        {
            _asked = station.Id;
            DecisionNeeded?.Invoke(this, new PassedStation(station, cost, board.Score(session.LocalTeam).Chips >= cost));
        }
    }
}
