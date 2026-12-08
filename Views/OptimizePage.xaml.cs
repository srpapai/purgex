using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace PurgeX;

/// <summary>
/// Aba OTIMIZA. As listas de ajustes continuam pertencendo à janela (o dashboard e
/// "Restaurar tudo" também as usam); aqui elas apenas são injetadas como as mesmas instâncias.
/// </summary>
public partial class OptimizePage : UserControl
{
    private List<BackgroundApp> _apps = new();
    private bool _optInit;
    private string _tweakCategory = "Todas";

    /// <summary>Colunas das três listas de ajustes, recalculadas quando a página muda de largura.</summary>
    public static readonly DependencyProperty TweakColumnsProperty = DependencyProperty.Register(
        nameof(TweakColumns), typeof(int), typeof(OptimizePage), new PropertyMetadata(1));

    public int TweakColumns
    {
        get => (int)GetValue(TweakColumnsProperty);
        set => SetValue(TweakColumnsProperty, value);
    }

    public OptimizePage()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdateColumns();
        Loaded += (_, _) => UpdateCompactUi();
    }

    public AppSettings Settings { get; set; } = null!;

    public IReadOnlyList<Tweak> GameTweaks { get; set; } = Array.Empty<Tweak>();
    public IReadOnlyList<Tweak> SystemTweaks { get; set; } = Array.Empty<Tweak>();
    public IReadOnlyList<Tweak> PrivacyTweaks { get; set; } = Array.Empty<Tweak>();

    /// <summary>Evento local da janela (histórico/toast).</summary>
    public Action<string, string, string, string> AddEvent { get; set; } = (_, _, _, _) => { };

    /// <summary>Atualiza o histórico global depois de registrar uma ação.</summary>
    public Action RefreshChangeHistory { get; set; } = () => { };

    /// <summary>Chama RestoreAllTweaksCore na janela, mantendo o acoplamento com MainWindow.Changes.cs.</summary>
    public Action<IEnumerable<Tweak>> RestoreTweaks { get; set; } = _ => { };

    /// <summary>Carrega a página quando ela é aberta (os ajustes do Windows só na primeira vez).</summary>
    public void Init()
    {
        App.Mark("opt: inicio");
        if (!_optInit)
        {
            _optInit = true;
            foreach (var t in GameTweaks)
                try { t.Refresh(); } catch (Exception ex) { t.Status = $"Não foi possível ler: {ex.Message}"; }
        }
        App.Mark("opt: ajustes de jogos");

        RefreshApps();
        App.Mark("opt: apps em segundo plano");
        UpdateRamStatus();

        if (OptSystemTweaks != null && OptSystemTweaks.ItemsSource == null)
        {
            // DISM é caro: consulta todos os recursos de uma vez, em paralelo, antes de ler os ajustes.
            App.Mark("opt: recursos DISM em paralelo");
            WindowsTweaks.RefreshFeatureStates(SystemTweaks);
            App.Mark("opt: recursos DISM prontos");
            foreach (var t in SystemTweaks)
            {
                App.Mark("opt: tweak " + t.Id);
                try { t.Refresh(); } catch (Exception ex) { t.Status = $"Não foi possível ler: {ex.Message}"; }
            }
        }
        App.Mark("opt: ajustes de sistema");

        if (OptPrivacyTweaks != null && OptPrivacyTweaks.ItemsSource == null)
        {
            foreach (var t in PrivacyTweaks)
                try { t.Refresh(); } catch (Exception ex) { t.Status = $"Não foi possível ler: {ex.Message}"; }
        }
        App.Mark("opt: privacidade");

        RefreshActionHistory();
        App.Mark("opt: historico");

        // As listas são associadas uma única vez; o filtro atua na CollectionView, sem
        // trocar ItemsSource (isso preserva os containers, o UIA e o foco dos ajustes).
        OptTweaks.ItemsSource = GameTweaks;
        if (OptSystemTweaks is not null) OptSystemTweaks.ItemsSource = SystemTweaks;
        if (OptPrivacyTweaks is not null) OptPrivacyTweaks.ItemsSource = PrivacyTweaks;
        if (OptApps is not null) OptApps.ItemsSource = _apps;
        ApplyFilter();
    }

    /// <summary>Exporta título, ID, estado e backup dos ajustes. Somente leitura: não toca registry nem backup.</summary>
    private async void BtnExportTweakReport_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Exportar relatório de ajustes (somente leitura)",
            Filter = "Relatório HTML (*.html)|*.html|Dados JSON (*.json)|*.json",
            DefaultExt = ".html",
            FileName = $"PURGEX-ajustes-{DateTime.Now:yyyyMMdd-HHmm}"
        };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        bool json = string.Equals(Path.GetExtension(dlg.FileName), ".json", StringComparison.OrdinalIgnoreCase);

        var oldContent = BtnExportTweakReport.Content;
        BtnExportTweakReport.IsEnabled = false;
        BtnExportTweakReport.Content = "GERANDO…";
        try
        {
            var backup = new Dictionary<string, string?>(Settings.TweakBackup, StringComparer.OrdinalIgnoreCase);
            // Backups salvos com IDs antigos continuam aparecendo no ajuste canônico; uma chave já canônica nunca é sobrescrita.
            foreach (var kv in Settings.TweakBackup.ToList())
            {
                string prefix = kv.Key.Split('.', 2)[0];
                string canonical = CoreLogic.CanonicalTweakId(prefix);
                if (canonical == prefix) continue;
                string key = canonical + kv.Key[prefix.Length..];
                if (!backup.ContainsKey(key)) backup[key] = kv.Value;
            }
            var data = new ReportData
            {
                AppVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "",
                Tweaks = AllTweaks().Select(t => ReportBuilder.FromTweak(t, backup)).ToList()
            };
            string text = json ? ReportBuilder.Json(data) : ReportBuilder.HtmlTweaks(data);
            await File.WriteAllTextAsync(dlg.FileName, text, new UTF8Encoding(true));
            AddEvent("?", "PURGEX", "Relatório de ajustes", $"Salvo em {dlg.FileName}");
        }
        catch (Exception ex)
        {
            ThemedDialog.Show(Window.GetWindow(this), "Não foi possível gerar o relatório:\n" + ex.Message,
                "PURGEX OTIMIZA", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            BtnExportTweakReport.Content = oldContent;
            BtnExportTweakReport.IsEnabled = true;
        }
    }

    private void ChkShowAdvancedOpt_Changed(object sender, RoutedEventArgs e)
    {
        bool show = ChkShowAdvancedOpt?.IsChecked == true;
        if (AdvancedTopButtons != null) AdvancedTopButtons.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (AdvancedSearchBorder != null) AdvancedSearchBorder.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Alterna só a densidade visual: nenhum ajuste é lido, escrito ou restaurado aqui.</summary>
    private void BtnCompact_Click(object sender, RoutedEventArgs e)
    {
        Settings.CompactTweaks = !Settings.CompactTweaks;
        Settings.Save();
        UpdateCompactUi();
    }

    private IEnumerable<Tweak> AllTweaks(bool distinct = true)
    {
        var all = GameTweaks.Concat(SystemTweaks).Concat(PrivacyTweaks);
        return distinct ? all.DistinctBy(t => t.Id, StringComparer.OrdinalIgnoreCase) : all;
    }

    private void UpdateCompactUi()
    {
        if (BtnCompact == null) return;
        bool compact = Settings?.CompactTweaks == true;
        BtnCompact.Content = compact ? "DETALHADO" : "MODO COMPACTO";
        BtnCompact.ToolTip = compact ? "Mostrar descrição, efeito e status" : "Ocultar descrições e colocar mais colunas";
        UpdateColumns();
    }

    private void UpdateColumns()
        => TweakColumns = CoreLogic.TweakColumnsForWidth(ActualWidth, Settings?.CompactTweaks == true);

    // ---------------- Filtro rápido: apenas visual da lista ----------------

    private void TweakSearch_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    /// <summary>Atalho Ctrl+F: foca a busca sem ler, escrever ou restaurar nenhum ajuste.</summary>
    public void FocusTweakSearch()
    {
        if (TweakSearch is null) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            TweakSearch.Focus();
            TweakSearch.SelectAll();
        }));
    }

    /// <summary>Busca global: navega para otimização e filtra pelo nome do ajuste.</summary>
    public void FocusTweak(string tweakTitle)
    {
        if (TweakSearch is null) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            TweakSearch.Text = tweakTitle ?? "";
            TweakSearch.Focus();
            TweakSearch.CaretIndex = TweakSearch.Text.Length;
        }));
    }

    private void TweakSearch_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        FocusFirstResult(FirstVisibleList(ViewCount(OptTweaks), ViewCount(OptSystemTweaks),
                                         ViewCount(OptPrivacyTweaks), ViewCount(OptApps)));
    }

    private void BtnClearFilter_Click(object sender, RoutedEventArgs e)
    {
        TweakSearch.Text = "";
        SetCategory("Todas");
        ApplyFilter();
    }

    private void FilterChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button chip) return;
        SetCategory(ChipCategory(chip));
        ApplyFilter();
    }

    private static string ChipCategory(Button chip) => chip.Name switch
    {
        nameof(ChipGames) => "Jogos",
        nameof(ChipSystem) => "Sistema",
        nameof(ChipPrivacy) => "Privacidade",
        nameof(ChipApps) => "Programas",
        _ => "Todas"
    };

    private void SetCategory(string category)
    {
        _tweakCategory = category;
        foreach (Button chip in new[] { ChipAll, ChipGames, ChipSystem, ChipPrivacy, ChipApps })
            chip.Tag = ChipCategory(chip) == category ? "True" : "False";
    }

    private bool TweakVisible(Tweak t, string category, string query)
    {
        if (_tweakCategory != "Todas" && _tweakCategory != category) return false;
        return CoreLogic.TweakMatchesSearch(query, t.Title, t.Description, t.Effect, t.Badge, t.Status, t.Id);
    }

    private static void SetViewFilter(ItemsControl list, Predicate<object> predicate)
    {
        if (list.ItemsSource is null) return;
        var view = CollectionViewSource.GetDefaultView(list.ItemsSource);
        view.Filter = predicate;
        view.Refresh();
    }

    private static int ViewCount(ItemsControl list)
        => list.ItemsSource is null ? 0 : CollectionViewSource.GetDefaultView(list.ItemsSource).Cast<object>().Count();

    /// <summary>Filtra as quatro listas e esconde os cartões vazios. Nenhum valor é lido ou escrito aqui.</summary>
    private void ApplyFilter()
    {
        if (TweakSearch == null || OptTweaks == null) return;
        string query = TweakSearch.Text;
        bool all = _tweakCategory == "Todas";

        int games = GameTweaks.Count(t => TweakVisible(t, "Jogos", query));
        int system = SystemTweaks.Count(t => TweakVisible(t, "Sistema", query));
        int privacy = PrivacyTweaks.Count(t => TweakVisible(t, "Privacidade", query));
        bool appsAllowed = all || _tweakCategory == "Programas";
        int apps = appsAllowed
            ? _apps.Count(a => CoreLogic.TweakMatchesSearch(query, a.Title, a.Detail, a.ProcessName))
            : 0;

        SetViewFilter(OptTweaks, o => o is Tweak t && TweakVisible(t, "Jogos", query));
        SetViewFilter(OptSystemTweaks, o => o is Tweak t && TweakVisible(t, "Sistema", query));
        SetViewFilter(OptPrivacyTweaks, o => o is Tweak t && TweakVisible(t, "Privacidade", query));
        SetViewFilter(OptApps, o => appsAllowed && o is BackgroundApp a
            && CoreLogic.TweakMatchesSearch(query, a.Title, a.Detail, a.ProcessName));

        OptAppsCard.Visibility = apps > 0 ? Visibility.Visible : Visibility.Collapsed;
        OptGamesCard.Visibility = games > 0 ? Visibility.Visible : Visibility.Collapsed;
        OptSystemCard.Visibility = system > 0 ? Visibility.Visible : Visibility.Collapsed;
        OptPrivacyCard.Visibility = privacy > 0 ? Visibility.Visible : Visibility.Collapsed;

        int total = games + system + privacy + apps;
        bool filtered = !all || !string.IsNullOrWhiteSpace(query);
        TweakFilterStatus.Text = CoreLogic.TweakFilterStatusText(games + system + privacy, apps, filtered);

        // Estado visual de "nada encontrado": o contador fica vermelho, sem mexer nas listas.
        bool empty = filtered && total == 0;
        TweakFilterStatus.Tag = empty ? "Empty" : "Ok";
        TweakFilterStatus.Foreground = empty
            ? TryFindResource("Accent") as Brush ?? TryFindResource("Muted") as Brush
            : TryFindResource("Faint") as Brush ?? TryFindResource("Muted") as Brush;

        if (filtered)
            FocusFirstResult(FirstVisibleList(games, system, privacy, apps));
        UpdateOptimizeSummary();
    }

    private ItemsControl? FirstVisibleList(int games, int system, int privacy, int apps)
    {
        if (_tweakCategory != "Todas")
            return _tweakCategory switch
            {
                "Jogos" => games > 0 ? OptTweaks : null,
                "Sistema" => system > 0 ? OptSystemTweaks : null,
                "Privacidade" => privacy > 0 ? OptPrivacyTweaks : null,
                "Programas" => apps > 0 ? OptApps : null,
                _ => null
            };
        if (games > 0) return OptTweaks;
        if (system > 0) return OptSystemTweaks;
        if (privacy > 0) return OptPrivacyTweaks;
        return apps > 0 ? OptApps : null;
    }

    private static IEnumerable<T> FindVisuals<T>(DependencyObject root) where T : DependencyObject
    {
        var queue = new Queue<DependencyObject>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            if (node is T match) yield return match;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                if (VisualTreeHelper.GetChild(node, i) is DependencyObject child) queue.Enqueue(child);
        }
    }

    private void FocusFirstResult(ItemsControl? list)
    {
        if (list is null) return;
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            list.UpdateLayout();
            var box = FindVisuals<CheckBox>(list).FirstOrDefault(b => b.IsVisible && b.ActualWidth > 0);
            if (box is null) return;
            box.BringIntoView();
            Keyboard.Focus(box);
        }));
    }

    public void UpdateRamStatus()
    {
        var (total, avail) = Optimizer.MemoryStatus();
        if (total == 0) return;
        double used = total - avail;
        OptRamText.Text = $"{used / 1073741824.0:0.0} de {total / 1073741824.0:0.0} GB \u00B7 {used / total:P0}";
        OptRamBar.ScaleX = used / total;
        if (OptSummaryRam != null) OptSummaryRam.Text = $"RAM livre: {avail / 1073741824.0:0.0} GB / {total / 1073741824.0:0.0} GB";
    }

    public void RefreshApps()
    {
        _apps = Optimizer.ListApps();
        OptApps.ItemsSource = _apps;
        ApplyFilter();
    }

    private void UpdateOptimizeSummary()
    {
        if (OptSummaryApps == null) return;
        int marked = _apps.Count(a => a.Selected);
        int gamesOn = GameTweaks.Count(t => t.IsOn);
        int sysOn = SystemTweaks.Count(t => t.IsOn);
        int privOn = PrivacyTweaks.Count(t => t.IsOn);
        int totalOn = gamesOn + sysOn + privOn;
        int totalTweaks = GameTweaks.Count + SystemTweaks.Count + PrivacyTweaks.Count;
        OptSummaryApps.Text = $"Apps marcados: {marked}/{_apps.Count}";
        OptSummaryTweaks.Text = $"Ajustes ativos: {totalOn}/{totalTweaks}";
        if (OptAppsCount != null) OptAppsCount.Text = $"{marked}/{_apps.Count} marcados";
        if (OptGamesCount != null) OptGamesCount.Text = $"{gamesOn}/{GameTweaks.Count} ativos";
        if (OptSystemCount != null) OptSystemCount.Text = $"{sysOn}/{SystemTweaks.Count} ativos";
        if (OptPrivacyCount != null) OptPrivacyCount.Text = $"{privOn}/{PrivacyTweaks.Count} ativos";
        if (ChipAll != null) ChipAll.Content = $"TODOS ({totalTweaks})";
        if (ChipGames != null) ChipGames.Content = $"JOGOS ({gamesOn}/{GameTweaks.Count})";
        if (ChipSystem != null) ChipSystem.Content = $"SISTEMA ({sysOn}/{SystemTweaks.Count})";
        if (ChipPrivacy != null) ChipPrivacy.Content = $"PRIVACIDADE ({privOn}/{PrivacyTweaks.Count})";
        if (ChipApps != null) ChipApps.Content = $"PROGRAMAS ({marked}/{_apps.Count})";
    }

    /// <summary>Usado por RestoreAllTweaksCore e pelo undo: reapresenta as três listas na interface.</summary>
    public void RefreshTweakLists() => ApplyFilter();

    /// <summary>Guarda o estado anterior dos ajustes antes de uma ação, para permitir desfazer só ela.</summary>
    public void RecordAction(string name, IEnumerable<Tweak> tweaks)
    {
        var list = tweaks.DistinctBy(t => t.Id).ToList();
        if (list.Count == 0) return;

        var states = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in list)
        {
            try { states[t.Id] = t.Read() ?? false; }
            catch { states[t.Id] = t.IsOn; }
        }

        var (totalB, availB) = Optimizer.MemoryStatus();
        int procB = 0;
        try { procB = System.Diagnostics.Process.GetProcesses().Length; } catch { }

        Settings.ActionHistory.Add(new TweakActionRecord
        {
            When = DateTime.Now,
            Name = name,
            States = states,
            Backup = new Dictionary<string, string?>(Settings.TweakBackup),
            RamTotalGb = totalB > 0 ? totalB / 1073741824.0 : 0,
            RamUsedGbBefore = totalB > 0 ? (totalB - availB) / 1073741824.0 : 0,
            ProcessCountBefore = procB
        });
        if (Settings.ActionHistory.Count > 20) Settings.ActionHistory.RemoveAt(0);

        ChangeJournal.Record(Settings, "Tweak", name,
            $"{list.Count} ajuste(s): " + string.Join(", ", list.Take(8).Select(t => t.Title)),
            "TweakBackup", Settings.TweakBackup);

        RefreshActionHistory();
        RefreshChangeHistory();
    }

    private List<TweakActionRecord> _displayedActionHistory = new();
    private List<TweakSnapshot> _displayedSnapshots = new();

    public void RefreshActionHistory()
    {
        if (ActionHistoryList == null) return;
        _displayedActionHistory = Settings.ActionHistory.AsEnumerable().Reverse().ToList();
        var items = _displayedActionHistory
            .Select(a =>
            {
                string delta = (a.RamTotalGb > 0 && a.RamUsedGbAfter > 0)
                    ? $" \u00B7 RAM {a.RamUsedGbBefore:0.0}→{a.RamUsedGbAfter:0.0}GB"
                    : "";
                return $"{a.When:dd/MM HH:mm} \u00B7 {a.Name}{delta}";
            }).ToList();
        ActionHistoryList.ItemsSource = items;
        BtnUndoLastAction.IsEnabled = items.Count > 0;
        BtnClearHistory.IsEnabled = items.Count > 0;
        if (BtnUndoSelectedAction != null) BtnUndoSelectedAction.IsEnabled = ActionHistoryList.SelectedIndex >= 0;
        if (items.Count == 0) HistoryStatus.Text = "Nenhuma ação registrada ainda.";
        SupportReportContext.LastActionsSummary = string.Join(" | ", _displayedActionHistory.Take(10).Select(a => $"{a.When:dd/MM HH:mm} {a.Name} ({a.States.Count})"));
        RefreshSnapshots();
    }

    private void RefreshSnapshots()
    {
        if (SnapshotList == null) return;
        _displayedSnapshots = Settings.TweakSnapshots.AsEnumerable().Reverse().ToList();
        SnapshotList.ItemsSource = _displayedSnapshots.Select(s => $"{s.When:dd/MM HH:mm} · {s.Name} ({s.States.Count} ajustes)").ToList();
        if (SnapshotStatus != null && _displayedSnapshots.Count == 0) SnapshotStatus.Text = "Nenhum snapshot ainda. Crie um para guardar o estado atual.";
        SupportReportContext.SnapshotsSummary = _displayedSnapshots.Count == 0 ? "" : string.Join(" | ", _displayedSnapshots.Take(5).Select(s => $"{s.When:dd/MM HH:mm} {s.Name}"));
    }

    private void ActionHistoryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (BtnUndoSelectedAction != null) BtnUndoSelectedAction.IsEnabled = ActionHistoryList.SelectedIndex >= 0;
    }

    private (List<string> willChange, int alreadyOk, int unknown) PreviewStateChanges(Dictionary<string, bool> desired)
    {
        var all = GameTweaks.Concat(SystemTweaks).Concat(PrivacyTweaks)
            .ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        var willChange = new List<string>();
        int alreadyOk = 0, unknown = 0;
        foreach (var (id, wantOn) in desired)
        {
            if (!all.TryGetValue(CoreLogic.CanonicalTweakId(id), out var t)) { unknown++; continue; }
            bool cur;
            try { cur = t.Read() ?? t.IsOn; } catch { cur = t.IsOn; }
            if (cur == wantOn) alreadyOk++; else willChange.Add(t.Title);
        }
        return (willChange, alreadyOk, unknown);
    }

    private void BtnUndoSelectedAction_Click(object sender, RoutedEventArgs e)
    {
        int idx = ActionHistoryList.SelectedIndex;
        if (idx < 0 || idx >= _displayedActionHistory.Count) return;
        var rec = _displayedActionHistory[idx];
        var (willChange, alreadyOk, unknown) = PreviewStateChanges(rec.States);
        string preview = willChange.Count == 0
            ? "Nenhum ajuste precisa mudar (já estão no estado desejado)."
            : $"Vão mudar {willChange.Count} ajuste(s):\n  • " + string.Join("\n  • ", willChange.Take(12)) + (willChange.Count > 12 ? $"\n  • ... e mais {willChange.Count - 12}" : "");
        string msg = $"Desfazer ação \"{rec.Name}\" ({rec.When:dd/MM HH:mm})?\n\n{preview}\n\nJá no estado desejado: {alreadyOk}. Não encontrados: {unknown}.\n\nMelhor esforço: se ações posteriores alteraram os mesmos ajustes, o resultado pode diferir do original.";
        if (ThemedDialog.Show(Window.GetWindow(this), msg, "PURGEX OTIMIZA", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            var failed = new List<string>();
            var all = GameTweaks.Concat(SystemTweaks).Concat(PrivacyTweaks)
                                .ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var (id, wasOn) in rec.States)
            {
                if (!all.TryGetValue(CoreLogic.CanonicalTweakId(id), out var t)) continue;
                try { t.Write(wasOn, Settings); t.Refresh(); }
                catch (Exception ex) { failed.Add($"{t.Title}: {ex.Message}"); }
            }
            Settings.ActionHistory.Remove(rec);
            Settings.Save();
            RefreshTweakLists();
            RefreshActionHistory();
            string status = failed.Count == 0
                ? $"Ação \"{rec.Name}\" desfeita."
                : $"Ação \"{rec.Name}\" desfeita parcialmente: {string.Join(" | ", failed)}";
            HistoryStatus.Text = status;
            AddEvent(failed.Count == 0 ? "?" : "!", "PURGEX", "Desfazer ação", rec.Name);
        }
        catch (Exception ex)
        {
            HistoryStatus.Text = "Não foi possível desfazer a ação. (" + ex.Message + ")";
            AddEvent("!", "PURGEX", "Desfazer ação", ex.Message);
        }
    }

    private void BtnClearHistory_Click(object sender, RoutedEventArgs e)
    {
        Settings.ActionHistory.Clear();
        Settings.Save();
        RefreshActionHistory();
        HistoryStatus.Text = "Histórico limpo. Os ajustes atuais não foram alterados.";
    }

    private void CreateAutoSnapshot(string name)
    {
        try
        {
            var all = GameTweaks.Concat(SystemTweaks).Concat(PrivacyTweaks).DistinctBy(t => t.Id).ToList();
            var states = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in all) { try { states[t.Id] = t.Read() ?? false; } catch { states[t.Id] = t.IsOn; } }
            Settings.TweakSnapshots.Add(new TweakSnapshot { Name = name, When = DateTime.Now, States = states });
            if (Settings.TweakSnapshots.Count > 20) Settings.TweakSnapshots.RemoveAt(0);
            Settings.Save();
            try { Settings.AddActionLog("Otimiza??o: " + name, "ok"); } catch { }
            RefreshSnapshots();
        }
        catch { }
    }

    private void BtnCreateSnapshot_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var all = GameTweaks.Concat(SystemTweaks).Concat(PrivacyTweaks).DistinctBy(t => t.Id).ToList();
            var states = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in all)
            {
                try { states[t.Id] = t.Read() ?? false; } catch { states[t.Id] = t.IsOn; }
            }
            string name = (SnapshotNameBox?.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name)) name = $"Snapshot {DateTime.Now:dd/MM HH:mm}";
            Settings.TweakSnapshots.Add(new TweakSnapshot { Name = name, When = DateTime.Now, States = states });
            if (Settings.TweakSnapshots.Count > 20) Settings.TweakSnapshots.RemoveAt(0);
            Settings.Save();
            RefreshSnapshots();
            if (SnapshotNameBox != null) SnapshotNameBox.Text = "";
            HistoryStatus.Text = $"Snapshot '{name}' criado com {states.Count} ajustes.";
        }
        catch (Exception ex) { HistoryStatus.Text = "Não foi possível criar o snapshot. (" + ex.Message + ")"; }
    }

    private void BtnRestoreSnapshot_Click(object sender, RoutedEventArgs e)
    {
        int idx = SnapshotList?.SelectedIndex ?? -1;
        if (idx < 0 || idx >= _displayedSnapshots.Count) { HistoryStatus.Text = "Selecione um snapshot."; return; }
        var snap = _displayedSnapshots[idx];
        var (willChange, alreadyOk, unknown) = PreviewStateChanges(snap.States);
        string preview = willChange.Count == 0
            ? "Nenhum ajuste precisa mudar (já estão no estado salvo)."
            : $"Vão mudar {willChange.Count} ajuste(s):\n  • " + string.Join("\n  • ", willChange.Take(12)) + (willChange.Count > 12 ? $"\n  • ... e mais {willChange.Count - 12}" : "");
        string msg = $"Restaurar snapshot '{snap.Name}' ({snap.When:dd/MM HH:mm})?\n\n{preview}\n\nJá no estado salvo: {alreadyOk}. Não encontrados: {unknown}.";
        if (ThemedDialog.Show(Window.GetWindow(this), msg, "PURGEX OTIMIZA", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            var all = GameTweaks.Concat(SystemTweaks).Concat(PrivacyTweaks).ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
            var failed = new List<string>();
            foreach (var (id, on) in snap.States)
            {
                if (!all.TryGetValue(CoreLogic.CanonicalTweakId(id), out var t)) continue;
                try { t.Write(on, Settings); t.Refresh(); } catch (Exception ex) { failed.Add($"{t.Title}: {ex.Message}"); }
            }
            Settings.Save();
            RefreshTweakLists();
            RefreshSnapshots();
            HistoryStatus.Text = failed.Count == 0 ? $"Pronto! Restaurei o snapshot '{snap.Name}' com sucesso." : $"Quase lá! Restaurei o snapshot '{snap.Name}', mas alguns ajustes não voltaram: {string.Join(" | ", failed)}";
            AddEvent(failed.Count == 0 ? "?" : "!", "PURGEX", "Snapshot", $"Restaurado: {snap.Name}");
        }
        catch (Exception ex) { HistoryStatus.Text = "Não foi possível restaurar o snapshot. (" + ex.Message + ")"; }
    }

    private void BtnDeleteSnapshot_Click(object sender, RoutedEventArgs e)
    {
        int idx = SnapshotList?.SelectedIndex ?? -1;
        if (idx < 0 || idx >= _displayedSnapshots.Count) { HistoryStatus.Text = "Selecione um snapshot."; return; }
        var snap = _displayedSnapshots[idx];
        Settings.TweakSnapshots.Remove(snap);
        Settings.Save();
        RefreshSnapshots();
        HistoryStatus.Text = $"Snapshot '{snap.Name}' excluído.";
    }

    private void BtnUndoLastAction_Click(object sender, RoutedEventArgs e) => UndoLastAction();

    public string UndoLastAction()
    {
        if (Settings.ActionHistory.Count == 0) { RefreshActionHistory(); return "Nenhuma ação para desfazer."; }
        var last = Settings.ActionHistory[^1];
        string msg = CoreLogic.BuildUndoConfirmation(last.Name, last.When, last.States.Count);
        if (ThemedDialog.Show(Window.GetWindow(this), msg, "PURGEX OTIMIZA", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return "Cancelado.";
        try
        {
            var failed = new List<string>();
            var all = GameTweaks.Concat(SystemTweaks).Concat(PrivacyTweaks)
                                .ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var (id, wasOn) in last.States)
            {
                if (!all.TryGetValue(CoreLogic.CanonicalTweakId(id), out var t)) continue;
                try { t.Write(wasOn, Settings); t.Refresh(); }
                catch (Exception ex) { failed.Add($"{t.Title}: {ex.Message}"); }
            }

            // O backup original volta a ser o que era antes da ação desfeita.
            Settings.TweakBackup = new Dictionary<string, string?>(last.Backup);
            Settings.ActionHistory.RemoveAt(Settings.ActionHistory.Count - 1);
            Settings.Save();
            RefreshTweakLists();
            RefreshActionHistory();
            string status = failed.Count == 0
                ? $"Pronto! Desfiz a ação \"{last.Name}\"."
                : $"Quase lá! Desfiz a ação \"{last.Name}\", mas alguns ajustes não voltaram: {string.Join(" | ", failed)}";
            HistoryStatus.Text = status;
            AddEvent(failed.Count == 0 ? "?" : "!", "PURGEX", "Desfazer ação", last.Name);
            return status;
        }
        catch (Exception ex)
        {
            string status = "Não foi possível desfazer a ação. (" + ex.Message + ")";
            HistoryStatus.Text = status;
            AddEvent("!", "PURGEX", "Desfazer ação", ex.Message);
            return status;
        }
    }

    // ---------------- Presets ----------------

    /// <summary>Confirmação de impacto: mostra exatamente o que será mudado antes de aplicar.</summary>
    private static bool ConfirmImpact(string presetName, IEnumerable<Tweak> tweaks, string note)
    {
        var list = tweaks.ToList();
        var items = list.Select(t => t.Title
            + (t.IsAdvanced ? " [avançado]" : "")
            + (t.NeedsRestart ? " (requer reiniciar)" : "")).ToList();
        bool hasAdvanced = list.Any(t => t.IsAdvanced);
        string advNote = hasAdvanced
            ? "Inclui ajuste(s) avançado(s): leia o impacto antes de confirmar. Nada é ativado sem sua confirmação e você pode desfazer/restaurar depois."
            : "";
        string fullNote = string.Join("\n\n", new[] { note, advNote }.Where(s => !string.IsNullOrWhiteSpace(s)));
        string msg = CoreLogic.BuildImpactMessage(presetName, items, fullNote);
        return ThemedDialog.Show(msg, "PURGEX - confirmação de impacto",
                               MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
    }

    /// <summary>Aplica os ajustes e devolve as falhas, para não mostrar "aplicado" quando algo deu errado.</summary>
    private IReadOnlyList<string> ApplyPreset(IEnumerable<Tweak> tweaks, string? actionName = null)
    {
        var list = tweaks.ToList();
        if (actionName != null) RecordAction(actionName, list);
        var failed = new List<string>();
        foreach (var t in list)
        {
            try { t.Write(true, Settings); t.Refresh(); }
            catch (Exception ex)
            {
                string msg = $"{t.Title}: {ex.Message}";
                failed.Add(msg);
                t.Status = "Não foi possível aplicar: " + ex.Message;
            }
        }
        if (actionName != null && Settings.ActionHistory.Count > 0)
        {
            var last = Settings.ActionHistory[^1];
            if (string.Equals(last.Name, actionName, StringComparison.Ordinal))
            {
                var (totalA, availA) = Optimizer.MemoryStatus();
                last.RamUsedGbAfter = totalA > 0 ? (totalA - availA) / 1073741824.0 : 0;
                if (last.RamTotalGb <= 0 && totalA > 0) last.RamTotalGb = totalA / 1073741824.0;
                try { last.ProcessCountAfter = System.Diagnostics.Process.GetProcesses().Length; } catch { }
            }
        }
        Settings.Save();
        RefreshTweakLists();
        return failed;
    }

    private void ReportFailures(IReadOnlyList<string> failed, TextBlock status, string context)
    {
        if (failed.Count == 0) return;
        string text = $"{failed.Count} ajuste(s) falharam em {context}: {string.Join(" | ", failed)}";
        status.Text = string.IsNullOrWhiteSpace(status.Text) ? text : status.Text + " " + text;
        AddEvent("!", "PURGEX", "Falha: " + context, string.Join(" | ", failed));
    }

    private static string BuildPresetSummary(string presetName, int total, int failedCount, long totalBytesBefore, long availBytesBefore, long totalBytesAfter, long availBytesAfter, string? extra = null)
    {
        int okCount = Math.Max(0, total - failedCount);
        string beforeAfter = "";
        if (totalBytesBefore > 0 && totalBytesAfter > 0)
        {
            double usedB = (totalBytesBefore - availBytesBefore) / 1073741824.0;
            double usedA = (totalBytesAfter - availBytesAfter) / 1073741824.0;
            double totalG = totalBytesAfter / 1073741824.0;
            beforeAfter = $" RAM antes/depois: {usedB:0.0} -> {usedA:0.0}/{totalG:0.0} GB.";
        }
        string extraMsg = string.IsNullOrWhiteSpace(extra) ? "" : " " + extra.Trim();
        if (failedCount == 0)
            return $"Resumo pós-ação: {okCount} ajuste(s) aplicado(s) no preset \"{presetName}\".{beforeAfter} O que foi feito: ajustes do preset aplicados.{extraMsg}";
        return $"Resumo pós-ação: {okCount} ajuste(s) aplicado(s), {failedCount} falharam no preset \"{presetName}\".{beforeAfter} O que foi feito: parte do preset foi aplicada; veja os detalhes abaixo.{extraMsg}";
    }

    /// <summary>
    /// Preset do modo iniciante: uma confirmação mostra todos os ajustes antes da escrita.
    /// Só entram IDs curados e reversíveis — nunca HAGS, energia, BIOS, rede ou segurança.
    /// Devolve o texto de status para o dashboard exibir; nada é escrito se o usuário cancelar.
    /// </summary>
    public string ApplyBeginnerPreset() => ApplyOptimizationProfile("normal");

    public string ApplyOptimizationProfile(string profileId)
    {
        var profile = CoreLogic.GetOptimizationProfile(profileId, Settings.CustomOptimizationProfileIds);
        if (profile == null) return "Perfil não encontrado.";

        var all = GameTweaks.Concat(SystemTweaks).Concat(PrivacyTweaks)
            .GroupBy(t => t.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var tweaks = profile.TweakIds
            .Select(CoreLogic.CanonicalTweakId)
            .Where(all.ContainsKey).Select(id => all[id]).ToList();
        if (tweaks.Count == 0) return "Nenhum ajuste disponível para este perfil.";

        string note = profile.Id switch
        {
            "games" => "Foco em jogos. Ajustes reversíveis; sem hibernação, CompactOS, BIOS, drivers ou segurança.",
            "editing" => "Foco em edição/criação. Ajustes reversíveis; sem mexer em segurança, BIOS ou drivers.",
            "normal" => "Somente ajustes do usuário, reversíveis. Nada de BIOS, drivers, energia (HAGS/powercfg), rede ou segurança.",
            "aggressive" => "Perfil agressivo, mas seguro e reversível. Sem segurança, BIOS, drivers, hibernação ou CompactOS. Pode exigir reinício em alguns ajustes.",
            _ => "Ajustes reversíveis. Nada de segurança, BIOS ou drivers."
        };

        if (!ConfirmImpact(profile.Name, tweaks, note))
            return "Cancelado.";

        if (Settings.AutoSnapshotBeforeProfile)
            CreateAutoSnapshot($"Antes de {profile.Name}");

        var (totalB, availB) = Optimizer.MemoryStatus();
        var failed = ApplyPreset(tweaks, $"Perfil {profile.Name}");
        var (totalA, availA) = Optimizer.MemoryStatus();
        int restart = tweaks.Count(t => t.NeedsRestart);
        string beforeAfter = "";
        if (totalB > 0 && totalA > 0)
        {
            double usedB = (totalB - availB) / 1073741824.0;
            double usedA = (totalA - availA) / 1073741824.0;
            double totalG = totalA / 1073741824.0;
            beforeAfter = $" RAM: {usedB:0.0}→{usedA:0.0}/{totalG:0.0} GB.";
        }
        string restartMsg = restart > 0 ? $" {restart} podem precisar de reinício." : "";
        int okCount = tweaks.Count - failed.Count;
        string status = failed.Count == 0
            ? $"Resumo pós-otimização: {okCount} ajuste(s) aplicado(s) no perfil \"{profile.Name}\".{restartMsg}{beforeAfter} O que melhorou: configurações do perfil aplicadas com segurança. Você pode desfazer em 'Desfazer última ação'."
            : $"Resumo pós-otimização: {okCount} ajuste(s) aplicado(s), {failed.Count} falharam no perfil \"{profile.Name}\".{restartMsg}{beforeAfter} O que foi feito: parte do perfil foi aplicada; veja detalhes em Otimização.";
        PresetStatus.Text = status;
        if (ProfileQuickStatus != null) ProfileQuickStatus.Text = status;
        if (ProfileQuickStatusIcon != null)
            ProfileQuickStatusIcon.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, failed.Count == 0 ? "Success" : "Warn");
        AddEvent(failed.Count == 0 ? "?" : "!", "PURGEX", $"Perfil {profile.Name}", status);
        RefreshChangeHistory();
        return status;
    }

    private void ProfileBasic_Click(object sender, RoutedEventArgs e) => ApplyOptimizationProfile("normal");
    private void ProfileGames_Click(object sender, RoutedEventArgs e) => ApplyOptimizationProfile("games");
    private void ProfileWork_Click(object sender, RoutedEventArgs e) => ApplyOptimizationProfile("editing");
    private void BtnAggressive_Click(object sender, RoutedEventArgs e) => ApplyOptimizationProfile("aggressive");

    private void BtnMaxPerf_Click(object sender, RoutedEventArgs e)
    {
        // "Máximo desempenho" ? o único preset que mexe em hibernação e CompactOS.
        var tweaks = GameTweaks.ToList();
        if (!ConfirmImpact("Máximo desempenho", tweaks,
                           "Inclui desativar a hibernação (libera hiberfil.sys) e compactar o sistema (CompactOS).")) return;
        try
        {
            var (totalB, availB) = Optimizer.MemoryStatus();
            var failed = ApplyPreset(tweaks, "Máximo desempenho");
            var (totalA, availA) = Optimizer.MemoryStatus();
            string status = BuildPresetSummary("Máximo desempenho", tweaks.Count, failed.Count, totalB, availB, totalA, availA);
            PresetStatus.Text = status;
            ReportFailures(failed, PresetStatus, "\"Máximo desempenho\"");
            AddEvent(failed.Count == 0 ? "?" : "!", "PURGEX", "Preset", status);
        }
        catch (Exception ex) { PresetStatus.Text = "Não foi possível aplicar o preset. (" + ex.Message + ")"; }
    }

    private void BtnBattery_Click(object sender, RoutedEventArgs e)
    {
        // visualfx est? entre os ajustes de sistema; backgroundapps, entre os de jogos.
        var tweaks = GameTweaks.Concat(SystemTweaks).Concat(PrivacyTweaks)
                                .Where(t => CoreLogic.IsBatterySaverTweak(t.Id)).ToList();
        if (!ConfirmImpact("Economia de bateria", tweaks,
                           "Não desativa hibernação, CompactOS nem recursos de segurança.")) return;
        try
        {
            var (totalB, availB) = Optimizer.MemoryStatus();
            var failed = ApplyPreset(tweaks, "Economia de bateria");
            var (totalA, availA) = Optimizer.MemoryStatus();
            string status = BuildPresetSummary("Economia de bateria", tweaks.Count, failed.Count, totalB, availB, totalA, availA);
            PresetStatus.Text = status;
            ReportFailures(failed, PresetStatus, "\"Economia de bateria\"");
            AddEvent(failed.Count == 0 ? "?" : "!", "PURGEX", "Preset", status);
        }
        catch (Exception ex) { PresetStatus.Text = "Não foi possível aplicar o preset. (" + ex.Message + ")"; }
    }

    private async void BtnGameOpt_Click(object sender, RoutedEventArgs e)
    {
        // Mantém só os ajustes voltados a jogos: hibernação e CompactOS ficam no "Máximo desempenho".
        var tweaks = GameTweaks.Where(t => CoreLogic.IsGameSafeTweak(t.Id)).ToList();
        var toClose = _apps.Where(a => a.Selected).ToList();

        // A confirmação mostra exatamente quais programas serão fechados ? inclusive os
        // marcados que estão escondidos pelo filtro, pois eles também entram em toClose.
        string query = TweakSearch?.Text ?? "";
        bool appsAllowed = _tweakCategory == "Todas" || _tweakCategory == "Programas";
        bool hiddenSelected = toClose.Any(a => !appsAllowed
            || !CoreLogic.TweakMatchesSearch(query, a.Title, a.Detail, a.ProcessName));
        string names = string.Join(", ", toClose.Take(10).Select(a => a.Title))
            + (toClose.Count > 10 ? "..." : "");
        string note = "Também limpa a memória e fecha os programas marcados. Não mexe em hibernação nem CompactOS.\n"
            + (toClose.Count == 0 ? "Nenhum programa marcado para fechar."
                                  : $"Programas marcados para fechar ({toClose.Count}): {names}")
            + (hiddenSelected ? "\nAlguns itens marcados estão ocultos pelo filtro e também serão fechados." : "");
        if (!ConfirmImpact("Otimizar para jogos", tweaks, note)) return;

        BtnGameOpt.IsEnabled = false;
        BtnGameOpt.Content = "OTIMIZANDO...";
        GameOptStatus.Text = "";
        try
        {
            var (totalB, availB) = Optimizer.MemoryStatus();
            var failed = ApplyPreset(tweaks, "Otimizar para jogos");
            var (totalAfterTweaks, availAfterTweaks) = Optimizer.MemoryStatus();

            string extra = "";
            if (toClose.Count == 0)
            {
                extra = "Nenhum programa marcado para fechar. Memória não foi limpa (nenhum app selecionado).";
                string statusNoClose = BuildPresetSummary("Otimizar para jogos", tweaks.Count, failed.Count, totalB, availB, totalAfterTweaks, availAfterTweaks, extra);
                GameOptStatus.Text = statusNoClose;
                ReportFailures(failed, GameOptStatus, "\"Otimizar para jogos\"");
                AddEvent(failed.Count == 0 ? "?" : "!", "PURGEX", "Otimizar para jogos", statusNoClose);
                return; // o finally reabilita o botão
            }

            var closed = await Task.Run(() => Optimizer.CloseApps(toClose));
            var mem = await Task.Run(Optimizer.CleanMemory);
            var (totalA, availA) = Optimizer.MemoryStatus();
            long freedMb = mem.FreedBytes / 1048576;
            string freedMsg = freedMb > 0 ? $"liberei {freedMb:N0} MB de memória" : "a memória já estava bem leve";
            extra = $"Memória: {freedMsg}.";
            if (closed.Closed.Count > 0) extra += $" Fechei: {string.Join(", ", closed.Closed)}.";
            if (closed.NotClosed.Count > 0) extra += $" Não consegui fechar: {string.Join(", ", closed.NotClosed)}.";
            if (!string.IsNullOrWhiteSpace(mem.StandbyError)) extra += $" Aviso: {mem.StandbyError}.";

            string status = BuildPresetSummary("Otimizar para jogos", tweaks.Count, failed.Count, totalB, availB, totalA, availA, extra);
            GameOptStatus.Text = status;
            ReportFailures(failed, GameOptStatus, "\"Otimizar para jogos\"");
            RefreshApps();
            UpdateRamStatus();
            bool allOk = failed.Count == 0 && closed.NotClosed.Count == 0 && string.IsNullOrWhiteSpace(mem.StandbyError);
            AddEvent(allOk ? "?" : "!", "PURGEX", "Otimizar para jogos", status);
        }
        catch (Exception ex) { GameOptStatus.Text = "Não foi possível otimizar para jogos. (" + ex.Message + ")"; }
        finally
        {
            BtnGameOpt.IsEnabled = true;
            BtnGameOpt.Content = "OTIMIZAR PARA JOGOS";
        }
    }

    private void BtnRefreshApps_Click(object sender, RoutedEventArgs e) => RefreshApps();

    private async void BtnOptimize_Click(object sender, RoutedEventArgs e)
    {
        var toClose = _apps.Where(a => a.Selected).ToList();
        string list = toClose.Count == 0 ? "nenhum programa marcado"
                                         : string.Join("\n", toClose.Select(a => $"  • {a.Title}"));
        var r = ThemedDialog.Show(Window.GetWindow(this), "O PURGEX OTIMIZA vai:\n\n" +
                                "1. Limpar a memória em espera e enxugar a RAM dos programas.\n" +
                                $"2. Fechar os programas marcados:\n{list}\n\n" +
                                "Salve o que estiver aberto nesses programas antes. Continuar?",
                                "PURGEX OTIMIZA", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;

        var (totalB, availB) = Optimizer.MemoryStatus();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        BtnOptimize.IsEnabled = false;
        BtnOptimize.Content = "OTIMIZANDO…";
        OptResult.Text = "";
        if (OptBeforeAfterCard != null) OptBeforeAfterCard.Visibility = Visibility.Collapsed;
        var closeResult = await Task.Run(() => Optimizer.CloseApps(toClose));
        var mem = await Task.Run(Optimizer.CleanMemory); // depois de fechar, para contar a memória liberada por eles também
        sw.Stop();
        var (totalA, availA) = Optimizer.MemoryStatus();
        BtnOptimize.IsEnabled = true;
        BtnOptimize.Content = "PURGEX OTIMIZA";

        var parts = new List<string> { $"Memória liberada: {mem.FreedBytes / 1048576.0:N0} MB" };
        parts.Add(mem.StandbyPurged ? "memória em espera limpa" : $"memória em espera não limpa ({mem.StandbyError})");
        if (closeResult.Closed.Count > 0) parts.Add($"fechados: {string.Join(", ", closeResult.Closed)}");
        if (closeResult.NotClosed.Count > 0)
            parts.Add($"não fecharam (podem ter algo não salvo ou pedir confirmação): {string.Join(", ", closeResult.NotClosed)}");
        OptResult.Text = string.Join(" \u00B7 ", parts) + ".";
        if (OptBeforeAfterCard != null && OptBeforeAfterText != null && totalB > 0 && totalA > 0)
        {
            double usedB = (totalB - availB) / 1073741824.0, usedA = (totalA - availA) / 1073741824.0, totalG = totalA / 1073741824.0;
            OptBeforeAfterText.Text = $"RAM: {usedB:0.0} → {usedA:0.0} / {totalG:0.0} GB\nApps fechados: {closeResult.Closed.Count}\nTempo: {sw.Elapsed.TotalSeconds:0.1}s";
            OptBeforeAfterCard.Visibility = Visibility.Visible;
        }
        RefreshApps();
        UpdateRamStatus();
    }

    private void Tweak_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: Tweak t } box) return;
        bool turnOn = box.IsChecked == true;
        string acao = turnOn ? "Ativar" : "Desativar";
        string advancedWarn = t.IsAdvanced
            ? "⚠️ Área avançada: este ajuste pode mudar o comportamento do Windows.\n"
              + (string.IsNullOrWhiteSpace(t.AdvancedNote) ? "" : t.AdvancedNote + "\n")
              + "Só aplique se entender o impacto. Você pode desfazer depois.\n\n"
            : "";
        string msg = $"{advancedWarn}{acao} \"{t.Title}\"?\n\nO que faz: {t.Description}\nEfeito: {t.Effect}\n\n{t.SafetyBadge} · {t.ImpactBadge} · {t.RestartBadge}\nPode desfazer em \"Desfazer última ação\" ou \"Restaurar padrão dos ajustes\".";
        var icon = t.IsAdvanced ? MessageBoxImage.Warning : MessageBoxImage.Question;
        if (ThemedDialog.Show(Window.GetWindow(this), msg, t.IsAdvanced ? "PURGEX OTIMIZA · Avançado" : "PURGEX OTIMIZA", MessageBoxButton.YesNo, icon) != MessageBoxResult.Yes)
        {
            box.IsChecked = t.IsOn;
            return;
        }
        try
        {
            RecordAction($"Ajuste: {t.Title}", new[] { t });
            t.Write(turnOn, Settings);
            Settings.Save();
            t.Refresh();
            t.Status = t.IsOn == turnOn
                ? (turnOn ? "Aplicado." : "Desligado.") + (t.NeedsRestart ? " Reinicie o PC para valer." : "")
                : "O Windows não aceitou a mudança (pode exigir administrador).";
        }
        catch (Exception ex)
        {
            t.Refresh();
            t.Status = "Não foi possível aplicar: " + ex.Message;
        }
        box.IsChecked = t.IsOn; // o binding é só leitura: volta ao estado real
        UpdateOptimizeSummary();
    }

    private void AppCheck_Click(object sender, RoutedEventArgs e) => UpdateOptimizeSummary();

    private void BtnRestoreTweaks_Click(object sender, RoutedEventArgs e)
    {
        if (Settings.TweakBackup.Count == 0)
        {
            ThemedDialog.Show(Window.GetWindow(this), "Nenhum ajuste foi alterado pelo PURGEX ainda.", "PURGEX OTIMIZA",
                            MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var all = GameTweaks.Concat(SystemTweaks).Concat(PrivacyTweaks).ToList();
        var affected = all.Where(t => Settings.TweakBackup.Keys.Any(
            k => CoreLogic.CanonicalTweakId(k.Split('.', 2)[0]).Equals(t.Id, StringComparison.OrdinalIgnoreCase))).ToList();
        string preview = affected.Count == 0
            ? "Há backups salvos, mas nenhum ajuste atual foi identificado para restauração."
            : $"Serão restaurados {affected.Count} ajuste(s):\n  • " + string.Join("\n  • ", affected.Take(12).Select(t => t.Title)) + (affected.Count > 12 ? $"\n  • ... e mais {affected.Count - 12}" : "");
        var r = ThemedDialog.Show(Window.GetWindow(this), "Voltar todos os ajustes do Windows para como estavam antes do PURGEX alterá-los?\n\n" + preview,
                                "PURGEX OTIMIZA", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        RestoreTweaks(all);
    }
}
