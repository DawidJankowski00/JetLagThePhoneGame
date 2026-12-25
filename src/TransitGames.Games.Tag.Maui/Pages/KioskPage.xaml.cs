using TransitGames.Games.Tag.Maui.ViewModels;

namespace TransitGames.Games.Tag.Maui.Pages;

public partial class KioskPage : ContentPage
{
    private readonly KioskViewModel _viewModel;

    public KioskPage(KioskViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.OnAppearing();
    }
}
