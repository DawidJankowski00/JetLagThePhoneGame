using Microsoft.Extensions.Logging;
using TransitGames.Core.Geography;
using TransitGames.Core.Location;
using TransitGames.Core.Sessions;
using TransitGames.Core.Sync;
using TransitGames.Core.Timing;
using TransitGames.Games.RegionRally.Resources;
using TransitGames.Games.RegionRally.Sync;
using TransitGames.Geo.Regions;
using TransitGames.UI.Services;

namespace TransitGames.Games.RegionRally.Maui.Services;

/// <summary>
/// Shared by the screens of the game: the session and every move, published through <see cref="IGameSyncService"/>. It also
/// follows the phone over the borders and warns before one that may not be crossed yet, with the phone in a pocket too.
/// </summary>
public sealed class RegionRallyController
{
    /// <summary>How long the rivals have to answer a question.</summary>
    public static readonly TimeSpan QuestionTime = TimeSpan.FromMinutes(5);

    private readonly GameSessionManager _sessions;
    private readonly IGameSyncService _sync;
    private readonly ILocationTracker _location;
    private readonly OnlineSessionCoordinator _online;
    private readonly GameClock _clock;
    private readonly ILogger<RegionRallyController> _logger;
    private readonly SemaphoreSlim _following = new(1, 1);
    private readonly SemaphoreSlim _settling = new(1, 1);
    private readonly HashSet<string> _revealed = [];
    private (Guid SessionId, RegionTracker Tracker)? _tracker;
    private RegionRallySession? _observed;
    private LocationSample? _anchor;
    private string? _warned;

    public RegionRallyController(
        GameSessionManager sessions, IGameSyncService sync, ILocationTracker location, OnlineSessionCoordinator online, GameClock clock,
        ILogger<RegionRallyController> logger)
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

    public RegionRallySession? Session => _sessions.Current as RegionRallySession;

    /// <summary>Server time: the order of the moves depends on it.</summary>
    public DateTimeOffset Now => _clock.UtcNow;

    public GeoPoint? LastLocation => _location.LastLocation is { } last && DateTimeOffset.UtcNow - last.Timestamp < TimeSpan.FromMinutes(3) ? last.Point : null;

    /// <summary>The border the phone is heading for, while the region is closed.</summary>
    public BorderAhead? Border { get; private set; }

    public IReadOnlyList<SyncPeer> Peers => _sync.Peers;

