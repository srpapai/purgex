using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace PurgeX;

/// <summary>
/// Temas visuais: Dark Glassmorphism (padrão) e Warm Glassmorphism.
/// ThemeManager troca os recursos DynamicResource em runtime; Overlay/avisos de dispositivo
/// permanecem escuros por conta própria. Apenas visual.
/// </summary>
public static class ThemeManager
{
    public const string Dark = "dark";
    public const string Warm = "warm";
    public const string Light = "light";
    public const string Glass = "glass";
    public const string Contrast = "contrast";

    public static string Current { get; private set; } = Dark;

    private static readonly (object Key, string Color)[] DarkPalette =
    {
        ("Bg", "#09090B"), ("Panel", "#990A0A0A"), ("Card", "#990A0A0A"),
        ("Hover", "#1AFFFFFF"), ("Line", "#26FFFFFF"), ("LineStrong", "#33FFFFFF"),
        ("Fg", "#FFFFFF"), ("Muted", "#A8A8B2"), ("Faint", "#9696A0"), ("FaintReadable", "#A6A6B0"),
        ("Accent", "#EF4444"), ("OnAccent", "#FFFFFF"), ("AccentSoft", "#33DC2626"),
        ("AccentButton", "#DC2626"), ("AccentButtonHover", "#B91C1C"),
        ("Info", "#59C7E8"), ("InfoSoft", "#122A33"),
        ("Warn", "#FFB347"), ("WarnSoft", "#33260F"),
        ("Success", "#7BDE9F"), ("SuccessSoft", "#12291C"),
        ("CatConnect", "#59C7E8"), ("CatConnectSoft", "#122A33"),
        ("CatDevices", "#A78BFA"), ("CatDevicesSoft", "#211B33"),
        ("CatWindows", "#5EEAD4"), ("CatWindowsSoft", "#0F2B2A"),
        ("CatReversible", "#F0A6CA"), ("CatReversibleSoft", "#331A28"),
        ("Ink", "#000000"), ("ThumbBrush", "#3F3F46"), ("ThumbHover", "#52525B"), ("ThumbDrag", "#EF4444"),
        ("SidebarBg", "#990A0A0A"), ("SidebarCard", "#1AFFFFFF"), ("SidebarFg", "#FFFFFF"),
        ("SidebarMuted", "#A1A1AA"), ("SidebarFaint", "#9A9AA2"), ("SidebarFaintReadable", "#9A9AA2"), ("SidebarLine", "#26FFFFFF"),
        ("SidebarHover", "#1AFFFFFF"), ("SidebarCategory", "#EF4444"),
        ("SidebarActiveBg", "#33FFFFFF"), ("SidebarActiveFg", "#DC2626"), ("SidebarRailBg", "#1AFFFFFF"),
        ("GlassFill", "#1AFFFFFF"), ("GlassFillStrong", "#24FFFFFF"),
        ("GlassStroke", "#33FFFFFF"), ("GlassHighlight", "#26FFFFFF"),
        ("RenderBackdrop", "#050505"),
        ("OverlayScrim", "#88000000"), ("OverlayPanelBg", "#C8000000"), ("OverlayPanelBorder", "#55FFFFFF"),
        ("TooltipBg", "#141416"), ("TooltipFg", "#FFFFFF"), ("TooltipBorderBrush", "#26FFFFFF"),
        (SystemColors.ControlBrushKey, "#09090B"), (SystemColors.ControlTextBrushKey, "#FFFFFF"), (SystemColors.HighlightBrushKey, "#27272A"),
        (SystemColors.InactiveSelectionHighlightBrushKey, "#27272A"),
    };

