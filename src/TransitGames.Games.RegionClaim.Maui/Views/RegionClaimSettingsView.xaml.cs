using Mapsui.Layers;
using TransitGames.Games.RegionClaim.Maui.ViewModels;
using TransitGames.Geo.Areas;
using TransitGames.UI.Maps;

namespace TransitGames.Games.RegionClaim.Maui.Views;

public partial class RegionClaimSettingsView : ContentView
{
    private readonly RegionClaimSettingsViewModel _viewModel;
    private readonly IMapLayerProvider _layers;
    private readonly MemoryLayer _regions;

    public RegionClaimSettingsView(RegionClaimSettingsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
        _layers = IPlatformApplication.Current!.Services.GetRequiredService<IMapLayerProvider>();
        Preview.AddLayer(_regions = _layers.CreatePolygonLayer("rc-preview", MapPalette.Network));
        _regions.Style = null;
        Preview.Area = viewModel.Area;
        viewModel.RegionsChanged += (_, _) => MainThread.BeginInvokeOnMainThread(Draw);
        Draw();
    }

    private void Draw() => _layers.SetRegions(_regions, _viewModel.Items.Select(i =>
        new RegionShape(GeoJson.ReadPolygonal(i.Region.GeoJson), i.IsOn ? MapPalette.Station : MapPalette.StationExcluded, i.IsOn ? RegionFill.Solid : RegionFill.None)));
}
