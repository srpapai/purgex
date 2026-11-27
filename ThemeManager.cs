using System.Windows;
using System.Windows.Media;

namespace PurgeX;

/// <summary>
/// Tema visual: Dark Glassmorphism, nos DOIS modos.
/// Fundo atmosférico escuro (gradiente + luz vermelha difusa em Theme.xaml) + superfícies de "vidro fosco"
/// (translúcido + borda branca sutil + cantos arredondados). Acento vermelho (#EF4444 / #DC2626) nos dois modos.
/// Modo ESCURO (light=false, padrão): vidro escuro translúcido + texto branco.
/// Modo CLARO (light=true): vidro claro translúcido + texto escuro, mantendo o mesmo layout e vermelho.
/// Barra lateral flutuante de vidro; item ativo com vidro branco sutil + texto/ícone vermelho (#DC2626).
/// Troca entre modos substituindo os pincéis da paleta (Theme.xaml); o XAML usa DynamicResource,
/// então a troca vale na hora, sem recarregar janelas. Overlay e aviso de dispositivo ficam sempre escuros
/// (aparecem sobre jogos). Apenas visual: nenhuma chave removida, nenhuma lógica alterada.
/// </summary>
public static class ThemeManager
{
    public static bool IsLight { get; private set; }

    // ---- Modo ESCURO (vidro escuro translúcido; alpha em #AARRGGBB) ----
    private const string D_Bg = "#09090B";
    private const string D_Panel = "#990A0A0A";   // neutral-950 / 60%
    private const string D_Card = "#990A0A0A";    // vidro fosco translúcido
    private const string D_Hover = "#1AFFFFFF";   // branco 10%
    private const string D_Line = "#26FFFFFF";    // border-white/15
    private const string D_LineStrong = "#33FFFFFF"; // border-white/20
    private const string D_Fg = "#FFFFFF";
    private const string D_Muted = "#A1A1AA";     // zinc-400
    private const string D_Faint = "#71717A";     // zinc-500
    private const string D_AccentSoft = "#33DC2626"; // red-600 20%
    private const string D_Info = "#59C7E8"; private const string D_InfoSoft = "#122A33";
    private const string D_Warn = "#FFB347"; private const string D_WarnSoft = "#33260F";
    private const string D_Success = "#7BDE9F"; private const string D_SuccessSoft = "#12291C";
    private const string D_Ink = "#000000";
    private const string D_Thumb = "#3F3F46"; private const string D_ThumbHover = "#52525B";
    private const string D_SysBg = "#09090B"; private const string D_SysHover = "#27272A";

    // ---- Modo CLARO (vidro claro translúcido; mantém 2 modos + nada quebra) ----
    private const string L_Bg = "#F4F6FA";
    private const string L_Panel = "#B3FFFFFF";   // branco ~70%
    private const string L_Card = "#B3FFFFFF";
    private const string L_Hover = "#140F172A";   // slate 8%
    private const string L_Line = "#1A0F172A";    // slate 10%
    private const string L_LineStrong = "#330F172A";
    private const string L_Fg = "#0F172A";
    private const string L_Muted = "#64748B";
    private const string L_Faint = "#94A3B8";
    private const string L_AccentSoft = "#33DC2626";
    private const string L_Info = "#1C6E8C"; private const string L_InfoSoft = "#E4F4FA";
    private const string L_Warn = "#9A6200"; private const string L_WarnSoft = "#FFF2DC";
    private const string L_Success = "#2E7D4F"; private const string L_SuccessSoft = "#E8F7EE";
    private const string L_Ink = "#FFFFFF";
    private const string L_Thumb = "#CBD5E1"; private const string L_ThumbHover = "#94A3B8";
    private const string L_SysBg = "#F4F6FA"; private const string L_SysHover = "#F1F5F9";

    // ---- Vermelho (igual nos dois modos) ----
    private const string Accent = "#EF4444";       // red-500
    private const string AccentButton = "#DC2626"; // red-600
    private const string AccentButtonHover = "#B91C1C"; // red-700

    private static readonly (object Key, string Dark, string Light)[] Palette =
    {
        ("Bg", D_Bg, L_Bg),
        ("Panel", D_Panel, L_Panel),
        ("Card", D_Card, L_Card),
        ("Hover", D_Hover, L_Hover),
        ("Line", D_Line, L_Line),
        ("LineStrong", D_LineStrong, L_LineStrong),
        ("Fg", D_Fg, L_Fg),
        ("Muted", D_Muted, L_Muted),
        ("Faint", D_Faint, L_Faint),
        ("SidebarActiveBg", "#33FFFFFF", "#FFFFFF"),
        ("SidebarRailBg", "#1AFFFFFF", "#1A0F172A"),
        ("Accent", Accent, Accent),
        ("OnAccent", "#FFFFFF", "#FFFFFF"),
        ("AccentSoft", D_AccentSoft, L_AccentSoft),
        ("AccentButton", AccentButton, AccentButton),
        ("AccentButtonHover", AccentButtonHover, AccentButtonHover),
        ("Info", D_Info, L_Info),
        ("InfoSoft", D_InfoSoft, L_InfoSoft),
        ("Warn", D_Warn, L_Warn),
        ("WarnSoft", D_WarnSoft, L_WarnSoft),
        ("Success", D_Success, L_Success),
        ("SuccessSoft", D_SuccessSoft, L_SuccessSoft),
        ("Ink", D_Ink, L_Ink),
        ("ThumbBrush", D_Thumb, L_Thumb),
        ("ThumbHover", D_ThumbHover, L_ThumbHover),
        ("ThumbDrag", "#EF4444", "#EF4444"),
        (SystemColors.ControlBrushKey, D_SysBg, L_SysBg),
        (SystemColors.HighlightBrushKey, D_SysHover, L_SysHover),
        (SystemColors.InactiveSelectionHighlightBrushKey, D_SysHover, L_SysHover),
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
