using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>
/// Histórico persistido, "Restaurar tudo" e alertas locais de hardware.
/// Reaproveita os mecanismos de restauração que o app já tinha: nada de um segundo sistema de undo.
/// </summary>
public partial class MainWindow
{
    private DateTime _lastAlertCheck = DateTime.MinValue;
    private bool _restoringAll;

    // ---------------- histórico ----------------

    private void RefreshChangeHistory()
    {
        if (ChangeHistoryList == null) return;
        var items = _settings.Changes.AsEnumerable().Reverse().Select(ChangeJournal.Line).ToList();
        ChangeHistoryList.ItemsSource = items;
        BtnRestoreAllChanges.IsEnabled = items.Count > 0 && !_restoringAll;
        BtnClearChangeHistory.IsEnabled = items.Count > 0;
        if (items.Count == 0) ChangeStatus.Text = "Nenhuma alteração registrada.";
    }

    private void BtnClearChangeHistory_Click(object sender, RoutedEventArgs e)
    {
        var r = MessageBox.Show("Limpar o histórico do PURGEX? Os ajustes atuais e os backups para restauração não são alterados.",
                                "PURGEX", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        _settings.Changes.Clear();
        _settings.Save();
        RefreshChangeHistory();
        ChangeStatus.Text = "Histórico limpo. Nada foi restaurado.";
    }

    private async void BtnRestoreAllChanges_Click(object sender, RoutedEventArgs e)
    {
        if (_restoringAll || _settings.Changes.Count == 0) { RefreshChangeHistory(); return; }
        var r = MessageBox.Show(
            "Restaurar tudo que o PURGEX alterou neste PC?\n\n" +
            "• Ajustes do Windows, inicialização, números COM e drivers seriais voltam ao estado anterior.\n" +
            "• Arquivos apagados, apps instalados e overclock na BIOS não podem ser desfeitos por aqui.\n" +
            "• O overclock de GPU feito pela aba OC some quando o PC reinicia.\n\n" +
            "Continuar?",
            "PURGEX · Restaurar tudo", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r != MessageBoxResult.Yes) return;

        _restoringAll = true;
        RefreshChangeHistory();
        var lines = new List<string>();
        try
        {
            if (_settings.TweakBackup.Count > 0)
            {
                var all = _tweaks.Concat(_systemTweaks).Concat(_cleanTweaks).ToList();
                var failed = RestoreAllTweaksCore(all, "Restaurar tudo", showMessages: false);
                lines.Add("Ajustes do Windows: " + (failed.Count == 0 ? "restaurados." : "falhas: " + string.Join(" | ", failed)));
            }
            else lines.Add("Ajustes do Windows: nada para restaurar.");

            if (_settings.StartupRemoved.Count > 0 && (!_settings.StartupRemoved.Any(b => b.Machine) || RequireAdmin()))
            {
                var removed = _settings.StartupRemoved.ToList();
                var failedStartup = new List<string>();
                foreach (var b in removed)
                {
                    try { StartupManager.Restore(b); _settings.StartupRemoved.Remove(b); }
                    catch (Exception ex) { failedStartup.Add($"{b.Name}: {ex.Message}"); }
                }
                lines.Add("Inicialização: " + (failedStartup.Count == 0 ? $"{removed.Count} devolvido(s)." : "falhas: " + string.Join(" | ", failedStartup)));
                PageStartup.Scan();
            }

            if (_settings.ComDbBackup != null && RequireAdmin())
            {
                try
                {
                    UsbCleaner.RestoreComDb(_settings.ComDbBackup);
                    _settings.ComDbBackup = null;
                    lines.Add("Números COM: reservas originais devolvidas.");
                    ScanUsb();
                }
                catch (Exception ex) { lines.Add("Números COM: falha — " + ex.Message); }
            }

            if (MakerDrivers.HasBackups && RequireAdmin())
            {
                try
                {
                    string msg = await MakerDrivers.RestoreBackupsAsync();
                    lines.Add("Drivers seriais: " + (string.IsNullOrWhiteSpace(msg) ? "restaurados." : msg));
                    RefreshMakerDevices();
                    await RefreshMakerPackagesAsync();
                }
                catch (Exception ex) { lines.Add("Drivers seriais: falha — " + ex.Message); }
            }

            if (_settings.Changes.Any(c => c.Kind == "Oc"))
                lines.Add("OC: reinicie o PC ou use o botão da aba OC para voltar ao padrão.");
            if (_settings.Changes.Any(c => c.Kind is "Cleanup" or "Usb" or "App"))
                lines.Add("Limpezas, dispositivos removidos e apps instalados são permanentes.");
        }
        catch (Exception ex)
        {
            lines.Add("Falha inesperada: " + ex.Message);
            ErrorLog.Append("restaurar-tudo", ex);
        }
        finally
        {
            _restoringAll = false;
            ChangeJournal.Record(_settings, "System", "Restaurar tudo", string.Join(" | ", lines));
            _settings.Save();
            RefreshChangeHistory();
            ChangeStatus.Text = string.Join(" ", lines);
            AddEvent("?", "PURGEX", "Restaurar tudo", string.Join(" · ", lines.Take(2)));
        }
    }

    /// <summary>Restauração dos tweaks usada tanto pelo botão antigo quanto por "Restaurar tudo".</summary>
    private IReadOnlyList<string> RestoreAllTweaksCore(IEnumerable<Tweak> tweaks, string actionName, bool showMessages)
    {
        var all = tweaks.DistinctBy(t => t.Id).ToList();
        if (all.Count == 0) return Array.Empty<string>();
        RecordAction(actionName, all);
        bool restart = all.Any(t => t.NeedsRestart && _settings.TweakBackup.Keys.Any(k =>
            k.Equals(t.Id, StringComparison.OrdinalIgnoreCase) || k.StartsWith(t.Id + ".", StringComparison.OrdinalIgnoreCase)));
        var failed = WindowsTweaks.RestoreAll(all, _settings);
        foreach (var t in all)
        {
            try { t.Refresh(); } catch { }
            t.Status = failed.Any(f => f.StartsWith(t.Title, StringComparison.OrdinalIgnoreCase)) ? "Verifique o status." : "Restaurado.";
        }
        if (OptTweaks != null) { OptTweaks.ItemsSource = null; OptTweaks.ItemsSource = _tweaks; }
        if (OptSystemTweaks != null) { OptSystemTweaks.ItemsSource = null; OptSystemTweaks.ItemsSource = _systemTweaks; }
        if (CleanTweaks != null) { CleanTweaks.ItemsSource = null; CleanTweaks.ItemsSource = _cleanTweaks; }
        if (showMessages)
        {
            if (failed.Count > 0)
            {
                AddEvent("!", "PURGEX", actionName, string.Join(" | ", failed));
                MessageBox.Show("Alguns ajustes não voltaram ao original:\n\n" + string.Join("\n", failed),
                                "PURGEX OTIMIZA", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else if (restart) MessageBox.Show("Alguns ajustes só voltam ao original depois de reiniciar o PC.", "PURGEX OTIMIZA");
        }
        return failed;
    }

    // ---------------- preferências de alerta ----------------

    private void AlertPref_Changed(object sender, RoutedEventArgs e)
    {
        _settings.HardwareAlerts = ChkHardwareAlerts.IsChecked == true;
        _settings.Save();
        ChangeStatus.Text = _settings.HardwareAlerts
            ? "Alertas de hardware ativados (somente neste PC)."
            : "Alertas de hardware desativados.";
    }

    private void TempAlert_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(TxtTempAlert.Text.Trim(), out int c)) c = _settings.TempAlertC;
        _settings.TempAlertC = Math.Clamp(c, 50, 110);
        TxtTempAlert.Text = _settings.TempAlertC.ToString();
        _settings.Save();
    }

    // ---------------- alertas ----------------

    /// <summary>Chamado pelo timer do dashboard; nunca bloqueia a interface com leitura de Event Log.</summary>
    private void HardwareAlertsTick()
    {
        if (!_settings.HardwareAlerts || _restoringAll) return;
        if ((DateTime.Now - _lastAlertCheck).TotalSeconds < 10) return;
        _lastAlertCheck = DateTime.Now;
        _ = CheckHardwareAlertsAsync();
    }

    private async Task CheckHardwareAlertsAsync()
    {
        try
        {
            DateTime since = _settings.LastWheaCheckUtc?.ToLocalTime() ?? DateTime.Now.AddHours(-1);
            var errors = await Task.Run(() => OcCheck.ErrorsSince(since));
            float? temp = _monitor.CpuTemperature;
            var now = DateTime.UtcNow;
            var lines = new List<(string Kind, string Message, string Value)>();

            if (errors.Total > 0 && (_settings.LastWheaAlertUtc == null || (now - _settings.LastWheaAlertUtc.Value).TotalMinutes > 10))
                lines.Add(("WHEA", $"{errors.Whea} erro(s) WHEA e {errors.GpuResets} reinício(s) do driver de vídeo desde a última verificação.",
                           errors.LastDetail ?? ""));

            if (temp is float t && t >= _settings.TempAlertC && (_settings.LastTempAlertUtc == null || (now - _settings.LastTempAlertUtc.Value).TotalMinutes > 10))
                lines.Add(("Temperatura", $"CPU em {t:0} °C (limite {_settings.TempAlertC} °C).", $"{t:0} °C"));

            if (lines.Count == 0)
            {
                _settings.LastWheaCheckUtc = now;
                _settings.Save();
                return;
            }

            string text = string.Join("\n", lines.Select(l => l.Message));
            await Dispatcher.InvokeAsync(() =>
            {
                foreach (var l in lines)
                {
                    AddEvent("!", "ALERTA DE HARDWARE", l.Kind, l.Message);
                    _settings.AlertHistory.Insert(0, new AlertRecord
                    {
                        When = DateTime.Now, Kind = l.Kind, Message = l.Message, Value = l.Value
                    });
                }
                while (_settings.AlertHistory.Count > 30) _settings.AlertHistory.RemoveAt(_settings.AlertHistory.Count - 1);
                Toast("ALERTA DE HARDWARE", text, "!");
            });
            if (lines.Any(l => l.Kind == "WHEA")) _settings.LastWheaAlertUtc = now;
            if (lines.Any(l => l.Kind == "Temperatura")) _settings.LastTempAlertUtc = now;
            _settings.LastWheaCheckUtc = now;
            _settings.Save();
        }
        catch (Exception ex) { ErrorLog.Append("alertas", ex); }
    }
}
