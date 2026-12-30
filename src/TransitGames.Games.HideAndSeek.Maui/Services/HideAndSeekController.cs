using Microsoft.Extensions.Logging;
using TransitGames.Core.Geography;
using TransitGames.Core.Location;
using TransitGames.Core.Sessions;
using TransitGames.Core.Sync;
using TransitGames.Core.Timing;
using TransitGames.Games.HideAndSeek.Cards;
using TransitGames.Games.HideAndSeek.Elimination;
using TransitGames.Games.HideAndSeek.Questions;
using TransitGames.Games.HideAndSeek.Sync;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Overpass;
using TransitGames.Geo.Places;
using TransitGames.Geo.Weather;
using TransitGames.Tracking;
using TransitGames.Tracking.Storage;
using TransitGames.UI.Services;

namespace TransitGames.Games.HideAndSeek.Maui.Services;

/// <summary>
/// Shared by the Hide and Seek screens: the current session, its area, what the answers leave of the map and every
/// action, published through <see cref="IGameSyncService"/> (the state changes when the message comes back — at once
/// for own messages). It also watches the hider's phone while no screen is open: the zone is fixed with the first
/// position after the hiding time, and a seeker's position inside the zone starts the end game.
/// </summary>
public sealed class HideAndSeekController
{
    private static readonly TimeSpan FreshLocation = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan SwapPatience = TimeSpan.FromSeconds(20);

    private readonly GameSessionManager _sessions;
    private readonly IGameSyncService _sync;
    private readonly ILocationTracker _location;
    private readonly OnlineSessionCoordinator _online;
    private readonly TrackingCoordinator _tracking;
    private readonly TrackRecorder _recorder;
    private readonly ITrackStore _tracks;
    private readonly PlaceCatalog _places;
    private readonly BoundaryService _boundaries;
    private readonly WeatherService _weather;
    private readonly IClock _clock;
    private readonly ILogger<HideAndSeekController> _logger;
    private readonly SemaphoreSlim _computeLock = new(1, 1);
    private (Guid SessionId, GameArea Area)? _area;
    private (string Key, EliminationResult Result)? _elimination;
    private Guid? _prefetched;

    public HideAndSeekController(
        GameSessionManager sessions,
        IGameSyncService sync,
        ILocationTracker location,
        OnlineSessionCoordinator online,
        TrackingCoordinator tracking,
        TrackRecorder recorder,
        ITrackStore tracks,
        PlaceCatalog places,
        BoundaryService boundaries,
        WeatherService weather,
        IClock clock,
        ILogger<HideAndSeekController> logger)
    {
        _sessions = sessions;
        _sync = sync;
        _location = location;
        _online = online;
        _tracking = tracking;
        _recorder = recorder;
        _tracks = tracks;
        _places = places;
        _boundaries = boundaries;
        _weather = weather;
        _clock = clock;
        _logger = logger;
        _location.LocationChanged += (_, sample) => Watch(sample.Point);
        _online.RemoteLocationReceived += (_, _) => Watch(null);
    }

    public HideAndSeekSession? Session => _sessions.Current as HideAndSeekSession;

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

    /// <summary>A circle around a point as a map shape (WGS84).</summary>
    public NetTopologySuite.Geometries.Geometry? Circle(GeoPoint center, double radiusMeters) =>
        Area is { } area ? area.Projection.Unproject(Spatial.GeoOps.Circle(area.Projection.Project(center), radiusMeters)) : null;

    /// <summary>Applies the answers of the round to the area. Cached: recomputed only when they change.</summary>
    public async Task<EliminationResult?> ComputeAsync()
    {
        if (Session is not { } session || Area is not { } area)
        {
            return null;
        }

        var answers = session.MapAnswers();
        var struck = session.Local.StruckStations.Order(StringComparer.Ordinal).ToList();
        var key = $"{session.Id}|{session.CurrentRound?.Index}|{string.Join(';', answers.Select(a => a.Asked.Id))}|{string.Join(';', struck)}";
        await _computeLock.WaitAsync();
        try
        {
            if (_elimination?.Key == key)
            {
                return _elimination.Value.Result;
            }

            var result = await Task.Run(() => EliminationEngine.Compute(area, session.Settings.Stations, session.Settings.ZoneRadiusMeters, answers, struck));
            _elimination = (key, result);
            return result;
        }
        finally
        {
            _computeLock.Release();
        }
    }