    private static readonly (object Key, string Color)[] WarmPalette =
    {
        ("Bg", "#EDE2DC"), ("Panel", "#8CFFFFFF"), ("Card", "#8CFFFFFF"),
        ("Hover", "#14000000"), ("Line", "#2E1F1A18"), ("LineStrong", "#451F1A18"),
        ("Fg", "#1F1A18"), ("Muted", "#5A504B"), ("Faint", "#6E6460"), ("FaintReadable", "#5F5550"),
        ("Accent", "#E0533C"), ("OnAccent", "#FFFFFF"), ("AccentSoft", "#1FE0533C"),
        ("AccentButton", "#E0533C"), ("AccentButtonHover", "#C83E28"),
        ("Info", "#2A7FA8"), ("InfoSoft", "#1A2A7FA8"),
        ("Warn", "#B45309"), ("WarnSoft", "#1FB45309"),
        ("Success", "#2F855A"), ("SuccessSoft", "#1A2F855A"),
        ("CatConnect", "#2A7FA8"), ("CatConnectSoft", "#1A2A7FA8"),
        ("CatDevices", "#6D5BB5"), ("CatDevicesSoft", "#1A6D5BB5"),
        ("CatWindows", "#1F7A70"), ("CatWindowsSoft", "#1A1F7A70"),
        ("CatReversible", "#A84C79"), ("CatReversibleSoft", "#1AA84C79"),
        ("Ink", "#FFFFFF"), ("ThumbBrush", "#B8AAA2"), ("ThumbHover", "#9C8D85"), ("ThumbDrag", "#E0533C"),
        ("SidebarBg", "#D93A2D28"), ("SidebarCard", "#33FFFFFF"), ("SidebarFg", "#F5EDE8"),
        ("SidebarMuted", "#C9BBB2"), ("SidebarFaint", "#9A9AA2"), ("SidebarFaintReadable", "#C9BBB2"), ("SidebarLine", "#26FFFFFF"),
        ("SidebarHover", "#1AFFFFFF"), ("SidebarCategory", "#D8CFC7"),
        ("SidebarActiveBg", "#E0533C"), ("SidebarActiveFg", "#FFFFFF"), ("SidebarRailBg", "#CC352922"),
        ("GlassFill", "#1AFFFFFF"), ("GlassFillStrong", "#33FFFFFF"),
        ("GlassStroke", "#26FFFFFF"), ("GlassHighlight", "#26FFFFFF"),
        ("RenderBackdrop", "#DFC7BC"),
        ("OverlayScrim", "#88000000"), ("OverlayPanelBg", "#C8000000"), ("OverlayPanelBorder", "#55FFFFFF"),
        ("TooltipBg", "#141416"), ("TooltipFg", "#FFFFFF"), ("TooltipBorderBrush", "#26FFFFFF"),
        (SystemColors.ControlBrushKey, "#EDE2DC"), (SystemColors.ControlTextBrushKey, "#1F1A18"), (SystemColors.HighlightBrushKey, "#E5D5CD"),
        (SystemColors.InactiveSelectionHighlightBrushKey, "#E5D5CD"),
    };

    private static readonly (object Key, string Color)[] LightPalette =
    {
        ("Bg", "#F3F4F6"), ("Panel", "#E6FFFFFF"), ("Card", "#F2FFFFFF"),
        ("Hover", "#14000000"), ("Line", "#26000000"), ("LineStrong", "#33000000"),
        ("Fg", "#111827"), ("Muted", "#4B5563"), ("Faint", "#667085"), ("FaintReadable", "#5C6675"),
        ("Accent", "#DC2626"), ("OnAccent", "#FFFFFF"), ("AccentSoft", "#1ADC2626"),
        ("AccentButton", "#DC2626"), ("AccentButtonHover", "#B91C1C"),
        ("Info", "#2563EB"), ("InfoSoft", "#1A2563EB"),
        ("Warn", "#B45309"), ("WarnSoft", "#1FB45309"),
        ("Success", "#15803D"), ("SuccessSoft", "#1A15803D"),
        ("CatConnect", "#2563EB"), ("CatConnectSoft", "#1A2563EB"),
        ("CatDevices", "#7C3AED"), ("CatDevicesSoft", "#1A7C3AED"),
        ("CatWindows", "#0F766E"), ("CatWindowsSoft", "#1A0F766E"),
        ("CatReversible", "#BE185D"), ("CatReversibleSoft", "#1ABE185D"),
        ("Ink", "#FFFFFF"), ("ThumbBrush", "#9CA3AF"), ("ThumbHover", "#6B7280"), ("ThumbDrag", "#DC2626"),
        ("SidebarBg", "#EAF3F4F6"), ("SidebarCard", "#CCFFFFFF"), ("SidebarFg", "#111827"),
        ("SidebarMuted", "#4B5563"), ("SidebarFaint", "#6B7280"), ("SidebarFaintReadable", "#6B7280"), ("SidebarLine", "#1A000000"),
        ("SidebarHover", "#14000000"), ("SidebarCategory", "#DC2626"),
        ("SidebarActiveBg", "#1ADC2626"), ("SidebarActiveFg", "#B91C1C"), ("SidebarRailBg", "#14000000"),
        ("GlassFill", "#CCFFFFFF"), ("GlassFillStrong", "#E6FFFFFF"),
        ("GlassStroke", "#26000000"), ("GlassHighlight", "#14000000"),
        ("RenderBackdrop", "#E5E7EB"),
        ("OverlayScrim", "#88000000"), ("OverlayPanelBg", "#C8000000"), ("OverlayPanelBorder", "#55FFFFFF"),
        ("TooltipBg", "#111827"), ("TooltipFg", "#FFFFFF"), ("TooltipBorderBrush", "#26000000"),
        (SystemColors.ControlBrushKey, "#F3F4F6"), (SystemColors.ControlTextBrushKey, "#111827"), (SystemColors.HighlightBrushKey, "#E5E7EB"),
        (SystemColors.InactiveSelectionHighlightBrushKey, "#E5E7EB"),
    };

