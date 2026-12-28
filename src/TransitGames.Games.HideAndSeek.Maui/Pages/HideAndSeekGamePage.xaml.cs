using System.ComponentModel;
using Mapsui.Layers;
using NetTopologySuite.Geometries;
using TransitGames.Games.HideAndSeek.Maui.Services;
using TransitGames.Games.HideAndSeek.Maui.ViewModels;
using TransitGames.UI.Effects;
using TransitGames.UI.Maps;

namespace TransitGames.Games.HideAndSeek.Maui.Pages;

public partial class HideAndSeekGamePage : ContentPage
{
    private const string RadarAnimation = "radar";
    private static readonly TimeSpan ShadeFrame = TimeSpan.FromMilliseconds(70);

    private readonly HideAndSeekGameViewModel _viewModel;
    private readonly HideAndSeekController _game;
    private readonly IMapLayerProvider _layers;
    private readonly MemoryLayer _possibleLayer;
    private readonly MemoryLayer _eliminatedLayer;
    private readonly MemoryLayer _hiderZoneLayer;
    private readonly MemoryLayer _radarLayer;
    private bool _zoomed;

    public HideAndSeekGamePage(HideAndSeekGameViewModel viewModel, HideAndSeekController game, IMapLayerProvider layers)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _game = game;
        _layers = layers;

        // Game layers sit between the game area and the stations.
        Map.AddLayer(_possibleLayer = layers.CreatePolygonLayer("hs-possible", MapPalette.HidingZone));
        Map.AddLayer(_eliminatedLayer = layers.CreatePolygonLayer("hs-eliminated", MapPalette.EliminatedArea));
        Map.AddLayer(_hiderZoneLayer = layers.CreatePolygonLayer("hs-hider-zone", MapPalette.HidingZone, MapPalette.OwnPosition));
        Map.AddLayer(_radarLayer = layers.CreatePolygonLayer("hs-radar", MapPalette.Teammate, MapPalette.Teammate, outlineWidth: 4, fillAlpha: 0.12));
        var effects = new EffectsView();
        EffectsHost.Add(effects);
        viewModel.Effects = effects;
        viewModel.SweepShade = SweepShadeAsync;
        viewModel.PulseRadar = PulseRadarAsync;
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
            case nameof(HideAndSeekGameViewModel.PossibleArea):
                _layers.SetPolygon(_possibleLayer, _viewModel.PossibleArea);
                break;
            case nameof(HideAndSeekGameViewModel.HiderZone):
                _layers.SetPolygon(_hiderZoneLayer, _viewModel.HiderZone);
                break;
        }
    }

    private async Task SweepShadeAsync(IReadOnlyList<Geometry> frames)
    {
        if (frames.Count == 0)
        {
            _layers.SetPolygon(_eliminatedLayer, null);
            return;
        }

        foreach (var frame in frames)
        {
            _layers.SetPolygon(_eliminatedLayer, frame);
            if (!ReferenceEquals(frame, frames[^1]))
            {
                await Task.Delay(ShadeFrame);
            }
        }
    }

    /// <summary>A ring grows from the seekers and stops at the radius of the question.</summary>
    private async Task PulseRadarAsync(RadarPulse pulse)
    {
        var done = new TaskCompletionSource();
        new Animation(t => _layers.SetPolygon(_radarLayer, _game.Circle(pulse.Center, Math.Max(1, pulse.RadiusMeters * t))))
            .Commit(this, RadarAnimation, rate: 40, length: 1100, easing: Easing.CubicOut, finished: (_, _) => done.TrySetResult());
        await done.Task;
        await Task.Delay(500);
        _layers.SetPolygon(_radarLayer, null);
    }
}
