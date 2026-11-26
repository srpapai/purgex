using System.Windows;
using System.Windows.Media;

namespace PurgeX;

/// <summary>
/// Troca entre modo escuro e claro substituindo os pincéis da paleta (Theme.xaml). O XAML os referencia com DynamicResource,
/// então a troca vale na hora, sem recarregar janelas. Overlay e aviso de dispositivo ficam sempre escuros (aparecem sobre jogos).
/// </summary>
public static class ThemeManager
{
    public static bool IsLight { get; private set; }

    private static readonly (object Key, string Dark, string Light)[] Palette =
    {
        ("Bg", "#050505", "#FFFFFF"),
        ("Panel", "#0A0A0A", "#F4F4F4"),
        ("Card", "#121212", "#FFFFFF"),
        ("Hover", "#1C1C1C", "#E8E8E8"),
        ("Line", "#242424", "#D0D0D0"),
        ("LineStrong", "#444444", "#858585"),
        ("Fg", "#F7F7F7", "#111111"),
        ("Muted", "#9A9A9A", "#3A3A3A"),
        ("Faint", "#7A7A7A", "#5C5C5C"),
        ("Accent", "#FF5544", "#C52121"),
        ("OnAccent", "#FFFFFF", "#FFFFFF"),
        ("AccentSoft", "#2A1210", "#FBE9E7"),
        ("Ink", "#000000", "#FFFFFF"),
        ("ThumbBrush", "#2E2E2E", "#CFCFCF"),
        ("ThumbHover", "#6A6A6A", "#A5A5A5"),
        ("ThumbDrag", "#9A9A9A", "#7A7A7A"),
        (SystemColors.ControlBrushKey, "#050505", "#FFFFFF"),
        (SystemColors.HighlightBrushKey, "#1C1C1C", "#E8E8E8"),
        (SystemColors.InactiveSelectionHighlightBrushKey, "#1C1C1C", "#E8E8E8"),
    };

    public static void Apply(bool light)
    {
        IsLight = light;
        var res = Application.Current.Resources;
        foreach (var (key, dark, lightHex) in Palette)
        {
            var color = (Color)ColorConverter.ConvertFromString(light ? lightHex : dark);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            res[key] = brush; // o XAML usa DynamicResource: trocar o pincel atualiza todos os controles na hora
        }
    }
}
