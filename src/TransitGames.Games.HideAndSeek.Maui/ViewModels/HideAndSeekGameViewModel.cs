using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Graphics.Platform;
using NetTopologySuite.Geometries;
using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Games.HideAndSeek.Curses;
using TransitGames.Games.HideAndSeek.Elimination;
using TransitGames.Games.HideAndSeek.Maui.Effects;
using TransitGames.Games.HideAndSeek.Maui.Media;
using TransitGames.Games.HideAndSeek.Maui.Services;
using TransitGames.Games.HideAndSeek.Questions;
using TransitGames.Games.HideAndSeek.Resources;
using TransitGames.Sync;
using TransitGames.UI.Effects;
using TransitGames.UI.Media;
using TransitGames.UI.Services;
using TransitGames.UI.ViewModels;

namespace TransitGames.Games.HideAndSeek.Maui.ViewModels;

/// <summary>A radar pulse to draw on the map.</summary>
public sealed record RadarPulse(GeoPoint Center, double RadiusMeters);

/// <summary>
/// Main screen for every player and phase: setup and start, the hider's panel (zone, open questions, dice, being
/// found), the seekers' panel (menu, notebook, tasks of disruptions, reporting a find) and the host's extras. All of
/// it comes from the session state; answers, dice, new rounds, the end game and the end are also played as effects.
/// </summary>
public sealed partial class HideAndSeekGameViewModel : ObservableObject
{
    private readonly HideAndSeekController _game;
    private readonly GameMedia _media;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly ILogger<HideAndSeekGameViewModel> _logger;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private IDispatcherTimer? _timer;
    private HideAndSeekSession? _observed;
    private Seen? _seen;
    private HideAndSeekPhase? _lastPhase;
    private Geometry? _shownShade;
    private string _actionsKey = string.Empty;
    private bool _isVisible;

    public HideAndSeekGameViewModel(
        ActiveSessionViewModel header,
        HideAndSeekController game,
        GameMedia media,
        IDialogService dialogs,
        INavigationService navigation,
        ILogger<HideAndSeekGameViewModel> logger)
    {
        Header = header;
        _game = game;
        _media = media;
        _dialogs = dialogs;
        _navigation = navigation;
        _logger = logger;
    }

    /// <summary>What was already shown as an effect in a game; opening the screen is not news.</summary>
    private sealed class Seen
    {
        public required Guid SessionId { get; init; }
        public int Round { get; set; } = -1;
        public HashSet<Guid> Items { get; } = [];
        public bool Endgame { get; set; }
        public bool End { get; set; }
    }

    public ActiveSessionViewModel Header { get; }

    public HideAndSeekSession? Session => _game.Session;

    /// <summary>The animation layer of the page.</summary>
    public EffectsView? Effects { get; set; }

    /// <summary>Plays the frames of the shade on the map (set by the page).</summary>
    public Func<IReadOnlyList<Geometry>, Task>? SweepShade { get; set; }

    /// <summary>Plays a radar pulse on the map (set by the page).</summary>
    public Func<RadarPulse, Task>? PulseRadar { get; set; }

    /// <summary>Coins of the hider of this round; everybody sees them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCoins))]
    public partial int? Coins { get; set; }

    public bool HasCoins => Coins is not null;

    [ObservableProperty]
    public partial string PhaseTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PhaseDetail { get; set; } = string.Empty;

    /// <summary>The countdown that matters most now (hiding, answer, ban...).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCountdown))]
    public partial string? CountdownText { get; set; }

    [ObservableProperty]
    public partial double CountdownProgress { get; set; }

    public bool HasCountdown => CountdownText is not null;

    /// <summary>The running time chases the best run of the game.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRecord))]
    public partial string? RecordText { get; set; }

    [ObservableProperty]
    public partial double RecordProgress { get; set; }

    public bool HasRecord => RecordText is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string? NoticeText { get; set; }

    public bool HasNotice => !string.IsNullOrEmpty(NoticeText);

    [ObservableProperty]
    public partial IReadOnlyList<InfoRow> Info { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<PanelAction> Actions { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<Station> MapStations { get; set; } = [];

    [ObservableProperty]
    public partial Geometry? PossibleArea { get; set; }

    [ObservableProperty]
    public partial Geometry? HiderZone { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStationsLeft))]
    public partial string? StationsLeftText { get; set; }

    public bool HasStationsLeft => StationsLeftText is not null;

    /// <summary>Set while a disruption covers the seekers' map.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMapHidden))]
    public partial string? MapHiddenText { get; set; }

    public bool IsMapHidden => MapHiddenText is not null;

    public void OnAppearing()
    {
        _isVisible = true;
        _lastPhase = null;
        Effects?.Resume();
        Header.Activate();
        Observe(Session);
        _timer ??= Application.Current!.Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick -= OnTick;
        _timer.Tick += OnTick;
        _timer.Start();
        Refresh();
        _ = PrefetchAsync();
    }

