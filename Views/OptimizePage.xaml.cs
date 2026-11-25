using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>
/// Aba OTIMIZA. As listas de ajustes continuam pertencendo à janela (o dashboard e
/// "Restaurar tudo" também as usam); aqui elas apenas são injetadas como as mesmas instâncias.
/// </summary>
public partial class OptimizePage : UserControl
{
    private List<BackgroundApp> _apps = new();
    private bool _optInit;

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
            OptTweaks.ItemsSource = GameTweaks;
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
            OptSystemTweaks.ItemsSource = SystemTweaks;
        }
        App.Mark("opt: ajustes de sistema");

        if (OptPrivacyTweaks != null && OptPrivacyTweaks.ItemsSource == null)
        {
            foreach (var t in PrivacyTweaks)
                try { t.Refresh(); } catch (Exception ex) { t.Status = $"Não foi possível ler: {ex.Message}"; }
            OptPrivacyTweaks.ItemsSource = PrivacyTweaks;
        }
        App.Mark("opt: privacidade");

        RefreshActionHistory();
        App.Mark("opt: historico");
    }

    /// <summary>Alterna só a densidade visual: nenhum ajuste é lido, escrito ou restaurado aqui.</summary>
    private void BtnCompact_Click(object sender, RoutedEventArgs e)
    {
        Settings.CompactTweaks = !Settings.CompactTweaks;
        Settings.Save();
        UpdateCompactUi();
    }

    private void UpdateCompactUi()
    {
        if (BtnCompact == null) return;
        bool compact = Settings?.CompactTweaks == true;
        BtnCompact.Content = compact ? "DETALHADO" : "COMPACTO";
        BtnCompact.ToolTip = compact ? "Mostrar descrição, efeito e status" : "Ocultar descrições e colocar mais colunas";
        UpdateColumns();
    }

    private void UpdateColumns()
        => TweakColumns = CoreLogic.TweakColumnsForWidth(ActualWidth, Settings?.CompactTweaks == true);

    public void UpdateRamStatus()
    {
        var (total, avail) = Optimizer.MemoryStatus();
        if (total == 0) return;
        double used = total - avail;
        OptRamText.Text = $"{used / 1073741824.0:0.0} de {total / 1073741824.0:0.0} GB · {used / total:P0}";
        OptRamBar.ScaleX = used / total;
    }

    public void RefreshApps()
    {
        _apps = Optimizer.ListApps();
        OptApps.ItemsSource = _apps;
    }

    /// <summary>Usado por RestoreAllTweaksCore e pelo undo: reapresenta as três listas na interface.</summary>
    public void RefreshTweakLists()
    {
        OptTweaks.ItemsSource = null;
        OptTweaks.ItemsSource = GameTweaks;
        if (OptSystemTweaks != null)
        {
            OptSystemTweaks.ItemsSource = null;
            OptSystemTweaks.ItemsSource = SystemTweaks;
        }
        if (OptPrivacyTweaks != null)
        {
            OptPrivacyTweaks.ItemsSource = null;
            OptPrivacyTweaks.ItemsSource = PrivacyTweaks;
        }
    }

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

        Settings.ActionHistory.Add(new TweakActionRecord
        {
            When = DateTime.Now,
            Name = name,
            States = states,
            Backup = new Dictionary<string, string?>(Settings.TweakBackup)
        });
        if (Settings.ActionHistory.Count > 20) Settings.ActionHistory.RemoveAt(0);

        ChangeJournal.Record(Settings, "Tweak", name,
            $"{list.Count} ajuste(s): " + string.Join(", ", list.Take(8).Select(t => t.Title)),
            "TweakBackup", Settings.TweakBackup);

        RefreshActionHistory();
        RefreshChangeHistory();
    }

    public void RefreshActionHistory()
    {
        if (ActionHistoryList == null) return;
        var items = Settings.ActionHistory.AsEnumerable().Reverse()
            .Select(a => $"{a.When:dd/MM HH:mm} · {a.Name}").ToList();
        ActionHistoryList.ItemsSource = items;
        BtnUndoLastAction.IsEnabled = items.Count > 0;
        BtnClearHistory.IsEnabled = items.Count > 0;
        if (items.Count == 0) HistoryStatus.Text = "Nenhuma ação registrada.";
    }

    private void BtnClearHistory_Click(object sender, RoutedEventArgs e)
    {
        Settings.ActionHistory.Clear();
        Settings.Save();
        RefreshActionHistory();
        HistoryStatus.Text = "Histórico limpo. Os ajustes atuais não foram alterados.";
    }

    private void BtnUndoLastAction_Click(object sender, RoutedEventArgs e)
    {
        if (Settings.ActionHistory.Count == 0) { RefreshActionHistory(); return; }
        var last = Settings.ActionHistory[^1];
        string msg = CoreLogic.BuildUndoConfirmation(last.Name, last.When, last.States.Count);
        if (MessageBox.Show(msg, "PURGEX OTIMIZA", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            var failed = new List<string>();
            var all = GameTweaks.Concat(SystemTweaks).Concat(PrivacyTweaks)
                                .ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var (id, wasOn) in last.States)
            {
                if (!all.TryGetValue(id, out var t)) continue;
                try { t.Write(wasOn, Settings); t.Refresh(); }
                catch (Exception ex) { failed.Add($"{t.Title}: {ex.Message}"); }
            }

            // O backup original volta a ser o que era antes da ação desfeita.
            Settings.TweakBackup = new Dictionary<string, string?>(last.Backup);
            Settings.ActionHistory.RemoveAt(Settings.ActionHistory.Count - 1);
            Settings.Save();
            RefreshTweakLists();
            RefreshActionHistory();
            HistoryStatus.Text = failed.Count == 0
                ? $"Ação \"{last.Name}\" desfeita."
                : $"Ação \"{last.Name}\" desfeita parcialmente: {string.Join(" | ", failed)}";
            AddEvent(failed.Count == 0 ? "?" : "!", "PURGEX", "Desfazer ação", last.Name);
        }
        catch (Exception ex)
        {
            HistoryStatus.Text = $"Falhou: {ex.Message}";
            AddEvent("!", "PURGEX", "Desfazer ação", ex.Message);
        }
    }

    // ---------------- Presets ----------------

    /// <summary>Confirmação de impacto: mostra exatamente o que será mudado antes de aplicar.</summary>
    private static bool ConfirmImpact(string presetName, IEnumerable<Tweak> tweaks, string note)
    {
        var items = tweaks.Select(t => t.Title + (t.NeedsRestart ? " (requer reiniciar)" : "")).ToList();
        string msg = CoreLogic.BuildImpactMessage(presetName, items, note);
        return MessageBox.Show(msg, "PURGEX - confirmação de impacto",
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
                t.Status = "Falhou: " + ex.Message;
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

    private void BtnMaxPerf_Click(object sender, RoutedEventArgs e)
    {
        // "Máximo desempenho" é o único preset que mexe em hibernação e CompactOS.
        var tweaks = GameTweaks.ToList();
        if (!ConfirmImpact("Máximo desempenho", tweaks,
                           "Inclui desativar a hibernação (libera hiberfil.sys) e compactar o sistema (CompactOS).")) return;
        try
        {
            var failed = ApplyPreset(tweaks, "Máximo desempenho");
            PresetStatus.Text = failed.Count == 0 ? "Preset \"Máximo desempenho\" aplicado." : "";
            ReportFailures(failed, PresetStatus, "\"Máximo desempenho\"");
            AddEvent(failed.Count == 0 ? "?" : "!", "PURGEX", "Preset", "Máximo desempenho");
        }
        catch (Exception ex) { PresetStatus.Text = $"Falhou: {ex.Message}"; }
    }

    private void BtnBattery_Click(object sender, RoutedEventArgs e)
    {
        // visualfx está entre os ajustes de sistema; backgroundapps, entre os de jogos.
        var tweaks = GameTweaks.Concat(SystemTweaks).Concat(PrivacyTweaks)
                                .Where(t => CoreLogic.IsBatterySaverTweak(t.Id)).ToList();
        if (!ConfirmImpact("Economia de bateria", tweaks,
                           "Não desativa hibernação, CompactOS nem recursos de segurança.")) return;
        try
        {
            var failed = ApplyPreset(tweaks, "Economia de bateria");
            PresetStatus.Text = failed.Count == 0 ? "Preset \"Economia de bateria\" aplicado." : "";
            ReportFailures(failed, PresetStatus, "\"Economia de bateria\"");
            AddEvent(failed.Count == 0 ? "?" : "!", "PURGEX", "Preset", "Economia de bateria");
        }
        catch (Exception ex) { PresetStatus.Text = $"Falhou: {ex.Message}"; }
    }

    private async void BtnGameOpt_Click(object sender, RoutedEventArgs e)
    {
        // Mantém só os ajustes voltados a jogos: hibernação e CompactOS ficam no "Máximo desempenho".
        var tweaks = GameTweaks.Where(t => CoreLogic.IsGameSafeTweak(t.Id)).ToList();
        if (!ConfirmImpact("Otimizar para jogos", tweaks,
                           "Também limpa a memória e fecha os programas marcados. Não mexe em hibernação nem CompactOS.")) return;
        BtnGameOpt.IsEnabled = false;
        BtnGameOpt.Content = "OTIMIZANDO…";
        GameOptStatus.Text = "";
        try
        {
            var failed = ApplyPreset(tweaks, "Otimizar para jogos");
            var toClose = _apps.Where(a => a.Selected).ToList();
            var closed = await Task.Run(() => Optimizer.CloseApps(toClose));
            var mem = await Task.Run(Optimizer.CleanMemory);
            GameOptStatus.Text = $"Memória liberada: {mem.FreedBytes / 1048576.0:N0} MB · " +
                                 (mem.StandbyPurged ? "memória em espera limpa" : "memória em espera não limpa") + ".";
            if (closed.Closed.Count > 0) GameOptStatus.Text += $" Fechados: {string.Join(", ", closed.Closed)}.";
            if (closed.NotClosed.Count > 0) GameOptStatus.Text += $" Não fecharam: {string.Join(", ", closed.NotClosed)}.";
            if (!string.IsNullOrWhiteSpace(mem.StandbyError)) GameOptStatus.Text += $" Aviso: {mem.StandbyError}.";
            ReportFailures(failed, GameOptStatus, "\"Otimizar para jogos\"");
            RefreshApps();
            UpdateRamStatus();
            bool allOk = failed.Count == 0 && closed.NotClosed.Count == 0 && string.IsNullOrWhiteSpace(mem.StandbyError);
            AddEvent(allOk ? "?" : "!", "PURGEX", "Otimizar para jogos", GameOptStatus.Text);
        }
        catch (Exception ex) { GameOptStatus.Text = $"Falhou: {ex.Message}"; }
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
        var r = MessageBox.Show("O PURGEX OTIMIZA vai:\n\n" +
                                "1. Limpar a memória em espera e enxugar a RAM dos programas.\n" +
                                $"2. Fechar os programas marcados:\n{list}\n\n" +
                                "Salve o que estiver aberto nesses programas antes. Continuar?",
                                "PURGEX OTIMIZA", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;

        BtnOptimize.IsEnabled = false;
        BtnOptimize.Content = "OTIMIZANDO…";
        OptResult.Text = "";
        var closeResult = await Task.Run(() => Optimizer.CloseApps(toClose));
        var mem = await Task.Run(Optimizer.CleanMemory); // depois de fechar, para contar a memória liberada por eles também
        BtnOptimize.IsEnabled = true;
        BtnOptimize.Content = "PURGEX OTIMIZA";

        var parts = new List<string> { $"Memória liberada: {mem.FreedBytes / 1048576.0:N0} MB" };
        parts.Add(mem.StandbyPurged ? "memória em espera limpa" : $"memória em espera não limpa ({mem.StandbyError})");
        if (closeResult.Closed.Count > 0) parts.Add($"fechados: {string.Join(", ", closeResult.Closed)}");
        if (closeResult.NotClosed.Count > 0)
            parts.Add($"não fecharam (podem ter algo não salvo ou pedir confirmação): {string.Join(", ", closeResult.NotClosed)}");
        OptResult.Text = string.Join(" · ", parts) + ".";
        RefreshApps();
        UpdateRamStatus();
    }

    private void Tweak_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: Tweak t } box) return;
        bool turnOn = box.IsChecked == true;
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
            t.Status = $"Falhou: {ex.Message}";
        }
        box.IsChecked = t.IsOn; // o binding é só leitura: volta ao estado real
    }

    private void BtnRestoreTweaks_Click(object sender, RoutedEventArgs e)
    {
        if (Settings.TweakBackup.Count == 0)
        {
            MessageBox.Show("Nenhum ajuste foi alterado pelo PURGEX ainda.", "PURGEX OTIMIZA",
                            MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var r = MessageBox.Show("Voltar todos os ajustes do Windows para como estavam antes do PURGEX alterá-los?",
                                "PURGEX OTIMIZA", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        var all = GameTweaks.Concat(SystemTweaks).Concat(PrivacyTweaks).ToList();
        RestoreTweaks(all);
    }
}
