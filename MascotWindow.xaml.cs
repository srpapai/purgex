using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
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
    private bool _pinned = true;
    private DateTime _lastTip = DateTime.MinValue;
    private string _lastForeground = "";
    private DateTime _lastForegroundTip = DateTime.MinValue;
    private string _currentAction = "none";
    private bool _dnd;
    private bool _gameMode;
    private bool _presentationMode;
    private DateTime _lastAlert = DateTime.MinValue;
    private DateTime _lastInteraction = DateTime.Now;
    private bool _sleeping;
    private readonly List<string> _tipHistory = new();
    private readonly DispatcherTimer _blinkTimer;
    private readonly DispatcherTimer _reminderTimer;
    private readonly DispatcherTimer _lookTimer;
    private readonly DispatcherTimer _animTimer;
    private readonly TranslateTransform _look = new();
    private readonly ScaleTransform _blink = new(1, 1);
    private readonly SpeechSynthesizer _voice = new();
    private readonly List<string> _frames = new();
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

    private static readonly string[] AvatarOptions = { "🤖", "🦊", "🐱", "🐼", " aliens".Trim(), "🧠", "⚡" };
    private static readonly string[] ColorOptions = { "#EF4444", "#3B82F6", "#22C55E", "#F59E0B", "#A855F7", "#EC4899" };

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    public MascotWindow(SensorMonitor monitor)
    {
        _monitor = monitor;
        InitializeComponent();
        try
        {
            _tray = new WinForms.NotifyIcon
            {
                Icon = new Drawing.Icon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico")),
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

        _blinkTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _blinkTimer.Tick += (_, _) =>
        {
            _blinkTimer.Interval = TimeSpan.FromSeconds(3 + new Random().NextDouble() * 4);
            // piscar
            _blink.ScaleY = 0.15;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
            t.Tick += (_, _) => { _blink.ScaleY = 1.0; t.Stop(); };
            t.Start();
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
                _look.X = Math.Clamp(dx * 6, -6, 6);
                _look.Y = Math.Clamp(dy * 6, -6, 6);
            }
            catch { }
        };
        _lookTimer.Start();

        _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _animTimer.Tick += (_, _) => AdvanceFrame();
        _animTimer.Start();
        LoadFrames("idle");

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
            ApplyLayout();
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
            _lastInteraction = DateTime.Now;
            WakeUp();
            if (e.ButtonState == MouseButtonState.Pressed) { try { DragMove(); } catch { } }
        };
    }

    public void Update()
    {
        UpdateMetrics();
        DetectForeground();
        CheckAlerts();
        CheckSleep();
        UpdateTip();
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
            Message.Text = "Zzz… Krats está dormindo. Clique para acordar.";
            Avatar.Text = "😴";
            SetAnimState("idle");
        }
    }

    private void WakeUp()
    {
        if (!_sleeping) return;
        _sleeping = false;
        _lastInteraction = DateTime.Now;
        Message.Text = "Krats acordou!";
        Avatar.Text = "🤖";
    }

    private void CheckAlerts()
    {
        if (!IsVisible) return;
        if ((DateTime.Now - _lastAlert).TotalSeconds < 60) return;
        try
        {
            var ct = _monitor.CpuTemperature;
            var gpuTemps = _monitor.Rows.Where(r => r.HardwareType.ToString().StartsWith("Gpu")
                                                && r.Type == SensorType.Temperature
                                                && r.RawValue.HasValue && r.RawValue.Value > 0)
                                       .Select(r => r.RawValue!.Value).ToList();
            float? gt = gpuTemps.Count > 0 ? gpuTemps.Max() : null;
            bool alert = (ct.HasValue && ct.Value >= 85) || (gt.HasValue && gt.Value >= 85);
            if (alert)
            {
                string msg = ct.HasValue && ct.Value >= 85 ? $"⚠ CPU quente: {ct:0}°C" :
                             $"⚠ GPU quente: {gt:0}°C";
                Message.Text = msg;
                Avatar.Text = "😰";
                _lastTip = DateTime.Now;
                _lastAlert = DateTime.Now;
                SetAnimState("alert");
                Speak(msg);
                try
                {
                    var content = new ToastContentBuilder()
                        .AddText("Krats")
                        .AddText(msg)
                        .GetToastContent();
                    var notifier = ToastNotificationManagerCompat.CreateToastNotifier();
                    notifier.Show(new ToastNotification(content.GetXml()));
                }
                catch { try { _tray?.ShowBalloonTip(3000, "Krats", msg, WinForms.ToolTipIcon.Warning); } catch { } }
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

            if (cpuTemp is float ct && ct >= 85) return $"⚠ CPU quente: {ct:0} °C. Verifique cooler/fluxo de ar.";
            if (gpuTemp is float gt && gt >= 85) return $"⚠ GPU quente: {gt:0} °C. Limpe poeira/verifique fans.";
            if (cpuLoad is float cl && cl >= 90) return $"CPU em {cl:0}% — feche processos pesados se não estiver em jogo.";
            if (gpuLoad is float gl && gl >= 95) return $"GPU a {gl:0}% — normal em jogos; se ociosa, verifique.";
            if (!_monitor.IsOpen) return "Detectando sensores… instale PawnIO se a CPU não aparecer.";
            var p = _monitor.DiagnoseCpuSensors();
            if (p != SensorMonitor.CpuSensorProblem.None) return "⚠ " + SensorMonitor.Explain(p);
            string[] tips = {
                "✅ Sistema monitorado. Clique em 'Dica' para mais.",
                "Mantenha drivers atualizados na página Drivers.",
                "Use a Limpeza para liberar espaço quando precisar.",
                "Benchmark antes/depois de mudanças para comparar.",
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
            ChatLog.Foreground = new SolidColorBrush(Color.FromRgb(40, 40, 50));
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
            ChatLog.Foreground = new SolidColorBrush(Color.FromRgb(208, 208, 208));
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
        if (Settings == null || !Settings.MascotVoiceEnabled) return;
        try { _voice.SpeakAsyncCancelAll(); _voice.SpeakAsync(text); } catch { }
    }

    private void BtnVoice_Click(object sender, RoutedEventArgs e)
    {
        if (Settings == null) return;
        Settings.MascotVoiceEnabled = !Settings.MascotVoiceEnabled;
        Settings.Save();
        Message.Text = Settings.MascotVoiceEnabled ? "Voz ativada." : "Voz desativada.";
        if (Settings.MascotVoiceEnabled) Speak("Voz ativada");
    }

    private void LoadFrames(string state)
    {
        _frames.Clear();
        _frameIndex = 0;
        try
        {
            string dir = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Krats");
            if (!System.IO.Directory.Exists(dir)) return;
            var files = System.IO.Directory.GetFiles(dir, $"{state}_*.png")
                                          .OrderBy(f => f).ToList();
            if (files.Count == 0 && state != "idle")
            {
                files = System.IO.Directory.GetFiles(dir, "idle_*.png").OrderBy(f => f).ToList();
            }
            _frames.AddRange(files);
            double speed = (Settings?.MascotAnimSpeed ?? 1.0) * (_stateSpeeds.TryGetValue(state, out var s) ? s : 1.0);
            _animTimer.Interval = TimeSpan.FromMilliseconds(120.0 / speed);
            if (_frames.Count > 0)
            {
                KratsImage.Visibility = Visibility.Visible;
                LogoImage.Visibility = Visibility.Collapsed;
                Avatar.Visibility = Visibility.Collapsed;
            }
            else
            {
                KratsImage.Visibility = Visibility.Collapsed;
                LogoImage.Visibility = Visibility.Visible;
                Avatar.Visibility = Visibility.Visible;
            }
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
        if (_frames.Count == 0) return;
        try
        {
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

    private void QuestionBox_GotFocus(object sender, RoutedEventArgs e) => SetAnimState("thinking");
    private void QuestionBox_LostFocus(object sender, RoutedEventArgs e) => SetAnimState("idle");

    private void ApplyGameMode()
    {
        try
        {
            if (ChatArea != null) ChatArea.Visibility = _gameMode ? Visibility.Collapsed : Visibility.Visible;
            if (ActionsArea != null) ActionsArea.Visibility = _gameMode ? Visibility.Collapsed : Visibility.Visible;
            if (_gameMode) Topmost = true;
        }
        catch { }
    }

    private void BtnHistory_Click(object sender, RoutedEventArgs e)
    {
        if (_tipHistory.Count == 0) { AppendChat("Krats", "Sem dicas ainda."); return; }
        AppendChat("Krats", "Últimas dicas:");
        foreach (var t in _tipHistory) AppendChat("Krats", "• " + t);
    }

    private void BtnPresentation_Click(object sender, RoutedEventArgs e)
    {
        _presentationMode = !_presentationMode;
        try
        {
            if (ChatArea != null) ChatArea.Visibility = _presentationMode ? Visibility.Collapsed : Visibility.Visible;
            if (ActionsArea != null) ActionsArea.Visibility = _presentationMode ? Visibility.Collapsed : Visibility.Visible;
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

    private void Mascot_MouseMove(object sender, MouseEventArgs e)
    {
        _lastInteraction = DateTime.Now;
        WakeUp();
        try
        {
            var pos = e.GetPosition(Avatar);
            double cx = Avatar.ActualWidth / 2, cy = Avatar.ActualHeight / 2;
            double dx = (pos.X - cx) / cx;
            double dy = (pos.Y - cy) / cy;
            _look.X = Math.Clamp(dx * 4, -4, 4);
            _look.Y = Math.Clamp(dy * 4, -4, 4);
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

    private void AppendChat(string who, string text)
    {
        ChatLog.Text += $"\n{who}: {text}";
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
}
