using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace PurgeX;

/// <summary>true → Visible, false → Collapsed.</summary>
public sealed class GlassyBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is Visibility.Visible;
}

/// <summary>Item selecionado → cor de destaque; senão herda (UnsetValue).</summary>
public sealed class GlassySelectedToAccentConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is true && Application.Current?.TryFindResource("Accent") is Brush accent)
            return accent;
        return DependencyProperty.UnsetValue;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}
