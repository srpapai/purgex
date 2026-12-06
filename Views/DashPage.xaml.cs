using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using LibreHardwareMonitor.Hardware;
namespace PurgeX;

public partial class DashPage : System.Windows.Controls.UserControl
{
    public DashPage()
    {
        InitializeComponent();
        DashQuickActionsCard.ActionRequested += (_, id) => QuickActionById(id);
        Loaded += (_, _) => { UpdateProfileSummary(_selectedProfileId); UpdateLastProfileStatus(); };
    }

    public PerfRuntime Runtime { get; set; } = null!;

    private float? MainGpuLoad() => Runtime.MainGpuLoad();
public sealed record DashComponent(string Icon, string Name, string Model, string Temp, string Load, string Clock, string Power, string Target);
    public sealed record DashEvent(string Icon, string Title, string Detail, string Value, DateTime At)
    {
        public string When => At.Date == DateTime.Today ? $"hoje {At:HH:mm}" : $"{At:dd/MM HH:mm}";
    }
    public sealed record DashRingItem(Brush Swatch, string Label, string Value);
    public sealed record DashCheck(string Title, string Detail, bool Ok, bool Available = true);

    private readonly record struct DashSample(float? CpuT, float? GpuT, float? CpuL, float? GpuL, float? CpuW, float? GpuW, float? RamPct);

    private const int DashMax = 900; // 15 min a 1 amostra/s
    private readonly List<DashSample> _dash = new();
    private readonly List<DashEvent> _events = new();
    private List<DashCheck> _health = new();
    private DateTime _healthAt = DateTime.MinValue;

    // Textos do cartão inicial sobrevivem às trocas de página (ApplyAdvancedMode chama RefreshBeginnerMode).
    private string _beginnerStatus = "Nenhuma alteração feita ainda.";
    private string _beginnerRecommendation = "coletando informações do PC…";
    private bool _freshInstall;
    private bool _dashLoadFailed;
    private bool _dashLoadRetryRequested;

    // ---------------- coleta (a cada segundo, mesmo com a página fechada) ----------------

    /// <summary>
    /// Clock da CPU para exibição: média só dos núcleos que estão trabalhando (carga ≥ 10%), como o Gerenciador de Tarefas.
    /// Núcleos parados caem para ~800 MHz e derrubavam a média; se todos estiverem ociosos, usa o núcleo mais rápido.
    /// </summary>
    private float? CpuClockAvg() => Runtime.CpuClockStats().Active;

    private static string? CheckedTag(Panel panel)
        => panel.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string;

    private float? MainGpuTemp() => Runtime.MainGpuTemp();
    private float? MainGpuPower() => Runtime.MainGpuPower();
    private string MainGpuPerfCap() => Runtime.MainGpuPerfCap();


    public void CollectSample()
    {
        var memSnap = Optimizer.MemoryStatus();
        float? ramPct = memSnap.Total > 0 ? (float)((double)(memSnap.Total - memSnap.Available) / memSnap.Total * 100.0) : null;
        _dash.Add(new DashSample(Runtime.Monitor.CpuTemperature, MainGpuTemp(), Runtime.Monitor.CpuLoad, MainGpuLoad(), Runtime.Monitor.CpuPower, MainGpuPower(), ramPct));
        if (_dash.Count > DashMax) _dash.RemoveAt(0);
        if (IsVisible) Update(full: false);
    }

    // ---------------- eventos recentes ----------------

    public void AddEvent(string icon, string title, string detail, string value)
    {
        _events.Insert(0, new DashEvent(icon, title, detail, value, DateTime.Now));
        if (_events.Count > 30) _events.RemoveAt(_events.Count - 1);
        if (IsVisible) ShowEvents();
    }

    /// <summary>Primeiro trecho de um resumo salvo, tolerando registros antigos sem texto.</summary>
    private static string FirstSummaryPart(string? summary)
        => string.IsNullOrWhiteSpace(summary) ? "—" : summary.Split('\u00B7')[0].Trim();

    /// <summary>Eventos já registrados antes desta sessão (resultados de benchmark e verificações salvos).</summary>
    private IEnumerable<DashEvent> SavedEvents()
    {
        foreach (var r in Runtime.Settings.BenchRuns)
        {
            if (r.Multi is double m) yield return new DashEvent("", "PURGEX BENCH", "Teste do processador \u00B7 todos os núcleos", $"{m:N0} pts", r.Date);
            else if (r.Single is double s) yield return new DashEvent("", "PURGEX BENCH", "Render \u00B7 single-core", $"{s:N0} pts", r.Date);
        }
        foreach (var r in Runtime.Settings.BenchRecords)
        {
            var (icon, title) = r.Test switch
            {
                "gpu" => ("", "Cena de jogo (GPU)"),
                "sim" => ("", "Simulação de jogo"),
                "mem" => ("", "Memória e carregamento"),
                "oc" => ("", "Verificação de estabilidade"),
                "disk" => ("", "Benchmark de disco"),
                _ => ("", r.Test)
            };
            string first = FirstSummaryPart(r.Summary);
            string rest = string.IsNullOrWhiteSpace(r.Summary)
                ? ""
                : r.Summary.Contains('\u00B7') ? r.Summary[(r.Summary.IndexOf('\u00B7') + 1)..].Trim() : "";
            yield return new DashEvent(icon, title, rest, first, r.Date);
        }
        // Avisos de hardware ja enviados ao evento ao vivo tambem ficam no settings.json.
        // Reaproveita o mesmo registro para a linha do tempo sem criar controle, gate ou gravacao nova.
        foreach (var a in Runtime.Settings.AlertHistory)
            yield return new DashEvent("!", "ALERTA DE HARDWARE", a.Kind, a.Message, a.When);
    }

    /// <summary>Evita mostrar duas vezes o mesmo aviso: o ao vivo e o salvo no settings.json.</summary>
    private static bool SameEvent(DashEvent a, DashEvent b)
        => a.Icon == b.Icon && a.Title == b.Title && a.Detail == b.Detail && a.Value == b.Value
           && Math.Abs((a.At - b.At).TotalSeconds) <= 2;

    private void ShowEvents()
    {
        var list = new List<DashEvent>();
        foreach (var e in _events.Concat(SavedEvents()).OrderByDescending(x => x.At))
        {
            if (list.Any(x => SameEvent(x, e))) continue;
            list.Add(e);
            if (list.Count == 3) break;
        }
        DashRecentEventsCard?.SetItems(list);
    }

    // ---------------- atualização ----------------

    private void ShowDashLoadError(string message)
    {
        _dashLoadFailed = true;
        _dashLoadRetryRequested = false;
        DashLoadError?.Show(message);
        if (DashContent != null) DashContent.Visibility = Visibility.Collapsed;
    }

    private void HideDashLoadError()
    {
        _dashLoadFailed = false;
        DashLoadError?.Hide();
        if (DashContent != null) DashContent.Visibility = Visibility.Visible;
    }

    private void BtnDashRetryLoad_Click(object sender, RoutedEventArgs e)
    {
        _dashLoadRetryRequested = true;
        HideDashLoadError();
        Update(full: true);
    }

    private static void CheckDashLoadTimeout(System.Diagnostics.Stopwatch sw)
    {
        if (sw.Elapsed > TimeSpan.FromSeconds(10))
            throw new TimeoutException("Tempo limite ao carregar o painel.");
    }

    private void DashOption_Checked(object sender, RoutedEventArgs e) { if (DashChart != null) DrawDashChart(); }
    private void DashChart_SizeChanged(object sender, SizeChangedEventArgs e) => DrawDashChart();
    private void DashBench_Click(object sender, RoutedEventArgs e) => Runtime.NavigateTo("PageBench");
    private void DashOptimize_Click(object sender, RoutedEventArgs e) => Runtime.NavigateTo("PageOptimize");

