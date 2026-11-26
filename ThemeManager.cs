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
        ("Bg", "#08090B", "#FFFFFF"),
        ("Panel", "#0D0F13", "#F4F6F8"),
        ("Card", "#14171C", "#FFFFFF"),
        ("Hover", "#1E2229", "#E8EBEF"),
        ("Line", "#262B33", "#D3D8DF"),
        ("LineStrong", "#46505C", "#858D98"),
        ("Fg", "#F5F7FA", "#111418"),
        ("Muted", "#9AA3AF", "#3A414B"),
        ("Faint", "#848D99", "#5C6570"),
        ("Accent", "#FF5544", "#C52121"),
        ("OnAccent", "#FFFFFF", "#FFFFFF"),
        ("AccentSoft", "#2A1210", "#FBE9E7"),
        ("AccentButton", "#D93A2B", "#C52121"),
        ("AccentButtonHover", "#C93124", "#A91C1C"),
        ("Info", "#59C7E8", "#1C6E8C"),
        ("InfoSoft", "#122A33", "#E4F4FA"),
        ("Warn", "#FFB347", "#9A6200"),
        ("WarnSoft", "#33260F", "#FFF2DC"),
        ("Success", "#7BDE9F", "#2E7D4F"),
        ("SuccessSoft", "#12291C", "#E8F7EE"),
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
