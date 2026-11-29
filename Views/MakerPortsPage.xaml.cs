using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Aba PURGEX MAKER \u00B7 Portas COM: registros fantasmas e reservas de número COM.</summary>
public partial class MakerPortsPage : UserControl
{
    private List<UsbDevice> _usb = new();
    private bool _scanning;

    public MakerPortsPage() => InitializeComponent();

    /// <summary>Configurações compartilhadas (backup da COMDB e diário de alterações).</summary>
    public AppSettings Settings { get; set; } = null!;

    /// <summary>Permissão de administrador, fornecida pela janela; evita referência de volta ao MainWindow.</summary>
    public Func<bool> RequireAdmin { get; set; } = () => false;

    /// <summary>Leitura padrão na abertura da aba.</summary>
    public void Init() => Reload();

    /// <summary>Relê USB, números COM e o estado do botão de desfazer.</summary>
    public void Reload() => ScanUsb();

    private void ScanUsb() => _ = ScanUsbAsync();

    private async Task ScanUsbAsync()
    {
        if (_scanning) return;
        _scanning = true;
        if (BtnUsbScan != null) BtnUsbScan.IsEnabled = false;
        if (UsbStatus != null) UsbStatus.Text = "Verificando dispositivos e portas COM...";
        try
        {
            _usb = await Task.Run(UsbCleaner.List);
        }
        catch (Exception ex)
        {
            if (UsbStatus != null) UsbStatus.Text = "Não foi possível carregar os dispositivos. Tente novamente.";
            UsbResult.Text = "Detalhe: " + ex.Message;
            if (BtnUsbScan != null) BtnUsbScan.IsEnabled = true;
            _scanning = false;
            return;
        }

        static bool Relevant(UsbDevice d) => d.Port != null || d.Maker != null;
        var connected = _usb.Where(d => d.Present && Relevant(d)).ToList();
        UsbConnected.Text = connected.Count == 0 ? "Nenhuma placa ou porta serial conectada."
                          : string.Join("\n", connected.Select(d => $"{d.Port ?? "—"} \u00B7 {d.Name}"));

        var shown = _usb.Where(d => !d.Present && (UsbShowAll.IsChecked == true || Relevant(d))).ToList();
        UsbList.ItemsSource = shown;
        int ghosts = _usb.Count(d => !d.Present);
        UsbSummary.Text = shown.Count == 0
            ? "Nenhum registro antigo encontrado."
            : $"{shown.Count} registros antigos na lista ({ghosts} dispositivos ausentes no total).";
        if (NoUsbText != null) NoUsbText.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        int reservedCount = 0;
        try
        {
            var (reserved, inUse) = await Task.Run(UsbCleaner.ComStatus);
            reservedCount = reserved.Count;
            string R(IEnumerable<int> l) => l.Any() ? string.Join(", ", l.Select(n => $"COM{n}")) : "nenhum";
            UsbComDb.Text = $"{reserved.Count} reservados: {R(reserved)}\nEm uso agora: {R(inUse)}";
        }
        catch (Exception ex) { UsbComDb.Text = "Não foi possível ler os números COM. (" + ex.Message + ")"; }
        BtnComDbRestore.IsEnabled = Settings.ComDbBackup != null;
        if (UsbStatus != null)
            UsbStatus.Text = $"{connected.Count} conectado(s) · {ghosts} ausente(s) · {reservedCount} COM reservado(s)";
        if (BtnUsbScan != null) BtnUsbScan.IsEnabled = true;
        _scanning = false;
    }

    private void BtnUsbScan_Click(object sender, RoutedEventArgs e) => ScanUsb();

    private void UsbShowAll_Changed(object sender, RoutedEventArgs e) { if (UsbList != null) ScanUsb(); }

    private async void BtnUsbRemove_Click(object sender, RoutedEventArgs e)
    {
        var sel = _usb.Where(d => d.Selected && !d.Present).ToList();
        if (sel.Count == 0) { UsbResult.Text = "Nenhum registro selecionado."; return; }
        if (!RequireAdmin()) return;
        string names = string.Join("\n", sel.Take(12).Select(d => $"  • {d.Name}{(d.Port != null ? "" : $" ({d.Class})")}"))
                       + (sel.Count > 12 ? $"\n  … e mais {sel.Count - 12}" : "");
        var r = ThemedDialog.Show($"Remover {sel.Count} registros de dispositivos que não estão conectados?\n\n{names}\n\n" +
                                "Se plugar algum deles de novo, o Windows reinstala automaticamente.",
                                "PURGEX MAKER", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;

        BtnUsbRemove.IsEnabled = false;
        UsbResult.Text = "Removendo…";
        var (removed, failed) = await Task.Run(() => UsbCleaner.Remove(sel.Select(d => d.InstanceId)));
        BtnUsbRemove.IsEnabled = true;
        UsbResult.Text = $"{removed} registros removidos." +
                         (failed.Count > 0 ? $" Não removidos: {string.Join("; ", failed.Take(5))}" : "") +
                         " Para liberar os números COM que eles prendiam, use \"Liberar números COM presos\".";
        ChangeJournal.Record(Settings, "Usb", "Remover dispositivos fantasmas",
            $"{removed} registro(s)" + (failed.Count > 0 ? $"; falhas: {failed.Count}" : ""));
        ScanUsb();
    }

    private async void BtnComDb_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireAdmin()) return;
        if (BtnComDb != null) BtnComDb.IsEnabled = false;
        try
        {
            var (reserved, inUse) = await Task.Run(UsbCleaner.ComStatus);
            var freed = reserved.Except(inUse).ToList();
            if (freed.Count == 0) { UsbResult.Text = "Nenhum número COM preso: todos os reservados estão em uso."; return; }
            var r = ThemedDialog.Show($"Liberar {freed.Count} números COM presos por dispositivos que não estão conectados?\n\n" +
                                    $"Liberados: {string.Join(", ", freed.Select(n => $"COM{n}"))}\n" +
                                    $"Mantidos (em uso): {(inUse.Count > 0 ? string.Join(", ", inUse.Select(n => $"COM{n}")) : "nenhum")}\n\n" +
                                    "A próxima placa plugada vai receber um número baixo (COM3, COM4…). " +
                                    "O valor atual fica guardado para \"Desfazer liberação\".",
                                    "PURGEX MAKER", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
            var old = await Task.Run(UsbCleaner.RebuildComDb);
            Settings.ComDbBackup ??= old; // guarda o original da primeira vez
            Settings.Save();
            ChangeJournal.Record(Settings, "ComDb", "Liberar números COM presos",
                string.Join(", ", freed.Select(n => $"COM{n}")), "ComDbBackup", binaryBackup: old);
            UsbResult.Text = $"Liberados: {string.Join(", ", freed.Select(n => $"COM{n}"))}. Plugue a placa de novo para ela pegar um número baixo.";
        }
        catch (Exception ex) { UsbResult.Text = "Não foi possível liberar os números COM. (" + ex.Message + ")"; }
        finally { if (BtnComDb != null) BtnComDb.IsEnabled = true; }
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
            ChangeJournal.Record(Settings, "ComDb", "Desfazer liberação de COM", "Reservas originais devolvidas");
            UsbResult.Text = "Reservas de números COM restauradas para como estavam.";
        }
        catch (Exception ex) { UsbResult.Text = "Não foi possível desfazer a liberação. (" + ex.Message + ")"; }
        ScanUsb();
    }
}
