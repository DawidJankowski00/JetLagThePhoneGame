using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TransitGames.Core.Geography;
using TransitGames.Games.Tag.Cards;
using TransitGames.Games.Tag.Destinations;
using TransitGames.Games.Tag.Maui.Services;
using TransitGames.Games.Tag.PowerUps;
using TransitGames.Games.Tag.Resources;
using TransitGames.UI.Effects;
using TransitGames.UI.Maps;
using TransitGames.UI.Services;
using TransitGames.UI.ViewModels;

namespace TransitGames.Games.Tag.Maui.ViewModels;

/// <summary>A line of the info panel (coins, ride, challenge, curse, player...).</summary>
public sealed record InfoRow(string Icon, string Title, string Detail);

/// <summary>A button of the action panel; the set depends on the role and the phase.</summary>
public sealed record TagAction(string Text, ICommand Command, bool IsPrimary = false, bool IsEnabled = true)
{
    public bool IsSecondary => !IsPrimary;
}

/// <summary>A line of the map legend: whose destination and win zone has this colour.</summary>
public sealed record LegendRow(string ColorKey, string Text, bool IsRunner);

/// <summary>A win zone to draw in the colour of its player.</summary>
public sealed record ZoneShape(string ColorKey, NetTopologySuite.Geometries.Geometry Wgs84);

/// <summary>
/// Main Tag screen for every player and phase: setup (players, destinations, start point, start), the runner's panel
/// (coins, kiosk, cards, disruptions, catch, arrival), the chasers' panel (head start lock, catch request) and the
/// host's extras (forced catch, coin correction, settling the end). Everything comes from the session state; the big
/// moments are also played as effects.
/// </summary>
public sealed partial class TagGameViewModel : ObservableObject
{
    private readonly TagController _game;
    private readonly TrackingCoordinator _tracking;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly ILogger<TagGameViewModel> _logger;
    private IDispatcherTimer? _timer;
    private TagSession? _observed;
    private string _actionsKey = string.Empty;
    private (Guid SessionId, int Turn)? _announcedTurn;
    private bool _announcedEnd;
    private TagPhase? _lastPhase;
    private bool _isVisible;
    private Guid? _zonesOf;

    public TagGameViewModel(
        ActiveSessionViewModel header,
        TagController game,
        TrackingCoordinator tracking,
        IDialogService dialogs,
        INavigationService navigation,
        ILogger<TagGameViewModel> logger)
    {
        Header = header;
        _game = game;
        _tracking = tracking;
        _dialogs = dialogs;
        _navigation = navigation;
        _logger = logger;
    }

    public ActiveSessionViewModel Header { get; }

    public TagSession? Session => _game.Session;

    /// <summary>The animation layer of the page.</summary>
    public EffectsView? Effects { get; set; }

    /// <summary>The local player's coins (null before the start).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCoins))]
    public partial int? Coins { get; set; }

    public bool HasCoins => Coins is not null;

    /// <summary>What the runner is saving for, with <see cref="GoalProgress"/> from 0 to 1.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGoal))]
    public partial string? GoalText { get; set; }

    [ObservableProperty]
    public partial double GoalProgress { get; set; }

    public bool HasGoal => GoalText is not null;

    /// <summary>The countdown that matters most now (veto, red light, tunnel, head start).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCountdown))]
    public partial string? CountdownText { get; set; }

    [ObservableProperty]
    public partial double CountdownProgress { get; set; }

    public bool HasCountdown => CountdownText is not null;