    private static readonly (object Key, string Color)[] GlassPalette =
    {
        ("Bg", "#0A1018"), ("Panel", "#3D1A2636"), ("Card", "#441C2A3A"),
        ("Hover", "#2AFFFFFF"), ("Line", "#44B8D4F0"), ("LineStrong", "#66D6ECFF"),
        ("Fg", "#F7FAFF"), ("Muted", "#CBD6E3"), ("Faint", "#A7B6C8"), ("FaintReadable", "#B8C7D8"),
        ("Accent", "#7DD3FC"), ("OnAccent", "#07131A"), ("AccentSoft", "#2A7DD3FC"),
        ("AccentButton", "#38BDF8"), ("AccentButtonHover", "#0EA5E9"),
        ("Info", "#7DD3FC"), ("InfoSoft", "#1F2C4860"),
        ("Warn", "#FCD34D"), ("WarnSoft", "#333A2A10"),
        ("Success", "#86EFAC"), ("SuccessSoft", "#1F204033"),
        ("CatConnect", "#7DD3FC"), ("CatConnectSoft", "#1F2C4860"),
        ("CatDevices", "#C4B5FD"), ("CatDevicesSoft", "#2A243A55"),
        ("CatWindows", "#5EEAD4"), ("CatWindowsSoft", "#1F1A3A38"),
        ("CatReversible", "#F9A8D4"), ("CatReversibleSoft", "#2F3A1E33"),
        ("Ink", "#000000"), ("ThumbBrush", "#6A7F99"), ("ThumbHover", "#8CA4BE"), ("ThumbDrag", "#7DD3FC"),
        ("SidebarBg", "#4415202F"), ("SidebarCard", "#2AFFFFFF"), ("SidebarFg", "#F7FAFF"),
        ("SidebarMuted", "#CBD6E3"), ("SidebarFaint", "#B2C1D2"), ("SidebarFaintReadable", "#CBD6E3"), ("SidebarLine", "#44B8D4F0"),
        ("SidebarHover", "#26FFFFFF"), ("SidebarCategory", "#7DD3FC"),
        ("SidebarActiveBg", "#3D7DD3FC"), ("SidebarActiveFg", "#D6F1FF"), ("SidebarRailBg", "#2A15202F"),
        ("GlassFill", "#26FFFFFF"), ("GlassFillStrong", "#3DFFFFFF"),
        ("GlassStroke", "#55CFE6FF"), ("GlassHighlight", "#40FFFFFF"),
        ("RenderBackdrop", "#081018"),
        ("OverlayScrim", "#88000000"), ("OverlayPanelBg", "#D10A1018"), ("OverlayPanelBorder", "#66CFE6FF"),
        ("TooltipBg", "#1A2433"), ("TooltipFg", "#F7FAFF"), ("TooltipBorderBrush", "#55CFE6FF"),
        (SystemColors.ControlBrushKey, "#0A1018"), (SystemColors.ControlTextBrushKey, "#F7FAFF"), (SystemColors.HighlightBrushKey, "#223247"),
        (SystemColors.InactiveSelectionHighlightBrushKey, "#223247"),
    };

