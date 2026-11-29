using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Speech.Synthesis;
using WinForms = System.Windows.Forms;
using Drawing = System.Drawing;
using Microsoft.Toolkit.Uwp.Notifications;
using Windows.UI.Notifications;
using LibreHardwareMonitor.Hardware;

namespace PurgeX;

public partial class MascotWindow : Window
{
    private readonly SensorMonitor _monitor;
    private readonly Random _rng = new();
    private static readonly Random _blinkRng = new();
    private bool _pinned = true;
    private DateTime _lastTip = DateTime.MinValue;
    private string _lastForeground = "";
    private DateTime _lastForegroundTip = DateTime.MinValue;
    private string _currentAction = "none";
    private bool _dnd;
    private bool _gameMode;
    private bool _presentationMode;
    private bool _menuOpen;
    private DateTime _lastAlert = DateTime.MinValue;
    private DateTime _lastFpsAlert = DateTime.MinValue;
    private DateTime _lastDiskAlert = DateTime.MinValue;
    private DateTime _lastRamAlert = DateTime.MinValue;
    private DateTime _lastDailySample = DateTime.MinValue;
    private DateTime _lastInteraction = DateTime.Now;
    private bool _sleeping;
    private Point _dragStart;
    private bool _dragging;
    private readonly List<string> _tipHistory = new();
    private readonly List<MascotAlert> _alertHistory = new();

    private sealed class MascotAlert
    {
        public DateTime Time { get; init; } = DateTime.Now;
        public string Type { get; init; } = "Sistema";
        public string Message { get; init; } = "";
        public string? ActionLabel { get; init; }
        public Action? Action { get; init; }
    }
    private readonly DispatcherTimer _blinkTimer;
    private readonly DispatcherTimer _reminderTimer;
    private readonly DispatcherTimer _lookTimer;
    private readonly DispatcherTimer _animTimer;
    private readonly DispatcherTimer _bubbleHideTimer;
    private readonly TranslateTransform _look = new();
    private readonly ScaleTransform _blink = new(1, 1);
    // Cache do FPS: GetForegroundStats() ordena arrays, então no máximo 1x/s.
    private DateTime _lastFpsSample = DateTime.MinValue;
    private FrameStats? _lastForegroundStats;

    private sealed class ParticleDot
    {
        public Ellipse Element { get; init; } = null!;
        public double X { get; init; }
        public double Y { get; init; }
        public double Size { get; init; }
    }
    private readonly List<ParticleDot> _particles = new();

    private readonly SpeechSynthesizer _voice = new();
    private readonly List<string> _frames = new();
    private readonly List<BitmapSource> _spriteFrames = new();
    private WinForms.NotifyIcon? _tray;
    private int _frameIndex;
    private string _animState = "idle";
    private readonly Dictionary<string, double> _stateSpeeds = new()
    {
        ["idle"] = 1.0,
        ["alert"] = 2.0,
        ["happy"] = 1.5,
        ["thinking"] = 1.2
    };

    public Func<string, string>? ApplyAction { get; set; }
    public AppSettings? Settings { get; set; }
    public FrameMonitor? Frames { get; set; }

    private static readonly string[] AvatarOptions = { "🤖", "🦊", "🐱", "🐼", " aliens".Trim(), "🧠", "⚡" };
    private static readonly string[] ColorOptions = { "#EF4444", "#3B82F6", "#22C55E", "#F59E0B", "#A855F7", "#EC4899" };

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    public MascotWindow(SensorMonitor monitor)
    {
        _monitor = monitor;
        InitializeComponent();
        BuildParticleField();
        try
        {
            var iconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
            Drawing.Icon? icon = System.IO.File.Exists(iconPath)
                ? new Drawing.Icon(iconPath)
                : Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? AppContext.BaseDirectory);
            _tray = new WinForms.NotifyIcon
            {
                Icon = icon ?? Drawing.SystemIcons.Application,
                Visible = true,
                Text = "Krats"
            };
        }
        catch { }
        // Transform group para olhar + piscar
        var group = new TransformGroup();
        group.Children.Add(_look);
        group.Children.Add(_blink);
        Avatar.RenderTransform = group;
        Avatar.RenderTransformOrigin = new Point(0.5, 0.5);

