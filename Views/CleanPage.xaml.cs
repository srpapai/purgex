using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PurgeX;

/// <summary>
/// Aba LIMPEZA. O timer de limpeza automática e a manutenção sfc/DISM passam a viver aqui;
/// a janela só injeta configuração, evento e a checagem de carga intensa.
/// </summary>
public partial class CleanPage : UserControl
{
    private readonly List<CleanupItem> _cleanupItems = WindowsCleanup.ListItems();
    private bool _autoCleanBusy;
    private DispatcherTimer? _autoCleanTimer;
    private bool _maintRunning;
    private CancellationTokenSource? _maintCts;

    public CleanPage() => InitializeComponent();

    public AppSettings Settings { get; set; } = null!;

    // As três listas são as mesmas instâncias da janela: "Restaurar originais" devolve tudo.
    public IReadOnlyList<Tweak> GameTweaks { get; set; } = Array.Empty<Tweak>();
    public IReadOnlyList<Tweak> SystemTweaks { get; set; } = Array.Empty<Tweak>();
    public IReadOnlyList<Tweak> CleanupTweaks { get; set; } = Array.Empty<Tweak>();

    public Action<string, string, string, string> AddEvent { get; set; } = (_, _, _, _) => { };

    /// <summary> Retorna o motivo quando jogo/benchmark/teste está rodando; null quando pode limpar. </summary>
    public Func<string?> WorkloadReason { get; set; } = () => null;

    /// <summary>Chama RestoreAllTweaksCore na janela.</summary>
    public Action<IEnumerable<Tweak>> RestoreTweaks { get; set; } = _ => { };

    /// <summary>Registra a ação no histórico da aba Otimiza, mantendo um único sistema de undo.</summary>
    public Action<string, IEnumerable<Tweak>> RecordTweakAction { get; set; } = (_, _) => { };

    public void Init()
    {
        if (CleanTweaks != null && CleanTweaks.ItemsSource == null)
        {
            foreach (var t in CleanupTweaks)
                try { t.Refresh(); } catch (Exception ex) { t.Status = $"Não foi possível ler: {ex.Message}"; }
            CleanTweaks.ItemsSource = CleanupTweaks;
        }
        if (CleanupList != null && CleanupList.ItemsSource == null)
            CleanupList.ItemsSource = _cleanupItems;
        RestoreAutoCleanSettings();
    }

    /// <summary>Restaura as opções de limpeza automática e inicia o timer. Chamado no arranque e ao abrir Limpeza.</summary>
    public void RestoreAutoCleanSettings()
    {
        if (ChkAutoClean == null) return;
        ChkAutoClean.IsChecked = Settings.AutoCleanMemory;
        int[] mins = { 1, 3, 5, 10 };
        int idx = Array.IndexOf(mins, Settings.AutoCleanMemoryMinutes);
        if (idx < 0) idx = 2;
        if (CmbAutoCleanInterval != null) CmbAutoCleanInterval.SelectedIndex = idx;
        int[] thresholds = { 60, 70, 80, 90 };
        int tidx = Array.IndexOf(thresholds, Settings.AutoCleanRamThresholdPercent);
        if (tidx < 0) tidx = 1;
        if (CmbAutoCleanThreshold != null) CmbAutoCleanThreshold.SelectedIndex = tidx;
        if (Settings.AutoCleanMemory) AutoClean_Changed(null!, null!);
    }

    public void RefreshTweakLists()
    {
        if (CleanTweaks != null)
        {
            CleanTweaks.ItemsSource = null;
            CleanTweaks.ItemsSource = CleanupTweaks;
        }
    }

    /// <summary>Encerramento da janela: para o timer e cancela sfc/DISM se estiverem rodando.</summary>
    public void Shutdown()
    {
        _autoCleanTimer?.Stop();
        if (_maintCts is { IsCancellationRequested: false }) _maintCts.Cancel();
    }

    // ---------------- Manutenção (sfc / DISM) ----------------

    private async void BtnSfc_Click(object sender, RoutedEventArgs e) =>
        await RunMaintenanceAsync("SFC /scannow", "sfc /scannow", BtnSfc, "SFC /SCANNOW");

    private async void BtnDism_Click(object sender, RoutedEventArgs e) =>
        await RunMaintenanceAsync("DISM /RestoreHealth", "DISM /Online /Cleanup-Image /RestoreHealth", BtnDism, "DISM RESTOREHEALTH");

