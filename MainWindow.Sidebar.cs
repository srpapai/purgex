using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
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
    private static readonly TimeSpan HoverCollapseDelay = TimeSpan.FromMilliseconds(500);

    private readonly Dictionary<string, RadioButton> _railByPage = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _hoverCollapseTimer = new() { Interval = HoverCollapseDelay };
    private bool _syncingRail;
    private bool _sidebarHoverExpanded;
    private string? _currentPage;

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
            nav.Checked += (_, __) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => UpdateNavPill(nav));
            nav.Unchecked += (_, __) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { if (NavScroll.Visibility == Visibility.Visible && !FindVisualChildren<RadioButton>(NavScroll).Any(r => r.IsChecked == true && r.GroupName == "Nav")) HideNavPill(); });

            string group = (nav.Parent as FrameworkElement)?.Name ?? "";
            if (_railByPage.Count > 0 && group != lastGroup)
                NavRailItems.Children.Add(new Border
                {
                    Height = 1,
                    Margin = new Thickness(14, 5, 14, 4),
                    Background = (Brush)FindResource("SidebarLine")
                });
            lastGroup = group;

            var railItem = new RadioButton
            {
                Style = (Style)FindResource("NavRailItem"),
                Tag = page,
                ToolTip = label,
                Content = new TextBlock
                {
                    Text = icon,
                    FontFamily = (FontFamily)FindResource("Icons"),
                    FontSize = 16,
                    TextAlignment = TextAlignment.Center
                }
            };
            AutomationProperties.SetAutomationId(railItem, "Rail" + page);
            AutomationProperties.SetName(railItem, label);
            railItem.Checked += RailNav_Checked;
            NavRailItems.Children.Add(railItem);
            _railByPage[page] = railItem;
        }
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            var checkedNav = FindVisualChildren<RadioButton>(NavScroll).FirstOrDefault(r => r.IsChecked == true && r.GroupName == "Nav");
            if (checkedNav != null) UpdateNavPill(checkedNav);
        });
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

    private void ApplySidebarCollapsed(bool collapsed, bool save = true)
    {
        BuildNavRail();
        SideCol.Width = new GridLength(collapsed ? CollapsedSidebarWidth : ExpandedSidebarWidth);
        NavScroll.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        NavRail.Visibility = collapsed ? Visibility.Visible : Visibility.Collapsed;
        SidebarFooter.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        if (SidebarLogoImg != null) SidebarLogoImg.Height = collapsed ? 32 : 40;
        if (SidebarLogoArea != null) SidebarLogoArea.Padding = collapsed ? new Thickness(8, 12, 8, 6) : new Thickness(16, 14, 16, 8);
        BtnSidebarToggle.Content = "\uE700";
        BtnSidebarToggle.ToolTip = collapsed ? "Expandir menu" : "Recolher menu";

        if (save && _settings.SidebarCollapsed != collapsed)
        {
            _settings.SidebarCollapsed = collapsed;
            _settings.Save();
        }
        if (collapsed && !string.IsNullOrWhiteSpace(_currentPage)) SyncRailSelection(_currentPage);
        if (collapsed) { HideNavPill(); Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { NavRail.UpdateLayout(); var r = FindVisualChildren<RadioButton>(NavRailItems).FirstOrDefault(x => x.IsChecked == true); if (r != null) UpdateRailPill(r); }); }
        else { HideRailPill(); Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { var checkedNav = FindVisualChildren<RadioButton>(NavScroll).FirstOrDefault(r => r.IsChecked == true && r.GroupName == "Nav"); if (checkedNav != null) UpdateNavPill(checkedNav); }); }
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
        if (NavRail.Visibility == Visibility.Visible)
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { NavRail.UpdateLayout(); UpdateRailPill(rail); });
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

    private void WireCategoryAnimations()
    {
        NavScroll.ScrollChanged += (_, __) => RefreshNavPillPosition();
        NavRail.ScrollChanged += (_, __) => RefreshRailPillPosition();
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
                        sp.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
                        t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
                    }
                };
            }
        }
    }

    private RadioButton? _pillTarget;

    private void UpdateNavPill(RadioButton? nav)
    {
        if (nav == null || NavScroll.Visibility != Visibility.Visible) { HideNavPill(); return; }
        _pillTarget = nav;
        RefreshNavPillPosition(animate: true);
    }

    private void HideNavPill()
    {
        _pillTarget = null;
        if (NavActivePill == null) return;
        NavActivePill.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(NavActivePill.Opacity, 0, TimeSpan.FromMilliseconds(120)));
    }

    private void RefreshNavPillPosition(bool animate = false)
    {
        if (_pillTarget == null || NavActivePill == null || NavPillCanvas == null || NavScroll.Visibility != Visibility.Visible) return;
        try
        {
            if (!_pillTarget.IsVisible) { HideNavPill(); return; }
            var pos = _pillTarget.TranslatePoint(new Point(0, 0), NavPillCanvas);
            double y = pos.Y;
            double w = Math.Max(0, _pillTarget.ActualWidth - 24);
            if (w <= 0) { HideNavPill(); return; }
            double x = 12;
            double h = _pillTarget.ActualHeight > 0 ? _pillTarget.ActualHeight : 38;

            NavActivePill.Width = w;
            NavActivePill.Height = h;
            if (animate)
            {
                NavActivePill.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(NavActivePill.Opacity, 1, TimeSpan.FromMilliseconds(180)));
                var ty = Canvas.GetTop(NavActivePill);
                if (double.IsNaN(ty)) ty = y;
                var anim = new DoubleAnimation(ty, y, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                NavActivePill.BeginAnimation(Canvas.TopProperty, anim);
                var tx = Canvas.GetLeft(NavActivePill);
                if (double.IsNaN(tx)) tx = x;
                NavActivePill.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(tx, x, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
            else
            {
                Canvas.SetTop(NavActivePill, y);
                Canvas.SetLeft(NavActivePill, x);
                if (NavActivePill.Opacity < 1) NavActivePill.Opacity = 1;
            }
        }
        catch { }
    }

    private RadioButton? _railPillTarget;

    private void UpdateRailPill(RadioButton? nav)
    {
        if (nav == null || NavRail.Visibility != Visibility.Visible) { HideRailPill(); return; }
        _railPillTarget = nav;
        RefreshRailPillPosition(animate: true);
    }

    private void HideRailPill()
    {
        _railPillTarget = null;
        if (NavRailActivePill == null) return;
        NavRailActivePill.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(NavRailActivePill.Opacity, 0, TimeSpan.FromMilliseconds(120)));
    }

    private void RefreshRailPillPosition(bool animate = false)
    {
        if (_railPillTarget == null || NavRailActivePill == null || NavRailPillCanvas == null || NavRail.Visibility != Visibility.Visible) return;
        try
        {
            if (!_railPillTarget.IsVisible) { HideRailPill(); return; }
            var pos = _railPillTarget.TranslatePoint(new Point(0, 0), NavRailPillCanvas);
            double y = pos.Y;
            double itemW = _railPillTarget.ActualWidth > 0 ? _railPillTarget.ActualWidth : (NavRail.ActualWidth > 0 ? NavRail.ActualWidth : 76);
            double w = Math.Max(0, itemW - 16);
            if (w <= 0) { HideRailPill(); return; }
            double x = 8;
            double h = 38;
            NavRailActivePill.Width = w;
            NavRailActivePill.Height = h;
            if (animate)
            {
                NavRailActivePill.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(NavRailActivePill.Opacity, 1, TimeSpan.FromMilliseconds(180)));
                var ty = Canvas.GetTop(NavRailActivePill);
                if (double.IsNaN(ty)) ty = y;
                NavRailActivePill.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(ty, y, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                var tx = Canvas.GetLeft(NavRailActivePill);
                if (double.IsNaN(tx)) tx = x;
                NavRailActivePill.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(tx, x, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
            else
            {
                Canvas.SetTop(NavRailActivePill, y);
                Canvas.SetLeft(NavRailActivePill, x);
                if (NavRailActivePill.Opacity < 1) NavRailActivePill.Opacity = 1;
            }
        }
        catch { _railPillTarget = null; if (NavRailActivePill != null) NavRailActivePill.Opacity = 0; }
    }
}