        // Piscar de verdade: anima a Opacity dos olhinhos da esfera. O EyeLook
        // (direcao) e o EyeScale (pulso do idle) ficam intactos.
        _blinkTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(_blinkRng.Next(3000, 7000)) };
        _blinkTimer.Tick += (_, _) =>
        {
            _blinkTimer.Interval = TimeSpan.FromMilliseconds(_blinkRng.Next(3000, 7000));
            BlinkEyes();
        };
        _blinkTimer.Start();

        _lookTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        _lookTimer.Tick += (_, _) =>
        {
            try
            {
                var screen = WinForms.Cursor.Position; // global
                var winPos = PointToScreen(new Point(0, 0));
                double cx = winPos.X + ActualWidth / 2;
                double cy = winPos.Y + ActualHeight / 2;
                double dx = (screen.X - cx) / 200.0;
                double dy = (screen.Y - cy) / 200.0;
                double targetY = Math.Clamp(dy * 6, -6, 6);
                // FPS amostrado no máximo 1x/s (GetForegroundStats() faz arrays/OrderBy).
                if ((DateTime.Now - _lastFpsSample).TotalMilliseconds >= 1000)
                {
                    _lastFpsSample = DateTime.Now;
                    _lastForegroundStats = Frames?.GetForegroundStats();
                }
                // se FPS ativo, dá uma olhadinha pra cima de vez em quando
                if (_lastForegroundStats != null && DateTime.Now.Second % 5 < 2)
                    targetY = Math.Min(targetY, -3);
                _look.X = Math.Clamp(dx * 6, -6, 6);
                _look.Y = targetY;
                ApplyEyeLook();
            }
            catch { }
        };
        _lookTimer.Start();

        _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _animTimer.Tick += (_, _) => AdvanceFrame();
        _animTimer.Start();
        LoadFrames("idle");

        _bubbleHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _bubbleHideTimer.Tick += (_, _) =>
        {
            _bubbleHideTimer.Stop();
            if (QuestionBox.IsFocused || !string.IsNullOrWhiteSpace(QuestionBox.Text))
            {
                _bubbleHideTimer.Start();
                return;
            }
            Bubble.Visibility = Visibility.Collapsed;
        };

        int mins = Settings?.MascotReminderMinutes ?? 45;
        if (mins < 5) mins = 45;
        _reminderTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(mins) };
        _reminderTimer.Tick += (_, _) =>
        {
            if (!IsVisible || _dnd) return;
            if (Settings != null && !Settings.MascotReminderEnabled) return;
            string text = Settings?.MascotReminderText ?? "Hora de uma pausa e beber água!";
            Message.Text = "💧 " + text;
            Avatar.Text = "😊";
            _lastTip = DateTime.Now;
            SetAnimState("happy");
            Speak(text);
        };
        if (Settings == null || Settings.MascotReminderEnabled) _reminderTimer.Start();

        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) ResumeMascotTimers();
            else PauseMascotTimers();
        };
        if (!IsVisible) PauseMascotTimers();

        MouseMove += Mascot_MouseMove;

        Loaded += (_, _) =>
        {
            if (double.IsNaN(Left) || double.IsNaN(Top))
            {
                var work = SystemParameters.WorkArea;
                Left = work.Right - Width - 16;
                Top = work.Bottom - Height - 16;
            }
            ApplyPersonalization();
            ApplyMood(); // tema inicial (claro/escuro) já aplicado ao abrir
            ApplyLayout();
            ApplyMascotStyle(); // estilo salvo: particles (padrão) ou byte
            SetMascotVisualState("idle");
            TryLoadMascotSpriteSheet();
            // Saudação inicial
            int h = DateTime.Now.Hour;
            string greet = h < 12 ? "Bom dia! Krats pronto para monitorar." :
                           h < 18 ? "Boa tarde! Krats pronto para ajudar." :
                           "Boa noite! Krats vigiando o PC.";
            Message.Text = greet;
            _lastTip = DateTime.Now;
        };
        MouseLeftButtonDown += (_, e) =>
        {
            _dragStart = PointToScreen(e.GetPosition(this));
            _dragging = false;
            _lastInteraction = DateTime.Now;
            WakeUp();
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (_dragging)
            {
                _dragging = false;
                return; // arrasto não conta como clique no balão
            }
            var end = PointToScreen(e.GetPosition(this));
            if (Math.Abs(end.X - _dragStart.X) < 6 && Math.Abs(end.Y - _dragStart.Y) < 6)
            {
                if (e.ClickCount >= 2)
                {
                    Bubble.Visibility = Visibility.Visible;
                    _bubbleHideTimer.Stop(); // painel completo: não auto-oculta
                    return;
                }
                if (Bubble.Visibility == Visibility.Visible)
                {
                    _bubbleHideTimer.Stop();
                    Bubble.Visibility = Visibility.Collapsed;
                }
                else
                {
                    Bubble.Visibility = Visibility.Visible;
                    _bubbleHideTimer.Stop();
                    _bubbleHideTimer.Start();
                    Dispatcher.BeginInvoke(new Action(() => { QuestionBox.Focus(); }), DispatcherPriority.Input);
                }
            }
        };
    }

    public void Update()
    {
        UpdateMetrics();
        UpdateFps();
        DetectForeground();
        CheckAlerts();
        CheckSleep();
        RecordDailyStat();
        UpdateTip();
    }

    private void RecordDailyStat()
    {
        if (Settings == null) return;
        if ((DateTime.Now - _lastDailySample).TotalSeconds < 60) return;
        _lastDailySample = DateTime.Now;
        try
        {
            string day = DateTime.Now.ToString("yyyy-MM-dd");
            var stat = Settings.MascotDailyStats.FirstOrDefault(s => s.Date == day);
            if (stat == null)
            {
                stat = new MascotDailyStat { Date = day };
                Settings.MascotDailyStats.Add(stat);
                if (Settings.MascotDailyStats.Count > 7)
                    Settings.MascotDailyStats.RemoveAt(0);
            }
            int n = stat.Samples;
            double ct = _monitor.CpuTemperature ?? 0;
            double gt = _monitor.Rows.Where(r => r.HardwareType.ToString().StartsWith("Gpu") && r.Type == SensorType.Temperature && r.RawValue.HasValue).Select(r => (double)r.RawValue!.Value).DefaultIfEmpty(0).Max();
            var (total, avail) = Optimizer.MemoryStatus();
            double ram = CoreLogic.UsedPercent(total, avail);
            stat.CpuTempAvg = (stat.CpuTempAvg * n + ct) / (n + 1);
            stat.GpuTempAvg = (stat.GpuTempAvg * n + gt) / (n + 1);
            stat.RamPctAvg = (stat.RamPctAvg * n + ram) / (n + 1);
            stat.CpuTempMax = Math.Max(stat.CpuTempMax, ct);
            stat.GpuTempMax = Math.Max(stat.GpuTempMax, gt);
            stat.RamPctMax = Math.Max(stat.RamPctMax, ram);
            stat.Samples = n + 1;
            var fps = Frames?.GetForegroundStats();
            if (fps != null && fps.Fps > 0)
            {
                stat.FpsAvg = (stat.FpsAvg * stat.FpsSamples + fps.Fps) / (stat.FpsSamples + 1);
                stat.FpsSamples++;
            }
            Settings.Save();
        }
        catch { }
    }

    private void UpdateFps()
    {
        if (!IsVisible) return;
        try
        {
            var stats = Frames?.GetForegroundStats();
            if (stats != null)
            {
                _look.Y = -4;
                if (stats.Fps < 30 && (DateTime.Now - _lastFpsAlert).TotalSeconds > 60)
                {
                    _lastFpsAlert = DateTime.Now;
                    ShowAlert($"⚠ FPS baixo em {stats.ProcessName}: {stats.Fps:0} FPS (1% low {stats.Low1Fps:0}). Feche apps, reduza gráficos ou ative Alto desempenho.", "Ir para correção", () => ApplyAction?.Invoke("overlay"), "FPS");
                }
            }
        }
        catch { }
    }

    private void CheckSleep()
    {
        if (!IsVisible || _dnd) return;
        if (_sleeping) return;
        // Avatar dinâmico por hora (só se não personalizado)
        if (Settings != null && Settings.MascotAvatar == "🤖" && KratsImage.Visibility != Visibility.Visible)
        {
            int hr = DateTime.Now.Hour;
            Avatar.Text = (hr >= 6 && hr < 18) ? "🌞" : "🌙";
        }
        if ((DateTime.Now - _lastInteraction).TotalMinutes >= 5)
        {
            _sleeping = true;
            Message.Text = "Zzz… Krats dormiu. Clique para acordar.";
            Avatar.Text = "😴";
            SetAnimState("idle");
            // Soneca visual da esfera: esmaece, congela os giros e esconde o balao.
            // Baseado apenas na interacao com o mascote (_lastInteraction), sem P/Invoke.
            try
            {
                _eyeBlinkStoryboard?.Stop();
                _eyeBlinkStoryboard = null;
                _sparkleStoryboard?.Stop();
                _sparkleStoryboard = null;
                _mascotStateStoryboard?.Stop();
                _mascotStateStoryboard = null;
                if (ParticleSphere != null) ParticleSphere.Opacity = 0.25;
                if (FieldRotate != null) FieldRotate.Angle = 0;
                if (OrbitRotate1 != null) OrbitRotate1.Angle = 0;
                if (OrbitRotate2 != null) OrbitRotate2.Angle = 0;
                if (Bubble != null) { Bubble.Visibility = Visibility.Collapsed; _bubbleHideTimer?.Stop(); }
            }
            catch { }
        }
    }

    private void WakeUp()
    {
        if (!_sleeping) return;
        _sleeping = false;
        _lastInteraction = DateTime.Now;
        Message.Text = "Krats acordou!";
        Avatar.Text = "🤖";
        // Retoma as animacoes do estado visual que estava ativo antes da soneca.
        try
        {
            _mascotStateStoryboard = null;
            SetMascotVisualState(_mascotVisualState);
            _blinkTimer.Interval = TimeSpan.FromMilliseconds(_blinkRng.Next(3000, 7000));
        }
        catch { }
    }

    /// <summary>
    /// Mostra um alerta no balão ao abrir o mascote — sem Toast (evita dupla notificação).
    /// </summary>
    public void AnnounceOnOpen(string msg, string? actionLabel = null, Action? action = null, string type = "Sistema")
    {
        _alertHistory.Add(new MascotAlert { Time = DateTime.Now, Type = type, Message = msg, ActionLabel = actionLabel, Action = action });
        if (_alertHistory.Count > 30) _alertHistory.RemoveAt(0);
        if (Settings?.MascotSilentMode == true) { RefreshAlertsPanel(); return; }

        // Abre o balão de verdade (o ShowAlert só trocava o texto, passava despercebido).
        if (Bubble != null)
        {
            Bubble.Visibility = Visibility.Visible;
            _bubbleHideTimer?.Stop();
            _bubbleHideTimer?.Start();
        }
        // Avatar está invisível: o "!" vai para o balão, sem apagar Avatar.Text.
        Message.Text = "❗ " + msg;
        Avatar.Text = "!";
        _lastTip = DateTime.Now;
        _lastAlert = DateTime.Now;
        SetAnimState("alert");
        // "Acenar": a esfera nao tem braco — a saudacao e um pulso de boas-vindas
        // no campo de particulas mais uma piscada dos olhinhos.
        WelcomePulse();
        BlinkEyes();
        AppendChat("Krats", msg, actionLabel, action);
        RefreshAlertsPanel();
    }

    private void ShowAlert(string msg, string? actionLabel = null, Action? action = null, string type = "Sistema")
    {
        _alertHistory.Add(new MascotAlert { Time = DateTime.Now, Type = type, Message = msg, ActionLabel = actionLabel, Action = action });
        if (_alertHistory.Count > 30) _alertHistory.RemoveAt(0);
        if (Settings?.MascotSilentMode == true) { RefreshAlertsPanel(); return; }
        Message.Text = msg;
        Avatar.Text = "😰";
        _lastTip = DateTime.Now;
        _lastAlert = DateTime.Now;
        SetAnimState("alert");
        // Deteccao de problema: susto visual tambem na esfera de particulas.
        SetMascotVisualState("alert");
        Speak(msg);
        AppendChat("Krats", msg, actionLabel, action);
        RefreshAlertsPanel();
        try
        {
            var content = new ToastContentBuilder().AddText("Krats").AddText(msg).GetToastContent();
            var notifier = ToastNotificationManagerCompat.CreateToastNotifier();
            notifier.Show(new ToastNotification(content.GetXml()));
        }
        catch { try { _tray?.ShowBalloonTip(3000, "Krats", msg, WinForms.ToolTipIcon.Warning); } catch { } }
    }

    private void CheckAlerts()
    {
        if (!IsVisible) return;
        if ((DateTime.Now - _lastAlert).TotalSeconds < 60) return;
        try
        {
            var ct = _monitor.CpuTemperature;
            if (ct.HasValue && ct.Value >= 85)
            {
                ShowAlert($"⚠ CPU quente: {ct:0}°C. Verifique cooler e fluxo de ar.", "Ir para correção", () => ApplyAction?.Invoke("sensors"), "CPU");
                return;
            }
            if ((DateTime.Now - _lastDiskAlert).TotalMinutes > 60)
            {
                var c = new System.IO.DriveInfo("C");
                if (c.IsReady && c.AvailableFreeSpace < 10L * 1024 * 1024 * 1024)
                {
                    _lastDiskAlert = DateTime.Now;
                    ShowAlert($"⚠ Pouco espaço no C: {c.AvailableFreeSpace / 1073741824.0:0.0} GB livres. Use a Limpeza.", "Ir para correção", () => ApplyAction?.Invoke("clean"), "Disco");
                    return;
                }
            }
            if ((DateTime.Now - _lastRamAlert).TotalMinutes > 30)
            {
                var mem = PurgeX.Optimizer.MemoryStatus();
                if (mem.Total > 0)
                {
                    double pct = 100.0 * (mem.Total - mem.Available) / mem.Total;
                    if (pct >= 92)
                    {
                        _lastRamAlert = DateTime.Now;
                        ShowAlert($"⚠ RAM alta: {pct:0}% em uso. Feche apps ou use Limpar RAM.", "Ir para correção", () => ApplyAction?.Invoke("clean"), "RAM");
                        return;
                    }
                }
            }
        }
        catch { }
    }
    private void DetectForeground()
    {
        if (!IsVisible) return;
        try
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return;
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return;
            string name;
            try { name = Process.GetProcessById((int)pid).ProcessName; } catch { return; }
            if (string.IsNullOrWhiteSpace(name) || name.Equals("PurgeX", StringComparison.OrdinalIgnoreCase)) return;
            if (name.Equals(_lastForeground, StringComparison.OrdinalIgnoreCase)) return;
            _lastForeground = name;
            string suggestion = SuggestForProcess(name);
            bool game = IsGameProcess(name);
            _dnd = game;
            _gameMode = game;
            ApplyGameMode();
            if (!string.IsNullOrWhiteSpace(suggestion))
            {
                if (_dnd)
                    Message.Text = $"🎮 {name} em execução — modo discreto ativo.";
                else
                    Message.Text = $"App: {name}\n{suggestion}";
                _lastTip = DateTime.Now; // evita sobrescrever imediatamente
                Avatar.Text = _dnd ? "🎮" : "💡";
                _currentAction = ActionForProcess(name);
            }
        }
        catch { }
    }

    private static bool IsGameProcess(string name)
    {
        string n = name.ToLowerInvariant();
        return n.Contains("steam") || n.Contains("epic") || n.Contains("game") || n.Contains("valorant") ||
               n.Contains("cs2") || n.Contains("minecraft") || n.Contains("gta") || n.Contains("fortnite");
    }

    private static string SuggestForProcess(string name)
    {
        string n = name.ToLowerInvariant();
        if (n.Contains("chrome") || n.Contains("edge") || n.Contains("firefox") || n.Contains("brave") || n.Contains("opera"))
            return "Navegador aberto: feche abas pesadas e limpe cache para liberar RAM.";
        if (n.Contains("steam") || n.Contains("epic") || n.Contains("game") || n.Contains("valorant") || n.Contains("cs2") || n.Contains("minecraft"))
            return "Jogo detectado: ative alto desempenho e feche apps em segundo plano.";
        if (n.Contains("photoshop") || n.Contains("premiere") || n.Contains("blender") || n.Contains("afterfx") || n.Contains("davinci"))
            return "App pesado: feche outros programas e monitore temperatura.";
        if (n.Contains("discord") || n.Contains("teams") || n.Contains("zoom") || n.Contains("skype"))
            return "Comunicação aberta: se o jogo travar, feche overlays.";
        if (n.Contains("explorer"))
            return "Gerenciador de arquivos: use a Limpeza do PURGEX para liberar espaço.";
        return "Monitorando… use 'Dica' para sugestões do sistema.";
    }

    public void UpdateTip()
    {
        if (!IsVisible) return;
        if (_sleeping) return;
        if (_dnd) return; // modo foco: não sobrescrever com dicas normais
        string tip = BuildTip();
        if (!string.IsNullOrWhiteSpace(tip) && (DateTime.Now - _lastTip).TotalSeconds >= 8)
        {
            Message.Text = tip;
            _lastTip = DateTime.Now;
            Avatar.Text = tip.Contains("⚠") || tip.Contains("quente") || tip.Contains("alto") ? "😰" :
                          tip.Contains("✅") || tip.Contains("bem") || tip.Contains("ok") ? "😊" : "🤖";
            if (tip.Contains("⚠") || tip.Contains("quente") || tip.Contains("alto"))
                SetAnimState("alert");
            else if (tip.Contains("✅") || tip.Contains("bem") || tip.Contains("ok"))
                SetAnimState("happy");
            else
                SetAnimState("idle");
            if (!_tipHistory.Contains(tip)) _tipHistory.Add(tip);
            if (_tipHistory.Count > 10) _tipHistory.RemoveAt(0);
            Speak(tip);
        }
    }

    private void UpdateMetrics()
    {
        if (!IsVisible) return;
        try
        {
            var ct = _monitor.CpuTemperature;
            CpuMetric.Text = ct.HasValue ? $"{ct:0}°C" : "—";
            var gpuTemps = _monitor.Rows.Where(r => r.HardwareType.ToString().StartsWith("Gpu")
                                                && r.Type == SensorType.Temperature
                                                && r.RawValue.HasValue && r.RawValue.Value > 0)
                                       .Select(r => r.RawValue!.Value).ToList();
            GpuMetric.Text = gpuTemps.Count > 0 ? $"{gpuTemps.Max():0}°C" : "—";
            var cl = _monitor.CpuLoad;
            LoadMetric.Text = cl.HasValue ? $"{cl:0}%" : "—";
            // Sistema: RAM livre e disco C:
            try
            {
                long availRam = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
                double ramGb = availRam / 1073741824.0;
                string disk = "—";
                var c = new System.IO.DriveInfo("C");
                if (c.IsReady) disk = $"{c.AvailableFreeSpace / 1073741824.0:0.0} GB livres";
                SystemMetric.Text = $"RAM livre: {ramGb:0.0} GB  ·  C: {disk}";
            }
            catch { SystemMetric.Text = "—"; }
        }
        catch { }
    }

    private string BuildTip()
    {
        try
        {
            var cpuTemp = _monitor.CpuTemperature;
            var cpuLoad = _monitor.CpuLoad;
            var gpuTemps = _monitor.Rows.Where(r => r.HardwareType.ToString().StartsWith("Gpu")
                                                && r.Type == SensorType.Temperature
                                                && r.RawValue.HasValue && r.RawValue.Value > 0).Select(r => r.RawValue!.Value).ToList();
            var gpuTemp = gpuTemps.Count > 0 ? gpuTemps.Max() : (float?)null;
            var gpuLoad = _monitor.Rows.FirstOrDefault(r => r.HardwareType.ToString().StartsWith("Gpu")
                                                        && r.Type == SensorType.Load
                                                        && r.Name == "GPU Core")?.RawValue;
            var stats = Frames?.GetForegroundStats();

            if (cpuTemp is float ct && ct >= 85) return $"⚠ CPU quente: {ct:0} °C. Verifique cooler, pasta térmica e fluxo de ar.";
            if (gpuTemp is float gt && gt >= 85) return $"⚠ GPU quente: {gt:0} °C. Limpe poeira, confira fans e curva de ventoinha.";
            if (cpuLoad is float cl && cl >= 90) return $"CPU em {cl:0}%. Feche apps em segundo plano ou ative plano Alto desempenho.";
            if (gpuLoad is float gl && gl >= 95 && stats == null) return $"GPU a {gl:0}% sem jogo em primeiro plano. Verifique processos usando a GPU.";
            if (stats != null && stats.Fps < 45) return $"FPS baixo em {stats.ProcessName}: {stats.Fps:0} FPS. Feche apps, reduza qualidade gráfica ou ative Alto desempenho.";
            if (stats != null && stats.Fps >= 60) return $"✅ {stats.ProcessName} rodando a {stats.Fps:0} FPS. Tudo certo!";
            if (!_monitor.IsOpen) return "Detectando sensores… instale PawnIO se a CPU não aparecer.";
            var p = _monitor.DiagnoseCpuSensors();
            if (p != SensorMonitor.CpuSensorProblem.None) return "⚠ " + SensorMonitor.Explain(p);

            // RAM e disco
            try
            {
                var (total, avail) = Optimizer.MemoryStatus();
                int used = CoreLogic.UsedPercent(total, avail);
                if (used >= 85) return $"RAM em {used}%. Clique em 'Limpar RAM' ou feche programas pesados.";
                var c = new System.IO.DriveInfo("C");
                if (c.IsReady && c.AvailableFreeSpace < 15L * 1024 * 1024 * 1024) return $"Pouco espaço no C: ({c.AvailableFreeSpace / 1073741824.0:0.0} GB). Use a Limpeza para liberar espaço.";
            }
            catch { }

            string[] tips = {
                "✅ Sistema monitorado. Clique em 'Dica' para mais sugestões.",
                "Mantenha drivers atualizados na página Drivers.",
                "Use a Limpeza para liberar espaço e RAM.",
                "Benchmark antes/depois de mudanças para comparar desempenho.",
                "Ative Alto desempenho ao jogar para evitar queda de clock.",
                "Verifique a aba Inicialização para desativar apps desnecessários.",
            };
            return tips[_rng.Next(tips.Length)];
        }
        catch { return "Monitorando…"; }
    }
    private static string ActionForProcess(string name)
    {
        string n = name.ToLowerInvariant();
        if (n.Contains("chrome") || n.Contains("edge") || n.Contains("firefox") || n.Contains("brave") || n.Contains("opera")) return "clean";
        if (n.Contains("steam") || n.Contains("epic") || n.Contains("game") || n.Contains("valorant") || n.Contains("cs2") || n.Contains("minecraft")) return "highperf";
        if (n.Contains("photoshop") || n.Contains("premiere") || n.Contains("blender") || n.Contains("afterfx") || n.Contains("davinci")) return "optimize";
        return "optimize";
    }

    private void ApplyPersonalization()
    {
        if (Settings == null) return;
        Avatar.Text = string.IsNullOrWhiteSpace(Settings.MascotAvatar) ? "🤖" : Settings.MascotAvatar;
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(Settings.MascotAccent);
            Bubble.BorderBrush = new SolidColorBrush(color);
            if (Bubble.Effect is DropShadowEffect dse) dse.Color = color;
        }
        catch { }
        ApplyAnimSpeed();
    }

    private void ApplyMood()
    {
        if (Settings == null) return;
        bool good = Settings.MascotMood != "evil";
        if (good)
        {
            Bubble.Background = new SolidColorBrush(Color.FromRgb(245, 245, 250));
            Bubble.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
            Message.Foreground = new SolidColorBrush(Color.FromRgb(20, 20, 30));
            CpuMetric.Foreground = new SolidColorBrush(Color.FromRgb(20, 20, 30));
            GpuMetric.Foreground = new SolidColorBrush(Color.FromRgb(20, 20, 30));
            LoadMetric.Foreground = new SolidColorBrush(Color.FromRgb(20, 20, 30));
            SystemMetric.Foreground = new SolidColorBrush(Color.FromRgb(80, 80, 90));
        }
        else
        {
            Bubble.Background = new SolidColorBrush(Color.FromArgb(230, 20, 20, 23));
            Bubble.BorderBrush = new SolidColorBrush(Color.FromRgb(239, 68, 68));
            Message.Foreground = Brushes.White;
            CpuMetric.Foreground = Brushes.White;
            GpuMetric.Foreground = Brushes.White;
            LoadMetric.Foreground = Brushes.White;
            SystemMetric.Foreground = new SolidColorBrush(Color.FromRgb(138, 138, 138));
        }
    }

    private void ApplyAnimSpeed()
    {
        if (Settings == null) return;
        double speed = Settings == null || Settings.MascotAnimSpeed <= 0 ? 1.0 : Settings.MascotAnimSpeed;
        // base interval 4s / speed
        _blinkTimer.Interval = TimeSpan.FromSeconds(4.0 / speed);
        _animTimer.Interval = TimeSpan.FromMilliseconds(120.0 / speed);
    }

    public void ApplyLayout()
    {
        if (Settings == null) return;
        try
        {
            double scale = Settings.MascotScale <= 0 ? 1.0 : Settings.MascotScale;
            LayoutTransform = new ScaleTransform(scale, scale);
            Opacity = Math.Clamp(Settings.MascotOpacity, 0.3, 1.0);
            if (double.IsNaN(Left) || double.IsNaN(Top))
            {
                var work = SystemParameters.WorkArea;
                double w = Width * scale, h = Height * scale;
                string corner = Settings.MascotCorner ?? "BR";
                Left = corner.Contains("R") ? work.Right - w - 16 : work.Left + 16;
                Top = corner.Contains("B") ? work.Bottom - h - 16 : work.Top + 16;
            }
        }
        catch { }
    }

    private void BtnScale_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null) return;
        double[] opts = { 0.8, 1.0, 1.2, 1.4 };
        int idx = Array.IndexOf(opts, Settings.MascotScale);
        idx = (idx + 1) % opts.Length;
        Settings.MascotScale = opts[idx];
        Settings.Save();
        ApplyLayout();
    }

    private void BtnOpacity_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null) return;
        double[] opts = { 0.6, 0.8, 1.0 };
        int idx = Array.IndexOf(opts, Settings.MascotOpacity);
        idx = (idx + 1) % opts.Length;
        Settings.MascotOpacity = opts[idx];
        Settings.Save();
        ApplyLayout();
    }

    private void BtnCorner_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null) return;
        string[] opts = { "TL", "TR", "BL", "BR" };
        int idx = Array.IndexOf(opts, Settings.MascotCorner);
        idx = (idx + 1) % opts.Length;
        Settings.MascotCorner = opts[idx];
        Settings.MascotLeft = double.NaN;
        Settings.MascotTop = double.NaN;
        Settings.Save();
        Left = double.NaN;
        Top = double.NaN;
        ApplyLayout();
    }

    private void BtnAnimSpeed_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null) return;
        double[] opts = { 0.5, 1.0, 1.5, 2.0 };
        int idx = Array.IndexOf(opts, Settings.MascotAnimSpeed);
        idx = (idx + 1) % opts.Length;
        Settings.MascotAnimSpeed = opts[idx];
        Settings.Save();
        ApplyAnimSpeed();
        Message.Text = $"Velocidade de animação: {opts[idx]}x";
    }

    private void BtnMood_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null) return;
        Settings.MascotMood = Settings.MascotMood == "evil" ? "good" : "evil";
        Settings.Save();
        ApplyMood();
        Message.Text = Settings.MascotMood == "evil" ? "Krats está mal (tema escuro)." : "Krats está bem (tema claro).";
    }

    private void Speak(string text)
    {
        // Voz desativada por pedido do usuário.
        return;
    }

    private void BtnVoice_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null) return;
        Settings.MascotVoiceEnabled = !Settings.MascotVoiceEnabled;
        Settings.Save();
        Message.Text = "Voz indisponível nesta versão.";
        if (Settings.MascotVoiceEnabled) Speak("Voz ativada");
    }

    private void LoadFrames(string state)
    {
        _frames.Clear();
        _frameIndex = 0;
        try
        {
            string dir = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Krats");
            var files = System.IO.Directory.Exists(dir)
                ? System.IO.Directory.GetFiles(dir, $"{state}_*.png").OrderBy(f => f).ToList()
                : new List<string>();
            if (files.Count == 0 && state != "idle" && System.IO.Directory.Exists(dir))
            {
                files = System.IO.Directory.GetFiles(dir, "idle_*.png").OrderBy(f => f).ToList();
            }
            _frames.AddRange(files);
            double speed = (Settings?.MascotAnimSpeed ?? 1.0) * (_stateSpeeds.TryGetValue(state, out var s) ? s : 1.0);
            if (_frames.Count > 0)
            {
                _animTimer.Interval = TimeSpan.FromMilliseconds(120.0 / speed);
                KratsImage.Visibility = Visibility.Visible;
                LogoImage.Visibility = Visibility.Collapsed;
                Avatar.Visibility = Visibility.Collapsed;
                if (PixelAvatar != null) PixelAvatar.Visibility = Visibility.Collapsed;
                if (ParticleSphere != null) ParticleSphere.Opacity = 0;
            }
            else if (_spriteFrames.Count > 0)
            {
                _animTimer.Interval = TimeSpan.FromMilliseconds(167.0 / Math.Max(0.25, speed));
                KratsImage.Visibility = Visibility.Visible;
                LogoImage.Visibility = Visibility.Collapsed;
                Avatar.Visibility = Visibility.Collapsed;
                if (PixelAvatar != null) PixelAvatar.Visibility = Visibility.Collapsed;
                if (ParticleSphere != null) ParticleSphere.Opacity = 0;
            }
            else
            {
                _animTimer.Interval = TimeSpan.FromMilliseconds(120.0 / speed);
                KratsImage.Visibility = Visibility.Collapsed;
                LogoImage.Visibility = Visibility.Collapsed;
                Avatar.Visibility = Visibility.Collapsed;
                // O avatar vetorial antigo dá lugar à esfera de partículas.
                if (PixelAvatar != null) PixelAvatar.Visibility = Visibility.Collapsed;
                if (ParticleSphere != null && (_mascotVisualState == "idle" || _mascotVisualState == "scanning"))
                    ParticleSphere.Opacity = 0.3;
            }
            // Skins sequenciadas não podem aparecer por cima do byte.
            if (ByteStyleActive) ApplyByteVisibility();
        }
        catch { }
    }

    private void SetAnimState(string state)
    {
        if (state == _animState) return;
        _animState = state;
        LoadFrames(state);
    }

    private void AdvanceFrame()
    {
        try
        {
            if (_spriteFrames.Count > 0)
            {
                KratsImage.Source = _spriteFrames[_frameIndex % _spriteFrames.Count];
                _frameIndex = (_frameIndex + 1) % _spriteFrames.Count;
                return;
            }
            if (_frames.Count == 0) return;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(_frames[_frameIndex], UriKind.Absolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            KratsImage.Source = bmp;
            _frameIndex = (_frameIndex + 1) % _frames.Count;
        }
        catch { }
    }

    private void BtnReminder_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null) return;
        Settings.MascotReminderEnabled = !Settings.MascotReminderEnabled;
        Settings.Save();
        if (Settings.MascotReminderEnabled) _reminderTimer.Start(); else _reminderTimer.Stop();
        Message.Text = Settings.MascotReminderEnabled ? "Lembrete ativado." : "Lembrete desativado.";
    }

    private void BtnReminderInterval_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null) return;
        int[] opts = { 15, 30, 45, 60 };
        int idx = Array.IndexOf(opts, Settings.MascotReminderMinutes);
        idx = (idx + 1) % opts.Length;
        Settings.MascotReminderMinutes = opts[idx];
        Settings.Save();
        _reminderTimer.Interval = TimeSpan.FromMinutes(opts[idx]);
        Message.Text = $"Intervalo de lembrete: {opts[idx]} min.";
    }

    private void QuestionBox_GotFocus(object sender, RoutedEventArgs e)
    {
        SetAnimState("thinking");
        _bubbleHideTimer.Stop();
    }
    private void QuestionBox_LostFocus(object sender, RoutedEventArgs e)
    {
        SetAnimState("idle");
        _bubbleHideTimer.Stop();
        _bubbleHideTimer.Start();
    }

    private void ApplyGameMode()
    {
        try
        {
            if (ChatArea != null) ChatArea.Visibility = _gameMode ? Visibility.Collapsed : Visibility.Visible;
            if (ActionsArea != null) ActionsArea.Visibility = (_gameMode || !_menuOpen) ? Visibility.Collapsed : Visibility.Visible;
            if (_gameMode) Topmost = true;
        }
        catch { }
    }

    private string _alertFilter = "Todos";

    private void BtnHistory_Click(object sender, RoutedEventArgs e)
    {
        if (AlertsPanel == null) return;
        bool show = AlertsPanel.Visibility != Visibility.Visible;
        AlertsPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ChatScroll.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        if (show) RefreshAlertsPanel();
    }

    private void AlertFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string tag) return;
        _alertFilter = tag;
        foreach (var btn in new[] { AlertFilterAll, AlertFilterCpu, AlertFilterDisk, AlertFilterFps, AlertFilterRam })
        {
            if (btn == null) continue;
            btn.Background = new SolidColorBrush(Color.FromArgb(btn == b ? (byte)0x44 : (byte)0x22, 0xFF, 0xFF, 0xFF));
        }
        RefreshAlertsPanel();
    }

    private void RefreshAlertsPanel()
    {
        if (AlertsList == null) return;
        AlertsList.Children.Clear();
        IEnumerable<MascotAlert> items = _alertHistory;
        if (_alertFilter != "Todos") items = items.Where(a => string.Equals(a.Type, _alertFilter, StringComparison.OrdinalIgnoreCase));
        var list = items.OrderByDescending(a => a.Time).Take(20).ToList();
        if (list.Count == 0)
        {
            AlertsList.Children.Add(new TextBlock { Text = "Sem alertas para este filtro.", Foreground = Brushes.White, FontSize = 10, TextWrapping = TextWrapping.Wrap });
            return;
        }
        foreach (var a in list)
        {
            var card = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            card.Children.Add(new TextBlock
            {
                Text = $"[{a.Time:HH:mm}] [{a.Type}] {a.Message}",
                Foreground = Brushes.White,
                FontSize = 10,
                TextWrapping = TextWrapping.Wrap
            });
            if (!string.IsNullOrWhiteSpace(a.ActionLabel) && a.Action != null)
            {
                var btn = new Button
                {
                    Content = a.ActionLabel,
                    Background = new SolidColorBrush(Color.FromArgb(0x44, 0xEF, 0x44, 0x44)),
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(8, 3, 8, 3),
                    Margin = new Thickness(0, 4, 0, 0),
                    FontSize = 9,
                    Cursor = Cursors.Hand,
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                var act = a.Action;
                btn.Click += (_, _) => { try { act(); } catch { } };
                card.Children.Add(btn);
            }
            AlertsList.Children.Add(card);
        }
    }

    private void BtnSummary_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null || Settings.MascotDailyStats.Count == 0) { AppendChat("Krats", "Sem dados de desempenho ainda. Deixe o Krats rodando por alguns minutos."); return; }
        AppendChat("Krats", "Resumo diário (últimos 7 dias):");
        foreach (var s in Settings.MascotDailyStats.OrderByDescending(x => x.Date).Take(7))
        {
            string fps = s.FpsSamples > 0 ? $", FPS médio {s.FpsAvg:0}" : "";
            AppendChat("Krats", $"• {s.Date}: CPU {s.CpuTempAvg:0}/{s.CpuTempMax:0}°C, GPU {s.GpuTempAvg:0}/{s.GpuTempMax:0}°C, RAM {s.RamPctAvg:0}/{s.RamPctMax:0}%{fps} ({s.Samples} amostras)");
        }
    }

    private void BtnExport_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Settings == null || Settings.MascotDailyStats.Count == 0) { AppendChat("Krats", "Sem dados para exportar."); return; }
            string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Krats");
            System.IO.Directory.CreateDirectory(dir);
            string file = System.IO.Path.Combine(dir, $"krats-resumo-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            var lines = new List<string> { "Krats - Resumo diário", "" };
            foreach (var s in Settings.MascotDailyStats.OrderByDescending(x => x.Date).Take(7))
            {
                string fps = s.FpsSamples > 0 ? $", FPS médio {s.FpsAvg:0}" : "";
                lines.Add($"{s.Date}: CPU {s.CpuTempAvg:0}/{s.CpuTempMax:0}°C, GPU {s.GpuTempAvg:0}/{s.GpuTempMax:0}°C, RAM {s.RamPctAvg:0}/{s.RamPctMax:0}%{fps} ({s.Samples} amostras)");
            }
            System.IO.File.WriteAllLines(file, lines);
            AppendChat("Krats", "Resumo exportado: " + file);
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true }); } catch { }
        }
        catch (Exception ex) { AppendChat("Krats", "Não foi possível exportar: " + ex.Message); }
    }

    private void BtnSkin_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string dir = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Krats");
            System.IO.Directory.CreateDirectory(dir);
            AppendChat("Krats", "Pasta de skins: " + dir);
            AppendChat("Krats", "Adicione PNGs: idle_001.png, alert_001.png, happy_001.png, thinking_001.png (sequências suportadas).");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dir) { UseShellExecute = true });
        }
        catch (Exception ex) { AppendChat("Krats", "Não foi possível abrir a pasta de skin: " + ex.Message); }
    }

    private void BtnPresentation_Click(object sender, RoutedEventArgs e)
    {
        _presentationMode = !_presentationMode;
        try
        {
            if (ChatArea != null) ChatArea.Visibility = _presentationMode ? Visibility.Collapsed : Visibility.Visible;
            if (ActionsArea != null) ActionsArea.Visibility = (_presentationMode || !_menuOpen) ? Visibility.Collapsed : Visibility.Visible;
            LayoutTransform = _presentationMode ? new ScaleTransform(1.6, 1.6) : new ScaleTransform(Settings?.MascotScale ?? 1.0, Settings?.MascotScale ?? 1.0);
            Message.Text = _presentationMode ? "Modo apresentação ativado." : "Modo apresentação desativado.";
        }
        catch { }
    }

    public void Celebrate(string msg)
    {
        _lastInteraction = DateTime.Now;
        WakeUp();
        Message.Text = "🎉 " + msg;
        Avatar.Text = "🥳";
        SetAnimState("happy");
        Speak(msg);
    }

    private void BtnAvatar_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null) return;
        int idx = Array.IndexOf(AvatarOptions, Settings.MascotAvatar);
        idx = (idx + 1) % AvatarOptions.Length;
        Settings.MascotAvatar = AvatarOptions[idx];
        Settings.Save();
        ApplyPersonalization();
    }

    private void BtnColor_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null) return;
        int idx = Array.IndexOf(ColorOptions, Settings.MascotAccent);
        idx = (idx + 1) % ColorOptions.Length;
        Settings.MascotAccent = ColorOptions[idx];
        Settings.Save();
        ApplyPersonalization();
    }

    /// <summary>
    /// Propaga a direção do olhar (_look) para os olhinhos, blindando contra NaN/Infinity.
    /// </summary>
    private void ApplyEyeLook()
    {
        double x = double.IsFinite(_look.X) ? _look.X : 0;
        double y = double.IsFinite(_look.Y) ? _look.Y : 0;
        if (EyeLookL != null) { EyeLookL.X = x; EyeLookL.Y = y; }
        if (EyeLookR != null) { EyeLookR.X = x * 0.8; EyeLookR.Y = y * 0.8; }
    }

    /// <summary>
    /// Piscada real: mexe apenas na Opacity dos Ellipse dos olhinhos, sem tocar
    /// no EyeLook (direcao) nem no EyeScale (pulso controlado pelo estado).
    /// </summary>
    private void BlinkEyes()
    {
        if (_sleeping || !IsVisible) return;
        if (SphereEyeL == null || SphereEyeR == null) return;
        if (_eyeBlinkStoryboard != null) return; // ja piscando: nao reinicia

        var sb = new Storyboard();
        // 1 -> 0.12 -> 1 em ~0.13s (65ms por perna).
        var half = TimeSpan.FromMilliseconds(65);
        foreach (var eye in new[] { SphereEyeL, SphereEyeR })
        {
            var a = new DoubleAnimation(1, 0.12, half)
            {
                AutoReverse = true,
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            Storyboard.SetTarget(a, eye);
            Storyboard.SetTargetProperty(a, new PropertyPath(UIElement.OpacityProperty));
            sb.Children.Add(a);
        }
        _eyeBlinkStoryboard = sb;
        sb.Completed += (_, _) => { _eyeBlinkStoryboard = null; };
        sb.Begin();
    }

    /// <summary>
    /// Gerador do pulso extra: 1 -> peak -> 1 com FillBehavior.Stop, para devolver
    /// o ScaleTransform ao storyboard do estado assim que termina.
    /// </summary>
    private static DoubleAnimation NewScalePulse(double peak, int halfMs)
        => new(1, peak, TimeSpan.FromMilliseconds(halfMs))
        {
            AutoReverse = true,
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut }
        };

    /// <summary>
    /// Saudacao ao abrir: como a esfera nao tem braco, "acenar" virou um pulso
    /// de boas-vindas (1 -> 1.18 -> 1 em ~0.6s) aplicado direto no ScaleTransform.
    /// </summary>
    private void WelcomePulse()
    {
        if (!IsVisible || FieldScale == null) return;
        FieldScale.BeginAnimation(ScaleTransform.ScaleXProperty, NewScalePulse(1.18, 300));
        FieldScale.BeginAnimation(ScaleTransform.ScaleYProperty, NewScalePulse(1.18, 300));
    }

    /// <summary>
    /// Faiscas de limpar/otimizar: clareia ~10 particulas ja existentes (sem criar
    /// elementos) por ~0.35s e da um pulso extra no campo.
    /// </summary>
    public void Sparkle()
    {
        if (!IsVisible) return;
        WakeUp();
        try
        {
            _sparkleStoryboard?.Stop();
            var sb = new Storyboard();
            int total = _particles.Count;
            const int wanted = 10;
            int step = Math.Max(1, total / wanted);
            for (int i = 0; i < total && sb.Children.Count < wanted * 2; i += step)
            {
                var dot = _particles[i].Element;
                if (dot == null) continue;

                var color = new ColorAnimation(Colors.White, TimeSpan.FromMilliseconds(175))
                {
                    AutoReverse = true,
                    FillBehavior = FillBehavior.Stop,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                Storyboard.SetTarget(color, dot);
                Storyboard.SetTargetProperty(color, new PropertyPath("(Ellipse.Fill).(SolidColorBrush.Color)"));
                sb.Children.Add(color);

                var glow = new DoubleAnimation(1, TimeSpan.FromMilliseconds(175))
                {
                    AutoReverse = true,
                    FillBehavior = FillBehavior.Stop
                };
                Storyboard.SetTarget(glow, dot);
                Storyboard.SetTargetProperty(glow, new PropertyPath(UIElement.OpacityProperty));
                sb.Children.Add(glow);
            }
            if (FieldScale != null)
            {
                FieldScale.BeginAnimation(ScaleTransform.ScaleXProperty, NewScalePulse(1.12, 175));
                FieldScale.BeginAnimation(ScaleTransform.ScaleYProperty, NewScalePulse(1.12, 175));
            }
            _sparkleStoryboard = sb;
            sb.Completed += (_, _) => { _sparkleStoryboard = null; };
            if (sb.Children.Count > 0) sb.Begin();
        }
        catch { }
    }

    private void Mascot_MouseMove(object sender, MouseEventArgs e)
    {
        _lastInteraction = DateTime.Now;
        WakeUp();
        // Arrastar só depois que o cursor sair da zona de clique (~6px):
        // DragMove() captura o mouse, então chamá-lo no Down impediria o Up de abrir o balão.
        if (e.LeftButton == MouseButtonState.Pressed && !_dragging)
        {
            var dragPos = PointToScreen(e.GetPosition(this));
            if (Math.Abs(dragPos.X - _dragStart.X) >= 6 || Math.Abs(dragPos.Y - _dragStart.Y) >= 6)
            {
                _dragging = true;
                try { DragMove(); } catch { }
            }
        }
        try
        {
            // Avatar fica Collapsed (ActualWidth/Height = 0): usar a janela como referência.
            var pos = e.GetPosition(this);
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) { ApplyEyeLook(); return; }
            double cx = w / 2, cy = h / 2;
            double dx = (pos.X - cx) / cx;
            double dy = (pos.Y - cy) / cy;
            _look.X = Math.Clamp(dx * 4, -4, 4);
            _look.Y = Math.Clamp(dy * 4, -4, 4);
            // Os olhinhos da esfera acompanham o cursor sem perder o pulso (ScaleTransform).
            ApplyEyeLook();
        }
        catch { }
    }

    private void BtnCleanRam_Click(object sender, RoutedEventArgs e)
    {
        AppendChat("Krats", "Limpando RAM…");
        Task.Run(() =>
        {
            try
            {
                var res = Optimizer.CleanMemory();
                Dispatcher.Invoke(() => AppendChat("Krats", $"RAM liberada: {res.FreedBytes / 1048576.0:0.0} MB · {res.Trimmed} processos."));
            }
            catch (Exception ex) { Dispatcher.Invoke(() => AppendChat("Krats", "Falha: " + ex.Message)); }
        });
    }

    private void BtnTip_Click(object sender, RoutedEventArgs e)
    {
        _lastTip = DateTime.MinValue;
        Update();
    }

    private void BtnMenu_Click(object sender, RoutedEventArgs e)
    {
        _menuOpen = !_menuOpen;
        ActionsArea.Visibility = _menuOpen ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnPin_Click(object sender, RoutedEventArgs e)
    {
        _pinned = !_pinned;
        Topmost = _pinned;
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Hide();

    private MainWindow? FindMain() => Application.Current.Windows.OfType<MainWindow>().FirstOrDefault();

    private void BtnOpen_Click(object sender, RoutedEventArgs e)
    {
        var mw = FindMain();
        if (mw != null) { mw.Show(); mw.Activate(); mw.WindowState = WindowState.Normal; }
    }

    private void BtnHideMain_Click(object sender, RoutedEventArgs e)
    {
        var mw = FindMain();
        if (mw != null) mw.Hide();
    }

    protected override void OnClosed(EventArgs e)
    {
        try { _voice.Dispose(); } catch { }
        try { if (_tray != null) { _tray.Visible = false; _tray.Dispose(); } } catch { }
        _blinkTimer.Stop();
        _reminderTimer.Stop();
        _lookTimer.Stop();
        try { _animTimer.Stop(); } catch { }
        try { _bubbleHideTimer.Stop(); } catch { }
        base.OnClosed(e);
    }

    private void BtnExit_Click(object sender, RoutedEventArgs e)
    {
        var mw = FindMain();
        if (mw != null) mw.ExitApplication();
        else Application.Current.Shutdown();
    }

    private void BtnAsk_Click(object sender, RoutedEventArgs e) => AskQuestion();

    private void QuestionBox_KeyDown(object sender, KeyEventArgs e)
    {
        _bubbleHideTimer.Stop();
        _bubbleHideTimer.Start();
        if (e.Key == Key.Enter) { AskQuestion(); e.Handled = true; }
    }

    private void AskQuestion()
    {
        string q = QuestionBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(q)) return;
        QuestionBox.Text = "";
        AppendChat("Você", q);
        string answer = AnswerQuestion(q);
        AppendChat("Krats", answer);
    }

    private void QuickChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe) return;
        string tag = fe.Tag as string ?? "";
        switch (tag)
        {
            case "status":
                AppendChat("Você", "Status do PC");
                AppendChat("Krats", AnswerQuestion("status"));
                break;
            case "ram":
                AppendChat("Você", "Limpar RAM");
                AppendChat("Krats", ApplyAction?.Invoke("clean_ram") ?? "Ação indisponível.");
                break;
            case "fps":
                AppendChat("Você", "Ver FPS");
                var f = Frames?.GetForegroundStats();
                AppendChat("Krats", f != null ? $"{f.ProcessName}: {f.Fps:0} FPS, 1% low {f.Low1Fps:0}, {f.FrameTimeMs:0.0} ms." : "Nenhum jogo/app com FPS detectado em primeiro plano.");
                break;
            case "overlay":
                AppendChat("Você", "Abrir overlay");
                AppendChat("Krats", ApplyAction?.Invoke("overlay") ?? "Ação indisponível.");
                break;
            case "alerts":
                AppendChat("Você", "Alertas");
                if (AlertsPanel != null)
                {
                    AlertsPanel.Visibility = Visibility.Visible;
                    ChatScroll.Visibility = Visibility.Collapsed;
                    RefreshAlertsPanel();
                    AppendChat("Krats", _alertHistory.Count == 0 ? "Sem alertas recentes." : "Central de alertas aberta.");
                }
                else
                {
                    AppendChat("Krats", _alertHistory.Count == 0 ? "Sem alertas recentes." : string.Join("\n", _alertHistory.TakeLast(8).Select(a => $"[{a.Time:HH:mm}] [{a.Type}] {a.Message}")));
                }
                break;
        }
        _bubbleHideTimer.Stop();
        _bubbleHideTimer.Start();
    }

    private void AppendChat(string who, string text, string? actionLabel = null, Action? action = null)
    {
        bool user = string.Equals(who, "Você", StringComparison.OrdinalIgnoreCase);
        var content = new StackPanel();
        content.Children.Add(new TextBlock
        {
            Text = text,
            Foreground = Brushes.White,
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap
        });
        if (!user && !string.IsNullOrWhiteSpace(actionLabel) && action != null)
        {
            var btn = new Button
            {
                Content = actionLabel,
                Background = new SolidColorBrush(Color.FromArgb(0x44, 0xEF, 0x44, 0x44)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 6, 0, 0),
                FontSize = 9,
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            btn.Click += (_, _) => { try { action(); } catch { } };
            content.Children.Add(btn);
        }
        var bubble = new Border
        {
            Background = new SolidColorBrush(user ? Color.FromArgb(0x33, 0xEF, 0x44, 0x44) : Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(user ? Color.FromArgb(0x55, 0xEF, 0x44, 0x44) : Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 5, 8, 5),
            Margin = user ? new Thickness(24, 0, 0, 4) : new Thickness(0, 0, 24, 4),
            HorizontalAlignment = user ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Child = content
        };
        ChatLog.Children.Add(bubble);
        if (ChatLog.Children.Count > 40) ChatLog.Children.RemoveAt(0);
        ChatScroll?.ScrollToEnd();
    }

    private string AnswerQuestion(string q)
    {
        string s = q.ToLowerInvariant();
        if (s.Contains("ram") || s.Contains("memória") || s.Contains("memoria"))
            return "Use a Limpeza para liberar RAM; feche abas pesadas e apps em segundo plano.";
        if (s.Contains("temperatura") || s.Contains("quente") || s.Contains("cooler"))
            return "Verifique cooler/pasta térmica; limpe poeira; monitore na aba Sensores.";
        if (s.Contains("fps") || s.Contains("jogo") || s.Contains("desempenho"))
            return "Ative alto desempenho, feche apps em segundo plano e use o Overlay para medir FPS.";
        if (s.Contains("disco") || s.Contains("espaço") || s.Contains("espaco"))
            return "Use a Limpeza e verifique unidades na página Discos.";
        if (s.Contains("status") || s.Contains("saude") || s.Contains("saúde") || s.Contains("resumo"))
        {
            var ct = _monitor.CpuTemperature; var cl = _monitor.CpuLoad;
            var (total, avail) = Optimizer.MemoryStatus(); int ram = CoreLogic.UsedPercent(total, avail);
            var c = new System.IO.DriveInfo("C"); string disk = c.IsReady ? $"{c.AvailableFreeSpace / 1073741824.0:0.0} GB livres" : "—";
            var fps = Frames?.GetForegroundStats();
            string fpsStr = fps != null ? $", FPS {fps.Fps:0}" : "";
            return $"CPU {(ct.HasValue ? ct.Value.ToString("0") + "°C" : "—")} / {(cl.HasValue ? cl.Value.ToString("0") + "%" : "—")}, RAM {ram}%, C: {disk}{fpsStr}.";
        }
        if (s.Contains("driver"))
            return "Atualize drivers na página Drivers; evite misturar fontes.";
        if (s.Contains("rede") || s.Contains("internet"))
            return "Teste na página Rede; reinicie roteador se necessário.";
        if (s.Contains("bateria") || s.Contains("energia"))
            return "Use economia de bateria e reduza brilho; evite alto desempenho na bateria.";
        if (s.Contains("oi") || s.Contains("ola") || s.Contains("olá"))
            return "Olá! Posso sugerir ajustes com base no app aberto. Clique em Dica.";
        return "Não tenho IA externa, mas posso sugerir ajustes do sistema. Tente palavras como RAM, temperatura, FPS, disco.";
    }

    private void BtnApply_Click(object sender, RoutedEventArgs e)
    {
        if (ApplyAction == null) { AppendChat("Krats", "Ação indisponível."); return; }
        string result = ApplyAction(_currentAction);
        AppendChat("Krats", result);
        Message.Text = result;
    }

    // ===== Corpo de partículas da esfera =====
    // Gera o campo uma única vez no construtor: centenas de pontos preenchendo o disco,
    // com densidade maior no centro. Sem DropShadowEffect por partícula (custo de GPU).
    private void BuildParticleField()
    {
        if (ParticleField == null) return;

        const int total = 180;
        double goldenAngle = Math.PI * (3.0 - Math.Sqrt(5.0));
        Color[] palette =
        {
            Color.FromRgb(0xEF, 0x44, 0x44), // #EF4444
            Color.FromRgb(0xFF, 0x1E, 0x38), // #FF1E38
            Color.FromRgb(0xFF, 0x6B, 0x35), // #FF6B35
            Color.FromRgb(0xFF, 0x8A, 0x5B), // #FF8A5B
            Colors.White
        };

        ParticleField.Children.Clear();
        _particles.Clear();

        // Distribuição uniforme em área (espiral de Vogel).
        for (int i = 0; i < total; i++)
        {
            double angle = i * goldenAngle;
            double radius = 44.0 * Math.Sqrt((i + 0.5) / total);
            double x = 60.0 + Math.Cos(angle) * radius;
            double y = 60.0 + Math.Sin(angle) * radius;
            AddParticle(x, y, radius, palette);
        }

        // Partículas extras no miolo para dar aquele brilho denso do centro.
        for (int i = 0; i < 40; i++)
        {
            double angle = _rng.NextDouble() * Math.PI * 2.0;
            double radius = 20.0 * Math.Sqrt(_rng.NextDouble());
            double x = 60.0 + Math.Cos(angle) * radius;
            double y = 60.0 + Math.Sin(angle) * radius;
            AddParticle(x, y, radius, palette);
        }
    }

    private void AddParticle(double x, double y, double radius, Color[] palette)
    {
        double size = 1.2 + _rng.NextDouble() * 2.3; // 1.2 .. 3.5 px
        // ~10% branco no centro; fora dele, só tons de vermelho/laranja.
        Color color = radius < 20.0 && _rng.NextDouble() < 0.10
            ? Colors.White
            : palette[_rng.Next(0, 4)];

        var dot = new Ellipse
        {
            Width = size,
            Height = size,
            Fill = new SolidColorBrush(color),
            Opacity = 0.5 + _rng.NextDouble() * 0.5
        };
        Canvas.SetLeft(dot, x - size / 2.0);
        Canvas.SetTop(dot, y - size / 2.0);
        ParticleField.Children.Add(dot);
        _particles.Add(new ParticleDot { Element = dot, X = x, Y = y, Size = size });
    }

    // ===== Mascote cibernética: estados visuais =====
    private Storyboard? _mascotStateStoryboard;
    private string _mascotVisualState = "idle";
    // Para onde o visual volta depois do susto de um alerta (mesmo padrao do "done").
    private string _mascotAlertReturnState = "idle";
    // Piscada e faiscas tem storyboards proprios, separados do storyboard de estado.
    private Storyboard? _eyeBlinkStoryboard;
    private Storyboard? _sparkleStoryboard;

    // ===== Estilo alternativo "byte" (PNG do agent-avatar, MIT) =====
    // O byte tem animação própria: nunca recebe os storyboards do campo de partículas.
    private string _byteImageFile = "";
    private DispatcherTimer? _byteReturnTimer;

    private bool ByteStyleActive => string.Equals(Settings?.MascotStyle, "byte", StringComparison.OrdinalIgnoreCase);

    /// <summary>Aplica o estilo salvo (partículas ou byte) sem recriar a janela.</summary>
    private void ApplyMascotStyle()
    {
        try
        {
            if (ByteStyleActive)
            {
                ApplyByteVisibility();
                UpdateByteAvatarSource(_mascotVisualState);
            }
            else
            {
                _byteReturnTimer?.Stop();
                _byteReturnTimer = null;
                _byteImageFile = "";
                if (ByteAvatar != null) ByteAvatar.Visibility = Visibility.Collapsed;
                if (ParticleSphere != null) ParticleSphere.Visibility = Visibility.Visible;
                // Força o storyboard do estado atual a voltar a rodar na esfera.
                _mascotStateStoryboard = null;
                SetMascotVisualState(_mascotVisualState);
            }
        }
        catch { }
    }

    /// <summary>Esconde a esfera/vetor antigo e mostra o byte no mesmo Grid do avatar.</summary>
    private void ApplyByteVisibility()
    {
        try
        {
            if (ByteAvatar != null) ByteAvatar.Visibility = Visibility.Visible;
            if (ParticleSphere != null) ParticleSphere.Visibility = Visibility.Collapsed;
            if (PixelAvatar != null) PixelAvatar.Visibility = Visibility.Collapsed;
            if (KratsImage != null) KratsImage.Visibility = Visibility.Collapsed;
            if (LogoImage != null) LogoImage.Visibility = Visibility.Collapsed;
        }
        catch { }
    }

    /// <summary>Troca o sprite do byte conforme o estado visual (SVG rasterizado para PNG).</summary>
    private void UpdateByteAvatarSource(string state)
    {
        if (ByteAvatar == null) return;
        string file = state switch
        {
            "scanning" or "purging" or "working" => "byte-working.png",
            "attention" or "alert" => "byte-attention.png",
            "done" => "byte-done.png",
            _ => "byte-idle.png"
        };
        if (_byteImageFile == file) return;
        _byteImageFile = file;
        try
        {
            ByteAvatar.Source = new BitmapImage(new Uri("pack://application:,,,/Assets/" + file));
        }
        catch { _byteImageFile = ""; }
    }

    /// <summary>No byte, alerta e "done" voltam ao estado anterior como no estilo partículas.</summary>
    private void ScheduleByteStateReturn(string state, int milliseconds)
    {
        _byteReturnTimer?.Stop();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        _byteReturnTimer = timer;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (ByteStyleActive && (_mascotVisualState == "alert" || _mascotVisualState == "done")
                && !_sleeping)
                SetMascotVisualState(state);
        };
        timer.Start();
    }

    private void BtnMascotStyle_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null) return;
        Settings.MascotStyle = ByteStyleActive ? "particles" : "byte";
        Settings.Save();
        ApplyMascotStyle();
        Message.Text = ByteStyleActive ? "Look: Byte ativado." : "Look: esfera de partículas ativada.";
    }

    public void SetMascotVisualState(string state)
    {
        if (string.IsNullOrWhiteSpace(state)) state = "idle";
        state = state.ToLowerInvariant();
        string previousState = _mascotVisualState;

        // Estilo byte: animação própria, sem storyboards de partículas.
        if (ByteStyleActive)
        {
            _mascotStateStoryboard?.Stop();
            _mascotStateStoryboard = null;
            _mascotVisualState = state;
            ApplyByteVisibility();
            UpdateByteAvatarSource(state);
            if (state == "alert" || state == "done")
            {
                string back = state == "alert"
                    ? (previousState == "alert" ? "idle" : previousState)
                    : "idle";
                ScheduleByteStateReturn(back, state == "alert" ? 1200 : 900);
            }
            return;
        }

        if (state == _mascotVisualState && _mascotStateStoryboard != null) return;
        _mascotVisualState = state;
        _mascotStateStoryboard?.Stop();
        _mascotStateStoryboard = null;

        // reset base
        if (MascotRadar != null) MascotRadar.Opacity = 0.55;
        if (RadarRotate != null) RadarRotate.Angle = 0;
        if (HairSway != null) { HairSway.X = 0; HairSway.Y = 0; }
        if (VisorScan != null) { VisorScan.Opacity = 0; Canvas.SetLeft(VisorScan, 48); }
        if (MascotParticles != null) MascotParticles.Opacity = 0;
        if (ParticleSphere != null) ParticleSphere.Opacity = 0;
        if (FieldScale != null) { FieldScale.ScaleX = 1; FieldScale.ScaleY = 1; }
        if (FieldRotate != null) FieldRotate.Angle = 0;
        // Não zerar os olhos: o olhar global (_lookTimer) é preservado entre estados.
        ApplyEyeLook();

        var sb = new Storyboard();
        switch (state)
        {
            case "alert":
                // Susto visual: particulas vermelho-intenso e orbitas aceleradas
                // por ~1.2s; depois volta ao estado anterior (guarda no Completed).
                _mascotAlertReturnState = previousState == "alert" ? "idle" : previousState;
                if (ParticleField != null)
                {
                    int wantedRed = Math.Min(8, _particles.Count);
                    int stepRed = Math.Max(1, _particles.Count / Math.Max(1, wantedRed));
                    for (int i = 0; i < _particles.Count && sb.Children.Count < wantedRed; i += stepRed)
                    {
                        var dot = _particles[i].Element;
                        if (dot == null) continue;
                        var red = new ColorAnimation(Color.FromRgb(0xFF, 0x00, 0x00), TimeSpan.FromMilliseconds(600))
                        {
                            AutoReverse = true,
                            FillBehavior = FillBehavior.Stop,
                            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                        };
                        Storyboard.SetTarget(red, dot);
                        Storyboard.SetTargetProperty(red, new PropertyPath("(Ellipse.Fill).(SolidColorBrush.Color)"));
                        sb.Children.Add(red);
                    }
                }
                if (OrbitRotate1 != null)
                {
                    var fast1 = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.2)) { FillBehavior = FillBehavior.Stop };
                    Storyboard.SetTarget(fast1, OrbitRotate1);
                    Storyboard.SetTargetProperty(fast1, new PropertyPath(RotateTransform.AngleProperty));
                    sb.Children.Add(fast1);
                }
                if (OrbitRotate2 != null)
                {
                    var fast2 = new DoubleAnimation(0, -360, TimeSpan.FromSeconds(1.2)) { FillBehavior = FillBehavior.Stop };
                    Storyboard.SetTarget(fast2, OrbitRotate2);
                    Storyboard.SetTargetProperty(fast2, new PropertyPath(RotateTransform.AngleProperty));
                    sb.Children.Add(fast2);
                }
                if (ParticleSphere != null) ParticleSphere.Opacity = 0.55;
                sb.Completed += (_, _) => { if (_mascotVisualState == "alert") SetMascotVisualState(_mascotAlertReturnState); };
                break;
            case "scanning":
                if (MascotRadar != null) MascotRadar.Opacity = 1;
                if (RadarRotate != null)
                {
                    var rot = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(2.2)) { RepeatBehavior = RepeatBehavior.Forever };
                    Storyboard.SetTarget(rot, RadarRotate);
                    Storyboard.SetTargetProperty(rot, new PropertyPath(RotateTransform.AngleProperty));
                    sb.Children.Add(rot);
                }
                if (VisorScan != null)
                {
                    VisorScan.Opacity = 1;
                    var scan = new DoubleAnimation(48, 68, TimeSpan.FromSeconds(1.1)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
                    Storyboard.SetTarget(scan, VisorScan);
                    Storyboard.SetTargetProperty(scan, new PropertyPath(Canvas.LeftProperty));
                    sb.Children.Add(scan);
                }
                if (HairSway != null)
                {
                    var sway = new DoubleAnimation(-1.5, 1.5, TimeSpan.FromSeconds(1.8)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
                    Storyboard.SetTarget(sway, HairSway);
                    Storyboard.SetTargetProperty(sway, new PropertyPath(TranslateTransform.XProperty));
                    sb.Children.Add(sway);
                }
                // Mantém a esfera presente durante a varredura.
                if (ParticleSphere != null)
                {
                    ParticleSphere.Opacity = 0.3;
                    var glow = new DoubleAnimation(0.28, 0.45, TimeSpan.FromSeconds(2.0))
                    { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                    Storyboard.SetTarget(glow, ParticleSphere);
                    Storyboard.SetTargetProperty(glow, new PropertyPath(UIElement.OpacityProperty));
                    sb.Children.Add(glow);
                }
                // Campo de partículas: respiração suave e giro lento na varredura.
                if (FieldScale != null)
                {
                    var breathe = new DoubleAnimation(1, 1.04, TimeSpan.FromSeconds(2.2))
                    { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                    Storyboard.SetTarget(breathe, FieldScale);
                    Storyboard.SetTargetProperty(breathe, new PropertyPath(ScaleTransform.ScaleXProperty));
                    sb.Children.Add(breathe);
                    var breatheY = new DoubleAnimation(1, 1.04, TimeSpan.FromSeconds(2.2))
                    { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                    Storyboard.SetTarget(breatheY, FieldScale);
                    Storyboard.SetTargetProperty(breatheY, new PropertyPath(ScaleTransform.ScaleYProperty));
                    sb.Children.Add(breatheY);
                }
                if (FieldRotate != null)
                {
                    var spinField = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(60)) { RepeatBehavior = RepeatBehavior.Forever };
                    Storyboard.SetTarget(spinField, FieldRotate);
                    Storyboard.SetTargetProperty(spinField, new PropertyPath(RotateTransform.AngleProperty));
                    sb.Children.Add(spinField);
                }
                break;
            case "purging":
                if (MascotRadar != null) MascotRadar.Opacity = 0.8;
                if (MascotParticles != null)
                {
                    var pop = new DoubleAnimation(0.2, 1, TimeSpan.FromSeconds(0.25)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
                    Storyboard.SetTarget(pop, MascotParticles);
                    Storyboard.SetTargetProperty(pop, new PropertyPath(UIElement.OpacityProperty));
                    sb.Children.Add(pop);

                    // Expansão energética: as partículas se espalham e voltam, como um pulso vivo.
                    var particles = new[] { P1, P2, P3, P4 };
                    double[] baseX = { 28, 88, 36, 84 };
                    double[] baseY = { 58, 54, 90, 88 };
                    double[] pushX = { -14, 16, -12, 14 };
                    double[] pushY = { -12, -14, 14, 12 };
                    for (int i = 0; i < particles.Length; i++)
                    {
                        var el = particles[i];
                        if (el == null) continue;
                        var dx = new DoubleAnimation(baseX[i], baseX[i] + pushX[i], TimeSpan.FromSeconds(0.45))
                        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                        Storyboard.SetTarget(dx, el);
                        Storyboard.SetTargetProperty(dx, new PropertyPath(Canvas.LeftProperty));
                        sb.Children.Add(dx);
                        var dy = new DoubleAnimation(baseY[i], baseY[i] + pushY[i], TimeSpan.FromSeconds(0.45))
                        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                        Storyboard.SetTarget(dy, el);
                        Storyboard.SetTargetProperty(dy, new PropertyPath(Canvas.TopProperty));
                        sb.Children.Add(dy);
                    }
                }
                // Nova esfera de partículas: acende e explode para fora em pulso contínuo.
                if (ParticleSphere != null)
                {
                    var appear = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.25));
                    Storyboard.SetTarget(appear, ParticleSphere);
                    Storyboard.SetTargetProperty(appear, new PropertyPath(UIElement.OpacityProperty));
                    sb.Children.Add(appear);

                    // O corpo inteiro se expande e contrai como um só — uma animação, não 180.
                    if (FieldScale != null)
                    {
                        var sx = new DoubleAnimation(1, 1.22, TimeSpan.FromSeconds(0.45))
                        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                        Storyboard.SetTarget(sx, FieldScale);
                        Storyboard.SetTargetProperty(sx, new PropertyPath(ScaleTransform.ScaleXProperty));
                        sb.Children.Add(sx);
                        var sy = new DoubleAnimation(1, 1.22, TimeSpan.FromSeconds(0.45))
                        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                        Storyboard.SetTarget(sy, FieldScale);
                        Storyboard.SetTargetProperty(sy, new PropertyPath(ScaleTransform.ScaleYProperty));
                        sb.Children.Add(sy);
                    }
                    if (FieldRotate != null)
                    {
                        var spinField = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(8)) { RepeatBehavior = RepeatBehavior.Forever };
                        Storyboard.SetTarget(spinField, FieldRotate);
                        Storyboard.SetTargetProperty(spinField, new PropertyPath(RotateTransform.AngleProperty));
                        sb.Children.Add(spinField);
                    }

                    if (OrbitRotate1 != null)
                    {
                        var spin1 = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(6)) { RepeatBehavior = RepeatBehavior.Forever };
                        Storyboard.SetTarget(spin1, OrbitRotate1);
                        Storyboard.SetTargetProperty(spin1, new PropertyPath(RotateTransform.AngleProperty));
                        sb.Children.Add(spin1);
                    }
                    if (OrbitRotate2 != null)
                    {
                        var spin2 = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(9)) { RepeatBehavior = RepeatBehavior.Forever };
                        Storyboard.SetTarget(spin2, OrbitRotate2);
                        Storyboard.SetTargetProperty(spin2, new PropertyPath(RotateTransform.AngleProperty));
                        sb.Children.Add(spin2);
                    }
                    foreach (var eyeScale in new[] { EyeScaleL, EyeScaleR })
                    {
                        if (eyeScale == null) continue;
                        var sx = new DoubleAnimation(1, 1.15, TimeSpan.FromSeconds(0.5))
                        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                        Storyboard.SetTarget(sx, eyeScale);
                        Storyboard.SetTargetProperty(sx, new PropertyPath(ScaleTransform.ScaleXProperty));
                        sb.Children.Add(sx);
                        var sy = new DoubleAnimation(1, 1.15, TimeSpan.FromSeconds(0.5))
                        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                        Storyboard.SetTarget(sy, eyeScale);
                        Storyboard.SetTargetProperty(sy, new PropertyPath(ScaleTransform.ScaleYProperty));
                        sb.Children.Add(sy);
                    }
                }
                if (VisorScan != null)
                {
                    VisorScan.Opacity = 1;
                    var pulse = new DoubleAnimation(0.3, 1, TimeSpan.FromSeconds(0.18)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
                    Storyboard.SetTarget(pulse, VisorScan);
                    Storyboard.SetTargetProperty(pulse, new PropertyPath(UIElement.OpacityProperty));
                    sb.Children.Add(pulse);
                }
                if (HairSway != null)
                {
                    var swayY = new DoubleAnimation(-2, 2, TimeSpan.FromSeconds(0.35)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
                    Storyboard.SetTarget(swayY, HairSway);
                    Storyboard.SetTargetProperty(swayY, new PropertyPath(TranslateTransform.YProperty));
                    sb.Children.Add(swayY);
                }
                break;
            case "done":
                if (MascotRadar != null)
                {
                    var glow = new DoubleAnimation(1, 0.55, TimeSpan.FromSeconds(1.2));
                    Storyboard.SetTarget(glow, MascotRadar);
                    Storyboard.SetTargetProperty(glow, new PropertyPath(UIElement.OpacityProperty));
                    sb.Children.Add(glow);
                }
                if (MascotParticles != null)
                {
                    var fade = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.8));
                    Storyboard.SetTarget(fade, MascotParticles);
                    Storyboard.SetTargetProperty(fade, new PropertyPath(UIElement.OpacityProperty));
                    sb.Children.Add(fade);
                }
                if (ParticleSphere != null)
                {
                    var sphereFade = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.6))
                    { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                    Storyboard.SetTarget(sphereFade, ParticleSphere);
                    Storyboard.SetTargetProperty(sphereFade, new PropertyPath(UIElement.OpacityProperty));
                    sb.Children.Add(sphereFade);
                }
                sb.Completed += (_, _) => { if (_mascotVisualState == "done") SetMascotVisualState("idle"); };
                break;
            default: // idle
                if (HairSway != null)
                {
                    var sway = new DoubleAnimation(-2, 2, TimeSpan.FromSeconds(2.6)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                    Storyboard.SetTarget(sway, HairSway);
                    Storyboard.SetTargetProperty(sway, new PropertyPath(TranslateTransform.XProperty));
                    sb.Children.Add(sway);
                    var bob = new DoubleAnimation(0, -1.5, TimeSpan.FromSeconds(2.0)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                    Storyboard.SetTarget(bob, HairSway);
                    Storyboard.SetTargetProperty(bob, new PropertyPath(TranslateTransform.YProperty));
                    sb.Children.Add(bob);
                }
                if (MascotRadar != null)
                {
                    var pulse = new DoubleAnimation(0.35, 0.65, TimeSpan.FromSeconds(2.4)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
                    Storyboard.SetTarget(pulse, MascotRadar);
                    Storyboard.SetTargetProperty(pulse, new PropertyPath(UIElement.OpacityProperty));
                    sb.Children.Add(pulse);
                }
                // Mascote novo visível ao abrir: brilho suave e órbitas lentas.
                if (ParticleSphere != null)
                {
                    ParticleSphere.Opacity = 0.3;
                    var glow = new DoubleAnimation(0.25, 0.4, TimeSpan.FromSeconds(2.8))
                    { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                    Storyboard.SetTarget(glow, ParticleSphere);
                    Storyboard.SetTargetProperty(glow, new PropertyPath(UIElement.OpacityProperty));
                    sb.Children.Add(glow);
                    if (OrbitRotate1 != null)
                    {
                        var spin1 = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(12)) { RepeatBehavior = RepeatBehavior.Forever };
                        Storyboard.SetTarget(spin1, OrbitRotate1);
                        Storyboard.SetTargetProperty(spin1, new PropertyPath(RotateTransform.AngleProperty));
                        sb.Children.Add(spin1);
                    }
                    if (OrbitRotate2 != null)
                    {
                        var spin2 = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(18)) { RepeatBehavior = RepeatBehavior.Forever };
                        Storyboard.SetTarget(spin2, OrbitRotate2);
                        Storyboard.SetTargetProperty(spin2, new PropertyPath(RotateTransform.AngleProperty));
                        sb.Children.Add(spin2);
                    }

                    // Pulso suave do campo inteiro: a esfera respira ao abrir o app.
                    if (FieldScale != null)
                    {
                        var sx = new DoubleAnimation(1, 1.06, TimeSpan.FromSeconds(2.4))
                        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                        Storyboard.SetTarget(sx, FieldScale);
                        Storyboard.SetTargetProperty(sx, new PropertyPath(ScaleTransform.ScaleXProperty));
                        sb.Children.Add(sx);
                        var sy = new DoubleAnimation(1, 1.06, TimeSpan.FromSeconds(2.4))
                        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                        Storyboard.SetTarget(sy, FieldScale);
                        Storyboard.SetTargetProperty(sy, new PropertyPath(ScaleTransform.ScaleYProperty));
                        sb.Children.Add(sy);
                    }
                    if (FieldRotate != null)
                    {
                        var spinField = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(40)) { RepeatBehavior = RepeatBehavior.Forever };
                        Storyboard.SetTarget(spinField, FieldRotate);
                        Storyboard.SetTargetProperty(spinField, new PropertyPath(RotateTransform.AngleProperty));
                        sb.Children.Add(spinField);
                    }

                    // Olhinhos digitais que pulsam.
                    if (EyeScaleL != null)
                    {
                        var eyeL = new DoubleAnimation(1, 1.18, TimeSpan.FromSeconds(1.6))
                        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                        Storyboard.SetTarget(eyeL, EyeScaleL);
                        Storyboard.SetTargetProperty(eyeL, new PropertyPath(ScaleTransform.ScaleXProperty));
                        sb.Children.Add(eyeL);
                        var eyeLy = new DoubleAnimation(1, 1.18, TimeSpan.FromSeconds(1.6))
                        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                        Storyboard.SetTarget(eyeLy, EyeScaleL);
                        Storyboard.SetTargetProperty(eyeLy, new PropertyPath(ScaleTransform.ScaleYProperty));
                        sb.Children.Add(eyeLy);
                    }
                    if (EyeScaleR != null)
                    {
                        var eyeR = new DoubleAnimation(1, 1.18, TimeSpan.FromSeconds(1.6))
                        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                        Storyboard.SetTarget(eyeR, EyeScaleR);
                        Storyboard.SetTargetProperty(eyeR, new PropertyPath(ScaleTransform.ScaleXProperty));
                        sb.Children.Add(eyeR);
                        var eyeRy = new DoubleAnimation(1, 1.18, TimeSpan.FromSeconds(1.6))
                        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                        Storyboard.SetTarget(eyeRy, EyeScaleR);
                        Storyboard.SetTargetProperty(eyeRy, new PropertyPath(ScaleTransform.ScaleYProperty));
                        sb.Children.Add(eyeRy);
                    }
                }
                break;
        }
        _mascotStateStoryboard = sb;
        if (sb.Children.Count > 0) sb.Begin();
    }

    private void PauseMascotTimers()
    {
        try { _lookTimer.Stop(); } catch { }
        try { _blinkTimer.Stop(); } catch { }
        try { _eyeBlinkStoryboard?.Stop(); _eyeBlinkStoryboard = null; } catch { }
        try { _animTimer.Stop(); } catch { }
        try { _mascotStateStoryboard?.Stop(); } catch { }
        try { _byteReturnTimer?.Stop(); } catch { }
    }

    private void ResumeMascotTimers()
    {
        if (!IsVisible) return;
        try { _lookTimer.Start(); } catch { }
        try { _blinkTimer.Start(); } catch { }
        try { _animTimer.Start(); } catch { }
    }

    private void TryLoadMascotSpriteSheet()
    {
        // Sprite antigo desativado: o avatar vetorial animado é a identidade atual do PurgeX.
        // (radar, cabelo, partículas e pulso — sempre nítido, sem fundo quadriculado)
        return;
    }
}