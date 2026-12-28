using TransitGames.Games.HideAndSeek.Maui.Services;

namespace TransitGames.Games.HideAndSeek.Maui.ViewModels;

/// <summary>Refreshes a screen every second and whenever the game changes, while the screen is shown.</summary>
internal sealed class PageTicker(HideAndSeekController game, Action onSecond, Action onChanged)
{
    private IDispatcherTimer? _timer;
    private HideAndSeekSession? _session;

    public void Start()
    {
        Stop();
        _session = game.Session;
        if (_session is not null)
        {
            _session.StateChanged += OnStateChanged;
        }

        _timer ??= Application.Current!.Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += OnTick;
        _timer.Start();
        onChanged();
    }

    public void Stop()
    {
        if (_timer is not null)
        {
            _timer.Tick -= OnTick;
            _timer.Stop();
        }

        if (_session is not null)
        {
            _session.StateChanged -= OnStateChanged;
            _session = null;
        }
    }

    private void OnTick(object? sender, EventArgs e) => onSecond();

    private void OnStateChanged(object? sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (_session is not null)
        {
            onChanged();
        }
    });
}
