using TransitGames.Core.Games;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TransitGames.Core.Events;
using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Games.StationControl.Challenges;
using TransitGames.Games.StationControl.Maui.Effects;
using TransitGames.Games.StationControl.Maui.Services;
using TransitGames.Games.StationControl.Resources;
using TransitGames.UI.Effects;
using TransitGames.UI.Maps;
using TransitGames.UI.Services;
using TransitGames.UI.ViewModels;

namespace TransitGames.Games.StationControl.Maui.ViewModels;

/// <summary>The lines of the network by who holds both of their ends.</summary>
public sealed record NetworkLines(IReadOnlyList<IReadOnlyList<GeoPoint>> Free, IReadOnlyList<IReadOnlyList<GeoPoint>> First, IReadOnlyList<IReadOnlyList<GeoPoint>> Second);

/// <summary>A short flash on the map that never covers it.</summary>
public sealed record MapPulse(GeoPoint Point, string ColorKey);

/// <summary>What the lever is asked for.</summary>
public sealed record LevelRequest(string Title, string Unit, int MaxLevel, int ChipsPerLevel);

/// <summary>
/// The dispatcher's desk: the network with both teams, the score, the station the phone is at, the challenge being done, and
/// a sheet for the station or challenge tapped on the map.
/// </summary>
public sealed partial class StationControlViewModel(
    ActiveSessionViewModel header,
    StationControlController game,
    TrackingCoordinator tracking,
    IDialogService dialogs,
    INavigationService navigation,
    SoundBox sounds,
    ILogger<StationControlViewModel> logger) : ObservableObject
{
    /// <summary>This close to a challenge the phone counts as being there.</summary>
    private const double SiteRadiusMeters = 300;

    private IDispatcherTimer? _timer;
    private StationControlSession? _observed;
    private StationControlPhase? _lastPhase;
    private string _actionsKey = string.Empty;
    private string? _stationId;
    private int? _site;
    private int _lead = 1;
    private bool _isVisible;
    private bool _onCredit;
    private Board? _drawn;
    private (string Text, DateTimeOffset Until, bool IsImportant)? _news;

    public ActiveSessionViewModel Header { get; } = header;

    public StationControlSession? Session => game.Session;

    public EffectsView? Effects { get; set; }

    /// <summary>Shows the lever and returns the level, or null; set by the page.</summary>
    public Func<LevelRequest, Task<int?>>? PickLevel { get; set; }

    public event EventHandler<MapPulse>? Pulsed;

    [ObservableProperty]
    public partial string FirstScore { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SecondScore { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FirstChips { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SecondChips { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TimeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string HereTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string HereDetail { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string? Notice { get; set; }

    public bool HasNotice => !string.IsNullOrEmpty(Notice);

    [ObservableProperty]
    public partial bool IsPlaying { get; set; }

    [ObservableProperty]
    public partial bool HasRunning { get; set; }

    [ObservableProperty]
    public partial string RunningTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RunningDetail { get; set; } = string.Empty;

    /// <summary>Share of the time limit left; null = no limit, no clock.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasClock))]
    public partial double? RunningLeft { get; set; }

    [ObservableProperty]
    public partial bool IsLastMinute { get; set; }

    public bool HasClock => RunningLeft is not null;

    [ObservableProperty]
    public partial IReadOnlyList<PanelAction> Actions { get; set; } = [];

    // ---- Sheet of a station or a challenge -------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoSheet))]
    public partial bool HasSheet { get; set; }

    public bool HasNoSheet => !HasSheet;

    [ObservableProperty]
    public partial string SheetTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SheetDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? RouteText { get; set; }

    [ObservableProperty]
    public partial bool HasLamps { get; set; }

    [ObservableProperty]
    public partial int LampsLit { get; set; }

    [ObservableProperty]
    public partial string LampsTeam { get; set; } = Teams.First;

    [ObservableProperty]
    public partial bool CanStep { get; set; }

    [ObservableProperty]
    public partial string LeadText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<PanelAction> SheetActions { get; set; } = [];

    // ---- Map -------------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial IReadOnlyList<MapMarker> StationMarkers { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<MapMarker> SiteMarkers { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<MapMarker> Players { get; set; } = [];

    [ObservableProperty]
    public partial NetworkLines? Lines { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<GeoPoint> Route { get; set; } = [];

    public bool IsRiding
    {
        get => Session?.IsRiding ?? false;
        set
        {
            if (Session is { } session && session.IsRiding != value)
            {
                session.SetRiding(value);
                OnPropertyChanged();
                News(value ? StationControlStrings.RidingOn : StationControlStrings.RidingOff);
            }
        }
    }

    public int MaxLead => Session?.Settings.MaxLead ?? 5;

    public void OnAppearing()
    {
        _isVisible = true;
        _drawn = null;
        Effects?.Resume();
        Header.Activate();
        Observe(Session);
        game.DecisionNeeded += OnDecisionNeeded;
        _timer ??= Application.Current!.Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick -= OnTick;
        _timer.Tick += OnTick;
        _timer.Start();
        OnPropertyChanged(nameof(IsRiding));
        OnPropertyChanged(nameof(MaxLead));
        Refresh();
    }

    public void OnDisappearing()
    {
        _isVisible = false;
        Effects?.Stop();
        Header.Deactivate();
        _timer?.Stop();
        game.DecisionNeeded -= OnDecisionNeeded;
        Observe(null);
    }

    private void Observe(StationControlSession? session)
    {
        if (_observed is not null)
        {
            _observed.StateChanged -= OnStateChanged;
            _observed.Moved -= OnMoved;
            _observed.EventRaised -= OnEventRaised;
        }

        _observed = session;
        if (session is not null)
        {
            session.StateChanged += OnStateChanged;
            session.Moved += OnMoved;
            session.EventRaised += OnEventRaised;
        }
    }

    private void OnStateChanged(object? sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(Refresh);

    private void OnTick(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        if (Session is not { } session)
        {
            return;
        }

        var now = game.Now;
        var phase = session.Phase(now);
        UpdateScore(session, phase, now);
        UpdateRunning(session, now);
        UpdateHere(session, phase, now);
        UpdatePlayers();
        if (!ReferenceEquals(_drawn, session.Board))
        {
            _drawn = session.Board;
            UpdateMap(session);
        }

        UpdateSheet(session, phase);
        var key = string.Join('|', phase, session.IsHost, game.Peers.Count, game.Peers.Select(p => p.RoleId).Distinct().Count(), game.CurrentStation?.Id, session.LastStationId, session.Board.OpenSites.Count);
        if (key != _actionsKey)
        {
            _actionsKey = key;
            Actions = BuildActions(session, phase);
        }

        if (_lastPhase != phase)
        {
            OnPhaseChanged(session, _lastPhase, phase, now);
            _lastPhase = phase;
        }
    }

    // ---- Panel -----------------------------------------------------------------------------------------------

    private void UpdateScore(StationControlSession session, StationControlPhase phase, DateTimeOffset now)
    {
        var (first, second) = (session.Board.Score(Teams.First), session.Board.Score(Teams.Second));
        (FirstScore, SecondScore) = (first.Stations.ToString(CultureInfo.CurrentCulture), second.Stations.ToString(CultureInfo.CurrentCulture));
        (FirstChips, SecondChips) = ($"● {first.Chips}", $"● {second.Chips}");
        TimeText = phase switch
        {
            StationControlPhase.Setup => StationControlStrings.PhaseSetup,
            StationControlPhase.Over => StationControlStrings.PhaseOver,
            StationControlPhase.Night => string.Format(StationControlStrings.PhaseNightFormat, StationControlTexts.LocalTime(session.NightEndsAt(now) ?? now)),
            _ => StationControlTexts.Duration(session.Board.EndsAt - now),
        };
        IsPlaying = phase == StationControlPhase.Playing;
    }

    private void UpdateRunning(StationControlSession session, DateTimeOffset now)
    {
        var attempt = IsPlaying ? session.Board.RunningAttempt(session.LocalTeam) : null;
        HasRunning = attempt is not null;
        if (attempt is null)
        {
            RunningLeft = null;
            return;
        }

        var card = session.CardOf(attempt.Site);
        RunningTitle = card.LocalizedTitle;
        var level = attempt.Level > 0 ? string.Format(StationControlStrings.LevelFormat, attempt.Level, card.LocalizedUnit) : StationControlTexts.Reward(session, attempt.Site, session.LocalTeam);
        if (session.Board.DeadlineOf(attempt) is { } deadline)
        {
            var left = deadline - now;
            RunningLeft = Math.Clamp(left / session.Settings.TimeLimitOf(card)!.Value, 0, 1);
            IsLastMinute = left <= TimeSpan.FromMinutes(1);
            RunningDetail = (left > TimeSpan.Zero ? StationControlTexts.Duration(left) : StationControlStrings.TimeIsUp) + " · " + level;
        }
        else
        {
            RunningLeft = null;
            RunningDetail = level;
        }
    }

    private void UpdateHere(StationControlSession session, StationControlPhase phase, DateTimeOffset now)
    {
        if (_news is { } news && now > news.Until)
        {
            _news = null;
        }

        Notice = _news?.Text;
        if (phase == StationControlPhase.Setup)
        {
            HereTitle = !session.IsHost ? StationControlStrings.SetupGuest
                : Teams.All.All(t => game.Peers.Any(p => p.RoleId == t)) ? StationControlStrings.SetupHostReady
                : StationControlStrings.SetupHost;
            HereDetail = string.Join('\n', Teams.All.Select(t =>
                $"{StationControlTexts.Team(t)}: {string.Join(", ", game.Peers.Where(p => p.RoleId == t).Select(p => p.Name).DefaultIfEmpty("–"))}"));
            return;
        }

        if (phase is StationControlPhase.Over or StationControlPhase.Night)
        {
            HereTitle = StationControlTexts.Headline(session, now);
            HereDetail = phase == StationControlPhase.Night ? StationControlStrings.NotifyNightSoonBody : string.Empty;
            return;
        }

        if (game.CurrentStation is { } here)
        {
            HereTitle = string.Format(StationControlStrings.HereFormat, here.Name);
            HereDetail = HoldText(session, here.Id);
        }
        else if (session.LastStationId is { } id && session.StationOf(id) is { } last)
        {
            HereTitle = string.Format(StationControlStrings.LastStationFormat, last.Name);
            HereDetail = game.LastLocation is null ? StationControlStrings.NoSignal : HoldText(session, id);
        }
        else
        {
            HereTitle = StationControlStrings.NoStation;
            HereDetail = game.LastLocation is null ? StationControlStrings.NoSignal : StationControlStrings.NoStationHint;
        }
    }

    private static string HoldText(StationControlSession session, string stationId) => session.Board.HoldOf(stationId) switch
    {
        null => StationControlStrings.HoldFree,
        { } hold => string.Format(StationControlStrings.HoldFormat, StationControlTexts.Team(hold.Team), hold.Lead),
    };

    private List<PanelAction> BuildActions(StationControlSession session, StationControlPhase phase)
    {
        var actions = new List<PanelAction>();
        switch (phase)
        {
            case StationControlPhase.Setup when session.IsHost:
                actions.Add(new(StationControlStrings.ActionStart, StartCommand, IsPrimary: true, IsEnabled: Teams.All.All(t => game.Peers.Any(p => p.RoleId == t))));
                break;
            case StationControlPhase.Playing:
                actions.Add(new(StationControlStrings.ActionPlace, PlaceHereCommand, IsPrimary: true));
                actions.Add(new(StationControlStrings.ActionChallenges, ChallengesCommand, IsEnabled: session.Board.OpenSites.Count > 0));
                break;
        }

        if (phase != StationControlPhase.Setup)
        {
            actions.Add(new(StationControlStrings.ActionResults, ResultsCommand, IsPrimary: phase == StationControlPhase.Over));
        }

        actions.Add(new(StationControlStrings.ActionMore, MoreCommand));
        return actions;
    }

    /// <summary>A message in the panel for a few seconds. An important one stays longer and is not pushed out by others.</summary>
    private void News(string text, bool isImportant = false)
    {
        if (!isImportant && _news is { IsImportant: true } shown && game.Now < shown.Until)
        {
            return;
        }

        _news = (text, game.Now.AddSeconds(isImportant ? 20 : 8), isImportant);
        Notice = text;
    }

    // ---- Map -------------------------------------------------------------------------------------------------

    private void UpdateMap(StationControlSession session)
    {
        var board = session.Board;
        StationMarkers =
        [
            .. session.Settings.Stations.OrderBy(s => board.HoldOf(s.Id) is not null).Select(s => board.HoldOf(s.Id) is { } hold
                ? new MapMarker(s.Location, TeamColor(hold.Team), $"{s.Name} {new string('•', hold.Lead)}", 0.36 + 0.06 * hold.Lead, LabelMaxResolution: 14)
                : new MapMarker(s.Location, MapPalette.Network, s.Name, 0.3, LabelMaxResolution: 9)),
        ];
        SiteMarkers =
        [
            .. (session.IsStarted ? board.OpenSites : []).Select(i =>
            {
                var site = session.SiteOf(i);
                var available = board.IsAvailable(i, session.LocalTeam);
                return new MapMarker(site.Location, available ? MapPalette.Target : MapPalette.StationExcluded, StationControlTexts.Symbol(session, i, session.LocalTeam), 0.35,
                    IsSign: session.StationOf(site.StationId)?.Location == site.Location);
            }),
        ];

        var (free, first, second) = (new List<IReadOnlyList<GeoPoint>>(), new List<IReadOnlyList<GeoPoint>>(), new List<IReadOnlyList<GeoPoint>>());
        var points = session.Settings.Stations.ToDictionary(s => s.Id, s => s.Location);
        foreach (var link in board.Network.Links)
        {
            var owner = board.HoldOf(link.A)?.Team is { } team && team == board.HoldOf(link.B)?.Team ? team : null;
            (owner switch { null => free, Teams.First => first, _ => second }).Add([points[link.A], points[link.B]]);
        }

        Lines = new NetworkLines(free, first, second);
    }

    private void UpdatePlayers()
    {
        var players = IsPlaying
            ? game.Players.Select(p => new MapMarker(p.Point, TeamColor(p.RoleId), $"{p.Name} · {Age(DateTimeOffset.UtcNow - p.Timestamp)}", 0.6, p.DeviceId.ToString())).ToList()
            : [];
        if (!players.SequenceEqual(Players))
        {
            Players = players;
        }

        static string Age(TimeSpan age) => age < TimeSpan.FromMinutes(1) ? StationControlStrings.Now : StationControlTexts.Minutes(age.TotalMinutes);
    }

    private static string TeamColor(string team) => MapPalette.TeamColors[team == Teams.First ? 0 : 1];

    /// <summary>The nearest challenge or station within reach of the finger; a challenge at a station comes first.</summary>
    public void OnMapTapped(GeoPoint point, double reachMeters)
    {
        if (Session is not { IsStarted: true } session)
        {
            return;
        }

        var site = session.Board.OpenSites.Select(i => (Site: i, Distance: session.SiteOf(i).Location.DistanceTo(point))).Where(x => x.Distance <= reachMeters).OrderBy(x => x.Distance).Select(x => ((int Site, double Distance)?)x).FirstOrDefault();
        var station = session.Settings.Stations.Select(s => (Station: s, Distance: s.Location.DistanceTo(point))).Where(x => x.Distance <= reachMeters).OrderBy(x => x.Distance).Select(x => ((Station Station, double Distance)?)x).FirstOrDefault();
        if (site is { } s1 && (station is not { } s2 || s1.Distance <= s2.Distance + 1))
        {
            SelectSite(s1.Site);
        }
        else if (station is { } chosen)
        {
            SelectStation(chosen.Station.Id);
        }
        else
        {
            CloseSheet();
        }
    }

    // ---- Sheet -----------------------------------------------------------------------------------------------

    private void SelectStation(string id, bool onCredit = false)
    {
        if (Session is not { } session)
        {
            return;
        }

        (_stationId, _site, _onCredit) = (id, null, onCredit);
        _lead = Math.Min(session.Settings.MaxLead, session.Board.LeadOf(session.LocalTeam, id) + 1);
        UpdateSheet(session, session.Phase(game.Now));
    }

    private void SelectSite(int site)
    {
        if (Session is { } session)
        {
            (_stationId, _site) = (null, site);
            UpdateSheet(session, session.Phase(game.Now));
        }
    }

    [RelayCommand]
    private void CloseSheet()
    {
        (_stationId, _site) = (null, null);
        HasSheet = false;
        Route = [];
    }

    private void UpdateSheet(StationControlSession session, StationControlPhase phase)
    {
        if (_stationId is { } id && session.StationOf(id) is { } station)
        {
            ShowStation(session, station, phase);
        }
        else if (_site is { } site && session.Board.StateOf(site) == SiteState.Open)
        {
            ShowSite(session, site, phase);
        }
        else if (HasSheet)
        {
            CloseSheet();
        }
    }

    private void ShowStation(StationControlSession session, Station station, StationControlPhase phase)
    {
        var board = session.Board;
        var team = session.LocalTeam;
        var own = board.LeadOf(team, station.Id);
        var chips = board.Score(team).Chips;
        var hold = board.HoldOf(station.Id);
        var isHere = game.CurrentStation?.Id == station.Id;
        SheetTitle = station.Name;
        SheetDetail = HoldText(session, station.Id) + (isHere ? " · " + StationControlStrings.YouAreHere : string.Empty);
        ShowRoute(session, station.Id);

        _lead = Math.Clamp(_lead, Math.Min(own + 1, MaxLead), MaxLead);
        var canRaise = phase == StationControlPhase.Playing && own < MaxLead;
        var cost = board.CostOfLead(team, station.Id, _lead);
        var canPay = cost <= chips;
        HasLamps = true;
        LampsTeam = canRaise ? team : hold?.Team ?? team;
        LampsLit = canRaise ? _lead : hold?.Lead ?? 0;
        CanStep = canRaise;
        LeadText = !canRaise ? string.Empty
            : string.Format(StationControlStrings.LeadFormat, _lead, cost) + (canPay ? string.Empty : "\n" + string.Format(StationControlStrings.MissingFormat, cost - chips));

        var actions = new List<PanelAction>();
        if (canRaise)
        {
            actions.Add(new(isHere ? string.Format(StationControlStrings.ActionPutFormat, cost) : StationControlStrings.ActionPutNoGps, ClaimCommand, IsPrimary: isHere, IsEnabled: canPay));
        }

        if (phase == StationControlPhase.Playing && hold is not null && hold.Team != team && chips <= 0)
        {
            actions.Add(new(string.Format(StationControlStrings.ActionTollFormat, hold.Lead), TollCommand, IsPrimary: true));
        }

        if (board.OpenSites.Where(i => session.SiteOf(i).StationId == station.Id).Select(i => (int?)i).FirstOrDefault() is { } site)
        {
            actions.Add(new(StationControlStrings.ActionChallengeHere, ShowSiteCommand));
        }

        if (session.IsHost && phase == StationControlPhase.Playing)
        {
            actions.Add(new(StationControlStrings.ActionLinks, LinksCommand));
        }

        ShowActions(actions);
    }

    private void ShowSite(StationControlSession session, int index, StationControlPhase phase)
    {
        var board = session.Board;
        var site = session.SiteOf(index);
        var card = session.CardOf(index);
        var attempt = board.AttemptOf(index, session.LocalTeam);
        var rivalFailed = board.AttemptOf(index, session.RivalTeam)?.State == AttemptState.Failed;
        SheetTitle = (attempt is null ? StationControlTexts.Kind(card.Kind) : card.LocalizedTitle) + " · " + StationControlTexts.Reward(session, index, session.LocalTeam);
        SheetDetail = string.Join(" · ", new[]
        {
            "📍 " + site.Place,
            game.LastLocation is { } here ? StationControlTexts.Distance(here.DistanceTo(site.Location)) : null,
            site.Place == session.StationOf(site.StationId)?.Name ? null : string.Format(StationControlStrings.NearStationFormat, session.StationOf(site.StationId)?.Name),
            rivalFailed ? StationControlStrings.RivalFailed : null,
            attempt?.State == AttemptState.Failed ? StationControlStrings.YouFailed : null,
        }.OfType<string>());
        ShowRoute(session, site.StationId);
        (HasLamps, CanStep, LeadText) = (false, false, string.Empty);

        var actions = new List<PanelAction>();
        if (phase == StationControlPhase.Playing && board.IsAvailable(index, session.LocalTeam))
        {
            actions.Add(new(attempt is null ? StationControlStrings.ActionOpen : StationControlStrings.ActionShowCard, OpenSiteCommand, IsPrimary: true));
        }

        actions.Add(new(StationControlStrings.ActionStation, ShowStationCommand));
        ShowActions(actions);
    }

    private void ShowActions(List<PanelAction> actions)
    {
        if (!actions.SequenceEqual(SheetActions))
        {
            SheetActions = actions;
        }

        HasSheet = true;
    }

    /// <summary>What the way there costs, and whether the team can afford it.</summary>
    private void ShowRoute(StationControlSession session, string to)
    {
        var from = game.CurrentStation?.Id ?? session.LastStationId;
        var chips = session.Board.Score(session.LocalTeam).Chips;
        if (from is null || from == to || !session.Board.Network.HasLinks)
        {
            RouteText = null;
            Route = [];
            return;
        }

        if (session.Board.Network.Cheapest(from, to, s => session.Board.CostToPass(session.LocalTeam, s.Id)) is not { } path)
        {
            RouteText = StationControlStrings.RouteNone;
            Route = [];
            return;
        }

        RouteText = string.Format(StationControlStrings.RouteFormat, path.Cost, path.Stations.Count - 1, StationControlTexts.Distance(path.Meters))
            + " · " + (path.Cost <= chips ? StationControlStrings.RouteAffordable : string.Format(StationControlStrings.MissingFormat, path.Cost - chips));
        var way = path.Stations.Select(s => s.Location).ToList();
        if (!way.SequenceEqual(Route))
        {
            Route = way;
        }
    }

    [RelayCommand]
    private void MoreLead() => Step(1);

    [RelayCommand]
    private void LessLead() => Step(-1);

    private void Step(int change)
    {
        if (Session is { } session)
        {
            _lead += change;
            UpdateSheet(session, session.Phase(game.Now));
        }
    }

    [RelayCommand]
    private async Task ClaimAsync()
    {
        if (Session is not { } session || _stationId is not { } id || session.StationOf(id) is not { } station)
        {
            return;
        }

        var hasGps = game.CurrentStation?.Id == id;
        if (!hasGps && !await dialogs.ConfirmAsync(station.Name, StationControlStrings.NoGpsQuestion))
        {
            return;
        }

        var lead = _lead;
        await TellAsync(await game.MakeAsync(s => s.CreateClaim(id, lead, game.Now, hasGps)), closeSheet: true);
    }

    [RelayCommand]
    private async Task TollAsync()
    {
        if (_stationId is { } id && Session?.StationOf(id) is { } station && await dialogs.ConfirmAsync(station.Name, StationControlStrings.TollQuestion))
        {
            var hasGps = game.CurrentStation?.Id == id;
            await TellAsync(await game.MakeAsync(s => s.CreateToll(id, game.Now, hasGps)), closeSheet: true);
        }
    }

    [RelayCommand]
    private void ShowSite()
    {
        if (Session is { } session && _stationId is { } id && session.Board.OpenSites.Where(i => session.SiteOf(i).StationId == id).Select(i => (int?)i).FirstOrDefault() is { } site)
        {
            SelectSite(site);
        }
    }

    [RelayCommand]
    private void ShowStation()
    {
        if (Session is { } session && _site is { } site)
        {
            SelectStation(session.SiteOf(site).StationId);
        }
    }

    private async Task TellAsync(MoveProblem problem, bool closeSheet = false)
    {
        if (problem != MoveProblem.None)
        {
            await dialogs.AlertAsync(StationControlStrings.CannotTitle, StationControlTexts.Problem(problem));
        }
        else if (closeSheet)
        {
            CloseSheet();
        }
    }

    // ---- Challenges ------------------------------------------------------------------------------------------

    [RelayCommand]
    private async Task ChallengesAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var here = game.LastLocation;
        var sites = session.Board.OpenSites.OrderBy(i => here is { } p ? session.SiteOf(i).Location.DistanceTo(p) : i).ToList();
        if (await dialogs.ChooseAsync(StationControlStrings.ActionChallenges, sites.Select(i => (int?)i).ToList(), i =>
                $"{StationControlTexts.Reward(session, i!.Value, session.LocalTeam)} · {session.SiteOf(i.Value).Place}"
                + (here is { } p ? $" · {StationControlTexts.Distance(session.SiteOf(i.Value).Location.DistanceTo(p))}" : string.Empty)
                + (session.Board.IsAvailable(i.Value, session.LocalTeam) ? string.Empty : " ✗")) is { } chosen)
        {
            SelectSite(chosen);
        }
    }

    [RelayCommand]
    private async Task OpenSiteAsync()
    {
        if (Session is not { } session || _site is not { } site)
        {
            return;
        }

        if (session.Board.AttemptOf(site, session.LocalTeam) is null)
        {
            News(StationControlStrings.CheckingPosition);
            var isNear = await game.CurrentLocationAsync() is { } here && here.DistanceTo(session.SiteOf(site).Location) <= SiteRadiusMeters;
            _news = null;
            if (!isNear && !await dialogs.ConfirmAsync(session.SiteOf(site).Place, StationControlStrings.OpenFarQuestion))
            {
                return;
            }

            if (await game.MakeAsync(s => s.CreateOpen(site, game.Now)) is not MoveProblem.None and var problem)
            {
                await TellAsync(problem);
                return;
            }
        }

        await ShowCardAsync(site);
    }

    [RelayCommand]
    private async Task ShowRunningAsync()
    {
        if (Session is { } session && session.Board.RunningAttempt(session.LocalTeam) is { } attempt)
        {
            await ShowCardAsync(attempt.Site);
        }
    }

    /// <summary>The challenge as a ticket: first to begin it, later to report how it went.</summary>
    private async Task ShowCardAsync(int site)
    {
        if (Session is not { } session || Effects is not { } effects || session.Board.AttemptOf(site, session.LocalTeam) is not { } attempt)
        {
            return;
        }

        var card = session.CardOf(site);
        var isRunning = attempt.State == AttemptState.Running;
        var hasTool = card.Tool != ChallengeTool.None;
        var terms = session.Settings.TimeLimitOf(card) is { } limit ? string.Format(StationControlStrings.TimeLimitFormat, StationControlTexts.Minutes(limit.TotalMinutes)) : StationControlStrings.NoTimeLimit;
        var decision = await effects.ShowCardAsync(new CardTicket(
            StationControlTexts.Kind(card.Kind),
            card.Kind == ChallengeKind.Steal,
            null,
            card.LocalizedTitle,
            card.LocalizedText,
            StationControlTexts.Reward(session, site, session.LocalTeam),
            attempt.Level > 0 ? string.Format(StationControlStrings.LevelFormat, attempt.Level, card.LocalizedUnit) + " · " + terms : terms,
            !isRunning ? StationControlStrings.CardBegin : hasTool ? StationControlStrings.CardTool : StationControlStrings.CardDone,
            isRunning ? StationControlStrings.CardFailed : null));
        if (decision == CardDecision.Later)
        {
            return;
        }

        if (!isRunning)
        {
            await BeginAsync(session, site, card);
        }
        else if (decision == CardDecision.Refused)
        {
            await ReportAsync(site, success: false);
        }
        else if (hasTool)
        {
            await OpenToolAsync(site);
        }
        else
        {
            await ReportAsync(site, success: true);
        }
    }

    private async Task BeginAsync(StationControlSession session, int site, ChallengeCard card)
    {
        var level = 0;
        if (card.Kind == ChallengeKind.CallYourShot)
        {
            if (PickLevel is null || await PickLevel(new LevelRequest(card.LocalizedTitle, card.LocalizedUnit, card.MaxLevel!.Value, session.Board.RewardOf(site, session.LocalTeam))) is not { } chosen)
            {
                return;
            }

            level = chosen;
        }

        var problem = await game.MakeAsync(s => s.CreateBegin(site, level, game.Now));
        await TellAsync(problem, closeSheet: true);
        if (problem == MoveProblem.None && card.Tool != ChallengeTool.None)
        {
            await OpenToolAsync(site);
        }
    }

    private Task OpenToolAsync(int site) => navigation.GoToAsync(StationControlUiModule.ToolRoute, new Dictionary<string, object> { ["site"] = site });

    private async Task ReportAsync(int site, bool success)
    {
        if (await dialogs.ConfirmAsync(Session?.CardOf(site).LocalizedTitle ?? string.Empty, success ? StationControlStrings.DoneQuestion : StationControlStrings.FailedQuestion))
        {
            await TellAsync(await game.MakeAsync(s => s.CreateResult(site, success, game.Now)), closeSheet: true);
        }
    }

    // ---- Panel commands --------------------------------------------------------------------------------------

    [RelayCommand]
    private async Task StartAsync()
    {
        if (await dialogs.ConfirmAsync(StationControlStrings.ActionStart, StationControlStrings.StartQuestion))
        {
            await game.StartAsync(await game.CurrentLocationAsync());
        }
    }

    /// <summary>The sheet of the station the phone is at; without GPS the next stations of the line to choose from.</summary>
    [RelayCommand]
    private async Task PlaceHereAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        if (game.CurrentStation is { } here)
        {
            SelectStation(here.Id);
            return;
        }

        var last = session.LastStationId is { } id ? session.StationOf(id) : null;
        var next = last is null ? [] : session.Board.Network.Neighbours(last.Id);
        var options = last is null || next.Count == 0 ? session.Settings.Stations.OrderBy(s => s.Name, StringComparer.CurrentCulture).ToList() : [last, .. next];
        if (await dialogs.ChooseAsync(StationControlStrings.WhichStation, options, s => s.Name) is { } chosen)
        {
            SelectStation(chosen.Id);
        }
    }

    [RelayCommand]
    private Task ResultsAsync() => navigation.GoToAsync(StationControlUiModule.ResultsRoute);

    [RelayCommand]
    private async Task MoreAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var options = new List<(string Text, Func<Task> Run)>
        {
            (sounds.IsEnabled ? StationControlStrings.MoreSoundsOff : StationControlStrings.MoreSoundsOn, () =>
            {
                sounds.IsEnabled = !sounds.IsEnabled;
                return Task.CompletedTask;
            }),
        };
        if (session.IsStarted && session.IsHost)
        {
            options.Add((StationControlStrings.MoreAdjust, AdjustAsync));
            if (session.Board.OpenSites.Count > 0)
            {
                options.Add((StationControlStrings.MoreSwap, SwapAsync));
            }
        }

        options.Add((StationControlStrings.MoreRules, () => dialogs.AlertAsync(StationControlStrings.MoreRules, string.Format(StationControlStrings.RulesFormat, session.Settings.MaxLead))));
        options.Add((StationControlStrings.MoreLeave, () => Header.LeaveCommand.ExecuteAsync(null)));
        options.Add((StationControlStrings.MoreFinish, () => Header.FinishCommand.ExecuteAsync(null)));
        var choice = await dialogs.ChooseAsync(StationControlStrings.ActionMore, [.. options.Select(o => o.Text)]);
        if (options.FirstOrDefault(o => o.Text == choice).Run is { } run)
        {
            await run();
        }
    }

    private async Task AdjustAsync()
    {
        if (await dialogs.ChooseAsync(StationControlStrings.MoreAdjust, Teams.All, StationControlTexts.Team) is not { } team
            || !int.TryParse((await dialogs.PromptAsync(StationControlStrings.MoreAdjust, StationControlStrings.AdjustPrompt, keyboard: Keyboard.Telephone))?.Replace('−', '-'), NumberStyles.AllowLeadingSign, CultureInfo.CurrentCulture, out var amount)
            || amount == 0
            || await dialogs.PromptAsync(StationControlStrings.MoreAdjust, StationControlStrings.AdjustReason) is not { Length: > 0 } reason)
        {
            return;
        }

        await TellAsync(await game.MakeAsync(_ => new AdjustMove(amount, reason.Trim()) { Id = Guid.NewGuid(), At = game.Now, Team = team }));
    }

    private async Task SwapAsync()
    {
        if (Session is { } session
            && await dialogs.ChooseAsync(StationControlStrings.MoreSwap, session.Board.OpenSites.Select(i => (int?)i).ToList(), i => $"{StationControlTexts.Reward(session, i!.Value, session.LocalTeam)} · {session.SiteOf(i.Value).Place}") is { } site
            && await dialogs.ConfirmAsync(StationControlStrings.MoreSwap, StationControlStrings.SwapQuestion))
        {
            await TellAsync(await game.MakeAsync(s => new SwapMove(site) { Id = Guid.NewGuid(), At = game.Now, Team = s.LocalTeam }));
        }
    }

    /// <summary>The host corrects the map: adds or removes a link of the selected station.</summary>
    [RelayCommand]
    private async Task LinksAsync()
    {
        if (Session is not { } session || _stationId is not { } id || session.StationOf(id) is not { } station)
        {
            return;
        }

        var linked = session.Board.Network.Neighbours(id).Select(s => s.Id).ToHashSet();
        var near = session.Settings.Stations.Where(s => s.Id != id).OrderBy(s => linked.Contains(s.Id) ? 0 : 1).ThenBy(s => s.Location.DistanceTo(station.Location)).Take(linked.Count + 12).ToList();
        if (await dialogs.ChooseAsync(StationControlStrings.LinksTitle, near, s => (linked.Contains(s.Id) ? "✓ " : "+ ") + s.Name) is not { } other)
        {
            return;
        }

        var connect = !linked.Contains(other.Id);
        if (await dialogs.ConfirmAsync(StationControlStrings.LinksTitle, string.Format(connect ? StationControlStrings.LinkAddFormat : StationControlStrings.LinkRemoveFormat, station.Name, other.Name)))
        {
            await TellAsync(await game.MakeAsync(s => new LinkMove(id, other.Id, connect) { Id = Guid.NewGuid(), At = game.Now, Team = s.LocalTeam }));
        }
    }

    // ---- News ------------------------------------------------------------------------------------------------

    private void OnDecisionNeeded(object? sender, PassedStation passed) => MainThread.BeginInvokeOnMainThread(() =>
    {
        sounds.Play(GameSound.Failure);
        SelectStation(passed.Station.Id);
        News(string.Format(passed.CanPay ? StationControlStrings.PassRivalFormat : StationControlStrings.PassNoChipsFormat, passed.Station.Name, passed.Cost));
    });

    /// <summary>A move of ours was taken back: it needs more than a passing line, the player may already be riding on.</summary>
    private void OnEventRaised(object? sender, GameEvent e)
    {
        if (e.Type == StationControlEventTypes.Undone)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                sounds.Play(GameSound.Failure);
                News($"↩ {e.Title}. {e.Details}", isImportant: true);
            });
        }
    }

    private void OnMoved(object? sender, MoveOutcome outcome) => MainThread.BeginInvokeOnMainThread(() =>
    {
        try
        {
            Announce(outcome);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Announcing a move failed");
        }
    });

    private void Announce(MoveOutcome outcome)
    {
        // Moves that arrive in a bundle after a while without signal are history, not news.
        if (Session is not { } session || !_isVisible || !outcome.IsApplied || game.Now - outcome.Move.At > TimeSpan.FromMinutes(2))
        {
            return;
        }

        var move = outcome.Move;
        var isOwn = move.Team == session.LocalTeam;
        var (own, rival) = (TeamColors.Of(session.LocalTeam), TeamColors.Of(session.RivalTeam));
        var line = StationControlTexts.Describe(session, outcome);
        if (move is not TollMove)
        {
            _onCredit = _onCredit && !isOwn;
        }

        switch (move)
        {
            case ClaimMove claim when session.StationOf(claim.StationId) is { } station:
                Pulsed?.Invoke(this, new MapPulse(station.Location, TeamColor(move.Team)));
                if (isOwn)
                {
                    sounds.Play(outcome.Taken ? GameSound.Taken : GameSound.Tick);
                }

                // On the way nothing may cover the map.
                if (isOwn && !session.IsRiding)
                {
                    var lead = session.Board.LeadOf(move.Team, station.Id);
                    Play(outcome.Taken
                        ? new GameEffect(new PlateScene(rival, own, station.Name), StationControlStrings.EffectTaken, station.Name, StationControlTexts.Change(outcome.Chips), Length: 1300)
                        : new GameEffect(new ClaimScene(own, lead, session.Settings.MaxLead), station.Name, StationControlTexts.Change(outcome.Chips), Length: 1200));
                }
                else if (!isOwn || outcome.Taken)
                {
                    News(line?.Title ?? string.Empty);
                }

                break;

            case TollMove toll when session.StationOf(toll.StationId) is { } station:
                Pulsed?.Invoke(this, new MapPulse(station.Location, TeamColor(Teams.Rival(move.Team))));
                if (isOwn && !_onCredit)
                {
                    // Only the first station of the ride: the next ones would show the same again and again.
                    _onCredit = true;
                    Play(new GameEffect(new CreditScene(own, rival, outcome.RivalChips), StationControlStrings.EffectCredit, station.Name, string.Format(StationControlStrings.LogTollDetailFormat, outcome.RivalChips), Length: 1400));
                }
                else
                {
                    News($"{line?.Title} ({StationControlTexts.Signed(isOwn ? outcome.Chips : outcome.RivalChips)})");
                }

                break;

            case ResultMove result:
                AnnounceResult(session, result, outcome, isOwn, own, rival);
                break;

            case SwapMove or AdjustMove or LinkMove:
                News(line?.Title ?? string.Empty);
                break;

            case BeginMove when !isOwn:
                News(line?.Title ?? string.Empty);
                break;
        }

        foreach (var site in outcome.Revealed ?? [])
        {
            Pulsed?.Invoke(this, new MapPulse(session.SiteOf(site).Location, MapPalette.Target));
        }
    }

    private void AnnounceResult(StationControlSession session, ResultMove result, MoveOutcome outcome, bool isOwn, Color own, Color rival)
    {
        var card = session.CardOf(result.Site);
        var news = outcome.Revealed is { Count: > 0 } sites
            ? string.Format(StationControlStrings.EffectNewFormat, string.Join(", ", sites.Select(s => session.SiteOf(s).Place)))
            : null;
        if (!result.Success)
        {
            if (isOwn)
            {
                sounds.Play(GameSound.Failure);
                Play(new GameEffect(new BarrierScene(), StationControlStrings.EffectFailed, card.LocalizedTitle,
                    news ?? string.Format(StationControlStrings.EffectRivalRewardFormat, StationControlTexts.Reward(session, result.Site, session.RivalTeam)), Length: 1500));
            }
            else
            {
                News(StationControlTexts.Describe(session, outcome)?.Title + (outcome.Revealed is null ? " " + StationControlStrings.EffectYourRewardUp : string.Empty));
            }

            return;
        }

        if (card.Kind == ChallengeKind.Steal)
        {
            sounds.Play(isOwn ? GameSound.Success : GameSound.Failure);
            Play(new GameEffect(new PointsScene(isOwn ? rival : own, isOwn ? own : rival),
                isOwn ? StationControlStrings.EffectStolen : StationControlStrings.EffectRobbed, StationControlTexts.Change(isOwn ? outcome.Chips : outcome.RivalChips), news, Length: 1500));
            return;
        }

        if (!isOwn)
        {
            News(StationControlTexts.Describe(session, outcome)?.Title ?? string.Empty);
            return;
        }

        sounds.Play(GameSound.Success);
        var chips = session.Board.Score(session.LocalTeam).Chips;
        Play(card.Kind == ChallengeKind.Multiplier
            ? new GameEffect(new DrumsScene(Math.Max(0, chips - outcome.Chips), Math.Max(0, chips)), StationControlStrings.EffectMultiplied, StationControlTexts.Signed(outcome.Chips), news, Length: 1500)
            : new GameEffect(new PunchScene(EffectColors.Challenge), StationControlStrings.EffectDone, StationControlTexts.Change(outcome.Chips), news, Length: 1400));
    }

    private void OnPhaseChanged(StationControlSession session, StationControlPhase? from, StationControlPhase to, DateTimeOffset now)
    {
        if (to == StationControlPhase.Playing)
        {
            _ = RecordAsync(session);
        }

        if (from is null)
        {
            return; // opening the screen is not news
        }

        switch (to)
        {
            case StationControlPhase.Playing when from == StationControlPhase.Setup:
                var signs = session.Board.OpenSites.Select(i => StationControlTexts.Symbol(session, i, session.LocalTeam)).ToList();
                Play(new GameEffect(new SemaphoreScene(signs), StationControlStrings.EffectStart,
                    StationControlTexts.Chips(session.Board.Score(session.LocalTeam).Chips),
                    string.Format(StationControlStrings.EffectNewFormat, string.Join(", ", session.Board.OpenSites.Select(i => session.SiteOf(i).Place))), StaysOpen: true, Length: 1500));
                break;
            case StationControlPhase.Night:
                Play(new GameEffect(new NightScene(), StationControlStrings.EffectNight, string.Format(StationControlStrings.PhaseNightFormat, StationControlTexts.LocalTime(session.NightEndsAt(now) ?? now)),
                    StationControlStrings.NotifyNightSoonBody, StaysOpen: true, Length: 3200));
                break;
            case StationControlPhase.Over:
                CloseSheet();
                Play(new GameEffect(new TerminusScene(), StationControlStrings.PhaseOver, StationControlTexts.Headline(session, now), StationControlStrings.NotifyEndBody, StaysOpen: true, Length: 4500));
                break;
        }
    }

    private async Task RecordAsync(StationControlSession session)
    {
        try
        {
            await tracking.EnsureRecordingAsync(session);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Starting the recording failed");
        }
    }

    private async void Play(GameEffect effect)
    {
        if (!_isVisible || Effects is not { } effects)
        {
            return;
        }

        try
        {
            await effects.PlayAsync(effect);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Playing an effect failed");
        }
    }
}