    /// <summary>This device's position: the running tracker's last fix, a fresh fix, or null.</summary>
    public async Task<LocationSample?> CurrentLocationAsync()
    {
        if (_location.LastLocation is { } last && Now - last.Timestamp < FreshLocation)
        {
            return last;
        }

        try
        {
            return await _location.GetCurrentLocationAsync() ?? _location.LastLocation;
        }
        catch (Exception ex) when (ex is FeatureNotSupportedException or FeatureNotEnabledException or PermissionException)
        {
            _logger.LogInformation(ex, "No location available");
            return _location.LastLocation;
        }
    }

    // ---- Game ------------------------------------------------------------------------------------------------

    /// <summary>The host starts the game with everybody who joined; the order of hiding is drawn here.</summary>
    /// <returns>False when there are too few players.</returns>
    public async Task<bool> StartGameAsync()
    {
        if (Session?.CreateStart(Now, [.. Peers.Select(p => new GamePlayer(p.DeviceId, p.Name))], Random.Shared) is not { } start)
        {
            return false;
        }

        await Publish(s => HideAndSeekMessages.StartGame(s, start));
        return true;
    }

    public Task EndGameAsync() =>
        Session is { IsHost: true, IsStarted: true } ? Publish(s => HideAndSeekMessages.EndGame(s, new EndPayload(Now))) : Task.CompletedTask;

    public Task ReportFindAsync() =>
        Session is { } session && session.CanReportFind(Now)
            ? Publish(s => HideAndSeekMessages.ReportFind(s, new FindReport(Guid.NewGuid(), s.CurrentRound!.Index, s.LocalPlayerId, Now)))
            : Task.CompletedTask;

    /// <summary>
    /// The hider confirms being found; the host can do it when that phone does not answer. The next player leaves from
    /// here: when the host confirms, from the last known position of a seeker.
    /// </summary>
    public async Task ConfirmFindAsync()
    {
        if (Session is not { } session || !session.CanConfirmFind(Now))
        {
            return;
        }

        var foundAt = Now; // not after waiting for GPS
        var point = (await CurrentLocationAsync())?.Point;
        if (Session is { } current && current.CanConfirmFind(foundAt))
        {
            await Publish(s => HideAndSeekMessages.ConfirmFind(s, s.CreateFound(foundAt, point)));
        }
    }

    // ---- Seekers ---------------------------------------------------------------------------------------------

    /// <summary>Asks a question with everything its answer is computed from.</summary>
    /// <returns>False when the map data of the question could not be loaded: the hider then answers without a hint.</returns>
    public async Task<bool> AskAsync(MenuQuestion question, double? radiusMeters)
    {
        if (Session is not { } session || Area is not { } area)
        {
            return true;
        }

        var here = await CurrentLocationAsync();
        var spec = await SpecAsync(session, area, question, here?.Point, here?.AltitudeMeters, radiusMeters, session.Thermometer?.From);
        if (session.CanAsk(question, Now).IsAllowed) // loading may have taken a while
        {
            await Publish(s => HideAndSeekMessages.AskQuestion(s, s.CreateQuestion(spec, Now)));
        }

        return IsComplete(question, spec);
    }

    /// <summary>Everything the answer is computed from, for seekers at <paramref name="here"/>.</summary>
    private async Task<QuestionSpec> SpecAsync(
        HideAndSeekSession session, GameArea area, MenuQuestion question, GeoPoint? here, double? altitude, double? radiusMeters, GeoPoint? from) => new(
        question.Id,
        here,
        question.Kind == QuestionKind.Altitude ? altitude : null,
        HideAndSeekTexts.DistanceOf(question, session.Settings) ?? (question.Kind == QuestionKind.Radar ? radiusMeters : null),
        NeedsPlaces(question) && here is { } place ? await PlacesAsync(session, area, question, place) : null,
        question.Kind is QuestionKind.LongerStationName or QuestionKind.EarlierStationName or QuestionKind.SameInitial && here is { } spot
            ? new QuestionGeometry(area, session.Settings.Stations).NearestStation(spot)?.Name
            : null,
        question.Kind == QuestionKind.CameCloser ? from : null,
        question.Kind == QuestionKind.MoreWeather ? await WeatherAsync(area, question) : null);

    private static bool NeedsPlaces(MenuQuestion question) => question.Kind is QuestionKind.SameRegion or QuestionKind.SameNearest or QuestionKind.CloserToPlace;

    private static bool IsComplete(MenuQuestion question, QuestionSpec spec) =>
        (!NeedsPlaces(question) || spec.Places is not null) && (question.Kind != QuestionKind.MoreWeather || spec.Weather is not null);

