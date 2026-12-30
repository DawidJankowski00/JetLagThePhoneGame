using Mapsui.Layers;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Games.RegionRally.Maui.ViewModels;
using TransitGames.Geo.Areas;
using TransitGames.UI.Maps;

namespace TransitGames.Games.RegionRally.Maui.Pages;

public partial class RegionRallyResultsPage : ContentPage
{
    /// <summary>The whole replay takes about this long, however long the race was.</summary>
    private static readonly TimeSpan ReplayLength = TimeSpan.FromSeconds(9);

    private readonly RegionRallyResultsViewModel _viewModel;
    private readonly IMapLayerProvider _layers;
    private readonly MemoryLayer _regions;
    private readonly Dictionary<string, MemoryLayer> _ways;
    private readonly MemoryLayer _labels;
    private IDispatcherTimer? _timer;

    public RegionRallyResultsPage(RegionRallyResultsViewModel viewModel, IMapLayerProvider layers)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _layers = layers;
        Map.AddLayer(_regions = layers.CreatePolygonLayer("rr-replay", MapPalette.Network));
        _regions.Style = null;
        _ways = Teams.All.ToDictionary(t => t, t => layers.CreateLineLayer("rr-way-" + t, RegionRallyViewModel.TeamColor(t), t == Teams.First ? 6 : 3));
        foreach (var way in _ways.Values)
        {
            Map.AddLayer(way);
        }

        Map.AddLayer(_labels = layers.CreatePointLayer("rr-replay-labels"));
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.OnAppearing();
        if (_viewModel.Session is { Settings.Area: { } area } session)
        {
            Map.Area = GameArea.FromDefinition(area);
            _layers.SetMarkers(_labels, RegionRallyViewModel.LabelsOf(session));
            Replay();
        }
    }

    protected override void OnDisappearing()
    {
        _timer?.Stop();
        base.OnDisappearing();
    }

    private void OnReplayClicked(object? sender, EventArgs e) => Replay();

    /// <summary>Both ways are drawn at once in the order of the game, and the regions open one after another.</summary>
    private void Replay()
    {
        if (_viewModel.Session is not { Settings: { Start: { } start, Finish: { } finish } } session)
        {
            return;
        }

        var board = session.Board;
        var steps = board.Facts.Where(f => f.Kind is FactKind.Entered or FactKind.Opened or FactKind.Finished).ToList();
        var opened = Teams.All.ToDictionary(t => t, _ => new HashSet<string>());
        var ways = Teams.All.ToDictionary(t => t, _ => new List<GeoPoint> { start.Location });
        var total = RallyRoute.Between(session.Settings.Map, start.RegionId, finish.RegionId).Count;
        var left = RallyRoute.StepsFrom(session.Settings.Map, finish.RegionId);
        var done = Teams.All.ToDictionary(t => t, _ => total);
        var next = 0;
        _viewModel.ReplayText = string.Empty;
        Draw();
        _timer?.Stop();
        if (steps.Count == 0)
        {
            return;
        }

        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(ReplayLength.TotalMilliseconds / steps.Count, 90, 700));
        _timer.Tick += (sender, _) =>
        {
            if (next >= steps.Count)
            {
                ((IDispatcherTimer)sender!).Stop();
                return;
            }

            var fact = steps[next++];
            if (fact.Kind == FactKind.Opened)
            {
                opened[fact.Team].Add(fact.RegionId!);
                done[fact.Team] = Math.Min(done[fact.Team], left.GetValueOrDefault(fact.RegionId!, total));
            }
            else if (fact.Kind == FactKind.Finished)
            {
                ways[fact.Team].Add(finish.Location);
            }
            else if (board.Of(fact.Team).Path.FirstOrDefault(v => v.At == fact.At) is { } visit)
            {
                ways[fact.Team].AddRange(RegionRallyViewModel.WayOf(session, [visit]));
            }

            _viewModel.ReplayText = $"{RallyTexts.LocalTime(fact.At)} · {RallyTexts.Describe(session, fact)?.Title}";
            Draw();
        };
        _timer.Start();

        void Draw()
        {
            _layers.SetRegions(_regions, RegionRallyViewModel.ShapesOf(session, opened[session.LocalTeam].Contains, opened[session.RivalTeam].Contains, null));
            foreach (var team in Teams.All)
            {
                _layers.SetLines(_ways[team], [[.. ways[team]]]);
            }

            RaceView.Show(total, done[Teams.First], done[Teams.Second]);
        }
    }
}
