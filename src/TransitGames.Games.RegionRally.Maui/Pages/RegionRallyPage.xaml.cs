using System.ComponentModel;
using Mapsui.Layers;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Games.RegionRally.Maui.ViewModels;
using TransitGames.UI.Effects;
using TransitGames.UI.Maps;

namespace TransitGames.Games.RegionRally.Maui.Pages;

public partial class RegionRallyPage : ContentPage
{
    private readonly RegionRallyViewModel _viewModel;
    private readonly IMapLayerProvider _layers;
    private readonly MemoryLayer _regions;
    private readonly MemoryLayer _labels;
    private readonly MemoryLayer _first;
    private readonly MemoryLayer _second;
    private bool _zoomed;

    public RegionRallyPage(RegionRallyViewModel viewModel, IMapLayerProvider layers)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _layers = layers;
        Map.AddLayer(_regions = layers.CreatePolygonLayer("rr-regions", MapPalette.Network));
        Map.AddLayer(_first = layers.CreateLineLayer("rr-first", RegionRallyViewModel.TeamColor(Teams.First), 5));
        Map.AddLayer(_second = layers.CreateLineLayer("rr-second", RegionRallyViewModel.TeamColor(Teams.Second), 3));
        Map.AddLayer(_labels = layers.CreatePointLayer("rr-labels"));
        _regions.Style = null; // every region brings its own
        Map.TapCommand = new Command<GeoPoint>(viewModel.OnMapTapped);

        var effects = new EffectsView();
        EffectsHost.Add(effects);
        viewModel.Effects = effects;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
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
            case nameof(RegionRallyViewModel.Shapes):
                _layers.SetRegions(_regions, _viewModel.Shapes);
                break;
            case nameof(RegionRallyViewModel.Labels):
                _layers.SetMarkers(_labels, _viewModel.Labels);
                break;
            case nameof(RegionRallyViewModel.Ways):
                _layers.SetLines(_first, [_viewModel.Ways.First]);
                _layers.SetLines(_second, [_viewModel.Ways.Second]);
                break;
            case nameof(RegionRallyViewModel.Race):
                RaceView.Show(_viewModel.Race.Total, _viewModel.Race.First, _viewModel.Race.Second);
                break;
        }
    }
}
