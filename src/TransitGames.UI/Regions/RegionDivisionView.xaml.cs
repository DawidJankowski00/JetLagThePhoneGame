using Mapsui.Layers;
using TransitGames.Geo.Areas;
using TransitGames.UI.Maps;

namespace TransitGames.UI.Regions;

public partial class RegionDivisionView : ContentView
{
    private readonly IMapLayerProvider _layers;
    private readonly MemoryLayer _regions;
    private RegionDivisionViewModel? _viewModel;

    public RegionDivisionView()
    {
        InitializeComponent();
        _layers = IPlatformApplication.Current!.Services.GetRequiredService<IMapLayerProvider>();
        Preview.AddLayer(_regions = _layers.CreatePolygonLayer("regions-preview", MapPalette.Network));
        _regions.Style = null; // every region brings its own
    }

    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        if (BindingContext is RegionDivisionViewModel viewModel && !ReferenceEquals(viewModel, _viewModel))
        {
            _viewModel = viewModel;
            Preview.Area = viewModel.Area;
            viewModel.RegionsChanged += (_, _) => MainThread.BeginInvokeOnMainThread(Draw);
            Draw();
        }
    }

    private void Draw() => _layers.SetRegions(_regions, _viewModel!.Items.Select(i =>
        new RegionShape(GeoJson.ReadPolygonal(i.Region.GeoJson), i.IsOn ? MapPalette.Station : MapPalette.StationExcluded, i.IsOn ? RegionFill.Solid : RegionFill.None)));
}