    [ObservableProperty]
    public partial string PhaseTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PhaseDetail { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string? NoticeText { get; set; }

    public bool HasNotice => !string.IsNullOrEmpty(NoticeText);

    [ObservableProperty]
    public partial IReadOnlyList<InfoRow> Info { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<TagAction> Actions { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<MapMarker> Markers { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<ZoneShape> Zones { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLegend))]
    public partial IReadOnlyList<LegendRow> Legend { get; set; } = [];

    public bool HasLegend => Legend.Count > 0;

    public void OnAppearing()
    {
        _isVisible = true;
        _lastPhase = null;
        Effects?.Resume();
        Header.Activate();
        Observe(Session);
        _game.DestinationInReach -= OnDestinationInReach;
        _game.DestinationInReach += OnDestinationInReach;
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
        _game.DestinationInReach -= OnDestinationInReach;
        Observe(null);
    }

    private void Observe(TagSession? session)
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

    private void OnTick(object? sender, EventArgs e)
    {
        UpdatePanel();
        if (Session is { } session && session.Phase(_game.Now) == TagPhase.TimeUp && session.IsLocalRunner)
        {
            _ = _game.SettleTimeUpAsync();
        }
    }

    private void Refresh()
    {
        if (Session is not { } session)
        {
            return;
        }

        Header.RefreshRole();
        UpdatePanel();
        UpdateMap(session);
        _ = AnnounceAsync(session);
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
        (PhaseTitle, PhaseDetail) = PhaseTexts(session, phase, now);
        UpdateCoins(session);
        UpdateCountdown(session, phase, now);
        if (_lastPhase is { } last && last != phase && phase == TagPhase.NightBreak && session.NightBreakEndsAt(now) is { } morning)
        {
            Play(new GameEffect(new NightScene(), TagStrings.EffectNightTitle, string.Format(TagStrings.EffectNightFormat, TagTexts.LocalTime(morning)),
                TagStrings.EffectNightDetail, StaysOpen: true, Length: 3200));
        }

        _lastPhase = phase;
        NoticeText = Notice(session, phase, now);

        var info = BuildInfo(session, phase, now);
        if (!info.SequenceEqual(Info))
        {
            Info = info;
        }

        // Buttons are rebuilt only when what they offer changes (not every second).
        var key = ActionsKey(session, phase, now);
        if (key != _actionsKey)
        {
            _actionsKey = key;
            Actions = BuildActions(session, phase, now);
        }
    }

    private (string Title, string Detail) PhaseTexts(TagSession session, TagPhase phase, DateTimeOffset now)
    {
        var turn = session.CurrentTurn;
        var left = session.GameEndsAt is { } end ? TagTexts.Duration(end - now) : string.Empty;
        return phase switch
        {
            TagPhase.Setup => (TagStrings.PhaseSetup, SetupDetail(session)),
            TagPhase.NightBreak => (
                TagStrings.PhaseNight,
                string.Format(TagStrings.PhaseNightDetailFormat, TagTexts.LocalTime(session.NightBreakEndsAt(now) ?? now))),
            TagPhase.HeadStart or TagPhase.Chase when !session.IsLocalPlayerInGame => (TagStrings.PhaseChase, TagStrings.SetupNotInGame),
            TagPhase.HeadStart when session.IsLocalRunner => (
                TagStrings.PhaseRunnerHeadStart,
                string.Format(TagStrings.HeadStartLeftFormat, TagTexts.Duration(session.HeadStartEndsAt!.Value - now), left)),
            TagPhase.HeadStart => (
                string.Format(TagStrings.PhaseChaseLockedFormat, TagTexts.Duration(session.HeadStartEndsAt!.Value - now)),
                string.Format(TagStrings.RunnerIsFormat, session.Runner?.Name, left)),
            TagPhase.Chase when session.IsLocalRunner => (
                TagStrings.PhaseRunnerChase,
                string.Format(TagStrings.TurnTimeFormat, TagTexts.Duration(now - turn!.StartedAt), left)),
            TagPhase.Chase => (
                TagStrings.PhaseChase,
                string.Format(TagStrings.RunnerIsFormat, session.Runner?.Name, left)),
            TagPhase.TimeUp => (TagStrings.PhaseTimeUp, session.IsLocalRunner ? TagStrings.TimeUpRunnerDetail : TagStrings.TimeUpWaitDetail),
            _ => (TagStrings.PhaseGameOver, TagTexts.Headline(session.Results(now))),
        };
    }

    private void UpdateCoins(TagSession session)
    {
        Coins = session.LocalPlayer is null ? null : session.Balance(session.LocalPlayerId);
        if (session.IsLocalRunner && session.Goal is { } goal && Coins is { } have)
        {
            GoalText = have >= goal.Amount
                ? string.Format(TagStrings.GoalReachedFormat, goal.Label)
                : string.Format(TagStrings.GoalMissingFormat, goal.Label, goal.Amount - have);
            GoalProgress = Math.Clamp((double)have / goal.Amount, 0, 1);
        }
        else
        {
            GoalText = null;
        }
    }

    private void UpdateCountdown(TagSession session, TagPhase phase, DateTimeOffset now)
    {
        var settings = session.Settings;
        var runs = session.IsLocalRunner;
        (string Text, DateTimeOffset End, TimeSpan Whole)? shown = phase is not (TagPhase.HeadStart or TagPhase.Chase) ? null
            : runs && session.VetoEndsAt(now) is { } veto ? (TagStrings.InfoVeto, veto, VetoLength(session, veto, now))
            : session.FreezeEndsAt(now) is { } freeze ? (runs ? TagStrings.InfoFreezeRunner : TagStrings.InfoFreezeChasers, freeze, settings.PowerUpDuration)
            : session.StealthEndsAt(now) is { } stealth ? (runs ? TagStrings.InfoStealthRunner : TagStrings.InfoStealthChaser, stealth, settings.PowerUpDuration)
            : null;
        if (shown is not { } countdown)
        {
            CountdownText = null;
            return;
        }

        CountdownText = $"{countdown.Text} · {TagTexts.Duration(countdown.End - now)}";
        CountdownProgress = Math.Clamp((countdown.End - now) / countdown.Whole, 0, 1);
    }

    private static TimeSpan VetoLength(TagSession session, DateTimeOffset end, DateTimeOffset now)
    {
        var card = session.DrawnCards.LastOrDefault(c => c.Turn == session.CurrentTurn?.Index && c.Status is DrawnCardStatus.Vetoed or DrawnCardStatus.Active);
        var whole = card is null ? session.Settings.VetoDuration : session.VetoDurationFor(card, card.ResolvedAt ?? now);
        return end - now > whole ? end - now : whole;
    }

    private string SetupDetail(TagSession session)
    {
        var mode = session.Settings.DestinationMode;
        return session.IsHost
            ? mode == DestinationMode.RandomStations ? TagStrings.SetupHostRandom : TagStrings.SetupHost
            : mode == DestinationMode.SelfPick ? TagStrings.SetupGuestPick : TagStrings.SetupGuestWait;
    }

    private string? Notice(TagSession session, TagPhase phase, DateTimeOffset now)
    {
        if (phase == TagPhase.Setup && session.IsHost && _game.Peers.Count < 2)
        {
            return TagStrings.NoticeWaitingForPlayers;
        }

        if (session.IsLocalRunner && session.PendingCatchRequests.FirstOrDefault() is { } request)
        {
            return string.Format(TagStrings.NoticeCatchRequestFormat, session.NameOf(request.ChaserId));
        }

        if (phase == TagPhase.TimeUp && session.IsHost && !session.IsLocalRunner)
        {
            return TagStrings.NoticeHostSettle;
        }

        return null;
    }

    private List<InfoRow> BuildInfo(TagSession session, TagPhase phase, DateTimeOffset now)
    {
        var rows = new List<InfoRow>();
        if (phase == TagPhase.Setup)
        {
            foreach (var peer in _game.Peers)
            {
                var destination = session.PendingDestinations.GetValueOrDefault(peer.DeviceId);
                rows.Add(new InfoRow(
                    peer.IsConnected ? "🟢" : "⚪",
                    peer.DeviceId == session.LocalPlayerId ? string.Format(TagStrings.YouFormat, peer.Name) : peer.Name,
                    session.Settings.DestinationMode == DestinationMode.RandomStations ? TagStrings.DestinationDrawnAtStart
                    : destination is null ? TagStrings.DestinationMissing
                    : destination.Name));
            }

            return rows;
        }

        if (session.LocalPlayer is { } local)
        {
            if (local.Destination is { } destination)
            {
                var distance = _game.LastLocation is { } here ? " · " + TagTexts.Distance(here.DistanceTo(destination.Location)) : string.Empty;
                rows.Add(new InfoRow("🎯", TagStrings.InfoOwnDestination, destination.Name + distance));
            }
        }

        if (phase is TagPhase.HeadStart or TagPhase.Chase)
        {
            if (session.IsLocalRunner)
            {
                AddRunnerRows(session, rows, now);
            }
            else if (session.Runner is { } runner)
            {
                rows.Add(new InfoRow("🏃", string.Format(TagStrings.InfoRunnerFormat, runner.Name), TagTexts.Coins(session.Balance(runner.Id))));
                if (session.OpenRide(runner.Id) is { } ride)
                {
                    rows.Add(new InfoRow("🚌", TagStrings.InfoRunnerRiding, TagTexts.Transport(ride.Mode)));
                }

                foreach (var curse in session.ActiveCurses(runner.Id, now))
                {
                    rows.Add(CurseRow(curse));
                }

                if (_game.LastRunnerSighting is { } sighting)
                {
                    rows.Add(new InfoRow("📍", TagStrings.InfoSighting, sighting.At.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture)));
                }
            }

            var runnerAt = session.IsLocalRunner ? _game.LastLocation : _game.LastRunnerSighting?.Point;
            if (runnerAt is { } point && string.Join(", ", TagScoring.Rank(session.Players, point).Where(r => r.IsWinner).Select(r => r.Player.Name)) is { Length: > 0 } leader)
            {
                rows.Add(new InfoRow("🗺️", TagStrings.InfoZoneTitle, string.Format(TagStrings.InfoZoneFormat, leader)));
            }

            rows.Add(new InfoRow("⏭️", string.Format(TagStrings.InfoNextRunnerFormat, session.NameOf(session.NextRunnerId)), string.Empty));
        }

        return rows;
    }

    private void AddRunnerRows(TagSession session, List<InfoRow> rows, DateTimeOffset now)
    {
        var me = session.LocalPlayerId;
        if (session.OpenRide(me) is { } ride)
        {
            rows.Add(new InfoRow(
                "🚌",
                string.Format(TagStrings.InfoRideFormat, TagTexts.Transport(ride.Mode)),
                string.Format(TagStrings.InfoRideDetailFormat, ride.StartedAt.ToLocalTime(), TagTexts.Minutes(ride.Minutes), ride.Fare)));
        }

        if (session.ActiveCard(now) is { } drawn && session.CardOf(drawn) is { } card)
        {
            var deadline = session.ChallengeDeadline(drawn) is { } until
                ? " · " + string.Format(TagStrings.UntilFormat, until.ToLocalTime())
                : string.Empty;
            rows.Add(new InfoRow("📋", $"{card.LocalizedTitle} (+{session.RewardOf(drawn, card.MaxCount ?? 1)})", card.LocalizedDescription + deadline));
        }

        if (session.HasPendingDouble)
        {
            rows.Add(new InfoRow("✌️", TagStrings.InfoDoublePending, TagTexts.PowerUpDetail(PowerUpKind.DoubleCard, session.Settings.PowerUpDuration)));
        }

        if (session.PowerUps.LastOrDefault(p => p.Kind == PowerUpKind.LocateChasers && p.Turn == session.CurrentTurn!.Index) is not null)
        {
            var sightings = session.ChaserSightings;
            rows.Add(new InfoRow("🔭", TagTexts.PowerUp(PowerUpKind.LocateChasers),
                string.Join('\n', sightings.Select(s => string.Format(TagStrings.InfoChaserSeenFormat, session.NameOf(s.PlayerId), s.At.ToLocalTime()))
                    .Prepend(string.Format(TagStrings.InfoLocateWaitingFormat, sightings.Count, session.Players.Count - 1)))));
        }

        foreach (var curse in session.ActiveCurses(me, now))
        {
            rows.Add(CurseRow(curse));
        }
    }

    private static InfoRow CurseRow(ActiveCurse curse)
    {
        var until = curse.ExpiresAt is { } at && curse.Card.CurseDuration.Kind == CurseDurationKind.Minutes
            ? string.Format(TagStrings.UntilFormat, at.ToLocalTime())
            : TagTexts.CurseDuration(curse.Card.CurseDuration);
        var restriction = TagTexts.Restriction(curse.Card.Restriction) ?? TagStrings.HonourRule;
        return new InfoRow("⚠️", curse.Card.LocalizedTitle, $"{curse.Card.LocalizedDescription}\n{restriction} · {until}");
    }

    private string ActionsKey(TagSession session, TagPhase phase, DateTimeOffset now) => string.Join('|',
        phase,
        session.IsLocalRunner,
        session.IsHost,
        session.RolesVersion,
        session.CurrentTurn?.Index,
        session.OpenRide(session.LocalPlayerId)?.Id,
        session.DrawBlockReason(now),
        session.ActiveCard(now)?.Id,
        session.HasPendingDouble,
        session.CanRequestCatch(now),
        session.CanConfirmCatch(now),
        _game.LastLocation is { } here && session.CanReportArrival(here, now),
        session.PendingDestinations.Count,
        _game.Peers.Count);

    private List<TagAction> BuildActions(TagSession session, TagPhase phase, DateTimeOffset now)
    {
        var actions = new List<TagAction>();
        switch (phase)
        {
            case TagPhase.Setup:
                if (session.CanSetDestination(session.LocalPlayerId) && session.Settings.DestinationMode == DestinationMode.SelfPick)
                {
                    actions.Add(new(TagStrings.ActionPickDestination, PickOwnDestinationCommand, IsPrimary: !session.IsHost));
                }

                if (session.IsHost && session.Settings.DestinationMode == DestinationMode.HostSets)
                {
                    actions.Add(new(TagStrings.ActionSetDestinations, SetPlayerDestinationCommand));
                }

                if (session.IsHost)
                {
                    actions.Add(new(TagStrings.ActionStart, StartGameCommand, IsPrimary: true, IsEnabled: _game.Peers.Count >= 2));
                }

                break;

            case TagPhase.HeadStart or TagPhase.Chase when session.IsLocalRunner:
                var block = session.DrawBlockReason(now);
                actions.Add(session.ActiveCard(now) is not null
                    ? new(TagStrings.ActionShowCard, ShowCardCommand, IsPrimary: true)
                    : new(DrawText(block) + (session.HasPendingDouble ? " ×2" : string.Empty), DrawCommand, IsPrimary: block == DrawBlock.None, IsEnabled: block == DrawBlock.None));
                actions.Add(session.OpenRide(session.LocalPlayerId) is null
                    ? new(TagStrings.ActionKiosk, KioskCommand)
                    : new(TagStrings.ActionEndRide, EndRideCommand, IsPrimary: true));
                if (_game.LastLocation is { } here && session.CanReportArrival(here, now))
                {
                    actions.Add(new(TagStrings.ActionArrived, ArrivedCommand, IsPrimary: true));
                }

                actions.Add(new(TagStrings.ActionGoal, GoalCommand));
                actions.Add(new(TagStrings.ActionCaught, CaughtCommand, IsEnabled: session.CanConfirmCatch(now)));
                break;

            case TagPhase.HeadStart or TagPhase.Chase:
                actions.Add(new(TagStrings.ActionRequestCatch, RequestCatchCommand, IsPrimary: true, IsEnabled: session.CanRequestCatch(now)));
                if (session.IsHost)
                {
                    actions.Add(new(TagStrings.ActionForceCatch, CaughtCommand, IsEnabled: session.CanConfirmCatch(now)));
                }

                break;

            case TagPhase.TimeUp when session.IsHost && !session.IsLocalRunner:
                actions.Add(new(TagStrings.ActionSettleLastPing, SettleLastPingCommand, IsPrimary: true, IsEnabled: _game.LastRunnerSighting is not null));
                actions.Add(new(TagStrings.ActionSettleOnMap, SettleOnMapCommand));
                break;
        }

        if (phase != TagPhase.Setup && session.IsHost && phase != TagPhase.GameOver)
        {
            actions.Add(new(TagStrings.ActionAdjustCoins, AdjustCoinsCommand));
        }

        if (phase != TagPhase.Setup)
        {
            actions.Add(new(TagStrings.ActionResults, ResultsCommand, IsPrimary: phase == TagPhase.GameOver));
        }

        return actions;
    }

    private static string DrawText(DrawBlock block) => block switch
    {
        DrawBlock.Veto => TagStrings.ActionDrawVeto,
        DrawBlock.Riding => TagStrings.ActionDrawRiding,
        DrawBlock.Cursed => TagStrings.ActionDrawCursed,
        _ => TagStrings.ActionDraw,
    };

    // ---- Map -------------------------------------------------------------------------------------------------

    private void UpdateMap(TagSession session)
    {
        var markers = new List<MapMarker>();
        var legend = new List<LegendRow>();
        if (session.CurrentTurn is { } turn)
        {
            var players = session.Players;
            markers.Add(new MapMarker(turn.StartPoint, MapPalette.Station, turn.Index == 0 ? TagStrings.MapStart : TagStrings.MapCatchPoint, 0.4));
            for (var i = 0; i < players.Count; i++)
            {
                var player = players[i];
                var color = MapPalette.PlayerColor(i);
                legend.Add(new LegendRow(color, player.Id == session.LocalPlayerId ? string.Format(TagStrings.YouFormat, player.Name) : player.Name, player.Id == turn.RunnerId));
                if (player.Destination is { } destination)
                {
                    markers.Add(new MapMarker(destination.Location, color, string.Format(TagStrings.MapDestinationFormat, player.Name, destination.Name), 0.65));
                }
            }

            if (session.IsLocalRunner)
            {
                markers.AddRange(session.ChaserSightings.Select(s => new MapMarker(
                    s.Point, MapPalette.Opponent, string.Format(TagStrings.InfoChaserSeenFormat, session.NameOf(s.PlayerId), s.At.ToLocalTime()), 0.55)));
            }

            // Destinations never change after the start: the zones are computed once per game.
            if (_zonesOf != session.Id)
            {
                _zonesOf = session.Id;
                Zones = [.. WinZones.Compute(players).Select(z => new ZoneShape(MapPalette.PlayerColor(players.ToList().FindIndex(p => p.Id == z.PlayerId)), z.Wgs84))];
            }
        }
        else
        {
            foreach (var (playerId, destination) in session.PendingDestinations)
            {
                var index = _game.Peers.ToList().FindIndex(p => p.DeviceId == playerId);
                var name = index < 0 ? TagStrings.UnknownPlayer : _game.Peers[index].Name;
                markers.Add(new MapMarker(destination.Location, MapPalette.PlayerColor(index), string.Format(TagStrings.MapDestinationFormat, name, destination.Name), 0.55));
            }
        }

        Markers = markers;
        if (!legend.SequenceEqual(Legend))
        {
            Legend = legend;
        }
    }

    // ---- Announcements ---------------------------------------------------------------------------------------

    private void Play(GameEffect effect)
    {
        if (_isVisible && Effects is { } effects)
        {
            _ = PlaySafeAsync(effects, effect);
        }

        async Task PlaySafeAsync(EffectsView view, GameEffect scene)
        {
            try
            {
                await view.PlayAsync(scene);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Playing an effect failed");
            }
        }
    }

    /// <summary>Shows the start and every catch (who runs now) and the end; the runner needs GPS for the live position.</summary>
    private async Task AnnounceAsync(TagSession session)
    {
        try
        {
            if (session.IsLocalRunner)
            {
                await _tracking.EnsureRecordingAsync(session);
            }

            if (!_isVisible)
            {
                return;
            }

            if (session.CurrentTurn is not { } turn)
            {
                _announcedTurn = (session.Id, -1); // waiting on this screen: the start will be news
                _announcedEnd = false;
                return;
            }

            var current = (session.Id, turn.Index);
            if (_announcedTurn is not { } announced || announced.SessionId != session.Id)
            {
                _announcedTurn = current; // opening the screen is not news
                _announcedEnd = session.End is not null;
                return;
            }

            if (announced != current)
            {
                _announcedTurn = current;
                Play(TurnEffect(session, turn));
            }

            if (session.End is not null && !_announcedEnd)
            {
                _announcedEnd = true;
                var results = session.Results(_game.Now);
                Play(new GameEffect(
                    new TerminusScene(),
                    results.IsDraw ? TagStrings.EffectWinners : TagStrings.EffectWinner,
                    string.Join(", ", results.Winners.Select(w => w.Name)),
                    TagTexts.Headline(results),
                    StaysOpen: true,
                    Length: 4500));
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Announcing the turn failed");
        }
    }

    private static GameEffect TurnEffect(TagSession session, TagTurn turn)
    {
        var chasers = session.Players.Where(p => p.Id != turn.RunnerId).Select(p => p.Name).ToList();
        var headStart = TagTexts.Minutes((int)session.Settings.HeadStart.TotalMinutes);
        var caught = turn.Index > 0 ? string.Format(TagStrings.EffectCaughtFormat, session.NameOf(session.Turns[turn.Index - 1].RunnerId)) + "\n\n" : string.Empty;
        return new GameEffect(
            new InterchangeScene(chasers.Count),
            turn.Index > 0 ? TagStrings.EffectCaughtTitle : TagStrings.EffectStartTitle,
            $"{TagStrings.EffectNewRunner}: {session.NameOf(turn.RunnerId)}\n{TagStrings.EffectChasers}: {string.Join(", ", chasers)}",
            caught + (turn.RunnerId == session.LocalPlayerId
                ? string.Format(TagStrings.EffectTurnRunnerFormat, TagTexts.Coins(session.Balance(turn.RunnerId)), headStart)
                : string.Format(TagStrings.EffectTurnChaserFormat, headStart)),
            StaysOpen: true,
            Length: 2400);
    }

    private void OnDestinationInReach(object? sender, EventArgs e) =>
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                if (_isVisible)
                {
                    await ArrivedAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Confirming the arrival failed");
            }
        });

