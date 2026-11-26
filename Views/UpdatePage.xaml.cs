using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>
/// Aba ATUALIZAÃ‡Ã•ES: versÃ£o, canal, avisos de hardware e histÃ³rico de alteraÃ§Ãµes.
/// A consulta Ã  release Ã© somente leitura: nada Ã© baixado nem executado automaticamente.
/// </summary>
public partial class UpdatePage : UserControl
{
    private string? _lastUpdateUrl;
    private CoreLogic.LocalUpdatePackage? _localPackage;
    private bool _refreshingUpdateUi;
    private DateTime _lastAlertCheck = DateTime.MinValue;
    // CadÃªncia dos alertas fica em memÃ³ria: gravar settings.json a cada 10 s nÃ£o era necessÃ¡rio.
    private DateTime? _lastWheaCheck;

    public UpdatePage() => InitializeComponent();

    /// <summary>ConfiguraÃ§Ãµes compartilhadas com a janela.</summary>
    public AppSettings Settings { get; set; } = null!;

    /// <summary>Sensor de CPU usado pelo alerta de temperatura.</summary>
    public SensorMonitor Monitor { get; set; } = null!;

    public Action<string, string, string, string> AddEvent { get; set; } = (_, _, _, _) => { };
    public Action<string, string, string> Toast { get; set; } = (_, _, _) => { };

    /// <summary>"Restaurar tudo" estÃ¡ em andamento na janela; os botÃµes do histÃ³rico sÃ£o desativados.</summary>
    public Func<bool> IsRestoringAll { get; set; } = () => false;

    /// <summary>Texto de status exibido na barra lateral.</summary>
    public Action<string> SetSidebarStatus { get; set; } = _ => { };

    /// <summary>Mostra/esconde os pontinhos de versÃ£o nova na lateral.</summary>
    public Action<Visibility> SetUpdateDots { get; set; } = _ => { };

    /// <summary>RestauraÃ§Ã£o completa pertence Ã  janela (ela conhece todas as pÃ¡ginas).</summary>
    public Func<Task> RestoreAllChanges { get; set; } = () => Task.CompletedTask;

    private static string CurrentVersion => Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.0.0";

    /// <summary>Chamado ao abrir a aba (o construtor sÃ³ pinta versÃ£o/canal e os pontinhos).</summary>
    public void Init()
    {
        RefreshUpdatePage();
        RefreshChangeHistory();
    }

    /// <summary>Consulta a release; nunca baixa nem executa nada. SÃ³ avisa e abre o site se o usuÃ¡rio pedir.</summary>
    public async Task CheckForUpdatesAsync(bool manual)
    {
        if (string.IsNullOrWhiteSpace(Settings.UpdateFeedUrl))
        {
            string msg = "VerificaÃ§Ã£o de atualizaÃ§Ã£o desativada nesta instalaÃ§Ã£o.";
            UpdateStatusPlaceholder(msg);
            return;
        }
        BtnUpdateCheck.IsEnabled = false;
        UpdateStatusPlaceholder("Verificandoâ€¦");
        try
        {
            var info = await UpdateChecker.CheckAsync(Settings.UpdateFeedUrl);
            Settings.LastUpdateCheckUtc = DateTime.UtcNow;
            Settings.LastUpdateTag = info?.Tag;
            Settings.Save();
            if (info == null)
            {
                UpdateStatusPlaceholder("NÃ£o foi possÃ­vel ler a versÃ£o publicada.");
                return;
            }
            _lastUpdateUrl = info.Url;
            bool newer = CoreLogic.IsNewerVersion(CurrentVersion, info.Tag);
            if (newer)
            {
                string msg = $"Nova versÃ£o {info.Tag} disponÃ­vel (vocÃª tem v{CurrentVersion}).";
                UpdateStatusPlaceholder(msg);
                UpdResult.Text = msg + " Clique em ABRIR SITE para baixar.";
                if (Settings.UpdateNotify && !manual)
                    Toast("AtualizaÃ§Ã£o disponÃ­vel", msg + " Abra AtualizaÃ§Ãµes para saber mais.", "\uE895");
            }
            else UpdateStatusPlaceholder($"VocÃª jÃ¡ tem a versÃ£o mais recente ({info.Tag}).");
            RefreshUpdatePage();
        }
        catch (System.Net.Http.HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            UpdateStatusPlaceholder("Canal de atualizaÃ§Ã£o nÃ£o encontrado (404). Confira o endereÃ§o em CANAL DE ATUALIZAÃ‡ÃƒO.");
        }
        catch (Exception ex)
        {
            UpdateStatusPlaceholder("Falha ao verificar: " + ex.Message);
        }
        finally
        {
            BtnUpdateCheck.IsEnabled = true;
        }
    }