    public static string CurrentAccent { get; private set; } = "red";

    public static readonly (string Id, string Name, string Color)[] AccentOptions =
    {
        ("red", "Vermelho", "#DC2626"),
        ("green", "Verde", "#16A34A"),
        ("blue", "Azul", "#2563EB"),
        ("purple", "Roxo", "#7C3AED"),
        ("orange", "Laranja", "#EA580C"),
    };

    private static readonly (object Key, string Color)[] ContrastPalette =
    {
        ("Bg", "#000000"), ("Panel", "#F2000000"), ("Card", "#F5000000"),
        ("Hover", "#33FFFFFF"), ("Line", "#FFFFFFFF"), ("LineStrong", "#FFFFFFFF"),
        ("Fg", "#FFFFFF"), ("Muted", "#FFFFFF"), ("Faint", "#F0F0F0"), ("FaintReadable", "#FFFFFF"),
        ("Accent", "#00FFFF"), ("OnAccent", "#000000"), ("AccentSoft", "#3300FFFF"),
        ("AccentButton", "#00FFFF"), ("AccentButtonHover", "#FFFF00"),
        ("Info", "#00FFFF"), ("InfoSoft", "#1A00FFFF"),
        ("Warn", "#FFFF00"), ("WarnSoft", "#33FFFF00"),
        ("Success", "#00FF00"), ("SuccessSoft", "#1A00FF00"),
        ("CatConnect", "#00FFFF"), ("CatConnectSoft", "#1A00FFFF"),
        ("CatDevices", "#FF80FF"), ("CatDevicesSoft", "#33FF80FF"),
        ("CatWindows", "#7CFF7C"), ("CatWindowsSoft", "#1A7CFF7C"),
        ("CatReversible", "#FFB3FF"), ("CatReversibleSoft", "#33FFB3FF"),
        ("Ink", "#000000"), ("ThumbBrush", "#FFFFFF"), ("ThumbHover", "#FFFF00"), ("ThumbDrag", "#00FFFF"),
        ("SidebarBg", "#F5000000"), ("SidebarCard", "#1AFFFFFF"), ("SidebarFg", "#FFFFFF"),
        ("SidebarMuted", "#FFFFFF"), ("SidebarFaint", "#F0F0F0"), ("SidebarFaintReadable", "#FFFFFF"), ("SidebarLine", "#FFFFFFFF"),
        ("SidebarHover", "#33FFFFFF"), ("SidebarCategory", "#00FFFF"),
        ("SidebarActiveBg", "#00FFFF"), ("SidebarActiveFg", "#000000"), ("SidebarRailBg", "#33FFFFFF"),
        ("GlassFill", "#F2000000"), ("GlassFillStrong", "#FF000000"),
        ("GlassStroke", "#FFFFFFFF"), ("GlassHighlight", "#FFFFFFFF"),
        ("RenderBackdrop", "#000000"),
        ("OverlayScrim", "#CC000000"), ("OverlayPanelBg", "#F5000000"), ("OverlayPanelBorder", "#FFFFFFFF"),
        ("TooltipBg", "#000000"), ("TooltipFg", "#FFFFFF"), ("TooltipBorderBrush", "#FFFFFFFF"),
        (SystemColors.ControlBrushKey, "#000000"), (SystemColors.ControlTextBrushKey, "#FFFFFF"), (SystemColors.HighlightBrushKey, "#00FFFF"),
        (SystemColors.InactiveSelectionHighlightBrushKey, "#333333"),
    };

    public static bool IsGlass => Current == Glass;
    public static bool IsContrast => Current == Contrast;
    public static bool IsLight => Current == Light || Current == Warm;