    private void BtnMaintCancel_Click(object sender, RoutedEventArgs e)
    {
        if (_maintCts == null || _maintCts.IsCancellationRequested) return;
        AppendMaint($"\n{DateTime.Now:HH:mm:ss} - cancelamento solicitado...\n");
        MaintProgress.Text = "cancelando...";
        BtnMaintCancel.IsEnabled = false;
        _maintCts.Cancel();
    }

    /// <summary>Roda sfc/DISM com saída linha a linha: barra e log atualizam durante a execução.</summary>
    private async Task RunMaintenanceAsync(string title, string cmd, Button button, string originalContent)
    {
        if (_maintRunning) { AppendMaint($"\n{DateTime.Now:HH:mm:ss} - Já existe uma manutenção em andamento.\n"); return; }
        _maintRunning = true;
        _maintCts = new CancellationTokenSource();
        var ct = _maintCts.Token;
        BtnSfc.IsEnabled = BtnDism.IsEnabled = false;
        BtnMaintCancel.IsEnabled = true;
        button.Content = "AGUARDE...";
        MaintLog.Text = $"{DateTime.Now:HH:mm:ss} - {title}\n";
        MaintProgress.Text = "0% · 00:00";
        MaintBar.ScaleX = 0;
        var sw = Stopwatch.StartNew();
        int lastPercent = -1;
        var progress = new Progress<string>(line =>
        {
            int? pct = CoreLogic.ParsePercent(line);
            if (pct.HasValue && pct.Value >= lastPercent)
            {
                lastPercent = pct.Value;
                MaintBar.ScaleX = pct.Value / 100.0;
                MaintProgress.Text = $"{pct.Value}% · {CoreLogic.FormatElapsed(sw.Elapsed)}";
            }
            AppendMaint(line + "\n");
        });
        try
        {
            int code = await Task.Run(() => RunCmdStreaming(cmd, progress, ct), ct);
            ct.ThrowIfCancellationRequested();
            MaintBar.ScaleX = 1;
            MaintProgress.Text = $"concluído ({code}) · {CoreLogic.FormatElapsed(sw.Elapsed)}";
            AppendMaint($"\n{title} finalizado. Código de saída: {code}.\n");
            if (code != 0) AppendMaint($"Atenção: o comando terminou com código {code}. Confira as linhas acima.\n");
            AddEvent(code == 0 ? "?" : "!", "PURGEX", "Manutenção", $"{title}: {code}");
        }
        catch (OperationCanceledException)
        {
            AppendMaint("\nCancelado pelo usuário.\n");
            MaintProgress.Text = "cancelado";
            AddEvent("!", "PURGEX", "Manutenção", $"{title}: cancelado");
        }
        catch (Exception ex) { AppendMaint($"\nFalhou: {ex.Message}\n"); MaintProgress.Text = "falhou"; }
        finally
        {
            _maintCts?.Dispose();
            _maintCts = null;
            _maintRunning = false;
            BtnSfc.IsEnabled = BtnDism.IsEnabled = true;
            BtnMaintCancel.IsEnabled = false;
            button.Content = originalContent;
        }
    }

    /// <summary>Log rolante: mantém as últimas linhas para não travar a UI com texto gigante.</summary>
    private void AppendMaint(string text)
    {
        string all = MaintLog.Text + text;
        var lines = all.Split('\n');
        if (lines.Length > 300) all = string.Join("\n", lines.TakeLast(300));
        MaintLog.Text = all;
    }