    /// <summary>MantÃ©m o texto da barra lateral e o resultado da pÃ¡gina em sincronia.</summary>
    private void UpdateStatusPlaceholder(string msg)
    {
        SetSidebarStatus(msg);
        UpdResult.Text = msg;
    }

    private async void BtnUpdateCheck_Click(object sender, RoutedEventArgs e) => await CheckForUpdatesAsync(true);

    private void BtnUpdateSite_Click(object sender, RoutedEventArgs e)
    {
        string url = _lastUpdateUrl ?? Settings.UpdateFeedUrl ?? UpdateChecker.ReleasesUrl;
        if (string.IsNullOrWhiteSpace(url)) url = UpdateChecker.ReleasesUrl;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { UpdResult.Text = "NÃ£o foi possÃ­vel abrir o site: " + ex.Message; }
    }

    public void RefreshUpdatePage()
    {
        if (_refreshingUpdateUi) return;
        _refreshingUpdateUi = true;
        try
        {
            UpdCurrent.Text = "v" + CurrentVersion;
            UpdLatest.Text = string.IsNullOrWhiteSpace(Settings.LastUpdateTag) ? "â€”" : Settings.LastUpdateTag;
            UpdLastCheck.Text = Settings.LastUpdateCheckUtc is DateTime t
                ? t.ToLocalTime().ToString("dd/MM/yyyy HH:mm") : "nunca";
            ChkAutoUpdate.IsChecked = Settings.AutoCheckUpdates;
            ChkUpdateNotify.IsChecked = Settings.UpdateNotify;
            ChkHardwareAlerts.IsChecked = Settings.HardwareAlerts;
            TxtTempAlert.Text = Settings.TempAlertC.ToString();
            for (int i = 0; i < CmbUpdateInterval.Items.Count; i++)
                if (CmbUpdateInterval.Items[i] is ComboBoxItem it && it.Tag?.ToString() == Settings.UpdateCheckIntervalHours.ToString())
                { CmbUpdateInterval.SelectedIndex = i; break; }
            TxtUpdateFeed.Text = Settings.UpdateFeedUrl ?? "";
            ChkLocalUpdates.IsChecked = Settings.EnableLocalUpdates;
            TxtLocalRoot.Text = Settings.LocalPackagesRoot ?? "";
            BtnLocalInstall.IsEnabled = false;
            bool enabled = !string.IsNullOrWhiteSpace(Settings.UpdateFeedUrl);
            UpdFeed.Text = "Canal: " + (enabled ? Settings.UpdateFeedUrl : "(desativado)");
            UpdFeedHint.Text = !enabled ? "Sem canal: a verificaÃ§Ã£o estÃ¡ desativada."
                : Settings.UpdateFeedConfigured ? "Canal escolhido por vocÃª nesta instalaÃ§Ã£o."
                : "Canal padrÃ£o deste build.";
            Visibility dot = CoreLogic.IsNewerVersion(CurrentVersion, Settings.LastUpdateTag)
                ? Visibility.Visible : Visibility.Collapsed;
            SetUpdateDots(dot);
        }
        finally { _refreshingUpdateUi = false; }
    }

