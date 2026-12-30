using TransitGames.Games.StationControl.Maui.ViewModels;

namespace TransitGames.Games.StationControl.Maui.Views;

public partial class StationControlSettingsView : ContentView
{
    public StationControlSettingsView(StationControlSettingsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