    // ---- Commands --------------------------------------------------------------------------------------------

    /// <summary>Opens the map picker and waits for the point (null when cancelled).</summary>
    private async Task<PickedPoint?> PickAsync(string hint, GeoPoint? initial = null)
    {
        var request = new MapPickRequest(hint, Markers, initial);
        await _navigation.GoToAsync(TagUiModule.MapPickRoute, new Dictionary<string, object> { [MapPickViewModel.RequestParameter] = request });
        return await request.Result.Task;
    }

    private async Task<string?> NameDestinationAsync(PickedPoint picked)
    {
        if (picked.Name is { } station)
        {
            return station;
        }

        var name = await _dialogs.PromptAsync(TagStrings.DestinationNameTitle, TagStrings.DestinationNamePrompt, TagStrings.DestinationDefaultName);
        return name is null ? null : string.IsNullOrWhiteSpace(name) ? TagStrings.DestinationDefaultName : name.Trim();
    }

    [RelayCommand]
    private async Task PickOwnDestinationAsync()
    {
        if (Session is not { } session || await PickAsync(TagStrings.PickDestinationHint) is not { } picked
            || await NameDestinationAsync(picked) is not { } name)
        {
            return;
        }

        await _game.SetDestinationAsync(session.LocalPlayerId, picked.Point, name);
    }

