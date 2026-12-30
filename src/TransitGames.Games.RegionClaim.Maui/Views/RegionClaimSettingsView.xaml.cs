using TransitGames.Games.RegionClaim.Maui.ViewModels;

namespace TransitGames.Games.RegionClaim.Maui.Views;

public partial class RegionClaimSettingsView : ContentView
{
    public RegionClaimSettingsView(RegionClaimSettingsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
