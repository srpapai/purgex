using System.Diagnostics;
using System.Threading;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace PurgeX;

/// <summary>
/// Aba ATUALIZAÇÕES: versão, canal, avisos de hardware e histórico de alterações.
/// A consulta à release é somente leitura: nada é baixado nem executado automaticamente.
/// </summary>
public partial class UpdatePage : UserControl
{
    private string? _lastUpdateUrl;
    private CoreLogic.LocalUpdatePackage? _localPackage;
    private string? _updateAssetUrl, _updateAssetName, _updateAssetDigest;
    private long? _updateAssetSize;
    private CancellationTokenSource? _downloadCts;
    private string? _downloadedSetupPath;
    private bool _refreshingUpdateUi;
    private DateTime _lastAlertCheck = DateTime.MinValue;
    // Cadência dos alertas fica em memória: gravar settings.json a cada 10 s não era necessário.
    private DateTime? _lastWheaCheck;

    public UpdatePage() => InitializeComponent();

    /// <summary>Configurações compartilhadas com a janela.</summary>
    public AppSettings Settings { get; set; } = null!;

    /// <summary>Sensor de CPU usado pelo alerta de temperatura.</summary>
    public SensorMonitor Monitor { get; set; } = null!;

    public Action<string, string, string, string> AddEvent { get; set; } = (_, _, _, _) => { };
    public Action<string, string, string> Toast { get; set; } = (_, _, _) => { };
    public Func<bool, string?> GenerateWeeklyReport { get; set; } = _ => null;
    public Func<string> GetWeeklyReportFolder { get; set; } = () => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PurgeX", "Reports");
    public Action ApplyAutoCleanSettings { get; set; } = () => { };
    public Func<string?> GetForegroundProcessName { get; set; } = () => null;

    /// <summary>"Restaurar tudo" está em andamento na janela; os botões do histórico são desativados.</summary>
    public Func<bool> IsRestoringAll { get; set; } = () => false;

    /// <summary>Texto de status exibido na barra lateral.</summary>
    public Action<string> SetSidebarStatus { get; set; } = _ => { };

    /// <summary>Mostra/esconde os pontinhos de versão nova na lateral.</summary>
    public Action<Visibility> SetUpdateDots { get; set; } = _ => { };

    /// <summary>Restauração completa pertence à janela (ela conhece todas as páginas).</summary>
    public Func<Task> RestoreAllChanges { get; set; } = () => Task.CompletedTask;

    private static string CurrentVersion => Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.0.0";

    /// <summary>Chamado ao abrir a aba (o construtor só pinta versão/canal e os pontinhos).</summary>
    public void Init()
    {
        RefreshUpdatePage();
        RefreshChangeHistory();
    }

    /// <summary>Consulta a release; nunca baixa nem executa nada. Só avisa e abre o site se o usuário pedir.</summary>
    public async Task CheckForUpdatesAsync(bool manual)
    {
        if (string.IsNullOrWhiteSpace(Settings.UpdateFeedUrl))
        {
            string msg = "Verificação de atualização desativada nesta instalação.";
            UpdateStatusPlaceholder(msg);
            return;
        }
        BtnUpdateCheck.IsEnabled = false;
        if (BtnUpdateRetry != null) BtnUpdateRetry.Visibility = Visibility.Collapsed;
        UpdateStatusPlaceholder("Verificando atualizações... aguarde um pouquinho.", "Info");
        try
        {
            var info = await UpdateChecker.CheckAsync(Settings.UpdateFeedUrl);
            if (info == null)
            {
                MarkUpdateCheckFailed("Não deu para verificar a versão publicada. Tente novamente em instantes.");
                return;
            }
            if (BtnUpdateRetry != null) BtnUpdateRetry.Visibility = Visibility.Collapsed;
            Settings.LastUpdateCheckUtc = DateTime.UtcNow;
            Settings.LastUpdateTag = info.Tag;
            Settings.LastUpdateNotes = info.Body;
            Settings.LastUpdateCheckFailed = false;
            Settings.Save();
            _lastUpdateUrl = info.Url;
            _updateAssetUrl = info.SetupDownloadUrl;
            _updateAssetName = info.SetupName;
            _updateAssetSize = info.SetupSize;
            _updateAssetDigest = info.SetupDigest;
            bool newer = CoreLogic.IsNewerVersion(CurrentVersion, info.Tag);
            if (newer)
            {
                string msg = $"Nova versão {info.Tag} disponível (você tem v{CurrentVersion}).";
                bool hasAsset = !string.IsNullOrWhiteSpace(_updateAssetUrl) && CoreLogic.IsTrustedSetupAssetName(_updateAssetName);
                UpdateStatusPlaceholder(msg, "Warn");
                UpdResult.Text = hasAsset
                    ? msg + " Clique em BAIXAR E INSTALAR para atualizar pelo próprio app."
                    : msg + " Clique em BAIXAR ATUALIZAÇÃO para abrir a página de download.";
                SetStatusBrush("Warn");
                bool alreadyNotified = string.Equals(Settings.LastUpdateNotifiedTag, info.Tag, StringComparison.OrdinalIgnoreCase);
                if (Settings.UpdateNotify && !manual && !alreadyNotified)
                {
                    Toast("Atualização disponível", msg + " Abra Atualizações para saber mais.", "\uE895");
                    Settings.LastUpdateNotifiedTag = info.Tag;
                    Settings.Save();
                }
            }
            else
            {
                _updateAssetUrl = _updateAssetName = _updateAssetDigest = null; _updateAssetSize = null;
                UpdateStatusPlaceholder($"Tudo atualizado! Você já está na versão mais recente ({info.Tag}).", "Success");
            }
            RefreshUpdatePage();
        }
        catch (System.Net.Http.HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            MarkUpdateCheckFailed("Canal de atualização não encontrado (404). Confira o endereço em CANAL DE ATUALIZAÇÃO.", ex);
        }
        catch (Exception ex)
        {
            MarkUpdateCheckFailed("Não deu para verificar. Confira sua internet e tente de novo.", ex);
        }
        finally
        {
            BtnUpdateCheck.IsEnabled = true;
        }
    }

    /// <summary>Marca a falha sem apagar os dados da última checagem bem-sucedida e avisa a interface.</summary>
    private void MarkUpdateCheckFailed(string msg, Exception? ex = null)
    {
        if (BtnUpdateRetry != null) BtnUpdateRetry.Visibility = Visibility.Visible;
        Settings.LastUpdateCheckFailed = true;
        Settings.Save();
        if (ex != null) ErrorLog.Append("atualizações", ex);
        UpdateStatusPlaceholder(msg, "Warn");
        RefreshUpdatePage();
    }