    private static int RunCmdStreaming(string cmd, IProgress<string> progress, CancellationToken ct)
    {
        var psi = new ProcessStartInfo("cmd.exe", "/c " + cmd)
        {
            RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true
        };
        using var p = new Process { StartInfo = psi };
        p.OutputDataReceived += (_, e) => { if (e.Data != null) progress.Report(e.Data.TrimEnd()); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null && e.Data.Trim().Length > 0) progress.Report(e.Data.TrimEnd()); };
        if (!p.Start()) throw new InvalidOperationException("Não foi possível iniciar o processo.");
        // Mata o cmd.exe e os filhos (sfc/dism) quando o usuário cancela.
        using var reg = ct.Register(() =>
        {
            try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch { }
        });
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        p.WaitForExit();
        p.WaitForExit(200); // dá tempo aos eventos assíncronos esvaziarem o buffer
        return p.ExitCode;
    }

    // ---------------- Memória automática ----------------

    private void AutoClean_Changed(object sender, RoutedEventArgs e)
    {
        // O SelectedIndex do XAML dispara isto durante InitializeComponent, antes da injeção.
        if (Settings is null || ChkAutoClean == null || CmbAutoCleanInterval == null) return;

        bool on = ChkAutoClean.IsChecked == true;
        Settings.AutoCleanMemory = on;
        int[] mins = { 1, 3, 5, 10 };
        int idx = CmbAutoCleanInterval.SelectedIndex;
        if (idx < 0 || idx >= mins.Length) idx = 2;
        Settings.AutoCleanMemoryMinutes = mins[idx];
        int[] thresholds = { 60, 70, 80, 90 };
        int tidx = CmbAutoCleanThreshold?.SelectedIndex ?? 1;
        if (tidx < 0 || tidx >= thresholds.Length) tidx = 1;
        Settings.AutoCleanRamThresholdPercent = thresholds[tidx];
        Settings.Save();

        if (on)
        {
            _autoCleanTimer ??= new DispatcherTimer();
            _autoCleanTimer.Interval = TimeSpan.FromMinutes(Settings.AutoCleanMemoryMinutes);
            _autoCleanTimer.Tick -= AutoClean_Tick;
            _autoCleanTimer.Tick += AutoClean_Tick;
            _autoCleanTimer.Start();
            if (AutoCleanStatus != null) AutoCleanStatus.Text =
                $"Limpeza automática ativa: a cada {Settings.AutoCleanMemoryMinutes} min, se RAM acima de {Settings.AutoCleanRamThresholdPercent}%.";
        }
        else
        {
            _autoCleanTimer?.Stop();
            if (AutoCleanStatus != null) AutoCleanStatus.Text = "Limpeza automática desativada.";
        }
    }

    private async void AutoClean_Tick(object? sender, EventArgs e)
    {
        if (_autoCleanBusy) return; // não acumula limpezas se a anterior ainda está rodando

        string? reason = WorkloadReason();
        if (!string.IsNullOrEmpty(reason))
        {
            AutoCleanStatus.Text = $"{DateTime.Now:HH:mm:ss} - limpeza automática adiada: {reason}.";
            return;
        }

        var (total, available) = Optimizer.MemoryStatus();
        int used = CoreLogic.UsedPercent(total, available);
        if (!CoreLogic.ShouldAutoClean(total, available, Settings.AutoCleanRamThresholdPercent))
        {
            AutoCleanStatus.Text = $"{DateTime.Now:HH:mm:ss} - RAM em {used}% (limite {Settings.AutoCleanRamThresholdPercent}%): nada a fazer.";
            return;
        }

        _autoCleanBusy = true;
        AutoCleanStatus.Text = $"{DateTime.Now:HH:mm:ss} - limpando memória (RAM em {used}%)...";
        try
        {
            // CleanMemory varre todos os processos: rodar em segundo plano evita engasgo na interface.
            var mem = await Task.Run(Optimizer.CleanMemory);
            string hint = string.IsNullOrWhiteSpace(mem.StandbyError) ? "" : $" Aviso: {mem.StandbyError}";
            AutoCleanStatus.Text = $"Última limpeza automática: {DateTime.Now:HH:mm:ss} - " +
                                   $"{mem.FreedBytes / 1048576.0:N0} MB liberados (RAM estava em {used}%).{hint}";
        }
        catch (Exception ex)
        {
            AutoCleanStatus.Text = $"Falha na limpeza automática às {DateTime.Now:HH:mm:ss}: {ex.Message}";
            AddEvent("!", "PURGEX", "Limpeza automática", ex.Message);
        }
        finally { _autoCleanBusy = false; }
    }

    // ---------------- Limpezas rápidas ----------------

    private void BtnFlushDns_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            RunCmdQuiet("ipconfig /flushdns");
            QuickCleanStatus.Text = "Cache de DNS limpo.";
        }
        catch (Exception ex) { QuickCleanStatus.Text = $"Falhou: {ex.Message}"; }
    }

    private void BtnClearClipboard_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.Clear();
            QuickCleanStatus.Text = "Área de transferência limpa.";
        }
        catch (Exception ex) { QuickCleanStatus.Text = $"Falhou: {ex.Message}"; }
    }

    private void BtnRestartExplorer_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("explorer")) try { p.Kill(); } catch { }
            System.Threading.Thread.Sleep(500);
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
            QuickCleanStatus.Text = "Explorer reiniciado (cache de ícones recriado).";
        }
        catch (Exception ex) { QuickCleanStatus.Text = $"Falhou: {ex.Message}"; }
    }

    private void BtnEmptyRecycle_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? error = WindowsCleanup.EmptyRecycleBin();
            QuickCleanStatus.Text = error == null ? "Lixeira esvaziada." : $"Falhou: {error}";
            ChangeJournal.Record(Settings, "Cleanup", "Esvaziar lixeira",
                error == null ? "Arquivos excluídos definitivamente" : "Falhou: " + error);
            if (error != null) AddEvent("!", "PURGEX LIMPEZA", "Esvaziar lixeira", error);
        }
        catch (Exception ex)
        {
            QuickCleanStatus.Text = $"Falhou: {ex.Message}";
            AddEvent("!", "PURGEX LIMPEZA", "Esvaziar lixeira", ex.Message);
        }
    }

    private void BtnClearRestorePoints_Click(object sender, RoutedEventArgs e)
    {
        var r = MessageBox.Show("Remover todos os pontos de restauração (exceto o mais recente)?",
                                "PURGEX", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r != MessageBoxResult.Yes) return;
        try
        {
            RunCmdQuiet("vssadmin delete shadows /all /quiet");
            QuickCleanStatus.Text = "Pontos de restauração antigos removidos.";
        }
        catch (Exception ex) { QuickCleanStatus.Text = $"Falhou: {ex.Message}"; }
    }

    private static void RunCmdQuiet(string cmd)
    {
        var psi = new ProcessStartInfo("cmd.exe", "/c " + cmd) { UseShellExecute = false, CreateNoWindow = true };
        using var p = Process.Start(psi)!;
        p.WaitForExit(10000);
    }

    // ---------------- Limpeza de arquivos do Windows ----------------

    private async void BtnCalcCleanup_Click(object sender, RoutedEventArgs e)
    {
        BtnCalcCleanup.IsEnabled = false;
        CleanupStatus.Text = "Calculando tamanhos…";
        var progress = new Progress<string>(s => CleanupStatus.Text = s);
        await WindowsCleanup.CalculateSizesAsync(_cleanupItems, progress);
        BtnCalcCleanup.IsEnabled = true;
        long total = _cleanupItems.Where(i => i.Selected).Sum(i => i.SizeBytes);
        CleanupStatus.Text = $"Tamanho selecionado: {total / 1048576.0:N0} MB. Revise os itens perigosos antes de limpar.";
    }

    private async void BtnCleanCleanup_Click(object sender, RoutedEventArgs e)
    {
        var sel = _cleanupItems.Where(i => i.Selected).ToList();
        if (sel.Count == 0) { CleanupStatus.Text = "Nenhum item selecionado."; return; }
        if (sel.Any(i => i.Dangerous))
        {
            var r = MessageBox.Show("Os itens selecionados incluem ações irreversíveis (Lixeira, dumps, Windows.old). Continuar?",
                                    "PURGEX LIMPEZA", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
        }
        BtnCleanCleanup.IsEnabled = false;
        BtnCleanCleanup.Content = "LIMPANDO…";
        CleanupStatus.Text = "Limpando…";
        var progress = new Progress<string>(s => CleanupStatus.Text = s);
        var result = await WindowsCleanup.CleanAsync(sel, progress);
        BtnCleanCleanup.IsEnabled = true;
        BtnCleanCleanup.Content = "LIMPAR SELECIONADOS";
        long freedMb = result.FreedBytes / 1048576;
        CleanupStatus.Text = $"Liberados: {freedMb:N0} MB · {result.Errors} erro(s). " + string.Join(" ", result.Messages);
        AddEvent("\uE115", "PURGEX LIMPEZA", "Limpeza de arquivos", $"{freedMb:N0} MB");
        ChangeJournal.Record(Settings, "Cleanup", "Limpeza de arquivos",
            $"{sel.Count} item(ns) · {freedMb:N0} MB liberados · {result.Errors} erro(s)");
    }

    private void CleanupSelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var it in _cleanupItems) it.Selected = true;
    }

    private void CleanupSelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var it in _cleanupItems) it.Selected = false;
    }

    private void Tweak_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: Tweak t } box) return;
        bool turnOn = box.IsChecked == true;
        try
        {
            // O undo por ação continua pertencendo à aba Otimiza, via janela.
            RecordTweakAction($"Ajuste: {t.Title}", new[] { t });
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
        var all = GameTweaks.Concat(SystemTweaks).Concat(CleanupTweaks).ToList();
        RestoreTweaks(all);
    }
}
