using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
namespace PurgeX;

public partial class StressPage : System.Windows.Controls.UserControl
{
    public StressPage() => InitializeComponent();

    public PerfRuntime Runtime { get; set; } = null!;

    private StressTester _stress => Runtime.Stress;

    private readonly List<double> _tempHistory = new();
    private readonly List<double> _gpuTempHistory = new();
    private const int HistoryLength = 300;
    private DateTime _stressStart;
    private TimeSpan _stressDuration;
    private double _tempLimit = 90;
    private double _gpuTempLimit = 85;
    private float _stressMaxTemp;
    private float _gpuMaxTemp;

    private Brush Fg => (Brush)FindResource("Fg");
    private Brush Muted => (Brush)FindResource("Muted");

    public void Shutdown()
    {
        _stress.Stop();
        Runtime.Burn.Stop();
    }
// ---------------- Stress test ----------------

    private void BtnStress_Click(object sender, RoutedEventArgs e)
    {
        if (Runtime.TestRunning) StopStress("Parado pelo usuário");
        else StartStress();
    }

    private void ChkRam_Click(object sender, RoutedEventArgs e)
    {
        if (RamFractionPanel != null) RamFractionPanel.IsEnabled = ChkRam.IsChecked == true;
    }

    private void ChkGpu_Click(object sender, RoutedEventArgs e)
    {
        if (GpuOptions != null) GpuOptions.IsEnabled = GpuTempLimit.IsEnabled = ChkGpu.IsChecked == true;
        if (IsVisible) DrawChart(); // mostra/oculta a linha de limite da GPU
    }

    private static string? CheckedTag(Panel panel)
        => panel.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string;

    /// <summary>Dica de validação inválida: destaca em Warn até o próximo início de teste.</summary>
    private void ValidationError(string message)
    {
        StressHint.Text = message;
        StressHint.SetResourceReference(TextBlock.ForegroundProperty, "Warn");
    }

