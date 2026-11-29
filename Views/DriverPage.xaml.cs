using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Aba PURGEX DRIVER: inventário, NVIDIA/AMD, placa-mãe, Windows Update e backup.</summary>
public partial class DriverPage : UserControl
{
    private bool _init, _busy;
    private List<GpuDriverStatus> _gpus = new();
    private BoardInfo _board = new();
    private List<WuDriver> _wu = new();
    private CancellationTokenSource? _cts;

    public DriverPage() => InitializeComponent();

    /// <summary>Atalho para a aba de reparos; a execução continua com confirmação em Corrigir erros.</summary>
    public Action OpenRepairDevices { get; set; } = () => { };

    public void Init()
    {
        if (_init) return;
        _init = true;
        _ = ScanAsync();
        _ = DetectPeripheralsAsync();
    }

    private Window? Owner => Window.GetWindow(this);

    private void SetStatus(string text, double? frac = null)
    {
        DrvStatus.Text = text;
        if (frac.HasValue) DrvProgress.ScaleX = Math.Clamp(frac.Value, 0, 1);
    }

    private void Busy(bool busy)
    {
        _busy = busy;
        BtnDrvScan.IsEnabled = !busy;
        BtnDrvBackup.IsEnabled = !busy;
        BtnDrvWuSearch.IsEnabled = !busy;
        BtnDrvInstall.IsEnabled = !busy && _gpus.Any(g => g.CanAutoInstall);
        BtnDrvWuInstall.IsEnabled = !busy && _wu.Count > 0;
    }

    private void BtnDrvScan_Click(object sender, RoutedEventArgs e) => _ = ScanAsync();

    private void BtnDrvFixDevices_Click(object sender, RoutedEventArgs e) => OpenRepairDevices();

    private async Task ScanAsync()
    {
        if (_busy) return;
        Busy(true);
        _cts = new CancellationTokenSource();
        try
        {
            await Task.Run(DriverManager.PruneDownloads);
            SetStatus("Lendo drivers instalados…", 0.1);
            var inv = await Task.Run(DriverManager.Inventory);
            DrvList.ItemsSource = inv;
            DrvCountText.Text = inv.Count > 0 ? $"{inv.Count} drivers" : "";
            NoDrvText.Visibility = inv.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            NoDrvText.Text = inv.Count == 0 ? "Nenhum driver instalado encontrado." : "";

            SetStatus("Lendo placa de vídeo e placa-mãe…", 0.3);
            _gpus = await Task.Run(DriverManager.ReadGpus);
            _board = await Task.Run(DriverManager.ReadBoard);
            ShowBoard();

            bool studio = DrvStudio.IsChecked == true;
            int i = 0;
            foreach (var g in _gpus)
            {
                SetStatus($"Consultando {g.Vendor.ToUpperInvariant()} para {g.GpuName}…", 0.4 + 0.5 * i / Math.Max(1, _gpus.Count));
                if (g.Vendor == "NVIDIA") await DriverManager.CheckNvidiaAsync(g, studio, _cts.Token);
                else if (g.Vendor == "AMD") await DriverManager.CheckAmdAsync(g, _cts.Token);
                else if (g.Vendor == "Intel") g.Message = $"{g.Vendor}: use a página oficial para ver a versão mais recente (instalado: {g.Installed}).";
                else g.Message = "Fabricante não reconhecido.";
                i++;
            }
            DrvGpus.ItemsSource = null;
            DrvGpus.ItemsSource = _gpus;
            NoGpuText.Visibility = _gpus.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            NoGpuText.Text = _gpus.Count == 0 ? "Nenhuma placa de vídeo detectada." : "";
            SetStatus($"Verificação concluída às {DateTime.Now:HH:mm:ss}.", 1);
        }
        catch (Exception ex) { SetStatus("Não foi possível buscar drivers. (" + ex.Message + ")", 0); }
        finally { Busy(false); }
    }