    public IReadOnlyList<RemotePlayer> Players => _online.Players;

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
            await _sync.PublishAsync(RegionRallyMessages.CreateStart(session, Now));
        }
    }

    /// <summary>Makes the move unless it is impossible; returns the reason then.</summary>
    public async Task<MoveProblem> MakeAsync(Func<RegionRallySession, DateTimeOffset, Move> create)
    {
        if (Session is not { } session)
        {
            return MoveProblem.NotStarted;
        }

        var move = create(session, session.NextAt(Now));
        var problem = session.Board.Check(move);

        // Crossing a border too early is no move, but everybody has to know.
        var isEscape = problem == MoveProblem.Locked && move is EnterMove && !session.Board.Of(session.LocalTeam).IsOutside;
        if (problem == MoveProblem.None || isEscape)
        {
            await _sync.PublishAsync(RegionRallyMessages.CreateMove(session, move));
        }

        return problem;
    }

    public Task AskAsync(RallyQuestion question) =>
        Session is { } session ? _sync.PublishAsync(RegionRallyMessages.CreateQuestion(session, question)) : Task.CompletedTask;

    public Task AnswerAsync(Guid question, int answer) =>
        Session is { } session ? _sync.PublishAsync(RegionRallyMessages.CreateAnswer(session, question, answer, Now)) : Task.CompletedTask;

    /// <summary>The own question still waiting for its result, if the challenge is not reported yet.</summary>
    public static RallyQuestion? OpenQuestion(RegionRallySession session) => session.Questions.LastOrDefault(q =>
        q.Team == session.LocalTeam && !session.Board.Log.Any(o => o.Move is ResultMove m && m.Team == q.Team && m.ChallengeId == q.ChallengeId && m.At > q.At));

    /// <summary>
    /// What happens without anybody tapping: the secret of the team, cards owed to the rival, coins, results of questions.
    /// Called every second while the game is on the screen, and with every position while it is not.
    /// </summary>
    public async Task SettleAsync()
    {
        if (Session is not { Status: SessionStatus.Running } session || !await _settling.WaitAsync(0))
        {
            return;
        }

        try
        {
            if (!session.HasSecret && _sync.State == SyncConnectionState.Connected)
            {
                await _sync.PublishAsync(RegionRallyMessages.CreateSecret(session, Now));
            }

            session.Tick(Now);
            var owed = session.Owed().Where(c => !_revealed.Contains(c.Key)).ToDictionary();
            if (owed.Count > 0)
            {
                _revealed.UnionWith(owed.Keys);
                await _sync.PublishAsync(RegionRallyMessages.CreateReveal(session, owed, Now));
            }

            if (OpenQuestion(session) is { } question && (question.Answer is not null || Now - question.At > QuestionTime))
            {
                await MakeAsync((s, at) => s.CreateResult(question.ChallengeId, question.Answer != question.Right, at));
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Settling the game failed");
        }
        finally
        {
            _settling.Release();
        }
    }

    private void Observe()
    {
        (_tracker, _anchor, _warned, Border) = (null, null, null, null);
        _revealed.Clear();
        if (_observed is not null)
        {
            _observed.Happened -= OnHappened;
        }

        _observed = Session;
        if (_observed is not null)
        {
            _observed.Happened += OnHappened;
        }
    }

    private void OnHappened(object? sender, IReadOnlyList<Fact> facts) => _ = Task.Run(SettleAsync);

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
                _tracker = (session.Id, new RegionTracker(session.Settings.Map, TimeSpan.Zero));
            }

            var tracker = _tracker!.Value.Tracker;
            tracker.Update(sample.Point, sample.AccuracyMeters, sample.Timestamp);
            var team = session.Board.Of(session.LocalTeam);
            if (tracker.Current is { } here && (here != team.RegionId || team.IsOutside))
            {
                await MakeAsync((s, at) => s.CreateEnter(here, at, hasGps: true, sample.Point));
            }

            LookAhead(session, sample);
            await SettleAsync();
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

    /// <summary>Two stops, or a few minutes, before the border of a region that is still closed.</summary>
    private void LookAhead(RegionRallySession session, LocationSample sample)
    {
        var expedition = session.Settings.Preset == RallyPreset.Expedition;
        var team = session.Board.Of(session.LocalTeam);
        if (team.IsHereOpen || team.IsOutside || session.Phase(Now) != RallyPhase.Playing)
        {
            (Border, _anchor) = (null, sample);
            return;
        }

        // The direction comes from a longer stretch than one fix; standing still gives none.
        var stretch = expedition ? 400 : 120;
        if (_anchor is not { } anchor || sample.Timestamp - anchor.Timestamp > TimeSpan.FromMinutes(4))
        {
            _anchor = sample;
            return;
        }

        if (anchor.Point.DistanceTo(sample.Point) < stretch)
        {
            return;
        }

        var ahead = RallyRoute.Ahead(session.Settings.Map, team.RegionId, anchor.Point, sample.Point, session.Settings.Stations, expedition ? 2500 : 600);
        _anchor = sample;
        Border = ahead is { } found && (found.LastStop is not null ? found.StopsLeft <= 2 : found.Meters < (expedition ? 4000 : 700)) ? found : null;
        if (Border is { } border && _warned != team.RegionId)
        {
            _warned = team.RegionId;
            session.WarnOfBorder(string.Format(RallyStrings.BorderTitleFormat, session.NameOf(team.RegionId)), Describe(border), Now);
        }
    }

    public static string Describe(BorderAhead border) => border.LastStop is { } stop
        ? string.Format(RallyStrings.BorderStopFormat, stop.Name)
        : string.Format(RallyStrings.BorderNearFormat, RallyTexts.Distance(border.Meters));
}