    private async Task<WeatherGrid?> WeatherAsync(GameArea area, MenuQuestion question)
    {
        try
        {
            return await _weather.GetAsync(area, question.Weather);
        }
        catch (WeatherException ex)
        {
            _logger.LogInformation(ex, "No weather for the question {Question}", question.Id);
            return null;
        }
    }

    /// <summary>What the seekers can know before they ask about the weather: the value here, and the lowest and highest in the area.</summary>
    public async Task<(double Here, double Lowest, double Highest)?> PreviewWeatherAsync(MenuQuestion question) =>
        Area is { } area && await CurrentLocationAsync() is { } here && await WeatherAsync(area, question) is { } grid
            ? (grid.ValueAt(here.Point), grid.Values.Min(), grid.Values.Max())
            : null;

    /// <summary>The seekers set off with a thermometer.</summary>
    /// <returns>False without a position.</returns>
    public async Task<bool> StartThermometerAsync(MenuQuestion question)
    {
        if (await CurrentLocationAsync() is not { } here)
        {
            return false;
        }

        if (Session is { } session && session.CanAsk(question, Now).IsAllowed)
        {
            await Publish(s => HideAndSeekMessages.StartThermometer(s, s.CreateThermometer(question, here.Point, Now)));
        }

        return true;
    }

    /// <param name="stops">Expert mode: how many cards the hider gets for it.</param>
    public Task ReportTaskAsync(CurseRoll roll, bool done, int stops = 0) =>
        Session is { IsSeeker: true }
            ? Publish(s => HideAndSeekMessages.ReportTask(s, new TaskPayload(roll.Id, done, Now, s.CreateDraw(stops, stops, Random.Shared))))
            : Task.CompletedTask;

    /// <summary>Loads the places of the questions before anybody needs them, once per game and in the background.</summary>
    public async Task PrefetchAsync()
    {
        if (Session is not { } session || Area is not { } area || _prefetched == session.Id)
        {
            return;
        }

        _prefetched = session.Id;
        foreach (var category in session.Settings.Menu.Questions.Select(q => q.Place).OfType<string>().Distinct())
        {
            try
            {
                await _places.GetAsync(area, session.Settings.Stations, category, category);
            }
            catch (OverpassException ex)
            {
                _logger.LogInformation(ex, "Places {Category} are not available yet", category);
            }
        }
    }

    /// <summary>
    /// The places a question compares. The queries are about the whole area or about the seekers' own position, never
    /// about the hiding place.
    /// </summary>
    private async Task<IReadOnlyList<Place>?> PlacesAsync(HideAndSeekSession session, GameArea area, MenuQuestion question, GeoPoint here)
    {
        try
        {
            if (question.Kind != QuestionKind.SameRegion)
            {
                return QuestionPlaces.Compact(await _places.GetAsync(area, session.Settings.Stations, question.Place!, question.Place!));
            }

            var around = await _boundaries.FindAtAsync(here);
            var region = question.Level.Select(level => around.FirstOrDefault(b => b.AdminLevel == level)).FirstOrDefault(b => b is not null);
            return region is null ? null : QuestionPlaces.Region(await _boundaries.DownloadAsync(region), region.AdminLevel);
        }
        catch (Exception ex) when (ex is OverpassException or InvalidDataException or FormatException)
        {
            _logger.LogInformation(ex, "No map data for the question {Question}", question.Id);
            return null;
        }
    }

    // ---- Hider -----------------------------------------------------------------------------------------------

    /// <summary>The answer according to this phone's position; the hider decides.</summary>
    public async Task<HiderAnswer?> SuggestAsync(AskedQuestion asked)
    {
        if (Session is not { } session || Area is not { } area || session.MenuOf(asked) is not { } question || await CurrentLocationAsync() is not { } here)
        {
            return null;
        }

        return await Task.Run(() => new QuestionGeometry(area, session.Settings.Stations).Suggest(question, asked.Spec, here.Point, here.AltitudeMeters));
    }

    /// <param name="at">When the hider was ready, e.g. took the photo; sending may take longer.</param>
    public Task AnswerAsync(AskedQuestion asked, HiderAnswer answer, DateTimeOffset at) =>
        Session is { } session && session.Questions.FirstOrDefault(q => q.Id == asked.Id) is { } open && session.CanAnswer(open)
            ? Publish(s => HideAndSeekMessages.AnswerQuestion(s, s.CreateAnswer(open, answer, at, Random.Shared)))
            : Task.CompletedTask;

