using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace PurgeX;

/// <summary>
/// Menu lateral recolhível. A barra de ícones é gerada a partir dos botões reais da navegação,
/// então não há uma segunda lista de páginas para manter. Escolher uma ação recolhe o menu.
/// </summary>
public partial class MainWindow
{
    private const double ExpandedSidebarWidth = 256;
    private const double CollapsedSidebarWidth = 76;

    // Tolerância antes de recolher o menu aberto pelo hover: evita o "piscar" quando o mouse
    // só cruza a borda ou quando o usuário vai para um submenu. Cancelada se o mouse voltar.
    private static readonly TimeSpan HoverCollapseDelay = TimeSpan.FromMilliseconds(700);

    private readonly Dictionary<string, RadioButton> _railByPage = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _hoverCollapseTimer = new() { Interval = HoverCollapseDelay };
    private bool _syncingRail;
    private bool _sidebarHoverExpanded;
    private string? _currentPage;
    private Border? _railUpdateDot;
    private Border? _railDiagDot;
    private bool _restoringSidebarGroups;

    private static readonly DependencyProperty SidebarWidthProperty =
        DependencyProperty.Register(nameof(SidebarWidth), typeof(double), typeof(MainWindow),
            new PropertyMetadata(ExpandedSidebarWidth, OnSidebarWidthChanged));

    private double SidebarWidth
    {
        get => (double)GetValue(SidebarWidthProperty);
        set => SetValue(SidebarWidthProperty, value);
    }

