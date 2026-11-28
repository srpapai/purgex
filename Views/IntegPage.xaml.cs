using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using LibreHardwareMonitor.Hardware;

namespace PurgeX;

/// <summary>Item da lista de dispositivos de iluminação (caixa de seleção + nome).</summary>
public sealed class LightDeviceVm
{
    public LightDevice Device { get; init; } = null!;
    public string Name => Device.Name;
    public string Detail => Device.Detail;
    public bool Selected { get; set; } = true;
}

public sealed class PeriphVm
{
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "";
    public string? SupportUrl { get; init; }
    public Visibility SupportVis => string.IsNullOrWhiteSpace(SupportUrl) ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>
/// Aba PURGEX INTEGRAÇÃO: controle de iluminação e efeitos. Pontes: Corsair iCUE (SDK), OpenRGB (MSI Mystic Light, Gigabyte RGB Fusion,
/// ASUS Aura e outras marcas) e Razer Chroma. Todos os dispositivos aparecem numa lista só e recebem o mesmo efeito.
/// </summary>
public partial class IntegPage : UserControl
{
    public IntegPage() => InitializeComponent();

    /// <summary>Sensores compartilhados com a janela (usados pelos efeitos de temperatura e carga).</summary>
    public SensorMonitor Monitor { get; set; } = null!;

    private CorsairSdk? _cue;
    private CorsairBackend? _corsair;
    private OpenRgbBackend? _orgb;
    private RazerChromaBackend? _razer;
    private readonly Dictionary<string, List<LightDevice>> _devsByBackend = new();
    private List<LightDeviceVm> _lightVms = new();
    private DispatcherTimer? _lightTimer;
    private bool _lightRunning, _lightBusy, _lightInited;
    private string _effect = "static";
    private (byte R, byte G, byte B) _lightColor = (255, 255, 255);
    private readonly Stopwatch _lightClock = Stopwatch.StartNew();
    private readonly Dictionary<string, ((byte, byte, byte)[] Colors, long At)> _lightLast = new();
    private float _smoothValue = float.NaN;
    private int _lastLightError;
    private readonly Dictionary<string, int> _lightErrByDevice = new();
    private readonly Queue<string> _diag = new();

    /// <summary>Linha do painel de diagnóstico da aba (últimas 80 linhas).</summary>
    private void Diag(string line)
    {
        _diag.Enqueue($"{DateTime.Now:HH:mm:ss}  {line}");
        while (_diag.Count > 80) _diag.Dequeue();
        if (LightDiag != null) { LightDiag.Text = string.Join("\n", _diag); LightDiag.ScrollToEnd(); }
    }

    private static readonly (string Name, byte R, byte G, byte B)[] Swatches =
    {
        ("Branco", 255, 255, 255), ("Vermelho", 255, 0, 0), ("Laranja", 255, 110, 0), ("Amarelo", 255, 210, 0),
        ("Verde", 0, 255, 60), ("Ciano", 0, 220, 255), ("Azul", 0, 80, 255), ("Roxo", 150, 0, 255), ("Rosa", 255, 0, 160),
    };

