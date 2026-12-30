using System.ComponentModel;
using Mapsui.Layers;
using TransitGames.Core.Geography;
using TransitGames.Games.RegionClaim.Maui.ViewModels;
using TransitGames.UI.Effects;
using TransitGames.UI.Maps;

namespace TransitGames.Games.RegionClaim.Maui.Pages;

public partial class RegionClaimPage : ContentPage
{
    private readonly RegionClaimViewModel _viewModel;
    private readonly IMapLayerProvider _layers;
    private readonly MemoryLayer _regions;
    private readonly MemoryLayer _labels;
    private bool _zoomed;

    public RegionClaimPage(RegionClaimViewModel viewModel, IMapLayerProvider layers)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _layers = layers;
        Map.AddLayer(_regions = layers.CreatePolygonLayer("rc-regions", MapPalette.Network));
        Map.AddLayer(_labels = layers.CreatePointLayer("rc-labels"));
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
            TrainsView.Show(_viewModel.Trains, animate: false);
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
            case nameof(RegionClaimViewModel.Shapes):
                _layers.SetRegions(_regions, _viewModel.Shapes);
                break;
            case nameof(RegionClaimViewModel.Labels):
                _layers.SetMarkers(_labels, _viewModel.Labels);
                break;
            case nameof(RegionClaimViewModel.Trains):
                TrainsView.Show(_viewModel.Trains);
                break;
        }
    }
}