    private void ShowBoard()
    {
        var b = _board;
        DrvBoard.Text = $"{b.Maker} {b.Model}\nBIOS: {(b.Bios.Length > 0 ? b.Bios : "—")}" +
                        (b.Brand.Length > 0 ? $"\nFabricante reconhecido: {b.Brand}" : "\nFabricante não reconhecido");
        BtnDrvBoardPage.IsEnabled = b.SupportUrl.Length > 0;
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private void BtnDrvGpuPage_Click(object sender, RoutedEventArgs e)
    {
        var g = _gpus.FirstOrDefault(x => x.OfficialPage.Length > 0 && x.Vendor != "Intel") ?? _gpus.FirstOrDefault(x => x.OfficialPage.Length > 0);
        OpenUrl(g?.OfficialPage ?? "https://www.nvidia.com/Download/index.aspx");
    }

    private void BtnDrvBoardPage_Click(object sender, RoutedEventArgs e) => OpenUrl(_board.SupportUrl);

    private async void BtnDrvInstall_Click(object sender, RoutedEventArgs e)
    {
        var g = _gpus.FirstOrDefault(x => x.CanAutoInstall);
        if (g == null || _busy) return;
        string msg = g.Vendor == "AMD"
            ? $"Baixar e abrir o instalador AMD Software {g.Latest}?\nO arquivo vem do servidor oficial da AMD."
            : g.UpdateAvailable
            ? $"Instalar o driver NVIDIA {g.Latest} ({g.SizeText})?\nO instalador oficial será baixado e aberto."
            : $"Você já está com a versão {g.Installed}. Baixar e abrir o instalador {g.Latest} mesmo assim (reinstalação)?";
        if (ThemedDialog.Show(Owner, msg, "PURGEX DRIVER", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        Busy(true);
        _cts = new CancellationTokenSource();
        try
        {
            string r = await DriverManager.DownloadAndLaunchAsync(g, (t, f) => Dispatcher.BeginInvoke(new Action(() => SetStatus(t, f))), _cts.Token);
            SetStatus(r, 1);
        }
        catch (Exception ex) { SetStatus("Não foi possível baixar/abrir o instalador. (" + ex.Message + ")", 0); }
        finally { Busy(false); }
    }

    private async void BtnDrvWuSearch_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        Busy(true);
        SetStatus("Procurando drivers no Windows Update (pode levar 1 minuto)…", 0.3);
        try
        {
            _wu = await DriverManager.SearchWindowsUpdateAsync();
            DrvWuList.Text = _wu.Count == 0
                ? "Nenhum driver novo no Windows Update."
                : string.Join("\n", _wu.Select(w => "• " + w.Title + (w.SizeBytes > 0 ? $" ({w.SizeBytes / 1048576.0:F0} MB)" : "")));
            SetStatus($"{_wu.Count} driver(s) encontrados.", 1);
        }
        catch (Exception ex) { DrvWuList.Text = "Não foi possível procurar drivers. (" + ex.Message + ")"; SetStatus("Não foi possível procurar drivers no Windows Update. (" + ex.Message + ")", 0); }
        finally { Busy(false); }
    }

    private async void BtnDrvWuInstall_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _wu.Count == 0) return;
        string nomesWu = string.Join(", ", _wu.Take(10).Select(w => w.Title)) + (_wu.Count > 10 ? ", ..." : "");
        if (ThemedDialog.Show(Owner, $"Instalar {_wu.Count} driver(s) do Windows Update?{Environment.NewLine}{Environment.NewLine}{nomesWu}{Environment.NewLine}Pode ser preciso reiniciar.", "PURGEX DRIVER",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        Busy(true);
        try
        {
            string r = await DriverManager.InstallWindowsUpdateAsync(_wu, t => Dispatcher.BeginInvoke(new Action(() => SetStatus(t, 0.5))));
            SetStatus(r, 1);
            _wu = new();
            DrvWuList.Text = r;
        }
        catch (Exception ex) { SetStatus("Não foi possível instalar os drivers do Windows Update. (" + ex.Message + ")", 0); }
        finally { Busy(false); }
    }

    private async void BtnDrvBackup_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        Busy(true);
        _cts = new CancellationTokenSource();
        try
        {
            string r = await DriverManager.BackupAsync(t => Dispatcher.BeginInvoke(new Action(() => SetStatus(t, 0.5))), _cts.Token);
            SetStatus(r, 1);
        }
        catch (Exception ex) { SetStatus("Não foi possível fazer o backup dos drivers. (" + ex.Message + ")", 0); }
        finally { Busy(false); }
    }

    private static string? GuessSupportUrl(string name)
    {
        string n = name.ToLowerInvariant();
        if (n.Contains("logitech")) return "https://support.logi.com/";
        if (n.Contains("razer")) return "https://support.razer.com/";
        if (n.Contains("corsair")) return "https://help.corsair.com/";
        if (n.Contains("steelseries")) return "https://support.steelseries.com/";
        if (n.Contains("hyperx")) return "https://support.hyperx.com/";
        if (n.Contains("asus") || n.Contains("rog")) return "https://www.asus.com/support/";
        if (n.Contains("msi")) return "https://www.msi.com/support";
        if (n.Contains("gigabyte") || n.Contains("aorus")) return "https://www.gigabyte.com/Support";
        if (n.Contains("sony") || n.Contains("dualshock") || n.Contains("dualsense") || n.Contains("playstation")) return "https://www.playstation.com/support/";
        if (n.Contains("xbox") || n.Contains("microsoft")) return "https://support.xbox.com/";
        return null;
    }

    private void PeriphSupport_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string url && !string.IsNullOrWhiteSpace(url))
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }
    }

    private async Task DetectPeripheralsAsync()
    {
        try
        {
            var list = new List<PeriphVm>();
            async Task AddSelector(string selector, string kind)
            {
                var devs = await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(selector);
                foreach (var d in devs)
                {
                    string name = d.Name?.Trim() ?? "";
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    list.Add(new PeriphVm { Name = name, Kind = kind, SupportUrl = GuessSupportUrl(name) });
                }
            }
            await AddSelector("{378DE44C-56EF-11D1-BC8C-00A0C91405DD}", "Mouse");
            await AddSelector("{884b96c3-56ef-11d1-bc8c-00a0c91405dd}", "Teclado");
            try
            {
                string render = Windows.Media.Devices.MediaDevice.GetAudioRenderSelector();
                string capture = Windows.Media.Devices.MediaDevice.GetAudioCaptureSelector();
                await AddSelector(render, "Áudio / Headset");
                await AddSelector(capture, "Microfone");
            }
            catch { }
            try
            {
                string gp = Windows.Devices.HumanInterfaceDevice.HidDevice.GetDeviceSelector(0x01, 0x05);
                string js = Windows.Devices.HumanInterfaceDevice.HidDevice.GetDeviceSelector(0x01, 0x04);
                await AddSelector(gp, "Controle / Gamepad");
                await AddSelector(js, "Controle / Joystick");
            }
            catch { }

            var unique = list
                .GroupBy(x => x.Kind + "|" + x.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(x => x.Kind).ThenBy(x => x.Name)
                .ToList();

            Dispatcher.Invoke(() =>
            {
                PeriphList.ItemsSource = unique;
                PeriphHint.Text = unique.Count == 0
                    ? "Nenhum periférico detectado automaticamente. Conecte um mouse, teclado, headset ou controle."
                    : $"{unique.Count} periférico(s) detectado(s) automaticamente.";
            });
        }
        catch (Exception ex)
        {
            Dispatcher.Invoke(() => PeriphHint.Text = "Não foi possível detectar periféricos: " + ex.Message);
        }
    }
}
