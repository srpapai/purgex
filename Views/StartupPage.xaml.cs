using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Aba PURGEX MANUTENÃ‡ÃƒO Â· InicializaÃ§Ã£o: programas que abrem junto com o Windows.</summary>
public partial class StartupPage : UserControl
{
    public StartupPage() => InitializeComponent();

    /// <summary>ConfiguraÃ§Ãµes com a lista de entradas removidas (para desfazer).</summary>
    public AppSettings Settings { get; set; } = null!;

    /// <summary>PermissÃ£o de administrador, fornecida pela janela; evita referÃªncia de volta ao MainWindow.</summary>
    public Func<bool> RequireAdmin { get; set; } = () => false;

    public void Scan() => _ = ScanAsync();

    private async Task ScanAsync()
    {
        List<StartupEntry> list;
        try { list = await Task.Run(StartupManager.List); }
        catch (Exception ex) { StartupResult.Text = $"NÃ£o foi possÃ­vel listar: {ex.Message}"; return; }

        StartupList.ItemsSource = list;
        int on = list.Count(e => e.Enabled);
        StartupSummary.Text = list.Count == 0 ? "NENHUM PROGRAMA NA INICIALIZAÃ‡ÃƒO"
                            : $"{list.Count} PROGRAMAS Â· {on} ATIVADOS Â· {list.Count - on} DESATIVADOS";
        BtnStartupRestore.IsEnabled = Settings.StartupRemoved.Count > 0;
        BtnStartupRestore.Content = Settings.StartupRemoved.Count > 0
            ? $"RESTAURAR REMOVIDOS ({Settings.StartupRemoved.Count})" : "RESTAURAR REMOVIDOS";
    }

    private void BtnStartupScan_Click(object sender, RoutedEventArgs e)
    {
        StartupResult.Text = "";
        Scan();
    }

    private void StartupToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: StartupEntry item } box) return;
        bool turnOn = box.IsChecked == true;
        if (item.Machine && !RequireAdmin()) { box.IsChecked = item.Enabled; return; }
        try
        {
            StartupManager.SetEnabled(item, turnOn);
            StartupResult.Text = $"{item.Name}: {(turnOn ? "ativado" : "desativado")}. Vale na prÃ³xima inicializaÃ§Ã£o do Windows.";
        }
        catch (Exception ex) { StartupResult.Text = $"{item.Name}: falhou ({ex.Message})."; }
        Scan();
    }

    private void StartupRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: StartupEntry item }) return;
        if (item.Machine && !RequireAdmin()) return;
        var r = ThemedDialog.Show($"Remover \"{item.Name}\" da inicializaÃ§Ã£o do Windows?\n\n{item.Command}\n\n" +
                                "O programa continua instalado, sÃ³ deixa de abrir sozinho. " +
                                "DÃ¡ para desfazer em \"Restaurar removidos\".\n\n" +
                                "Se sÃ³ quiser testar, prefira desligar o interruptor.",
                                "InicializaÃ§Ã£o", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        try
        {
            Settings.StartupRemoved.Add(StartupManager.Remove(item));
            Settings.Save();
            ChangeJournal.Record(Settings, "Startup", item.Name, item.Command, "StartupRemoved");
            StartupResult.Text = $"{item.Name} removido da inicializaÃ§Ã£o.";
        }
        catch (Exception ex) { StartupResult.Text = $"{item.Name}: nÃ£o foi possÃ­vel remover ({ex.Message})."; }
        Scan();
    }

    private void BtnStartupRestore_Click(object sender, RoutedEventArgs e)
    {
        var removed = Settings.StartupRemoved;
        if (removed.Count == 0) return;
        if (removed.Any(b => b.Machine) && !RequireAdmin()) return;
        string names = string.Join("\n", removed.Take(12).Select(b => $"  â€¢ {b.Name}"))
                       + (removed.Count > 12 ? $"\n  â€¦ e mais {removed.Count - 12}" : "");
        var r = ThemedDialog.Show($"Devolver {removed.Count} programas Ã  inicializaÃ§Ã£o do Windows?\n\n{names}",
                                "InicializaÃ§Ã£o", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;

        var failed = new List<string>();
        foreach (var b in removed.ToList())
        {
            try { StartupManager.Restore(b); removed.Remove(b); }
            catch (Exception ex) { failed.Add($"{b.Name} ({ex.Message})"); }
        }
        Settings.Save();
        ChangeJournal.Record(Settings, "Startup", "Restaurar removidos",
            $"{removed.Count - failed.Count} devolvido(s)" + (failed.Count > 0 ? $"; falhas: {string.Join("; ", failed)}" : ""));
        StartupResult.Text = failed.Count == 0 ? "Programas restaurados." : $"NÃ£o restaurados: {string.Join("; ", failed)}";
        Scan();
    }
}