    public static void Apply(string? theme = null, string? accent = null)
    {
        var tname = (theme ?? Current).Trim().ToLowerInvariant();
        Current = tname == Warm ? Warm
            : tname == Light || tname == "claro" ? Light
            : tname == Glass || tname == "vidro" ? Glass
            : tname == Contrast || tname == "contraste" || tname == "alto-contraste" || tname == "altocontraste" ? Contrast
            : Dark;
        var aname = (accent ?? CurrentAccent).Trim().ToLowerInvariant();
        CurrentAccent = AccentOptions.Any(a => a.Id == aname) ? aname : "red";
        var res = Application.Current.Resources;
        var palette = Current == Warm ? WarmPalette : Current == Light ? LightPalette : Current == Glass ? GlassPalette : Current == Contrast ? ContrastPalette : DarkPalette;
        foreach (var (key, hex) in palette)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            res[key] = brush;
        }
        res["BgGradient"] = Current == Warm ? CreateWarmBg() : Current == Light ? CreateLightBg() : Current == Glass ? CreateGlassBg() : Current == Contrast ? CreateContrastBg() : CreateDarkBg();
        ApplyAccent(res);
    }

    private static void ApplyAccent(ResourceDictionary res)
    {
        var opt = AccentOptions.FirstOrDefault(a => a.Id == CurrentAccent);
        if (opt.Id == null) opt = AccentOptions[0];
        var accent = (Color)ColorConverter.ConvertFromString(opt.Color);
        Color Soft(byte a) => Color.FromArgb(a, accent.R, accent.G, accent.B);
        Color Mix(Color a, Color b, double t) => Color.FromRgb(
            (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        var hover = Mix(accent, Colors.Black, 0.18);
        bool light = IsLight;
        bool contrast = IsContrast;

        void Set(object key, Color c) { var b = new SolidColorBrush(c); b.Freeze(); res[key] = b; }
        if (contrast)
        {
            // Alto contraste: mantém cores fixas para legibilidade máxima.
            Set("Accent", (Color)ColorConverter.ConvertFromString("#00FFFF"));
            Set("AccentSoft", (Color)ColorConverter.ConvertFromString("#3300FFFF"));
            Set("AccentButton", (Color)ColorConverter.ConvertFromString("#00FFFF"));
            Set("AccentButtonHover", (Color)ColorConverter.ConvertFromString("#FFFF00"));
            Set("SidebarCategory", (Color)ColorConverter.ConvertFromString("#00FFFF"));
            Set("SidebarActiveBg", (Color)ColorConverter.ConvertFromString("#00FFFF"));
            Set("SidebarActiveFg", (Color)ColorConverter.ConvertFromString("#000000"));
            Set("ThumbDrag", (Color)ColorConverter.ConvertFromString("#00FFFF"));
            return;
        }
        Set("Accent", accent);
        Set("AccentSoft", Soft(light ? (byte)0x1A : (byte)0x33));
        Set("AccentButton", accent);
        Set("AccentButtonHover", hover);
        Set("SidebarCategory", light ? accent : accent);
        Set("SidebarActiveBg", light ? Soft(0x1A) : Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
        Set("SidebarActiveFg", light ? hover : accent);
        Set("ThumbDrag", accent);
    }

    private static Brush CreateDarkBg()
    {
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString("#D909090B"),
            (Color)ColorConverter.ConvertFromString("#CC18181B"), new Point(0, 0), new Point(0, 1)),
            null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        g.Children.Add(new GeometryDrawing(new RadialGradientBrush
        {
            Center = new Point(0.12, 0.08), GradientOrigin = new Point(0.12, 0.08), RadiusX = 0.55, RadiusY = 0.55,
            GradientStops = { new GradientStop((Color)ColorConverter.ConvertFromString("#247F1D1D"), 0), new GradientStop((Color)ColorConverter.ConvertFromString("#007F1D1D"), 1) }
        }, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        g.Children.Add(new GeometryDrawing(new RadialGradientBrush
        {
            Center = new Point(0.9, 0.95), GradientOrigin = new Point(0.9, 0.95), RadiusX = 0.5, RadiusY = 0.5,
            GradientStops = { new GradientStop((Color)ColorConverter.ConvertFromString("#1A7F1D1D"), 0), new GradientStop((Color)ColorConverter.ConvertFromString("#007F1D1D"), 1) }
        }, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        var b = new DrawingBrush(g) { Stretch = Stretch.Fill, TileMode = TileMode.None };
        b.Freeze(); return b;
    }

    private static Brush CreateWarmBg()
    {
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString("#F2E8E2"),
            (Color)ColorConverter.ConvertFromString("#DFC7BC"), new Point(0, 0), new Point(1, 1)),
            null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        g.Children.Add(new GeometryDrawing(new RadialGradientBrush
        {
            Center = new Point(0.15, 0.1), GradientOrigin = new Point(0.15, 0.1), RadiusX = 0.55, RadiusY = 0.55,
            GradientStops = { new GradientStop((Color)ColorConverter.ConvertFromString("#33E0533C"), 0), new GradientStop((Color)ColorConverter.ConvertFromString("#00E0533C"), 1) }
        }, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        g.Children.Add(new GeometryDrawing(new RadialGradientBrush
        {
            Center = new Point(0.9, 0.92), GradientOrigin = new Point(0.9, 0.92), RadiusX = 0.5, RadiusY = 0.5,
            GradientStops = { new GradientStop((Color)ColorConverter.ConvertFromString("#22C83E28"), 0), new GradientStop((Color)ColorConverter.ConvertFromString("#00C83E28"), 1) }
        }, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        var b = new DrawingBrush(g) { Stretch = Stretch.Fill, TileMode = TileMode.None };
        b.Freeze(); return b;
    }

    private static Brush CreateLightBg()
    {
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString("#F8FAFC"),
            (Color)ColorConverter.ConvertFromString("#E5E7EB"), new Point(0, 0), new Point(0, 1)),
            null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        g.Children.Add(new GeometryDrawing(new RadialGradientBrush
        {
            Center = new Point(0.12, 0.08), GradientOrigin = new Point(0.12, 0.08), RadiusX = 0.55, RadiusY = 0.55,
            GradientStops = { new GradientStop((Color)ColorConverter.ConvertFromString("#1ADC2626"), 0), new GradientStop((Color)ColorConverter.ConvertFromString("#00DC2626"), 1) }
        }, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        var b = new DrawingBrush(g) { Stretch = Stretch.Fill, TileMode = TileMode.None };
        b.Freeze(); return b;
    }

    private static Brush CreateGlassBg()
    {
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString("#CC0B1420"),
            (Color)ColorConverter.ConvertFromString("#CC16263A"), new Point(0, 0), new Point(1, 1)),
            null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        g.Children.Add(new GeometryDrawing(new RadialGradientBrush
        {
            Center = new Point(0.18, 0.12), GradientOrigin = new Point(0.18, 0.12), RadiusX = 0.60, RadiusY = 0.60,
            GradientStops = { new GradientStop((Color)ColorConverter.ConvertFromString("#447DD3FC"), 0), new GradientStop((Color)ColorConverter.ConvertFromString("#007DD3FC"), 1) }
        }, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        g.Children.Add(new GeometryDrawing(new RadialGradientBrush
        {
            Center = new Point(0.85, 0.18), GradientOrigin = new Point(0.85, 0.18), RadiusX = 0.45, RadiusY = 0.45,
            GradientStops = { new GradientStop((Color)ColorConverter.ConvertFromString("#335EEAD4"), 0), new GradientStop((Color)ColorConverter.ConvertFromString("#005EEAD4"), 1) }
        }, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        g.Children.Add(new GeometryDrawing(new RadialGradientBrush
        {
            Center = new Point(0.75, 0.88), GradientOrigin = new Point(0.75, 0.88), RadiusX = 0.55, RadiusY = 0.55,
            GradientStops = { new GradientStop((Color)ColorConverter.ConvertFromString("#22A78BFA"), 0), new GradientStop((Color)ColorConverter.ConvertFromString("#00A78BFA"), 1) }
        }, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        var b = new DrawingBrush(g) { Stretch = Stretch.Fill, TileMode = TileMode.None };
        b.Freeze(); return b;
    }

    private static Brush CreateContrastBg()
    {
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#000000")),
            null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        var b = new DrawingBrush(g) { Stretch = Stretch.Fill, TileMode = TileMode.None };
        b.Freeze(); return b;
    }
}