    [RelayCommand]
    private async Task SetPlayerDestinationAsync()
    {
        var peers = _game.Peers;
        var choice = await _dialogs.ChooseAsync(TagStrings.ChoosePlayerTitle, [.. peers.Select(p => p.Name)]);
        if (peers.FirstOrDefault(p => p.Name == choice) is not { } peer
            || await PickAsync(string.Format(TagStrings.PickDestinationForFormat, peer.Name)) is not { } picked
            || await NameDestinationAsync(picked) is not { } name)
        {
            return;
        }

        await _game.SetDestinationAsync(peer.DeviceId, picked.Point, name);
    }

    [RelayCommand]
    private async Task StartGameAsync()
    {
        var gps = TagStrings.StartPointGps;
        var map = TagStrings.StartPointMap;
        var choice = await _dialogs.ChooseAsync(TagStrings.StartPointTitle, [gps, map]);
        GeoPoint? start = choice == gps ? await _game.CurrentLocationAsync()
            : choice == map ? (await PickAsync(TagStrings.PickStartHint))?.Point
            : null;
        if (choice is null)
        {
            return;
        }

        if (start is not { } point)
        {
            await _dialogs.AlertAsync(TagStrings.StartPointTitle, TagStrings.NoLocation);
            return;
        }

        var names = string.Join(", ", _game.Peers.Select(p => p.Name));
        if (!await _dialogs.ConfirmAsync(TagStrings.ActionStart, string.Format(TagStrings.StartConfirmFormat, names)))
        {
            return;
        }

        var problem = await _game.StartGameAsync(point);
        if (problem != StartProblem.None)
        {
            await _dialogs.AlertAsync(TagStrings.ActionStart, problem switch
            {
                StartProblem.TooFewPlayers => TagStrings.NoticeWaitingForPlayers,
                StartProblem.DrawFailed => TagStrings.StartDrawFailed,
                _ => TagStrings.StartMissingDestinations,
            });
        }
    }

