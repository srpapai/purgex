using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Aba PURGEX MAKER Â· Portas COM: registros fantasmas e reservas de nÃºmero COM.</summary>
public partial class MakerPortsPage : UserControl
{
    private List<UsbDevice> _usb = new();

    public MakerPortsPage() => InitializeComponent();

    /// <summary>ConfiguraÃ§Ãµes compartilhadas (backup da COMDB e diÃ¡rio de alteraÃ§Ãµes).</summary>
    public AppSettings Settings { get; set; } = null!;

    /// <summary>PermissÃ£o de administrador, fornecida pela janela; evita referÃªncia de volta ao MainWindow.</summary>
    public Func<bool> RequireAdmin { get; set; } = () => false;

    /// <summary>Leitura padrÃ£o na abertura da aba.</summary>
    public void Init() => Reload();

    /// <summary>RelÃª USB, nÃºmeros COM e o estado do botÃ£o de desfazer.</summary>
    public void Reload() => ScanUsb();

    private void ScanUsb() => _ = ScanUsbAsync();

    private async Task ScanUsbAsync()
    {
        try
        {
            _usb = await Task.Run(UsbCleaner.List);
        }
        catch (Exception ex) { UsbResult.Text = $"NÃ£o foi possÃ­vel listar os dispositivos: {ex.Message}"; return; }

        static bool Relevant(UsbDevice d) => d.Port != null || d.Maker != null;
        var connected = _usb.Where(d => d.Present && Relevant(d)).ToList();
        UsbConnected.Text = connected.Count == 0 ? "Nenhuma placa ou porta serial conectada."
                          : string.Join("\n", connected.Select(d => $"{d.Port ?? "â€”"} Â· {d.Name}"));

        var shown = _usb.Where(d => !d.Present && (UsbShowAll.IsChecked == true || Relevant(d))).ToList();
        UsbList.ItemsSource = shown;
        int ghosts = _usb.Count(d => !d.Present);
        UsbSummary.Text = shown.Count == 0
            ? "Nenhum registro antigo encontrado."
            : $"{shown.Count} registros antigos na lista ({ghosts} dispositivos ausentes no total).";

        try
        {
            var (reserved, inUse) = await Task.Run(UsbCleaner.ComStatus);
            string R(IEnumerable<int> l) => l.Any() ? string.Join(", ", l.Select(n => $"COM{n}")) : "nenhum";
            UsbComDb.Text = $"{reserved.Count} reservados: {R(reserved)}\nEm uso agora: {R(inUse)}";
        }
        catch (Exception ex) { UsbComDb.Text = ex.Message; }
        BtnComDbRestore.IsEnabled = Settings.ComDbBackup != null;
    }

    private void BtnUsbScan_Click(object sender, RoutedEventArgs e) => ScanUsb();

    private void UsbShowAll_Changed(object sender, RoutedEventArgs e) { if (UsbList != null) ScanUsb(); }

    private async void BtnUsbRemove_Click(object sender, RoutedEventArgs e)
    {
        var sel = _usb.Where(d => d.Selected && !d.Present).ToList();
        if (sel.Count == 0) { UsbResult.Text = "Nenhum registro selecionado."; return; }
        if (!RequireAdmin()) return;
        string names = string.Join("\n", sel.Take(12).Select(d => $"  â€¢ {d.Name}{(d.Port != null ? "" : $" ({d.Class})")}"))
                       + (sel.Count > 12 ? $"\n  â€¦ e mais {sel.Count - 12}" : "");
        var r = ThemedDialog.Show($"Remover {sel.Count} registros de dispositivos que nÃ£o estÃ£o conectados?\n\n{names}\n\n" +
                                "Se plugar algum deles de novo, o Windows reinstala automaticamente.",
                                "PURGEX MAKER", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;

        BtnUsbRemove.IsEnabled = false;
        UsbResult.Text = "Removendoâ€¦";
        var (removed, failed) = await Task.Run(() => UsbCleaner.Remove(sel.Select(d => d.InstanceId)));
        BtnUsbRemove.IsEnabled = true;
        UsbResult.Text = $"{removed} registros removidos." +
                         (failed.Count > 0 ? $" NÃ£o removidos: {string.Join("; ", failed.Take(5))}" : "") +
                         " Para liberar os nÃºmeros COM que eles prendiam, use \"Liberar nÃºmeros COM presos\".";
        ChangeJournal.Record(Settings, "Usb", "Remover dispositivos fantasmas",
            $"{removed} registro(s)" + (failed.Count > 0 ? $"; falhas: {failed.Count}" : ""));
        ScanUsb();
    }

    private async void BtnComDb_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireAdmin()) return;
        var (reserved, inUse) = await Task.Run(UsbCleaner.ComStatus);
        var freed = reserved.Except(inUse).ToList();
        if (freed.Count == 0) { UsbResult.Text = "Nenhum nÃºmero COM preso: todos os reservados estÃ£o em uso."; return; }
        var r = ThemedDialog.Show($"Liberar {freed.Count} nÃºmeros COM presos por dispositivos que nÃ£o estÃ£o conectados?\n\n" +
                                $"Liberados: {string.Join(", ", freed.Select(n => $"COM{n}"))}\n" +
                                $"Mantidos (em uso): {(inUse.Count > 0 ? string.Join(", ", inUse.Select(n => $"COM{n}")) : "nenhum")}\n\n" +
                                "A prÃ³xima placa plugada vai receber um nÃºmero baixo (COM3, COM4â€¦). " +
                                "O valor atual fica guardado para \"Desfazer liberaÃ§Ã£o\".",
                                "PURGEX MAKER", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        try
        {
            var old = await Task.Run(UsbCleaner.RebuildComDb);
            Settings.ComDbBackup ??= old; // guarda o original da primeira vez
            Settings.Save();
            ChangeJournal.Record(Settings, "ComDb", "Liberar nÃºmeros COM presos",
                string.Join(", ", freed.Select(n => $"COM{n}")), "ComDbBackup", binaryBackup: old);
            UsbResult.Text = $"Liberados: {string.Join(", ", freed.Select(n => $"COM{n}"))}. Plugue a placa de novo para ela pegar um nÃºmero baixo.";
        }
        catch (Exception ex) { UsbResult.Text = $"Falhou: {ex.Message}"; }
        ScanUsb();
    }

    private void BtnComDbRestore_Click(object sender, RoutedEventArgs e)
    {
        if (Settings.ComDbBackup == null || !RequireAdmin()) return;
        try
        {
            UsbCleaner.RestoreComDb(Settings.ComDbBackup);
            Settings.ComDbBackup = null;
            Settings.Save();
            ChangeJournal.Record(Settings, "ComDb", "Desfazer liberaÃ§Ã£o de COM", "Reservas originais devolvidas");
            UsbResult.Text = "Reservas de nÃºmeros COM restauradas para como estavam.";
        }
        catch (Exception ex) { UsbResult.Text = $"Falhou: {ex.Message}"; }
        ScanUsb();
    }
}
