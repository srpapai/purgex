using System.Diagnostics;
using System.Linq;
using System.IO;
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
    private bool _restoringAutoClean;
    private DispatcherTimer? _autoCleanTimer;
    private bool _maintRunning;
    private CancellationTokenSource? _maintCts;
    private bool _sizesCalculated;

    public CleanPage() => InitializeComponent();

    public AppSettings Settings { get; set; } = null!;

    /// <summary>
    /// Ponte com a navegação da janela. Usa o mesmo padrão das outras páginas (Runtime.NavigateTo):
    /// a DashPage sempre recebe o Runtime na inicialização e serve de fonte quando não há injeção direta.
    /// </summary>
    public PerfRuntime? Runtime { get; set; }

    // As três listas são as mesmas instâncias da janela: "Restaurar originais" devolve tudo.
    public IReadOnlyList<Tweak> GameTweaks { get; set; } = Array.Empty<Tweak>();
    public IReadOnlyList<Tweak> SystemTweaks { get; set; } = Array.Empty<Tweak>();
    public IReadOnlyList<Tweak> CleanupTweaks { get; set; } = Array.Empty<Tweak>();

    public Action<string, string, string, string> AddEvent { get; set; } = (_, _, _, _) => { };
    public Action<string, string, string> Toast { get; set; } = (_, _, _) => { };

    /// <summary> Retorna o motivo quando jogo/benchmark/teste está rodando; null quando pode limpar. </summary>
    public Func<string?> WorkloadReason { get; set; } = () => null;

    /// <summary>Chama RestoreAllTweaksCore na janela.</summary>
    public Action<IEnumerable<Tweak>> RestoreTweaks { get; set; } = _ => { };

    /// <summary>Registra a ação no histórico da aba Otimiza, mantendo um único sistema de undo.</summary>
    public Action<string, IEnumerable<Tweak>> RecordTweakAction { get; set; } = (_, _) => { };

    public void Init()
    {
        if (CleanupList != null && CleanupList.ItemsSource == null)
        {
            CleanupList.ItemsSource = _cleanupItems;
            foreach (var it in _cleanupItems)
                it.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(CleanupItem.Selected)) Dispatcher.Invoke(UpdateCleanupSelectionCount); };
            UpdateCleanupSelectionCount();
        }
        RestoreAutoCleanSettings();
        if (!_sizesCalculated) _ = CalcSizesQuietAsync();
    }

    /// <summary>Restaura as opções de limpeza automática e inicia o timer. Chamado no arranque e ao abrir Limpeza.</summary>
    public void RestoreAutoCleanSettings()
    {
        if (ChkAutoClean == null) return;
        // Atribuir IsChecked/SelectedIndex dispara eventos: sem a bandeira eles regravam settings.json
        // só de abrir o app, mesmo quando os valores já eram os mesmos.
        _restoringAutoClean = true;
        try
        {
            ChkAutoClean.IsChecked = Settings.AutoCleanMemory;
            int[] mins = { 1, 3, 5, 10 };
            int idx = Array.IndexOf(mins, Settings.AutoCleanMemoryMinutes);
            if (idx < 0) idx = 2;
            if (CmbAutoCleanInterval != null) CmbAutoCleanInterval.SelectedIndex = idx;
            int[] thresholds = { 60, 70, 80, 90 };
            int tidx = Array.IndexOf(thresholds, Settings.AutoCleanRamThresholdPercent);
            if (tidx < 0) tidx = 1;
            if (CmbAutoCleanThreshold != null) CmbAutoCleanThreshold.SelectedIndex = tidx;
            // Restaurar o que já está no settings.json não deve regravar o arquivo no arranque.
            // Restaurar/aplicar o estado atual (inclusive desligado) sem regravar settings.json.
            ApplyAutoCleanSettings(save: false);
        }
        finally { _restoringAutoClean = false; }
    }

    /// <summary>A aba Limpeza não mostra mais ajustes; o método permanece para o "Restaurar tudo" da janela.</summary>
    public void RefreshTweakLists() { }

    /// <summary>Encerramento da janela: para o timer e cancela sfc/DISM se estiverem rodando.</summary>
    public void Shutdown()
    {
        _autoCleanTimer?.Stop();
        if (_maintCts is { IsCancellationRequested: false }) _maintCts.Cancel();
    }

    private bool _scheduledCleanupBusy;

    public async Task<bool> TryRunScheduledCleanupAsync(bool force = false)
    {
        if (Settings == null || _scheduledCleanupBusy) return false;
        if (!force)
        {
            if (!Settings.ScheduledCleanupEnabled) return false;
            var last = Settings.LastScheduledCleanupUtc;
            double days = string.Equals(Settings.ScheduledCleanupFrequency, "Daily", StringComparison.OrdinalIgnoreCase) ? 1 : 7;
            if (last.HasValue && (DateTime.UtcNow - last.Value).TotalDays < days) return false;
        }

        _scheduledCleanupBusy = true;
        try
        {
            var safeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                { "temp_user", "temp_windows", "thumbcache", "wer", "wu_cache", "do_cache" };
            var items = WindowsCleanup.ListItems().Where(i => safeIds.Contains(i.Id)).ToList();
            if (items.Count == 0) return false;
            var result = await WindowsCleanup.CleanAsync(items, null);
            Settings.LastScheduledCleanupUtc = DateTime.UtcNow;
            Settings.Save();
            long freedMb = result.FreedBytes / 1048576;
            string freedMsg = freedMb > 0 ? $"{freedMb:N0} MB liberados" : "pouco espaço para liberar";
            string msg = $"Limpeza agendada segura concluída: {freedMsg}, {result.Errors} erro(s).";
            AddEvent(result.Errors == 0 ? "?" : "!", "PURGEX", "Limpeza agendada", msg);
            try { Settings?.AddActionLog("Limpeza agendada (arquivos tempor\u00e1rios)", result.Errors == 0 ? "ok" : "com falhas"); } catch { }
            if (Settings.NotifyActionResults)
                Toast("Limpeza agendada", "Limpeza segura concluída (arquivos temporários/caches do sistema).", "\uE74D");
            return true;
        }
        catch (Exception ex)
        {
            AddEvent("!", "PURGEX", "Limpeza agendada", "Falha: " + ex.Message);
            return false;
        }
        finally { _scheduledCleanupBusy = false; }
    }

    // ---------------- Manutenção (sfc / DISM) ----------------

    private async void BtnSfc_Click(object sender, RoutedEventArgs e) =>
        await RunMaintenanceAsync("Verificação de arquivos do Windows", BtnSfc, "VERIFICAR ARQUIVOS DO WINDOWS",
            (output, ct) => RepairTools.RunSfcStreamAsync(output, ct));

    private async void BtnDism_Click(object sender, RoutedEventArgs e) =>
        await RunMaintenanceAsync("Reparo da imagem do Windows", BtnDism, "REPARAR IMAGEM DO WINDOWS",
            (output, ct) => RepairTools.RunDismStreamAsync(output, ct));

    private void BtnMaintCancel_Click(object sender, RoutedEventArgs e)
    {
        if (_maintCts == null || _maintCts.IsCancellationRequested) return;
        AppendMaint($"\n{DateTime.Now:HH:mm:ss} - cancelamento solicitado...\n");
        MaintProgress.Text = "cancelando...";
        BtnMaintCancel.IsEnabled = false;
        _maintCts.Cancel();
    }

    /// <summary>Roda sfc/DISM com saída linha a linha: barra e log atualizam durante a execução.</summary>
    private async Task RunMaintenanceAsync(string title, Button button, string originalContent,
        Func<Action<string>, CancellationToken, Task<(int Code, string Output)>> run)
    {
        if (_maintRunning) { AppendMaint($"\n{DateTime.Now:HH:mm:ss} - Já existe uma manutenção em andamento.\n"); return; }
        _maintRunning = true;
        _maintCts = new CancellationTokenSource();
        var ct = _maintCts.Token;
        BtnSfc.IsEnabled = BtnDism.IsEnabled = false;
        BtnMaintCancel.IsEnabled = true;
        button.Content = "AGUARDE...";
        MaintLog.Text = $"{DateTime.Now:HH:mm:ss} - {title}\n";
        MaintProgress.Text = "0% \u00B7 00:00";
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
                MaintProgress.Text = $"{pct.Value}% \u00B7 {CoreLogic.FormatElapsed(sw.Elapsed)}";
            }
            AppendMaint(line + "\n");
        });
        try
        {
            var (code, _) = await run(line => ((System.IProgress<string>)progress).Report(line), ct);
            ct.ThrowIfCancellationRequested();
            MaintBar.ScaleX = 1;
            MaintProgress.Text = $"concluído ({code}) \u00B7 {CoreLogic.FormatElapsed(sw.Elapsed)}";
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
        catch (Exception ex) { AppendMaint($"\nNão foi possível concluir a manutenção. ({ex.Message})\n"); MaintProgress.Text = "erro"; }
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

    /// <summary>
    /// Log rolante: mantém as últimas linhas para não travar a UI. Acompanha o fim automaticamente
    /// só enquanto o usuário não rola para cima ler; nesse caso nada é removido e a leitura segue
    /// exatamente onde estava. A saída de sfc/DISM é finita, então não há crescimento ilimitado.
    /// </summary>
    private void AppendMaint(string text)
    {
        bool atEnd = MaintLogScroll.VerticalOffset >= MaintLogScroll.ScrollableHeight - 1;
        MaintLog.Text = CoreLogic.AppendBoundedLog(MaintLog.Text, text, atEnd);
        if (atEnd) MaintLogScroll.ScrollToEnd();
    }

    // ---------------- Memória automática ----------------

    private void AutoClean_Changed(object sender, RoutedEventArgs e) => ApplyAutoCleanSettings(save: true);

    private void BtnDisableAutoClean_Click(object sender, RoutedEventArgs e)
    {
        if (ChkAutoClean == null) return;
        ChkAutoClean.IsChecked = false;
        ApplyAutoCleanSettings(save: true);
    }

    private void ApplyAutoCleanSettings(bool save)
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
        if (save && !_restoringAutoClean) Settings.Save();

        if (on)
        {
            _autoCleanTimer ??= new DispatcherTimer();
            _autoCleanTimer.Interval = TimeSpan.FromMinutes(Settings.AutoCleanMemoryMinutes);
            _autoCleanTimer.Tick -= AutoClean_Tick;
            _autoCleanTimer.Tick += AutoClean_Tick;
            _autoCleanTimer.Start();
            if (AutoCleanStatus != null)
            {
                string last = string.IsNullOrWhiteSpace(Settings.LastAutoOptimizeSummary) ? "" : " Última execução: " + Settings.LastAutoOptimizeSummary;
                AutoCleanStatus.Text = $"Otimização automática ativa: a cada {Settings.AutoCleanMemoryMinutes} min, limpa memória em espera se RAM acima de {Settings.AutoCleanRamThresholdPercent}%. Não fecha programas e não faz limpeza profunda.{last}";
            }
        }
        else
        {
            _autoCleanTimer?.Stop();
            if (AutoCleanStatus != null)
            {
                string last = string.IsNullOrWhiteSpace(Settings.LastAutoOptimizeSummary) ? "" : " Última execução: " + Settings.LastAutoOptimizeSummary;
                AutoCleanStatus.Text = "Otimização automática em segundo plano desligada (padrão)." + last;
            }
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
            var (totalA, availA) = Optimizer.MemoryStatus();
            string hint = string.IsNullOrWhiteSpace(mem.StandbyError) ? "" : $" Aviso: {mem.StandbyError}";
            string beforeAfter = (totalA > 0) ? $" RAM: {(total - available) / 1073741824.0:0.0}->{(totalA - availA) / 1073741824.0:0.0}/{totalA / 1073741824.0:0.0} GB." : "";
            string freed = $"{mem.FreedBytes / 1048576.0:N0} MB";
            string summary = $"{DateTime.Now:HH:mm:ss} - {freed} liberados (RAM estava em {used}%).{beforeAfter}{hint}";
            AutoCleanStatus.Text = "Última execução automática: " + summary + $" | O que melhorou: {freed} de RAM liberados.";
            Settings.LastAutoOptimizeUtc = DateTime.UtcNow;
            Settings.LastAutoOptimizeSummary = summary;
            Settings.Save();
        }
        catch (Exception ex)
        {
            AutoCleanStatus.Text = $"Falha na limpeza automática às {DateTime.Now:HH:mm:ss}: {ex.Message}";
            AddEvent("!", "PURGEX", "Limpeza automática", ex.Message);
        }
        finally { _autoCleanBusy = false; }
    }

    // ---------------- Limpezas rápidas ----------------

    private async void BtnFlushDns_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var result = await RepairTools.RunFlushDnsAsync(
                line => QuickCleanStatus.Text = "Limpando cache de DNS: " + line);
            QuickCleanStatus.Text = result.Ok
                ? "Cache de DNS limpo."
                : "Não foi possível limpar o cache de DNS. (" + result.Message + ")";
        }
        catch (Exception ex) { QuickCleanStatus.Text = "Não foi possível limpar o cache de DNS. (" + ex.Message + ")"; }
    }

    private void BtnClearClipboard_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.Clear();
            QuickCleanStatus.Text = "Área de transferência limpa.";
        }
        catch (Exception ex) { QuickCleanStatus.Text = "Não foi possível limpar a área de transferência. (" + ex.Message + ")"; }
    }

    private async void BtnRestartExplorer_Click(object sender, RoutedEventArgs e)
    {
        var r = ThemedDialog.Show("Reiniciar o Explorer?\n\nA área de trabalho vai piscar por alguns segundos e janelas/pastas abertas podem fechar.", "PURGEX LIMPEZA", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        try
        {
            foreach (var p in Process.GetProcessesByName("explorer")) try { p.Kill(); } catch { }
            await Task.Delay(500);
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
            QuickCleanStatus.Text = "Explorer reiniciado.";
        }
        catch (Exception ex) { QuickCleanStatus.Text = "Não foi possível reiniciar o Explorer. (" + ex.Message + ")"; }
    }

    private void BtnEmptyRecycle_Click(object sender, RoutedEventArgs e)
    {
        var r = ThemedDialog.Show("Esvaziar a lixeira de todos os discos?\n\nIsso apaga definitivamente os arquivos da lixeira. Não dá para desfazer.", "PURGEX LIMPEZA", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r != MessageBoxResult.Yes) return;
        try
        {
            long freeBefore = ReadyFreeBytes();
            string? error = WindowsCleanup.EmptyRecycleBin();
            long freeAfter = ReadyFreeBytes();
            QuickCleanStatus.Text = error == null
                ? $"Lixeira esvaziada. {DiskDelta(freeBefore, freeAfter)}"
                : "Não foi possível esvaziar a lixeira. (" + error + ")";
            ChangeJournal.Record(Settings, "Cleanup", "Esvaziar lixeira",
                error == null ? "Arquivos excluídos definitivamente" : "Não foi possível esvaziar: " + error);
            if (error != null) AddEvent("!", "PURGEX LIMPEZA", "Esvaziar lixeira", error);
        }
        catch (Exception ex)
        {
            QuickCleanStatus.Text = "Não foi possível esvaziar a lixeira. (" + ex.Message + ")";
            AddEvent("!", "PURGEX LIMPEZA", "Esvaziar lixeira", ex.Message);
        }
    }

    private void BtnClearRestorePoints_Click(object sender, RoutedEventArgs e)
    {
        var r = ThemedDialog.Show("Remover todos os pontos de restauração do sistema?\n\nIsso libera espaço, mas você não poderá voltar a um estado anterior do Windows. Não dá para desfazer.",
                                "PURGEX LIMPEZA", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r != MessageBoxResult.Yes) return;
        try
        {
            long freeBefore = ReadyFreeBytes();
            RunCmdQuiet("vssadmin delete shadows /all /quiet");
            long freeAfter = ReadyFreeBytes();
            QuickCleanStatus.Text = $"Pontos de restauração antigos removidos. {DiskDelta(freeBefore, freeAfter)}";
        }
        catch (Exception ex) { QuickCleanStatus.Text = "Não foi possível remover os pontos de restauração. (" + ex.Message + ")"; }
    }

    /// <summary>Soma o espaco livre das unidades prontas: leitura pura, sem gravar nada.</summary>
    private static long ReadyFreeBytes()
    {
        long total = 0;
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (!drive.IsReady) continue;
            try { total += drive.TotalFreeSpace; } catch { }
        }
        return total;
    }

    /// <summary>Diferenca real de espaco livre entre duas leituras, sem esconder queda por outras gravacoes.</summary>
    private static string DiskDelta(long before, long after)
    {
        long delta = after - before;
        long abs = delta == long.MinValue ? long.MaxValue : Math.Abs(delta);
        string rotulo = delta >= 0 ? "liberados" : "a mais em uso";
        return $"disco: {DriveCard.Fmt(before)} -> {DriveCard.Fmt(after)} ({DriveCard.Fmt(abs)} {rotulo})";
    }

    private static void RunCmdQuiet(string cmd)
    {
        var psi = new ProcessStartInfo("cmd.exe", "/c " + cmd) { UseShellExecute = false, CreateNoWindow = true };
        using var p = Process.Start(psi)!;
        p.WaitForExit(10000);
    }

    // ---------------- Limpeza de arquivos do Windows ----------------

    private async Task CalcSizesQuietAsync()
    {
        if (_sizesCalculated) return;
        try
        {
            CleanupStatus.Text = "Calculando espaço...";
            var progress = new Progress<string>(s => CleanupStatus.Text = s);
            await WindowsCleanup.CalculateSizesAsync(_cleanupItems, progress);
            _sizesCalculated = true;
        }
        catch { /* cálculo silencioso */ }
    }

    private async void BtnCalcCleanup_Click(object sender, RoutedEventArgs e)
    {
        BtnCalcCleanup.IsEnabled = false;
        CleanupStatus.Text = "Calculando espaço…";
        var progress = new Progress<string>(s => CleanupStatus.Text = s);
        await WindowsCleanup.CalculateSizesAsync(_cleanupItems, progress);
        _sizesCalculated = true;
        BtnCalcCleanup.IsEnabled = true;
        long total = _cleanupItems.Where(i => i.Selected).Sum(i => i.SizeBytes);
        CleanupStatus.Text = $"Espaço estimado nos itens selecionados: {total / 1048576.0:N0} MB.";
    }

    private void UpdateCleanupSelectionCount()
    {
        if (BtnCleanCleanup == null) return;
        int sel = _cleanupItems.Count(i => i.Selected);
        BtnCleanCleanup.Content = sel > 0 ? $"LIMPAR SELECIONADOS ({sel})" : "LIMPAR SELECIONADOS";
    }

    private void BtnCleanRecommended_Click(object sender, RoutedEventArgs e)
    {
        CleanupRecommended_Click(sender, e);
        BtnCleanCleanup_Click(sender, e);
    }

    private void BtnDeepClean_Click(object sender, RoutedEventArgs e)
    {
        string[] deepIds = { "prefetch", "minidump", "windows_old" };
        var deepItems = _cleanupItems.Where(i => deepIds.Contains(i.Id, StringComparer.OrdinalIgnoreCase)).ToList();
        if (deepItems.Count == 0)
        {
            ThemedDialog.Show(Window.GetWindow(this), "Não encontrei itens de limpeza mais profunda suportados nesta versão.", "PURGEX LIMPEZA", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var lines = deepItems.Select(i =>
        {
            string size = i.SizeBytes > 0 ? $" ({i.SizeText})" : "";
            string danger = i.Dangerous ? " [irreversível]" : " [opcional]";
            return $"• {i.Title}{danger}{size}\n  {i.Description}";
        });
        string msg =
            "Limpeza mais profunda (opcional, desativada por padrão)\n\n" +
            "O que pode ser apagado (somente itens reais já suportados):\n\n" +
            string.Join("\n\n", lines) +
            "\n\nImportante:\n" +
            "• Nada é apagado automaticamente.\n" +
            "• Não apaga documentos, fotos ou arquivos pessoais.\n" +
            "• Alguns itens são irreversíveis ou podem deixar a primeira abertura de programas mais lenta.\n\n" +
            "Deseja selecionar esses itens e continuar com a confirmação de limpeza?";
        var r = ThemedDialog.Show(Window.GetWindow(this), msg, "PURGEX LIMPEZA - Limpeza mais profunda", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r != MessageBoxResult.Yes) return;

        foreach (var it in _cleanupItems) it.Selected = deepIds.Contains(it.Id, StringComparer.OrdinalIgnoreCase);
        UpdateCleanupSelectionCount();
        BtnCleanCleanup_Click(sender, e);
    }

    private async void BtnCleanCleanup_Click(object sender, RoutedEventArgs e)
    {
        var sel = _cleanupItems.Where(i => i.Selected).ToList();
        if (sel.Count == 0) { CleanupStatus.Text = "Nenhum item selecionado."; return; }
        long est = sel.Sum(i => i.SizeBytes);
        string estText = est > 0 ? $"{est / 1048576.0:N0} MB estimados" : "tamanho ainda não calculado";
        var dangerous = sel.Where(i => i.Dangerous).Select(i => i.Title).ToList();
        string warn = dangerous.Count > 0 ? $"\n\nIrreversíveis: {string.Join(", ", dangerous)}.\nEsses itens não podem ser desfeitos." : "";
        var r = ThemedDialog.Show($"Limpar {sel.Count} item(ns) selecionado(s)?\nEstimativa: {estText}.{warn}\n\nArquivos em uso podem ser ignorados.", "PURGEX LIMPEZA", MessageBoxButton.YesNo, dangerous.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        BtnCleanCleanup.IsEnabled = false;
        if (BtnCleanRecommended != null) BtnCleanRecommended.IsEnabled = false;
        BtnCleanCleanup.Content = "LIMPANDO...";
        CleanupStatus.Text = "Limpando arquivos agora... aguarde um pouquinho.";
        if (CleanupProgress != null)
        {
            CleanupProgress.Visibility = Visibility.Visible;
            CleanupProgress.IsIndeterminate = false;
            CleanupProgress.Minimum = 0;
            CleanupProgress.Value = 0;
        }
        var numeric = new Progress<(int done, int total, string text)>(p =>
        {
            if (CleanupProgress != null)
            {
                CleanupProgress.IsIndeterminate = false;
                CleanupProgress.Maximum = Math.Max(1, p.total);
                CleanupProgress.Value = Math.Min(p.done, Math.Max(1, p.total));
            }
            CleanupStatus.Text = p.total > 0 ? $"Limpando... etapa {p.done} de {p.total} — {p.text}" : $"Limpando... {p.text}";
        });
        long freeBefore = ReadyFreeBytes();
        var (ramTotalB, ramAvailB) = Optimizer.MemoryStatus();
        var result = await WindowsCleanup.CleanAsync(sel, null, numeric: numeric);
        long freeAfter = ReadyFreeBytes();
        var (ramTotalA, ramAvailA) = Optimizer.MemoryStatus();
        BtnCleanCleanup.IsEnabled = true;
        if (BtnCleanRecommended != null) BtnCleanRecommended.IsEnabled = true;
        UpdateCleanupSelectionCount();
        if (CleanupProgress != null) { CleanupProgress.Visibility = Visibility.Collapsed; CleanupProgress.IsIndeterminate = true; }
        long freedMb = result.FreedBytes / 1048576;
        bool cleanOk = result.Errors == 0;
        string statusBrush = cleanOk ? "Success" : "Accent";
        CleanupStatus.SetResourceReference(TextBlock.ForegroundProperty, statusBrush);
        CleanResultIcon?.SetResourceReference(TextBlock.ForegroundProperty, statusBrush);
        string detail = $"{result.Errors} erro(s) · {DiskDelta(freeBefore, freeAfter)} · {DateTime.Now:HH:mm}";
        string human = freedMb > 0
            ? $"Pronto! Liberei {freedMb:N0} MB de espaço e deixei o PC mais leve."
            : "Pronto! A limpeza terminou. Não encontrei arquivos para liberar agora, mas seu PC já está mais organizado.";
        if (!cleanOk) human += " Alguns itens não puderam ser limpos.";
        if (freedMb > 0)
        {
            int steps = 20;
            for (int i = 1; i <= steps; i++)
            {
                long v = freedMb * i / steps;
                CleanupStatus.Text = i == steps ? $"{human} ({detail})" : $"Limpando... {v:N0} MB liberados até agora";
                await Task.Delay(20);
            }
        }
        else
        {
            CleanupStatus.Text = $"{human} ({detail})";
        }
        try
        {
            Settings?.RecordLastAction($"Limpeza: {freedMb:N0} MB liberados");
            Settings?.Save();
        }
        catch { }
        if (CleanupResultCard != null && CleanupResultText != null)
        {
            long diskDelta = freeAfter - freeBefore;
            string disk = $"Disco: {DriveCard.Fmt(freeBefore)} → {DriveCard.Fmt(freeAfter)} ({(diskDelta >= 0 ? "+" : "")}{DriveCard.Fmt(Math.Abs(diskDelta))})";
            string ram = (ramTotalB > 0 && ramTotalA > 0)
                ? $"RAM: {(ramTotalB - ramAvailB) / 1073741824.0:0.0} → {(ramTotalA - ramAvailA) / 1073741824.0:0.0} / {ramTotalA / 1073741824.0:0.0} GB"
                : "RAM: —";
            CleanupResultText.Text = $"O que foi feito: limpeza de {sel.Count} item(ns) selecionado(s).\nO que melhorou: {freedMb:N0} MB liberados (reportado).\n{disk}\n{ram}\nErros: {result.Errors}";
            CleanupResultCard.Visibility = Visibility.Visible;
            CleanupResultIcon?.SetResourceReference(TextBlock.ForegroundProperty, cleanOk ? "Success" : "Accent");
            CleanupResultCard.SetResourceReference(Border.BackgroundProperty, cleanOk ? "SuccessSoft" : "AccentSoft");
        }
        AddEvent("\uE115", "PURGEX LIMPEZA", "Limpeza de arquivos", $"{freedMb:N0} MB");
        try { Settings?.AddActionLog("Limpeza de arquivos", $"ok ({freedMb:N0} MB liberados)"); } catch { }
        if (Settings != null)
            ChangeJournal.Record(Settings, "Cleanup", "Limpeza de arquivos",
                $"{sel.Count} item(ns) \u00B7 {freedMb:N0} MB liberados \u00B7 {result.Errors} erro(s)");
    }

    private void CleanupSelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var it in _cleanupItems) it.Selected = !it.Dangerous;
        CleanupStatus.Text = "Itens seguros marcados. Itens irreversíveis ficaram desmarcados para sua segurança.";
    }

    private void CleanupRecommended_Click(object sender, RoutedEventArgs e)
    {
        var recommended = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "temp_user", "temp_windows", "thumbcache", "wer", "wu_cache", "do_cache", "browser_cache" };
        foreach (var it in _cleanupItems) it.Selected = recommended.Contains(it.Id);
        CleanupStatus.Text = "Itens recomendados marcados. Revise a lista e clique em “Limpar selecionados”.";
    }

    private void CleanupSelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var it in _cleanupItems) it.Selected = false;
    }


    /// <summary>Atalhos para inicialização e instalar apps: mesmo padrão do SystemGo_Click (Tag → Runtime.NavigateTo).</summary>
    private void CleanGo_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string page }) return;
        var runtime = Runtime;
        if (runtime == null && Window.GetWindow(this)?.FindName("PageDash") is DashPage dash)
            runtime = dash.Runtime;
        runtime?.NavigateTo(page);
    }

    private void CleanSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        string q = (CleanSearch?.Text ?? "").Trim().ToLowerInvariant();
        bool Match(string hay) => q.Length == 0 || hay.ToLowerInvariant().Contains(q);
        if (CleanCardAuto != null) CleanCardAuto.Visibility = Match("automatica memoria ram segundo plano") ? Visibility.Visible : Visibility.Collapsed;
        if (CleanCardFiles != null) CleanCardFiles.Visibility = Match("arquivos temporarios limpeza windows caches") ? Visibility.Visible : Visibility.Collapsed;
        if (CleanCardQuick != null) CleanCardQuick.Visibility = Match("limpezas rapidas lixeira dns navegador") ? Visibility.Visible : Visibility.Collapsed;
        if (CleanCardMaint != null) CleanCardMaint.Visibility = Match("manutencao windows reparo integridade") ? Visibility.Visible : Visibility.Collapsed;
    }

}