using System.Windows;
using System.Windows.Media;

namespace PurgeX;

/// <summary>
/// Tema visual único: Dark Glassmorphism.
/// Fundo atmosférico escuro (gradiente + luz vermelha difusa em Theme.xaml) + superfícies de "vidro fosco"
/// (translúcido + borda branca sutil + cantos arredondados). Acento vermelho (#EF4444 / #DC2626).
/// Não há modo claro nem botão para alternar tema: a paleta escura é reaplicada na inicialização.
/// Barra lateral flutuante de vidro; item ativo com vidro branco sutil + texto/ícone vermelho (#DC2626).
/// Overlay e aviso de dispositivo ficam sempre escuros (aparecem sobre jogos).
/// Apenas visual: nenhuma chave, gate, registry ou telemetria foi alterada.
/// </summary>
public static class ThemeManager
{
    private const string Bg = "#09090B";
    private const string Panel = "#990A0A0A";      // neutral-950 / 60%
    private const string Card = "#990A0A0A";       // vidro fosco translúcido
    private const string Hover = "#1AFFFFFF";      // branco 10%
    private const string Line = "#26FFFFFF";       // border-white/15
    private const string LineStrong = "#33FFFFFF"; // border-white/20
    private const string Fg = "#FFFFFF";
    private const string Muted = "#A1A1AA";        // zinc-400
    private const string Faint = "#71717A";        // zinc-500
    private const string Accent = "#EF4444";       // red-500
    private const string OnAccent = "#FFFFFF";
    private const string AccentSoft = "#33DC2626"; // red-600 20%
    private const string AccentButton = "#DC2626"; // red-600
    private const string AccentButtonHover = "#B91C1C"; // red-700
    private const string Info = "#59C7E8"; private const string InfoSoft = "#122A33";
    private const string Warn = "#FFB347"; private const string WarnSoft = "#33260F";
    private const string Success = "#7BDE9F"; private const string SuccessSoft = "#12291C";
    private const string Ink = "#000000";
    private const string Thumb = "#3F3F46"; private const string ThumbHover = "#52525B";
    private const string SysBg = "#09090B"; private const string SysHover = "#27272A";

    private static readonly (object Key, string Color)[] Palette =
    {
        ("Bg", Bg),
        ("Panel", Panel),
        ("Card", Card),
        ("Hover", Hover),
        ("Line", Line),
        ("LineStrong", LineStrong),
        ("Fg", Fg),
        ("Muted", Muted),
        ("Faint", Faint),
        ("SidebarActiveBg", "#33FFFFFF"),
        ("SidebarActiveFg", AccentButton),
        ("SidebarRailBg", "#1AFFFFFF"),
        ("Accent", Accent),
        ("OnAccent", OnAccent),
        ("AccentSoft", AccentSoft),
        ("AccentButton", AccentButton),
        ("AccentButtonHover", AccentButtonHover),
        ("Info", Info),
        ("InfoSoft", InfoSoft),
        ("Warn", Warn),
        ("WarnSoft", WarnSoft),
        ("Success", Success),
        ("SuccessSoft", SuccessSoft),
        ("Ink", Ink),
        ("ThumbBrush", Thumb),
        ("ThumbHover", ThumbHover),
        ("ThumbDrag", Accent),
        (SystemColors.ControlBrushKey, SysBg),
        (SystemColors.HighlightBrushKey, SysHover),
        (SystemColors.InactiveSelectionHighlightBrushKey, SysHover),
    };

    public static void Apply()
    {
        var res = Application.Current.Resources;
        foreach (var (key, hex) in Palette)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            res[key] = brush; // o XAML usa DynamicResource: trocar o pincel atualiza todos os controles na hora
        }
    }
}