    public void OnDisappearing()
    {
        _isVisible = false;
        Effects?.Stop();
        Header.Deactivate();
        _timer?.Stop();
        Observe(null);
    }

    private void Observe(HideAndSeekSession? session)
    {
        if (_observed is not null)
        {
            _observed.StateChanged -= OnStateChanged;
        }

        _observed = session;
        if (session is not null)
        {
            session.StateChanged += OnStateChanged;
        }
    }

    private void OnStateChanged(object? sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(Refresh);

    private void OnTick(object? sender, EventArgs e) => UpdatePanel();

    private void Refresh()
    {
        if (Session is null)
        {
            return;
        }

        Header.RefreshRole();
        UpdatePanel();
        _ = RefreshAsync();
    }

    /// <summary>News first, then the map: the shade moves when the board with the answer has closed.</summary>
    private async Task RefreshAsync()
    {
        await _refreshLock.WaitAsync();
        try
        {
            await _game.WatchHiderAsync();
            if (_isVisible && Session is { } session)
            {
                if (session.IsSeeker)
                {
                    // For a whole country this takes a few seconds: it runs while the answer is being shown.
                    _ = _game.ComputeAsync();
                }

                var pulses = await AnnounceAsync(session);
                await UpdateMapAsync(session, pulses);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Refreshing the game screen failed");
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private async Task PrefetchAsync()
    {
        try
        {
            await _game.PrefetchAsync();
        }
        catch (Exception ex)
        {
            _logger.LogInformation(ex, "Loading places in advance failed");
        }
    }

    // ---- Panel -----------------------------------------------------------------------------------------------

    private void UpdatePanel()
    {
        if (Session is not { } session)
        {
            return;
        }

        var now = _game.Now;
        var phase = session.Phase(now);
        var isPlaying = phase is HideAndSeekPhase.Hiding or HideAndSeekPhase.Seeking or HideAndSeekPhase.Relocating;
        (PhaseTitle, PhaseDetail) = PhaseTexts(session, phase, now);
        Coins = isPlaying && !session.IsExpert ? session.Coins(session.CurrentRound!.Index) : null;
        UpdateCountdown(session, phase, now);
        UpdateRecord(session, phase, now);
        MapHiddenText = session.IsSeeker && session.ActiveCurses(now).FirstOrDefault(c => c.Curse.Effect == CurseEffect.NoMap) is { } blackout
            ? string.Format(HideAndSeekStrings.MapHiddenFormat, blackout.Curse.LocalizedTitle, HideAndSeekTexts.Countdown(blackout.Until!.Value - now))
            : null;

        if (_lastPhase is { } last && last != phase)
        {
            if (phase == HideAndSeekPhase.NightBreak && session.Settings.Clock.At(now) is { } night)
            {
                _ = PlayAsync(new GameEffect(new NightScene(), HideAndSeekStrings.NotifyNightStartTitle,
                    string.Format(HideAndSeekStrings.NotifyNightStartFormat, HideAndSeekTexts.LocalTime(night.End)), StaysOpen: true, Length: 3200));
            }

            // The clock has moved on without a message: zone, map and end screen depend on it.
            _ = RefreshAsync();
        }

        _lastPhase = phase;
        NoticeText = Notice(session, phase, now);
        var info = BuildInfo(session, phase, now);
        if (!info.SequenceEqual(Info))
        {
            Info = info;
        }

        // Buttons are rebuilt only when what they offer changes (not every second). Leaving is in the same grid, so that
        // the map keeps as much of the screen as possible.
        var actions = BuildActions(session, phase, now);
        actions.Add(new(HideAndSeekStrings.ButtonLeave, Header.LeaveCommand));
        if (phase == HideAndSeekPhase.GameOver || phase == HideAndSeekPhase.Setup && (session.IsHost || _game.Peers.Count(p => p.IsConnected) <= 1))
        {
            // "End game" closes the game on every phone. While it is played only the host may end it, and with a result.
            // A guest left alone in a game that never started can get rid of it.
            actions.Add(new(HideAndSeekStrings.ButtonFinish, Header.FinishCommand));
        }

        var key = string.Join('|', actions.Select(a => $"{a.Text}:{a.IsPrimary}:{a.IsEnabled}"));
        if (key != _actionsKey)
        {
            _actionsKey = key;
            Actions = actions;
        }
    }

    private (string Title, string Detail) PhaseTexts(HideAndSeekSession session, HideAndSeekPhase phase, DateTimeOffset now)
    {
        var left = session.GameEndsAt is { } end ? string.Format(HideAndSeekStrings.GameLeftFormat, HideAndSeekTexts.Minutes(end - now)) : string.Empty;
        var hider = session.Hider?.Name ?? string.Empty;
        return phase switch
        {
            HideAndSeekPhase.Setup => (HideAndSeekStrings.PhaseSetup, session.IsHost ? HideAndSeekStrings.SetupHost : HideAndSeekStrings.SetupGuest),
            HideAndSeekPhase.GameOver => (HideAndSeekStrings.PhaseGameOver, HideAndSeekTexts.Headline(session, now)),
            HideAndSeekPhase.NightBreak => (
                HideAndSeekStrings.NotifyNightStartTitle,
                string.Format(HideAndSeekStrings.NotifyNightStartFormat, HideAndSeekTexts.LocalTime(session.Settings.Clock.At(now)?.End ?? now))),
            _ when !session.IsLocalPlayerInGame => (string.Format(HideAndSeekStrings.PhaseSeekFormat, hider), HideAndSeekStrings.SetupNotInGame),
            HideAndSeekPhase.Hiding => session.IsHider
                ? (HideAndSeekStrings.PhaseHideNow, HideAndSeekStrings.PhaseHideNowDetail)
                : (string.Format(HideAndSeekStrings.PhaseHidesFormat, hider), left),
            HideAndSeekPhase.Relocating => session.IsHider
                ? (HideAndSeekStrings.PhaseMoveNow, HideAndSeekStrings.PhaseHideNowDetail)
                : (string.Format(HideAndSeekStrings.PhaseMovesFormat, hider), HideAndSeekStrings.PhaseMovesDetail),
            _ => (
                session.IsHider ? HideAndSeekStrings.PhaseHidden : string.Format(HideAndSeekStrings.PhaseSeekFormat, hider),
                string.Format(HideAndSeekStrings.HiddenForFormat, HideAndSeekTexts.Duration(session.HiddenFor(session.CurrentRound!, now)), left)),
        };
    }

    private void UpdateCountdown(HideAndSeekSession session, HideAndSeekPhase phase, DateTimeOffset now)
    {
        var settings = session.Settings;
        (string Text, DateTimeOffset End, TimeSpan Whole)? shown = null;
        switch (phase)
        {
            case HideAndSeekPhase.Hiding:
                shown = (HideAndSeekStrings.CountdownHiding, session.HidingEndsAt(session.CurrentRound!), settings.HidingTime);
                break;
            case HideAndSeekPhase.Relocating when session.RelocationEndsAt(now) is { } moved:
                shown = (HideAndSeekStrings.CountdownMoving, moved, settings.RelocationTime);
                break;
            case HideAndSeekPhase.Seeking when session.MostUrgentQuestion is { } open:
                var deadline = session.AnswerDeadline(open);
                shown = deadline > now ? (HideAndSeekStrings.CountdownAnswer, deadline, deadline - open.AskedAt) : null;
                if (shown is null)
                {
                    // Overdue: the hider's clock stands still.
                    CountdownText = session.IsHider ? HideAndSeekStrings.AnswerLateHider : HideAndSeekStrings.AnswerLateSeeker;
                    CountdownProgress = 0;
                    return;
                }

                break;
            case HideAndSeekPhase.Seeking when session.ActiveCurses(now).Where(c => c.Curse.Effect == CurseEffect.NoQuestions).MaxBy(c => c.Until) is { Until: { } until } ban:
                shown = (ban.Curse.LocalizedTitle, until, settings.CurseTime(ban.Curse));
                break;
        }

        CountdownText = shown is { } s ? $"{s.Text} · {HideAndSeekTexts.Countdown(s.End - now)}" : null;
        CountdownProgress = shown is { } c && c.Whole > TimeSpan.Zero ? Math.Clamp((c.End - now) / c.Whole, 0, 1) : 0;
    }

    private void UpdateRecord(HideAndSeekSession session, HideAndSeekPhase phase, DateTimeOffset now)
    {
        RecordText = null;
        if (phase != HideAndSeekPhase.Seeking || session.Runs(now) is not { Count: > 1 } runs
            || runs.FirstOrDefault(r => !r.IsRunning) is not { Time: { Ticks: > 0 } } best)
        {
            return;
        }

        // The hider knows their bonuses, the seekers do not.
        var time = session.HiddenFor(session.CurrentRound!, now) + (session.IsHider ? session.BonusOf(session.CurrentRound!) : TimeSpan.Zero);
        RecordProgress = Math.Min(1, time / best.Time);
        RecordText = time > best.Time
            ? string.Format(HideAndSeekStrings.RecordBeatenFormat, HideAndSeekTexts.Duration(time - best.Time))
            : string.Format(HideAndSeekStrings.RecordFormat, best.Hider.Name, HideAndSeekTexts.Duration(best.Time), HideAndSeekTexts.Duration(best.Time - time));
    }

    private string? Notice(HideAndSeekSession session, HideAndSeekPhase phase, DateTimeOffset now)
    {
        if (phase == HideAndSeekPhase.Setup)
        {
            return session.IsHost && _game.Peers.Count < 2 ? HideAndSeekStrings.NoticeWaitingForPlayers : null;
        }

        if (phase == HideAndSeekPhase.Seeking && (session.IsHider || session.IsHost) && session.PendingFindReports is [.., var report])
        {
            return string.Format(session.IsHider ? HideAndSeekStrings.NoticeFindFormat : HideAndSeekStrings.NoticeFindHostFormat, session.NameOf(report.SeekerId));
        }

        if (session.IsHider && phase == HideAndSeekPhase.Seeking)
        {
            return session.OpenDraw is { } draw ? string.Format(HideAndSeekStrings.HandChooseFormat, draw.Keep, draw.Cards.Count)
                : session.Local.EndgameAt is not null ? HideAndSeekStrings.NoticeEndgame
                : session.Local.ZoneCenter is null ? HideAndSeekStrings.NoticeNoZone
                : _game.LastLocation is { } here && !session.IsInZone(here) ? HideAndSeekStrings.NoticeOutsideZone
                : null;
        }

        return session.IsHost && session.DecidedWinner(now) is { } winner && phase != HideAndSeekPhase.GameOver
            ? string.Format(HideAndSeekStrings.NoticeDecidedFormat, winner.Name)
            : null;
    }

    private List<InfoRow> BuildInfo(HideAndSeekSession session, HideAndSeekPhase phase, DateTimeOffset now)
    {
        if (phase == HideAndSeekPhase.Setup)
        {
            return [.. _game.Peers.Select(p => new InfoRow(p.IsConnected ? "🟢" : "⚪", p.Name, p.DeviceId == session.LocalPlayerId ? HideAndSeekStrings.You : string.Empty))];
        }

        var rows = new List<InfoRow>();
        if (phase is HideAndSeekPhase.GameOver or HideAndSeekPhase.NightBreak)
        {
            return rows;
        }

        if (session.IsHider)
        {
            var radius = HideAndSeekTexts.Distance(session.Settings.ZoneRadiusMeters);
            rows.Add(session.Local.ZoneCenter is { } center
                ? new InfoRow("⭕", string.Format(HideAndSeekStrings.InfoZoneFormat, radius, session.Local.ZoneStation), _game.LastLocation is { } here
                    ? string.Format(HideAndSeekStrings.InfoZoneDistanceFormat, HideAndSeekTexts.Distance(here.DistanceTo(center)))
                    : string.Empty)
                : new InfoRow("⭕", string.Format(HideAndSeekStrings.InfoZoneLaterFormat, radius), _game.LastLocation is { } spot && session.StationInZone(spot) is { } station
                    ? string.Format(HideAndSeekStrings.InfoZoneStationFormat, station.Name)
                    : HideAndSeekStrings.InfoZoneNoStation));
        }

        if (session.IsExpert)
        {
            rows.Add(session.IsHider
                ? new InfoRow("🧳", string.Format(HideAndSeekStrings.HandFormat, session.Hand.Count, session.HandLimit, HandViewModel.BonusText(session)), string.Empty)
                : new InfoRow("🧳", string.Format(HideAndSeekStrings.InfoHiderCardsFormat, session.Hand.Count), string.Empty));
        }

        if (session.Thermometer is { } run && session.Settings.Menu.Find(run.QuestionId) is { } thermometer)
        {
            var left = session.IsSeeker && _game.LastLocation is { } spot ? session.ThermometerLeft(run, spot) : (double?)null;
            rows.Add(new InfoRow("🌡️", HideAndSeekTexts.Question(thermometer, session.Settings), left switch
            {
                null => HideAndSeekStrings.ThermometerRunning,
                <= 0 => HideAndSeekStrings.ThermometerReady,
                _ => string.Format(HideAndSeekStrings.ThermometerLeftFormat, HideAndSeekTexts.Distance(left.Value)),
            }));
        }

        foreach (var open in session.Questions.Where(q => !q.IsAnswered))
        {
            if (session.MenuOf(open) is { } question)
            {
                rows.Add(new InfoRow("❓", HideAndSeekTexts.Question(question, open.Spec), HideAndSeekStrings.AnswerPending));
            }
        }

        foreach (var active in session.ActiveCurses(now).Where(c => c.Curse.Effect != CurseEffect.Relocate))
        {
            var until = active.Until is { } end && !active.Curse.IsTask ? $"\n{HideAndSeekTexts.Countdown(end - now)}"
                : session.RetryAt(active.Roll, now) is { } retry ? $"\n{string.Format(HideAndSeekStrings.RetryInFormat, HideAndSeekTexts.Countdown(retry - now))}"
                : string.Empty;
            rows.Add(new InfoRow("⚠️", active.Curse.LocalizedTitle, active.Curse.LocalizedText(session.Settings, active.Roll.Number) + until));
        }

        rows.Add(new InfoRow("⏭️", string.Format(HideAndSeekStrings.InfoNextHiderFormat, session.NameOf(session.NextHiderId)), string.Empty));
        return rows;
    }

    private List<PanelAction> BuildActions(HideAndSeekSession session, HideAndSeekPhase phase, DateTimeOffset now)
    {
        var actions = new List<PanelAction>();
        var open = session.Questions.Count(q => !q.IsAnswered);
        if (phase == HideAndSeekPhase.Setup)
        {
            if (session.IsHost)
            {
                actions.Add(new(HideAndSeekStrings.ActionStart, StartGameCommand, IsPrimary: true, IsEnabled: _game.Peers.Count >= 2));
            }

            actions.Add(session.IsExpert ? new(HideAndSeekStrings.ActionDeck, HandCommand) : new(HideAndSeekStrings.ActionTable, DiceCommand));
            return actions;
        }

        if (session.CanChooseZone(now))
        {
            actions.Add(new(HideAndSeekStrings.ActionSetZone, SetZoneCommand, IsPrimary: session.Local.ZoneCenter is null));
        }

        if (phase == HideAndSeekPhase.Seeking && session.IsHider)
        {
            if (open > 0)
            {
                actions.Add(new(string.Format(HideAndSeekStrings.ActionAnswerFormat, open), AnswerCommand, IsPrimary: true));
            }

            actions.Add(new(HideAndSeekStrings.ActionFoundMe, ConfirmFindCommand, IsPrimary: session.PendingFindReports.Count > 0));
        }

        if (session.IsSeeker && phase == HideAndSeekPhase.Seeking)
        {
            actions.Add(new(HideAndSeekStrings.ActionAsk, MenuCommand, IsPrimary: true));
            if (session.Thermometer is { } run && _game.LastLocation is { } here && session.ThermometerLeft(run, here) <= 0)
            {
                actions.Add(new(HideAndSeekStrings.ActionThermometer, EndThermometerCommand, IsPrimary: true));
            }

            if (session.ActiveCurses(now).Any(c => c.Curse.IsTask))
            {
                actions.Add(new(HideAndSeekStrings.ActionTask, ShowTaskCommand));
            }

            actions.Add(new(HideAndSeekStrings.ActionFoundThem, ReportFindCommand));
            if (session.IsHost && session.PendingFindReports.Count > 0)
            {
                actions.Add(new(HideAndSeekStrings.ActionForceFind, ConfirmFindCommand));
            }
        }

        actions.Add(session.IsExpert
            ? new(session.IsHider ? string.Format(HideAndSeekStrings.ActionHandFormat, session.Hand.Count) : HideAndSeekStrings.ActionDeck, HandCommand, IsPrimary: session.IsHider && session.OpenDraw is not null)
            : new(session.IsHider ? HideAndSeekStrings.ActionDice : HideAndSeekStrings.ActionTable, DiceCommand));
        actions.Add(new(HideAndSeekStrings.ActionNotebook, NotebookCommand));
        actions.Add(new(HideAndSeekStrings.ActionResults, ResultsCommand, IsPrimary: phase == HideAndSeekPhase.GameOver));
        if (session.IsHost && phase != HideAndSeekPhase.GameOver)
        {
            actions.Add(new(HideAndSeekStrings.ActionEndGame, EndGameCommand, IsPrimary: session.DecidedWinner(now) is not null));
        }

        return actions;
    }

    // ---- Map -------------------------------------------------------------------------------------------------

    private async Task UpdateMapAsync(HideAndSeekSession session, IReadOnlyList<RadarPulse> pulses)
    {
        HiderZone = session.IsHider && session.Local.ZoneCenter is { } center ? _game.Circle(center, session.Settings.ZoneRadiusMeters) : null;
        if (session.CurrentRound is null || !session.IsSeeker || session.Phase(_game.Now) is HideAndSeekPhase.GameOver)
        {
            // The hider and the players before the start see the plain map.
            MapStations = session.Settings.Stations;
            StationsLeftText = null;
            PossibleArea = null;
            await ShadeAsync(null);
            return;
        }

        if (await _game.ComputeAsync() is not { } result)
        {
            return;
        }

        foreach (var pulse in pulses)
        {
            await (PulseRadar?.Invoke(pulse) ?? Task.CompletedTask);
        }

        await ShadeAsync(result);
        MapStations = [.. result.Stations.Select(s => s.IsPossible ? s.Station : s.Station with { IsEnabled = false })];
        PossibleArea = result.RemainingStations < result.TotalStations ? result.PossibleWgs84 : null;
        StationsLeftText = string.Format(HideAndSeekStrings.StationsLeftFormat, result.RemainingStations, result.TotalStations);
    }

    private async Task ShadeAsync(EliminationResult? result)
    {
        var before = _shownShade;
        // Before the first answer the whole area is possible except for places far from any station: no shade.
        var after = result is { } r && r.RemainingStations < r.TotalStations ? r.EliminatedWgs84 : null;
        if (ReferenceEquals(before, after) || SweepShade is not { } sweep)
        {
            return;
        }

        _shownShade = after;
        await sweep(after is null ? []
            : _isVisible ? await Task.Run(() => ShadeSweep.Between(before ?? after.Factory.CreatePolygon(), after))
            : [after]);
    }

    [RelayCommand]
    private async Task StationTappedAsync(Station station)
    {
        if (Session is not { IsSeeker: true } session || session.Settings.Stations.FirstOrDefault(s => s.Id == station.Id) is not { } known)
        {
            return;
        }

        var isStruck = session.Local.StruckStations.Contains(known.Id);
        if (await _dialogs.ConfirmAsync(known.Name, isStruck ? HideAndSeekStrings.StationRestoreQuestion : HideAndSeekStrings.StationStrikeQuestion))
        {
            session.ToggleStation(known.Id);
        }
    }

    // ---- News ------------------------------------------------------------------------------------------------

    private async Task PlayAsync(GameEffect effect)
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
            _logger.LogWarning(ex, "Playing an effect failed");
        }
    }

    /// <summary>Shows what happened since the last time, oldest first.</summary>
    /// <returns>Radar answers to draw on the map afterwards.</returns>
    private async Task<IReadOnlyList<RadarPulse>> AnnounceAsync(HideAndSeekSession session)
    {
        var now = _game.Now;
        var isOver = session.Phase(now) == HideAndSeekPhase.GameOver;
        if (_seen?.SessionId != session.Id)
        {
            _seen = new Seen { SessionId = session.Id, Round = session.CurrentRound?.Index ?? -1, Endgame = session.Local.EndgameAt is not null, End = isOver };
            _seen.Items.UnionWith(session.Questions.Where(q => q.IsAnswered).Select(q => q.Id).Concat(session.Rolls.Select(r => r.Id)).Concat(session.CurrentRound?.Draws.Select(d => d.Id) ?? []));
            return [];
        }

        var seen = _seen;
        if (session.CurrentRound is not { } round)
        {
            return [];
        }

        if (seen.Round != round.Index)
        {
            seen.Round = round.Index;
            seen.Endgame = false;
            if (!isOver)
            {
                await PlayAsync(RoundEffect(session, round));
            }
        }

        var pulses = new List<RadarPulse>();
        var news = session.Rolls.Where(r => r.Round == round.Index && !seen.Items.Contains(r.Id)).Select(r => (r.At, Show: new Func<Task>(() => ShowRollAsync(session, r)), r.Id))
            .Concat(session.Questions.Where(q => q.IsAnswered && !seen.Items.Contains(q.Id)).Select(q => (At: q.AnsweredAt!.Value, Show: new Func<Task>(() => ShowAnswerAsync(session, q)), q.Id)))
            .OrderBy(n => n.At)
            .ToList();
        seen.Items.UnionWith(news.Select(n => n.Id));
        if (!isOver)
        {
            foreach (var item in news.TakeLast(3)) // after a long absence the rest is in the notebook
            {
                await item.Show();
            }

            pulses.AddRange(session.Questions
                .Where(q => news.Any(n => n.Id == q.Id) && q.Answer?.IsWithdrawn != true && q.Spec is { Seekers: not null, RadiusMeters: not null, From: null })
                .Select(q => new RadarPulse(q.Spec.Seekers!.Value, q.Spec.RadiusMeters!.Value)));
        }

        if (session.Local.EndgameAt is not null && !seen.Endgame)
        {
            seen.Endgame = true;
            await PlayAsync(new GameEffect(new LightsOutScene(), HideAndSeekStrings.EventEndgame, HideAndSeekStrings.NoticeEndgame, HideAndSeekStrings.EndgameDetail, StaysOpen: true, Length: 3200));
        }

        if (session.IsHider && !isOver && session.OpenDraw is { } draw && seen.Items.Add(draw.Id))
        {
            await PlayAsync(new GameEffect(
                new LuggageScene([.. draw.Cards.Select(c => (Held: c, Card: session.Settings.Deck.Find(c.CardId))).Where(x => x.Card is not null)
                    .Select(x => (CardLook.SignOf(x.Card!, x.Held), CardLook.ColorOf(x.Card!)))]),
                HideAndSeekStrings.EffectNewCards,
                Detail: string.Format(HideAndSeekStrings.HandChooseFormat, draw.Keep, draw.Cards.Count),
                Length: 2400));
            if (_isVisible)
            {
                await HandAsync();
            }
        }

        if (isOver && !seen.End)
        {
            seen.End = true;
            var best = session.Runs(now).FirstOrDefault(r => r.Time > TimeSpan.Zero);
            await PlayAsync(new GameEffect(
                new TerminusScene(),
                best is null ? HideAndSeekStrings.PhaseGameOver : HideAndSeekStrings.EffectWinner,
                best?.Hider.Name,
                HideAndSeekTexts.Headline(session, now),
                StaysOpen: true,
                Length: 4500));
        }

        return pulses;
    }

    private GameEffect RoundEffect(HideAndSeekSession session, HidingRound round)
    {
        var found = round.Index > 0 && session.Rounds[round.Index - 1] is { } last
            ? string.Format(HideAndSeekStrings.EventFoundFormat, session.NameOf(last.HiderId), HideAndSeekTexts.Duration(session.ScoreOf(last, _game.Now)))
                + (session.IsExpert ? "\n" + string.Format(HideAndSeekStrings.ResultsBonusFormat, HideAndSeekTexts.Minutes(session.BonusOf(last))) : string.Empty) + "\n\n"
            : string.Empty;
        var hiding = HideAndSeekTexts.Minutes(session.Settings.HidingTime);
        return new GameEffect(
            new TurntableScene(),
            string.Format(HideAndSeekStrings.EffectRoundFormat, round.Index + 1),
            session.IsHider ? HideAndSeekStrings.EffectYouHide : string.Format(HideAndSeekStrings.PhaseHidesFormat, session.NameOf(round.HiderId)),
            found + string.Format(session.IsHider ? HideAndSeekStrings.EffectYouHideFormat : HideAndSeekStrings.EffectTheyHideFormat, hiding),
            StaysOpen: true,
            Length: 2800);
    }

    private async Task ShowAnswerAsync(HideAndSeekSession session, AskedQuestion asked)
    {
        if (session.IsHider || session.MenuOf(asked) is not { } question || asked.Answer is not { } answer)
        {
            return;
        }

        var title = HideAndSeekTexts.Answer(question, answer);
        var text = HideAndSeekTexts.Question(question, asked.Spec);
        if (question.Input == AnswerInput.Photo && answer.Media is { } media)
        {
            try
            {
                await using var file = File.OpenRead(await _media.GetFileAsync(media));
                using var photo = PlatformImage.FromStream(file);
                await PlayAsync(new GameEffect(new LockerScene(photo), HideAndSeekStrings.NotifyAnswerTitle, Detail: text, StaysOpen: true, Length: 1800));
                return;
            }
            catch (Exception ex) when (ex is OnlineException or IOException)
            {
                _logger.LogInformation(ex, "The photo is not here yet"); // it can be opened from the notebook later
            }
        }

        await PlayAsync(new GameEffect(new FlapBoardScene(title), title, Detail: text, StaysOpen: true, Length: 1700));
    }

    private async Task ShowRollAsync(HideAndSeekSession session, CurseRoll roll)
    {
        var curse = session.CurseOf(roll);
        if (roll.Dice.Count == 0)
        {
            if (session.IsSeeker)
            {
                await ShowCurseAsync(session, roll);
            }
            else
            {
                await PlayAsync(new GameEffect(new PunchScene(EffectColors.Disruption), curse.LocalizedTitle, HideAndSeekStrings.EffectCardSent, Length: 1500));
            }

            return;
        }

        await PlayAsync(new GameEffect(
            new DiceScene(roll.Dice, session.Settings.Curses.Curses[^1].Sum),
            string.Format(HideAndSeekStrings.EffectSumFormat, roll.Dice.Sum()),
            curse.LocalizedTitle,
            session.IsHider ? curse.LocalizedText(session.Settings) : null,
            StaysOpen: session.IsHider,
            Length: 2600));
        if (session.IsSeeker)
        {
            await ShowCurseAsync(session, roll);
        }
    }

    /// <summary>The disruption as a card; a task can be reported as done or failed right there.</summary>
    private async Task ShowCurseAsync(HideAndSeekSession session, CurseRoll roll)
    {
        if (!_isVisible || Effects is not { } effects)
        {
            return;
        }

        var curse = session.CurseOf(roll);
        var isOpenTask = curse.IsTask && roll.DoneAt is null;
        var retry = session.RetryAt(roll, _game.Now);
        var canFail = isOpenTask && curse.RetryMinutes > 0;
        var decision = await effects.ShowCardAsync(new CardTicket(
            HideAndSeekStrings.CardDisruption,
            IsDisruption: true,
            DoubledText: null,
            curse.LocalizedTitle,
            curse.LocalizedText(session.Settings, roll.Number),
            CurseTerms(curse),
            retry is { } at ? string.Format(HideAndSeekStrings.RetryInFormat, HideAndSeekTexts.Countdown(at - _game.Now)) : roll.Dice.Count == 0 ? HideAndSeekStrings.CardFromHider : string.Format(HideAndSeekStrings.EffectSumFormat, roll.Dice.Sum()),
            isOpenTask ? HideAndSeekStrings.CardDone : HideAndSeekStrings.CardUnderstood,
            canFail ? HideAndSeekStrings.CardFailed : null,
            canFail ? string.Format(HideAndSeekStrings.CardFailedFormat, curse.RetryMinutes) : null,
            CanRefuse: retry is null));
        if (isOpenTask && decision != CardDecision.Later)
        {
            if (decision == CardDecision.Done && session.RetryAt(roll, _game.Now) is { } wait)
            {
                await _dialogs.AlertAsync(curse.LocalizedTitle, string.Format(HideAndSeekStrings.RetryInFormat, HideAndSeekTexts.Countdown(wait - _game.Now)));
                return;
            }

            var stops = 0;
            if (curse.Effect == CurseEffect.CardPerStop && decision == CardDecision.Done)
            {
                var counts = Enumerable.Range(0, curse.MaxNumber + 1).Select(n => n == curse.MaxNumber ? $"{n}+" : $"{n}").ToList();
                if (await _dialogs.ChooseAsync(HideAndSeekStrings.StopsQuestion, counts) is not { } count)
                {
                    return;
                }

                stops = counts.IndexOf(count);
            }

            await _game.ReportTaskAsync(roll, decision == CardDecision.Done, stops);
        }
    }

    private static string CurseTerms(CurseDefinition curse) => curse.Effect switch
    {
        CurseEffect.TaskBeforeQuestion => HideAndSeekStrings.TermsTask,
        CurseEffect.Duty or CurseEffect.HonourTime or CurseEffect.CardPerStop => HideAndSeekStrings.TermsHonour,
        _ => HideAndSeekStrings.TermsApp,
    };

    // ---- Commands --------------------------------------------------------------------------------------------

    [RelayCommand]
    private async Task StartGameAsync()
    {
        var names = string.Join(", ", _game.Peers.Select(p => p.Name));
        if (await _dialogs.ConfirmAsync(HideAndSeekStrings.ActionStart, string.Format(HideAndSeekStrings.StartConfirmFormat, names)) && !await _game.StartGameAsync())
        {
            await _dialogs.AlertAsync(HideAndSeekStrings.ActionStart, HideAndSeekStrings.NoticeWaitingForPlayers);
        }
    }

    [RelayCommand]
    private async Task SetZoneAsync()
    {
        if (Session is not { } session
            || !await _dialogs.ConfirmAsync(HideAndSeekStrings.ActionSetZone, string.Format(HideAndSeekStrings.SetZoneConfirmFormat, HideAndSeekTexts.Distance(session.Settings.ZoneRadiusMeters))))
        {
            return;
        }

        var ok = await _game.SetZoneHereAsync();
        await _dialogs.AlertAsync(HideAndSeekStrings.ActionSetZone, ok ? string.Format(HideAndSeekStrings.SetZoneDoneFormat, session.Local.ZoneStation) : HideAndSeekStrings.NoLocation);
    }

    [RelayCommand]
    private Task MenuAsync() => _navigation.GoToAsync(HideAndSeekUiModule.MenuRoute);

    [RelayCommand]
    private Task AnswerAsync() => _navigation.GoToAsync(HideAndSeekUiModule.AnswerRoute);

    [RelayCommand]
    private Task DiceAsync() => _navigation.GoToAsync(HideAndSeekUiModule.DiceRoute);

    [RelayCommand]
    private Task HandAsync() => _navigation.GoToAsync(HideAndSeekUiModule.HandRoute);

    /// <summary>The seekers have come far enough: now the question itself.</summary>
    [RelayCommand]
    private async Task EndThermometerAsync()
    {
        if (Session is { Thermometer: { } run } session && session.Settings.Menu.Find(run.QuestionId) is { } question
            && await _dialogs.ConfirmAsync(HideAndSeekTexts.Question(question, session.Settings), string.Format(HideAndSeekStrings.AskConfirmCardsFormat, HideAndSeekTexts.Reward(question.Category), HideAndSeekTexts.Minutes(session.Settings.AnswerTime)), HideAndSeekStrings.ActionAsk, HideAndSeekStrings.Cancel))
        {
            await _game.AskAsync(question, null);
        }
    }

    [RelayCommand]
    private Task NotebookAsync() => _navigation.GoToAsync(HideAndSeekUiModule.NotebookRoute);

    [RelayCommand]
    private Task ResultsAsync() => _navigation.GoToAsync(HideAndSeekUiModule.ResultsRoute);

    [RelayCommand]
    private async Task ShowTaskAsync()
    {
        if (Session is { } session && session.ActiveCurses(_game.Now).FirstOrDefault(c => c.Curse.IsTask) is { } task)
        {
            await ShowCurseAsync(session, task.Roll);
        }
    }

    [RelayCommand]
    private async Task ReportFindAsync()
    {
        if (Session is { } session && await _dialogs.ConfirmAsync(HideAndSeekStrings.ActionFoundThem, string.Format(HideAndSeekStrings.FindConfirmFormat, session.Hider?.Name)))
        {
            await _game.ReportFindAsync();
        }
    }

    [RelayCommand]
    private async Task ConfirmFindAsync()
    {
        if (Session is { } session
            && await _dialogs.ConfirmAsync(HideAndSeekStrings.FoundTitle, session.IsHider ? HideAndSeekStrings.FoundConfirm : HideAndSeekStrings.ForceFindConfirm))
        {
            await _game.ConfirmFindAsync();
        }
    }

    [RelayCommand]
    private async Task EndGameAsync()
    {
        if (await _dialogs.ConfirmAsync(HideAndSeekStrings.ActionEndGame, HideAndSeekStrings.EndGameConfirm))
        {
            await _game.EndGameAsync();
        }
    }
}