    [RelayCommand]
    private Task KioskAsync() => _navigation.GoToAsync(TagUiModule.KioskRoute);

    [RelayCommand]
    private Task EndRideAsync() => _game.EndRideAsync();

    [RelayCommand]
    private async Task DrawAsync()
    {
        await _game.DrawCardAsync();
        await ShowCardAsync();
    }

    /// <summary>The card in hand, with the choice to finish (or take) it or to veto it.</summary>
    [RelayCommand]
    private async Task ShowCardAsync()
    {
        if (Session is not { } session || Effects is not { } effects || session.ActiveCard(_game.Now) is not { } drawn || session.CardOf(drawn) is not { } card)
        {
            return;
        }

        var isCurse = card.Type == CardType.Curse;
        var canVeto = session.CanVeto(drawn, _game.Now);
        var vetoLength = TagTexts.Minutes((int)Math.Round(session.VetoDurationFor(drawn, _game.Now).TotalMinutes));
        var terms = isCurse
            ? $"{TagTexts.CurseDuration(card.CurseDuration)} · {TagTexts.Restriction(card.Restriction) ?? TagStrings.HonourRule}"
            : card.TimeLimitMinutes is { } limit ? string.Format(TagStrings.CardTimeLimitFormat, TagTexts.Minutes(limit)) : TagStrings.NoTimeLimit;
        var decision = await effects.ShowCardAsync(new CardTicket(
            TagTexts.CardType(card.Type),
            isCurse,
            drawn.Doubled ? $"{TagStrings.CardDoubled} ×2" : null,
            card.LocalizedTitle,
            card.LocalizedDescription,
            card.MaxCount is { } most
                ? string.Format(TagStrings.CardPerItemFormat, session.RewardOf(drawn), most)
                : string.Format(TagStrings.CardRewardFormat, session.RewardOf(drawn)),
            terms,
            isCurse ? TagStrings.CardButtonTake : TagStrings.CardButtonDone,
            TagStrings.CardButtonVeto,
            canVeto ? string.Format(TagStrings.CardVetoCostFormat, vetoLength) : TagStrings.CardVetoRiding,
            canVeto));

        switch (decision)
        {
            case CardDecision.Done:
                var count = 1;
                if (card.MaxCount is { } max)
                {
                    var text = await _dialogs.PromptAsync(card.LocalizedTitle, string.Format(TagStrings.CardCountPrompt, max), keyboard: Keyboard.Numeric);
                    if (!int.TryParse(text, NumberStyles.None, CultureInfo.CurrentCulture, out count) || count > max)
                    {
                        return;
                    }
                }

                var reward = session.RewardOf(drawn, count);
                if (!isCurse && !await _dialogs.ConfirmAsync(card.LocalizedTitle, string.Format(TagStrings.ChallengeDoneConfirmFormat, reward)))
                {
                    return;
                }

                await _game.ResolveCardAsync(drawn, completed: true, count);
                if (drawn.Status == DrawnCardStatus.Completed)
                {
                    Play(new GameEffect(
                        new PunchScene(isCurse ? EffectColors.Disruption : EffectColors.Challenge),
                        isCurse ? TagStrings.EffectCurseTaken : TagStrings.EffectChallengeDone,
                        string.Format(TagStrings.CardRewardFormat, reward)));
                }

                break;

            case CardDecision.Refused:
                await _game.ResolveCardAsync(drawn, completed: false);
                if (drawn.Status == DrawnCardStatus.Vetoed)
                {
                    Play(new GameEffect(new BarrierScene(), TagStrings.EffectVetoTitle, string.Format(TagStrings.EffectVetoFormat, vetoLength), Length: 1600));
                }

                break;
        }
    }

