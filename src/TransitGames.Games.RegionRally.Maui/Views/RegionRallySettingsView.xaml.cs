using TransitGames.Games.RegionRally.Maui.ViewModels;

namespace TransitGames.Games.RegionRally.Maui.Views;

public partial class RegionRallySettingsView : ContentView
{
    public RegionRallySettingsView(RegionRallySettingsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
