using System.ComponentModel;
using Mapsui.Layers;
using TransitGames.Games.Tag.Maui.Effects;
using TransitGames.Games.Tag.Maui.ViewModels;
using TransitGames.UI.Maps;

namespace TransitGames.Games.Tag.Maui.Pages;

public partial class TagGamePage : ContentPage
{
    private readonly TagGameViewModel _viewModel;
    private readonly IMapLayerProvider _layers;
    private readonly MemoryLayer _markersLayer;
    private readonly Dictionary<string, MemoryLayer> _zoneLayers = [];
    private bool _zoomed;

    public TagGamePage(TagGameViewModel viewModel, IMapLayerProvider layers)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _layers = layers;

        // Win zones at the bottom, one layer per player colour.
        foreach (var color in MapPalette.PlayerColors)
        {
            Map.AddLayer(_zoneLayers[color] = layers.CreatePolygonLayer("tag-zone-" + color, color, color, outlineWidth: 1.5, fillAlpha: 0.16));
        }

        // Start point and destinations sit between the game area and the stations.
        Map.AddLayer(_markersLayer = layers.CreatePointLayer("tag-destinations"));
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
            case nameof(TagGameViewModel.Markers):
                _layers.SetMarkers(_markersLayer, _viewModel.Markers);
                break;
            case nameof(TagGameViewModel.Zones):
                // More than six players share colours, and so layers.
                foreach (var (color, layer) in _zoneLayers)
                {
                    var zones = _viewModel.Zones.Where(z => z.ColorKey == color).Select(z => z.Wgs84).ToArray();
                    _layers.SetPolygon(layer, zones.Length == 0 ? null : zones[0].Factory.CreateGeometryCollection(zones));
                }

                break;
            case nameof(TagGameViewModel.GoalProgress):
                _ = GoalBar.ProgressTo(_viewModel.GoalProgress, 600, Easing.CubicOut);
                break;
        }
    }
}
