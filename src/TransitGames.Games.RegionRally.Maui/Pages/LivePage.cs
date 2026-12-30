using TransitGames.Games.RegionRally.Maui.Services;

namespace TransitGames.Games.RegionRally.Maui.Pages;

/// <summary>A page built in code from the state of the game and built again when that changes.</summary>
public abstract class LivePage : ContentPage
{
    private readonly VerticalStackLayout _body = new() { Padding = new Thickness(16, 12, 16, 24), Spacing = 10 };
    private IDispatcherTimer? _timer;
    private string? _key;

    protected LivePage(RegionRallyController game)
    {
        Game = game;
        Style = (Style)Application.Current!.Resources["PageBackground"];
        Content = new ScrollView { Content = _body };
    }

    protected RegionRallyController Game { get; }

    /// <summary>Everything that is shown, as text: only when it differs the page is built again.</summary>
    protected abstract string KeyOf(RegionRallySession session, DateTimeOffset now);

    protected abstract IEnumerable<View> Build(RegionRallySession session, DateTimeOffset now);

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _timer ??= Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick -= OnTick;
        _timer.Tick += OnTick;
        _timer.Start();
        Refresh(force: true);
    }

    protected override void OnDisappearing()
    {
        _timer?.Stop();
        base.OnDisappearing();
    }

    protected void Refresh(bool force = false)
    {
        if (Game.Session is not { } session)
        {
            return;
        }

        var key = KeyOf(session, Game.Now);
        if (!force && key == _key)
        {
            return;
        }

        _key = key;
        _body.Clear();
        foreach (var view in Build(session, Game.Now))
        {
            _body.Add(view);
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _ = Game.SettleAsync();
        Refresh();
    }
}
