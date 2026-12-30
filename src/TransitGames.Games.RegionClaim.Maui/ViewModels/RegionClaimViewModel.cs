using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TransitGames.Core.Events;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Games.RegionClaim.Challenges;
using TransitGames.Games.RegionClaim.Maui.Effects;
using TransitGames.Games.RegionClaim.Maui.Services;
using TransitGames.Games.RegionClaim.Resources;
using TransitGames.Geo.Regions;
using TransitGames.UI.Effects;
using TransitGames.UI.Maps;
using TransitGames.UI.Services;
using TransitGames.UI.ViewModels;

namespace TransitGames.Games.RegionClaim.Maui.ViewModels;

/// <summary>A challenge the team has open, with its clock if one runs.</summary>
/// <param name="Left">Share of the time limit left; null = no clock runs.</param>
public sealed record OpenChallenge(string RegionId, string Title, string Detail, double? Left, bool IsLastMinute, IRelayCommand<string> Show)
{
    public bool HasClock => Left is not null;

    public double LeftOrZero => Left ?? 0;
}

/// <summary>
/// The map of the regions with both trains above it: where the phone is, the challenges being done, and a sheet for the region
/// tapped on the map.
/// </summary>
public sealed partial class RegionClaimViewModel(
    ActiveSessionViewModel header,
    RegionClaimController game,
    TrackingCoordinator tracking,
    IDialogService dialogs,
    INavigationService navigation,
    SoundBox sounds,
    ILogger<RegionClaimViewModel> logger) : ObservableObject
{
    private IDispatcherTimer? _timer;
    private RegionClaimSession? _observed;
    private RegionClaimPhase? _lastPhase;
    private Board? _drawn;
    private string? _drawnSelection;
    private string _actionsKey = string.Empty;
    private string? _selected;
    private bool _isVisible;
    private (string Text, DateTimeOffset Until, bool IsImportant)? _news;

    public ActiveSessionViewModel Header { get; } = header;

    public RegionClaimSession? Session => game.Session;

    public EffectsView? Effects { get; set; }

    [ObservableProperty]
    public partial string FirstScore { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SecondScore { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TimeText { get; set; } = string.Empty;

    /// <summary>Regions and seals of both teams, for the trains.</summary>
    [ObservableProperty]
    public partial (int First, int FirstSeals, int Second, int SecondSeals) Trains { get; set; }

    [ObservableProperty]
    public partial string HereTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string HereDetail { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string? Notice { get; set; }

    public bool HasNotice => !string.IsNullOrEmpty(Notice);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsChallenges))]
    public partial IReadOnlyList<OpenChallenge> Challenges { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<PanelAction> Actions { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoSheet), nameof(ShowsChallenges))]
    public partial bool HasSheet { get; set; }

    public bool HasNoSheet => !HasSheet;

    /// <summary>An empty list must not be shown: it would keep the height of its last row.</summary>
    public bool ShowsChallenges => !HasSheet && Challenges.Count > 0;

    [ObservableProperty]
    public partial string SheetTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SheetDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SheetNeighbours { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<PanelAction> SheetActions { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<RegionShape> Shapes { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<MapMarker> Labels { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<MapMarker> Players { get; set; } = [];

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
    }

    public void OnDisappearing()
    {
        _isVisible = false;
        Effects?.Stop();
        Header.Deactivate();
        _timer?.Stop();
        Observe(null);
    }

    private void Observe(RegionClaimSession? session)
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
        var board = session.Board;
        var (first, second) = (board.Score(Teams.First), board.Score(Teams.Second));
        (FirstScore, SecondScore) = (first.Regions.ToString(CultureInfo.CurrentCulture), second.Regions.ToString(CultureInfo.CurrentCulture));
        Trains = (first.Regions, first.Seals, second.Regions, second.Seals);
        TimeText = phase switch
        {
            RegionClaimPhase.Setup => RegionClaimStrings.PhaseSetup,
            RegionClaimPhase.Over => RegionClaimStrings.PhaseOver,
            RegionClaimPhase.Night => string.Format(RegionClaimStrings.PhaseNightFormat, RegionClaimTexts.LocalTime(session.NightEndsAt(now) ?? now)),
            _ => RegionClaimTexts.Duration(board.EndsAt - now),
        };

        UpdateChallenges(session, phase, now);
        UpdateHere(session, phase, now);
        UpdatePlayers(phase);
        if (!ReferenceEquals(_drawn, board) || _drawnSelection != _selected)
        {
            (_drawn, _drawnSelection) = (board, _selected);
            UpdateMap(session);
        }

        UpdateSheet(session, phase, now);
        var key = string.Join('|', phase, session.IsHost, game.Peers.Select(p => p.RoleId).Distinct().Count());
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

    private void UpdateChallenges(RegionClaimSession session, RegionClaimPhase phase, DateTimeOffset now)
    {
        var open = phase is not (RegionClaimPhase.Playing or RegionClaimPhase.Night) ? [] : session.Board.OpenAttempts(session.LocalTeam).Select(a =>
        {
            var card = session.CardOf(a.RegionId);
            var region = session.NameOf(a.RegionId);
            if (session.Board.DeadlineOf(a) is not { } deadline)
            {
                return new OpenChallenge(a.RegionId, card.LocalizedTitle, region, null, false, SelectRegionCommand);
            }

            var left = deadline - now;
            return new OpenChallenge(a.RegionId, card.LocalizedTitle,
                (left > TimeSpan.Zero ? RegionClaimTexts.Duration(left) : RegionClaimStrings.TimeIsUp) + " · " + region,
                Math.Clamp(left / session.Settings.TimeLimitOf(card)!.Value, 0, 1), left <= TimeSpan.FromMinutes(1), SelectRegionCommand);
        }).ToList();
        if (!open.SequenceEqual(Challenges))
        {
            Challenges = open;
        }
    }

    private void UpdateHere(RegionClaimSession session, RegionClaimPhase phase, DateTimeOffset now)
    {
        if (_news is { } news && now > news.Until)
        {
            _news = null;
        }

        Notice = _news?.Text;
        if (phase == RegionClaimPhase.Setup)
        {
            HereTitle = !session.IsHost ? RegionClaimStrings.SetupGuest
                : Teams.All.All(t => game.Peers.Any(p => p.RoleId == t)) ? RegionClaimStrings.SetupReady
                : RegionClaimStrings.SetupHost;
            HereDetail = string.Join('\n', Teams.All.Select(t => $"{Teams.NameOf(t)}: {string.Join(", ", game.Peers.Where(p => p.RoleId == t).Select(p => p.Name).DefaultIfEmpty("–"))}"));
            return;
        }

        if (phase is RegionClaimPhase.Over or RegionClaimPhase.Night)
        {
            HereTitle = RegionClaimTexts.Headline(session, now);
            HereDetail = phase == RegionClaimPhase.Night ? RegionClaimStrings.NotifyNightSoonBody : string.Empty;
            return;
        }

        var budget = string.Format(RegionClaimStrings.BudgetFormat, session.Board.BudgetLeft(session.LocalTeam), session.Settings.Currency);
        if (game.CurrentRegion is not { } here)
        {
            HereTitle = game.LastLocation is null ? RegionClaimStrings.NoSignal : RegionClaimStrings.NoRegion;
            HereDetail = budget;
            return;
        }

        HereTitle = string.Format(RegionClaimStrings.HereFormat, here.Name);
        HereDetail = (session.Board.StatusOf(here.Id).State != RegionState.Free ? RegionClaimTexts.Status(session.Board.StatusOf(here.Id))
                : here.Id == session.StartRegionId && now < session.Board.StartRegionFreeAt ? string.Format(RegionClaimStrings.StartRegionFormat, RegionClaimTexts.LocalTime(session.Board.StartRegionFreeAt))
                : game.Claiming is { } claiming && claiming.Region.Id == here.Id ? string.Format(RegionClaimStrings.ClaimingFormat, RegionClaimTexts.Duration(claiming.Left))
                : RegionClaimStrings.StatusFree)
            + "\n" + budget;
    }

    private List<PanelAction> BuildActions(RegionClaimSession session, RegionClaimPhase phase)
    {
        var actions = new List<PanelAction>();
        switch (phase)
        {
            case RegionClaimPhase.Setup when session.IsHost:
                actions.Add(new(RegionClaimStrings.ActionStart, StartCommand, IsPrimary: true, IsEnabled: Teams.All.All(t => game.Peers.Any(p => p.RoleId == t))));
                break;
            case RegionClaimPhase.Playing:
                actions.Add(new(RegionClaimStrings.ActionRegionHere, ShowHereCommand, IsPrimary: true));
                actions.Add(new(RegionClaimStrings.ActionSpend, SpendCommand));
                break;
        }

        if (phase != RegionClaimPhase.Setup)
        {
            actions.Add(new(RegionClaimStrings.ActionResults, ResultsCommand, IsPrimary: phase == RegionClaimPhase.Over));
        }

        actions.Add(new(RegionClaimStrings.ActionMore, MoreCommand));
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

    private void UpdateMap(RegionClaimSession session)
    {
        Shapes = ShapesOf(session.Settings, session.Board.StatusOf, _selected);
        Labels = [.. session.Settings.Regions.Select(r => LabelOf(r, session.Board.StatusOf(r.Id), HolderFailed(session, r.Id)))];
    }

    /// <summary>Free: outline; held: hatched; sealed: filled. Also used by the replay at the end.</summary>
    public static IReadOnlyList<RegionShape> ShapesOf(RegionClaimSettings settings, Func<string, RegionStatus> statusOf, string? selected = null) =>
    [
        .. settings.Regions.OrderBy(r => r.Id == selected ? 2 : statusOf(r.Id).State == RegionState.Free ? 0 : 1).Select(r =>
        {
            var status = statusOf(r.Id);
            return new RegionShape(
                settings.Map.GeometryOf(r.Id),
                status.Holder is { } holder ? TeamColor(holder) : MapPalette.Network,
                status.State switch { RegionState.Free => RegionFill.None, RegionState.Sealed => RegionFill.Solid, _ => RegionFill.Hatched },
                r.Id == selected ? 6 : 2);
        }),
    ];

    /// <summary>The name, seen when the region is some 60 pixels wide, with a seal or a "!" where the holder has failed.</summary>
    public static MapMarker LabelOf(Region region, RegionStatus status, bool holderFailed) => new(
        region.Center,
        status.Holder is { } holder ? TeamColor(holder) : MapPalette.Network,
        holderFailed ? region.Name + " !" : region.Name,
        status.State == RegionState.Sealed ? 0.55 : 0.2,
        LabelMaxResolution: Math.Sqrt(region.AreaKm2) * 1000 / 60 / Math.Cos(region.Center.Latitude * Math.PI / 180));

    private static bool HolderFailed(RegionClaimSession session, string regionId) =>
        session.Board.StatusOf(regionId) is { Holder: { } holder, State: RegionState.Claimed } && session.Board.AttemptOf(regionId, holder)?.State == AttemptState.Failed;

    private void UpdatePlayers(RegionClaimPhase phase)
    {
        var players = phase == RegionClaimPhase.Playing
            ? game.Players.Select(p => new MapMarker(p.Point, TeamColor(p.RoleId), $"{p.Name} · {Age(DateTimeOffset.UtcNow - p.Timestamp)}", 0.6, p.DeviceId.ToString())).ToList()
            : [];
        if (!players.SequenceEqual(Players))
        {
            Players = players;
        }

        static string Age(TimeSpan age) => age < TimeSpan.FromMinutes(1) ? RegionClaimStrings.Now : string.Format(RegionClaimStrings.MinutesFormat, (int)age.TotalMinutes);
    }

    public static string TeamColor(string team) => MapPalette.TeamColors[team == Teams.First ? 0 : 1];

    public void OnMapTapped(GeoPoint point)
    {
        if (Session is not { } session)
        {
            return;
        }

        if (session.Settings.Map.Find(point) is { } region)
        {
            SelectRegion(region.Id);
        }
        else
        {
            CloseSheet();
        }
    }

    // ---- Sheet of a region -----------------------------------------------------------------------------------

    [RelayCommand]
    private void SelectRegion(string? id)
    {
        if (id is not null && Session is { } session)
        {
            _selected = id;
            UpdateSheet(session, session.Phase(game.Now), game.Now);
            Refresh();
        }
    }

    [RelayCommand]
    private void CloseSheet()
    {
        _selected = null;
        HasSheet = false;
        Refresh();
    }

    [RelayCommand]
    private async Task ShowHereAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        if (game.CurrentRegion is { } here)
        {
            SelectRegion(here.Id);
        }
        else if (await dialogs.ChooseAsync(RegionClaimStrings.WhichRegion, session.Settings.Regions, r => r.Name) is { } chosen)
        {
            SelectRegion(chosen.Id);
        }
    }

    private void UpdateSheet(RegionClaimSession session, RegionClaimPhase phase, DateTimeOffset now)
    {
        if (_selected is not { } id || session.RegionOf(id) is not { } region)
        {
            HasSheet = false;
            return;
        }

        var board = session.Board;
        var status = board.StatusOf(id);
        var isHere = game.CurrentRegion?.Id == id;
        var own = board.AttemptOf(id, session.LocalTeam);
        var rival = board.AttemptOf(id, session.RivalTeam);
        SheetTitle = region.Name;
        SheetDetail = string.Join(" · ", new[]
        {
            RegionClaimTexts.Status(status),
            RegionClaimTexts.Area(region.AreaKm2),
            isHere ? RegionClaimStrings.YouAreHere : null,
            own?.State == AttemptState.Failed ? RegionClaimStrings.YouFailed : null,
            rival?.State switch { AttemptState.Failed => RegionClaimStrings.RivalFailed, AttemptState.Open => RegionClaimStrings.RivalTries, _ => null },
        }.OfType<string>());
        SheetNeighbours = string.Format(RegionClaimStrings.NeighboursFormat, string.Join(", ", session.Settings.Map.Neighbours(id).Select(n =>
            n.Name + (board.StatusOf(n.Id) switch { { State: RegionState.Free } => "\u00A0○", { State: RegionState.Claimed } s when s.Holder != session.LocalTeam => "\u00A0⚑", _ => string.Empty }))));

        var actions = new List<PanelAction>();
        if (phase == RegionClaimPhase.Playing)
        {
            if (status.State == RegionState.Free)
            {
                actions.Add(new(isHere ? RegionClaimStrings.ActionClaimNow : RegionClaimStrings.ActionClaimNoGps, ClaimCommand));
            }
            else if (own is null && status.State == RegionState.Claimed)
            {
                actions.Add(new(status.Holder == session.LocalTeam ? RegionClaimStrings.ActionOpen : RegionClaimStrings.ActionSteal, OpenCommand, IsPrimary: true));
            }

            if (own is { State: AttemptState.Open })
            {
                var card = session.CardOf(id);
                actions.Add(new(RegionClaimStrings.ActionCard, ShowCardCommand));
                if (card.TimeLimitMinutes is not null && own.ClockAt is null)
                {
                    actions.Add(new(RegionClaimStrings.ActionClock, StartClockCommand, IsPrimary: true));
                }

                if (card.Tool != RegionTool.None)
                {
                    actions.Add(new(RegionClaimStrings.ActionTool, OpenToolCommand, IsPrimary: true));
                }

                actions.Add(new(RegionClaimStrings.ActionFailed, ReportFailureCommand));
                actions.Add(new(RegionClaimStrings.ActionDone, ReportSuccessCommand, IsPrimary: true));
            }
        }

        if (session.IsHost && phase is RegionClaimPhase.Playing or RegionClaimPhase.Night)
        {
            actions.Add(new(RegionClaimStrings.ActionCorrect, CorrectCommand));
        }

        if (!actions.SequenceEqual(SheetActions))
        {
            SheetActions = actions;
        }

        HasSheet = true;
    }

    private async Task TellAsync(MoveProblem problem)
    {
        if (problem != MoveProblem.None)
        {
            await dialogs.AlertAsync(RegionClaimStrings.CannotTitle, RegionClaimTexts.Problem(problem));
        }
    }

    /// <summary>Claiming by hand: underground, or when GPS is lost at a border.</summary>
    [RelayCommand]
    private async Task ClaimAsync()
    {
        if (Session is { } session && _selected is { } id && await dialogs.ConfirmAsync(session.NameOf(id),
            string.Format(RegionClaimStrings.NoGpsQuestionFormat, session.Settings.ClaimDelay > TimeSpan.Zero ? RegionClaimTexts.Length(session.Settings.ClaimDelay) : string.Format(RegionClaimStrings.MinutesFormat, 1))))
        {
            await TellAsync(await game.MakeAsync(s => s.CreateEnter(id, game.Now, hasGps: false)));
        }
    }

    [RelayCommand]
    private async Task OpenAsync()
    {
        if (Session is not { } session || _selected is not { } id)
        {
            return;
        }

        var isHere = game.CurrentRegion?.Id == id;
        if (!await dialogs.ConfirmAsync(session.NameOf(id), (isHere ? string.Empty : RegionClaimStrings.OpenFar + "\n\n") + RegionClaimStrings.OpenQuestion))
        {
            return;
        }

        var problem = await game.MakeAsync(s => s.CreateOpen(id, game.Now));
        await TellAsync(problem);
        if (problem == MoveProblem.None && Effects is { } effects)
        {
            await effects.PlayAsync(new GameEffect(new WaybillScene(), RegionClaimStrings.EffectOpened, session.NameOf(id), Length: 1300));
            await ShowCardAsync();
        }
    }

    [RelayCommand]
    private async Task ShowCardAsync()
    {
        if (Session is not { } session || _selected is not { } id || Effects is not { } effects || session.Board.AttemptOf(id, session.LocalTeam) is null)
        {
            return;
        }

        var card = session.CardOf(id);
        var steals = session.Board.StatusOf(id).Holder != session.LocalTeam;
        await effects.ShowCardAsync(new CardTicket(
            session.NameOf(id),
            steals,
            null,
            card.LocalizedTitle,
            card.LocalizedBody,
            steals ? RegionClaimStrings.RewardSteal : RegionClaimStrings.RewardSeal,
            session.Settings.TimeLimitOf(card) is { } limit ? $"{RegionClaimTexts.Length(limit)}, {card.LocalizedClockFrom}" : RegionClaimStrings.NoTimeLimit,
            RegionClaimStrings.CardOk,
            CanPostpone: false));
    }

    [RelayCommand]
    private async Task StartClockAsync()
    {
        if (Session is { } session && _selected is { } id
            && await dialogs.ConfirmAsync(RegionClaimStrings.ActionClock, string.Format(RegionClaimStrings.ClockQuestionFormat, session.CardOf(id).LocalizedClockFrom, RegionClaimTexts.Length(session.Settings.TimeLimitOf(session.CardOf(id)) ?? TimeSpan.Zero))))
        {
            await TellAsync(await game.MakeAsync(s => s.CreateClock(id, game.Now)));
        }
    }

    [RelayCommand]
    private Task OpenToolAsync() => _selected is { } id
        ? navigation.GoToAsync(RegionClaimUiModule.ToolRoute, new Dictionary<string, object> { ["region"] = id })
        : Task.CompletedTask;

    [RelayCommand]
    private Task ReportSuccessAsync() => ReportAsync(true);

    [RelayCommand]
    private Task ReportFailureAsync() => ReportAsync(false);

    private async Task ReportAsync(bool success)
    {
        if (Session is { } session && _selected is { } id
            && await dialogs.ConfirmAsync(session.CardOf(id).LocalizedTitle, success ? RegionClaimStrings.DoneQuestion : RegionClaimStrings.FailedQuestion))
        {
            await TellAsync(await game.MakeAsync(s => s.CreateResult(id, success, game.Now)));
        }
    }

    /// <summary>The host settles a wrong or disputed entry.</summary>
    [RelayCommand]
    private async Task CorrectAsync()
    {
        if (Session is not { } session || _selected is not { } id)
        {
            return;
        }

        var options = new List<(string Text, string? Holder, bool Sealed)> { (RegionClaimStrings.StatusFree, null, false) };
        options.AddRange(Teams.All.SelectMany(t => new[] { (Teams.NameOf(t), (string?)t, false), ($"{Teams.NameOf(t)}, {RegionClaimStrings.WithSeal}", t, true) }));
        var choice = await dialogs.ChooseAsync(string.Format(RegionClaimStrings.CorrectTitleFormat, session.NameOf(id)), [.. options.Select(o => o.Text)]);
        if (options.FindIndex(o => o.Text == choice) is >= 0 and var index)
        {
            await TellAsync(await game.MakeAsync(s => new CorrectMove(id, options[index].Holder, options[index].Sealed) { Id = Guid.NewGuid(), At = game.Now, Team = s.LocalTeam }));
        }
    }

    // ---- Panel commands --------------------------------------------------------------------------------------

    [RelayCommand]
    private async Task StartAsync()
    {
        if (await dialogs.ConfirmAsync(RegionClaimStrings.ActionStart, RegionClaimStrings.StartQuestion))
        {
            await game.StartAsync();
        }
    }

    [RelayCommand]
    private async Task SpendAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var left = session.Board.BudgetLeft(session.LocalTeam);
        var text = await dialogs.PromptAsync(RegionClaimStrings.ActionSpend, string.Format(RegionClaimStrings.SpendPromptFormat, left, session.Settings.Currency), keyboard: Keyboard.Numeric);
        if (!int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.CurrentCulture, out var amount) || amount == 0
            || await dialogs.PromptAsync(RegionClaimStrings.ActionSpend, RegionClaimStrings.SpendNotePrompt) is not { } note)
        {
            return;
        }

        await TellAsync(await game.MakeAsync(s => s.CreateSpend(amount, note.Trim(), game.Now)));
    }

    [RelayCommand]
    private Task ResultsAsync() => navigation.GoToAsync(RegionClaimUiModule.ResultsRoute);

    [RelayCommand]
    private async Task MoreAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var options = new List<(string Text, Func<Task> Run)>
        {
            (sounds.IsEnabled ? RegionClaimStrings.MoreSoundsOff : RegionClaimStrings.MoreSoundsOn, () =>
            {
                sounds.IsEnabled = !sounds.IsEnabled;
                return Task.CompletedTask;
            }),
            (RegionClaimStrings.MoreRules, () => dialogs.AlertAsync(RegionClaimStrings.MoreRules, RegionClaimStrings.Rules)),
            (RegionClaimStrings.MoreLeave, () => Header.LeaveCommand.ExecuteAsync(null)),
            (RegionClaimStrings.MoreFinish, () => Header.FinishCommand.ExecuteAsync(null)),
        };
        var choice = await dialogs.ChooseAsync(RegionClaimStrings.ActionMore, [.. options.Select(o => o.Text)]);
        if (options.FirstOrDefault(o => o.Text == choice).Run is { } run)
        {
            await run();
        }
    }

    // ---- News ------------------------------------------------------------------------------------------------

    private void OnEventRaised(object? sender, GameEvent e)
    {
        if (e.Type == RegionClaimEventTypes.Undone)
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
        var color = TeamColors.Of(move.Team);
        var line = RegionClaimTexts.Describe(session, outcome);
        switch (move)
        {
            case EnterMove enter:
                sounds.Play(isOwn ? GameSound.Taken : GameSound.Tick);
                if (isOwn)
                {
                    _selected ??= enter.RegionId;
                }

                Play(new GameEffect(new StampScene(color, session.NameOf(enter.RegionId), RegionClaimTexts.LocalTime(move.At)),
                    isOwn ? RegionClaimStrings.EffectClaimed : string.Format(RegionClaimStrings.EffectRivalClaimedFormat, Teams.NameOf(move.Team)),
                    session.NameOf(enter.RegionId), isOwn ? RegionClaimStrings.NotifyClaimedBody : null, Length: 1300));
                break;

            case ResultMove { Success: true } result:
                sounds.Play(isOwn ? GameSound.Success : outcome.Stolen ? GameSound.Failure : GameSound.Tick);
                if (outcome.Stolen)
                {
                    Play(new GameEffect(new FlapBoardScene(session.NameOf(result.RegionId)),
                        isOwn ? RegionClaimStrings.EffectStolen : RegionClaimStrings.EffectRobbed, session.NameOf(result.RegionId), Length: 1500));
                }

                if (isOwn || outcome.Stolen)
                {
                    Play(new GameEffect(new SealScene(color), RegionClaimStrings.EffectSealed, session.NameOf(result.RegionId),
                        string.Format(RegionClaimStrings.EffectSealedFormat, Teams.NameOf(move.Team)), Length: 1500));
                }
                else
                {
                    News(line?.Title ?? string.Empty);
                }

                break;

            case ResultMove result:
                if (isOwn)
                {
                    sounds.Play(GameSound.Failure);
                    Play(new GameEffect(new ReturnedScene(RegionClaimStrings.EffectReturned), RegionClaimStrings.EffectFailed, session.NameOf(result.RegionId),
                        session.Board.StatusOf(result.RegionId) switch
                        {
                            { State: RegionState.Stuck } => RegionClaimStrings.EffectStuck,
                            { Holder: var holder } when holder == session.LocalTeam => RegionClaimStrings.EffectFailedHolder,
                            _ => RegionClaimStrings.EffectFailedThief,
                        }, Length: 1500));
                }
                else
                {
                    News(line?.Title ?? string.Empty, isImportant: true);
                }

                break;

            case OpenMove or ClockMove or SpendMove when isOwn:
                break;

            default:
                News(line?.Title ?? string.Empty);
                break;
        }

        if (outcome.LeadChanged && session.Board.Leader is { } leader)
        {
            Play(new GameEffect(new OvertakeScene(leader), string.Format(RegionClaimStrings.EffectOvertakeFormat, Teams.NameOf(leader)),
                $"{session.Board.Score(Teams.First).Regions} : {session.Board.Score(Teams.Second).Regions}", Length: 1500));
        }
    }

    private void OnPhaseChanged(RegionClaimSession session, RegionClaimPhase? from, RegionClaimPhase to, DateTimeOffset now)
    {
        if (to == RegionClaimPhase.Playing)
        {
            _ = RecordAsync(session);
        }

        if (from is null)
        {
            return; // opening the screen is not news
        }

        switch (to)
        {
            case RegionClaimPhase.Playing when from == RegionClaimPhase.Setup:
                sounds.Play(GameSound.Success);
                Play(new GameEffect(new OvertakeScene(session.LocalTeam), RegionClaimStrings.EffectStart, string.Format(RegionClaimStrings.EffectStartFormat, session.Settings.Regions.Count),
                    session.StartRegionId is { } start ? string.Format(RegionClaimStrings.EffectStartRegionFormat, session.NameOf(start), RegionClaimTexts.LocalTime(session.Board.StartRegionFreeAt)) : null, StaysOpen: true, Length: 1500));
                break;
            case RegionClaimPhase.Night:
                Play(new GameEffect(new NightScene(), RegionClaimStrings.EffectNight, string.Format(RegionClaimStrings.PhaseNightFormat, RegionClaimTexts.LocalTime(session.NightEndsAt(now) ?? now)),
                    RegionClaimStrings.NotifyNightSoonBody, StaysOpen: true, Length: 3200));
                break;
            case RegionClaimPhase.Over:
                _selected = null;
                Play(new GameEffect(new TerminusScene(), RegionClaimStrings.PhaseOver, RegionClaimTexts.Headline(session, now), RegionClaimStrings.NotifyEndBody, StaysOpen: true, Length: 4500));
                break;
        }
    }

    private async Task RecordAsync(RegionClaimSession session)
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