    private static void OnSidebarWidthChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MainWindow mw && e.NewValue is double w)
            mw.SideCol.Width = new GridLength(w);
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) yield return found;
            foreach (T nested in FindVisualChildren<T>(child)) yield return nested;
        }
    }

    /// <summary>Cria os botões da barra recolhida lendo ícone, texto e página dos botões originais.</summary>
    private void BuildNavRail()
    {
        if (NavRailItems.Children.Count > 0) return;
        WireCategoryAnimations();
        InitSidebarGroupPersistence();

        string? lastGroup = null;
        foreach (RadioButton nav in FindVisualChildren<RadioButton>(NavScroll))
        {
            if (nav.Tag is not string page || string.IsNullOrWhiteSpace(page)) continue;

            string icon = "\uE700";
            string label = page;
            if (nav.Content is Panel panel)
            {
                var texts = panel.Children.OfType<TextBlock>().ToList();
                icon = texts.FirstOrDefault()?.Text ?? icon;
                label = texts.LastOrDefault(t => t.Visibility == Visibility.Visible
                                                 && !string.IsNullOrWhiteSpace(t.Text) && t.Text.Length > 1)?.Text ?? page;
            }

            // No menu aberto o rótulo já está visível; tooltip só faz sentido no rail (ícones).

            string group = (nav.Parent as FrameworkElement)?.Name ?? "";
            if (_railByPage.Count > 0 && group != lastGroup)
                NavRailItems.Children.Add(new Border
                {
                    Height = 1,
                    Margin = new Thickness(14, 5, 14, 4),
                    Background = (Brush)FindResource("SidebarLine")
                });
            lastGroup = group;

            Border? dot = null;
            if (page is "PageUpdate" or "PageDiag")
            {
                dot = new Border
                {
                    Width = 7,
                    Height = 7,
                    CornerRadius = new CornerRadius(4),
                    Background = (Brush)FindResource(page == "PageDiag" ? "Warn" : "SidebarFg"),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 8, 14, 0),
                    IsHitTestVisible = false,
                    Visibility = Visibility.Collapsed
                };
                if (page == "PageUpdate") _railUpdateDot = dot;
                else _railDiagDot = dot;
            }

            var content = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
            content.Children.Add(new TextBlock
            {
                Text = icon,
                FontFamily = (FontFamily)FindResource("Icons"),
                FontSize = 16,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0)
            });
            if (dot != null) content.Children.Add(dot);

            var railItem = new RadioButton
            {
                Style = (Style)FindResource("NavRailItem"),
                Tag = page,
                Content = content
            };
            AutomationProperties.SetAutomationId(railItem, "Rail" + page);
            AutomationProperties.SetName(railItem, label);
            AutomationProperties.SetHelpText(railItem, "");
            railItem.ToolTip = label;
            railItem.Checked += RailNav_Checked;
            NavRailItems.Children.Add(railItem);
            _railByPage[page] = railItem;
        }

        // Sincroniza indicadores que podem já estar visíveis antes da criação do rail.
        SetRailUpdateIndicator(UpdateNavDot?.Visibility == Visibility.Visible);
        SetRailDiagIndicator(DiagNavDot?.Visibility == Visibility.Visible);
    }

    private void BtnSidebarToggle_Click(object sender, RoutedEventArgs e)
    {
        // Clique fixa o estado escolhido; o hover não mexe na preferência salva.
        CancelSidebarHover();
        ApplySidebarCollapsed(!_settings.SidebarCollapsed);
    }

    /// <summary>Expansão temporária ao passar o mouse, sem gravar settings.json.</summary>
    private void Sidebar_MouseEnter(object sender, MouseEventArgs e)
    {
        // O mouse voltou antes da expiração: cancela o recolhimento pendente mesmo se o menu
        // já estiver expandido pelo hover, senão ele fecharia logo após o reingresso.
        _hoverCollapseTimer.Stop();
        if (!_settings.SidebarCollapsed || _sidebarHoverExpanded) return;
        _sidebarHoverExpanded = true;
        ApplySidebarCollapsed(false, save: false);
    }

    private void Sidebar_MouseLeave(object sender, MouseEventArgs e)
    {
        if (!_sidebarHoverExpanded) return;
        // Não recolhe na hora: dá tempo para atravessar a borda ou abrir um submenu.
        _hoverCollapseTimer.Stop();
        _hoverCollapseTimer.Start();
    }

    private void HoverCollapseTimer_Tick(object? sender, EventArgs e)
    {
        _hoverCollapseTimer.Stop();
        if (!_sidebarHoverExpanded) return;
        _sidebarHoverExpanded = false;
        if (_settings.SidebarCollapsed) ApplySidebarCollapsed(true, save: false);
    }

    private void CancelSidebarHover()
    {
        _hoverCollapseTimer.Stop();
        _sidebarHoverExpanded = false;
    }

    private void ApplySidebarCollapsed(bool collapsed, bool save = true, bool animate = true)
    {
        if (_settings?.PerformanceMode == true) animate = false;
        BuildNavRail();
        double target = collapsed ? CollapsedSidebarWidth : ExpandedSidebarWidth;
        double current = SideCol.ActualWidth > 0 ? SideCol.ActualWidth : (SidebarWidth > 0 ? SidebarWidth : target);

        BeginAnimation(SidebarWidthProperty, null);
        NavScroll.BeginAnimation(UIElement.OpacityProperty, null);
        NavRail.BeginAnimation(UIElement.OpacityProperty, null);
        SidebarFooter.BeginAnimation(UIElement.OpacityProperty, null);

        if (SidebarLogoArea != null) SidebarLogoArea.Padding = collapsed ? new Thickness(8, 12, 8, 6) : new Thickness(16, 14, 16, 8);
        BtnSidebarToggle.Content = "";
        var tip = collapsed ? "Expandir menu" : "Recolher menu";
        BtnSidebarToggle.ToolTip = tip;
        if (BtnSidebarToggleRail != null) BtnSidebarToggleRail.ToolTip = tip;

        if (save && _settings.SidebarCollapsed != collapsed)
        {
            _settings.SidebarCollapsed = collapsed;
            _settings.Save();
        }
        if (collapsed && !string.IsNullOrWhiteSpace(_currentPage)) SyncRailSelection(_currentPage);

        var duration = TimeSpan.FromMilliseconds(280);
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        if (SidebarLogoImg != null)
        {
            SidebarLogoImg.BeginAnimation(FrameworkElement.HeightProperty, null);
            if (animate && Math.Abs(SidebarLogoImg.Height - (collapsed ? 32 : 40)) > 0.5)
                SidebarLogoImg.BeginAnimation(FrameworkElement.HeightProperty, new DoubleAnimation(SidebarLogoImg.Height, collapsed ? 32 : 40, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
            else
                SidebarLogoImg.Height = collapsed ? 32 : 40;
        }

        void SetNavState(bool showRail)
        {
            NavScroll.Visibility = showRail ? Visibility.Collapsed : Visibility.Visible;
            NavRail.Visibility = showRail ? Visibility.Visible : Visibility.Collapsed;
            NavScroll.Opacity = 1;
            NavRail.Opacity = 1;
            NavScroll.IsHitTestVisible = !showRail;
            NavRail.IsHitTestVisible = showRail;
            SidebarFooter.Visibility = showRail ? Visibility.Collapsed : Visibility.Visible;
            SidebarFooter.Opacity = 1;
        }

        if (!animate || Math.Abs(current - target) < 0.5)
        {
            SidebarWidth = target;
            SetNavState(collapsed);
            return;
        }

        if (collapsed)
        {
            // Recolher: mostra rail, some com conteúdo expandido.
            NavRail.Visibility = Visibility.Visible;
            NavRail.Opacity = 0;
            NavRail.IsHitTestVisible = false;
            NavScroll.IsHitTestVisible = false;
            SidebarFooter.IsHitTestVisible = false;
            NavScroll.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, duration) { EasingFunction = ease });
            NavRail.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
            SidebarFooter.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
        }
        else
        {
            // Expandir: mostra conteúdo expandido, some com rail.
            NavScroll.Visibility = Visibility.Visible;
            NavScroll.Opacity = 0;
            NavScroll.IsHitTestVisible = false;
            NavRail.IsHitTestVisible = false;
            SidebarFooter.Visibility = Visibility.Visible;
            SidebarFooter.Opacity = 0;
            SidebarFooter.IsHitTestVisible = false;
            NavScroll.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
            NavRail.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            SidebarFooter.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease, BeginTime = TimeSpan.FromMilliseconds(60) });
        }

        var anim = new DoubleAnimation(current, target, duration) { EasingFunction = ease };
        anim.Completed += (_, _) =>
        {
                SidebarWidth = target;
            NavScroll.BeginAnimation(UIElement.OpacityProperty, null);
            NavRail.BeginAnimation(UIElement.OpacityProperty, null);
            SidebarFooter.BeginAnimation(UIElement.OpacityProperty, null);
            SetNavState(collapsed);
        };
        BeginAnimation(SidebarWidthProperty, anim);
    }

    private void SyncRailSelection(string page)
    {
        if (!_railByPage.TryGetValue(page, out RadioButton? rail)) return;
        if (rail.IsChecked != true)
        {
            _syncingRail = true;
            try { rail.IsChecked = true; }
            finally { _syncingRail = false; }
        }
    }

    private void RailNav_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncingRail) return;
        if (sender is not RadioButton rail || rail.Tag is not string page) return;
        SetCurrentPage(page);

        // O botão da barra só espelha o botão original: título, grupo e carregamento de dados
        // continuam em Nav_Checked, que também recolhe o menu.
        if (CoreLogic.NavNameForPage(page) is string navName && FindName(navName) is RadioButton main)
        {
            if (main.IsChecked != true) { main.IsChecked = true; return; }
        }
        ShowPage(page);
        LoadPageData(page);
        CancelSidebarHover();
        ApplySidebarCollapsed(true);
    }

    internal void SetRailUpdateIndicator(bool visible)
    {
        if (_railUpdateDot != null) _railUpdateDot.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        UpdateRailIndicatorA11y("PageUpdate", "Atualizações", visible, "Nova versão disponível");
    }

    internal void SetRailDiagIndicator(bool visible)
    {
        if (_railDiagDot != null) _railDiagDot.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        UpdateRailIndicatorA11y("PageDiag", "Diagnóstico", visible, "Diagnóstico com avisos");
    }

    private void UpdateRailIndicatorA11y(string page, string label, bool visible, string alert)
    {
        if (!_railByPage.TryGetValue(page, out RadioButton? rail)) return;
        var name = visible ? $"{label} — {alert}" : label;
        AutomationProperties.SetName(rail, name);
        AutomationProperties.SetHelpText(rail, visible ? alert : "");
        rail.ToolTip = name;
    }

    private void WireCategoryAnimations()
    {
        foreach (var sp in FindVisualChildren<StackPanel>(NavScroll))
        {
            if (sp.Name?.StartsWith("Grp", StringComparison.Ordinal) == true && sp.Name.EndsWith("Items", StringComparison.Ordinal))
            {
                sp.IsVisibleChanged += (_, e) =>
                {
                    if (e.NewValue is true)
                    {
                        sp.BeginAnimation(UIElement.OpacityProperty, null);
                        sp.Opacity = 0;
                        var t = new TranslateTransform(0, -6);
                        sp.RenderTransform = t;
                        sp.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
                        t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
                    }
                };
            }
        }
    }

    private IEnumerable<ToggleButton> GetSidebarGroups()
    {
        foreach (var tb in FindVisualChildren<ToggleButton>(NavScroll))
        {
            if (tb.Name?.StartsWith("Grp", StringComparison.Ordinal) == true
                && !tb.Name.EndsWith("Items", StringComparison.Ordinal))
                yield return tb;
        }
    }

    private void InitSidebarGroupPersistence()
    {
        foreach (var group in GetSidebarGroups())
        {
            group.Checked += SidebarGroup_Toggled;
            group.Unchecked += SidebarGroup_Toggled;
        }
        RestoreSidebarGroups();
    }

    private void RestoreSidebarGroups()
    {
        if (_settings.SidebarGroupExpanded.Count == 0) return;
        _restoringSidebarGroups = true;
        try
        {
            foreach (var group in GetSidebarGroups())
            {
                if (_settings.SidebarGroupExpanded.TryGetValue(group.Name, out bool expanded))
                    group.IsChecked = expanded;
            }
        }
        finally { _restoringSidebarGroups = false; }
    }

    private void SidebarGroup_Toggled(object sender, RoutedEventArgs e)
    {
        if (_restoringSidebarGroups) return;
        SaveSidebarGroups();
    }

    private void SaveSidebarGroups()
    {
        var state = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in GetSidebarGroups())
            state[group.Name] = group.IsChecked == true;
        _settings.SidebarGroupExpanded = state;
        _settings.Save();
    }

}
