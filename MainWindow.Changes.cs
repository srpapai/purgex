using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>
/// "Restaurar tudo" da janela: conhece todas as páginas e reaproveita os mecanismos
/// de restauração que o app já tinha. O histórico em si vive na aba Atualizações.
/// </summary>
public partial class MainWindow
{
    private bool _restoringAll;

    public async Task RestoreAllChangesAsync()
    {
        if (_restoringAll || _settings.Changes.Count == 0) { PageUpdate.RefreshChangeHistory(); return; }
        var r = ThemedDialog.Show(
            "Restaurar tudo que o PURGEX alterou neste PC?\n\n" +
            "• Ajustes do Windows, inicialização, números COM e drivers seriais voltam ao estado anterior.\n" +
            "• Arquivos apagados, apps instalados e overclock na BIOS não podem ser desfeitos por aqui.\n" +
            "• O overclock de GPU feito pela aba OC some quando o PC reinicia.\n\n" +
            "Continuar?",
            "PURGEX \u00B7 Restaurar tudo", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r != MessageBoxResult.Yes) return;

        _restoringAll = true;
        PageUpdate.RefreshChangeHistory();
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
                    PageMakerPorts.Reload();
                }
                catch (Exception ex) { lines.Add("Números COM: falha — " + ex.Message); }
            }

            if (MakerDrivers.HasBackups && RequireAdmin())
            {
                try
                {
                    string msg = await MakerDrivers.RestoreBackupsAsync();
                    lines.Add("Drivers seriais: " + (string.IsNullOrWhiteSpace(msg) ? "restaurados." : msg));
                    PageMakerDrv.RefreshDevices();
                    await PageMakerDrv.RefreshPackagesAsync();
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
            PageUpdate.RefreshChangeHistory();
            PageUpdate.SetChangeStatus(string.Join(" ", lines));
            AddEvent("?", "PURGEX", "Restaurar tudo", string.Join(" \u00B7 ", lines.Take(2)));
        }
    }

    /// <summary>Restauração dos tweaks usada tanto pelo botão antigo quanto por "Restaurar tudo".</summary>
    private IReadOnlyList<string> RestoreAllTweaksCore(IEnumerable<Tweak> tweaks, string actionName, bool showMessages)
    {
        var all = tweaks.DistinctBy(t => t.Id).ToList();
        if (all.Count == 0) return Array.Empty<string>();
        PageOptimize.RecordAction(actionName, all);
        bool restart = all.Any(t => t.NeedsRestart && _settings.TweakBackup.Keys.Any(k =>
            k.Equals(t.Id, StringComparison.OrdinalIgnoreCase) || k.StartsWith(t.Id + ".", StringComparison.OrdinalIgnoreCase)));
        var failed = WindowsTweaks.RestoreAll(all, _settings);
        foreach (var t in all)
        {
            try { t.Refresh(); } catch { }
            t.Status = failed.Any(f => f.StartsWith(t.Title, StringComparison.OrdinalIgnoreCase)) ? "Verifique o status." : "Restaurado.";
        }
        PageOptimize.RefreshTweakLists();
        PageClean.RefreshTweakLists();
        if (showMessages)
        {
            if (failed.Count > 0)
            {
                AddEvent("!", "PURGEX", actionName, string.Join(" | ", failed));
                ThemedDialog.Show("Quase lá! Alguns ajustes não voltaram ao original:\n\n" + string.Join("\n", failed),
                                "PURGEX OTIMIZA", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else
            {
                string msg = "Pronto! Voltei os ajustes para como estavam antes." + (restart ? " Alguns só mudam totalmente depois de reiniciar o PC." : "");
                ThemedDialog.Show(msg, "PURGEX OTIMIZA", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        return failed;
    }
}