    public Task RollAsync(int dice) =>
        Session is { } session && session.CanRoll(dice, Now) == RollBlock.None
            ? Publish(s => HideAndSeekMessages.RollDice(s, s.CreateRoll(dice, Now, Random.Shared)))
            : Task.CompletedTask;

    public Task KeepAsync(IReadOnlyList<Guid> kept, IReadOnlyList<Guid> discarded) =>
        Session is { } session && session.CanKeep(kept, discarded)
            ? Publish(s => HideAndSeekMessages.KeepCards(s, s.CreateKeep(kept, discarded, Now)))
            : Task.CompletedTask;

    /// <summary>Plays a card. A swapped question is drawn here and asks about the place where the seekers asked the first one.</summary>
    /// <returns>False when it can no longer be played.</returns>
    public async Task<bool> PlayAsync(HandCard held, IReadOnlyList<Guid> discarded, HandCard? target, int? number)
    {
        if (Session is not { } session || Area is not { } area || session.CanPlay(held, Now) != PlayBlock.None)
        {
            return false;
        }

        QuestionSpec? swapped = null;
        if (session.Settings.Deck.Find(held.CardId)?.Kind == CardKind.Swap && session.MostUrgentQuestion is { } open)
        {
            var options = session.SwapOptions(open);
            var question = options[Random.Shared.Next(options.Count)];
            var spec = open.Spec;
            var load = SpecAsync(session, area, question, spec.Seekers, spec.AltitudeMeters, null, spec.From);

            // The hider's time is running: rather a question without a hint than minutes of waiting for map data.
            swapped = await Task.WhenAny(load, Task.Delay(SwapPatience)) == load ? await load : new QuestionSpec(question.Id, spec.Seekers);
            if (session.MostUrgentQuestion?.Id != open.Id || session.CanPlay(held, Now) != PlayBlock.None)
            {
                return false;
            }
        }

        await Publish(s => HideAndSeekMessages.PlayCard(s, s.CreatePlay(held, Now, Random.Shared, discarded, target, swapped, number)));
        return true;
    }

    /// <summary>Fixes the zone here before the hiding time is over.</summary>
    /// <returns>False without a position.</returns>
    public async Task<bool> SetZoneHereAsync()
    {
        if (Session is not { } session || !session.CanChooseZone(Now) || await CurrentLocationAsync() is not { } here)
        {
            return false;
        }

        session.SetZone(here.Point);
        return true;
    }

    public async Task<bool> StartTraceAsync()
    {
        if (Session is not { } session || !await _tracking.EnsureRecordingAsync(session))
        {
            return false;
        }

        session.SetTraceStart(Now);
        return true;
    }

    /// <summary>The walk since <see cref="StartTraceAsync"/> as a shape without its place.</summary>
    public async Task<IReadOnlyList<double>> TraceAsync()
    {
        if (Session is not { Local.TraceStartedAt: { } from } session || _recorder.ActiveTrack is not { } track || track.SessionId != session.Id)
        {
            return [];
        }

        var points = await _tracks.GetPointsAsync(track.Id);
        return TraceShape.From([.. points.Where(p => p.Timestamp >= from).Select(p => p.Point)]);
    }

    public void EndTrace() => Session?.SetTraceStart(null);

    /// <summary>Hider: GPS is needed for the zone, also with the screen off. Then checks zone and seekers.</summary>
    public async Task WatchHiderAsync()
    {
        if (Session is { IsHider: true } session && session.Phase(Now) is HideAndSeekPhase.Hiding or HideAndSeekPhase.Seeking or HideAndSeekPhase.Relocating)
        {
            await _tracking.EnsureRecordingAsync(session);
            Watch(_location.LastLocation is { } last && Now - last.Timestamp < FreshLocation ? last.Point : null);
        }
    }

    private void Watch(GeoPoint? own)
    {
        try
        {
            if (Session is not { IsHider: true } session || session.Phase(Now) != HideAndSeekPhase.Seeking)
            {
                return;
            }

            if (session.Local.ZoneCenter is null && own is { } here)
            {
                session.SetZone(here);
            }

            foreach (var seeker in _online.Players.Where(p => p.RoleId == HideAndSeekRoles.Seeker && Now - p.Timestamp < FreshLocation))
            {
                session.NoticeSeeker(seeker.Point, Now);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Checking the zone failed");
        }
    }

    private Task Publish(Func<HideAndSeekSession, SyncMessage> build) =>
        Session is { } session ? _sync.PublishAsync(build(session)) : Task.CompletedTask;
}
