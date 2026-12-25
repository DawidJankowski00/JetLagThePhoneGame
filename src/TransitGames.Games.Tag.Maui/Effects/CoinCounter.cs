using System.Globalization;

namespace TransitGames.Games.Tag.Maui.Effects;

/// <summary>A balance that counts to its new value, with the difference floating up beside it.</summary>
public sealed class CoinCounter : ContentView
{
    public static readonly BindableProperty ValueProperty = BindableProperty.Create(
        nameof(Value), typeof(int?), typeof(CoinCounter), propertyChanged: (b, o, n) => ((CoinCounter)b).OnChanged((int?)o, (int?)n));

    private readonly Label _amount = new() { FontSize = 24, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
    private readonly Label _change = new() { FontSize = 16, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center, Opacity = 0 };

    public CoinCounter() =>
        Content = new HorizontalStackLayout { Spacing = 8, Children = { new Label { Text = "🪙", FontSize = 20, VerticalOptions = LayoutOptions.Center }, _amount, _change } };

    /// <summary>Null until the game has started.</summary>
    public int? Value
    {
        get => (int?)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    private async void OnChanged(int? from, int? to)
    {
        this.AbortAnimation("count");
        if (from is not { } start || to is not { } end)
        {
            Show(to ?? 0);
            return;
        }

        new Animation(v => Show((int)Math.Round(v)), start, end)
            .Commit(this, "count", rate: 30, length: 700, easing: Easing.CubicOut, finished: (_, _) => Show(Value ?? end));
        _change.CancelAnimations();
        _change.Text = end > start ? $"+{end - start}" : $"−{start - end}";
        _change.TextColor = end > start ? EffectColors.Challenge : EffectColors.Coral;
        _change.Opacity = 1;
        _change.TranslationY = 0;
        await Task.WhenAll(_change.TranslateToAsync(0, -16, 1300, Easing.CubicOut), _change.FadeToAsync(0, 1300, Easing.CubicIn));
    }

    private void Show(int amount) => _amount.Text = amount.ToString("N0", CultureInfo.CurrentCulture);
}
