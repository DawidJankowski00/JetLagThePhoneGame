using Microsoft.Extensions.Logging;
using TransitGames.Core.Geography;
using TransitGames.Core.Location;
using TransitGames.Core.Sessions;
using TransitGames.Core.Sync;
using TransitGames.Core.Timing;
using TransitGames.Games.RegionClaim.Sync;
using TransitGames.Geo.Regions;
using TransitGames.UI.Services;

namespace TransitGames.Games.RegionClaim.Maui.Services;

/// <summary>
/// Shared by the screens of the game: the session and every move, published through <see cref="IGameSyncService"/>. It also
/// follows the phone from region to region and claims a free one by itself, with the phone in a pocket too.
/// </summary>
public sealed class RegionClaimController
{
    private readonly GameSessionManager _sessions;
    private readonly IGameSyncService _sync;
    private readonly ILocationTracker _location;
    private readonly OnlineSessionCoordinator _online;
    private readonly GameClock _clock;
    private readonly ILogger<RegionClaimController> _logger;
    private readonly SemaphoreSlim _following = new(1, 1);
    private (Guid SessionId, RegionTracker Tracker)? _tracker;

    public RegionClaimController(
        GameSessionManager sessions, IGameSyncService sync, ILocationTracker location, OnlineSessionCoordinator online, GameClock clock,
        ILogger<RegionClaimController> logger)
    {
        _sessions = sessions;
        _sync = sync;
        _location = location;
        _online = online;
        _clock = clock;
        _logger = logger;
        _location.LocationChanged += OnLocationChanged;
        _sessions.CurrentChanged += (_, _) => _tracker = null;
    }

    /// <summary>The own position changed (on any thread).</summary>
    public event EventHandler<GeoPoint>? Moved;

    public RegionClaimSession? Session => _sessions.Current as RegionClaimSession;

    /// <summary>Server time: the order of the moves depends on it.</summary>
    public DateTimeOffset Now => _clock.UtcNow;

    public GeoPoint? LastLocation => _location.LastLocation is { } last && DateTimeOffset.UtcNow - last.Timestamp < TimeSpan.FromMinutes(3) ? last.Point : null;

    public IReadOnlyList<SyncPeer> Peers => _sync.Peers;

    public IReadOnlyList<RemotePlayer> Players => _online.Players;

    /// <summary>The region the phone is in now, by its last position.</summary>
    public Region? CurrentRegion => Session is { } session && LastLocation is { } here ? session.Settings.Map.Find(here) : null;

    /// <summary>The free region being claimed, and how long it still takes.</summary>
    public (Region Region, TimeSpan Left)? Claiming
    {
        get
        {
            if (Session is not { } session || _tracker is not { } t || t.SessionId != session.Id || t.Tracker.Pending is not { } pending
                || session.Board.StatusOf(pending.RegionId).State != RegionState.Free || session.RegionOf(pending.RegionId) is not { } region)
            {
                return null;
            }

            var left = pending.At - DateTimeOffset.UtcNow;
            return (region, left > TimeSpan.Zero ? left : TimeSpan.Zero);
        }
    }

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

    public async Task StartAsync()
    {
        if (Session is { IsHost: true, IsStarted: false } session)
        {
            var here = await CurrentLocationAsync() is { } point ? session.Settings.Map.Find(point)?.Id : null;
            await _sync.PublishAsync(RegionClaimMessages.CreateStart(session, new StartPayload(Now, here)));
        }
    }

    /// <summary>Makes the move unless it is impossible; returns the reason then.</summary>
    public async Task<MoveProblem> MakeAsync(Func<RegionClaimSession, Move> create)
    {
        if (Session is not { } session)
        {
            return MoveProblem.NotStarted;
        }

        var move = create(session);
        var problem = session.Board.Check(move);
        if (problem == MoveProblem.None)
        {
            await _sync.PublishAsync(RegionClaimMessages.CreateMove(session, move));
        }

        return problem;
    }

    private async void OnLocationChanged(object? sender, LocationSample sample)
    {
        if (Session is not { IsStarted: true } session)
        {
            return;
        }

        await _following.WaitAsync();
        try
        {
            if (_tracker?.SessionId != session.Id)
            {
                _tracker = (session.Id, new RegionTracker(session.Settings.Map, session.Settings.ClaimDelay));
            }

            var tracker = _tracker!.Value.Tracker;
            tracker.Update(sample.Point, sample.AccuracyMeters, sample.Timestamp);

            // Asked at every fix and not only on entering: the region of the start becomes free later, the night ends.
            if (tracker.Current is { } here && session.Board.StatusOf(here).State == RegionState.Free)
            {
                await MakeAsync(s => s.CreateEnter(here, Now, hasGps: true));
            }

            Moved?.Invoke(this, sample.Point);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Following the regions failed");
        }
        finally
        {
            _following.Release();
        }
    }
}
