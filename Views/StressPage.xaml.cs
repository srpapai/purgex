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
    private Brush Ink => (Brush)FindResource("Ink");
    private Brush Muted => (Brush)FindResource("Muted");
    private Brush Card => (Brush)FindResource("Card");

    public void Shutdown()
    {
        _stress.Stop();
        Runtime.Burn.Stop();
    }
// ---------------- Stress test ----------------

    private void BtnStress_Click(object sender, RoutedEventArgs e)
    {
        if (Runtime.TestRunning) StopStress("Parado pelo usuÃ¡rio");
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

    private void StartStress()
    {
        StressHint.Text = "";
        bool cpu = ChkCpu.IsChecked == true, ram = ChkRam.IsChecked == true, gpu = ChkGpu.IsChecked == true;
        if (!cpu && !ram && !gpu) { StressHint.Text = "Ative CPU, RAM ou GPU."; return; }

        if (!double.TryParse(TempLimit.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out _tempLimit)
            || _tempLimit < 40 || _tempLimit > 110)
        {
            StressHint.Text = "Limite da CPU deve estar entre 40 e 110 Â°C.";
            return;
        }
        if (gpu && (!double.TryParse(GpuTempLimit.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out _gpuTempLimit)
                    || _gpuTempLimit < 40 || _gpuTempLimit > 100))
        {
            StressHint.Text = "Limite da GPU deve estar entre 40 e 100 Â°C.";
            return;
        }
        if (!double.TryParse(TxtDuration.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double minutes) || minutes < 0)
        {
            StressHint.Text = "DuraÃ§Ã£o invÃ¡lida.";
            return;
        }
        if ((cpu || ram) && Runtime.Monitor.CpuTemperature == null)
        {
            string why = SensorMonitor.IsPawnIOInstalled
                ? ""
                : "\n\nCausa provÃ¡vel: o driver PawnIO nÃ£o estÃ¡ instalado. Instale com:\n" +
                  "winget install namazso.PawnIO\ne reabra o PURGEX.";
            var r = ThemedDialog.Show("Nenhum sensor de temperatura da CPU foi encontrado, entÃ£o o corte automÃ¡tico " +
                                    "por temperatura da CPU NÃƒO funcionarÃ¡. Continuar mesmo assim?" + why,
                                    "PURGEX", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
        }
        if (gpu && Runtime.MainGpuTemp() == null)
        {
            var r = ThemedDialog.Show("Nenhum sensor de temperatura da GPU foi encontrado, entÃ£o o corte automÃ¡tico " +
                                    "por temperatura da GPU NÃƒO funcionarÃ¡. Continuar mesmo assim?",
                                    "PURGEX", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
        }

        double fraction = double.Parse(CheckedTag(RamFractionPanel) ?? "0.6", CultureInfo.InvariantCulture);

        _stressDuration = TimeSpan.FromMinutes(minutes);
        _stressStart = DateTime.Now;
        _stressMaxTemp = 0;
        _gpuMaxTemp = 0;
        _tempHistory.Clear();
        _gpuTempHistory.Clear();

        if (cpu || ram) _stress.Start(cpu, ram, fraction);

        string gpuDesc = "nÃ£o";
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
                      $"{GpuIntensityPanel.Children.OfType<RadioButton>().First(r => r.IsChecked == true).Content}, limite {_gpuTempLimit:0} Â°C)";
        }

        SetStressControls(running: true);
        SetStatus("Rodando", alert: false);
        RefreshHardware();
        Log($"Iniciado Â· CPU {(cpu ? $"sim (limite {_tempLimit:0} Â°C)" : "nÃ£o")} Â· RAM {(ram ? $"sim ({fraction:P0} da livre)" : "nÃ£o")} Â· " +
            $"GPU {gpuDesc} Â· {(minutes > 0 ? $"{minutes:0.##} min" : "sem limite de tempo")}");
    }

    private void StopStress(string reason)
    {
        if (Runtime.TestRunning) Runtime.AddEvent("î¥…", "Stress test", reason, reason.StartsWith("ABORTADO") ? "abortado" : "ok");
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
            // "PontuaÃ§Ã£o" no estilo FurMark: frames renderizados e FPS mÃ©dio.
            gpuSummary = $" Â· GPU: {Runtime.Burn.Frames:N0} frames, mÃ©dia {Runtime.Burn.AverageFps:0} FPS, temp. mÃ¡x. {_gpuMaxTemp:0.#} Â°C";
        }
        SetStressControls(running: false);

        bool aborted = reason.StartsWith("ABORTADO");
        SetStatus(aborted ? "Abortado" : "Parado", alert: aborted);
        Log($"{reason} Â· duraÃ§Ã£o {DateTime.Now - _stressStart:hh\\:mm\\:ss}" +
            (hadCpu ? $" Â· CPU temp. mÃ¡x. {_stressMaxTemp:0.#} Â°C" : "") +
            (hadRam ? $" Â· RAM {passes} passes, {errors} erros" : "") + gpuSummary);
    }

    private void SetStressControls(bool running)
    {
        BtnStress.Content = running ? "PARAR" : "INICIAR";
        BtnStress.Style = (Style)FindResource(running ? "OutlineButton" : "PrimaryButton");
        ChkCpu.IsEnabled = ChkRam.IsEnabled = ChkGpu.IsEnabled = !running;
        RamFractionPanel.IsEnabled = !running && ChkRam.IsChecked == true;
        GpuOptions.IsEnabled = GpuTempLimit.IsEnabled = !running && ChkGpu.IsChecked == true;
        TempLimit.IsEnabled = TxtDuration.IsEnabled = !running;
        Runtime.SetSidebarStress(running ? "rodando" : "parado");
    }

    /// <summary>Alerta = cartÃ£o invertido (branco com texto preto).</summary>
    private void SetStatus(string text, bool alert)
    {
        StStatus.Text = text;
        StatusCard.Background = alert ? Fg : Card;
        StStatus.Foreground = alert ? Ink : Fg;
        StStatusLabel.Foreground = alert ? Ink : Muted;
    }

    /// <summary>Leitura leve da lateral: continua atualizando mesmo com a aba de Stress fechada.</summary>
    public void UpdateSidebar()
    {
        float? temp = Runtime.Monitor.CpuTemperature;
        float? load = Runtime.Monitor.CpuLoad;
        Runtime.SetSidebarTemp(temp == null ? "â€”" : $"{temp:0.#} Â°C");
        Runtime.SetSidebarLoad(load == null ? "â€”" : $"{load:0} %");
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

        StTemp.Text = temp == null ? "â€”" : $"{temp:0.#} Â°C"; Runtime.SetSidebarTemp(StTemp.Text);
        StTempMax.Text = _stressMaxTemp > 0 ? $"mÃ¡x. {_stressMaxTemp:0.#} Â°C" : "mÃ¡x. â€”";
        Runtime.SetSidebarLoad(load == null ? "â€”" : $"{load:0} %");
        StLoad.Text = load == null ? "carga â€”" : $"carga {load:0} %";
        StPower.Text = power == null ? "â€”" : $"{power:0.#} W";

        StGpuTemp.Text = gTemp == null ? "â€”" : $"{gTemp:0.#} Â°C";
        StGpuTempMax.Text = _gpuMaxTemp > 0 ? $"mÃ¡x. {_gpuMaxTemp:0.#} Â°C" : "mÃ¡x. â€”";
        StGpuPower.Text = gPower == null ? "â€”" : $"{gPower:0.#} W";
        string cap = Runtime.MainGpuPerfCap();
        StGpuCap.Text = cap.Length > 0 ? $"limitador: {cap}" : "â€”";
        StFps.Text = Runtime.GpuBurnOn && Runtime.Burn.Fps > 0 ? $"{Runtime.Burn.Fps:0}" : "â€”";
        StFpsAvg.Text = Runtime.GpuBurnOn && Runtime.Burn.AverageFps > 0 ? $"mÃ©dia {Runtime.Burn.AverageFps:0}" : "mÃ©dia â€”";

        if (Runtime.TestRunning)
        {
            var elapsed = DateTime.Now - _stressStart;
            StElapsed.Text = elapsed.ToString(@"hh\:mm\:ss");
            StRam.Text = _stress.MemoryAllocatedBytes > 0
                ? $"{_stress.MemoryPasses} / {_stress.MemoryErrors}"
                : "â€”";

            if (_stress.Running && temp >= _tempLimit)
                StopStress($"ABORTADO: CPU a {temp:0.#} Â°C atingiu o limite de {_tempLimit:0} Â°C");
            else if (Runtime.GpuBurnOn && gTemp >= _gpuTempLimit)
                StopStress($"ABORTADO: GPU a {gTemp:0.#} Â°C atingiu o limite de {_gpuTempLimit:0} Â°C");
            else if (_stress.MemoryErrors > 0)
                StopStress($"ABORTADO: {_stress.MemoryErrors} erros de memÃ³ria detectados");
            else if (Runtime.GpuBurnOn && !Runtime.Burn.Running)
                StopStress(Runtime.Burn.Error != null ? $"ABORTADO: falha na GPU ({Runtime.Burn.Error})"
                                               : "Janela da GPU fechada pelo usuÃ¡rio");
            else if (_stressDuration > TimeSpan.Zero && elapsed >= _stressDuration)
                StopStress("ConcluÃ­do (tempo esgotado)");
        }

        if (IsVisible) DrawChart();
    }

    /// <summary>Linha com CPU, GPU e RAM da mÃ¡quina no topo do registro, para constar em capturas de tela.</summary>
    public void RefreshHardware()
    {
        var (total, _) = Optimizer.MemoryStatus();
        string gpus = Runtime.Gpus.Count > 0 ? string.Join(" + ", Runtime.Gpus.Select(g => g.Name)) : "â€”";
        string ram = total > 0 ? $"{total / 1073741824.0:0.#} GB" : "â€”";
        StressHw.Text = $"CPU: {(Runtime.CpuName.Length > 0 ? Runtime.CpuName : "â€”")}  Â·  GPU: {gpus}  Â·  RAM: {ram}";
    }

    private void Log(string msg)
    {
        Retention.Trim(StressLog.Items, Retention.StressLogLines);
        StressLog.Items.Add($"{DateTime.Now:HH:mm:ss}  {msg}");
        StressLog.ScrollIntoView(StressLog.Items[^1]);
    }

    private void TempChart_SizeChanged(object sender, SizeChangedEventArgs e) => DrawChart();

    /// <summary>Desenha o histÃ³rico de temperatura da CPU (branco) e da GPU (cinza) com as linhas de limite.</summary>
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
            var lbl = new TextBlock { Text = $"{v:0}Â°", FontSize = 10, Foreground = (Brush)FindResource("Faint"),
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
        if (ChkGpu.IsChecked == true) LimitLine(_gpuTempLimit, (Brush)FindResource("Faint"));

        double step = plotW / (HistoryLength - 1);
        void Series(List<double> data, Brush stroke, bool fill)
        {
            if (data.Count < 2) return;
            int offset = HistoryLength - data.Count; // alinha Ã  direita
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
