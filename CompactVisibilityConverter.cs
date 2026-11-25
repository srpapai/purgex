using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace PurgeX;

/// <summary>
/// Esconde descrição/efeito/status das listas de ajustes quando o modo compacto está ligado.
/// A leitura vem de AppSettings.CompactTweaks; o valor é só preferência local, não estado de ajuste.
/// </summary>
public sealed class CompactVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}
