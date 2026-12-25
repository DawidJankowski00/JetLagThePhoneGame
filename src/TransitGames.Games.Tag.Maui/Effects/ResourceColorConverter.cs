using System.Globalization;

namespace TransitGames.Games.Tag.Maui.Effects;

/// <summary>The app colour with the given resource key (the legend uses the same keys as the map).</summary>
public sealed class ResourceColorConverter : IValueConverter
{
    public static ResourceColorConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string key && Application.Current?.Resources.TryGetValue(key, out var color) == true ? color : Colors.Magenta;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
