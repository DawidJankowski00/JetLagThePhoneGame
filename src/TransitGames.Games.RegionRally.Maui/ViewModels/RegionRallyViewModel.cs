using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TransitGames.Core.Events;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Games.RegionRally.Maui.Effects;
using TransitGames.Games.RegionRally.Maui.Services;
using TransitGames.Games.RegionRally.Maui.Views;
using TransitGames.Games.RegionRally.Resources;
using TransitGames.UI.Effects;
using TransitGames.UI.Maps;
using TransitGames.UI.Services;
using TransitGames.UI.ViewModels;

namespace TransitGames.Games.RegionRally.Maui.ViewModels;

/// <summary>
/// The map of the race: where both teams are, which regions are open for whom, and what the team can do now. Challenges and
/// cards have pages of their own.
/// </summary>
public sealed partial class RegionRallyViewModel(
    ActiveSessionViewModel header,
    RegionRallyController game,
    TrackingCoordinator tracking,
    IDialogService dialogs,
    INavigationService navigation,
    SoundBox sounds,
    ILogger<RegionRallyViewModel> logger) : ObservableObject
{
    private IDispatcherTimer? _timer;
    private RegionRallySession? _observed;
    private RallyPhase? _lastPhase;
    private Board? _drawn;
    private string? _drawnSelection;
    private string _actionsKey = string.Empty;
    private string? _selected;
    private string? _shownDraw;
    private bool _isVisible;
    private int? _total;
    private readonly List<Fact> _missed = [];
    private (string Text, DateTimeOffset Until, bool IsImportant)? _news;

    public ActiveSessionViewModel Header { get; } = header;

    public RegionRallySession? Session => game.Session;

    public EffectsView? Effects { get; set; }

    [ObservableProperty]
    public partial string FirstScore { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SecondScore { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TimeText { get; set; } = string.Empty;

    /// <summary>Regions on the shortest way, and how many each team has left.</summary>
    [ObservableProperty]
    public partial (int Total, int First, int Second) Race { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string? Notice { get; set; }

    public bool HasNotice => !string.IsNullOrEmpty(Notice);

    /// <summary>The border ahead, a companion, a region left too early.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWarning))]
    public partial string? Warning { get; set; }

    public bool HasWarning => !string.IsNullOrEmpty(Warning);

    [ObservableProperty]
    public partial string HereTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string HereDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasExpress { get; set; }

    [ObservableProperty]
    public partial string ExpressText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double ExpressLeft { get; set; }

    [ObservableProperty]
    public partial bool IsExpressEnding { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<PanelAction> Actions { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoSheet))]
    public partial bool HasSheet { get; set; }

    public bool HasNoSheet => !HasSheet;

    [ObservableProperty]
    public partial string SheetTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SheetDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<PanelAction> SheetActions { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<RegionShape> Shapes { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<MapMarker> Labels { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<MapMarker> Players { get; set; } = [];

    /// <summary>The way of each team so far, from region to region.</summary>
    [ObservableProperty]
    public partial (IReadOnlyList<GeoPoint> First, IReadOnlyList<GeoPoint> Second) Ways { get; set; } = ([], []);

    public void OnAppearing()
    {
        _isVisible = true;
        _drawn = null;
        Effects?.Resume();
        Header.Activate();
        Observe(Session);
        _timer ??= Application.Current!.Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick -= OnTick;
        _timer.Tick += OnTick;
        _timer.Start();
        Refresh();

        // What happened under another page, the own moves made there among it.
        var missed = _missed.ToList();
        _missed.Clear();
        AnnounceAll(missed);
    }

    public void OnDisappearing()
    {
        _isVisible = false;
        Effects?.Stop();
        Header.Deactivate();
        _timer?.Stop();
    }

    private void Observe(RegionRallySession? session)
    {
        if (_observed is not null)
        {
            _observed.StateChanged -= OnStateChanged;
            _observed.Happened -= OnHappened;
            _observed.EventRaised -= OnEventRaised;
            _observed.Asked -= OnAsked;
        }

        _observed = session;
        if (session is not null)
        {
            session.StateChanged += OnStateChanged;
            session.Happened += OnHappened;
            session.EventRaised += OnEventRaised;
            session.Asked += OnAsked;
        }
    }

    private void OnStateChanged(object? sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (_isVisible)
        {
            Refresh();
        }
    });

    private void OnTick(object? sender, EventArgs e)
    {
        _ = game.SettleAsync();
        Refresh();
    }

    private void Refresh()
    {
        if (Session is not { } session)
        {
            return;
        }

        var now = game.Now;
        var phase = session.Phase(now);
        var board = session.Board;
        var team = board.Of(session.LocalTeam);
        TimeText = phase switch
        {
            RallyPhase.Setup => RallyStrings.PhaseSetup,
            RallyPhase.Over => RallyStrings.PhaseOver,
            RallyPhase.Night => string.Format(RallyStrings.PhaseNightFormat, RallyTexts.LocalTime(session.NightEndsAt(now) ?? now)),
            _ => RallyTexts.Duration(board.EndsAt - now),
        };

        UpdateHere(session, phase, now);
        UpdatePlayers(phase);
        if (!ReferenceEquals(_drawn, board) || _drawnSelection != _selected)
        {
            (_drawn, _drawnSelection) = (board, _selected);
            UpdateMap(session);
            var (first, second) = (board.RegionsLeft(Teams.First), board.RegionsLeft(Teams.Second));
            _total ??= session.Settings is { Start: { } start, Finish: { } finish } ? Math.Max(1, RallyRoute.Between(session.Settings.Map, start.RegionId, finish.RegionId).Count) : 1;
            Race = (_total.Value, first, second);
            (FirstScore, SecondScore) = ($"{first}", $"{second}");
        }

        UpdateSheet(session, phase, now);
        var draw = board.PendingDraw(session.LocalTeam);
        var choice = board.PendingChoice(session.LocalTeam);
        var exchange = board.ExchangeAt(now) is { } round && !board.HasVoted(session.LocalTeam, round.Number);
        var key = string.Join('|', phase, session.IsHost, game.Peers.Select(p => p.RoleId).Distinct().Count(), team.Hand.Count, team.IsHereOpen, team.IsOutside, team.RegionId, draw?.Id, draw?.Taken, choice?.PlayId,
            team.IsOnExpress(now), exchange, session.Settings.Clock.At(now) is not null, team.RestsUntil > now, QuestionToAnswer(session, now)?.Id);
        if (key != _actionsKey)
        {
            _actionsKey = key;
            Actions = BuildActions(session, phase, now, draw is not null || choice is not null, exchange);
        }

        if (_lastPhase != phase)
        {
            OnPhaseChanged(session, _lastPhase, phase, now);
            _lastPhase = phase;
        }
    }

    // ---- Panel -----------------------------------------------------------------------------------------------

    private void UpdateHere(RegionRallySession session, RallyPhase phase, DateTimeOffset now)
    {
        if (_news is { } news && now > news.Until)
        {
            _news = null;
        }

        Notice = _news?.Text;
        var board = session.Board;
        var team = board.Of(session.LocalTeam);
        HasExpress = phase == RallyPhase.Playing && team.IsOnExpress(now);
        if (HasExpress)
        {
            var left = team.ExpressUntil is { } until ? until - now : (TimeSpan?)null;
            ExpressText = left is { } rest ? string.Format(RallyStrings.ExpressFormat, RallyTexts.Duration(rest)) : RallyStrings.ExpressOpen;
            ExpressLeft = left is { } l ? Math.Clamp(l / TimeSpan.FromMinutes(session.Settings.ExpressMinutes[^1]), 0, 1) : 1;
            IsExpressEnding = left < TimeSpan.FromMinutes(3);
        }

        Warning = phase != RallyPhase.Playing ? null
            : team.IsOutside ? string.Format(RallyStrings.OutsideFormat, session.NameOf(team.RegionId))
            : board.IsHeldByCompanion(session.LocalTeam) ? RallyStrings.HeldByCompanion
            : game.Border is { } border ? $"{string.Format(RallyStrings.BorderTitleFormat, session.NameOf(team.RegionId))}. {RegionRallyController.Describe(border)}"
            : null;

        switch (phase)
        {
            case RallyPhase.Setup:
                HereTitle = !session.IsHost ? RallyStrings.SetupGuest
                    : Teams.All.All(t => game.Peers.Any(p => p.RoleId == t)) ? RallyStrings.SetupReady
                    : RallyStrings.SetupHost;
                HereDetail = string.Join('\n', Teams.All.Select(t => $"{Teams.NameOf(t)}: {string.Join(", ", game.Peers.Where(p => p.RoleId == t).Select(p => p.Name).DefaultIfEmpty("–"))}"));
                return;
            case RallyPhase.Over or RallyPhase.Night:
                HereTitle = RallyTexts.Headline(session, now);
                HereDetail = phase == RallyPhase.Night ? RallyStrings.NightText : string.Empty;
                return;
        }

        HereTitle = string.Format(team.IsHereOpen ? RallyStrings.HereOpenFormat : RallyStrings.HereLockedFormat, session.NameOf(team.RegionId));
        var effects = board.Against(session.LocalTeam).Where(e => e.Card.Kind != CardKind.ClosedTrack).Select(e => EffectLine(session, e)).ToList();
        HereDetail = string.Join('\n', new[]
        {
            string.Format(RallyStrings.HereDetailFormat, session.Settings.Finish?.Name, board.RegionsLeft(session.LocalTeam), board.Of(session.RivalTeam).Hand.Count),
            team.Multiplier is { } multiplier && multiplier.RegionId == team.RegionId ? string.Format(RallyStrings.MultiplierFormat, multiplier.Times) : null,
            effects.Count > 0 ? "🚧 " + string.Join(" · ", effects) : null,
        }.OfType<string>());
    }

    private static string EffectLine(RegionRallySession session, Effect effect)
    {
        var name = RallyTexts.CardName(effect.Card, session.Settings);
        return effect.Card.Kind == CardKind.Reservation ? $"{name}: {effect.Note} ({RallyTexts.LocalTime(effect.Until!.Value)})"
            : effect.RegionId is { } region ? $"{name}: {session.NameOf(region)}" : name;
    }

    private List<PanelAction> BuildActions(RegionRallySession session, RallyPhase phase, DateTimeOffset now, bool hasChoice, bool exchange)
    {
        var team = session.Board.Of(session.LocalTeam);
        var actions = new List<PanelAction>();
        if (phase == RallyPhase.Setup && session.IsHost)
        {
            actions.Add(new(RallyStrings.ActionStart, StartCommand, IsPrimary: true, IsEnabled: Teams.All.All(t => game.Peers.Any(p => p.RoleId == t))));
        }

        if (phase is RallyPhase.Playing or RallyPhase.Night)
        {
            if (QuestionToAnswer(session, now) is not null)
            {
                actions.Add(new(RallyStrings.ActionQuestion, QuestionCommand, IsPrimary: true));
            }

            var isFinish = phase == RallyPhase.Playing && team.RegionId == session.Settings.Finish?.RegionId && team.IsHereOpen && !team.IsOutside;
            if (isFinish)
            {
                actions.Add(new(RallyStrings.ActionFinish, FinishCommand, IsPrimary: true));
            }

            actions.Add(new(exchange ? RallyStrings.ActionExchange : RallyStrings.ActionChallenges, ChallengesCommand, IsPrimary: exchange || (phase == RallyPhase.Playing && !team.IsHereOpen)));
            actions.Add(new(hasChoice ? RallyStrings.ActionReward : string.Format(RallyStrings.ActionHandFormat, team.Hand.Count, RallyDeck.HandLimit), HandCommand, IsPrimary: hasChoice));
            if (phase == RallyPhase.Playing)
            {
                actions.Add(team.IsOnExpress(now) ? new(RallyStrings.ActionAlight, AlightCommand) : new(RallyStrings.ActionRegion, ChangeRegionCommand, IsPrimary: team.IsHereOpen && !isFinish));
            }
            else if (session.Settings.Clock.At(now) is not null && team.RestsUntil is not { } rests || team.RestsUntil < now)
            {
                actions.Add(new(RallyStrings.ActionArrived, ArriveCommand));
            }
        }

        if (phase == RallyPhase.Over)
        {
            actions.Add(new(RallyStrings.ActionResults, ResultsCommand, IsPrimary: true));
        }

        actions.Add(new(RallyStrings.ActionMore, MoreCommand));
        return actions;
    }

    /// <summary>A message in the panel for a few seconds. An important one stays longer and is not pushed out by others.</summary>
    private void News(string text, bool isImportant = false)
    {
        if (text.Length == 0 || (!isImportant && _news is { IsImportant: true } shown && game.Now < shown.Until))
        {
            return;
        }

        _news = (text, game.Now.AddSeconds(isImportant ? 20 : 8), isImportant);
        Notice = text;
    }

    // ---- Map -------------------------------------------------------------------------------------------------

    private void UpdateMap(RegionRallySession session)
    {
        var board = session.Board;
        var own = board.Of(session.LocalTeam);
        Shapes = ShapesOf(session, id => own.Opened.ContainsKey(id), id => board.Of(session.RivalTeam).Opened.ContainsKey(id), own.IsHereOpen ? null : own.RegionId, _selected);
        Labels = LabelsOf(session);
        Ways = (WayOf(session, board.Of(Teams.First).Path), WayOf(session, board.Of(Teams.Second).Path));
    }

    /// <summary>
    /// Open for us: filled; for the rival: hatched; for both: filled in our colour with the rival's outline. The closed region
    /// the team is in has a thick outline.
    /// </summary>
    public static IReadOnlyList<RegionShape> ShapesOf(RegionRallySession session, Func<string, bool> isOwn, Func<string, bool> isRival, string? closed, string? selected = null)
    {
        var (own, rival) = (TeamColor(session.LocalTeam), TeamColor(session.RivalTeam));
        var shapes = new List<RegionShape>();
        foreach (var region in session.Settings.Regions.OrderBy(r => r.Id == closed || r.Id == selected ? 2 : isOwn(r.Id) || isRival(r.Id) ? 1 : 0))
        {
            var geometry = session.Settings.Map.GeometryOf(region.Id);
            var width = region.Id == closed ? 7 : region.Id == selected ? 5 : 2;
            shapes.Add(isOwn(region.Id) ? new RegionShape(geometry, own, RegionFill.Solid, width)
                : isRival(region.Id) ? new RegionShape(geometry, rival, RegionFill.Hatched, width)
                : new RegionShape(geometry, region.Id == closed ? own : MapPalette.Network, RegionFill.None, width));
            if (isOwn(region.Id) && isRival(region.Id))
            {
                shapes.Add(new RegionShape(geometry, rival, RegionFill.Hatched, 2));
            }
        }

        return shapes;
    }

    /// <summary>Names of the regions, seen when they are some 60 pixels wide, and the signs of the start and the finish.</summary>
    public static IReadOnlyList<MapMarker> LabelsOf(RegionRallySession session) =>
    [
        .. session.Settings.Regions.Select(r => new MapMarker(r.Center, MapPalette.Network, r.Name, 0.15,
            LabelMaxResolution: Math.Sqrt(r.AreaKm2) * 1000 / 60 / Math.Cos(r.Center.Latitude * Math.PI / 180))),
        .. session.Settings.Start is { } start ? [new MapMarker(start.Location, MapPalette.Station, RallyStrings.SettingsStart.ToUpper(System.Globalization.CultureInfo.CurrentCulture) + ": " + start.Name, IsSign: true)] : Array.Empty<MapMarker>(),
        .. session.Settings.Finish is { } finish ? [new MapMarker(finish.Location, MapPalette.Station, RallyStrings.SettingsFinish.ToUpper(System.Globalization.CultureInfo.CurrentCulture) + ": " + finish.Name, IsSign: true)] : Array.Empty<MapMarker>(),
    ];

    /// <summary>Where the borders were crossed, or the middle of the region without GPS.</summary>
    public static IReadOnlyList<GeoPoint> WayOf(RegionRallySession session, IEnumerable<Visit> path) =>
        [.. path.Select(v => v.Point ?? session.Settings.Map.Get(v.RegionId)?.Center).OfType<GeoPoint>()];

    private void UpdatePlayers(RallyPhase phase)
    {
        var players = phase == RallyPhase.Playing
            ? game.Players.Select(p => new MapMarker(p.Point, TeamColor(p.RoleId), $"{p.Name} · {Age(DateTimeOffset.UtcNow - p.Timestamp)}", 0.6, p.DeviceId.ToString())).ToList()
            : [];
        if (!players.SequenceEqual(Players))
        {
            Players = players;
        }

        static string Age(TimeSpan age) => age < TimeSpan.FromMinutes(1) ? RallyStrings.Now : string.Format(RallyStrings.MinutesFormat, (int)age.TotalMinutes);
    }

    public static string TeamColor(string team) => MapPalette.TeamColors[team == Teams.First ? 0 : 1];

    public void OnMapTapped(GeoPoint point)
    {
        _selected = Session?.Settings.Map.Find(point)?.Id;
        _actionsKey = string.Empty;
        Refresh();
    }

    // ---- Sheet of a region -----------------------------------------------------------------------------------

    [RelayCommand]
    private void CloseSheet()
    {
        _selected = null;
        Refresh();
    }

    private void UpdateSheet(RegionRallySession session, RallyPhase phase, DateTimeOffset now)
    {
        HasSheet = _selected is not null && session.Settings.Map.Get(_selected) is not null;
        if (!HasSheet)
        {
            return;
        }

        var id = _selected!;
        var board = session.Board;
        var team = board.Of(session.LocalTeam);
        var traits = session.Settings.TraitsOf(id);
        SheetTitle = session.NameOf(id);
        string Of(string name) => $"{Teams.NameOf(name)}: {(board.Of(name).Opened.ContainsKey(id) ? RallyStrings.StateOpen : RallyStrings.StateLocked)}{(board.Of(name).RegionId == id ? " · " + RallyStrings.StateHere : string.Empty)}";
        SheetDetail = string.Join('\n',
            string.Join(" · ", Teams.All.Select(Of)),
            string.Join(" · ", new[]
            {
                traits.IsNorth ? RallyStrings.TraitNorth : RallyStrings.TraitSouth,
                traits.IsInland ? RallyStrings.TraitInland : RallyStrings.TraitEdge,
                traits.HasFastRail ? RallyStrings.TraitFast : RallyStrings.TraitNoFast,
            }),
            string.Format(RallyStrings.WayFormat, Math.Max(0, RallyRoute.Between(session.Settings.Map, id, session.Settings.Finish?.RegionId ?? id).Count - 1)));

        var actions = new List<PanelAction>();
        if (phase == RallyPhase.Playing && (id != team.RegionId || team.IsOutside))
        {
            actions.Add(new(RallyStrings.ActionWeAreHere, EnterCommand));
        }

        if (session.IsHost && phase is RallyPhase.Playing or RallyPhase.Night)
        {
            actions.Add(new(RallyStrings.ActionCorrect, CorrectCommand));
        }

        if (!actions.SequenceEqual(SheetActions))
        {
            SheetActions = actions;
        }
    }

    [RelayCommand]
    private Task EnterAsync() => _selected is { } id ? EnterRegionAsync(id) : Task.CompletedTask;

    [RelayCommand]
    private async Task ChangeRegionAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var here = session.Board.Of(session.LocalTeam).RegionId;
        var near = session.Settings.Map.Adjacent(here);
        var back = session.Board.Of(session.LocalTeam).IsOutside && session.Settings.Map.Get(here) is { } left ? new[] { left } : [];
        var choices = back.Concat(near).Concat(session.Settings.Regions.Where(r => r.Id != here && !near.Contains(r)).OrderBy(r => r.Name, StringComparer.CurrentCulture)).ToList();
        if (await dialogs.ChooseAsync(RallyStrings.WhichRegion, choices, r => r.Name) is { } chosen)
        {
            await EnterRegionAsync(chosen.Id);
        }
    }

    private async Task EnterRegionAsync(string id)
    {
        if (Session is not { } session)
        {
            return;
        }

        var team = session.Board.Of(session.LocalTeam);
        var isTooEarly = !team.IsHereOpen && id != team.RegionId;
        if (await dialogs.ConfirmAsync(session.NameOf(id), isTooEarly ? string.Format(RallyStrings.EnterLockedFormat, session.NameOf(team.RegionId)) : RallyStrings.EnterQuestion))
        {
            await TellAsync(await game.MakeAsync((s, at) => s.CreateEnter(id, at, hasGps: false, null)));
            CloseSheet();
        }
    }

    [RelayCommand]
    private async Task CorrectAsync()
    {
        if (Session is not { } session || _selected is not { } id)
        {
            return;
        }

        var options = Teams.All.SelectMany(t => new[] { (Team: t, Opened: false), (Team: t, Opened: true) }).ToList();
        if (await dialogs.ChooseAsync(string.Format(RallyStrings.CorrectTitleFormat, session.NameOf(id)), [.. options.Select(o => $"{Teams.NameOf(o.Team)} · {(o.Opened ? RallyStrings.StateOpen : RallyStrings.StateLocked)}")]) is { } text
            && options.FindIndex(o => $"{Teams.NameOf(o.Team)} · {(o.Opened ? RallyStrings.StateOpen : RallyStrings.StateLocked)}" == text) is >= 0 and var index)
        {
            await TellAsync(await game.MakeAsync((s, at) => new CorrectMove(options[index].Team, id, options[index].Opened) { Id = Guid.NewGuid(), At = at, Team = s.LocalTeam }));
        }
    }

    // ---- Panel commands --------------------------------------------------------------------------------------

    private Task TellAsync(MoveProblem problem) =>
        problem == MoveProblem.None ? Task.CompletedTask : dialogs.AlertAsync(RallyStrings.CannotTitle, RallyTexts.Problem(problem));

    [RelayCommand]
    private async Task StartAsync()
    {
        if (await dialogs.ConfirmAsync(RallyStrings.ActionStart, string.Format(RallyStrings.StartQuestionFormat, Session?.Settings.Start?.Name)))
        {
            await game.StartAsync();
        }
    }

    [RelayCommand]
    private Task ChallengesAsync() => navigation.GoToAsync(RegionRallyUiModule.ChallengesRoute);

    [RelayCommand]
    private Task HandAsync() => navigation.GoToAsync(RegionRallyUiModule.HandRoute);

    [RelayCommand]
    private Task ResultsAsync() => navigation.GoToAsync(RegionRallyUiModule.ResultsRoute);

    [RelayCommand]
    private async Task AlightAsync()
    {
        if (await dialogs.ConfirmAsync(RallyStrings.ActionAlight, RallyStrings.AlightQuestion))
        {
            await TellAsync(await game.MakeAsync((s, at) => new AlightMove { Id = Guid.NewGuid(), At = at, Team = s.LocalTeam }));
        }
    }

    [RelayCommand]
    private async Task ArriveAsync()
    {
        if (await dialogs.ConfirmAsync(RallyStrings.ActionArrived, RallyStrings.ArrivedQuestion))
        {
            await TellAsync(await game.MakeAsync((s, at) => new ArriveMove { Id = Guid.NewGuid(), At = at, Team = s.LocalTeam }));
        }
    }

    [RelayCommand]
    private async Task FinishAsync()
    {
        if (Session?.Settings.Finish is not { } finish)
        {
            return;
        }

        var meters = game.LastLocation?.DistanceTo(finish.Location);
        var isNear = meters <= 400;
        if (await dialogs.ConfirmAsync(RallyStrings.ActionFinish, isNear ? string.Format(RallyStrings.FinishQuestionFormat, finish.Name)
            : meters is { } away ? string.Format(RallyStrings.FinishFarFormat, finish.Name, RallyTexts.Distance(away)) : string.Format(RallyStrings.FinishNoGpsFormat, finish.Name)))
        {
            await TellAsync(await game.MakeAsync((s, at) => new FinishMove(isNear) { Id = Guid.NewGuid(), At = at, Team = s.LocalTeam }));
        }
    }

    [RelayCommand]
    private async Task MoreAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var options = new List<(string Text, Func<Task> Run)>();
        if (session.IsStarted)
        {
            options.Add((RallyStrings.ActionResults, ResultsAsync));
            options.Add((RallyStrings.MoreWay, ShowWayAsync));
        }

        options.Add((sounds.IsEnabled ? RallyStrings.MoreSoundsOff : RallyStrings.MoreSoundsOn, () =>
        {
            sounds.IsEnabled = !sounds.IsEnabled;
            return Task.CompletedTask;
        }));
        options.Add((RallyStrings.MoreRules, () => dialogs.AlertAsync(RallyStrings.MoreRules, RallyStrings.Rules)));
        options.Add((RallyStrings.MoreLeave, () => Header.LeaveCommand.ExecuteAsync(null)));
        options.Add((RallyStrings.MoreFinish, () => Header.FinishCommand.ExecuteAsync(null)));
        var choice = await dialogs.ChooseAsync(RallyStrings.ActionMore, [.. options.Select(o => o.Text)]);
        if (options.FirstOrDefault(o => o.Text == choice).Run is { } run)
        {
            await run();
        }
    }

    /// <summary>The way with the fewest regions from here to the finish.</summary>
    private Task ShowWayAsync()
    {
        if (Session is not { Settings.Finish: { } finish } session)
        {
            return Task.CompletedTask;
        }

        var team = session.Board.Of(session.LocalTeam);
        var way = RallyRoute.Between(session.Settings.Map, team.RegionId, finish.RegionId);
        return dialogs.AlertAsync(RallyStrings.MoreWay, string.Join('\n', way.Select((r, i) => $"{i + 1}. {r.Name}{(team.Opened.ContainsKey(r.Id) ? " 🔓" : string.Empty)}")) + "\n\n" + RallyStrings.WayHint);
    }

    // ---- News ------------------------------------------------------------------------------------------------

    private void OnEventRaised(object? sender, GameEvent e)
    {
        if (_isVisible && e.Type is (RallyEventTypes.Undone or RallyEventTypes.Border))
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                sounds.Play(GameSound.Failure);
                News($"{(e.Type == RallyEventTypes.Undone ? "↩" : "🔔")} {e.Title}. {e.Details}", isImportant: true);
            });
        }
    }

    private static RallyQuestion? QuestionToAnswer(RegionRallySession session, DateTimeOffset now) => session.Questions.LastOrDefault(q =>
        q.Team != session.LocalTeam && q.Answer is null && now - q.At < RegionRallyController.QuestionTime);

    [RelayCommand]
    private Task QuestionAsync() => Session is { } session && QuestionToAnswer(session, game.Now) is { } question
        ? navigation.GoToAsync(RegionRallyUiModule.QuestionRoute, new Dictionary<string, object> { ["question"] = question.Id })
        : Task.CompletedTask;

    private void OnAsked(object? sender, RallyQuestion question) => MainThread.BeginInvokeOnMainThread(async () =>
    {
        // Only the rivals answer, and only while it can still count.
        if (Session is { } session && question.Team != session.LocalTeam && question.Answer is null && game.Now - question.At < RegionRallyController.QuestionTime && _isVisible
            && await dialogs.ConfirmAsync(RallyStrings.QuestionTitle, RallyStrings.QuestionText, RallyStrings.QuestionShow, RallyStrings.QuestionLater))
        {
            await navigation.GoToAsync(RegionRallyUiModule.QuestionRoute, new Dictionary<string, object> { ["question"] = question.Id });
        }
    });

    private void OnHappened(object? sender, IReadOnlyList<Fact> facts) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (_isVisible)
        {
            AnnounceAll(facts);
        }
        else
        {
            _missed.AddRange(facts);
        }
    });

    private void AnnounceAll(IReadOnlyList<Fact> facts)
    {
        // The barrier before the reward behind it.
        foreach (var fact in facts.OrderBy(f => f.At).ThenByDescending(f => f.Kind == FactKind.Opened))
        {
            try
            {
                Announce(fact);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Announcing a fact failed");
            }
        }
    }

    private void Announce(Fact fact)
    {
        // What arrives in a bundle after a while without signal is history, not news.
        if (Session is not { } session || game.Now - fact.At > TimeSpan.FromMinutes(2))
        {
            return;
        }

        var isOwn = fact.Team == session.LocalTeam;
        var color = TeamColors.Of(fact.Team);
        var region = session.NameOf(fact.RegionId);
        var line = RallyTexts.Describe(session, fact)?.Title ?? string.Empty;
        switch (fact.Kind)
        {
            case FactKind.Entered when isOwn:
                sounds.Play(GameSound.Taken);
                Play(new GameEffect(new FlapBoardScene(region), string.Format(RallyStrings.EffectEnteredFormat, region),
                    session.Board.Of(session.LocalTeam).IsHereOpen ? RallyStrings.StateOpen : RallyStrings.EffectEnteredLocked, Length: 1300));
                break;

            case FactKind.Escaped:
                sounds.Play(GameSound.Failure);
                if (isOwn)
                {
                    Play(new GameEffect(new CrossingBellScene(), RallyStrings.EffectEscaped, string.Format(RallyStrings.OutsideFormat, session.NameOf(session.Board.Of(session.LocalTeam).RegionId)), StaysOpen: true, Length: 2600));
                }
                else
                {
                    News(line, isImportant: true);
                }

                break;

            case FactKind.Opened when isOwn:
                sounds.Play(GameSound.Success);
                Play(new GameEffect(new GateScene(color), RallyStrings.EffectOpened, region, Length: 1500));
                break;

            case FactKind.Done when isOwn && session.Board.PendingDraw(session.LocalTeam) is { } draw && _shownDraw != draw.Id:
                _shownDraw = draw.Id;
                Play(new GameEffect(new LuggageScene([.. Enumerable.Range(1, draw.Count).Select(i => ($"{i}", i % 2 == 0 ? EffectColors.Coral : EffectColors.Mint))]),
                    RallyStrings.EffectReward, string.Format(RallyStrings.EffectRewardFormat, draw.Count), RallyStrings.EffectRewardHint, Length: 1900));
                break;

            case FactKind.Failed when isOwn:
                sounds.Play(GameSound.Failure);
                Play(new GameEffect(new BarrierScene(), RallyStrings.EffectFailed, fact.ChallengeId is { } id ? session.ChallengeOf(id)?.LocalizedTitle : null,
                    session.ChallengeOf(fact.ChallengeId ?? string.Empty) is { } failed ? RallyTexts.Retry(failed, session.Settings) : null, Length: 1300));
                break;

            case FactKind.Played when RallyDeck.Find(fact.CardId) is { } card:
                sounds.Play(isOwn || !card.IsDisruption ? GameSound.Tick : GameSound.Failure);
                if (card.Kind is CardKind.Express or CardKind.ExpressFrom && isOwn)
                {
                    Play(new GameEffect(new ExpressScene(color), RallyTexts.CardName(card, session.Settings), RallyStrings.EffectExpress, Length: 1700));
                }
                else if (card.IsDisruption && !isOwn)
                {
                    _ = ShowDisruptionAsync(session, card, fact);
                }
                else
                {
                    News(line, isImportant: !isOwn);
                }

                break;

            case FactKind.SentBack:
                sounds.Play(isOwn ? GameSound.Success : GameSound.Failure);
                Play(new GameEffect(new ParcelBackScene(), isOwn ? RallyStrings.EffectSentBack : RallyStrings.EffectGotBack, RallyDeck.Find(fact.CardId) is { } back ? RallyTexts.CardName(back, session.Settings) : null, Length: 1700));
                break;

            case FactKind.CardsTaken:
                sounds.Play(isOwn ? GameSound.Failure : GameSound.Success);
                Play(new GameEffect(new SwappedBagsScene(TeamColors.Of(Teams.First), TeamColors.Of(Teams.Second)), isOwn ? RallyStrings.EffectRobbed : RallyStrings.EffectTaken, string.Format(RallyStrings.EffectTakenFormat, fact.Count), Length: 1500));
                break;

            case FactKind.CardLost:
                sounds.Play(isOwn ? GameSound.Failure : GameSound.Tick);
                News(line, isImportant: isOwn);
                break;

            case FactKind.NewTimetable:
                sounds.Play(GameSound.Tick);
                Play(new GameEffect(new FlapBoardScene(string.Join(' ', session.Board.Slots.Take(3).Select(s => session.ChallengeOf(s)?.LocalizedTitle))), RallyStrings.EffectTimetable, RallyStrings.LogNewTimetable, Length: 1700));
                break;

            case FactKind.Exchanged when fact.Count > 0:
                sounds.Play(GameSound.Tick);
                Play(new GameEffect(new FlapBoardScene(line), RallyStrings.EffectExchanged, string.Format(RallyStrings.EffectExchangedFormat, fact.Count), Length: 1500));
                break;

            case FactKind.Finished:
                break; // the end has its own scene

            case FactKind.Entered or FactKind.Opened or FactKind.Done or FactKind.DoneSecond or FactKind.Corrected or FactKind.Exchanged or FactKind.ChallengeKept or FactKind.CardKept or FactKind.ArrivedLate:
                News(line, isImportant: fact.Kind == FactKind.Opened);
                break;
        }
    }

    /// <summary>The rival's card as a ticket with warning stripes; the photo of a ticket check can be looked at.</summary>
    private async Task ShowDisruptionAsync(RegionRallySession session, RallyCard card, Fact fact)
    {
        if (!_isVisible || Effects is not { } effects)
        {
            return;
        }

        var effect = session.Board.Effects.LastOrDefault(e => fact.Id.StartsWith(e.PlayId.ToString("N"), StringComparison.Ordinal));
        var canReturn = session.Board.Of(session.LocalTeam).Hand.Any(k => session.CardOf(k)?.Kind == CardKind.Return);
        var decision = await effects.ShowCardAsync(new CardTicket(
            RallyStrings.EffectDisruption,
            true,
            null,
            RallyTexts.CardName(card, session.Settings),
            RallyTexts.CardHit(card),
            effect is null ? string.Empty : EffectLine(session, effect),
            string.Format(RallyStrings.EffectPlayedByFormat, Teams.NameOf(fact.Team)),
            effect?.Photo is null ? RallyStrings.CardOk : RallyStrings.EffectSeePhoto,
            canReturn ? RallyStrings.EffectReturnIt : null,
            CanPostpone: false));
        if (decision == CardDecision.Refused)
        {
            await HandAsync();
        }
        else if (decision == CardDecision.Done && effect?.Photo is { } photo)
        {
            await navigation.GoToAsync(RegionRallyUiModule.QuestionRoute, new Dictionary<string, object> { ["photo"] = photo });
        }
    }

    private void OnPhaseChanged(RegionRallySession session, RallyPhase? from, RallyPhase to, DateTimeOffset now)
    {
        if (to == RallyPhase.Playing)
        {
            _ = RecordAsync(session);
        }

        if (from is null)
        {
            return; // opening the screen is not news
        }

        switch (to)
        {
            case RallyPhase.Playing when from == RallyPhase.Setup:
                sounds.Play(GameSound.Success);
                Play(new GameEffect(new ExpressScene(TeamColors.Of(session.LocalTeam)), RallyStrings.EffectStart, $"{session.Settings.Start?.Name} → {session.Settings.Finish?.Name}",
                    RallyStrings.NotifyStartedBody, StaysOpen: true, Length: 1900));
                break;
            case RallyPhase.Night:
                Play(new GameEffect(new NightScene(), RallyStrings.EffectNight, string.Format(RallyStrings.PhaseNightFormat, RallyTexts.LocalTime(session.NightEndsAt(now) ?? now)),
                    RallyStrings.NightText, StaysOpen: true, Length: 3200));
                break;
            case RallyPhase.Over:
                _selected = null;
                Play(new GameEffect(new TerminusScene(), session.Board.Winner == session.LocalTeam ? RallyStrings.EffectWon : RallyStrings.PhaseOver, RallyTexts.Headline(session, now), RallyStrings.NotifyEndBody, StaysOpen: true, Length: 4500));
                break;
        }
    }

    private async Task RecordAsync(RegionRallySession session)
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