    private void UpdatePref_Changed(object sender, RoutedEventArgs e)
    {
        // O XAML dispara Checked/Unchecked durante InitializeComponent, antes da injeÃ§Ã£o.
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
            ? "VerificaÃ§Ã£o desativada." : "Canal salvo. Clique em VERIFICAR AGORA para testar.";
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
            ? "OpÃ§Ã£o ativada. Clique em PROCURAR PACOTE LOCAL."
            : "OpÃ§Ã£o desativada.";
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
            UpdLocalStatus.Text = "Ative a opÃ§Ã£o 'Ativar pacote local' antes de procurar.";
            return;
        }
        BtnLocalScan.IsEnabled = false;
        BtnLocalScan.Content = "PROCURANDOâ€¦";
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
            UpdLocalStatus.Text = "Falha ao procurar pacote local: " + ex.Message;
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
            UpdLocalStatus.Text = "Pasta nÃ£o encontrada: " + root;
            return;
        }
        try { LocalUpdateService.OpenInExplorer(root); }
        catch (Exception ex) { UpdLocalStatus.Text = "NÃ£o foi possÃ­vel abrir a pasta: " + ex.Message; }
    }

    private void BtnLocalInstall_Click(object sender, RoutedEventArgs e)
    {
        if (_localPackage is null) return;
        string question = $"Instalar o pacote local v{_localPackage.Tag}?\n\n" +
            "O instalador vai pedir administrador e fechar o PURGEX.\n" +
            "O SHA-256 do executÃ¡vel jÃ¡ foi conferido.";
        if (ThemedDialog.Show(Window.GetWindow(this), question, "PURGEX Â· Pacote local", MessageBoxButton.YesNo,
                            MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try { LocalUpdateService.StartInstaller(_localPackage); }
        catch (Exception ex)
        {
            ThemedDialog.Show(Window.GetWindow(this), "NÃ£o foi possÃ­vel iniciar o instalador:\n" + ex.Message,
                "PURGEX Â· Pacote local", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ---------------- histÃ³rico ----------------

    public void RefreshChangeHistory()
    {
        if (ChangeHistoryList == null) return;
        var items = Settings.Changes.AsEnumerable().Reverse().Select(ChangeJournal.Line).ToList();
        ChangeHistoryList.ItemsSource = items;
        BtnRestoreAllChanges.IsEnabled = items.Count > 0 && !IsRestoringAll();
        BtnClearChangeHistory.IsEnabled = items.Count > 0;
        if (items.Count == 0) ChangeStatus.Text = "Nenhuma alteraÃ§Ã£o registrada.";
    }

    private void BtnClearChangeHistory_Click(object sender, RoutedEventArgs e)
    {
        var r = ThemedDialog.Show("Limpar o histÃ³rico do PURGEX? Os ajustes atuais e os backups para restauraÃ§Ã£o nÃ£o sÃ£o alterados.",
                                "PURGEX", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        Settings.Changes.Clear();
        Settings.Save();
        RefreshChangeHistory();
        ChangeStatus.Text = "HistÃ³rico limpo. Nada foi restaurado.";
    }

    private async void BtnRestoreAllChanges_Click(object sender, RoutedEventArgs e) => await RestoreAllChanges();

    /// <summary>Usado por "Restaurar tudo" na janela para escrever o resultado na pÃ¡gina.</summary>
    public void SetChangeStatus(string text) => ChangeStatus.Text = text;

    // ---------------- preferÃªncias de alerta ----------------

    private void AlertPref_Changed(object sender, RoutedEventArgs e)
    {
        // RefreshUpdatePage() tambÃ©m muda IsChecked: nÃ£o pode regravar settings.json sÃ³ por abrir a pÃ¡gina.
        if (Settings is null || _refreshingUpdateUi) return;
        Settings.HardwareAlerts = ChkHardwareAlerts.IsChecked == true;
        Settings.Save();
        ChangeStatus.Text = Settings.HardwareAlerts
            ? "Alertas de hardware ativados (somente neste PC)."
            : "Alertas de hardware desativados.";
    }

    private void TempAlert_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(TxtTempAlert.Text.Trim(), out int c)) c = Settings.TempAlertC;
        Settings.TempAlertC = Math.Clamp(c, 50, 110);
        TxtTempAlert.Text = Settings.TempAlertC.ToString();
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
                lines.Add(("WHEA", $"{errors.Whea} erro(s) WHEA e {errors.GpuResets} reinÃ­cio(s) do driver de vÃ­deo desde a Ãºltima verificaÃ§Ã£o.",
                           errors.LastDetail ?? ""));

            if (temp is float t && t >= Settings.TempAlertC && (Settings.LastTempAlertUtc == null || (now - Settings.LastTempAlertUtc.Value).TotalMinutes > 10))
                lines.Add(("Temperatura", $"CPU em {t:0} Â°C (limite {Settings.TempAlertC} Â°C).", $"{t:0} Â°C"));

            if (lines.Count == 0)
            {
                _lastWheaCheck = now;
                return; // sem alerta: nada mudou no settings.json, nÃ£o hÃ¡ por que regravÃ¡-lo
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
}