    private void StartStress()
    {
        StressHint.Text = "";
        StressHint.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        bool cpu = ChkCpu.IsChecked == true, ram = ChkRam.IsChecked == true, gpu = ChkGpu.IsChecked == true;
        if (!cpu && !ram && !gpu) { ValidationError("Ative CPU, RAM ou GPU."); return; }

        if (!double.TryParse(TempLimit.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out _tempLimit)
            || _tempLimit < 40 || _tempLimit > 110)
        {
            ValidationError("Limite da CPU deve estar entre 40 e 110 °C.");
            return;
        }
        if (gpu && (!double.TryParse(GpuTempLimit.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out _gpuTempLimit)
                    || _gpuTempLimit < 40 || _gpuTempLimit > 100))
        {
            ValidationError("Limite da GPU deve estar entre 40 e 100 °C.");
            return;
        }
        if (!double.TryParse(TxtDuration.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double minutes) || minutes < 0)
        {
            ValidationError("Duração inválida.");
            return;
        }
        if ((cpu || ram) && Runtime.Monitor.CpuTemperature == null)
        {
            string why = SensorMonitor.IsPawnIOInstalled
                ? ""
                : "\n\nPossível causa: o driver PawnIO não está instalado. Você pode instalar pelo terminal com: winget install namazso.PawnIO e depois reabrir o PurgeX.";
            var r = ThemedDialog.Show("Não encontrei o sensor de temperatura da CPU. Sem ele, o corte automático por temperatura da CPU não vai funcionar.\n\nDeseja continuar mesmo assim?" + why,
                                    "PURGEX - Teste de estresse", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
        }
        if (gpu && Runtime.MainGpuTemp() == null)
        {
            var r = ThemedDialog.Show("Não encontrei o sensor de temperatura da GPU. Sem ele, o corte automático por temperatura da GPU não vai funcionar.\n\nDeseja continuar mesmo assim?",
                                    "PURGEX - Teste de estresse", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
        }

        string selected = string.Join(", ", new[] { cpu ? "CPU" : null, ram ? "RAM" : null, gpu ? "GPU" : null }.Where(x => x != null)!);
        var confirm = ThemedDialog.Show(
            $"Iniciar teste de estresse em: {selected}?\n\nO teste usa carga alta e pode aquecer o PC. Ele para automaticamente ao atingir o limite de temperatura.",
            "PURGEX - Teste de estresse", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        double fraction = double.Parse(CheckedTag(RamFractionPanel) ?? "0.6", CultureInfo.InvariantCulture);

        _stressDuration = TimeSpan.FromMinutes(minutes);
        _stressStart = DateTime.Now;
        _stressMaxTemp = 0;
        _gpuMaxTemp = 0;
        _tempHistory.Clear();
        _gpuTempHistory.Clear();

        if (cpu || ram) _stress.Start(cpu, ram, fraction);

        string gpuDesc = "não";
        if (gpu)
        {
            string res = CheckedTag(GpuResPanel) ?? "1920x1080";
            int msaa = int.Parse(CheckedTag(GpuMsaaPanel) ?? "4");
            var intensity = (CheckedTag(GpuIntensityPanel) ?? "128,48").Split(',').Select(int.Parse).ToArray();
            bool full = res == "full";
            var size = full ? new[] { 0, 0 } : res.Split('x').Select(int.Parse).ToArray();
            Runtime.Burn.Start(new GpuBurnSettings
            {
                Fullscreen = full, Width = size[0], Height = size[1], Msaa = msaa,
                Shells = intensity[0], Iterations = intensity[1],
                AdapterName = Runtime.Gpus.Count > 0 ? Runtime.Gpus[0].Name : ""
            });
            Runtime.GpuBurnOn = true;
            gpuDesc = $"sim ({(full ? "tela cheia" : res)}, {(msaa > 1 ? $"MSAA {msaa}x" : "sem MSAA")}, " +
                      $"{GpuIntensityPanel.Children.OfType<RadioButton>().First(r => r.IsChecked == true).Content}, limite {_gpuTempLimit:0} °C)";
        }

        SetStressControls(running: true);
        SetStatus("Rodando", alert: false);
        RefreshHardware();
        Log($"Iniciado \u00B7 CPU {(cpu ? $"sim (limite {_tempLimit:0} °C)" : "não")} \u00B7 RAM {(ram ? $"sim ({fraction:P0} da livre)" : "não")} \u00B7 " +
            $"GPU {gpuDesc} \u00B7 {(minutes > 0 ? $"{minutes:0.##} min" : "sem limite de tempo")}");
    }

    private void StopStress(string reason)
    {
        bool aborted = reason.StartsWith("ABORTADO") || reason.StartsWith("Teste interrompido");
        if (Runtime.TestRunning) Runtime.AddEvent("", "Stress test", reason, aborted ? "abortado" : "ok");
        if (!Runtime.TestRunning) return;
        var errors = _stress.MemoryErrors;
        var passes = _stress.MemoryPasses;
        bool hadRam = _stress.MemoryAllocatedBytes > 0;
        bool hadCpu = _stress.Running;
        _stress.Stop();

        string gpuSummary = "";
        if (Runtime.GpuBurnOn)
        {
            Runtime.Burn.Stop();
            Runtime.GpuBurnOn = false;
            gpuSummary = $" \u00B7 GPU: {Runtime.Burn.Frames:N0} frames, média {Runtime.Burn.AverageFps:0} FPS, temp. máx. {_gpuMaxTemp:0.#} °C";
        }
        SetStressControls(running: false);

        string statusText = aborted ? "Abortado" : reason.StartsWith("Concluído") ? "Concluído" : "Parado";
        SetStatus(statusText, alert: aborted);
        if (StressPageStatus != null)
            StressPageStatus.Text = aborted ? "Teste interrompido por segurança. Veja o registro para detalhes."
                : reason.StartsWith("Concluído") ? "Teste concluído."
                : "Teste parado.";
        Log($"{reason} \u00B7 duração {DateTime.Now - _stressStart:hh\\:mm\\:ss}" +
            (hadCpu ? $" \u00B7 CPU temp. máx. {_stressMaxTemp:0.#} °C" : "") +
            (hadRam ? $" \u00B7 RAM {passes} passes, {errors} erros" : "") + gpuSummary);
    }

    private void SetStressControls(bool running)
    {
        BtnStress.Content = running ? "PARAR" : "INICIAR";
        BtnStress.Style = (Style)FindResource(running ? "OutlineButton" : "PrimaryButton");
        System.Windows.Automation.AutomationProperties.SetName(BtnStress, running ? "Parar teste de estresse" : "Iniciar teste de estresse");
        ChkCpu.IsEnabled = ChkRam.IsEnabled = ChkGpu.IsEnabled = !running;
        RamFractionPanel.IsEnabled = !running && ChkRam.IsChecked == true;
        GpuOptions.IsEnabled = GpuTempLimit.IsEnabled = !running && ChkGpu.IsChecked == true;
        TempLimit.IsEnabled = TxtDuration.IsEnabled = !running;
        Runtime.SetSidebarStress(running ? "rodando" : "parado");
        if (StressPageStatus != null)
            StressPageStatus.Text = running
                ? "Teste em execução. O teste para automaticamente se atingir o limite de temperatura."
                : StressPageStatus.Text;
    }

    /// <summary>Alerta = cartão com fundo WarnSoft e texto Warn (atenção); banner superior acompanha o KPI.</summary>
    private void SetStatus(string text, bool alert)
    {
        StStatus.Text = text;
        StatusCard.SetResourceReference(Border.BackgroundProperty, alert ? "WarnSoft" : "Card");
        StStatus.SetResourceReference(TextBlock.ForegroundProperty, alert ? "Warn" : "Fg");
        StStatusLabel.SetResourceReference(TextBlock.ForegroundProperty, alert ? "Warn" : "Muted");
        StressPageStatusIcon.SetResourceReference(TextBlock.ForegroundProperty, alert ? "Warn" : "Info");
        StressPageStatus.SetResourceReference(TextBlock.ForegroundProperty, alert ? "Warn" : "Muted");
    }

    /// <summary>Leitura leve da lateral: continua atualizando mesmo com a aba de Stress fechada.</summary>
    public void UpdateSidebar()
    {
        float? temp = Runtime.Monitor.CpuTemperature;
        float? load = Runtime.Monitor.CpuLoad;
        Runtime.SetSidebarTemp(temp == null ? "—" : $"{temp:0.#} °C");
        Runtime.SetSidebarLoad(load == null ? "—" : $"{load:0} %");
    }

    public void UpdatePanel()
    {
        float? temp = Runtime.Monitor.CpuTemperature;
        float? load = Runtime.Monitor.CpuLoad;
        float? power = Runtime.Monitor.CpuPower;
        float? gTemp = Runtime.MainGpuTemp();
        float? gPower = Runtime.MainGpuPower();

        if (temp is float t)
        {
            _tempHistory.Add(t);
            if (_tempHistory.Count > HistoryLength) _tempHistory.RemoveAt(0);
            if (_stress.Running && t > _stressMaxTemp) _stressMaxTemp = t;
        }
        if (gTemp is float gt)
        {
            _gpuTempHistory.Add(gt);
            if (_gpuTempHistory.Count > HistoryLength) _gpuTempHistory.RemoveAt(0);
            if (Runtime.GpuBurnOn && gt > _gpuMaxTemp) _gpuMaxTemp = gt;
        }

        StTemp.Text = temp == null ? "—" : $"{temp:0.#} °C"; Runtime.SetSidebarTemp(StTemp.Text);
        StTempMax.Text = _stressMaxTemp > 0 ? $"máx. {_stressMaxTemp:0.#} °C" : "máx. —";
        Runtime.SetSidebarLoad(load == null ? "—" : $"{load:0} %");
        StLoad.Text = load == null ? "carga —" : $"carga {load:0} %";
        StPower.Text = power == null ? "—" : $"{power:0.#} W";

        StGpuTemp.Text = gTemp == null ? "—" : $"{gTemp:0.#} °C";
        StGpuTempMax.Text = _gpuMaxTemp > 0 ? $"máx. {_gpuMaxTemp:0.#} °C" : "máx. —";
        StGpuPower.Text = gPower == null ? "—" : $"{gPower:0.#} W";
        string cap = Runtime.MainGpuPerfCap();
        StGpuCap.Text = cap.Length > 0 ? $"limitador: {cap}" : "—";
        StFps.Text = Runtime.GpuBurnOn && Runtime.Burn.Fps > 0 ? $"{Runtime.Burn.Fps:0}" : "—";
        StFpsAvg.Text = Runtime.GpuBurnOn && Runtime.Burn.AverageFps > 0 ? $"média {Runtime.Burn.AverageFps:0}" : "média —";

        if (Runtime.TestRunning)
        {
            var elapsed = DateTime.Now - _stressStart;
            StElapsed.Text = elapsed.ToString(@"hh\:mm\:ss");
            StRam.Text = _stress.MemoryAllocatedBytes > 0
                ? $"{_stress.MemoryPasses} / {_stress.MemoryErrors}"
                : "—";

            if (_stress.Running && temp >= _tempLimit)
                StopStress($"Teste interrompido: CPU atingiu {temp:0.#} °C (limite {_tempLimit:0} °C).");
            else if (Runtime.GpuBurnOn && gTemp >= _gpuTempLimit)
                StopStress($"Teste interrompido: GPU atingiu {gTemp:0.#} °C (limite {_gpuTempLimit:0} °C).");
            else if (_stress.MemoryErrors > 0)
                StopStress($"Teste interrompido: {_stress.MemoryErrors} erro(s) de memória detectado(s).");
            else if (Runtime.GpuBurnOn && !Runtime.Burn.Running)
                StopStress(Runtime.Burn.Error != null ? $"Teste interrompido: problema na GPU ({Runtime.Burn.Error})"
                                               : "Janela da GPU fechada pelo usuário");
            else if (_stressDuration > TimeSpan.Zero && elapsed >= _stressDuration)
                StopStress("Concluído (tempo esgotado)");
        }

        if (IsVisible) DrawChart();
    }

    /// <summary>Linha com CPU, GPU e RAM da máquina no topo do registro, para constar em capturas de tela.</summary>
    public void RefreshHardware()
    {
        var (total, _) = Optimizer.MemoryStatus();
        string gpus = Runtime.Gpus.Count > 0 ? string.Join(" + ", Runtime.Gpus.Select(g => g.Name)) : "—";
        string ram = total > 0 ? $"{total / 1073741824.0:0.#} GB" : "—";
        StressHw.Text = $"CPU: {(Runtime.CpuName.Length > 0 ? Runtime.CpuName : "—")}  \u00B7  GPU: {gpus}  \u00B7  RAM: {ram}";
    }

    private void Log(string msg)
    {
        Retention.Trim(StressLog.Items, Retention.StressLogLines);
        StressLog.Items.Add($"{DateTime.Now:HH:mm:ss}  {msg}");
        StressLog.ScrollIntoView(StressLog.Items[^1]);
    }

    private void TempChart_SizeChanged(object sender, SizeChangedEventArgs e) => DrawChart();

    /// <summary>Desenha o histórico de temperatura da CPU (branco) e da GPU (cinza) com as linhas de limite.</summary>
    private void DrawChart()
    {
        TempChart.Children.Clear();
        double w = TempChart.ActualWidth, h = TempChart.ActualHeight;
        if (w < 50 || h < 40) return;

        const double left = 36, top = 6, bottom = 6;
        double plotW = w - left, plotH = h - top - bottom;
        double yMin = 20, yMax = Math.Max(110, Math.Max(_tempLimit, _gpuTempLimit) + 10);
        double Y(double v) => top + plotH * (1 - (Math.Clamp(v, yMin, yMax) - yMin) / (yMax - yMin));

        var gridBrush = (Brush)FindResource("Line");
        for (double v = yMin; v <= yMax; v += 20)
        {
            TempChart.Children.Add(new Line { X1 = left, X2 = w, Y1 = Y(v), Y2 = Y(v), Stroke = gridBrush });
            var lbl = new TextBlock { Text = $"{v:0}°", FontSize = 10, Foreground = (Brush)FindResource("Faint"),
                                      FontFamily = (FontFamily)FindResource("Mono") };
            Canvas.SetLeft(lbl, 0); Canvas.SetTop(lbl, Y(v) - 7);
            TempChart.Children.Add(lbl);
        }

        void LimitLine(double v, Brush b) => TempChart.Children.Add(new Line
        {
            X1 = left, X2 = w, Y1 = Y(v), Y2 = Y(v),
            Stroke = b, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 3 }
        });
        LimitLine(_tempLimit, Muted);
        if (ChkGpu.IsChecked == true) LimitLine(_gpuTempLimit, Muted);

        double step = plotW / (HistoryLength - 1);
        void Series(List<double> data, Brush stroke, bool fill)
        {
            if (data.Count < 2) return;
            int offset = HistoryLength - data.Count; // alinha à direita
            var line = new Polyline { Stroke = stroke, StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round };
            for (int i = 0; i < data.Count; i++)
                line.Points.Add(new Point(left + (offset + i) * step, Y(data[i])));
            if (fill)
            {
                var area = new Polygon { Fill = new SolidColorBrush(Color.FromArgb(0x16, ((SolidColorBrush)FindResource("Fg")).Color.R, ((SolidColorBrush)FindResource("Fg")).Color.G, ((SolidColorBrush)FindResource("Fg")).Color.B)) };
                foreach (var p in line.Points) area.Points.Add(p);
                area.Points.Add(new Point(line.Points[^1].X, top + plotH));
                area.Points.Add(new Point(line.Points[0].X, top + plotH));
                TempChart.Children.Add(area);
            }
            TempChart.Children.Add(line);
        }
        Series(_gpuTempHistory, Muted, fill: false);
        Series(_tempHistory, Fg, fill: true);
    }
}