    /// <summary>Sets (or removes) the amount the runner is saving for; only on this device.</summary>
    [RelayCommand]
    private async Task GoalAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        if (session.Goal is not null && await _dialogs.ConfirmAsync(TagStrings.GoalTitle, GoalText ?? string.Empty, TagStrings.GoalClear, TagStrings.PickCancel))
        {
            session.SetGoal(null);
            return;
        }

        if (session.Goal is not null)
        {
            return;
        }

        var label = await _dialogs.PromptAsync(TagStrings.GoalTitle, TagStrings.GoalLabelPrompt);
        if (string.IsNullOrWhiteSpace(label))
        {
            return;
        }

        var amount = await _dialogs.PromptAsync(TagStrings.GoalTitle, TagStrings.GoalAmountPrompt, keyboard: Keyboard.Numeric);
        if (int.TryParse(amount, NumberStyles.None, CultureInfo.CurrentCulture, out var coins) && coins > 0)
        {
            session.SetGoal(new CoinGoal(coins, label.Trim()));
        }
    }

    [RelayCommand]
    private async Task ArrivedAsync()
    {
        if (await _dialogs.ConfirmAsync(TagStrings.ArrivedTitle, TagStrings.ArrivedQuestion, TagStrings.ArrivedYes, TagStrings.ArrivedLater))
        {
            await _game.ReportArrivalAsync();
        }
    }

    /// <summary>The runner confirms being caught (and by whom); the host can force it.</summary>
    [RelayCommand]
    private async Task CaughtAsync()
    {
        if (Session is not { } session || session.CurrentTurn is not { } turn || !session.CanConfirmCatch(_game.Now))
        {
            return;
        }

        var chasers = session.Players.Where(p => p.Id != turn.RunnerId).ToList();
        var requested = session.PendingCatchRequests.Select(r => r.ChaserId).ToHashSet();
        var options = chasers.Select(p => requested.Contains(p.Id) ? $"{p.Name} ✋" : p.Name).ToList();
        options.Add(TagStrings.CatcherUnknown);
        var title = session.IsLocalRunner ? TagStrings.CaughtWhoTitle : string.Format(TagStrings.ForceCatchTitleFormat, session.Runner?.Name);
        var choice = await _dialogs.ChooseAsync(title, options);
        if (choice is null)
        {
            return;
        }

        var index = options.IndexOf(choice);
        var catcher = index < chasers.Count ? chasers[index].Id : (Guid?)null;
        if (!session.IsLocalRunner && !await _dialogs.ConfirmAsync(TagStrings.ActionForceCatch, TagStrings.ForceCatchWarning))
        {
            return;
        }

        await _game.ConfirmCatchAsync(catcher);
    }

    [RelayCommand]
    private async Task RequestCatchAsync()
    {
        if (Session is { } session && await _dialogs.ConfirmAsync(TagStrings.ActionRequestCatch, string.Format(TagStrings.RequestCatchConfirmFormat, session.Runner?.Name)))
        {
            await _game.RequestCatchAsync();
            await _dialogs.AlertAsync(TagStrings.ActionRequestCatch, TagStrings.RequestCatchSent);
        }
    }

    [RelayCommand]
    private async Task SettleLastPingAsync()
    {
        if (_game.LastRunnerSighting is { } sighting
            && await _dialogs.ConfirmAsync(TagStrings.ActionSettleLastPing, string.Format(TagStrings.SettleLastPingConfirmFormat, sighting.At.ToLocalTime())))
        {
            await _game.SettleTimeUpAsync(sighting.Point, EndPointSource.LastKnown);
        }
    }

    [RelayCommand]
    private async Task SettleOnMapAsync()
    {
        if (await PickAsync(TagStrings.PickRunnerEndHint, _game.LastRunnerSighting?.Point) is { } picked)
        {
            await _game.SettleTimeUpAsync(picked.Point, EndPointSource.Manual);
        }
    }

    [RelayCommand]
    private async Task AdjustCoinsAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var players = session.Players.ToList();
        var choice = await _dialogs.ChooseAsync(
            TagStrings.ChoosePlayerTitle,
            [.. players.Select(p => $"{p.Name} · {TagTexts.Coins(session.Balance(p.Id))}")]);
        var index = choice is null ? -1 : players.FindIndex(p => choice.StartsWith(p.Name + " · ", StringComparison.Ordinal));
        if (index < 0)
        {
            return;
        }

        var amountText = await _dialogs.PromptAsync(TagStrings.AdjustTitle, TagStrings.AdjustAmountPrompt, keyboard: Keyboard.Telephone);
        if (!int.TryParse(amountText?.Replace('−', '-'), NumberStyles.AllowLeadingSign, CultureInfo.CurrentCulture, out var amount) || amount == 0)
        {
            return;
        }

        var reason = await _dialogs.PromptAsync(TagStrings.AdjustTitle, TagStrings.AdjustReasonPrompt);
        if (string.IsNullOrWhiteSpace(reason))
        {
            await _dialogs.AlertAsync(TagStrings.AdjustTitle, TagStrings.AdjustReasonRequired);
            return;
        }

        await _game.AdjustCoinsAsync(players[index].Id, amount, reason.Trim());
    }

    [RelayCommand]
    private Task ResultsAsync() => _navigation.GoToAsync(TagUiModule.ResultsRoute);
}
