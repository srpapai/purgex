using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
namespace PurgeX;

public partial class BenchPage : System.Windows.Controls.UserControl
{
    public BenchPage() => InitializeComponent();

    public PerfRuntime Runtime { get; set; } = null!;

    private System.Windows.Media.Imaging.WriteableBitmap? _benchBitmap;
    private bool _benchInitialized;
    private DispatcherTimer? _benchTimer;
    private DateTime _benchStart;
    private string _benchPhase = "";
    private DateTime _benchPhaseStart;
    private GpuGameBench? _gpuBench;
    private DispatcherTimer? _gpuTimer;
    private DispatcherTimer? _rtTimer;
    private System.Windows.Media.Imaging.WriteableBitmap? _simBitmap;
    private int[] _simPixels = Array.Empty<int>();
    private const int SimView = 440;

    private static string? CheckedTag(Panel panel)
        => panel.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string;

    public void Shutdown()
    {
        _benchTimer?.Stop();
        _gpuTimer?.Stop();
        _rtTimer?.Stop();
        Runtime.BenchCts?.Cancel();
        Runtime.GameBenchCts?.Cancel();
    }
public void Init()
    {
        if (_benchInitialized) return;
        _benchInitialized = true;
        _benchBitmap = new System.Windows.Media.Imaging.WriteableBitmap(BenchRenderer.Width, BenchRenderer.Height, 96, 96,
                                                                       PixelFormats.Bgra32, null);
        BenchImage.Source = _benchBitmap;
        UpdateBenchHistory();
        UpdateLive();
    }

    private async void BtnBench_Click(object sender, RoutedEventArgs e)
    {
        if (Runtime.BenchRunning) { Runtime.BenchCts!.Cancel(); return; }
        if (Runtime.TestRunning || Runtime.GameBenchRunning) { BenchHint.Text = "Pare o outro teste antes de rodar o benchmark."; return; }

        string mode = CheckedTag(BenchModePanel) ?? "both";
        bool sustained = CheckedTag(BenchDurationPanel) == "10";
        var minDuration = sustained ? TimeSpan.FromMinutes(10) : TimeSpan.Zero;
        int threads = Environment.ProcessorCount;

        Runtime.BenchCts = new CancellationTokenSource();
        var ct = Runtime.BenchCts.Token;
        BtnBench.Content = "PARAR";
        BtnBench.Style = (Style)FindResource("OutlineButton");
        System.Windows.Automation.AutomationProperties.SetName(BtnBench, "Parar teste de render CPU");
        BenchModePanel.IsEnabled = BenchDurationPanel.IsEnabled = BenchTestPanel.IsEnabled = false;
        BenchHint.Text = "";
        BenchIdle.Visibility = Visibility.Collapsed;
        BenchMt.Text = BenchSt.Text = "—";
        BenchRatio.Text = "";
        _benchStart = DateTime.Now;
        _benchTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Render, (_, _) => UpdateBenchView(), Dispatcher);
        _benchTimer.Start();

        double? mt = null, st = null;
        try
        {
            if (mode is "mt" or "both")
            {
                _benchPhase = $"Multi-core \u00B7 {threads} threads";
                _benchPhaseStart = DateTime.Now;
                var r = await Task.Run(() => Runtime.Bench.Run(threads, minDuration, ct), ct);
                if (!ct.IsCancellationRequested) { mt = r.Score; BenchMt.Text = $"{r.Score:N0}"; }
            }
            if (!ct.IsCancellationRequested && mode is "st" or "both")
            {
                _benchPhase = "Single-core \u00B7 1 thread";
                _benchPhaseStart = DateTime.Now;
                var r = await Task.Run(() => Runtime.Bench.Run(1, minDuration, ct), ct);
                if (!ct.IsCancellationRequested) { st = r.Score; BenchSt.Text = $"{r.Score:N0}"; }
            }
        }
        catch (OperationCanceledException) { }

        _benchTimer.Stop();
        UpdateBenchView();
        bool cancelled = ct.IsCancellationRequested;
        Runtime.BenchCts = null;
        BtnBench.Content = "INICIAR";
        BtnBench.Style = (Style)FindResource("PrimaryButton");
        System.Windows.Automation.AutomationProperties.SetName(BtnBench, "Iniciar teste de render CPU");
        BenchModePanel.IsEnabled = BenchDurationPanel.IsEnabled = BenchTestPanel.IsEnabled = true;
        BenchBuckets.Children.Clear();

        var total = DateTime.Now - _benchStart;
        if (cancelled)
        {
            BenchStatus.Text = "Cancelado";
            return;
        }
        BenchStatus.Text = $"Concluído em {total:m\\:ss}";
        if (mt is double m && st is double s)
            BenchRatio.Text = $"Multi ÷ single: {m / s:0.0}x com {threads} threads " +
                              $"({Environment.ProcessorCount / 2} núcleos com SMT costumam render 8–12x).";

