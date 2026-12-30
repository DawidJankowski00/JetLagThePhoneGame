using Mapsui.Layers;
using TransitGames.Geo.Areas;
using TransitGames.Core.Games;
using TransitGames.Games.RegionClaim.Maui.ViewModels;
using TransitGames.UI.Maps;

namespace TransitGames.Games.RegionClaim.Maui.Pages;

public partial class RegionClaimResultsPage : ContentPage
{
    /// <summary>The whole replay takes about this long, however long the game was.</summary>
    private static readonly TimeSpan ReplayLength = TimeSpan.FromSeconds(8);

    private readonly RegionClaimResultsViewModel _viewModel;
    private readonly IMapLayerProvider _layers;
    private readonly MemoryLayer _regions;
    private IDispatcherTimer? _timer;

    public RegionClaimResultsPage(RegionClaimResultsViewModel viewModel, IMapLayerProvider layers)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _layers = layers;
        Map.AddLayer(_regions = layers.CreatePolygonLayer("rc-replay", MapPalette.Network));
        _regions.Style = null;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.OnAppearing();
        if (_viewModel.Session is { Settings.Area: { } area })
        {
            Map.Area = GameArea.FromDefinition(area);
            Replay();
        }
    }

    protected override void OnDisappearing()
    {
        _timer?.Stop();
        base.OnDisappearing();
    }

    private void OnReplayClicked(object? sender, EventArgs e) => Replay();

    /// <summary>Regions light up in the order of the game and the trains grow with them.</summary>
    private void Replay()
    {
        if (_viewModel.Session is not { } session)
        {
            return;
        }

        var history = session.Board.History;
        var shown = new Dictionary<string, RegionStatus>();
        var next = 0;
        Draw();
        TrainsView.Show((0, 0, 0, 0), animate: false);
        _viewModel.ReplayText = string.Empty;
        _timer?.Stop();
        if (history.Count == 0)
        {
            return;
        }

        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(ReplayLength.TotalMilliseconds / history.Count, 90, 700));
        _timer.Tick += (sender, _) =>
        {
            if (next >= history.Count)
            {
                ((IDispatcherTimer)sender!).Stop();
                return;
            }

            var point = history[next++];
            shown[point.RegionId] = point.Status;
            Draw();
            TrainsView.Show((point.First, Seals(Teams.First), point.Second, Seals(Teams.Second)));
            _viewModel.ReplayText = $"{RegionClaimTexts.LocalTime(point.At)} · {session.NameOf(point.RegionId)}: {RegionClaimTexts.Status(point.Status)}";
        };
        _timer.Start();

        int Seals(string team) => shown.Values.Count(s => s.Holder == team && s.State == RegionState.Sealed);

        void Draw() => _layers.SetRegions(_regions, RegionClaimViewModel.ShapesOf(session.Settings, id => shown.GetValueOrDefault(id, RegionStatus.Free)));
    }
}