    /// <summary>Mantém o texto da barra lateral e o resultado da página em sincronia.</summary>
    private void UpdateStatusPlaceholder(string msg, string brush = "Muted")
    {
        SetSidebarStatus(msg);
        UpdResult.Text = msg;
        SetStatusBrush(brush);
    }

    /// <summary>Aplica o mesmo brush ao texto de status e ao ícone do banner que o representa.</summary>
    private void SetStatusBrush(string brush)
    {
        UpdResult.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brush);
        UpdIconBanner?.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brush);
    }

    private async void BtnUpdateCheck_Click(object sender, RoutedEventArgs e) => await CheckForUpdatesAsync(true);

    private async void BtnUpdateRetry_Click(object sender, RoutedEventArgs e) => await CheckForUpdatesAsync(true);

    private void BtnUpdateSite_Click(object sender, RoutedEventArgs e)
    {
        string url = _lastUpdateUrl ?? Settings.UpdateFeedUrl ?? UpdateChecker.ReleasesUrl;
        if (string.IsNullOrWhiteSpace(url)) url = UpdateChecker.ReleasesUrl;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { UpdResult.Text = "Não foi possível abrir o site: " + ex.Message; SetStatusBrush("Warn"); }
    }

    public void RefreshUpdatePage()
    {
        if (_refreshingUpdateUi) return;
        _refreshingUpdateUi = true;
        try
        {
            UpdCurrent.Text = "v" + CurrentVersion;
            UpdLatest.Text = string.IsNullOrWhiteSpace(Settings.LastUpdateTag) ? "—" : Settings.LastUpdateTag;
            if (Settings.LastUpdateCheckUtc is DateTime t)
            {
                var ago = DateTime.UtcNow - t;
                string rel = ago.TotalMinutes < 1 ? "agora" : ago.TotalHours < 1 ? $"{(int)ago.TotalMinutes} min atrás" : ago.TotalDays < 1 ? $"{(int)ago.TotalHours}h atrás" : $"{(int)ago.TotalDays}d atrás";
                UpdLastCheck.Text = $"{t.ToLocalTime():dd/MM/yyyy HH:mm} ({rel})";
            }
            else UpdLastCheck.Text = "nunca";
            ChkAutoUpdate.IsChecked = Settings.AutoCheckUpdates;
            ChkUpdateNotify.IsChecked = Settings.UpdateNotify;
            ChkHardwareAlerts.IsChecked = Settings.HardwareAlerts;
            if (ChkLightModeMinimized != null) ChkLightModeMinimized.IsChecked = Settings.LightModeWhenMinimized;
            if (ChkAlertHighCpu != null) ChkAlertHighCpu.IsChecked = Settings.AlertHighCpuUsage;
            if (ChkHighContrast != null) ChkHighContrast.IsChecked = Settings.HighContrastMode;
            if (CmbFontScale != null)
            {
                string tag = (Settings.UiFontScale >= 1.25 ? "1.3" : Settings.UiFontScale >= 1.1 ? "1.15" : "1.0");
                foreach (var it in CmbFontScale.Items.OfType<System.Windows.Controls.ComboBoxItem>())
                    if (string.Equals(it.Tag?.ToString(), tag, StringComparison.Ordinal)) { CmbFontScale.SelectedItem = it; break; }
                if (CmbFontScale.SelectedItem == null && CmbFontScale.Items.Count > 0) CmbFontScale.SelectedIndex = 0;
            }
            if (ChkNotifyActionResults != null) ChkNotifyActionResults.IsChecked = Settings.NotifyActionResults;
            if (ChkNotifyDevices != null) ChkNotifyDevices.IsChecked = Settings.NotifyDevices;
            if (ChkWeeklyReport != null) ChkWeeklyReport.IsChecked = Settings.WeeklyReportEnabled;
            if (ChkAutoCleanRamCfg != null) ChkAutoCleanRamCfg.IsChecked = Settings.AutoCleanMemory;
            if (CmbAutoCleanRamThresholdCfg != null)
            {
                int[] th = { 60, 70, 80, 90 };
                int tidx = Array.IndexOf(th, Settings.AutoCleanRamThresholdPercent);
                CmbAutoCleanRamThresholdCfg.SelectedIndex = tidx >= 0 ? tidx : 1;
            }
            if (CmbAutoCleanRamIntervalCfg != null)
            {
                int[] mins = { 1, 3, 5, 10 };
                int midx = Array.IndexOf(mins, Settings.AutoCleanMemoryMinutes);
                CmbAutoCleanRamIntervalCfg.SelectedIndex = midx >= 0 ? midx : 2;
            }
            UpdateAutoCleanRamCfgStatus();
            RefreshActionLog();
            if (ChkScheduledCleanup != null) ChkScheduledCleanup.IsChecked = Settings.ScheduledCleanupEnabled;
            if (CmbScheduledCleanupFrequency != null)
            {
                CmbScheduledCleanupFrequency.SelectedIndex = string.Equals(Settings.ScheduledCleanupFrequency, "Daily", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
            }
            UpdateScheduledCleanupStatus();
            if (ChkAutoGameMode != null) ChkAutoGameMode.IsChecked = Settings.AutoGameModeEnabled;
            UpdateAutoGameModeStatus();
            if (ListGameModeProcesses != null)
                ListGameModeProcesses.ItemsSource = (Settings.AutoGameModeProcesses ?? new System.Collections.Generic.List<string>()).ToList();
            ChkPerformanceMode.IsChecked = Settings.PerformanceMode;
            if (TxtDiskMinGb != null) TxtDiskMinGb.Text = Settings.DiskMinFreeGb.ToString();
            if (TxtRamHighPct != null) TxtRamHighPct.Text = Settings.RamHighPercent.ToString();
            if (TxtCpuHotC != null) TxtCpuHotC.Text = Settings.CpuHotC.ToString();
            if (TxtGpuHotC != null) TxtGpuHotC.Text = Settings.GpuHotC.ToString();
            for (int i = 0; i < CmbUpdateInterval.Items.Count; i++)
                if (CmbUpdateInterval.Items[i] is ComboBoxItem it && it.Tag?.ToString() == Settings.UpdateCheckIntervalHours.ToString())
                { CmbUpdateInterval.SelectedIndex = i; break; }
            TxtUpdateFeed.Text = Settings.UpdateFeedUrl ?? "";
            ChkLocalUpdates.IsChecked = Settings.EnableLocalUpdates;
            TxtLocalRoot.Text = Settings.LocalPackagesRoot ?? "";
            BtnLocalInstall.IsEnabled = false;
            bool enabled = !string.IsNullOrWhiteSpace(Settings.UpdateFeedUrl);
            UpdFeed.Text = enabled ? $"Canal: {Settings.UpdateFeedUrl}" : "Verificação automática desligada (sem canal).";
            UpdFeedHint.Text = !enabled ? "Sem canal configurado. Use “USAR OFICIAL” para reativar."
                : Settings.UpdateFeedConfigured ? "Canal personalizado nesta instalação."
                : "Usando canal oficial.";
            bool newer = CoreLogic.IsNewerVersion(CurrentVersion, Settings.LastUpdateTag);
            Visibility dot = newer ? Visibility.Visible : Visibility.Collapsed;
            SetUpdateDots(dot);
            bool hasAsset = newer && !string.IsNullOrWhiteSpace(_updateAssetUrl) && CoreLogic.IsTrustedSetupAssetName(_updateAssetName);
            if (BtnUpdateSite != null)
            {
                BtnUpdateSite.Content = newer ? "PÁGINA DE VERSÕES" : "PÁGINA DE VERSÕES";
                BtnUpdateSite.Style = (Style)FindResource(newer && !hasAsset ? "PrimaryButton" : "OutlineButton");
                BtnUpdateCheck.Style = (Style)FindResource(newer ? "OutlineButton" : "PrimaryButton");
            }
            if (BtnUpdateInstall != null)
            {
                BtnUpdateInstall.Visibility = hasAsset ? Visibility.Visible : Visibility.Collapsed;
                BtnUpdateInstall.IsEnabled = hasAsset;
            }
            if (UpdateDownloadPanel != null && !hasAsset) UpdateDownloadPanel.Visibility = Visibility.Collapsed;
            if (UpdateAvailableBanner != null)
            {
                UpdateAvailableBanner.Visibility = dot;
                if (newer)
                {
                    UpdIconBanner?.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Warn");
                    UpdateBannerTitle.Text = "Nova atualização disponível";
                    UpdateBannerText.Text = $"Versão {Settings.LastUpdateTag} está disponível. Você está na v{CurrentVersion}.";
                }
            }
            if (UpdNotes != null)
            {
                string notes = (Settings.LastUpdateNotes ?? "").Trim();
                string fallback = newer ? "Não foi possível carregar as notas. Você pode abrir a página de download." : "Sem notas para mostrar. Verifique se há atualização.";
                SetNotesMarkdown(string.IsNullOrWhiteSpace(notes) ? fallback : notes);
            }
            SupportReportContext.LastUpdateTag = Settings.LastUpdateTag ?? "";
            SupportReportContext.LastUpdateCheckUtc = Settings.LastUpdateCheckUtc?.ToLocalTime().ToString("dd/MM/yyyy HH:mm") ?? "";
        }
        finally { _refreshingUpdateUi = false; }
    }

    private void UpdatePref_Changed(object sender, RoutedEventArgs e)
    {
        // O XAML dispara Checked/Unchecked durante InitializeComponent, antes da injeção.
        if (Settings is null || _refreshingUpdateUi) return;
        Settings.AutoCheckUpdates = ChkAutoUpdate.IsChecked == true;
        Settings.UpdateNotify = ChkUpdateNotify.IsChecked == true;
        Settings.Save();
    }

    private void UpdateInterval_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Settings is null || _refreshingUpdateUi || CmbUpdateInterval.SelectedItem is not ComboBoxItem item) return;
        if (int.TryParse(item.Tag?.ToString(), out int hours))
        {
            Settings.UpdateCheckIntervalHours = hours;
            Settings.Save();
        }
    }

    private void BtnSaveFeed_Click(object sender, RoutedEventArgs e)
    {
        Settings.UpdateFeedUrl = TxtUpdateFeed.Text.Trim();
        Settings.UpdateFeedConfigured = true;
        Settings.LastUpdateCheckUtc = null;
        Settings.LastUpdateTag = null;
        Settings.Save();
        RefreshUpdatePage();
        UpdResult.Text = string.IsNullOrWhiteSpace(Settings.UpdateFeedUrl)
            ? "Verificação desativada." : "Canal salvo. Clique em VERIFICAR AGORA para testar.";
    }

    private void BtnOfficialFeed_Click(object sender, RoutedEventArgs e)
    {
        TxtUpdateFeed.Text = CoreLogic.DefaultUpdateFeedUrl;
        BtnSaveFeed_Click(sender, e);
    }

    // ---------------- pacote local (sem internet) ----------------

    private void LocalPref_Changed(object sender, RoutedEventArgs e)
    {
        if (Settings is null || _refreshingUpdateUi) return;
        Settings.EnableLocalUpdates = ChkLocalUpdates.IsChecked == true;
        Settings.Save();
        _localPackage = null;
        BtnLocalInstall.IsEnabled = false;
        UpdLocalStatus.Text = Settings.EnableLocalUpdates
            ? "Opção ativada. Clique em PROCURAR PACOTE LOCAL."
            : "Opção desativada.";
    }

    private void BtnLocalRootSave_Click(object sender, RoutedEventArgs e)
    {
        Settings.LocalPackagesRoot = TxtLocalRoot.Text.Trim();
        Settings.Save();
        _localPackage = null;
        BtnLocalInstall.IsEnabled = false;
        UpdLocalStatus.Text = "Pasta salva. Clique em PROCURAR PACOTE LOCAL.";
    }

    private void BtnLocalScan_Click(object sender, RoutedEventArgs e) => _ = ScanLocalAsync();

    private async Task ScanLocalAsync()
    {
        if (!Settings.EnableLocalUpdates)
        {
            UpdLocalStatus.Text = "Ative a opção 'Ativar pacote local' antes de procurar.";
            return;
        }
        BtnLocalScan.IsEnabled = false;
        BtnLocalScan.Content = "PROCURANDO…";
        try
        {
            var result = await Task.Run(() =>
                LocalUpdateService.Scan(Settings.LocalPackagesRoot, CurrentVersion));
            _localPackage = result.HashVerified ? result.Package : null;
            UpdLocalStatus.Text = result.Message;
            BtnLocalInstall.IsEnabled = _localPackage is not null;
        }
        catch (Exception ex)
        {
            _localPackage = null;
            BtnLocalInstall.IsEnabled = false;
            UpdLocalStatus.Text = "Não foi possível procurar o pacote local. (" + ex.Message + ")";
        }
        finally
        {
            BtnLocalScan.IsEnabled = true;
            BtnLocalScan.Content = "PROCURAR PACOTE LOCAL";
        }
    }

    private void BtnLocalOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        string root = string.IsNullOrWhiteSpace(Settings.LocalPackagesRoot)
            ? LocalUpdateService.DefaultRootHint : Path.GetFullPath(Settings.LocalPackagesRoot);
        if (!Directory.Exists(root))
        {
            UpdLocalStatus.Text = "Pasta não encontrada: " + root;
            return;
        }
        try { LocalUpdateService.OpenInExplorer(root); }
        catch (Exception ex) { UpdLocalStatus.Text = "Não foi possível abrir a pasta: " + ex.Message; }
    }

    private void BtnLocalInstall_Click(object sender, RoutedEventArgs e)
    {
        if (_localPackage is null) return;
        string question = $"Instalar o pacote local v{_localPackage.Tag}?\n\n" +
            "O instalador vai pedir permissão de administrador e fechar o PURGEX.\n" +
            "A segurança do arquivo já foi verificada.";
        if (ThemedDialog.Show(Window.GetWindow(this), question, "PURGEX \u00B7 Pacote local", MessageBoxButton.YesNo,
                            MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try { LocalUpdateService.StartInstaller(_localPackage); }
        catch (Exception ex)
        {
            ThemedDialog.Show(Window.GetWindow(this), "Não foi possível iniciar o instalador:\n" + ex.Message,
                "PURGEX \u00B7 Pacote local", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ---------------- histórico ----------------

    public void RefreshChangeHistory()
    {
        if (ChangeHistoryList == null) return;
        var items = Settings.Changes.AsEnumerable().Reverse().Select(ChangeJournal.Line).ToList();
        ChangeHistoryList.ItemsSource = items;
        BtnRestoreAllChanges.IsEnabled = items.Count > 0 && !IsRestoringAll();
        BtnClearChangeHistory.IsEnabled = items.Count > 0;
        if (items.Count == 0) ChangeStatus.Text = "Nenhuma alteração registrada.";
    }

    private void BtnClearChangeHistory_Click(object sender, RoutedEventArgs e)
    {
        var r = ThemedDialog.Show("Limpar o histórico do PURGEX? Os ajustes atuais e os backups para restauração não são alterados.",
                                "PURGEX", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        Settings.Changes.Clear();
        Settings.Save();
        RefreshChangeHistory();
        ChangeStatus.Text = "Histórico limpo. Nada foi restaurado.";
    }

    private async void BtnRestoreAllChanges_Click(object sender, RoutedEventArgs e) => await RestoreAllChanges();

    /// <summary>Usado por "Restaurar tudo" na janela para escrever o resultado na página.</summary>
    public void SetChangeStatus(string text) => ChangeStatus.Text = text;

    private void UpdateAutoCleanRamCfgStatus()
    {
        if (AutoCleanRamCfgStatus == null || Settings == null) return;
        if (!Settings.AutoCleanMemory)
        {
            AutoCleanRamCfgStatus.Text = "Desligado por padrão. Quando ativado, usa a limpeza de RAM segura do app (não fecha programas).";
            return;
        }
        AutoCleanRamCfgStatus.Text = $"Ativo: verifica a cada {Settings.AutoCleanMemoryMinutes} min e limpa RAM em espera quando o uso passar de {Settings.AutoCleanRamThresholdPercent}%.";
    }

    private void AutoCleanCfg_Changed(object sender, RoutedEventArgs e)
    {
        if (Settings is null || _refreshingUpdateUi) return;
        if (ChkAutoCleanRamCfg == null) return;
        Settings.AutoCleanMemory = ChkAutoCleanRamCfg.IsChecked == true;
        int[] th = { 60, 70, 80, 90 };
        int tidx = CmbAutoCleanRamThresholdCfg?.SelectedIndex ?? 1;
        if (tidx < 0 || tidx >= th.Length) tidx = 1;
        Settings.AutoCleanRamThresholdPercent = th[tidx];
        int[] mins = { 1, 3, 5, 10 };
        int midx = CmbAutoCleanRamIntervalCfg?.SelectedIndex ?? 2;
        if (midx < 0 || midx >= mins.Length) midx = 2;
        Settings.AutoCleanMemoryMinutes = mins[midx];
        Settings.Save();
        UpdateAutoCleanRamCfgStatus();
        ApplyAutoCleanSettings();
        ChangeStatus.Text = Settings.AutoCleanMemory ? "Auto-limpeza de RAM ativada." : "Auto-limpeza de RAM desligada.";
    }

    private void BtnExportConfigBackup_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Settings == null) { ConfigBackupStatus.Text = "Configurações ainda não carregadas."; return; }
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Exportar backup das configurações",
                Filter = "JSON (*.json)|*.json",
                FileName = "PurgeX-config-backup.json"
            };
            if (dlg.ShowDialog() != true) return;
            var json = System.Text.Json.JsonSerializer.Serialize(Settings, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            System.IO.File.WriteAllText(dlg.FileName, json, System.Text.Encoding.UTF8);
            ConfigBackupStatus.Text = "Backup exportado: " + System.IO.Path.GetFileName(dlg.FileName);
            if (Settings.NotifyActionResults)
                Toast("Backup exportado", "Configurações salvas em arquivo local.", "\uE8C8");
        }
        catch (Exception ex)
        {
            ConfigBackupStatus.Text = "Não foi possível exportar o backup. (" + ex.Message + ")";
        }
    }

    private void BtnImportConfigBackup_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Settings == null) { ConfigBackupStatus.Text = "Configurações ainda não carregadas."; return; }
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Restaurar backup das configurações",
                Filter = "JSON (*.json)|*.json"
            };
            if (dlg.ShowDialog() != true) return;

            string json = System.IO.File.ReadAllText(dlg.FileName);
            AppSettings? imported;
            try
            {
                imported = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json);
            }
            catch (System.Text.Json.JsonException)
            {
                ConfigBackupStatus.Text = "Arquivo inválido. Escolha um backup JSON exportado pelo PurgeX.";
                return;
            }
            if (imported == null)
            {
                ConfigBackupStatus.Text = "Arquivo inválido. O backup está vazio.";
                return;
            }

            var confirm = ThemedDialog.Show(
                "Restaurar este backup vai substituir as configurações atuais do PurgeX neste PC.\n\nDeseja continuar?",
                "Restaurar backup", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes)
            {
                ConfigBackupStatus.Text = "Restauração cancelada.";
                return;
            }

            CopySettings(imported, Settings);
            Settings.Save();
            _refreshingUpdateUi = true;
            try { RefreshUpdatePage(); }
            finally { _refreshingUpdateUi = false; }
            ApplyAutoCleanSettings();
            ConfigBackupStatus.Text = "Backup restaurado: " + System.IO.Path.GetFileName(dlg.FileName);
            if (Settings.NotifyActionResults)
                Toast("Backup restaurado", "Configurações restauradas do arquivo local.", "\uE73E");
        }
        catch (Exception ex)
        {
            ConfigBackupStatus.Text = "Não foi possível restaurar o backup. (" + ex.Message + ")";
        }
    }

    private static void CopySettings(AppSettings source, AppSettings target)
    {
        foreach (var prop in typeof(AppSettings).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            if (!prop.CanRead || !prop.CanWrite) continue;
            if (prop.GetIndexParameters().Length > 0) continue;
            // não copiar campos somente de runtime
            if (prop.Name == nameof(AppSettings.LoadIssue)) continue;
            prop.SetValue(target, prop.GetValue(source));
        }
    }

    private void UpdateScheduledCleanupStatus()
    {
        if (ScheduledCleanupStatus == null || Settings == null) return;
        string freq = string.Equals(Settings.ScheduledCleanupFrequency, "Daily", StringComparison.OrdinalIgnoreCase) ? "diária" : "semanal";
        string last = Settings.LastScheduledCleanupUtc.HasValue ? $" última execução: {Settings.LastScheduledCleanupUtc.Value.ToLocalTime():dd/MM/yyyy HH:mm}." : "";
        if (!Settings.ScheduledCleanupEnabled)
        {
            ScheduledCleanupStatus.Text = "Desligado por padrão. Quando ativado, limpa apenas itens seguros (temporários do Windows/usuário, cache de miniaturas, relatórios de erro e caches do Windows Update/Delivery Optimization). Não limpa navegadores, downloads ou senhas." + last;
            return;
        }
        ScheduledCleanupStatus.Text = $"Ativo ({freq}). Limpa apenas itens seguros (temporários/caches do sistema). Não limpa navegadores, downloads ou senhas.{last}";
    }

    private void ScheduledCleanupCfg_Changed(object sender, RoutedEventArgs e)
    {
        if (Settings is null || _refreshingUpdateUi) return;
        if (ChkScheduledCleanup == null) return;
        Settings.ScheduledCleanupEnabled = ChkScheduledCleanup.IsChecked == true;
        Settings.ScheduledCleanupFrequency = (CmbScheduledCleanupFrequency?.SelectedItem as ComboBoxItem)?.Tag?.ToString() == "Daily" ? "Daily" : "Weekly";
        Settings.Save();
        UpdateScheduledCleanupStatus();
        ChangeStatus.Text = Settings.ScheduledCleanupEnabled ? "Limpeza agendada segura ativada." : "Limpeza agendada segura desligada.";
    }

    private void UpdateAutoGameModeStatus()
    {
        if (AutoGameModeStatus == null || Settings == null) return;
        AutoGameModeStatus.Text = Settings.AutoGameModeEnabled
            ? "Ativo: ao detectar app/jogo em tela cheia, liga o Modo Jogo do Windows e tenta restaurar o estado anterior ao sair."
            : "Desligado por padrão. Quando ativado, liga o Modo Jogo do Windows ao detectar app em tela cheia e tenta restaurar o estado anterior ao sair.";
    }

    private void AutoGameModeCfg_Changed(object sender, RoutedEventArgs e)
    {
        if (Settings is null || _refreshingUpdateUi) return;
        if (ChkAutoGameMode == null) return;
        Settings.AutoGameModeEnabled = ChkAutoGameMode.IsChecked == true;
        Settings.Save();
        UpdateAutoGameModeStatus();
        ChangeStatus.Text = Settings.AutoGameModeEnabled ? "Modo Jogo automático ativado." : "Modo Jogo automático desligado.";
    }

    private void RefreshGameModeProcessList()
    {
        if (ListGameModeProcesses == null || Settings == null) return;
        Settings.AutoGameModeProcesses ??= new System.Collections.Generic.List<string>();
        ListGameModeProcesses.ItemsSource = Settings.AutoGameModeProcesses.ToList();
    }

    private void BtnAddGameModeProcess_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null) return;
        string name = (TxtGameModeProcess?.Text ?? "").Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        if (string.IsNullOrWhiteSpace(name)) { ChangeStatus.Text = "Digite o nome do processo (ex.: valorant)."; return; }
        Settings.AutoGameModeProcesses ??= new System.Collections.Generic.List<string>();
        if (!Settings.AutoGameModeProcesses.Any(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase)))
            Settings.AutoGameModeProcesses.Add(name);
        TxtGameModeProcess!.Text = "";
        Settings.Save();
        RefreshGameModeProcessList();
        ChangeStatus.Text = $"Processo '{name}' adicionado ao Modo Jogo automático.";
    }

    private void BtnUseForegroundGameModeProcess_Click(object sender, RoutedEventArgs e)
    {
        string? name = GetForegroundProcessName();
        if (string.IsNullOrWhiteSpace(name)) { ChangeStatus.Text = "Não consegui identificar o app em 1? plano."; return; }
        if (TxtGameModeProcess != null) TxtGameModeProcess.Text = name;
        ChangeStatus.Text = $"App em 1? plano: {name}. Clique em ADICIONAR para cadastrar.";
    }

    private void BtnRemoveGameModeProcess_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null || ListGameModeProcesses?.SelectedItem is not string name) { ChangeStatus.Text = "Selecione um processo para remover."; return; }
        Settings.AutoGameModeProcesses ??= new System.Collections.Generic.List<string>();
        Settings.AutoGameModeProcesses.RemoveAll(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase));
        Settings.Save();
        RefreshGameModeProcessList();
        ChangeStatus.Text = $"Processo '{name}' removido.";
    }

    private void BtnWeeklyReportNow_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? path = GenerateWeeklyReport(true);
            if (!string.IsNullOrWhiteSpace(path))
            {
                WeeklyReportStatus.Text = "Relatório gerado: " + System.IO.Path.GetFileName(path);
                if (Settings != null)
                {
                    Settings.LastWeeklyReportPath = path;
                    // Save already done by generator when possible.
                }
            }
            else
            {
                WeeklyReportStatus.Text = "Não foi possível gerar o relatório agora.";
            }
        }
        catch (Exception ex)
        {
            WeeklyReportStatus.Text = "Não foi possível gerar o relatório. (" + ex.Message + ")";
        }
    }

    private void BtnWeeklyReportFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string folder = GetWeeklyReportFolder();
            System.IO.Directory.CreateDirectory(folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", folder) { UseShellExecute = true });
            WeeklyReportStatus.Text = "Pasta de relatórios aberta.";
        }
        catch (Exception ex)
        {
            WeeklyReportStatus.Text = "Não foi possível abrir a pasta. (" + ex.Message + ")";
        }
    }

    // ---------------- preferências de alerta ----------------

    private void AlertPref_Changed(object sender, RoutedEventArgs e)
    {
        // RefreshUpdatePage() também muda IsChecked: não pode regravar settings.json só por abrir a página.
        if (Settings is null || _refreshingUpdateUi) return;
        Settings.HardwareAlerts = ChkHardwareAlerts.IsChecked == true;
        if (ChkNotifyActionResults != null) Settings.NotifyActionResults = ChkNotifyActionResults.IsChecked == true;
        if (ChkNotifyDevices != null) Settings.NotifyDevices = ChkNotifyDevices.IsChecked == true;
        if (ChkWeeklyReport != null) Settings.WeeklyReportEnabled = ChkWeeklyReport.IsChecked == true;
        Settings.Save();
        ChangeStatus.Text = "Preferências de notificações salvas.";
    }


    private void RefreshActionLog()
    {
        if (ActionLogList == null || Settings == null) return;
        var items = (Settings.AppActionLog ?? new()).AsEnumerable().Reverse().Take(50)
            .Select(x => new { WhenText = x.When.ToString("dd/MM/yyyy HH:mm"), x.Action, Result = x.Result }).ToList();
        ActionLogList.ItemsSource = items;
        if (ActionLogEmpty != null) ActionLogEmpty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnClearActionLog_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null) return;
        Settings.AppActionLog?.Clear();
        Settings.Save();
        RefreshActionLog();
    }
    private void PerformanceMode_Changed(object sender, RoutedEventArgs e)
    {
        if (Settings is null || _refreshingUpdateUi) return;
        Settings.PerformanceMode = ChkPerformanceMode.IsChecked == true;
        Settings.Save();
        (Window.GetWindow(this) as MainWindow)?.ApplyPerformanceMode();
    }

    private void AppBehaviorPref_Changed(object sender, RoutedEventArgs e)
    {
        if (Settings is null || _refreshingUpdateUi) return;
        if (ChkLightModeMinimized != null) Settings.LightModeWhenMinimized = ChkLightModeMinimized.IsChecked == true;
        if (ChkAlertHighCpu != null) Settings.AlertHighCpuUsage = ChkAlertHighCpu.IsChecked == true;
        Settings.Save();
        (Window.GetWindow(this) as MainWindow)?.ApplyAppBehaviorSettings();
    }

    private void AccessibilityPref_Changed(object sender, RoutedEventArgs e) => SaveAccessibilityPrefs();
    private void AccessibilityScale_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => SaveAccessibilityPrefs();
    private void SaveAccessibilityPrefs()
    {
        if (Settings is null || _refreshingUpdateUi) return;
        if (ChkHighContrast != null) Settings.HighContrastMode = ChkHighContrast.IsChecked == true;
        if (CmbFontScale?.SelectedItem is System.Windows.Controls.ComboBoxItem it &&
            double.TryParse(it.Tag?.ToString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var sc))
            Settings.UiFontScale = sc;
        Settings.Save();
        (Window.GetWindow(this) as MainWindow)?.ApplyAccessibility();
    }

    private void TempAlert_LostFocus(object sender, RoutedEventArgs e) => AlertLimit_LostFocus(sender, e);

    private void AlertLimit_LostFocus(object sender, RoutedEventArgs e)
    {
        if (TxtDiskMinGb != null)
        {
            if (!int.TryParse(TxtDiskMinGb.Text.Trim(), out int v)) v = Settings.DiskMinFreeGb;
            Settings.DiskMinFreeGb = Math.Clamp(v, 1, 500);
            TxtDiskMinGb.Text = Settings.DiskMinFreeGb.ToString();
        }
        if (TxtRamHighPct != null)
        {
            if (!int.TryParse(TxtRamHighPct.Text.Trim(), out int v)) v = Settings.RamHighPercent;
            Settings.RamHighPercent = Math.Clamp(v, 50, 99);
            TxtRamHighPct.Text = Settings.RamHighPercent.ToString();
        }
        if (TxtCpuHotC != null)
        {
            if (!int.TryParse(TxtCpuHotC.Text.Trim(), out int v)) v = Settings.CpuHotC;
            Settings.CpuHotC = Math.Clamp(v, 50, 110);
            TxtCpuHotC.Text = Settings.CpuHotC.ToString();
            Settings.TempAlertC = Settings.CpuHotC; // compat
        }
        if (TxtGpuHotC != null)
        {
            if (!int.TryParse(TxtGpuHotC.Text.Trim(), out int v)) v = Settings.GpuHotC;
            Settings.GpuHotC = Math.Clamp(v, 50, 110);
            TxtGpuHotC.Text = Settings.GpuHotC.ToString();
        }
        Settings.Save();
    }

    // ---------------- alertas ----------------

    /// <summary>Chamado pelo timer do dashboard; nunca bloqueia a interface com leitura de Event Log.</summary>
    public void HardwareAlertsTick()
    {
        if (!Settings.HardwareAlerts || IsRestoringAll()) return;
        if ((DateTime.Now - _lastAlertCheck).TotalSeconds < 10) return;
        _lastAlertCheck = DateTime.Now;
        _ = CheckHardwareAlertsAsync();
    }

    private async Task CheckHardwareAlertsAsync()
    {
        try
        {
            DateTime since = _lastWheaCheck?.ToLocalTime() ?? Settings.LastWheaCheckUtc?.ToLocalTime()
                             ?? DateTime.Now.AddHours(-1);
            var errors = await Task.Run(() => OcCheck.ErrorsSince(since));
            float? temp = Monitor.CpuTemperature;
            var now = DateTime.UtcNow;
            var lines = new List<(string Kind, string Message, string Value)>();

            if (errors.Total > 0 && (Settings.LastWheaAlertUtc == null || (now - Settings.LastWheaAlertUtc.Value).TotalMinutes > 10))
                lines.Add(("WHEA", $"{errors.Whea} erro(s) WHEA e {errors.GpuResets} reinício(s) do driver de vídeo desde a última verificação.",
                           errors.LastDetail ?? ""));

            if (temp is float t && t >= Settings.CpuHotC && (Settings.LastTempAlertUtc == null || (now - Settings.LastTempAlertUtc.Value).TotalMinutes > 10))
                lines.Add(("Temperatura", $"CPU em {t:0} °C (limite {Settings.CpuHotC} °C).", $"{t:0} °C"));

            if (lines.Count == 0)
            {
                _lastWheaCheck = now;
                return; // sem alerta: nada mudou no settings.json, não há por que regravá-lo
            }

            string text = string.Join("\n", lines.Select(l => l.Message));
            await Dispatcher.InvokeAsync(() =>
            {
                foreach (var l in lines)
                {
                    AddEvent("!", "ALERTA DE HARDWARE", l.Kind, l.Message);
                    Settings.AlertHistory.Insert(0, new AlertRecord
                    {
                        When = DateTime.Now, Kind = l.Kind, Message = l.Message, Value = l.Value
                    });
                }
                while (Settings.AlertHistory.Count > 30) Settings.AlertHistory.RemoveAt(Settings.AlertHistory.Count - 1);
                Toast("ALERTA DE HARDWARE", text, "!");
            });
            if (lines.Any(l => l.Kind == "WHEA")) Settings.LastWheaAlertUtc = now;
            if (lines.Any(l => l.Kind == "Temperatura")) Settings.LastTempAlertUtc = now;
            _lastWheaCheck = now;
            Settings.LastWheaCheckUtc = now;
            Settings.Save();
        }
        catch (Exception ex) { ErrorLog.Append("alertas", ex); }
    }

    private async void BtnUpdateInstall_Click(object sender, RoutedEventArgs e)
    {
        bool hasAsset = !string.IsNullOrWhiteSpace(_updateAssetUrl) && CoreLogic.IsTrustedSetupAssetName(_updateAssetName);
        if (!hasAsset)
        {
            UpdResult.Text = "Não encontrei um instalador confiável nesta checagem. Use PÁGINA DE VERSÕES.";
            SetStatusBrush("Warn");
            return;
        }
        if (_downloadCts != null) return;
        BtnUpdateInstall.IsEnabled = false;
        BtnUpdateCheck.IsEnabled = false;
        BtnUpdateSite.IsEnabled = false;
        UpdateDownloadPanel.Visibility = Visibility.Visible;
        BtnUpdateCancelDownload.Visibility = Visibility.Visible;
        BtnUpdateCancelDownload.IsEnabled = true;
        BtnUpdateOpenDownloadFolder.Visibility = Visibility.Collapsed;
        PbUpdateDownload.Value = 0;
        string sizeTxt = _updateAssetSize.HasValue && _updateAssetSize.Value > 0 ? $" ({_updateAssetSize.Value / 1048576.0:0.0} MB)" : "";
        UpdDownloadStatus.Text = $"Baixando a atualização {_updateAssetName}{sizeTxt}... aguarde.";
        UpdDownloadStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Info");

        _downloadCts = new CancellationTokenSource();
        var progress = new Progress<double>(p => { PbUpdateDownload.Value = p; UpdDownloadStatus.Text = $"Baixando a atualização {_updateAssetName}{sizeTxt}... {p:0}%"; });
        try
        {
            var result = await LocalUpdateService.DownloadSetupAsync(_updateAssetUrl!, _updateAssetName!, progress, _downloadCts.Token);
            if (!result.Ok)
            {
                UpdDownloadStatus.Text = result.Message;
                UpdDownloadStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, result.Message.Contains("cancelado", StringComparison.OrdinalIgnoreCase) ? "Muted" : "Warn");
                return;
            }

            PbUpdateDownload.Value = 100;
            UpdDownloadStatus.Text = "Download concluído! Agora estou conferindo a segurança do arquivo...";
            BtnUpdateOpenDownloadFolder.Visibility = Visibility.Visible;
            UpdDownloadStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Info");
            _downloadedSetupPath = result.FilePath;

            var verify = await Task.Run(() => LocalUpdateService.VerifyDownloadedSetup(_downloadedSetupPath!, _updateAssetDigest));
            if (!verify.Ok)
            {
                UpdDownloadStatus.Text = verify.Message;
                UpdDownloadStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Warn");
                try { if (File.Exists(_downloadedSetupPath)) File.Delete(_downloadedSetupPath); } catch { }
                _downloadedSetupPath = null;
                return;
            }

            UpdDownloadStatus.Text = "Tudo certo! Verifiquei a segurança do arquivo. " + verify.Message + " Clique em confirmar para instalar.";
            BtnUpdateOpenDownloadFolder.Visibility = Visibility.Visible;
            UpdDownloadStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Success");
            var confirm = ThemedDialog.Show(
                $"Instalar {Settings.LastUpdateTag ?? _updateAssetName} agora?\n\nO instalador verificado será aberto e pode pedir permissão de administrador. O PurgeX será fechado pelo instalador.",
                "Atualização verificada", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes)
            {
                UpdDownloadStatus.Text = "Instalação cancelada. O arquivo verificado foi mantido na pasta temporária."; BtnUpdateOpenDownloadFolder.Visibility = Visibility.Visible;
                UpdDownloadStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Muted");
                return;
            }

            var start = LocalUpdateService.StartDownloadedSetup(_downloadedSetupPath!);
            UpdDownloadStatus.Text = start.Ok ? "Pronto! O instalador foi aberto. Siga os passos na tela; o PurgeX pode fechar para concluir a atualização." : start.Message;
            UpdDownloadStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, start.Ok ? "Success" : "Warn");
        }
        catch (Exception ex)
        {
            ErrorLog.Append("UpdatePage.Download", ex);
            UpdDownloadStatus.Text = "Não foi possível baixar a atualização: " + ex.Message;
            UpdDownloadStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Warn");
        }
        finally
        {
            try { _downloadCts?.Dispose(); } catch { }
            _downloadCts = null;
            BtnUpdateCancelDownload.IsEnabled = false;
            BtnUpdateCancelDownload.Visibility = Visibility.Collapsed;
            BtnUpdateCheck.IsEnabled = true;
            BtnUpdateSite.IsEnabled = true;
            BtnUpdateInstall.IsEnabled = !string.IsNullOrWhiteSpace(_updateAssetUrl) && CoreLogic.IsTrustedSetupAssetName(_updateAssetName);
        }
    }

    private void BtnUpdateCancelDownload_Click(object sender, RoutedEventArgs e)
    {
        try { _downloadCts?.Cancel(); } catch { }
        UpdDownloadStatus.Text = "Cancelando download...";
        UpdDownloadStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Muted");
    }

    private void BtnUpdateOpenDownloadFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? dir = !string.IsNullOrWhiteSpace(_downloadedSetupPath) ? Path.GetDirectoryName(_downloadedSetupPath) : Path.Combine(Path.GetTempPath(), "PurgeX-update");
            if (!string.IsNullOrWhiteSpace(dir)) { Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { dir }, UseShellExecute = true }); }
        }
        catch (Exception ex) { UpdDownloadStatus.Text = "Não foi possível abrir a pasta: " + ex.Message; UpdDownloadStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Warn"); }
    }

    private void SetNotesMarkdown(string md)
    {
        var doc = new FlowDocument { PagePadding = new Thickness(0) };
        foreach (var raw in (md ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd();
            if (string.IsNullOrWhiteSpace(line)) { doc.Blocks.Add(new Paragraph(new Run(" ")) { Margin = new Thickness(0,0,0,4) }); continue; }
            if (line.StartsWith("### ")) { doc.Blocks.Add(new Paragraph(new Run(line[4..]) { FontWeight = FontWeights.SemiBold }) { Margin = new Thickness(0,6,0,2) }); continue; }
            if (line.StartsWith("## ")) { doc.Blocks.Add(new Paragraph(new Run(line[3..]) { FontWeight = FontWeights.Bold, FontSize = 14 }) { Margin = new Thickness(0,8,0,4) }); continue; }
            if (line.StartsWith("# ")) { doc.Blocks.Add(new Paragraph(new Run(line[2..]) { FontWeight = FontWeights.Bold, FontSize = 15 }) { Margin = new Thickness(0,8,0,4) }); continue; }
            if (line.StartsWith("- ") || line.StartsWith("* "))
            {
                var p = new Paragraph { Margin = new Thickness(0,0,0,2), TextIndent = -10 };
                p.Inlines.Add(new Run("• "));
                AddInlineMarkdown(p.Inlines, line[2..].Trim());
                doc.Blocks.Add(p);
                continue;
            }
            var para = new Paragraph { Margin = new Thickness(0,0,0,4) };
            AddInlineMarkdown(para.Inlines, line);
            doc.Blocks.Add(para);
        }
        if (doc.Blocks.Count == 0) doc.Blocks.Add(new Paragraph(new Run("")));
        UpdNotes.Document = doc;
    }

    private static void AddInlineMarkdown(InlineCollection inlines, string text)
    {
        // simples: **bold** e `code`
        int i = 0;
        while (i < text.Length)
        {
            int b = text.IndexOf("**", i, StringComparison.Ordinal);
            int c = text.IndexOf('`', i);
            if (c >= 0 && (b < 0 || c < b))
            {
                if (c > i) inlines.Add(new Run(text[i..c]));
                int e = text.IndexOf('`', c + 1);
                if (e < 0) { inlines.Add(new Run(text[c..])); break; }
                inlines.Add(new Run(text[(c+1)..e]) { FontFamily = new System.Windows.Media.FontFamily("Consolas") });
                i = e + 1; continue;
            }
            if (b >= 0)
            {
                if (b > i) inlines.Add(new Run(text[i..b]));
                int e = text.IndexOf("**", b + 2, StringComparison.Ordinal);
                if (e < 0) { inlines.Add(new Run(text[b..])); break; }
                inlines.Add(new Run(text[(b+2)..e]) { FontWeight = FontWeights.Bold });
                i = e + 2; continue;
            }
            inlines.Add(new Run(text[i..]));
            break;
        }
    }

    private void TxtSettingsSearch_TextChanged(object sender, TextChangedEventArgs e) => ApplySettingsSearchFilter();
    private void BtnClearSettingsSearch_Click(object sender, RoutedEventArgs e)
    {
        TxtSettingsSearch.Text = "";
        TxtSettingsSearch.Focus();
    }

    private void ApplySettingsSearchFilter()
    {
        if (SettingsRootStack == null || TxtSettingsSearch == null) return;
        string q = (TxtSettingsSearch.Text ?? "").Trim();
        BtnClearSettingsSearch.Visibility = q.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        string ql = q.ToLowerInvariant();

        foreach (var child in SettingsRootStack.Children)
        {
            if (child is not FrameworkElement fe) continue;
            if (ReferenceEquals(fe, SettingsSearchBox)) { fe.Visibility = Visibility.Visible; continue; }
            if (fe is Grid) { fe.Visibility = Visibility.Visible; continue; } // cabeçalho
            if (ReferenceEquals(fe, UpdateAvailableBanner) || ReferenceEquals(fe, UpdateDownloadPanel)) continue; // visibilidade controlada pela lógica de atualização

            if (q.Length == 0)
            {
                fe.Visibility = Visibility.Visible;
                continue;
            }

            bool match = ElementContainsText(fe, ql);
            fe.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
            if (fe is Expander ex2 && match) ex2.IsExpanded = true;
        }
    }

    private static bool ElementContainsText(DependencyObject root, string queryLower)
    {
        if (root is TextBlock tb)
        {
            string t = tb.Text;
            if (!string.IsNullOrEmpty(t) && t.ToLowerInvariant().Contains(queryLower)) return true;
            foreach (var inline in tb.Inlines)
            {
                if (inline is Run r && !string.IsNullOrEmpty(r.Text) && r.Text.ToLowerInvariant().Contains(queryLower)) return true;
            }
        }
        if (root is System.Windows.Controls.Primitives.ButtonBase btn)
        {
            if (btn.Content is string s && s.ToLowerInvariant().Contains(queryLower)) return true;
        }
        if (root is ComboBox cb)
        {
            foreach (var item in cb.Items)
            {
                if (item is ComboBoxItem cbi && cbi.Content?.ToString()?.ToLowerInvariant().Contains(queryLower) == true) return true;
                if (item?.ToString()?.ToLowerInvariant().Contains(queryLower) == true) return true;
            }
        }
        if (root is FrameworkElement fe)
        {
            if (fe.ToolTip is string tt && tt.ToLowerInvariant().Contains(queryLower)) return true;
            if (System.Windows.Automation.AutomationProperties.GetName(fe) is string an && an.ToLowerInvariant().Contains(queryLower)) return true;
        }
        if (root is Expander ex)
        {
            if (ex.Header?.ToString()?.ToLowerInvariant().Contains(queryLower) == true) return true;
        }

        int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (ElementContainsText(child, queryLower)) return true;
        }
        return false;
    }
}