        Runtime.Settings.BenchRuns.Insert(0, new BenchRun(DateTime.Now, mt, st, sustained, GameCatalog.ShortCpuName(Runtime.CpuName)));
        Runtime.AddEvent("", "PURGEX BENCH", "Render de CPU", mt is double mte ? $"{mte:N0} pts" : st is double ste ? $"{ste:N0} pts" : "");
        if (Runtime.Settings.BenchRuns.Count > 10) Runtime.Settings.BenchRuns.RemoveRange(10, Runtime.Settings.BenchRuns.Count - 10);
        Runtime.Settings.Save();
        UpdateBenchHistory();
    }

    /// <summary>Copia a imagem parcial e desenha o contorno dos blocos que cada thread está renderizando.</summary>
    private void UpdateBenchView()
    {
        _benchBitmap!.WritePixels(new Int32Rect(0, 0, BenchRenderer.Width, BenchRenderer.Height),
                                  Runtime.Bench.Pixels, BenchRenderer.Width * 4, 0);

        BenchBuckets.Children.Clear();
        var active = Runtime.Bench.Active;
        foreach (int b in active)
        {
            if (b < 0) continue;
            var (x, y, w, h) = Runtime.Bench.Buckets[b];
            var rect = new Rectangle { Width = w, Height = h, Stroke = Brushes.White, StrokeThickness = 1.5 };
            Canvas.SetLeft(rect, x); Canvas.SetTop(rect, y);
            BenchBuckets.Children.Add(rect);
        }

        if (Runtime.BenchRunning)
        {
            double frac = Runtime.Bench.BucketsTotal > 0 ? (double)Runtime.Bench.BucketsDone / Runtime.Bench.BucketsTotal : 0;
            BenchProgress.ScaleX = frac;
            // Tempo restante da passada atual, pela velocidade até agora (só depois de 3% para não oscilar).
            var phaseElapsed = DateTime.Now - _benchPhaseStart;
            string eta = frac >= 0.03 ? $" \u00B7 faltam ~{TimeSpan.FromSeconds(phaseElapsed.TotalSeconds * (1 - frac) / frac):m\\:ss}" : "";
            BenchStatus.Text = $"{_benchPhase} \u00B7 {frac:P0}{eta}";
            BenchElapsed.Text = (DateTime.Now - _benchStart).ToString(@"mm\:ss");
        }
        else BenchProgress.ScaleX = 0;
    }

    /// <summary>Temperatura, clock médio dos núcleos e consumo da CPU (atualizado junto com os sensores).</summary>
    public void UpdateLive()
    {
        float? clockActive = Runtime.CpuClockStats().Active;
        BenchLive.ItemsSource = new[]
        {
            new KeyValuePair<string, string>("CPU", GameCatalog.ShortCpuName(Runtime.CpuName)),
            new KeyValuePair<string, string>("Threads", $"{Environment.ProcessorCount}"),
            new KeyValuePair<string, string>("Temperatura", Runtime.Monitor.CpuTemperature is float t ? $"{t:0.#} °C" : "—"),
            new KeyValuePair<string, string>("Clock (núcleos ativos)", clockActive is float ca ? $"{ca:0} MHz" : "—"),
            new KeyValuePair<string, string>("Consumo", Runtime.Monitor.CpuPower is float p ? $"{p:0.#} W" : "—"),
            new KeyValuePair<string, string>("Carga", Runtime.Monitor.CpuLoad is float l ? $"{l:0} %" : "—"),
        };
    }

    private void UpdateBenchHistory()
    {
        var runs = Runtime.Settings.BenchRuns;
        BenchHistoryEmpty.Visibility = runs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        double bestMt = runs.Max(r => r.Multi) ?? 1, bestSt = runs.Max(r => r.Single) ?? 1;
        BenchHistory.ItemsSource = runs.Select(r =>
        {
            string label = $"{r.Date:dd/MM HH:mm}{(r.Sustained ? " \u00B7 10 min" : "")}";
            string value = $"{(r.Multi is double m ? $"{m:N0}" : "—")} / {(r.Single is double s ? $"{s:N0}" : "—")}";
            double frac = r.Multi is double mm ? mm / bestMt : r.Single is double ss ? ss / bestSt : 0;
            return new MeterItem(label, value, frac);
        }).ToList();
    }


    private void BenchTest_Checked(object sender, RoutedEventArgs e)
    {
        if (BenchPanelRender == null) return; // durante InitializeComponent
        string test = (string)((FrameworkElement)sender).Tag;
        BenchPanelRender.Visibility = test == "render" ? Visibility.Visible : Visibility.Collapsed;
        BenchPanelGpu.Visibility = test == "gpu" ? Visibility.Visible : Visibility.Collapsed;
        BenchPanelRt.Visibility = test == "rt" ? Visibility.Visible : Visibility.Collapsed;
        BenchPanelSim.Visibility = test == "sim" ? Visibility.Visible : Visibility.Collapsed;
        BenchPanelMem.Visibility = test == "mem" ? Visibility.Visible : Visibility.Collapsed;
        BenchPanelDisk.Visibility = test == "disk" ? Visibility.Visible : Visibility.Collapsed;
        if (test == "disk") InitDiskBench();
        BenchSub.Text = test switch
        {
            "gpu" => "Cena de jogo em Direct3D 11 para medir a placa de vídeo, no estilo 3DMark / Unigine",
            "rt" => "Ray tracing por hardware (DXR 1.1, Direct3D 12): usa os núcleos de RT da placa, com 3 passadas e nota pela mediana",
            "sim" => "Quanto FPS a CPU aguenta numa simulação de jogo com milhares de unidades",
            "mem" => "Latência e banda da RAM e velocidade de carregamento do disco",
            "disk" => "Velocidade de leitura e escrita do disco: sequencial e acessos aleatórios de 4 KB, no estilo CrystalDiskMark",
            _ => "Benchmark de CPU por renderização 3D (path tracing), no mesmo princípio do Cinebench",
        };
        UpdateGameBenchHistory();
    }

    private void SaveBenchRecord(string test, double score, string summary)
    {
        Runtime.AddEvent("", "Benchmark concluído", summary, "");
        var mw = Application.Current.Windows.OfType<PurgeX.MainWindow>().FirstOrDefault();
        mw?.MascotCelebrate("Benchmark concluído! " + summary);
        // Mantém os 10 mais recentes de cada teste, com a mesma regra usada pelo histórico de OC.
        Runtime.Settings.BenchRecords = Retention.CapBenchRecords(
            Runtime.Settings.BenchRecords.Prepend(new BenchRecord(DateTime.Now, test, score, summary)),
            r => r.Test, r => r.Date);
        Runtime.Settings.Save();
        UpdateGameBenchHistory();
    }

    private void UpdateGameBenchHistory()
    {
        List<MeterItem> For(string test)
        {
            var list = Runtime.Settings.BenchRecords.Where(r => r.Test == test).ToList();
            double best = list.Count > 0 ? list.Max(r => r.Score) : 1;
            return list.Select(r => new MeterItem($"{r.Date:dd/MM HH:mm}", r.Summary, best > 0 ? r.Score / best : 0)).ToList();
        }
        void Set(string test, ItemsControl history, TextBlock? empty)
        {
            var items = For(test);
            history.ItemsSource = items;
            if (empty != null) empty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        Set("gpu", GbHistory, GbHistoryEmpty);
        var rt = RtHistoryItems();
        RtHistory.ItemsSource = rt;
        RtHistoryEmpty.Visibility = rt.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Set("sim", SimHistory, SimHistoryEmpty);
        Set("mem", MemHistory, MemHistoryEmpty);
        Set("disk", DiskHistory, DiskHistoryEmpty);
    }

    private void SetGameBenchRunning(Button btn, bool running)
    {
        Runtime.GameBenchRunning = running;
        btn.Content = running ? "CANCELAR" : (btn == BtnDiskScan ? "VERIFICAR" : "INICIAR");
        btn.Style = (Style)FindResource(running ? "OutlineButton" : "PrimaryButton");
        BenchTestPanel.IsEnabled = !running;
        System.Windows.Automation.AutomationProperties.SetName(btn, btn.Name switch
        {
            nameof(BtnGpuBench) => running ? "Cancelar teste de cena de jogo GPU" : "Iniciar teste de cena de jogo GPU",
            nameof(BtnRtBench) => running ? "Cancelar teste de Ray tracing GPU" : "Iniciar teste de Ray tracing GPU",
            nameof(BtnSimBench) => running ? "Cancelar teste de simulação de jogo CPU" : "Iniciar teste de simulação de jogo CPU",
            nameof(BtnMemBench) => running ? "Cancelar teste de memória e carregamento" : "Iniciar teste de memória e carregamento",
            nameof(BtnDiskBench) => running ? "Cancelar teste de disco" : "Iniciar teste de disco",
            nameof(BtnDiskScan) => running ? "Cancelar verificação de setores" : "Verificar setores do disco",
            _ => btn.Content?.ToString() ?? "Ação"
        });
    }

    // ----- Cena de jogo (GPU) -----

    private async void BtnGpuBench_Click(object sender, RoutedEventArgs e)
    {
        if (Runtime.GameBenchRunning) { _gpuBench?.Cancel(); return; }
        if (Runtime.AnyBenchRunning || Runtime.TestRunning) { GbStatus.Text = "Termine o outro teste antes."; return; }

        var size = (CheckedTag(GbResPanel) ?? "1920x1080").Split('x').Select(int.Parse).ToArray();
        int secs = int.Parse(CheckedTag(GbDurPanel) ?? "60");
        _gpuBench = new GpuGameBench
        {
            Width = size[0], Height = size[1], Duration = TimeSpan.FromSeconds(secs),
            AdapterName = Runtime.Gpus.Count > 0 ? Runtime.Gpus[0].Name : ""
        };
        SetGameBenchRunning(BtnGpuBench, true);
        GbResult.ItemsSource = null;
        var bench = _gpuBench;
        var timer = _gpuTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) =>
        {
            GbFpsNow.Text = bench.CurrentFps > 0 ? $"{bench.CurrentFps:0}" : "—";
            GbProgress.ScaleX = bench.Progress;
            GbStatus.Text = $"Rodando \u00B7 {size[0]}x{size[1]} \u00B7 {bench.Progress:P0}";
        }, Dispatcher);
        timer.Start();
        Runtime.GpuBenchActive = true;
        GbGpuNow.Text = "sensores pausados";
        bool overlayWasOn = Runtime.OverlayVisible;
        if (overlayWasOn) Runtime.SetOverlayEnabled(false); // o overlay também consulta a GPU

        // Thread dedicada: a cena roda num loop próprio com prioridade alta.
        GpuGameResult? r;
        try
        {
            r = await Task.Factory.StartNew(bench.Run, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
        finally
        {
            timer.Stop();
            _gpuTimer = null;
            Runtime.GpuBenchActive = false;
            if (overlayWasOn) Runtime.SetOverlayEnabled(true);
            GbGpuNow.Text = "—";
            SetGameBenchRunning(BtnGpuBench, false);
            GbProgress.ScaleX = 0;
            GbFpsNow.Text = "—";
        }

        if (r == null)
        {
            GbStatus.Text = bench.Cancelled ? "Cancelado" : "Não foi possível concluir o teste. (" + bench.Error + ")";
            return;
        }
        GbStatus.Text = $"Concluído \u00B7 {r.Adapter}";
        GbResult.ItemsSource = new[]
        {
            new KeyValuePair<string, string>("Nota", $"{r.Score:N0} pts"),
            new KeyValuePair<string, string>("FPS médio", $"{r.AvgFps:0.0}"),
            new KeyValuePair<string, string>("1% low", $"{r.Low1Fps:0.0}"),
            new KeyValuePair<string, string>("Resolução", $"{r.Width}x{r.Height}"),
            new KeyValuePair<string, string>("Frames", $"{r.Frames:N0}"),
        };
        SaveBenchRecord("gpu", r.Score, $"{r.Score:N0} pts \u00B7 {r.AvgFps:0} FPS \u00B7 {r.Height}p");
    }

    // ----- Simulação de jogo (CPU) -----

    private async void BtnSimBench_Click(object sender, RoutedEventArgs e)
    {
        if (Runtime.GameBenchRunning) { Runtime.GameBenchCts?.Cancel(); return; }
        if (Runtime.AnyBenchRunning || Runtime.TestRunning) { SimStatus.Text = "Termine o outro teste antes."; return; }

        int secs = int.Parse(CheckedTag(SimDurPanel) ?? "20");
        _simBitmap ??= new System.Windows.Media.Imaging.WriteableBitmap(SimView, SimView, 96, 96, PixelFormats.Bgra32, null);
        if (_simPixels.Length == 0) _simPixels = new int[SimView * SimView];
        SimImage.Source = _simBitmap;
        SimIdle.Visibility = Visibility.Collapsed;

        var sim = new GameSimBench();
        Runtime.GameBenchCts = new CancellationTokenSource();
        var ct = Runtime.GameBenchCts.Token;
        SetGameBenchRunning(BtnSimBench, true);
        SimResult.ItemsSource = null;
        SimStatus.Text = "Aquecendo (2 s)…";
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Render, (_, _) =>
        {
            DrawSim(sim);
            SimProgress.ScaleX = sim.Progress;
            if (sim.FramesDone > 0) SimStatus.Text = $"Simulando \u00B7 {sim.Progress:P0}";
            SimFpsNow.Text = sim.CurrentFps > 0 ? $"{sim.CurrentFps:0} FPS" : "";
        }, Dispatcher);
        timer.Start();

        var r = await Task.Run(() => sim.Run(TimeSpan.FromSeconds(secs), ct));
        timer.Stop();
        bool cancelled = ct.IsCancellationRequested;
        SetGameBenchRunning(BtnSimBench, false);
        SimProgress.ScaleX = 0;
        SimFpsNow.Text = "";
        if (cancelled) { SimStatus.Text = "Cancelado"; return; }

        SimStatus.Text = $"Concluído \u00B7 {r.Frames:N0} frames em {r.Seconds:0} s";
        SimResult.ItemsSource = new[]
        {
            new KeyValuePair<string, string>("FPS médio (nota)", $"{r.AvgFps:0}"),
            new KeyValuePair<string, string>("1% low", $"{r.Low1Fps:0}"),
            new KeyValuePair<string, string>("Thread principal", $"{r.MainThreadMs:0.00} ms/frame"),
            new KeyValuePair<string, string>("Física + IA (paralelo)", $"{r.ParallelMs:0.00} ms/frame"),
            new KeyValuePair<string, string>("Unidades", $"{GameSimBench.Entities:N0}"),
        };
        SaveBenchRecord("sim", r.Score, $"{r.AvgFps:0} FPS \u00B7 1% low {r.Low1Fps:0}");
    }

    /// <summary>Vista de cima da batalha: time A em branco, time B em cinza.</summary>
    private void DrawSim(GameSimBench sim)
    {
        Array.Fill(_simPixels, unchecked((int)0xFF050505));
        float[] xs = sim.ViewX, ys = sim.ViewY; byte[] team = sim.ViewTeam;
        float k = SimView / GameSimBench.World;
        for (int i = 0; i < GameSimBench.Entities; i++)
        {
            int px = (int)(xs[i] * k), py = (int)(ys[i] * k);
            if ((uint)px < SimView && (uint)py < SimView)
                _simPixels[py * SimView + px] = team[i] == 0 ? unchecked((int)0xFFF5F5F5) : unchecked((int)0xFF5A5A5A);
        }
        _simBitmap!.WritePixels(new Int32Rect(0, 0, SimView, SimView), _simPixels, SimView * 4, 0);
    }

    // ----- Memória e carregamento -----

    private async void BtnMemBench_Click(object sender, RoutedEventArgs e)
    {
        if (Runtime.GameBenchRunning) { Runtime.GameBenchCts?.Cancel(); return; }
        if (Runtime.AnyBenchRunning || Runtime.TestRunning) { MemStatus.Text = "Termine o outro teste antes."; return; }

        Runtime.GameBenchCts = new CancellationTokenSource();
        var ct = Runtime.GameBenchCts.Token;
        SetGameBenchRunning(BtnMemBench, true);
        var rows = new List<MemRow>();
        void Show() => MemResult.ItemsSource = rows.ToList();
        (string Phase, double Frac) progress = ("", 0);
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Normal, (_, _) =>
        {
            MemStatus.Text = progress.Phase;
            MemProgress.ScaleX = progress.Frac;
        }, Dispatcher);
        timer.Start();

        try
        {
            progress = ("Medindo latência da RAM…", 0.05);
            double lat = await Task.Run(() => MemoryBench.MeasureLatencyNs(ct));
            ct.ThrowIfCancellationRequested();
            rows.Add(new MemRow("Latência da RAM", $"{lat:0.0} ns", "Acesso aleatório. Menor é melhor; pesa muito em jogos competitivos."));
            Show();

            progress = ("Medindo banda da RAM…", 0.2);
            var bw = await Task.Run(() => MemoryBench.MeasureBandwidth(ct));
            ct.ThrowIfCancellationRequested();
            rows.Add(new MemRow("Banda de leitura da RAM", $"{bw.Read:0.0} GB/s", "Todas as threads lendo em sequência."));
            rows.Add(new MemRow("Banda de cópia da RAM", $"{bw.Copy:0.0} GB/s", "Leitura + escrita."));
            Show();

            var load = await Task.Run(() => MemoryBench.MeasureLoading((phase, f) => progress = (phase, 0.35 + f * 0.6), ct));
            rows.Add(new MemRow($"SSD {load.Drive} \u00B7 leitura sequencial", $"{load.SeqReadMBs:N0} MB/s", "Pacote de 512 MB, sem cache do Windows."));
            rows.Add(new MemRow("Assets pequenos", $"{load.FilesPerSec:N0} arq/s",
                                $"Mil arquivos de 64 KB com 8 threads ({load.SmallFilesMBs:N0} MB/s), como engines modernas."));
            rows.Add(new MemRow("Carregamento do mapa", $"{load.MapLoadSeconds:0.00} s", "Pacote + assets: quanto menor, mais rápido o jogo carrega."));
            Show();

            MemStatus.Text = "Concluído \u00B7 arquivos de teste apagados";
            // Nota para a barra do histórico: mais rápido = maior (inverso da latência × velocidade de carga).
            SaveBenchRecord("mem", 1000 / lat + 10 / load.MapLoadSeconds,
                            $"{lat:0} ns \u00B7 {bw.Read:0} GB/s \u00B7 mapa {load.MapLoadSeconds:0.00} s");
        }
        catch (OperationCanceledException) { MemStatus.Text = "Cancelado (arquivos de teste apagados)"; }
        catch (Exception ex) { MemStatus.Text = "Não foi possível concluir o teste de memória. (" + ex.Message + ")"; }
        finally
        {
            timer.Stop();
            MemProgress.ScaleX = 0;
            SetGameBenchRunning(BtnMemBench, false);
        }
    }


    private GpuRtBench? _rtBench;

    private static string PresetName(string p) => p switch { "normal" => "Normal", "extrema" => "Extrema", _ => "Alta" };

    /// <summary>Histórico: cada barra compara com o melhor resultado do MESMO preset e resolução (só isso é comparável).</summary>
    private List<MeterItem> RtHistoryItems()
    {
        var list = Runtime.Settings.BenchRecords.Where(r => r.Test.StartsWith("rt:")).OrderByDescending(r => r.Date).ToList();
        var best = list.GroupBy(r => r.Test).ToDictionary(g => g.Key, g => g.Max(r => r.Score));
        return list.Select(r => new MeterItem($"{r.Date:dd/MM HH:mm}", r.Summary, best[r.Test] > 0 ? r.Score / best[r.Test] : 0)).ToList();
    }

    private async void BtnRtBench_Click(object sender, RoutedEventArgs e)
    {
        if (Runtime.GameBenchRunning) { _rtBench?.Cancel(); return; }
        if (Runtime.AnyBenchRunning || Runtime.TestRunning) { RtStatus.Text = "Termine o outro teste antes."; return; }

        string adapterName = Runtime.Gpus.Count > 0 ? Runtime.Gpus[0].Name : "";
        RtStatus.Text = "Verificando suporte a ray tracing…";
        string? why = await Task.Run(() => GpuRtBench.CheckSupport(adapterName));
        if (why != null) { RtStatus.Text = why; return; }

        var size = (CheckedTag(RtResPanel) ?? "2560x1440").Split('x').Select(int.Parse).ToArray();
        string preset = CheckedTag(RtPresetPanel) ?? "alta";
        bool quick = CheckedTag(RtModePanel) == "quick";
        _rtBench = new GpuRtBench
        {
            Width = size[0], Height = size[1], Preset = preset, AdapterName = adapterName, Passes = 3,
            Warmup = TimeSpan.FromSeconds(quick ? 5 : 20), PassDuration = TimeSpan.FromSeconds(quick ? 10 : 30),
        };
        var bench = _rtBench;
        SetGameBenchRunning(BtnRtBench, true);
        RtResult.ItemsSource = null;
        RtVerdict.Text = "";
        var timer = _rtTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) =>
        {
            RtFpsNow.Text = bench.CurrentFps > 0 ? $"{bench.CurrentFps:0}" : "—";
            RtPhase.Text = bench.Phase.Length > 0 ? bench.Phase : "—";
            RtProgress.ScaleX = bench.Progress;
            RtStatus.Text = $"Rodando \u00B7 {size[0]}x{size[1]} \u00B7 {PresetName(preset)} \u00B7 {bench.Progress:P0}";
        }, Dispatcher);
        timer.Start();

        // Igual à cena de jogo: sensores e overlay pausados (consultas ao driver geram engasgos no frametime).
        Runtime.GpuBenchActive = true;
        bool overlayWasOn = Runtime.OverlayVisible;
        if (overlayWasOn) Runtime.SetOverlayEnabled(false);
        GpuRtResult? r;
        try
        {
            r = await Task.Factory.StartNew(bench.Run, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
        finally
        {
            timer.Stop();
            _rtTimer = null;
            Runtime.GpuBenchActive = false;
            if (overlayWasOn) Runtime.SetOverlayEnabled(true);
            SetGameBenchRunning(BtnRtBench, false);
            RtProgress.ScaleX = 0;
            RtFpsNow.Text = "—";
        }
        RtPhase.Text = "—";

        if (r == null)
        {
            RtStatus.Text = bench.Cancelled ? "Cancelado" : "Não foi possível concluir o teste de Ray Tracing. (" + bench.Error + ")";
            return;
        }
        string driver = await Task.Run(() => DriverVersionOf(r.Adapter));
        RtStatus.Text = $"Concluído \u00B7 {r.Adapter}" + (driver.Length > 0 ? $" \u00B7 driver {driver}" : "");
        RtVerdict.Text = r.Reliable
            ? $"✔ Resultado confiável: as 3 passadas variaram só {r.VariationPct:0.0}%."
            : $"⚠ Variação de {r.VariationPct:0.0}% entre as passadas (acima de 3%). Algo atrapalhou: programa em segundo plano, " +
              "temperatura ou limite de energia. Feche outros programas e rode de novo antes de comparar.";
        var rows = new List<KeyValuePair<string, string>>
        {
            new("Nota", $"{r.Score:N0} pts"),
            new("FPS (mediana)", $"{r.MedianFps:0.0}"),
            new("1% low (mediana)", $"{r.MedianLow1:0.0}"),
            new("Variação entre passadas", $"{r.VariationPct:0.0}%"),
            new("Raios por segundo (estimado)", $"{r.GigaRaysPerSec:0.0} bilhões"),
            new("preset \u00B7 resolução", $"{PresetName(r.Preset)} \u00B7 {r.Width}x{r.Height}"),
        };
        for (int i = 0; i < r.Passes.Count; i++)
            rows.Add(new($"Passada {i + 1}", $"{r.Passes[i].AvgFps:0.0} FPS \u00B7 1% low {r.Passes[i].Low1Fps:0.0}"));
        RtResult.ItemsSource = rows;
        SaveBenchRecord($"rt:{r.Preset}:{r.Height}",
                        r.Score, $"{r.Score:N0} pts \u00B7 {r.MedianFps:0} FPS \u00B7 {PresetName(r.Preset)} {r.Height}p" + (r.Reliable ? "" : " \u00B7 instável"));
    }

    private static string DriverVersionOf(string adapter)
    {
        try
        {
            using var s = new System.Management.ManagementObjectSearcher("SELECT Name, DriverVersion FROM Win32_VideoController");
            foreach (System.Management.ManagementObject mo in s.Get())
                if (mo["Name"] is string n && adapter.Contains(n.Trim(), StringComparison.OrdinalIgnoreCase) || mo["Name"] is string n2 && n2.Contains(adapter, StringComparison.OrdinalIgnoreCase))
                    return mo["DriverVersion"]?.ToString() ?? "";
        }
        catch { }
        return "";
    }

    // ================= Benchmark de disco =================

    private void InitDiskBench()
    {
        if (Runtime.GameBenchRunning) return; // não mexe nos botões durante um teste
        string? keep = CheckedTag(DiskDrivePanel);
        DiskDrivePanel.Children.Clear();
        var drives = DiskBench.Drives();
        if (drives.Count == 0)
        {
            DiskStatus.Text = "Nenhuma unidade com espaço livre suficiente para o teste (mínimo 1,5 GB).";
            BtnDiskBench.IsEnabled = false;
            BtnDiskScan.IsEnabled = false;
            return;
        }
        BtnDiskBench.IsEnabled = true;
        BtnDiskScan.IsEnabled = true;
        string pick = keep != null && drives.Any(d => d.Root == keep) ? keep
                    : drives.FirstOrDefault(d => d.Root.StartsWith("C", StringComparison.OrdinalIgnoreCase)).Root ?? drives[0].Root;
        foreach (var (root, text) in drives)
        {
            var rb = new RadioButton
            {
                Content = text, Tag = root, GroupName = "DiskDrive",
                Style = (Style)FindResource("Chip"), IsChecked = root == pick,
            };
            System.Windows.Automation.AutomationProperties.SetName(rb, "Unidade " + text);
            DiskDrivePanel.Children.Add(rb);
        }
    }

    private async void BtnDiskBench_Click(object sender, RoutedEventArgs e)
    {
        if (Runtime.GameBenchRunning) { Runtime.GameBenchCts?.Cancel(); return; }
        if (Runtime.AnyBenchRunning || Runtime.TestRunning) { DiskStatus.Text = "Termine o outro teste antes."; return; }

        string root = CheckedTag(DiskDrivePanel) ?? "";
        if (root.Length == 0) { DiskStatus.Text = "Escolha uma unidade."; return; }
        long fileMb = long.Parse(CheckedTag(DiskSizePanel) ?? "1024");

        Runtime.GameBenchCts = new CancellationTokenSource();
        var ct = Runtime.GameBenchCts.Token;
        SetGameBenchRunning(BtnDiskBench, true);
        BtnDiskScan.IsEnabled = false;
        DiskDrivePanel.IsEnabled = DiskSizePanel.IsEnabled = false;
        DiskResult.ItemsSource = null;
        (string Phase, double Frac) progress = ("Preparando…", 0);
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Normal, (_, _) =>
        {
            DiskStatus.Text = progress.Phase;
            DiskProgress.ScaleX = progress.Frac;
        }, Dispatcher);
        timer.Start();

        try
        {
            // Os sensores consultam o driver do disco: pausa durante o teste para não atrapalhar a medição.
            Runtime.GpuBenchActive = true;
            var r = await Task.Run(() => DiskBench.Run(root, fileMb, (phase, f) => progress = (phase, f), ct), ct);
            ct.ThrowIfCancellationRequested();

            var rows = new List<MemRow>
            {
                new("Leitura sequencial", $"{r.SeqReadMBs:N0} MB/s", "Blocos de 1 MB. Mede copiar arquivos grandes e carregar jogos."),
                new("Escrita sequencial", $"{r.SeqWriteMBs:N0} MB/s", "Blocos de 1 MB, direto no disco. SSDs com cache SLC caem depois de gravar dezenas de GB."),
                new("Leitura 4 KB aleatória (1 por vez)", $"{r.ReadIopsQ1:N0} IOPS", $"Latência média de {r.ReadLatencyUs:0.0} µs. É o que define a sensação de rapidez do sistema e dos programas."),
                new("Escrita 4 KB aleatória (1 por vez)", $"{r.WriteIopsQ1:N0} IOPS", $"Latência média de {r.WriteLatencyUs:0.0} µs."),
                new("Leitura 4 KB aleatória (8 em paralelo)", $"{r.ReadIopsQ8:N0} IOPS", "Várias leituras ao mesmo tempo, como ao abrir muitos programas."),
            };
            DiskResult.ItemsSource = rows;
            DiskStatus.Text = $"Concluído em {r.Drive} \u00B7 arquivo de teste ({r.FileMb} MB) apagado";
            SaveBenchRecord("disk", r.Score,
                $"{r.Drive} \u00B7 {r.SeqReadMBs:N0}/{r.SeqWriteMBs:N0} MB/s \u00B7 4K {r.ReadIopsQ1 / 1000:0.#}k IOPS");
        }
        catch (OperationCanceledException) { DiskStatus.Text = "Cancelado (arquivo de teste apagado)"; }
        catch (Exception ex)
        {
            var inner = (ex as AggregateException)?.InnerException ?? ex;
            DiskStatus.Text = "Não foi possível concluir o teste de disco. (" + inner.Message + ")";
        }
        finally
        {
            Runtime.GpuBenchActive = false;
            timer.Stop();
            DiskProgress.ScaleX = 0;
            DiskDrivePanel.IsEnabled = DiskSizePanel.IsEnabled = true;
            BtnDiskScan.IsEnabled = true;
            SetGameBenchRunning(BtnDiskBench, false);
        }
    }


    private async void BtnDiskScan_Click(object sender, RoutedEventArgs e)
    {
        if (Runtime.GameBenchRunning) { Runtime.GameBenchCts?.Cancel(); return; }
        if (Runtime.AnyBenchRunning || Runtime.TestRunning) { DiskStatus.Text = "Termine o outro teste antes."; return; }

        string root = CheckedTag(DiskDrivePanel) ?? "";
        if (root.Length == 0) { DiskStatus.Text = "Escolha uma unidade."; return; }
        bool full = (CheckedTag(DiskScanPanel) ?? "quick") == "full";
        if (full)
        {
            var confirm = ThemedDialog.Show(
                "A verificação completa lê toda a unidade e pode levar horas.\n\nVocê pode cancelar a qualquer momento. Deseja continuar?",
                "PURGEX - Verificação de disco",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;
        }

        Runtime.GameBenchCts = new CancellationTokenSource();
        var ct = Runtime.GameBenchCts.Token;
        SetGameBenchRunning(BtnDiskScan, true);
        BtnDiskBench.IsEnabled = false;
        DiskDrivePanel.IsEnabled = DiskSizePanel.IsEnabled = DiskScanPanel.IsEnabled = false;
        DiskResult.ItemsSource = null;
        (string Phase, double Frac) progress = ("Preparando…", 0);
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Normal, (_, _) =>
        {
            DiskStatus.Text = progress.Phase;
            DiskProgress.ScaleX = progress.Frac;
        }, Dispatcher);
        timer.Start();

        try
        {
            Runtime.GpuBenchActive = true; // pausa a leitura dos sensores de disco durante a varredura
            var r = await Task.Run(() => DiskSurfaceScan.Run(root, full, (t, f) => progress = (t, f), ct), ct);

            string verdict = r.BadSectors > 0
                ? "DEFEITO: há setores que não puderam ser lidos. Faça backup agora e considere trocar o disco."
                : r.SlowReads > 5 ? "Atenção: várias leituras muito lentas. Confira a saúde (SMART) do disco."
                : "Nenhum setor ruim encontrado.";
            var rows = new List<MemRow>
            {
                new("Resultado", r.BadSectors > 0 ? "COM DEFEITO" : r.SlowReads > 5 ? "ATENÇÃO" : "OK", verdict),
                new("Setores ilegíveis (4 KB)", r.BadSectors.ToString("N0"), r.BadRanges.Count > 0
                    ? "Primeiros locais: " + string.Join(", ", r.BadRanges.Take(5).Select(b => $"{b.Offset / 1048576.0:N0} MB"))
                    : "Cada falha de leitura é um setor com problema."),
                new("Leituras lentas", r.SlowReads.ToString("N0"), "Blocos de 4 MB que demoraram mais de 0,7 s. Poucos são normais em HD."),
                new("Lido", $"{r.ScannedBytes / 1073741824.0:0.0} GB", full ? "Volume inteiro." : "Amostra de cerca de 10% do volume (modo rápido)."),
                new("Velocidade média", $"{r.AvgMBs:N0} MB/s", "Quedas fortes no meio da varredura indicam região com problema."),
            };
            DiskResult.ItemsSource = rows;
            DiskStatus.Text = (r.Cancelled ? "Cancelado" : "Concluído") + $" em {r.Drive} \u00B7 {verdict}";
        }
        catch (OperationCanceledException) { DiskStatus.Text = "Cancelado."; }
        catch (Exception ex)
        {
            var inner = (ex as AggregateException)?.InnerException ?? ex;
            DiskStatus.Text = "Não foi possível concluir o teste de disco. (" + inner.Message + ")";
        }
        finally
        {
            Runtime.GpuBenchActive = false;
            timer.Stop();
            DiskProgress.ScaleX = 0;
            BtnDiskBench.IsEnabled = true;
            DiskDrivePanel.IsEnabled = DiskSizePanel.IsEnabled = DiskScanPanel.IsEnabled = true;
            SetGameBenchRunning(BtnDiskScan, false);
        }
    }
}
