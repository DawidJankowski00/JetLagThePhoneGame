using TransitGames.UI.Effects;

namespace TransitGames.Games.RegionClaim.Maui.Views;

/// <summary>The station clock for lists: shows the share of the time left.</summary>
public sealed class ClockView : GraphicsView
{
    public static readonly BindableProperty LeftProperty = BindableProperty.Create(nameof(Left), typeof(double), typeof(ClockView), 1.0, propertyChanged: (b, _, _) => ((ClockView)b).Update());

    public static readonly BindableProperty IsLastMinuteProperty = BindableProperty.Create(nameof(IsLastMinute), typeof(bool), typeof(ClockView), false, propertyChanged: (b, _, _) => ((ClockView)b).Update());

    private readonly ClockDrawable _clock = new();

    public ClockView()
    {
        Drawable = _clock;
        InputTransparent = true;
    }

    public double Left
    {
        get => (double)GetValue(LeftProperty);
        set => SetValue(LeftProperty, value);
    }

    public bool IsLastMinute
    {
        get => (bool)GetValue(IsLastMinuteProperty);
        set => SetValue(IsLastMinuteProperty, value);
    }

    private void Update()
    {
        (_clock.Left, _clock.IsLastMinute) = (Left, IsLastMinute);
        Invalidate();
    }
}
