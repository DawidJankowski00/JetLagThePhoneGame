using System.ComponentModel;
using TransitGames.Games.HideAndSeek.Maui.Effects;
using TransitGames.Games.HideAndSeek.Maui.ViewModels;

namespace TransitGames.Games.HideAndSeek.Maui.Pages;

public partial class ResultsPage : ContentPage
{
    private const string ArrivalAnimation = "arrival";
    private readonly ResultsViewModel _viewModel;
    private bool _hasArrived;

    public ResultsPage(ResultsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.OnAppearing();
    }

    protected override void OnDisappearing()
    {
        _viewModel.OnDisappearing();
        base.OnDisappearing();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ResultsViewModel.Platforms))
        {
            return;
        }

        var scene = new PlatformsScene(_viewModel.Platforms) { Progress = _hasArrived ? 1 : 0 };
        Board.HeightRequest = _viewModel.Platforms.Count * PlatformsScene.RowHeight;
        Board.Drawable = scene;
        if (!_hasArrived)
        {
            // The trains drive in once; afterwards the running one moves by itself. The board may be replaced meanwhile.
            _hasArrived = true;
            new Animation(value =>
            {
                ((PlatformsScene)Board.Drawable).Progress = (float)value;
                Board.Invalidate();
            }).Commit(this, ArrivalAnimation, rate: 16, length: 1200);
        }
    }
}
