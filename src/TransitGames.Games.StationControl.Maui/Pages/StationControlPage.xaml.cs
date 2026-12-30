using System.ComponentModel;
using Mapsui.Layers;
using TransitGames.Core.Geography;
using TransitGames.Games.StationControl.Maui.Effects;
using TransitGames.Games.StationControl.Maui.ViewModels;
using TransitGames.Games.StationControl.Maui.Views;
using TransitGames.UI.Effects;
using TransitGames.UI.Maps;

namespace TransitGames.Games.StationControl.Maui.Pages;

public partial class StationControlPage : ContentPage
{
    private const double FingerPixels = 28;

    private readonly StationControlViewModel _viewModel;
    private readonly IMapLayerProvider _layers;
    private readonly MemoryLayer _route;
    private readonly MemoryLayer _freeLines;
    private readonly MemoryLayer _firstLines;
    private readonly MemoryLayer _secondLines;
    private readonly MemoryLayer _pulse;
    private readonly MemoryLayer _stations;
    private readonly MemoryLayer _sites;
    private readonly LampsDrawable _lamps = new();
    private readonly ClockDrawable _clock = new();
    private readonly List<MapPulse> _pulses = [];
    private bool _zoomed;

    public StationControlPage(StationControlViewModel viewModel, IMapLayerProvider layers)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _layers = layers;
        Map.AddLayer(_route = layers.CreateLineLayer("sc-route", MapPalette.Route, 12));
        Map.AddLayer(_freeLines = layers.CreateLineLayer("sc-free", MapPalette.Network, 3));
        Map.AddLayer(_firstLines = layers.CreateLineLayer("sc-first", MapPalette.TeamColors[0], 6));
        Map.AddLayer(_secondLines = layers.CreateLineLayer("sc-second", MapPalette.TeamColors[1], 6));
        Map.AddLayer(_pulse = layers.CreatePointLayer("sc-pulse"));
        Map.AddLayer(_stations = layers.CreatePointLayer("sc-stations"));
        Map.AddLayer(_sites = layers.CreatePointLayer("sc-sites"));
        Map.TapCommand = new Command<GeoPoint>(point =>
            viewModel.OnMapTapped(point, FingerPixels * Map.Map.Navigator.Viewport.Resolution * Math.Cos(point.Latitude * Math.PI / 180)));
        LampsView.Drawable = _lamps;
        ClockView.Drawable = _clock;

        var effects = new EffectsView();
        var lever = new LeverView();
        EffectsHost.Add(lever);
        EffectsHost.Add(effects);
        viewModel.Effects = effects;
        viewModel.PickLevel = lever.PickAsync;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        viewModel.Pulsed += OnPulsed;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.OnAppearing();
        if (!_zoomed)
        {
            _zoomed = true;
            Map.ZoomToArea();
        }
    }

    protected override void OnDisappearing()
    {
        _viewModel.OnDisappearing();
        base.OnDisappearing();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(StationControlViewModel.StationMarkers):
                _layers.SetMarkers(_stations, _viewModel.StationMarkers);
                break;
            case nameof(StationControlViewModel.SiteMarkers):
                _layers.SetMarkers(_sites, _viewModel.SiteMarkers);
                break;
            case nameof(StationControlViewModel.Lines) when _viewModel.Lines is { } lines:
                _layers.SetLines(_freeLines, lines.Free);
                _layers.SetLines(_firstLines, lines.First);
                _layers.SetLines(_secondLines, lines.Second);
                break;
            case nameof(StationControlViewModel.Route):
                _layers.SetLines(_route, [_viewModel.Route]);
                break;
            case nameof(StationControlViewModel.LampsLit) or nameof(StationControlViewModel.LampsTeam) or nameof(StationControlViewModel.HasLamps) or nameof(StationControlViewModel.MaxLead):
                (_lamps.Count, _lamps.Lit, _lamps.Color) = (_viewModel.MaxLead, _viewModel.LampsLit, TeamColors.Of(_viewModel.LampsTeam));
                LampsView.Invalidate();
                break;
            case nameof(StationControlViewModel.RunningLeft) or nameof(StationControlViewModel.IsLastMinute):
                (_clock.Left, _clock.IsLastMinute) = (_viewModel.RunningLeft ?? 0, _viewModel.IsLastMinute);
                ClockView.Invalidate();
                break;
        }
    }

    /// <summary>Rings that grow and fade under the stations; several at once are drawn together.</summary>
    private void OnPulsed(object? sender, MapPulse pulse)
    {
        _pulses.Add(pulse);
        this.AbortAnimation("pulse");
        new Animation(t => _layers.SetMarkers(_pulse, _pulses.Select(p => new MapMarker(p.Point, p.ColorKey, Scale: 0.4 + 1.5 * Math.Sin(t * Math.PI)))))
            .Commit(this, "pulse", rate: 33, length: 900, finished: (_, cancelled) =>
            {
                if (!cancelled)
                {
                    _pulses.Clear();
                    _layers.SetMarkers(_pulse, []);
                }
            });
    }
}
