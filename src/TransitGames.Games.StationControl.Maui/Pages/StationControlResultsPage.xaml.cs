using TransitGames.Games.StationControl.Maui.Effects;
using TransitGames.Games.StationControl.Maui.ViewModels;

namespace TransitGames.Games.StationControl.Maui.Pages;

public partial class StationControlResultsPage : ContentPage
{
    private readonly StationControlResultsViewModel _viewModel;
    private readonly TrafficChart _chart = new();

    public StationControlResultsPage(StationControlResultsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        ChartView.Drawable = _chart;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.OnAppearing();
        (_chart.Points, _chart.End) = (_viewModel.History, _viewModel.End);
        if (Application.Current?.RequestedTheme != AppTheme.Dark)
        {
            // The light colours of the effects are hard to see on white.
            _chart.FirstColor = Color.FromArgb("#E08A00");
            _chart.SecondColor = Color.FromArgb("#00695C");
        }

        new Animation(t =>
        {
            _chart.Progress = (float)t;
            ChartView.Invalidate();
        }).Commit(this, "chart", rate: 16, length: 1500, easing: Easing.CubicInOut);
    }

    protected override void OnDisappearing()
    {
        this.AbortAnimation("chart");
        base.OnDisappearing();
    }
}