    private void BtnExportReport_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                FileName = "purgex-diagnostico.html",
                Filter = "HTML|*.html|JSON|*.json|Texto|*.txt"
            };
            if (dlg.ShowDialog() != true) return;
            SupportReport.Export(dlg.FileName, "Visão geral",
                Runtime?.Settings != null ? "Visão geral" : "—");
            BeginnerStatus.Text = "Relatório de diagnóstico exportado (sanitizado).";
        }
        catch (Exception ex)
        {
            BeginnerStatus.Text = "Não foi possível exportar o relatório. (" + ex.Message + ")";
        }
    }

    private void DashGo_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string page }) return;
        Runtime.NavigateTo(page);
    }

    private void DashRecommendation_Navigate(object? sender, string page)
    {
        if (!string.IsNullOrWhiteSpace(page))
            Runtime.NavigateTo(page);
    }

    // ---------------- modo iniciante ----------------

    /// <summary>
    /// Mantém o cartão do dashboard atualizado.
    /// </summary>
    public void RefreshBeginnerMode(bool beginner, bool fresh = false)
    {
        _freshInstall = fresh;
        BeginnerTitle.Text = "COMECE AQUI";
        UpdateObjectiveSubtitles(_selectedProfileId);
        UpdateBeginnerBadge(fresh);
        BeginnerIntro.Text = "Escolha um perfil e aplique otimizações reversíveis. Nada de BIOS, drivers ou segurança.";
        BeginnerStatus.Text = _beginnerStatus;
        DashNextStepCard?.SetText(_beginnerRecommendation);
        BeginnerQuick.Visibility = Visibility.Visible;
        BtnBeginnerApply.Visibility = Visibility.Visible;
        AdvancedDashboard.Visibility = Visibility.Visible;
        UpdateOnboardingChecklist();
    }

    private void UpdateOnboardingChecklist()
    {
        if (OnboardingChecklistCard == null) return;
        bool show = Runtime?.Settings != null
            && !Runtime.Settings.OnboardingChecklistDismissed
            && (AppSettings.FreshInstall || !Runtime.Settings.FirstRunUtc.HasValue);
        if (show) OnboardingChecklistCard.Show(); else OnboardingChecklistCard.Hide();
    }

    private void BtnDismissOnboarding_Click(object sender, RoutedEventArgs e)
    {
        if (Runtime?.Settings == null) return;
        Runtime.Settings.OnboardingChecklistDismissed = true;
        Runtime.Settings.MarkOnboardingSeen();
        UpdateOnboardingChecklist();
        BeginnerStatus.Text = "Checklist inicial dispensado. Você pode explorar o PurgeX no seu ritmo.";
        _beginnerStatus = BeginnerStatus.Text;
    }

    /// <summary>Selo do cartão, recalculado quando o preset é aplicado ou o modo muda.</summary>
    private void UpdateBeginnerBadge(bool? fresh = null)
    {
        var settings = Runtime?.Settings;
        // Histórico de ações aplicadas e onboarding concluído são as fontes confiáveis de "já otimizou".
        // SelectedOptimizationProfile não serve: o padrão é "normal" mesmo sem nada aplicado.
        bool optimized = settings?.ActionHistory is { Count: > 0 } || settings?.FirstRunUtc.HasValue == true;
        BeginnerBadge.Text = CoreLogic.BeginnerBadgeText(optimized, fresh ?? _freshInstall, optimized);
    }

    private string _selectedProfileId = "normal";
    private bool _profileRestored;
    private bool _syncingUi;

    // Os quatro botões grandes só selecionam o perfil; o subtítulo é o feedback dessa seleção.
    private const string ObjectiveSelectedText = "Selecionado \u2192 OTIMIZE";

    private void UpdateObjectiveSubtitles(string profileId)
    {
        SetObjectiveSubtitle(ObjectiveGamesSub, "games", "Jogos e latência", profileId);
        SetObjectiveSubtitle(ObjectiveEditingSub, "editing", "Criação e resposta", profileId);
        SetObjectiveSubtitle(ObjectiveNormalSub, "normal", "Seguro e simples", profileId);
        SetObjectiveSubtitle(ObjectiveAggressiveSub, "aggressive", "Mais desempenho", profileId);
    }

    private static void SetObjectiveSubtitle(TextBlock? block, string id, string original, string selectedId)
    {
        if (block == null) return;
        block.Text = string.Equals(id, selectedId, StringComparison.OrdinalIgnoreCase)
            ? ObjectiveSelectedText
            : original;
    }

    private void Profile_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.RadioButton rb || rb.Tag is not string id) return;
        _selectedProfileId = id;
        UpdateObjectiveSubtitles(id);
        var profile = CoreLogic.GetOptimizationProfile(id, Runtime?.Settings?.CustomOptimizationProfileIds);
        if (ProfileDesc != null && profile != null) ProfileDesc.Text = profile.Description;
        if (Runtime?.Settings != null) { Runtime.Settings.SelectedOptimizationProfile = id; Runtime.Settings.Save(); }
        UpdateProfileSummary(id);
    }

    private void UpdateProfileSummary(string profileId)
    {
        if (DashProfileDetailsCard == null) return;
        var (count, highlights, impact, noTouch) = CoreLogic.GetProfileUiSummary(profileId, Runtime?.Settings?.CustomOptimizationProfileIds);
        var p = CoreLogic.GetOptimizationProfile(profileId, Runtime?.Settings?.CustomOptimizationProfileIds);
        SupportReportContext.CurrentProfile = p?.Name ?? profileId;
        string changes = count == 0 ? "—" : $"{count} ajustes: {string.Join(" · ", highlights)}" + (count > highlights.Length ? " · ..." : "");
        string delta = "";
        try
        {
            var profile = CoreLogic.GetOptimizationProfile(profileId, Runtime?.Settings?.CustomOptimizationProfileIds);
            if (profile != null)
            {
                var all = WindowsTweaks.All().ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
                var willChange = new List<string>();
                int already = 0;
                foreach (var id in profile.TweakIds)
                {
                    if (!all.TryGetValue(id, out var t)) continue;
                    bool cur; try { cur = t.Read() ?? t.IsOn; } catch { cur = t.IsOn; }
                    if (cur) already++; else willChange.Add(t.Title);
                }
                delta = willChange.Count == 0
                    ? $"Estado atual: já está alinhado com este perfil ({already} ajustes)."
                    : $"Estado atual vs perfil: {willChange.Count} vão mudar, {already} já estão ok. Mudanças: {string.Join(", ", willChange.Take(4))}" + (willChange.Count > 4 ? ", ..." : "");
            }
        }
        catch { delta = ""; }
        DashProfileDetailsCard.SetDetails(impact, changes, delta, noTouch);
    }

    private void BtnBeginnerApply_Click(object sender, RoutedEventArgs e)
    {
        string result = Runtime.ApplyOptimizationProfile(_selectedProfileId);
        if (result is "Cancelado." or "" || result.StartsWith("Perfil não encontrado", StringComparison.Ordinal)) return;
        _beginnerStatus = result;
        BeginnerStatus.Text = result;
        if (!result.StartsWith("Nenhum ajuste", StringComparison.Ordinal))
        {
            Runtime.Settings.MarkOnboardingSeen();
            UpdateBeginnerBadge();
        }
        UpdateBeginnerRecommendation();
        UpdateLastProfileStatus();
        UpdateProfileSummary(_selectedProfileId);
    }

    private void BtnUndoProfile_Click(object sender, RoutedEventArgs e)
    {
        string result = Runtime.UndoLastAction();
        if (result is "Cancelado." or "") return;
        BeginnerStatus.Text = result;
        _beginnerStatus = result;
        UpdateLastProfileStatus();
        UpdateBeginnerBadge();
        UpdateProfileSummary(_selectedProfileId);
    }

    private void UpdateLastProfileStatus()
    {
        if (LastProfileStatus == null) return;
        UpdateCustomProfileVisibility();
        var last = Runtime?.Settings?.ActionHistory?.LastOrDefault();
        if (last == null)
        {
            string? fallback = Runtime?.Settings?.LastActionText;
            DateTime? when = Runtime?.Settings?.LastActionUtc;
            LastProfileStatus.Text = !string.IsNullOrWhiteSpace(fallback)
                ? $"Última ação: {fallback}" + (when.HasValue ? $" ({when.Value.ToLocalTime():dd/MM HH:mm})" : "")
                : string.Empty;
            SupportReportContext.LastProfileAction = "";
            DashBeforeAfterCard?.SetResult((string?)null, null, 0, 0, 0, 0, 0, 0);
            return;
        }
        string delta = "";
        if (last.RamTotalGb > 0 && (last.RamUsedGbBefore > 0 || last.RamUsedGbAfter > 0))
        {
            double d = last.RamUsedGbBefore - last.RamUsedGbAfter;
            string stable = Math.Abs(d) < 0.1 ? " · estável" : "";
            delta = $" | RAM {last.RamUsedGbBefore:0.0}→{last.RamUsedGbAfter:0.0}/{last.RamTotalGb:0.0} GB{stable}";
        }
        LastProfileStatus.Text = $"Última ação: {last.Name} ({last.When:dd/MM HH:mm}) · {last.States.Count} ajustes.";
        DashBeforeAfterCard?.SetResult(last.Name, last.When, last.States.Count, last.RamUsedGbBefore, last.RamUsedGbAfter, last.RamTotalGb, last.ProcessCountBefore, last.ProcessCountAfter);
        SupportReportContext.LastProfileAction = $"{last.Name} ({last.When:dd/MM HH:mm}, {last.States.Count} ajustes){delta}";
    }

    private void UpdateCustomProfileVisibility()
    {
        if (ProfileCustom == null) return;
        bool has = Runtime?.Settings?.CustomOptimizationProfileIds is { Count: > 0 };
        ProfileCustom.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ChkProfileDetails_Changed(object sender, RoutedEventArgs e)
    {
        DashProfileDetailsCard?.SetVisible(ChkProfileDetails?.IsChecked == true);
    }

    private void ChkSuggestGameProfile_Changed(object sender, RoutedEventArgs e)
    {
        if (Runtime?.Settings == null || _syncingUi) return;
        Runtime.Settings.SuggestGameProfile = ChkSuggestGameProfile?.IsChecked == true;
        Runtime.Settings.Save();
    }

    private void ChkAutoSnapshot_Changed(object sender, RoutedEventArgs e)
    {
        if (Runtime?.Settings == null || _syncingUi) return;
        Runtime.Settings.AutoSnapshotBeforeProfile = ChkAutoSnapshot?.IsChecked == true;
        Runtime.Settings.Save();
    }

    private void Objective_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button b || b.Tag is not string id) return;
        foreach (var rb in ProfilePanel.Children.OfType<System.Windows.Controls.RadioButton>())
        {
            if (string.Equals(rb.Tag as string, id, StringComparison.OrdinalIgnoreCase))
            { rb.IsChecked = true; break; }
        }
    }

    private void BtnSaveCustomProfile_Click(object sender, RoutedEventArgs e)
    {
        var p = CoreLogic.GetOptimizationProfile(_selectedProfileId, Runtime?.Settings?.CustomOptimizationProfileIds);
        if (p == null) { BeginnerStatus.Text = "Selecione um perfil válido para salvar."; return; }
        if (Runtime?.Settings == null) return;
        Runtime.Settings.CustomOptimizationProfileIds = p.TweakIds.ToList();
        Runtime.Settings.SelectedOptimizationProfile = "custom";
        Runtime.Settings.Save();
        _selectedProfileId = "custom";
        UpdateCustomProfileVisibility();
        if (ProfileCustom != null) ProfileCustom.IsChecked = true;
        UpdateProfileSummary("custom");
        BeginnerStatus.Text = $"Meu perfil salvo com {p.TweakIds.Length} ajustes.";
    }

    private void BtnExportProfile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var p = CoreLogic.GetOptimizationProfile(_selectedProfileId, Runtime?.Settings?.CustomOptimizationProfileIds);
            if (p == null) { BeginnerStatus.Text = "Nenhum perfil para exportar."; return; }
            var dlg = new Microsoft.Win32.SaveFileDialog { FileName = $"purgex-perfil-{p.Id}.json", Filter = "JSON|*.json" };
            if (dlg.ShowDialog() != true) return;
            var obj = new { id = p.Id, name = p.Name, description = p.Description, tweakIds = p.TweakIds };
            var json = System.Text.Json.JsonSerializer.Serialize(obj, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            System.IO.File.WriteAllText(dlg.FileName, json);
            BeginnerStatus.Text = "Perfil exportado.";
        }
        catch (Exception ex) { BeginnerStatus.Text = "Não foi possível exportar o perfil. (" + ex.Message + ")"; }
    }

    private void BtnImportProfile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "JSON|*.json" };
            if (dlg.ShowDialog() != true) return;
            var json = System.IO.File.ReadAllText(dlg.FileName);
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("tweakIds", out var arr) || arr.ValueKind != System.Text.Json.JsonValueKind.Array)
            { BeginnerStatus.Text = "Arquivo de perfil inválido."; return; }
            var ids = arr.EnumerateArray().Select(x => x.GetString()).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (ids.Count == 0) { BeginnerStatus.Text = "Perfil importado sem ajustes."; return; }
            if (Runtime?.Settings == null) return;
            Runtime.Settings.CustomOptimizationProfileIds = ids;
            Runtime.Settings.SelectedOptimizationProfile = "custom";
            Runtime.Settings.Save();
            _selectedProfileId = "custom";
            UpdateCustomProfileVisibility();
            if (ProfileCustom != null) ProfileCustom.IsChecked = true;
            UpdateProfileSummary("custom");
            BeginnerStatus.Text = $"Meu perfil importado com {ids.Count} ajustes.";
        }
        catch (Exception ex) { BeginnerStatus.Text = "Não foi possível importar o perfil. (" + ex.Message + ")"; }
    }

    private sealed record ProfileCompareRow(string Perfil, int Ajustes, int Reinicio, string Impacto, string NaoMexem, string Destaques);

    private void BtnCompareProfiles_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var allTweaks = WindowsTweaks.All().ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
            var profiles = CoreLogic.OptimizationProfiles.ToList();
            var customIds = Runtime?.Settings?.CustomOptimizationProfileIds;
            if (customIds is { Count: > 0 })
                profiles.Add(new CoreLogic.OptimizationProfile("custom", "Meu perfil", "Perfil personalizado.", customIds.ToArray()));

            var rows = profiles.Select(p =>
            {
                var tweaks = p.TweakIds.Where(allTweaks.ContainsKey).Select(id => allTweaks[id]).ToList();
                int restart = tweaks.Count(t => t.NeedsRestart);
                var (_, _, impact, noTouch) = CoreLogic.GetProfileUiSummary(p.Id, customIds);
                string highlights = string.Join(", ", p.TweakIds.Take(5).Select(CoreLogic.GetTweakTitle));
                if (p.TweakIds.Length > 5) highlights += ", ...";
                return new ProfileCompareRow(p.Name, p.TweakIds.Length, restart, impact, noTouch, highlights);
            }).ToList();

            var grid = new System.Windows.Controls.DataGrid
            {
                ItemsSource = rows,
                AutoGenerateColumns = true,
                IsReadOnly = true,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                HeadersVisibility = System.Windows.Controls.DataGridHeadersVisibility.Column,
                GridLinesVisibility = System.Windows.Controls.DataGridGridLinesVisibility.Horizontal,
                Margin = new Thickness(0)
            };
            var win = new Window
            {
                Title = "PURGEX - Comparar perfis",
                Owner = Window.GetWindow(this),
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = 980,
                Height = 420,
                Content = grid,
                Background = (System.Windows.Media.Brush)FindResource("Bg")
            };
            win.ShowDialog();
        }
        catch (Exception ex) { BeginnerStatus.Text = "Não foi possível comparar os perfis. (" + ex.Message + ")"; }
    }

    private static readonly (string Id, string Label)[] QuickActionCatalog =
    {
        ("cleanram", "Limpar RAM"),
        ("profile_games", "Perfil Jogos"),
        ("export_report", "Exportar diagnóstico"),
        ("undo", "Desfazer última ação"),
        ("checkupdate", "Verificar atualizações"),
        ("optimize", "Abrir Otimização"),
    };

    private static readonly List<string> DefaultQuickActions = new() { "cleanram", "profile_games", "export_report", "undo", "checkupdate" };

    private void RefreshQuickActions()
    {
        if (DashQuickActionsCard == null || Runtime?.Settings == null) return;
        bool custom = Runtime.Settings.QuickActions is { Count: > 0 };
        var ids = (custom ? Runtime.Settings.QuickActions : DefaultQuickActions)!
            .Where(id => QuickActionCatalog.Any(a => a.Id == id)).Distinct().Take(custom ? 3 : 5).ToList();
        while (!custom && ids.Count < 5) { var next = QuickActionCatalog.FirstOrDefault(a => !ids.Contains(a.Id)).Id; if (next == null) break; ids.Add(next); }
        var actions = ids.Select(id => (id, QuickActionCatalog.First(a => a.Id == id).Label)).ToList();
        DashQuickActionsCard.SetActions(actions);
    }

    private async void QuickActionById(string id)
    {
        switch (id)
        {
            case "cleanram":
                try { BeginnerStatus.Text = await Optimizer.CleanMemoryFormattedAsync(); } catch (Exception ex) { BeginnerStatus.Text = "Não foi possível liberar a RAM. (" + ex.Message + ")"; }
                break;
            case "profile_games":
                _selectedProfileId = "games";
                foreach (var rb in ProfilePanel.Children.OfType<System.Windows.Controls.RadioButton>()) rb.IsChecked = string.Equals(rb.Tag as string, "games", StringComparison.OrdinalIgnoreCase);
                BtnBeginnerApply_Click(this, new RoutedEventArgs());
                break;
            case "export_report":
                BtnExportReport_Click(this, new RoutedEventArgs());
                break;
            case "undo":
                BtnUndoProfile_Click(this, new RoutedEventArgs());
                break;
            case "checkupdate":
                Runtime.NavigateTo("PageUpdate");
                break;
            case "optimize":
                Runtime.NavigateTo("PageOptimize");
                break;
        }
    }

    private void BtnCustomizeQuickActions_Click(object sender, RoutedEventArgs e)
    {
        if (Runtime?.Settings == null) return;
        var current = (Runtime.Settings.QuickActions is { Count: > 0 } ? Runtime.Settings.QuickActions : new List<string> { "cleanram", "profile_games", "export_report" }).ToList();
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock { Text = "Escolha até 3 ações rápidas:", Margin = new Thickness(0, 0, 0, 10) });
        var checks = new List<System.Windows.Controls.CheckBox>();
        foreach (var a in QuickActionCatalog)
        {
            var cb = new System.Windows.Controls.CheckBox { Content = a.Label, Tag = a.Id, IsChecked = current.Contains(a.Id), Margin = new Thickness(0, 0, 0, 6) };
            checks.Add(cb); panel.Children.Add(cb);
        }
        var btn = new System.Windows.Controls.Button { Content = "Salvar", Padding = new Thickness(14, 8, 14, 8), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        btn.Style = (Style)FindResource("PrimaryButton");
        var win = new Window { Title = "PURGEX - Ações rápidas", Owner = Window.GetWindow(this), WindowStartupLocation = WindowStartupLocation.CenterOwner, Width = 360, Height = 320, Content = panel, Background = (System.Windows.Media.Brush)FindResource("Bg") };
        btn.Click += (_, _) =>
        {
            var sel = checks.Where(c => c.IsChecked == true).Select(c => c.Tag as string).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!).Take(3).ToList();
            if (sel.Count == 0) sel = new List<string> { "cleanram", "profile_games", "export_report" };
            Runtime.Settings.QuickActions = sel;
            Runtime.Settings.Save();
            RefreshQuickActions();
            win.Close();
        };
        panel.Children.Add(btn);
        win.ShowDialog();
    }



    private void UpdateRecommendations((long Total, long Available)? mem = null)
    {
        if (Runtime?.Settings == null) { DashRecommendationsCard?.SetItems(Array.Empty<DashRecommendation>()); return; }
        var recs = new List<DashRecommendation>();
        var settings = Runtime.Settings;

        // Atualização disponível (dado real do último check)
        try
        {
            var currentVer = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.0.0";
            if (!string.IsNullOrWhiteSpace(settings.LastUpdateTag) &&
                CoreLogic.IsNewerVersion(currentVer, settings.LastUpdateTag))
            {
                recs.Add(new DashRecommendation
                {
                    Title = "Tem atualização disponível",
                    Detail = $"A versão {settings.LastUpdateTag} já está pronta. Atualizar pode trazer melhorias e correções.",
                    ActionLabel = "Ver atualização",
                    Page = "PageUpdate"
                });
            }
        }
        catch { }

        // Faz tempo desde a última limpeza (dado real de LastAction)
        try
        {
            if (!string.IsNullOrWhiteSpace(settings.LastActionText) &&
                settings.LastActionText.Contains("Limpeza", StringComparison.OrdinalIgnoreCase) &&
                settings.LastActionUtc.HasValue)
            {
                var days = (DateTime.UtcNow - settings.LastActionUtc.Value).TotalDays;
                if (days >= 7)
                {
                    int d = (int)Math.Floor(days);
                    recs.Add(new DashRecommendation
                    {
                        Title = "Que tal uma limpeza?",
                        Detail = d == 1 ? "Faz 1 dia desde a última limpeza registrada. Uma limpeza rápida pode deixar o PC mais leve." : $"Faz {d} dias desde a última limpeza registrada. Uma limpeza rápida pode deixar o PC mais leve.",
                        ActionLabel = "Limpar agora",
                        Page = "PageClean"
                    });
                }
            }
        }
        catch { }

        // Disco C: com pouco espaço (dado real já coletado)
        try
        {
            var c = Runtime.Drives.FirstOrDefault(d => d.Letter.StartsWith("C", StringComparison.OrdinalIgnoreCase));
            if (c != null && c.Total > 0)
            {
                double freeGb = c.Free / 1073741824.0;
                double freePct = (double)c.Free / c.Total * 100.0;
                if (freeGb < 20 || freePct < 15)
                {
                    recs.Add(new DashRecommendation
                    {
                        Title = "Pouco espaço no disco C:",
                        Detail = $"Restam {freeGb:0.#} GB livres ({freePct:0}% livre). Liberar espaço ajuda o PC a funcionar melhor.",
                        ActionLabel = "Ver discos",
                        Page = "PageDisks"
                    });
                }
            }
        }
        catch { }

        // Limitar a 3 sugestões
        if (recs.Count > 3) recs = recs.Take(3).ToList();
        DashRecommendationsCard?.SetItems(recs);
    }
    /// <summary>
    /// Escolhe o próximo passo com os valores já coletados no ciclo de update (memória passa pelo
    /// chamador para não repetir a leitura). Não escreve registry, settings.json nem TweakBackup.
    /// </summary>
    private void UpdateBeginnerRecommendation((long Total, long Available)? mem = null)
    {
        var ram = mem ?? Optimizer.MemoryStatus();
        var c = Runtime.Drives.FirstOrDefault(d => d.Letter.StartsWith("C", StringComparison.OrdinalIgnoreCase));
        double? cFreeGb = c != null ? c.Free / 1073741824.0 : null;
        _beginnerRecommendation = CoreLogic.BeginnerNextStep(
            _health.Count(h => !h.Ok), ram.Total, ram.Available, cFreeGb,
            Runtime.Settings.BenchRuns.Count, Runtime.Settings.FirstRunUtc.HasValue);
        DashNextStepCard?.SetText(string.IsNullOrWhiteSpace(_beginnerRecommendation)
            ? "Escolha um perfil e otimize quando quiser."
            : _beginnerRecommendation);
    }

    public void Update(bool full = true)
    {
        if (_dashLoadFailed && !_dashLoadRetryRequested) return;
        _dashLoadRetryRequested = false;

        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            UpdateBeginnerBadge(); // agora o Runtime já foi injetado pelo MainWindow
            UpdateOnboardingChecklist();
            if (!_profileRestored && Runtime?.Settings != null)
            {
                _profileRestored = true;
                var saved = Runtime.Settings.SelectedOptimizationProfile;
                if (!string.IsNullOrWhiteSpace(saved)) _selectedProfileId = saved;
                UpdateCustomProfileVisibility();
                foreach (var rb in ProfilePanel.Children.OfType<System.Windows.Controls.RadioButton>())
                    rb.IsChecked = string.Equals(rb.Tag as string, _selectedProfileId, StringComparison.OrdinalIgnoreCase);
                UpdateProfileSummary(_selectedProfileId);
                UpdateObjectiveSubtitles(_selectedProfileId);
                UpdateLastProfileStatus();
                if (ChkSuggestGameProfile != null) { _syncingUi = true; ChkSuggestGameProfile.IsChecked = Runtime.Settings.SuggestGameProfile; _syncingUi = false; }
                if (ChkAutoSnapshot != null) { _syncingUi = true; ChkAutoSnapshot.IsChecked = Runtime.Settings.AutoSnapshotBeforeProfile; _syncingUi = false; }
                RefreshQuickActions();
            }
            CheckDashLoadTimeout(sw);
            var mem = Optimizer.MemoryStatus(); // uma leitura por ciclo, reaproveitada pelos três blocos
            DrawDashChart();
            UpdateDashComponents(mem);
            UpdateDashRings(mem);
            if (Runtime != null) BeginnerQuick?.Update(Runtime, mem);
            UpdateLastProfileStatus();
            UpdateDashScores();
            CheckDashLoadTimeout(sw);
            // Recalcular a lista também nos ciclos curtos: o "hoje" dos eventos vira "dd/MM" após a meia-noite.
            ShowEvents();
            // Event Log, registry e SetupDi só quando a Visão geral está na tela.
            if (IsVisible && (full || (DateTime.Now - _healthAt).TotalSeconds > 60))
            {
                UpdateDashHealth();
            }
            CheckDashLoadTimeout(sw);
            UpdateBeginnerDetailsSummary(); // reaproveita CPU/GPU/saúde já lidas neste ciclo
            // Uma única recomendação por ciclo, sempre depois da saúde mais recente.
            UpdateBeginnerRecommendation(mem);
            UpdateRecommendations(mem);
            UpdateTopProcesses(force: full);
            if (full) UpdatePcSummary();

            if (_dashLoadFailed) HideDashLoadError();
        }
        catch (TimeoutException)
        {
            ShowDashLoadError("O carregamento do painel demorou mais que o esperado. Verifique se o PC está muito ocupado e tente novamente.");
        }
        catch (Exception ex)
        {
            ShowDashLoadError("Não foi possível carregar o painel agora. (" + ex.Message + ")");
        }
    }

    private static string F(float? v, string fmt, string unit) => v is float x ? x.ToString(fmt) + unit : "—";

    /// <summary>Resumo discreto na Visão geral, combinando com "Ver detalhes do PC" — sem novas leituras de sensor.</summary>
    private void UpdateBeginnerDetailsSummary()
    {
        string cpu = F(Runtime.Monitor.CpuTemperature, "0", " °C");
        string gpu = F(MainGpuTemp(), "0", " °C");
        string saude = _health.Count > 0
            ? $"Saúde {_health.Count(h => h.Ok)}/{_health.Count} OK"
            : "saúde coletando...";
        if (BeginnerDetailsSummary != null)
            BeginnerDetailsSummary.Text = $"CPU {cpu} · GPU {gpu} · {saude}";
    }

    private void UpdateDashComponents((long Total, long Available) mem)
    {
        var rows = new List<DashComponent>
        {
            new("", "Processador", GameCatalog.ShortCpuName(Runtime.CpuName),
                F(Runtime.Monitor.CpuTemperature, "0", " °C"), F(Runtime.Monitor.CpuLoad, "0", " %"), F(CpuClockAvg(), "0", " MHz"),
                F(Runtime.Monitor.CpuPower, "0", " W"), "PageSensors"),
        };
        if (Runtime.Gpus.Count > 0)
        {
            uint? clk = Runtime.Gpus[0].NvmlHandle != IntPtr.Zero ? Nvml.Clock(Runtime.Gpus[0].NvmlHandle, Nvml.ClockGraphics) : null;
            rows.Add(new("", "Placa de vídeo", GameCatalog.ShortGpuName(Runtime.Gpus[0].Name),
                         F(MainGpuTemp(), "0", " °C"), F(MainGpuLoad(), "0", " %"), clk is uint c ? $"{c} MHz" : "—",
                         F(MainGpuPower(), "0", " W"), "PageGpu"));
        }
        var (total, avail) = mem;
        if (total > 0)
        {
            double used = total - avail;
            rows.Add(new("", "Memória RAM", $"{total / 1073741824.0:0} GB instalados", "—", $"{used / total:P0}", "—",
                         $"{used / 1073741824.0:0.0} GB", "PageSystem"));
        }
        if (Runtime.Drives.FirstOrDefault(d => d.Letter.StartsWith("C", StringComparison.OrdinalIgnoreCase)) is { } c0)
            rows.Add(new("", $"Disco {c0.Letter}", c0.Disk.Length > 0 ? c0.Disk : c0.Kind, "—", c0.UsedPercent, "—",
                         $"{DriveCard.Fmt(c0.Free)} livres", "PageDisks"));
        DashComponentsCard?.SetItems(rows);
    }

    private void UpdateDashScores()
    {
        if (Runtime?.Settings == null) return;
        DashPerformanceCard?.Update(Runtime.Settings.BenchRuns, Runtime.Settings.BenchRecords, Runtime.CpuName, Runtime.Gpus);
    }

    // ---------------- gráfico de área ----------------

    private void DrawDashChart()
    {
        DashChart.Children.Clear();
        double w = DashChart.ActualWidth, h = DashChart.ActualHeight;
        if (w < 80 || h < 60) return;

        int range = int.Parse(CheckedTag(DashRangePanel) ?? "300");
        string metric = CheckedTag(DashMetricPanel) ?? "temp";
        Func<DashSample, float?> cpu = metric switch { "load" => s => s.CpuL, "power" => s => s.CpuW, "ram" => s => s.RamPct, _ => s => s.CpuT };
        Func<DashSample, float?> gpu = metric switch { "load" => s => s.GpuL, "power" => s => s.GpuW, "ram" => _ => null, _ => s => s.GpuT };
        string unit = metric switch { "load" => " %", "power" => " W", "ram" => " %", _ => " °C" };
        string name = metric switch { "load" => "CARGA", "power" => "CONSUMO", "ram" => "RAM", _ => "TEMPERATURA" };
        var data = _dash.Skip(Math.Max(0, _dash.Count - range)).ToList();

                // Cabeçalho: valor atual + período (ao vivo / últimos minutos).
        float? cNow = data.Count > 0 ? cpu(data[^1]) : null, gNow = data.Count > 0 ? gpu(data[^1]) : null;
        DashChartLabel.Text = metric == "ram" ? "RAM \u00B7 USO" : $"CPU \u00B7 {name}";
        if (DashChartLegend1 != null) DashChartLegend1.Text = metric == "ram" ? "RAM" : "CPU";
        if (DashChartLegend2 != null) DashChartLegend2.Text = metric == "ram" ? "" : "GPU";
        if (DashChartLegend2Line != null) DashChartLegend2Line.Visibility = metric == "ram" ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
        if (DashChartGpuLabel != null) DashChartGpuLabel.Visibility = metric == "ram" ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
        DashChartValue.Text = cNow is float cv ? $"{cv:0.#}{unit}" : "—";
        DashChartValue2.Text = gNow is float gv ? $"{gv:0.#}{unit}" : (metric == "ram" ? "" : "—");
        DashChartLive.Text = "Ao vivo · " + DateTime.Now.ToString("HH:mm");
        if (DashChartPeriod != null)
            DashChartPeriod.Text = range >= 900 ? "Últimos 15 min" : "Últimos 5 min";
        // Uma única amostra não é tendência; mostrar "+0" sugeriria variação que não existe.
        var firstC = data.Count >= 2 ? data.Select(cpu).FirstOrDefault(v => v != null) : null;
        string window = data.Count >= 60 ? $"{data.Count / 60.0:0.#} min" : $"{data.Count} s";
        bool hasData = data.Any(s => cpu(s) != null || gpu(s) != null);
        DashChartDelta.Text = cNow is float a && firstC is float b
            ? $"{(a - b >= 0 ? "+" : "")}{a - b:0.#}{unit} em {window}"
            : !hasData ? "Coletando dados..." : (cNow == null && metric != "load" ? "Sem leitura da CPU neste período" : "Coletando dados...");
        DashChartStats.Text = !hasData
            ? "Coletando dados do desempenho (ao vivo)."
            : CoreLogic.RangeStatsText(data.Select(s => cpu(s) is float f ? (double?)f : null), unit);
        string chartSummary = metric == "ram"
            ? $"Gráfico de uso de RAM. RAM {DashChartValue.Text}. {DashChartDelta.Text}. {DashChartStats.Text}"
            : $"Gráfico de {name.ToLower()} da CPU e GPU. CPU {DashChartValue.Text}, GPU {DashChartValue2.Text}. {DashChartDelta.Text}. {DashChartStats.Text}";
        System.Windows.Automation.AutomationProperties.SetName(DashChart, chartSummary);
        System.Windows.Automation.AutomationProperties.SetHelpText(DashChart, "Gráfico visual; resumo textual disponível neste nome e nos textos ao lado.");

        var all = data.SelectMany(s => new[] { cpu(s), gpu(s) }).Where(v => v != null).Select(v => (double)v!.Value).ToList();
        double yMin = metric == "temp" ? 20 : 0;
        double yMax = metric switch
        {
            "load" => 100,
            "power" => Math.Max(50, all.Count > 0 ? all.Max() * 1.2 : 50),
            _ => Math.Max(90, all.Count > 0 ? all.Max() + 5 : 90)
        };
        const double left = 48, bottom = 22, top = 8;
        double plotW = w - left, plotH = h - top - bottom;
        double X(int i) => left + plotW * i / Math.Max(1, range - 1) + plotW * (range - data.Count) / Math.Max(1, range - 1);
        double Y(double v) => top + plotH * (1 - (Math.Clamp(v, yMin, yMax) - yMin) / (yMax - yMin));

        var fg = (SolidColorBrush)FindResource("Fg");
        var faint = (Brush)FindResource("Faint");
        var mono = (FontFamily)FindResource("Mono");

        // Grade tracejada horizontal + rótulos (como na referência)
        for (int k = 0; k <= 2; k++)
        {
            double v = yMin + (yMax - yMin) * k / 2, y = Y(v);
            DashChart.Children.Add(new Line { X1 = left, X2 = w, Y1 = y, Y2 = y, Stroke = (Brush)FindResource("Line"), StrokeDashArray = new DoubleCollection { 5, 5 } });
            var lbl = new TextBlock { Text = $"{v:0} {unit.Trim()}", FontSize = 11, Foreground = faint, FontFamily = mono };
            Canvas.SetLeft(lbl, 0); Canvas.SetTop(lbl, y - 8);
            DashChart.Children.Add(lbl);
        }
        // Eixo de tempo
        string[] xs = { $"-{range / 60.0:0.#} min", $"-{range / 120.0:0.#} min", "agora" };
        for (int k = 0; k < 3; k++)
        {
            var t = new TextBlock { Text = xs[k], FontSize = 11, Foreground = faint };
            t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(t, Math.Clamp(left + plotW * k / 2 - t.DesiredSize.Width / 2, left, w - t.DesiredSize.Width));
            Canvas.SetTop(t, h - 16);
            DashChart.Children.Add(t);
        }

        if (data.Count < 2) return;

        // GPU: linha tracejada discreta
        var gLine = new Polyline { Stroke = (Brush)FindResource("CatDevices"), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 3, 2 }, StrokeLineJoin = PenLineJoin.Round };
        for (int i = 0; i < data.Count; i++) if (gpu(data[i]) is float g) gLine.Points.Add(new Point(X(i), Y(g)));
        DashChart.Children.Add(gLine);

        // CPU: área com degradê + linha em Info (azul, tema Split-Tone); GPU em cinza escuro
        var pts = new List<Point>();
        for (int i = 0; i < data.Count; i++) if (cpu(data[i]) is float c) pts.Add(new Point(X(i), Y(c)));
        if (pts.Count < 2) return;
        var accent = (SolidColorBrush)FindResource("Info");
        var col = accent.Color;
        var area = new Polygon
        {
            Fill = new LinearGradientBrush(Color.FromArgb(0x55, col.R, col.G, col.B), Color.FromArgb(0x00, col.R, col.G, col.B), 90)
        };
        foreach (var p in pts) area.Points.Add(p);
        area.Points.Add(new Point(pts[^1].X, top + plotH));
        area.Points.Add(new Point(pts[0].X, top + plotH));
        DashChart.Children.Add(area);
        var line = new Polyline { Stroke = accent, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
        foreach (var p in pts) line.Points.Add(p);
        DashChart.Children.Add(line);

        // Min/Max discreto da série principal
        if (pts.Count > 0)
        {
            var vals = new System.Collections.Generic.List<double>();
            foreach (var dp in data)
                if (cpu(dp) is float cvVal) vals.Add(cvVal);
            if (vals.Count > 0)
            {
                double vMin = vals.Min(), vMax = vals.Max();
                var mm = new TextBlock { Text = $"máx {vMax:0}{unit.Trim()}  ·  mín {vMin:0}{unit.Trim()}", FontSize = 10, Foreground = faint };
                mm.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(mm, Math.Max(left, w - mm.DesiredSize.Width - 8));
                Canvas.SetTop(mm, top + 2);
                DashChart.Children.Add(mm);
            }
        }

        // Marcador do valor atual com balão (como o "76,000 B" da referência)
        var last = pts[^1];
        DashChart.Children.Add(new Line { X1 = last.X, X2 = last.X, Y1 = top, Y2 = top + plotH, Stroke = faint, StrokeDashArray = new DoubleCollection { 3, 3 } });
        var dot = new Ellipse { Width = 11, Height = 11, Stroke = fg, StrokeThickness = 2, Fill = (Brush)FindResource("Card") };
        Canvas.SetLeft(dot, last.X - 5.5); Canvas.SetTop(dot, last.Y - 5.5);
        DashChart.Children.Add(dot);
        var bubble = new Border
        {
            Background = (Brush)FindResource("Hover"), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5, 10, 5),
            Child = new TextBlock { Text = DashChartValue.Text, FontFamily = mono, FontWeight = FontWeights.SemiBold, Foreground = fg }
        };
        bubble.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(bubble, Math.Max(left, last.X - bubble.DesiredSize.Width - 10));
        Canvas.SetTop(bubble, Math.Clamp(last.Y - bubble.DesiredSize.Height - 10, 0, h - bubble.DesiredSize.Height));
        DashChart.Children.Add(bubble);
    }

    // ---------------- anéis concêntricos ----------------

    private void UpdateDashRings((long Total, long Available) mem)
    {
        var (total, avail) = mem;
        double ram = total > 0 ? (double)(total - avail) / total : 0;
        double? vram = null;
        if (Runtime.Gpus.Count > 0 && Runtime.Gpus[0].NvmlHandle != IntPtr.Zero && Nvml.MemoryInfo(Runtime.Gpus[0].NvmlHandle) is Nvml.Memory m && m.Total > 0)
            vram = (double)m.Used / m.Total;
        var c0 = Runtime.Drives.FirstOrDefault(d => d.Letter.StartsWith("C", StringComparison.OrdinalIgnoreCase));

        DashMemHero.Text = total > 0 ? $"{(total - avail) / 1073741824.0:0.0} GB" : "—";
        DashMemSub.Text = total > 0
            ? $"de RAM em uso \u00B7 {avail / 1073741824.0:0.0} GB livres de {total / 1073741824.0:0} GB"
            : "";

        Brush fg = (Brush)FindResource("Fg"), muted = (Brush)FindResource("Muted");
        Brush info = (Brush)FindResource("Info"), devices = (Brush)FindResource("CatDevices");
        // Mesma linguagem do grafico: RAM=Info (leitura), VRAM=CatDevices, Disco=Muted (secundario).
        var rings = new List<(double Frac, Brush Brush, string Label)> { (ram, info, "RAM") };
        if (vram is double v) rings.Add((v, devices, "VRAM"));
        if (c0 != null) rings.Add((c0.UsedFraction, muted, $"Disco {c0.Letter}"));

        DashRings.Children.Clear();
        double cx = DashRings.Width / 2, cy = DashRings.Height / 2;
        for (int i = 0; i < rings.Count; i++)
        {
            double r = 86 - i * 22;
            DashRings.Children.Add(new Ellipse
            {
                Width = r * 2, Height = r * 2, Stroke = (Brush)FindResource("Line"), StrokeThickness = 12,
                Margin = new Thickness(cx - r, cy - r, 0, 0)
            });
            var arc = new Path { Data = RingArc(rings[i].Frac, cx, cy, r), Stroke = rings[i].Brush, StrokeThickness = 12,
                                 StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            DashRings.Children.Add(arc);
        }
        var center = new TextBlock { Text = total > 0 ? $"{ram:P0}" : "—", FontFamily = (FontFamily)FindResource("Mono"), FontSize = 16, FontWeight = FontWeights.SemiBold,
                                     Foreground = fg };
        center.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(center, cx - center.DesiredSize.Width / 2); Canvas.SetTop(center, cy - center.DesiredSize.Height / 2);
        DashRings.Children.Add(center);

        DashRingLegend.ItemsSource = rings.Select(r => new DashRingItem(r.Brush, r.Label,
            r.Label == "RAM" ? (total > 0 ? $"{ram:P0}" : "—") : $"{r.Frac:P0}")).ToList();
        string ringsSummary = total > 0
            ? string.Join(", ", rings.Select(r => r.Label == "RAM" ? $"RAM {ram:P0}" : $"{r.Label} {r.Frac:P0}"))
            : "sem leitura de memória";
        System.Windows.Automation.AutomationProperties.SetName(DashRings, $"Anéis de uso: {ringsSummary}");
        System.Windows.Automation.AutomationProperties.SetHelpText(DashRings, "Representação visual dos anéis; percentuais disponíveis neste resumo e na legenda ao lado.");
    }

    private static Geometry RingArc(double frac, double cx, double cy, double r)
    {
        frac = Math.Clamp(frac, 0, 0.9999);
        if (frac <= 0.001) return Geometry.Empty;
        double a = frac * 2 * Math.PI;
        var fig = new PathFigure { StartPoint = new Point(cx, cy - r) };
        fig.Segments.Add(new ArcSegment(new Point(cx + r * Math.Sin(a), cy - r * Math.Cos(a)), new Size(r, r), 0, frac > 0.5, SweepDirection.Clockwise, true));
        var g = new PathGeometry(new[] { fig });
        g.Freeze();
        return g;
    }

    // ---------------- saúde do PC ----------------

    private void UpdateDashHealth()
    {
        _healthAt = DateTime.Now;
        DashCheck Item(bool ok, string title, string okText, string badText) => new(title, ok ? okText : badText, ok);

        var list = new List<DashCheck>();
        if (Runtime.Monitor.IsOpen) // enquanto detecta o hardware, ainda não dá para saber
        {
            var sensors = Runtime.Monitor.DiagnoseCpuSensors();
            list.Add(Item(sensors == SensorMonitor.CpuSensorProblem.None, "Sensores da CPU",
                          "Temperatura e consumo disponíveis.", SensorMonitor.Explain(sensors).Split('.')[0] + "."));
        }

        var errs = OcCheck.ErrorsSince(DateTime.Now.AddDays(-7));
        list.Add(Item(errs.Error == null && errs.Total == 0, "Sem erros de hardware",
                      "Nenhum WHEA ou reinício do driver de vídeo em 7 dias.",
                      errs.Error != null ? "Não foi possível ler o registro do Windows."
                                         : $"{errs.Whea} WHEA \u00B7 {errs.GpuResets} reinícios do driver em 7 dias."));

        var gm = Runtime.Tweaks.FirstOrDefault(t => t.Id == "gamemode");
        var dvr = Runtime.Tweaks.FirstOrDefault(t => t.Id == "gamedvr");
        bool tweaksRead = true;
        try { gm?.Refresh(); dvr?.Refresh(); } catch { tweaksRead = false; }
        if (gm != null && dvr != null && !tweaksRead)
        {
            // Falha de leitura não é um problema do PC: mostrar como indisponível, sem inflar contagem OK.
            list.Add(new DashCheck("Modo de Jogo ligado", "Não foi possível consultar.", false, false));
            list.Add(new DashCheck("Gravação em segundo plano desligada", "Não foi possível consultar.", false, false));
        }
        else
        {
            if (gm != null) list.Add(Item(gm.IsOn, "Modo de Jogo ligado", "O Windows prioriza o jogo.", "Desligado: ligue em PURGEX OTIMIZA."));
            if (dvr != null) list.Add(Item(dvr.IsOn, "Gravação em segundo plano desligada", "O Game Bar não grava o tempo todo.",
                                           "O Game DVR está gravando: custa FPS."));
        }

        try
        {
            var (reserved, inUse) = UsbCleaner.ComStatus();
            int stuck = reserved.Except(inUse).Count();
            list.Add(Item(stuck == 0, "Portas COM livres", "Nenhum número COM preso.",
                          $"{stuck} números presos por dispositivos antigos."));
        }
        catch
        {
            list.Add(new DashCheck("Portas COM livres", "Não foi possível consultar.", false, false));
        }

        _health = list;
        int ok = list.Count(h => h.Ok && h.Available);
        int available = list.Count(h => h.Available);
        int unknown = list.Count(h => !h.Available);
        string verifiedSuffix = _healthAt != DateTime.MinValue
            ? " · verificado às " + _healthAt.ToLocalTime().ToString("HH:mm")
            : "";
        string unknownSuffix = unknown > 0 ? $" · {unknown} indisponível(is)" : "";
        string summary = (available == 0 ? "Sem verificações disponíveis." : $"{ok} de {available} verificações OK" + (ok == available ? " — PC em bom estado." : " — veja os itens pendentes.") + unknownSuffix) + verifiedSuffix;
        Brush healthBrush = (Brush)FindResource(available > 0 && ok == available ? "Success" : "Muted");
        DashHealthCard?.SetHealth(_health, summary, healthBrush);
        DashHealthSummaryCard?.SetSummary(summary, healthBrush);
        SupportReportContext.HealthSummary = available == 0 ? (unknown > 0 ? $"{unknown} indisponível(is)" : "") : $"{ok}/{available} OK" + (unknown > 0 ? $", {unknown} indisponível(is)" : "");
        UpdateHealthQuickStatus();
    }

    private sealed record TopProcRow(string Name, string RamText);
    private DateTime _topProcAt = DateTime.MinValue;

    private void UpdateTopProcesses(bool force = false)
    {
        if (TopProcList == null) return;
        if (!force && (DateTime.Now - _topProcAt).TotalSeconds < 30) return;
        _topProcAt = DateTime.Now;
        try
        {
            var rows = System.Diagnostics.Process.GetProcesses()
                .Select(p => {
                    long ws = 0;
                    string name = "";
                    try { ws = p.WorkingSet64; name = p.ProcessName; } catch { }
                    finally { try { p.Dispose(); } catch { } }
                    return (name, ws);
                })
                .Where(x => !string.IsNullOrWhiteSpace(x.name) && x.ws > 0)
                .GroupBy(x => x.name, StringComparer.OrdinalIgnoreCase)
                .Select(g => (name: g.Key, ws: g.Sum(x => x.ws)))
                .OrderByDescending(x => x.ws)
                .Take(5)
                .Select(x => new TopProcRow(x.name, $"{x.ws / 1073741824.0:0.00} GB"))
                .ToList();
            TopProcList.ItemsSource = rows;
            if (TopProcEmpty != null) TopProcEmpty.Visibility = rows.Count > 0 ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
            if (TopProcUpdated != null) TopProcUpdated.Text = "atualizado " + DateTime.Now.ToString("HH:mm:ss");
        }
        catch
        {
            // leitura de processos pode falhar pontualmente; mant?m ?ltimo valor
        }
    }

    private void BtnRefreshDashboard_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        try
        {
            if (DashRefreshStatus != null) DashRefreshStatus.Text = "Atualizando...";
            Update(full: true);
            UpdateTopProcesses(force: true);
            if (DashRefreshStatus != null) DashRefreshStatus.Text = "Atualizado " + DateTime.Now.ToString("HH:mm:ss");
        }
        catch
        {
            if (DashRefreshStatus != null) DashRefreshStatus.Text = "Não foi possível atualizar agora.";
        }
    }

    private string BuildPcReportText()
    {
        var mem = Optimizer.MemoryStatus();
        double ramPct = mem.Total > 0 ? (double)(mem.Total - mem.Available) / mem.Total * 100.0 : 0;
        double ramUsedGb = mem.Total > 0 ? (mem.Total - mem.Available) / 1073741824.0 : 0;
        double ramTotalGb = mem.Total > 0 ? mem.Total / 1073741824.0 : 0;
        var cdrv = Runtime.Drives.FirstOrDefault(d => d.Letter.StartsWith("C", StringComparison.OrdinalIgnoreCase));
        double? cFreeGb = cdrv != null ? cdrv.Free / 1073741824.0 : null;
        float? cpuT = Runtime.Monitor.CpuTemperature;
        float? gpuT = MainGpuTemp();
        string gpuName = (Runtime?.Gpus != null && Runtime.Gpus.Count > 0) ? string.Join(", ", Runtime.Gpus.Select(g => GameCatalog.ShortGpuName(g.Name)).Where(n => !string.IsNullOrWhiteSpace(n))) : "não detectada";
        string win = Environment.OSVersion.VersionString;
        try { win = System.Runtime.InteropServices.RuntimeInformation.OSDescription; } catch { }
        string cpu = string.IsNullOrWhiteSpace(Runtime?.CpuName) ? "não detectado" : Runtime.CpuName;
        string ram = mem.Total > 0 ? $"{ramUsedGb:0.0}/{ramTotalGb:0.0} GB ({ramPct:0}%)" : "não detectada";
        string disk = cFreeGb is double cf ? $"{cf:0.0} GB livres" : "não encontrado";
        string gpu = gpuT is float gt ? $"{gpuName} ({gt:0} °C)" : gpuName;
        string ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "-";
        string health = HealthStatusBadgeText?.Text ?? "";
        string alerts = HealthQuickReasons?.Text ?? "";
        return
            "Resumo do PC (PurgeX)" + "\n" +
            $"Gerado em: {DateTime.Now:dd/MM/yyyy HH:mm:ss}" + "\n" +
            $"Windows: {win}" + "\n" +
            $"CPU: {cpu} ({(cpuT is float ct ? $"{ct:0} °C" : "sem leitura")})" + "\n" +
            $"GPU: {gpu}" + "\n" +
            $"RAM: {ram}" + "\n" +
            $"Disco C: {disk}" + "\n" +
            $"Versão do PurgeX: v{ver}" + "\n" +
            $"Saúde: {health}" + "\n" +
            $"{alerts}";
    }

    private void BtnCopyPcSummary_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(BuildPcReportText());
            if (PcSummaryCopyStatus != null) PcSummaryCopyStatus.Text = "Resumo copiado.";
        }
        catch (Exception ex)
        {
            if (PcSummaryCopyStatus != null) PcSummaryCopyStatus.Text = "Não foi possível copiar. (" + ex.Message + ")";
        }
    }

    private async void BtnMakePcReady_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        if (BtnMakePcReady != null) BtnMakePcReady.IsEnabled = false;
        try
        {
            var (totalB, availB) = Optimizer.MemoryStatus();
            double ramUsedB = totalB > 0 ? (totalB - availB) / 1073741824.0 : 0;
            double ramTotalB = totalB > 0 ? totalB / 1073741824.0 : 0;
            string healthBefore = HealthStatusBadgeText?.Text ?? "";

            if (MakePcReadyStatus != null) MakePcReadyStatus.Text = "1/3 Atualizando leitura do PC...";
            try { Runtime?.Monitor?.Refresh(); } catch { }
            try { UpdateHealthQuickStatus(); Update(false); } catch { }

            if (MakePcReadyStatus != null) MakePcReadyStatus.Text = "2/3 Fazendo limpeza segura leve (tempor?rios)...";
            long freedBytes = 0;
            int cleanupErrors = 0;
            try
            {
                var safeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    { "temp_user", "temp_windows", "thumbcache", "wer", "wu_cache", "do_cache" };
                var items = WindowsCleanup.ListItems().Where(i => safeIds.Contains(i.Id)).ToList();
                var cleanResult = await WindowsCleanup.CleanAsync(items, null);
                freedBytes = cleanResult.FreedBytes;
                cleanupErrors = cleanResult.Errors;
            }
            catch (Exception ex) { cleanupErrors++; if (MakePcReadyStatus != null) MakePcReadyStatus.Text = "Aviso na limpeza: " + ex.Message; }

            if (MakePcReadyStatus != null) MakePcReadyStatus.Text = "3/3 Limpando RAM...";
            long ramFreedBytes = 0;
            try
            {
                var mem = await Task.Run(Optimizer.CleanMemory);
                ramFreedBytes = mem.FreedBytes;
            }
            catch { }

            var (totalA, availA) = Optimizer.MemoryStatus();
            double ramUsedA = totalA > 0 ? (totalA - availA) / 1073741824.0 : 0;
            double ramTotalA = totalA > 0 ? totalA / 1073741824.0 : 0;
            string healthAfter = HealthStatusBadgeText?.Text ?? "";

            var parts = new List<string>();
            parts.Add("Leitura do PC atualizada" + (!string.IsNullOrWhiteSpace(healthAfter) ? $" (sa?de: {healthAfter})" : "") + ".");
            long freedMb = freedBytes / 1048576;
            parts.Add(freedMb > 0 ? $"Limpeza segura: {freedMb:N0} MB liberados." : "Limpeza segura: pouco espa?o para liberar agora.");
            if (cleanupErrors > 0) parts.Add($"{cleanupErrors} item(ns) da limpeza com erro.");
            long ramFreedMb = ramFreedBytes / 1048576;
            if (totalB > 0 && totalA > 0)
                parts.Add($"RAM: {ramUsedB:0.0} -> {ramUsedA:0.0}/{ramTotalA:0.0} GB" + (ramFreedMb > 0 ? $" (limpeza liberou ~{ramFreedMb:N0} MB)." : "."));
            else
                parts.Add(ramFreedMb > 0 ? $"RAM: limpeza liberou ~{ramFreedMb:N0} MB." : "RAM: verificada.");

            string summary = "Resumo: " + string.Join(" ", parts);
            if (MakePcReadyStatus != null) MakePcReadyStatus.Text = summary;
            if (PcSummaryCopyStatus != null) PcSummaryCopyStatus.Text = "PC pronto: sequ?ncia segura conclu?da.";
            AddEvent("?", "PURGEX", "PC pronto", summary);
        }
        catch (Exception ex)
        {
            if (MakePcReadyStatus != null) MakePcReadyStatus.Text = "N?o foi poss?vel concluir. (" + ex.Message + ")";
        }
        finally
        {
            if (BtnMakePcReady != null) BtnMakePcReady.IsEnabled = true;
        }
    }

    private async void BtnNetworkTest_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        if (BtnNetworkTest != null) BtnNetworkTest.IsEnabled = false;
        if (NetworkTestStatus != null) NetworkTestStatus.Text = "Testando conexão...";
        try
        {
            bool hasNet = System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable();
            if (!hasNet)
            {
                if (NetworkTestStatus != null) NetworkTestStatus.Text = "Sem conexão de rede no momento.";
                return;
            }

            long? latencyMs = null;
            string target = "1.1.1.1";
            try
            {
                using var ping = new System.Net.NetworkInformation.Ping();
                var reply = await ping.SendPingAsync(target, 2500);
                if (reply.Status == System.Net.NetworkInformation.IPStatus.Success)
                    latencyMs = reply.RoundtripTime;
            }
            catch { }

            if (NetworkTestStatus != null)
            {
                if (latencyMs is long ms)
                    NetworkTestStatus.Text = $"Conectado. Latência aproximada: {ms} ms (ping {target}).";
                else
                    NetworkTestStatus.Text = "Conectado, mas não foi possível medir a latência agora (ping sem resposta).";
            }
        }
        catch (Exception ex)
        {
            if (NetworkTestStatus != null) NetworkTestStatus.Text = "Não foi possível testar a rede. (" + ex.Message + ")";
        }
        finally
        {
            if (BtnNetworkTest != null) BtnNetworkTest.IsEnabled = true;
        }
    }

    public string GetWeeklyReportFolder()
        => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PurgeX", "Reports");

    public string? TryGenerateWeeklyReport(bool force = false)
    {
        try
        {
            if (Runtime?.Settings == null) return null;
            if (!force)
            {
                if (!Runtime.Settings.WeeklyReportEnabled) return null;
                var last = Runtime.Settings.LastWeeklyReportUtc;
                if (last.HasValue && (DateTime.UtcNow - last.Value).TotalDays < 7) return null;
            }

            string folder = GetWeeklyReportFolder();
            System.IO.Directory.CreateDirectory(folder);
            string file = System.IO.Path.Combine(folder, $"PurgeX-Relatorio-Semanal-{DateTime.Now:yyyyMMdd-HHmm}.txt");

            EnsureAlertHistoryLoaded();
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(BuildPcReportText());
            sb.AppendLine();
            sb.AppendLine("Alertas recentes (?ltimos 10):");
            if (_alertHistory.Count == 0)
            {
                sb.AppendLine("- Nenhum alerta registrado.");
            }
            else
            {
                foreach (var line in _alertHistory.Take(10))
                    sb.AppendLine("- " + line);
            }

            System.IO.File.WriteAllText(file, sb.ToString(), System.Text.Encoding.UTF8);
            Runtime.Settings.LastWeeklyReportUtc = DateTime.UtcNow;
            Runtime.Settings.LastWeeklyReportPath = file;
            Runtime.Settings.Save();
            _lastExportedReportPath = file;

            if (PcSummaryCopyStatus != null)
                PcSummaryCopyStatus.Text = force ? "Relat?rio semanal gerado." : "Relat?rio semanal autom?tico gerado.";

            if (force && Runtime.Settings.NotifyActionResults)
                (Window.GetWindow(this) as MainWindow)?.ShowToastFromPage("Relat?rio semanal", "Relat?rio salvo na pasta local.", "\uE8C8");
            return file;
        }
        catch (Exception ex)
        {
            if (force && PcSummaryCopyStatus != null)
                PcSummaryCopyStatus.Text = "N?o foi poss?vel gerar o relat?rio. (" + ex.Message + ")";
            return null;
        }
    }

    private void BtnOpenReportFolder_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        try
        {
            string? path = _lastExportedReportPath;
            if (!string.IsNullOrWhiteSpace(path) && System.IO.File.Exists(path))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "/select,\"" + path + "\"",
                    UseShellExecute = true
                });
                if (PcSummaryCopyStatus != null) PcSummaryCopyStatus.Text = "Pasta do relatório aberta.";
                return;
            }

            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrWhiteSpace(docs) && System.IO.Directory.Exists(docs))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = docs,
                    UseShellExecute = true
                });
                if (PcSummaryCopyStatus != null) PcSummaryCopyStatus.Text = "Nenhum relatório exportado nesta sessão. Abri Documentos.";
                return;
            }

            if (PcSummaryCopyStatus != null) PcSummaryCopyStatus.Text = "Pasta não encontrada.";
        }
        catch (Exception ex)
        {
            if (PcSummaryCopyStatus != null) PcSummaryCopyStatus.Text = "Não foi possível abrir a pasta. (" + ex.Message + ")";
        }
    }

    private void BtnExportPcReport_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        try
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Exportar relatório do PC",
                Filter = "Arquivo de texto (*.txt)|*.txt",
                FileName = $"PurgeX-Relatorio-PC-{DateTime.Now:yyyyMMdd-HHmm}.txt",
                DefaultExt = ".txt",
                AddExtension = true
            };
            if (dlg.ShowDialog() != true) return;
            System.IO.File.WriteAllText(dlg.FileName, BuildPcReportText(), System.Text.Encoding.UTF8);
            _lastExportedReportPath = dlg.FileName;
            if (PcSummaryCopyStatus != null) PcSummaryCopyStatus.Text = "Relatório exportado.";
        }
        catch (Exception ex)
        {
            if (PcSummaryCopyStatus != null) PcSummaryCopyStatus.Text = "Não foi possível exportar. (" + ex.Message + ")";
        }
    }

    private void UpdatePcSummary()
    {
        if (PcSummaryText == null) return;
        string win = Environment.OSVersion.VersionString;
        try { win = System.Runtime.InteropServices.RuntimeInformation.OSDescription; } catch { }
        string cpu = string.IsNullOrWhiteSpace(Runtime?.CpuName) ? "não detectado" : Runtime.CpuName;
        string gpu = (Runtime?.Gpus != null && Runtime.Gpus.Count > 0) ? string.Join(", ", Runtime.Gpus.Select(g => GameCatalog.ShortGpuName(g.Name)).Where(n => !string.IsNullOrWhiteSpace(n))) : "não detectada";
        var mem = Optimizer.MemoryStatus();
        string ram = mem.Total > 0 ? $"{mem.Total / 1073741824.0:0.0} GB" : "não detectada";
        string disks = (Runtime?.Drives != null && Runtime.Drives.Count > 0)
            ? string.Join(" • ", Runtime.Drives.Take(4).Select(d => $"{d.Letter.Trim()} {d.Free / 1073741824.0:0.0} GB livres de {d.Total / 1073741824.0:0.0} GB"))
            : "não detectado";
        string ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "-";
        PcSummaryText.Text = $"Windows: {win}\nCPU: {cpu}\nGPU: {gpu}\nRAM: {ram}\nDiscos: {disks}\nPurgeX: v{ver}";
    }

    private sealed class AlertHistoryEntry { public string When { get; set; } = ""; public string Text { get; set; } = ""; }
    private readonly List<string> _alertHistory = new();
    private string? _lastExportedReportPath;
    private bool _alertHistoryLoaded;
    private string _lastAlertSignature = "";

    private static string AlertHistoryPath()
    {
        var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PurgeX");
        return System.IO.Path.Combine(dir, "alert-history.json");
    }

    private void EnsureAlertHistoryLoaded()
    {
        if (_alertHistoryLoaded) return;
        _alertHistoryLoaded = true;
        try
        {
            var path = AlertHistoryPath();
            if (!System.IO.File.Exists(path)) return;
            var json = System.IO.File.ReadAllText(path);
            var items = System.Text.Json.JsonSerializer.Deserialize<List<AlertHistoryEntry>>(json);
            if (items == null) return;
            foreach (var it in items.Where(x => !string.IsNullOrWhiteSpace(x?.Text)).Take(10))
                _alertHistory.Add($"[{it.When}] {it.Text}");
        }
        catch { }
    }

    private void SaveAlertHistory()
    {
        try
        {
            var path = AlertHistoryPath();
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            var items = _alertHistory.Take(10).Select(line =>
            {
                var m = System.Text.RegularExpressions.Regex.Match(line, @"^\[(?<w>[^\]]+)\]\s(?<t>.*)$");
                return new AlertHistoryEntry { When = m.Success ? m.Groups["w"].Value : "", Text = m.Success ? m.Groups["t"].Value : line };
            }).ToList();
            var json = System.Text.Json.JsonSerializer.Serialize(items);
            System.IO.File.WriteAllText(path, json);
        }
        catch { }
    }

    private void BtnClearAlertHistory_Click(object sender, RoutedEventArgs e)
    {
        EnsureAlertHistoryLoaded();
        _alertHistory.Clear();
        if (AlertHistoryList != null) AlertHistoryList.ItemsSource = new List<string>();
        try
        {
            var path = AlertHistoryPath();
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllText(path, "[]");
        }
        catch { }
    }

    private void RecordAlerts(List<string> reasons, string status)
    {
        EnsureAlertHistoryLoaded();
        var signature = status + "|" + string.Join("|", reasons);
        if (string.Equals(signature, _lastAlertSignature, StringComparison.Ordinal))
        {
            if (AlertHistoryList != null) AlertHistoryList.ItemsSource = _alertHistory.ToList();
            return;
        }
        var previous = _lastAlertSignature;
        _lastAlertSignature = signature;

        if (reasons.Count > 0)
        {
            string line = $"[{DateTime.Now:dd/MM HH:mm}] {status}: {string.Join(" ", reasons)}";
            if (_alertHistory.Count == 0 || !string.Equals(_alertHistory[0], line, StringComparison.Ordinal))
                _alertHistory.Insert(0, line);
        }
        else if (!string.IsNullOrEmpty(previous) && !previous.StartsWith("OK|", StringComparison.Ordinal))
        {
            string line = $"[{DateTime.Now:dd/MM HH:mm}] OK: alertas normalizados.";
            if (_alertHistory.Count == 0 || !string.Equals(_alertHistory[0], line, StringComparison.Ordinal))
                _alertHistory.Insert(0, line);
        }
        else
        {
            if (AlertHistoryList != null) AlertHistoryList.ItemsSource = _alertHistory.ToList();
            return;
        }

        if (_alertHistory.Count > 10) _alertHistory.RemoveRange(10, _alertHistory.Count - 10);
        SaveAlertHistory();
        if (AlertHistoryList != null) AlertHistoryList.ItemsSource = _alertHistory.ToList();
    }

    private void UpdateHealthQuickStatus()
    {
        if (HealthQuickSummary == null) return;
        var mem = Optimizer.MemoryStatus();
        double ramPct = mem.Total > 0 ? (double)(mem.Total - mem.Available) / mem.Total * 100.0 : 0;
        double ramUsedGb = mem.Total > 0 ? (mem.Total - mem.Available) / 1073741824.0 : 0;
        double ramTotalGb = mem.Total > 0 ? mem.Total / 1073741824.0 : 0;
        var c = Runtime.Drives.FirstOrDefault(d => d.Letter.StartsWith("C", StringComparison.OrdinalIgnoreCase));
        double? cFreeGb = c != null ? c.Free / 1073741824.0 : null;
        double? cFreePct = c != null && c.Total > 0 ? (double)c.Free / c.Total * 100.0 : null;
        float? cpuT = Runtime.Monitor.CpuTemperature;
        float? gpuT = MainGpuTemp();
        string gpuName = Runtime.Gpus.Count > 0 ? GameCatalog.ShortGpuName(Runtime.Gpus[0].Name) : "não detectada";

        var reasons = new List<string>();
        string status = "OK";
        string statusText = "Tudo certo por aqui";
        string statusBrush = "SuccessSoft";
        string statusFg = "Success";

        var st = Runtime?.Settings;
        int diskMinGb = Math.Clamp(st?.DiskMinFreeGb ?? 15, 1, 500);
        int ramHigh = Math.Clamp(st?.RamHighPercent ?? 85, 50, 99);
        int cpuHot = Math.Clamp(st?.CpuHotC ?? 85, 50, 110);
        int gpuHot = Math.Clamp(st?.GpuHotC ?? 82, 50, 110);
        int diskCritGb = Math.Max(2, Math.Min(5, diskMinGb / 3));
        int ramCrit = Math.Min(99, ramHigh + 10);
        int cpuCrit = Math.Min(110, cpuHot + 10);
        int gpuCrit = Math.Min(110, gpuHot + 8);

        var errs = OcCheck.ErrorsSince(DateTime.Now.AddDays(-7));
        if (errs.Whea > 0 || errs.GpuResets > 0) { status = "Crítico"; reasons.Add($"Erros de hardware recentes (WHEA {errs.Whea}, GPU {errs.GpuResets})."); }
        if (cFreeGb is double cf && cf < diskCritGb) { status = "Crítico"; reasons.Add($"Disco C: quase cheio ({cf:0.0} GB livres)."); }
        if (cpuT is float ct && ct >= cpuCrit) { status = "Crítico"; reasons.Add($"CPU muito quente ({ct:0} °C)."); }
        if (gpuT is float gtC && gtC >= gpuCrit) { status = "Crítico"; reasons.Add($"GPU muito quente ({gtC:0} °C)."); }
        if (ramPct >= ramCrit) { status = "Crítico"; reasons.Add($"RAM quase cheia ({ramPct:0}% usada)."); }

        if (status != "Crítico")
        {
            if (cFreeGb is double cf2 && cf2 < diskMinGb) { status = "Atenção"; reasons.Add($"Disco C: pouco espaço ({cf2:0.0} GB livres{(cFreePct is double p ? $", {p:0}%" : "")})."); }
            if (cpuT is float ct2 && ct2 >= cpuHot) { status = "Atenção"; reasons.Add($"CPU quente ({ct2:0} °C)."); }
            if (gpuT is float gt2 && gt2 >= gpuHot) { status = "Atenção"; reasons.Add($"GPU quente ({gt2:0} °C)."); }
            if (ramPct >= ramHigh) { status = "Atenção"; reasons.Add($"RAM alta ({ramPct:0}% usada)."); }
            var pending = _health.Where(h => h.Available && !h.Ok).Select(h => h.Title).Take(2).ToList();
            if (pending.Count > 0) { status = "Atenção"; reasons.Add("Pendências: " + string.Join(", ", pending) + "."); }
        }

        if (status == "Crítico") { statusText = "Precisa de atenção agora"; statusBrush = "DangerSoft"; statusFg = "Danger"; }
        else if (status == "Atenção") { statusText = "Alguns pontos para revisar"; statusBrush = "WarnSoft"; statusFg = "Warn"; }

        HealthStatusBadge.Background = (Brush)FindResource(statusBrush);
        HealthStatusBadgeText.Text = statusText;
        HealthStatusBadgeText.Foreground = (Brush)FindResource(statusFg);

        string cpu = cpuT is float ct3 ? $"{ct3:0} °C" : "sem leitura";
        string ram = mem.Total > 0 ? $"{ramUsedGb:0.0}/{ramTotalGb:0.0} GB ({ramPct:0}%)" : "sem leitura";
        string disk = cFreeGb is double cf3 ? $"{cf3:0.0} GB livres" : "não encontrado";
        string gpu = gpuT is float gt ? $"{gpuName} ({gt:0} °C)" : gpuName;
        HealthQuickSummary.Text = $"CPU: {cpu} • RAM: {ram} • Disco C: {disk} • GPU: {gpu}";
        HealthQuickReasons.Text = reasons.Count > 0 ? "Alertas: " + string.Join(" ", reasons) : "Nenhum alerta no momento (pelos dados disponíveis).";
        RecordAlerts(reasons, status);
    }
}
