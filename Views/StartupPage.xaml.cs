using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Aba PURGEX MANUTENÇÃO \u00B7 Inicialização: programas que abrem junto com o Windows.</summary>
public partial class StartupPage : UserControl
{
    public StartupPage() => InitializeComponent();

    /// <summary>Configurações com a lista de entradas removidas (para desfazer).</summary>
    public AppSettings Settings { get; set; } = null!;

    /// <summary>Permissão de administrador, fornecida pela janela; evita referência de volta ao MainWindow.</summary>
    public Func<bool> RequireAdmin { get; set; } = () => false;

    private bool _busy;
    private bool _pendingScan;

    public void Scan() => _ = ScanAsync();

    private async Task ScanAsync()
    {
        if (_busy) { _pendingScan = true; return; }
        _busy = true;
        _pendingScan = false;
        if (BtnStartupScan != null) BtnStartupScan.IsEnabled = false;
        if (StartupStatusText != null) StartupStatusText.Text = "Carregando programas...";
        List<StartupEntry> list;
        try { list = await Task.Run(StartupManager.List); }
        catch (Exception ex)
        {
            if (StartupStatusText != null) StartupStatusText.Text = "Não foi possível carregar a lista. Tente novamente.";
            StartupResult.Text = "Detalhe: " + ex.Message;
            if (NoStartupText != null) NoStartupText.Visibility = Visibility.Collapsed;
            _busy = false;
            if (BtnStartupScan != null) BtnStartupScan.IsEnabled = true;
            if (_pendingScan) { _pendingScan = false; _ = ScanAsync(); }
            return;
        }

        StartupList.ItemsSource = list;
        int on = list.Count(e => e.Enabled);
        StartupSummary.Text = list.Count == 0 ? "NENHUM PROGRAMA NA INICIALIZAÇÃO"
                            : $"{list.Count} PROGRAMAS \u00B7 {on} ativados ao iniciar \u00B7 {list.Count - on} desativados";
        if (StartupStatusText != null)
            StartupStatusText.Text = list.Count == 0
                ? "Nenhum programa encontrado na inicialização."
                : $"{list.Count} programa(s) · {on} ativado(s) ao iniciar · {list.Count - on} desativado(s)";
        if (NoStartupText != null)
            NoStartupText.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        BtnStartupRestore.IsEnabled = Settings.StartupRemoved.Count > 0;
        BtnStartupRestore.Content = Settings.StartupRemoved.Count > 0
            ? $"RESTAURAR REMOVIDOS ({Settings.StartupRemoved.Count})" : "RESTAURAR REMOVIDOS";
        _busy = false;
        if (BtnStartupScan != null) BtnStartupScan.IsEnabled = true;
        if (_pendingScan) { _pendingScan = false; _ = ScanAsync(); }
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
            StartupResult.Text = $"{item.Name}: {(turnOn ? "ativado" : "desativado")}. Vale na próxima inicialização do Windows.";
        }
        catch (Exception ex) { StartupResult.Text = $"{item.Name}: não foi possível alterar. ({ex.Message})"; }
        Scan();
    }

    private void StartupRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: StartupEntry item }) return;
        if (item.Machine && !RequireAdmin()) return;
        var r = ThemedDialog.Show($"Remover \"{item.Name}\" da inicialização do Windows?\n\n{item.Command}\n\n" +
                                "O programa continua instalado, só deixa de abrir sozinho. " +
                                "Dá para desfazer em \"Restaurar removidos\".\n\n" +
                                "Se só quiser testar, prefira desligar o interruptor.",
                                "Inicialização", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        try
        {
            Settings.StartupRemoved.Add(StartupManager.Remove(item));
            Settings.Save();
            ChangeJournal.Record(Settings, "Startup", item.Name, item.Command, "StartupRemoved");
            StartupResult.Text = $"{item.Name} removido da inicialização.";
        }
        catch (Exception ex) { StartupResult.Text = $"{item.Name}: não foi possível remover. ({ex.Message})"; }
        Scan();
    }

    private void BtnStartupRestore_Click(object sender, RoutedEventArgs e)
    {
        var removed = Settings.StartupRemoved;
        if (removed.Count == 0) return;
        if (removed.Any(b => b.Machine) && !RequireAdmin()) return;
        string names = string.Join("\n", removed.Take(12).Select(b => $"  • {b.Name}"))
                       + (removed.Count > 12 ? $"\n  … e mais {removed.Count - 12}" : "");
        var r = ThemedDialog.Show($"Devolver {removed.Count} programas à inicialização do Windows?\n\n{names}",
                                "Inicialização", MessageBoxButton.YesNo, MessageBoxImage.Question);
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
        StartupResult.Text = failed.Count == 0 ? "Programas restaurados." : $"Não restaurados: {string.Join("; ", failed)}";
        Scan();
    }
}