    public void Init()
    {
        if (_lightInited) return;
        _lightInited = true;
        foreach (var (name, r, g, b) in Swatches)
        {
            var btn = new Button
            {
                Width = 30, Height = 30, Margin = new Thickness(0, 0, 8, 8), Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = name, BorderBrush = (Brush)FindResource("LineStrong"), BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b)),
                Tag = (r, g, b),
                Template = SwatchTemplate(),
            };
            AutomationProperties.SetName(btn, name);
            btn.Click += (_, _) => { var (rr, gg, bb) = ((byte, byte, byte))btn.Tag; LightR.Value = rr; LightG.Value = gg; LightB.Value = bb; };
            LightSwatches.Children.Add(btn);
        }
        _lightTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _lightTimer.Tick += LightTick;
        LightColor_Changed(null, null!);
        bool hasOrgb = FindOpenRgb() != null;
        BtnOrgbOpen.Content = hasOrgb ? "ABRIR O OPENRGB" : "BAIXAR O OPENRGB";
        System.Windows.Automation.AutomationProperties.SetName(BtnOrgbOpen, hasOrgb ? "Abrir OpenRGB" : "Baixar OpenRGB");
        _ = ConnectAllAsync(); // primeira abertura da aba: tenta conectar em tudo
        _ = DetectPeripheralsAsync();
    }

    private static ControlTemplate SwatchTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(15));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }

    // ---------------- Conexões ----------------

    private async Task ConnectAllAsync()
    {
        if (_lightBusy) return;
        _lightBusy = true;
        BtnLightConnect.IsEnabled = false;
        try
        {
            await Task.WhenAll(ConnectCorsairAsync(), ConnectOrgbAsync(), ConnectRazerAsync());
            RebuildLightList();
        }
        catch (Exception ex) { Diag("Falha geral: " + ex.Message); }
        finally { _lightBusy = false; BtnLightConnect.IsEnabled = true; }
    }

    private void RebuildLightList()
    {
        var keep = _lightVms.Where(v => !v.Selected).Select(v => v.Device.Key).ToHashSet();
        _lightVms = _devsByBackend.Values.SelectMany(x => x)
            .Select(d => new LightDeviceVm { Device = d, Selected = !keep.Contains(d.Key) }).ToList();
        LightDevices.ItemsSource = _lightVms;
        LightDevicesHint.Text = _lightVms.Count == 0
            ? "Nenhum dispositivo encontrado ainda. Conecte pelo menos uma integração acima."
            : $"{_lightVms.Count} dispositivo(s), {_lightVms.Sum(v => v.Device.LedCount)} LEDs no total. Desmarque o que não quer controlar.";
    }

    private async Task ConnectCorsairAsync()
    {
        try
        {
            if (_cue == null)
            {
                _cue = new CorsairSdk();
                _corsair = new CorsairBackend(_cue);
                _cue.StateChanged += s => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (s != 6 && _lightRunning) { StopLighting(false); LightStatus.Text = "O iCUE desconectou (" + CorsairSdk.StateText(s) + "). Clique em CONECTAR TUDO."; }
                }));
            }
            _devsByBackend.Remove(_corsair!.Name);
            string? dllProblem = _cue.LoadDll();
            BtnLightSdk.Visibility = dllProblem != null ? Visibility.Visible : Visibility.Collapsed;
            if (dllProblem != null)
            {
                LightStatus.Text = "O SDK da Corsair (iCUESDK.x64_2019.dll) ainda não está instalado. Clique em BAIXAR O SDK DA CORSAIR: "
                                   + "o programa baixa só essa DLL do repositório oficial da Corsair e a instala para você.";
                return;
            }

            if (_cue.State != 6)
            {
                LightStatus.Text = "Conectando ao iCUE…";
                var tcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
                void OnState(int s) { if (s == 6 || s == 3 || s == 4) tcs.TrySetResult(s); }
                _cue.StateChanged += OnState;
                int err = _cue.Connect();
                if (err != 0 || _cue.State == 6) tcs.TrySetResult(_cue.State);
                await Task.WhenAny(tcs.Task, Task.Delay(6000));
                _cue.StateChanged -= OnState;
                if (_cue.State != 6)
                {
                    LightStatus.Text = "Não consegui conectar ao iCUE (" + (err != 0 ? CorsairSdk.ErrorText(err) : CorsairSdk.StateText(_cue.State)) + "). " +
                        "Abra o iCUE, vá em Configurações e ative o SDK (Enable SDK). Se o iCUE estiver em outra conta do Windows ou com permissão maior que a do PurgeX, a conexão também falha.";
                    return;
                }
            }

            string? prob = null;
            var devs = await Task.Run(() => _cue.ReadDevices(out prob));
            if (prob != null) { LightStatus.Text = prob; return; }
            _devsByBackend[_corsair.Name] = _corsair.Wrap(devs);

            Diag($"iCUE \u00B7 DLL: {_cue.LoadedFrom} \u00B7 sessão: {CorsairSdk.StateText(_cue.State)} \u00B7 {devs.Count} dispositivo(s)");
            foreach (var d in devs)
            {
                string idShort = d.Id.Length > 14 ? d.Id[..14] + "…" : d.Id;
                string first = d.LedCount > 0 ? $"LED[0]=#{d.LedIds[0]} x={d.LedX[0]:0.00}" : "sem LEDs lidos";
                first += " \u00B7 " + d.LedReadInfo;
                Diag($"  {d.TypeName} \"{d.Model}\" id={idShort} leds(ficha)={d.InfoLedCount} leds(posições)={d.LedCount} canais={d.ChannelCount} {first}");
            }
            LightStatus.Text = devs.Count == 0
                ? "Conectado ao iCUE, mas nenhum dispositivo foi listado. Confira se o iCUE LINK System Hub aparece no iCUE."
                : $"Conectado ao iCUE \u00B7 {devs.Count} dispositivo(s), {devs.Sum(d => d.LedCount)} LEDs.";
        }
        catch (Exception ex) { LightStatus.Text = "Não foi possível conectar à iluminação. (" + ex.Message + ")"; }
    }

    private async Task ConnectOrgbAsync()
    {
        try
        {
            _orgb ??= new OpenRgbBackend();
            _devsByBackend.Remove(_orgb.Name);
            var (devs, status) = await Task.Run(() => _orgb.Connect("127.0.0.1", 6742));
            if (devs.Count > 0)
            {
                _devsByBackend[_orgb.Name] = devs;
                OrgbStatus.Text = "OpenRGB: " + status;
            }
            else
            {
                OrgbStatus.Text = "OpenRGB: " + status + " Ele cobre MSI Mystic Light, Gigabyte RGB Fusion, ASUS Aura e outras marcas: abra o OpenRGB e ligue o servidor " +
                                  "(aba SDK Server › Start Server), ou use o botão ao lado. Feche antes o MSI Center, o Armoury Crate e o RGB Fusion, que disputam os mesmos controladores.";
            }
            Diag("OpenRGB \u00B7 " + status);
            foreach (var d in devs) Diag($"  {d.Name} \u00B7 {d.Detail}");
        }
        catch (Exception ex) { OrgbStatus.Text = "OpenRGB: falhou: " + ex.Message; }
    }

    private async Task ConnectRazerAsync()
    {
        try
        {
            _razer ??= new RazerChromaBackend();
            _razer.EndSession();
            _devsByBackend.Remove(_razer.Name);
            var (devs, status) = await _razer.ConnectAsync();
            if (devs.Count > 0) _devsByBackend[_razer.Name] = devs;
            RazerStatus.Text = "Razer Chroma: " + status;
            Diag("Razer Chroma \u00B7 " + status);
        }
        catch (Exception ex) { RazerStatus.Text = "Razer Chroma: falhou: " + ex.Message; }
    }

    private async void BtnLightConnect_Click(object sender, RoutedEventArgs e)
    {
        if (_lightRunning) StopLighting(true);
        await ConnectAllAsync();
    }

    private static string? FindOpenRgb()
    {
        try
        {
            var dirs = new List<string>
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "OpenRGB"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "OpenRGB"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "OpenRGB"),
            };
            foreach (var baseDir in new[] { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\Downloads",
                                            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) })
            {
                if (!Directory.Exists(baseDir)) continue;
                foreach (var sub in Directory.GetDirectories(baseDir, "OpenRGB*"))
                {
                    dirs.Add(sub);
                    dirs.AddRange(Directory.GetDirectories(sub));
                }
            }
            foreach (var d in dirs)
            {
                string exe = Path.Combine(d, "OpenRGB.exe");
                if (File.Exists(exe)) return exe;
            }
        }
        catch { }
        return null;
    }

    private async void BtnOrgbOpen_Click(object sender, RoutedEventArgs e)
    {
        if (!BtnOrgbOpen.IsEnabled) return;
        BtnOrgbOpen.IsEnabled = false;
        try
        {
            string? exe = await Task.Run(FindOpenRgb);
            if (exe == null)
            {
                try { Process.Start(new ProcessStartInfo("https://openrgb.org/") { UseShellExecute = true }); } catch { }
                OrgbStatus.Text = "OpenRGB: abri o site openrgb.org no navegador. Baixe, descompacte e volte aqui para conectar.";
                BtnOrgbOpen.Content = "BAIXAR O OPENRGB";
                System.Windows.Automation.AutomationProperties.SetName(BtnOrgbOpen, "Baixar OpenRGB");
                return;
            }
            Process.Start(new ProcessStartInfo(exe, "--server --startminimized") { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! });
            OrgbStatus.Text = "OpenRGB: abrindo o servidor...";
            await Task.Delay(4000);
            await ConnectAllAsync();
        }
        catch (Exception ex) { OrgbStatus.Text = "Não foi possível abrir o OpenRGB. (" + ex.Message + ")"; }
        finally
        {
            bool hasOrgb = FindOpenRgb() != null;
            BtnOrgbOpen.Content = hasOrgb ? "ABRIR O OPENRGB" : "BAIXAR O OPENRGB";
            System.Windows.Automation.AutomationProperties.SetName(BtnOrgbOpen, hasOrgb ? "Abrir OpenRGB" : "Baixar OpenRGB");
            BtnOrgbOpen.IsEnabled = true;
        }
    }

    private async void BtnLightSdk_Click(object sender, RoutedEventArgs e)
    {
        if (_lightBusy) return;
        var ok = ThemedDialog.Show(Window.GetWindow(this),
            "O PURGEX vai baixar o SDK oficial da Corsair (github.com/CorsairOfficial/cue-sdk), extrair somente o arquivo " +
            "iCUESDK.x64_2019.dll para a pasta\n" + CorsairSdkInstaller.TargetPath + "\ne conferir a assinatura digital dele.\n\nContinuar?",
            "PURGEX \u00B7 SDK da Corsair", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ok != MessageBoxResult.Yes) return;

        _lightBusy = true;
        BtnLightSdk.IsEnabled = false;
        BtnLightConnect.IsEnabled = false;
        try
        {
            string msg = await CorsairSdkInstaller.InstallAsync(t => Dispatcher.BeginInvoke(new Action(() => LightStatus.Text = t)));
            LightStatus.Text = msg;
            BtnLightSdk.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex) { LightStatus.Text = "Não foi possível instalar o SDK: " + ex.Message; return; }
        finally
        {
            _lightBusy = false;
            BtnLightSdk.IsEnabled = true;
            BtnLightConnect.IsEnabled = true;
        }
        await ConnectAllAsync();
    }

    // ---------------- Controle ----------------

    private void BtnLightRun_Click(object sender, RoutedEventArgs e)
    {
        if (_lightRunning) { StopLighting(true); return; }
        var sel = _lightVms.Where(v => v.Selected && v.Device.LedCount > 0).ToList();
        if (sel.Count == 0) { LightRunHint.Text = "Conecte e marque pelo menos um dispositivo com LEDs."; return; }
        LightRunHint.Text = "";

        var problems = new List<string>();
        bool exclusive = LightExclusive.IsChecked == true;
        if (_cue != null && _cue.State == 6 && sel.Any(v => v.Device.Backend == _corsair))
        {
            int pr = _cue.SetLayerPriority(255);
            Diag($"iCUE \u00B7 prioridade da camada 255: {(pr == -1 ? "função ausente nesta versão do SDK" : CorsairSdk.ErrorText(pr))} \u00B7 modo {(exclusive ? "exclusivo" : "compartilhado")}");
        }
        _lightErrByDevice.Clear();
        foreach (var v in sel)
        {
            int err = v.Device.Backend.Acquire(v.Device, exclusive);
            Diag($"Pedido de controle de \"{v.Name}\" ({v.Device.Backend.Name}): {v.Device.Backend.ErrorText(err)}");
            if (err != 0) problems.Add($"{v.Name}: {v.Device.Backend.ErrorText(err)}");
        }
        _lightLast.Clear();
        _smoothValue = float.NaN;
        _lightRunning = true;
        BtnLightRun.Content = "DEVOLVER AO ORIGINAL";
        System.Windows.Automation.AutomationProperties.SetName(BtnLightRun, "Devolver controle de iluminação ao original");
        LightRunHint.Text = problems.Count == 0
            ? $"Controlando {sel.Count} dispositivo(s)."
            : "Controle ativo, mas com avisos: " + string.Join("; ", problems);
        _lightTimer!.Start();
    }

    private void StopLighting(bool release)
    {
        _lightTimer?.Stop();
        _lightRunning = false;
        BtnLightRun.Content = "ATIVAR CONTROLE";
        System.Windows.Automation.AutomationProperties.SetName(BtnLightRun, "Ativar controle de iluminação");
        LightLive.Text = "";
        if (!release) return;
        var backends = new HashSet<ILightBackend>();
        foreach (var v in _lightVms.Where(v => v.Selected))
        {
            try { v.Device.Backend.Release(v.Device); backends.Add(v.Device.Backend); } catch { }
        }
        foreach (var b in backends) { try { b.EndSession(); } catch { } }
        LightRunHint.Text = "Controle devolvido: iCUE, OpenRGB e Synapse podem reassumir as luzes.";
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
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { PeriphHint.Text = "Não foi possível abrir o link de suporte. Tente novamente."; }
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
            Dispatcher.Invoke(() => PeriphHint.Text = "Não foi possível detectar periféricos agora. (" + ex.Message + ")");
        }
    }

    public void Shutdown()
    {
        try { StopLighting(true); } catch { }
        try { _cue?.Dispose(); } catch { }
        try { _orgb?.Shutdown(); } catch { }
        try { _razer?.Shutdown(); } catch { }
    }

    private void LightFx_Checked(object sender, RoutedEventArgs e)
    {
        if (LightLive == null) return;
        _effect = (string)((FrameworkElement)sender).Tag;
        _smoothValue = float.NaN;
        _lightLast.Clear();
    }

    private void LightColor_Changed(object? sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (LightLive == null) return;
        _lightColor = ((byte)LightR.Value, (byte)LightG.Value, (byte)LightB.Value);
        LightPreview.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(_lightColor.R, _lightColor.G, _lightColor.B));
        LightBrightText.Text = $"{LightBright.Value:0}%";
        LightSpeedText.Text = $"{LightSpeed.Value:0}";
        _lightLast.Clear();
    }

    // ---------------- Efeitos ----------------

    private static (byte, byte, byte) Hsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        (double r, double g, double b) = h switch
        {
            < 60 => (c, x, 0.0), < 120 => (x, c, 0.0), < 180 => (0.0, c, x),
            < 240 => (0.0, x, c), < 300 => (x, 0.0, c), _ => (c, 0.0, x)
        };
        return ((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    private float? GpuTemperature()
    {
        var r = Monitor.Rows.Where(x => (x.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
                                         && x.Type == SensorType.Temperature && x.RawValue is > 0).ToList();
        return (r.FirstOrDefault(x => x.Name.Contains("Core")) ?? r.FirstOrDefault())?.RawValue;
    }

    /// <summary>Valor ao vivo que dirige o efeito (temperatura ou carga), já suavizado. Null se o sensor não responde.</summary>
    private float? LiveValue()
    {
        float? raw = _effect switch
        {
            "cpu" => Monitor.CpuTemperature,
            "gpu" => GpuTemperature(),
            "load" => Monitor.CpuLoad,
            _ => null
        };
        if (raw == null) return null;
        _smoothValue = float.IsNaN(_smoothValue) ? raw.Value : _smoothValue + (raw.Value - _smoothValue) * 0.08f;
        return _smoothValue;
    }

    private void LightTick(object? sender, EventArgs e)
    {
        double t = _lightClock.Elapsed.TotalSeconds;
        double bright = LightBright.Value / 100.0;
        double speed = LightSpeed.Value;
        var (cr, cg, cb) = _lightColor;

        (byte, byte, byte)? live = null;
        if (_effect is "cpu" or "gpu" or "load")
        {
            float? v = LiveValue();
            if (v == null) { LightLive.Text = "Sensor indisponível."; live = (0, 0, 40); }
            else
            {
                double hue;
                if (_effect == "load") { hue = 120 * (1 - Math.Clamp(v.Value / 100.0, 0, 1)); LightLive.Text = $"CPU {v:0}% de carga"; }
                else { hue = 240 * (1 - Math.Clamp((v.Value - 35) / 50.0, 0, 1)); LightLive.Text = $"{(_effect == "cpu" ? "CPU" : "GPU")} {v:0} °C"; }
                live = Hsv(hue, 1, 1);
            }
        }
        else LightLive.Text = "";

        long now = Environment.TickCount64;
        foreach (var vm in _lightVms)
        {
            if (!vm.Selected || vm.Device.LedCount == 0) continue;
            var d = vm.Device;
            if (d.Backend == _corsair && (_cue == null || _cue.State != 6)) continue;

            bool have = _lightLast.TryGetValue(d.Key, out var last);
            if (have && now - last.At < d.Backend.MinIntervalMs) continue;

            var cols = new (byte, byte, byte)[d.LedCount];
            for (int i = 0; i < cols.Length; i++)
            {
                (byte R, byte G, byte B) c;
                switch (_effect)
                {
                    case "breath":
                        double k = 0.5 - 0.5 * Math.Cos(2 * Math.PI * (0.1 * speed) * t);
                        k = 0.04 + 0.96 * k;
                        c = ((byte)(cr * k), (byte)(cg * k), (byte)(cb * k));
                        break;
                    case "rainbow":
                        c = Hsv(d.LedX[i] * 360 + t * speed * 36, 1, 1);
                        break;
                    case "cpu": case "gpu": case "load":
                        c = live ?? (0, 0, 0);
                        break;
                    case "off":
                        c = (0, 0, 0);
                        break;
                    default:
                        c = (cr, cg, cb);
                        break;
                }
                cols[i] = ((byte)(c.R * bright), (byte)(c.G * bright), (byte)(c.B * bright));
            }

            // só reenvia se mudou (ou a cada 2 s, para o fabricante não retomar as luzes)
            if (have && now - last.At < 2000 && last.Colors.AsSpan().SequenceEqual(cols)) continue;
            int err = d.Backend.Send(d, cols);
            _lightLast[d.Key] = (cols, now);
            if (!_lightErrByDevice.TryGetValue(d.Key, out int prevErr) || prevErr != err)
            {
                _lightErrByDevice[d.Key] = err;
                Diag($"Cores enviadas a \"{vm.Name}\" ({d.Backend.Name}, {cols.Length} LEDs, primeiro = {cols[0].Item1},{cols[0].Item2},{cols[0].Item3}): {d.Backend.ErrorText(err)}");
            }
            if (err != 0 && err != _lastLightError) LightRunHint.Text = $"{vm.Name}: {d.Backend.ErrorText(err)}";
            _lastLightError = err;
        }
    }
}
