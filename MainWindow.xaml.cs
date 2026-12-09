using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using WinForms = System.Windows.Forms;
using Drawing = System.Drawing;
using System.Windows.Threading;
using LibreHardwareMonitor.Hardware;

namespace PurgeX;

public partial class MainWindow : Window
{
    private readonly SensorMonitor _monitor;
    private readonly PerfRuntime _perf;
    private readonly StressTester _stress;
    private readonly DispatcherTimer _timer;
    private DateTime _lastSelfCpuCheck = DateTime.MinValue;
    private TimeSpan _lastSelfCpuTime = TimeSpan.Zero;
    private int _highSelfCpuStreak;
    private DateTime _lastHighSelfCpuAlert = DateTime.MinValue;
    private string _lastGameSuggestProcess = "";
    private DateTime _lastGameSuggestAt = DateTime.MinValue;
    private bool _autoGameModeActive;
    private bool _autoGameModePrev;
    private string _autoGameModeProcess = "";
    private DateTime _lastAutoGameModeCheckAt = DateTime.MinValue;

    // Troca de página: dados caros não são refeitos ao alternar rapidamente entre abas.
    private static readonly Dictionary<string, DateTime> _pageLoadedAt = new();
    private const double PageCacheSeconds = 30;
    // Páginas abertas antes do hardware ficar pronto são inicializadas assim que a coleta termina.
    private readonly HashSet<string> _pendingPageInit = new(StringComparer.OrdinalIgnoreCase);
    private bool _hardwareReady;
    // Páginas lazy: criadas na primeira navegação para acelerar startup.
    private readonly Dictionary<string, FrameworkElement> _createdPages = new(StringComparer.OrdinalIgnoreCase);
    private List<InfoNode>? _cachedSystemInfo;
    private bool _gpuPageReady;
    private SystemPage? _pageSystem;
    private DisksPage? _pageDisks;
    private EnergyPage? _pageEnergy;
    private NetPage? _pageNet;
    private DriverPage? _pageDriver;
    private IntegPage? _pageInteg;
    private LauncherPage? _pageLauncher;
    private BottleneckPage? _pageBottleneck;
    private OverlayPage? _pageOverlay;
    private BenchPage? _pageBench;
    private SensorsPage? _pageSensors;
    private DiagPage? _pageDiag;
    private RepairPage? _pageRepair;
    private GpuPage? _pageGpu;
    private GamesPage? _pageGames;
    private OptimizePage? _pageOptimize;
    private CleanPage? _pageClean;
    private StartupPage? _pageStartup;
    private AppsPage? _pageApps;
    private MakerPortsPage? _pageMakerPorts;
    private MakerDrvPage? _pageMakerDrv;
    private OcPage? _pageOc;
    private StressPage? _pageStress;
    private UpdatePage? _pageUpdate;
    // Histórico de navegação: voltar e avançar (botões laterais do mouse ou setas na barra).
    private readonly List<string> _pageHistory = new();
    private int _historyIndex = -1;
    private bool _restoringHistory;
    // Diagnóstico de sensores consulta registry + identidade do usuário: no máximo a cada 10 s.
    private DateTime _cpuSensorCheckedAt = DateTime.MinValue;

    // Placa de vídeo
    private List<GpuInfo> _gpus { get => _perf.Gpus; set => _perf.Gpus = value; }


    // Jogos (a página mantém os dados de FPS; a janela reusa nome/índices do hardware)
    private readonly AppSettings _settings = AppSettings.Load();
    private string _cpuName { get => _perf.CpuName; set => _perf.CpuName = value; }
    private string _gpuName { get => _perf.GpuName; set => _perf.GpuName = value; }
    private double _cpuIdx { get => _perf.CpuIdx; set => _perf.CpuIdx = value; }
    private double _gpuIdx { get => _perf.GpuIdx; set => _perf.GpuIdx = value; }

    // Gargalo + overlay
    private readonly FrameMonitor _frames;
    private const int HotkeyId = 0x5245; // "RE"
    private const int HotkeyIdOverlayProfile = 0x4F50; // "OP"

    // PURGEX BENCH
    private readonly BenchRenderer _bench;
    private CancellationTokenSource? _benchCts { get => _perf.BenchCts; set => _perf.BenchCts = value; }

    // PURGEX OTIMIZA / LIMPEZA
    // As listas ficam na janela: dashboard e "Restaurar tudo" também as usam. Os controles recebem as mesmas instâncias.
    // Uma única leitura das definições: antes eram três chamadas idênticas no arranque.
    private static readonly List<Tweak> TweakDefinitions = WindowsTweaks.All();
    private readonly List<Tweak> _tweaks = TweakDefinitions.Where(t => t.Category == "Jogos").ToList(); // só as definições; o estado é lido ao abrir a página
    private readonly List<Tweak> _cleanTweaks = TweakDefinitions.Where(t => t.Category == "Limpeza").ToList();
    // Ajustes de sistema/desempenho (visualfx, serviços, recursos legados) ficam em Otimização, mas fora dos presets.
    private readonly List<Tweak> _systemTweaks = TweakDefinitions.Where(t => t.Category == "Sistema").ToList();

    // Stress de GPU (estilo FurMark)
    private readonly GpuBurn _burn;

    // Bandeiras compartilhadas: um teste intenso por vez.
    private bool _gpuBurnOn { get => _perf.GpuBurnOn; set => _perf.GpuBurnOn = value; }
    private bool _gameBenchRunning { get => _perf.GameBenchRunning; set => _perf.GameBenchRunning = value; }
    private bool _gpuBenchActive { get => _perf.GpuBenchActive; set => _perf.GpuBenchActive = value; }
    private CancellationTokenSource? _gameBenchCts { get => _perf.GameBenchCts; set => _perf.GameBenchCts = value; }
    private bool BenchRunning => _perf.BenchRunning;
    private bool AnyBenchRunning => _perf.AnyBenchRunning;
    private bool TestRunning => _perf.TestRunning;

    private Brush Fg => (Brush)FindResource("Fg");
    private Brush Ink => (Brush)FindResource("Ink");
    private Brush Muted => (Brush)FindResource("Muted");
    private Brush Card => (Brush)FindResource("Card");

    /// <summary>Ajusta o tamanho inicial à área útil do monitor e centraliza nela.</summary>
    private void FitToWorkArea()
    {
        var work = SystemParameters.WorkArea;
        var (w, h, left, top) = CoreLogic.FitWindowToWorkArea(
            Width, Height, MinWidth, MinHeight, work.Left, work.Top, work.Width, work.Height);
        MinWidth = Math.Min(MinWidth, work.Width);
        MinHeight = Math.Min(MinHeight, work.Height);
        Width = w;
        Height = h;
        if (!double.IsNaN(left)) Left = left;
        if (!double.IsNaN(top)) Top = top;
    }

    public MainWindow(string? startPage = null, string? licenseNote = null, bool showFirstRunGuide = false, string? themeOverride = null)
    {
        _showFirstRunGuide = showFirstRunGuide;
        InitializeComponent();
        FitToWorkArea(); // 1320x840 não cabe em notebook 1366x768: sem isto a barra ficava cortada
        App.Mark("ctor: XAML + paginas");
        BuildNavRail();
        ApplySidebarCollapsed(_settings.SidebarCollapsed, save: false, animate: false);
        _hoverCollapseTimer.Tick += HoverCollapseTimer_Tick;
        ApplyContentFrame();
        App.Mark("ctor: navegacao");
        // Padrões do build: sem-update.txt desativa; update-feed.txt aponta para outro repositório.
        // A escolha feita pelo usuário na página Atualizações sempre vence esses padrões.
        string baseDir = AppContext.BaseDirectory;
        bool privateBuild = File.Exists(System.IO.Path.Combine(baseDir, "sem-update.txt"));
        string? buildFeed = null;
        string buildFeedFile = System.IO.Path.Combine(baseDir, "update-feed.txt");
        if (File.Exists(buildFeedFile))
        {
            try { buildFeed = File.ReadAllText(buildFeedFile).Trim(); } catch { }
        }
        _settings.UpdateFeedUrl = CoreLogic.EffectiveFeedUrl(_settings.UpdateFeedUrl,
            _settings.UpdateFeedConfigured, buildFeed, privateBuild, CoreLogic.DefaultUpdateFeedUrl);
        if (!string.IsNullOrWhiteSpace(themeOverride)) _settings.ThemePreference = themeOverride;
        var asmVer = Assembly.GetExecutingAssembly().GetName().Version;
        SideVersion.Text = "v" + (asmVer is null ? "0.0.0" : $"{asmVer.Major}.{asmVer.Minor}.{asmVer.Build}");
        LicenseStatusText.Text = licenseNote ?? "";
        ThemeManager.Apply(_settings.ThemePreference, _settings.AccentPreference);
        UpdateThemeToggleIcon();
        ApplyPerformanceMode();
        ApplyAccessibility();
        // Sensores primeiro: a navegação inicial pode disparar LoadPageData, que usa _monitor.Rows.
        App.Mark("ctor: licenca/eula/theme");
        _monitor = new SensorMonitor();
        // Bandeja do sistema
        try
        {
            void ShowFromTray() { Show(); ShowInTaskbar = true; WindowState = WindowState.Normal; if (_timer != null) _timer.Interval = TimeSpan.FromSeconds(1); Activate(); }
            var iconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
            Drawing.Icon? icon = System.IO.File.Exists(iconPath)
                ? new Drawing.Icon(iconPath)
                : Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? AppContext.BaseDirectory);
            _tray = new WinForms.NotifyIcon
            {
                Icon = icon ?? Drawing.SystemIcons.Application,
                Text = "PURGEX",
                Visible = true
            };
            var menu = new WinForms.ContextMenuStrip();
            menu.Items.Add("Abrir PurgeX", null, (_, _) => ShowFromTray());
            menu.Items.Add("Limpar RAM agora", null, (_, _) =>
            {
                try
                {
                    var res = Optimizer.CleanMemory();
                    string msg = $"RAM liberada: {res.FreedBytes / 1048576.0:0.0} MB em {res.Trimmed} processos.";
                    _tray?.ShowBalloonTip(2500, "PurgeX", msg, WinForms.ToolTipIcon.Info);
                    try { _settings?.AddActionLog("Limpar RAM (bandeja)", "ok"); } catch { }
                }
                catch (Exception ex)
                {
                    _tray?.ShowBalloonTip(2500, "PurgeX", "N\u00e3o foi poss\u00edvel limpar a RAM. (" + ex.Message + ")", WinForms.ToolTipIcon.Warning);
                    try { _settings?.AddActionLog("Limpar RAM (bandeja)", "falha"); } catch { }
                }
            });
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add("Sair", null, (_, _) => ExitApplication());
            _tray.ContextMenuStrip = menu;
            _tray.MouseClick += (_, e) => { if (e.Button == WinForms.MouseButtons.Left) ShowFromTray(); };
            _tray.DoubleClick += (_, _) => ShowFromTray();
        }
        catch { }
        _frames = new FrameMonitor();
        _frames.Start();
        _bench = new BenchRenderer();
        _stress = new StressTester();
        _burn = new GpuBurn();
        _perf = new PerfRuntime
        {
            Settings = _settings,
            Monitor = _monitor,
            Frames = _frames,
            Bench = _bench,
            Stress = _stress,
            Burn = _burn,
            Tweaks = _tweaks,
            NavigateTo = NavigateToPage,
            AddEvent = AddEvent,
            RequireAdmin = RequireAdmin,
            SetSidebarStress = text => SideStress.Text = text,
            SetSidebarTemp = text => SideTemp.Text = text,
            SetSidebarLoad = text => SideLoad.Text = text,
            SetOverlayEnabled = on => PageOverlay.SetEnabled(on),
            ApplyBeginnerPreset = () =>
            {
                string result = PageOptimize.ApplyBeginnerPreset();
                return result;
            },
            ApplyOptimizationProfile = profileId =>
            {
                string result = PageOptimize.ApplyOptimizationProfile(profileId);
                return result;
            },
            UndoLastAction = () => PageOptimize.UndoLastAction(),
        };
        App.Mark("ctor: servicos");
        PageDash.Runtime = _perf;
        App.Mark("ctor: injecoes");

        string page = string.IsNullOrWhiteSpace(startPage) ? "PageDash" : startPage;
        if (page == "PageDash")
        {
            ShowPage(page);
            SetCurrentPage(page);
            SyncRailSelection(page);
        }
        else if (CoreLogic.NavNameForPage(page) is string navName && FindName(navName) is RadioButton nav)
        {
            // Marcar o RadioButton dispara Nav_Checked: visibilidade, título, grupo da sidebar e dados da página.
            nav.IsChecked = true;
        }
        else
        {
            ShowPage(page);
            LoadPageData(page);
            SetCurrentPage(page);
            SyncRailSelection(page);
        }

        App.Mark("ctor: pagina inicial");
        SnapshotUsb();
        RefreshDrives();
        if (page == "PageDash") TitlePage.Text = "Visão geral";
        RecordPageVisit(page);
        // UpdateDashboard() completo antes de Show() fazia Event Log, registry e SetupDi de forma síncrona.
        // Os dados chegam em LoadHardwareAsync e o timer atualiza a tela com calma depois de aberta.

        // A janela aparece já; as coletas pesadas (WMI, sensores, GPU) rodam em paralelo fora da thread da janela.
        Loaded += async (_, _) =>
        {
            await LoadHardwareAsync();
            if (AppSettings.LoadIssue.Length > 0 && _settings.NotifyActionResults)
                Toast("Configuração recuperada",
                      "settings.json estava corrompido e foi separado em settings.json.invalid.*. " +
                      "O app começou com valores padrão; nada foi enviado para fora.", "");
            _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
    string curVer = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.0.0";
                bool dueUpdate = CoreLogic.ShouldCheckForUpdates(_settings.AutoCheckUpdates, _settings.UpdateFeedUrl,
                                                    _settings.LastUpdateCheckUtc, _settings.UpdateCheckIntervalHours,
                                                    DateTime.UtcNow);
                if (dueUpdate)
                    _ = PageUpdate.CheckForUpdatesAsync(false);
                else
                {
                    // Aviso discreto: badge/texto j? são atualizados por RefreshUpdatePage(); sem toast repetido na abertura.
                        Toast("Atualização disponível", $"Nova versão {_settings.LastUpdateTag} disponível (você tem v{curVer}). Abra Atualizações para saber mais.", "\uE895");
                }
                if (!string.IsNullOrWhiteSpace(_settings.LastSeenAppVersion) &&
                    !string.Equals(_settings.LastSeenAppVersion, curVer, StringComparison.OrdinalIgnoreCase))
                {
                    if (_settings.UpdateNotify)
                Toast("PurgeX atualizado", $"Você está na v{curVer}. Veja o que mudou em Atualizações.", "\uE946");
                }
                _settings.LastSeenAppVersion = curVer;
                _settings.Save();
                PageUpdate.RefreshUpdatePage();
                ShowFirstRunGuideOnce();
            }));
        };

        // A limpeza automática de memória pertence ? página Limpeza, mas o timer deve iniciar no arranque.
        if (_settings.AutoCleanMemory)
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => { if (_settings.AutoCleanMemory) PageClean.RestoreAutoCleanSettings(); });

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) =>
        {
            // Durante a cena de GPU as leituras de sensores (NVML/driver) ficam pausadas: cada consulta trava o driver
            // por um instante e aparecia como engasgo no 1% low do benchmark.
            if (_gpuBenchActive) return;
            if (!IsVisible || WindowState == WindowState.Minimized) return;
            bool busy = TestRunning || AnyBenchRunning;
            if (!busy)
            {
                _monitor.Refresh();
                if (_pageSensors != null && _pageSensors.IsVisible) _pageSensors.UpdateStatus();
                UpdateGpuLive();
                UpdateCpuSensorWarning();
            }
            _pageStress?.UpdateSidebar();
            if (_pageStress != null && (_pageStress.IsVisible || TestRunning || _gpuBurnOn)) _pageStress.UpdatePanel();
            CollectDashSample();
            if (_pageBottleneck != null && (_pageBottleneck.IsVisible || _pageBottleneck.SessionActive)) _pageBottleneck.Update();
            if (_pageBench != null && _pageBench.IsVisible) _pageBench.UpdateLive();
            if (_pageOptimize != null && _pageOptimize.IsVisible) _pageOptimize.UpdateRamStatus();
            if ((DateTime.Now - _lastGameSuggestAt).TotalSeconds > 10) MaybeSuggestGameProfile();
            MaybeAutoGameMode();
            CheckSelfCpuUsage();
        };
        _timer.Start();
        App.Mark("ctor: timer + auto-clean");

        StateChanged += (_, _) =>
        {
            bool max = WindowState == WindowState.Maximized;
            Root.Margin = new Thickness(0); // MaximizeHook limita a janela à área útil: não há mais sobra de 7 px
            Root.CornerRadius = new CornerRadius(max ? 0 : 20);
            if (AppBackground != null) AppBackground.CornerRadius = new CornerRadius(max ? 0 : 20);
            BtnMax.Content = max ? "" : "";
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, ApplyContentFrame);
            if (WindowState == WindowState.Minimized)
            {
                if (_timer != null && (_settings?.LightModeWhenMinimized ?? true)) _timer.Interval = TimeSpan.FromSeconds(10); // modo leve: menos wakeups
                Hide();
                ShowInTaskbar = false;
            }
            else if (IsVisible && _timer != null)
            {
                _timer.Interval = TimeSpan.FromSeconds(1);
            }
        };
        SizeChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, ApplyContentFrame);
        Closing += (_, e) =>
        {
            if (_exiting) return;
            e.Cancel = true;
            Hide();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            _pageClean?.Shutdown();
            _pageRepair?.Shutdown();
            _pageOverlay?.Shutdown();
            _pageStress?.Shutdown();
            _pageBench?.Shutdown();
            _pageOc?.Shutdown();
            _settings.Save();
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            _toast?.Close();
            _frames.Dispose();
            UnregisterHotKey(new System.Windows.Interop.WindowInteropHelper(this).Handle, HotkeyId);
            UnregisterHotKey(new System.Windows.Interop.WindowInteropHelper(this).Handle, HotkeyIdOverlayProfile);
            _pageInteg?.Shutdown();
            _pageLauncher?.Shutdown();
            _pageNet?.Cancel();
            _pageGames?.CancelFetch();
            _monitor.Dispose();
        };
    }

    /// <summary>Coletas lentas da abertura, em paralelo e fora da thread da janela; cada parte preenche a tela quando fica pronta.</summary>
    private async Task LoadHardwareAsync()
    {
        App.Mark("hw: inicio");
        async Task LoadInfo()
        {
            try
            {
                var info = await Task.Run(SystemInfoCollector.Collect);
                App.Mark("hw: sistema (WMI)");
                _cachedSystemInfo = info;
                if (_pageSystem != null)
                {
                    PageSystem.SetCategories(info, 0);
                    PageSystem.Status = $"{Environment.MachineName} \u00B7 {info.Count} categorias";
                }
            }
            catch (Exception ex) { if (_pageSystem != null) PageSystem.Status = $"Não foi possível ler as informações do sistema: {ex.Message}"; }
        }

        async Task LoadSensors()
        {
            try { await _monitor.OpenAsync(); }
            catch (Exception ex) { if (_pageSensors != null) PageSensors.Status = $"Sensores indisponíveis: {ex.Message}"; return; }
            App.Mark($"hw: sensores (LHM {_monitor.OpenMs} ms)");
            _monitor.Refresh();
            UpdateCpuSensorWarning();
            if (_pageSensors != null) PageSensors.AddCategoryChips();
            UpdateDashboard();
        }

        async Task LoadGpu()
        {
            try { _gpus = await Task.Run(GpuInfoCollector.Collect); }
            catch { _gpus = new(); }
            App.Mark("hw: gpu (DXGI/NVML/WMI)");
            _gpuPageReady = true;
            if (_pageGpu != null) PageGpu.SetGpus(_gpus);
            if (_pageSystem != null) _pageSystem.Gpus = _gpus;
            UpdateDashboard();
            // Inicializa Jogos em idle (não bloqueia abertura) para manter nomes/?ndices prontos.
            _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => { if (_gpus.Count > 0) InitGames(); }));
        }

        await Task.WhenAll(LoadInfo(), LoadSensors(), LoadGpu());
        App.Mark("hw: pronto");
        _hardwareReady = true;
        foreach (string page in _pendingPageInit.ToArray()) EnsurePageReady(page);
        _pendingPageInit.Clear();
        // Se o diagnóstico foi a página inicial, repetir com os sensores já abertos.
        if (_currentPage == "PageDiag") _pageDiag?.Reload();
        // Memória/discos/rede/controladores entram depois: o dashboard já está pronto e a leitura
        // não compete com WMI/NVML da abertura. A grade de sensores é atualizada ao terminar.
        _ = LoadExtendedSensorsAsync();
    }

    private async Task LoadExtendedSensorsAsync()
    {
        try { await _monitor.OpenExtendedAsync(); }
        catch { return; } // sensores opcionais não podem derrubar a janela
        App.Mark($"hw: sensores estendidos ({_monitor.ExtendedOpenMs} ms)");
        _monitor.Refresh();
        _pageSensors?.AddMissingCategoryChips();
        _pageSensors?.UpdateStatus();
        // O diagnóstico lista as fontes: se estiver aberto, reflete também o grupo que chegou depois.
        if (_currentPage == "PageDiag") _pageDiag?.Reload();
    }

    // ---------------- Sensores da CPU (PawnIO) ----------------

    /// <summary>Mostra o aviso no menu quando temperatura/consumo da CPU não respondem, com o motivo provável.</summary>
    private void UpdateCpuSensorWarning(bool force = false)
    {
        if (!_monitor.IsOpen) return; // ainda detectando: não acusar falta de sensor antes da hora
        if (!force && (DateTime.Now - _cpuSensorCheckedAt).TotalSeconds < 10) return;
        _cpuSensorCheckedAt = DateTime.Now;
        var p = _monitor.DiagnoseCpuSensors();
        CpuSensorWarn.Visibility = p == SensorMonitor.CpuSensorProblem.None ? Visibility.Collapsed : Visibility.Visible;
        CpuSensorWarnText.Text = p switch
        {
            SensorMonitor.CpuSensorProblem.NotElevated => "Sem permissão de administrador.",
            SensorMonitor.CpuSensorProblem.PawnIOMissing => "Falta o driver PawnIO.",
            SensorMonitor.CpuSensorProblem.ReadFailed => "O driver não respondeu.",
            _ => ""
        };
    }

    private void BtnFixCpuSensors_Click(object sender, RoutedEventArgs e)
    {
        var p = _monitor.DiagnoseCpuSensors();
        string why = SensorMonitor.Explain(p);
        if (p != SensorMonitor.CpuSensorProblem.PawnIOMissing)
        {
            ThemedDialog.Show(why, "PURGEX", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        PromptInstallPawnIO(why);
    }

    internal void PromptInstallPawnIO(string why)
    {
        // winget vem com o Windows 11 e com o Windows 10 atualizado (App Installer).
        string winget = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                               @"Microsoft\WindowsApps\winget.exe");
        if (!System.IO.File.Exists(winget))
        {
            ThemedDialog.Show(why + "\n\nO instalador de pacotes do Windows (winget) não foi encontrado neste PC. " +
                            "Atualize o \"Instalador de Aplicativo\" pela Microsoft Store e use o botão de novo, " +
                            "ou instale o PawnIO (autor: namazso) manualmente.",
                            "PURGEX", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var r = ThemedDialog.Show(why + "\n\nInstalar o PawnIO agora? Vai abrir uma janela com o instalador do Windows (winget). " +
                                "Quando terminar, feche o PURGEX e abra de novo.",
                                "PURGEX", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
                "/k winget install --id namazso.PawnIO -e --accept-package-agreements --accept-source-agreements" +
                " && echo. && echo Pronto! Feche esta janela e reabra o PURGEX.")
            { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            try { ErrorLog.Append("MainWindow.PromptInstallPawnIO", ex); } catch { }
            ThemedDialog.Show("Não foi possível abrir o instalador do PawnIO.\n\n" + ex.Message,
                "PURGEX", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ---------------- Janela / navegação ----------------

    /// <summary>
    /// Conteúdo sempre em tela cheia: sem teto de largura e sem centralização.
    /// O antigo botão de enquadramento está oculto; a preferência FramedContent
    /// continua sendo salva apenas por compatibilidade, sem efeito visual.
    /// </summary>
    private void ApplyContentFrame()
    {
        if (ContentFrame == null) return;
        ContentFrame.MaxWidth = double.PositiveInfinity;
        ContentFrame.HorizontalAlignment = HorizontalAlignment.Stretch;
    }


    public void ApplyAppBehaviorSettings()
    {
        if (_timer == null) return;
        if (WindowState == WindowState.Minimized)
            _timer.Interval = TimeSpan.FromSeconds((_settings?.LightModeWhenMinimized ?? true) ? 10 : 1);
        else
            _timer.Interval = TimeSpan.FromSeconds(1);
    }

    public void ApplyPerformanceMode()
    {
        bool perf = _settings?.PerformanceMode == true;
        var dur = perf ? new Duration(TimeSpan.Zero) : new Duration(TimeSpan.FromMilliseconds(120));
        if (Application.Current?.Resources != null)
            Application.Current.Resources["HoverDur"] = dur;
    }

    public void ApplyAccessibility()
    {
        try
        {
            double scale = _settings?.UiFontScale ?? 1.0;
            if (scale < 1.0) scale = 1.0; if (scale > 1.4) scale = 1.4;
            if (Root != null) Root.LayoutTransform = Math.Abs(scale - 1.0) < 0.01 ? null : new ScaleTransform(scale, scale);

            bool hc = _settings?.HighContrastMode == true;
            var res = Application.Current?.Resources;
            if (res == null) return;
            if (hc)
            {
                // refor\u00e7o de contraste sem trocar o tema base
                void Set(string k, string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); res[k]=b; }
                bool light = ThemeManager.IsLight;
                if (light)
                {
                    Set("Fg", "#000000"); Set("Muted", "#1A1A1A"); Set("Faint", "#333333");
                    Set("Card", "#FFFFFF"); Set("Card2", "#F2F2F2"); Set("Stroke", "#555555");
                }
                else
                {
                    Set("Fg", "#FFFFFF"); Set("Muted", "#F0F0F0"); Set("Faint", "#D0D0D0");
                    Set("Card", "#0A0A0A"); Set("Card2", "#141414"); Set("Stroke", "#B0B0B0");
                }
            }
            else
            {
                // reaplica o tema para desfazer overrides
                ThemeManager.Apply(_settings?.ThemePreference, _settings?.AccentPreference);
            }
        }
        catch { }
    }

    private void UpdateThemeToggleIcon()
    {
        if (BtnThemeToggle == null) return;
        if (ThemeManager.IsGlass)
        {
            BtnThemeToggle.Content = "\uE708";
            BtnThemeToggle.ToolTip = "Tema: Glass (clique para Contraste)";
        }
        else if (ThemeManager.IsContrast)
        {
            BtnThemeToggle.Content = "\uE7F4";
            BtnThemeToggle.ToolTip = "Tema: Contraste (clique para Escuro)";
        }
        else if (ThemeManager.IsLight)
        {
            BtnThemeToggle.Content = "\uE771";
            BtnThemeToggle.ToolTip = "Tema: Claro (clique para Glass)";
        }
        else
        {
            BtnThemeToggle.Content = "\uE706";
            BtnThemeToggle.ToolTip = "Tema: Escuro (clique para Claro)";
        }
    }

    private void BtnThemeToggle_Click(object sender, RoutedEventArgs e)
    {
        string theme = ThemeManager.Current switch
        {
            ThemeManager.Dark => ThemeManager.Light,
            ThemeManager.Light => ThemeManager.Glass,
            ThemeManager.Glass => ThemeManager.Contrast,
            _ => ThemeManager.Dark
        };
        ThemeManager.Apply(theme, _settings?.AccentPreference);
        if (_settings != null)
        {
            _settings.ThemePreference = theme;
            _settings.Save();
        }
        UpdateThemeToggleIcon();
        ApplyAccessibility();
    }

    private void BtnAccentPick_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var menu = new ContextMenu();
        foreach (var opt in ThemeManager.AccentOptions)
        {
            var item = new MenuItem { Header = opt.Name, Tag = opt.Id, FontWeight = opt.Id == ThemeManager.CurrentAccent ? FontWeights.SemiBold : FontWeights.Normal };
            item.Click += (_, _) =>
            {
                ThemeManager.Apply(_settings?.ThemePreference, opt.Id);
                if (_settings != null) { _settings.AccentPreference = opt.Id; _settings.Save(); }
            };
            menu.Items.Add(item);
        }
        menu.PlacementTarget = btn;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Max_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    public void ExitApplication()
    {
        _exiting = true;
        Close();
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (PageDash == null) return; // disparado durante InitializeComponent
        var item = (FrameworkElement)sender;
        string page = (string)item.Tag;
        ShowPage(page);

        // Abre a categoria da página (ex.: quando o painel pula direto para o Benchmark)
        // e mostra "CATEGORIA \u00B7 página" na barra de título.
        // Ignora icones e o pontinho de atualizacao (texto de 1 caractere): o titulo e o ultimo rotulo legivel.
        string name = item is ContentControl { Content: Panel panel }
            ? panel.Children.OfType<TextBlock>().LastOrDefault(t =>
                t.Visibility == Visibility.Visible && !string.IsNullOrWhiteSpace(t.Text) && t.Text.Length > 1)?.Text ?? "" : "";
        if (item.Parent is FrameworkElement { Name: var items } && items.EndsWith("Items")
            && FindName(items[..^5]) is System.Windows.Controls.Primitives.ToggleButton group)
        {
            group.IsChecked = true;
            name = $"{group.Content} \u00B7 {name}";
        }
        TitlePage.Text = name;

        // Algumas páginas carregam dados só quando abertas.
        LoadPageData(page);

        // O menu se recolhe assim que uma ação da esquerda é escolhida.
        SetCurrentPage(page);
        SyncRailSelection(page);
        CancelSidebarHover();
        RecordPageVisit(page);
        ApplySidebarCollapsed(true);
    }

    /// <summary>
    /// ETW/NVML/bitmap só são criados quando a página abre. Se o hardware ainda está sendo lido,
    /// o pedido fica pendente e é atendido no fim de LoadHardwareAsync.
    /// </summary>
    private void EnsurePageReady(string page)
    {
        if (!_hardwareReady)
        {
            _pendingPageInit.Add(page);
            return;
        }
        switch (page)
        {
            case "PageBench": PageBench.Init(); break;
            case "PageBottleneck": PageBottleneck.Init(); break;
            case "PageOc": PageOc.Init(); break;
        }
    }

    /// <summary>Carrega os dados de uma página ao abrir (também usado pelo --page= nos testes de UI).</summary>
    private void LoadPageData(string page)
    {
        // WMI, registry, SetupDi e Event Log não precisam ser refeitos a cada clique nas mesmas abas.
        // Botões explícitos de "Atualizar" chamam seus próprios métodos e ignoram este cache.
        if (_pageLoadedAt.TryGetValue(page, out DateTime loadedAt)
            && (DateTime.Now - loadedAt).TotalSeconds < PageCacheSeconds) return;
        _pageLoadedAt[page] = DateTime.Now;

        // Mostra a página primeiro e adia o carregamento pesado para não travar a navegação.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            switch (page)
            {
                case "PageDash": UpdateDashboard(); break;
                case "PageSensors": PageSensors.RefreshSources(); break;
                case "PageDiag": PageDiag.Reload(); break;
                case "PageRepair": PageRepair.Init(); break;
                case "PageDisks": PageDisks.Reload(); break;
                case "PageEnergy": PageEnergy.Reload(); break;
                case "PageOc": EnsurePageReady(page); PageOc.Refresh(); break;
                case "PageBench": EnsurePageReady(page); break;
                case "PageBottleneck": EnsurePageReady(page); break;
                case "PageInteg": PageInteg.Init(); break;
                case "PageLauncher": PageLauncher.Init(); break;
                case "PageDriver": PageDriver.Init(); break;
                case "PageStartup": PageStartup.Scan(); break;
                case "PageApps": PageApps.Init(); break;
                case "PageMakerPorts": PageMakerPorts.Reload(); break;
                case "PageMakerDrv": PageMakerDrv.Init(); break;
                case "PageOptimize": PageOptimize.Init(); break;
                case "PageClean": PageClean.Init(); break;
                case "PageStress": PageStress.RefreshHardware(); break;
                case "PageUpdate": PageUpdate.Init(); break;
            }
        }));
    }

    private T GetOrCreatePage<T>(string name, ref T? field, Action<T> wire, Thickness? margin = null) where T : FrameworkElement, new()
    {
        if (field != null) return field;
        var p = new T { Name = name, Visibility = Visibility.Collapsed };
        if (margin.HasValue) p.Margin = margin.Value;
        wire(p);
        field = p;
        _createdPages[name] = p;
        ContentFrame.Children.Add(p);
        return p;
    }

    private FrameworkElement EnsurePage(string name) => name switch
    {
        "PageSystem" => PageSystem,
        "PageDisks" => PageDisks,
        "PageEnergy" => PageEnergy,
        "PageNet" => PageNet,
        "PageDriver" => PageDriver,
        "PageInteg" => PageInteg,
        "PageLauncher" => PageLauncher,
        "PageBottleneck" => PageBottleneck,
        "PageOverlay" => PageOverlay,
        "PageBench" => PageBench,
        "PageSensors" => PageSensors,
        "PageDiag" => PageDiag,
        "PageRepair" => PageRepair,
        "PageGpu" => PageGpu,
        "PageGames" => PageGames,
        "PageOptimize" => PageOptimize,
        "PageClean" => PageClean,
        "PageStartup" => PageStartup,
        "PageApps" => PageApps,
        "PageMakerPorts" => PageMakerPorts,
        "PageMakerDrv" => PageMakerDrv,
        "PageOc" => PageOc,
        "PageStress" => PageStress,
        "PageUpdate" => PageUpdate,
        "PageDash" => PageDash,
        _ => PageDash
    };

    private SystemPage PageSystem => GetOrCreatePage("PageSystem", ref _pageSystem, p => { p.RefreshDrives = RefreshDrives; p.ReportButton.Click += BtnReport_Click; p.Status = "Lendo informações do sistema…"; p.Runtime = _perf; p.Monitor = _monitor; });
    private DisksPage PageDisks => GetOrCreatePage("PageDisks", ref _pageDisks, p => { p.Monitor = _monitor; });
    private EnergyPage PageEnergy => GetOrCreatePage("PageEnergy", ref _pageEnergy, p => { p.Monitor = _monitor; });
    private NetPage PageNet => GetOrCreatePage("PageNet", ref _pageNet, p => { p.OtherTestRunning = () => AnyBenchRunning || TestRunning; });
    private DriverPage PageDriver => GetOrCreatePage("PageDriver", ref _pageDriver, p => { p.OpenRepairDevices = () => { PageRepair.SetCategoryFilter(CoreLogic.RepairDevicesCategory); NavigateToPage("PageRepair"); }; });
    private IntegPage PageInteg => GetOrCreatePage("PageInteg", ref _pageInteg, p => { p.Monitor = _monitor; });
    private LauncherPage PageLauncher => GetOrCreatePage("PageLauncher", ref _pageLauncher, p => { p.Settings = _settings; });
    private BottleneckPage PageBottleneck => GetOrCreatePage("PageBottleneck", ref _pageBottleneck, p => { p.Runtime = _perf; });
    private OverlayPage PageOverlay => GetOrCreatePage("PageOverlay", ref _pageOverlay, p => { p.Runtime = _perf; p.Init(); });
    private BenchPage PageBench => GetOrCreatePage("PageBench", ref _pageBench, p => { p.Runtime = _perf; });
    private SensorsPage PageSensors => GetOrCreatePage("PageSensors", ref _pageSensors, p => { p.Monitor = _monitor; p.Status = "Detectando o hardware…"; p.Bind(); if (_monitor.Rows.Count > 0) p.AddCategoryChips(); });
    private DiagPage PageDiag => GetOrCreatePage("PageDiag", ref _pageDiag, p => { p.Monitor = _monitor; p.SetDiagDot = v => { if (DiagNavDot != null) DiagNavDot.Visibility = v ? Visibility.Visible : Visibility.Collapsed; SetRailDiagIndicator(v); }; p.RequestPawnIoInstall = () => PromptInstallPawnIO("O PawnIO não está instalado. Ele permite ler sensores da CPU."); });
    private RepairPage PageRepair => GetOrCreatePage("PageRepair", ref _pageRepair, p => { p.AddEvent = AddEvent; });
    private GpuPage PageGpu => GetOrCreatePage("PageGpu", ref _pageGpu, p => { p.Monitor = _monitor; if (_gpuPageReady && _gpus.Count > 0) p.SetGpus(_gpus); });
    private GamesPage PageGames => GetOrCreatePage("PageGames", ref _pageGames, p => { });
    private OptimizePage PageOptimize => GetOrCreatePage("PageOptimize", ref _pageOptimize, p => { p.Settings = _settings; p.GameTweaks = _tweaks; p.SystemTweaks = _systemTweaks; p.PrivacyTweaks = _cleanTweaks; p.AddEvent = AddEvent; p.RefreshChangeHistory = () => PageUpdate.RefreshChangeHistory(); p.RestoreTweaks = all => { RestoreAllTweaksCore(all, "Restaurar originais", showMessages: true); }; });
    private CleanPage PageClean => GetOrCreatePage("PageClean", ref _pageClean, p => { p.Settings = _settings; p.AddEvent = AddEvent; p.Toast = (title, msg, icon) => Toast(title, msg, icon); p.WorkloadReason = () => IsPerformanceWorkloadRunning(out string reason) ? reason : null; });
    private StartupPage PageStartup => GetOrCreatePage("PageStartup", ref _pageStartup, p => { p.Settings = _settings; p.RequireAdmin = RequireAdmin; });
    private AppsPage PageApps => GetOrCreatePage("PageApps", ref _pageApps, p => { p.Settings = _settings; });
    private MakerPortsPage PageMakerPorts => GetOrCreatePage("PageMakerPorts", ref _pageMakerPorts, p => { p.Settings = _settings; p.RequireAdmin = RequireAdmin; });
    private MakerDrvPage PageMakerDrv => GetOrCreatePage("PageMakerDrv", ref _pageMakerDrv, p => { p.Settings = _settings; p.RequireAdmin = RequireAdmin; });
    private OcPage PageOc => GetOrCreatePage("PageOc", ref _pageOc, p => { p.Runtime = _perf; });
    private StressPage PageStress => GetOrCreatePage("PageStress", ref _pageStress, p => { p.Runtime = _perf; });
    private UpdatePage PageUpdate => GetOrCreatePage("PageUpdate", ref _pageUpdate, p => { p.Settings = _settings; p.Monitor = _monitor; p.AddEvent = AddEvent; p.Toast = (title, msg, icon) => Toast(title, msg, icon); p.GenerateWeeklyReport = force => PageDash.TryGenerateWeeklyReport(force); p.GetWeeklyReportFolder = () => PageDash.GetWeeklyReportFolder(); p.ApplyAutoCleanSettings = () => PageClean.RestoreAutoCleanSettings(); p.GetForegroundProcessName = () => { try { IntPtr hwnd = GetForegroundWindow(); if (hwnd == IntPtr.Zero) return null; _ = GetWindowThreadProcessId(hwnd, out uint pid); return pid == 0 ? null : System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; } catch { return null; } }; p.IsRestoringAll = () => _restoringAll; p.SetSidebarStatus = msg => { UpdateStatus.Text = msg; SupportReportContext.LastResult = msg ?? ""; }; p.SetUpdateDots = v => { UpdateDot.Visibility = v; UpdateNavDot.Visibility = v; SetRailUpdateIndicator(v == Visibility.Visible); }; p.RestoreAllChanges = () => RestoreAllChangesAsync(); p.RefreshUpdatePage(); });

    private void ShowPage(string name)
    {
        EnsurePage(name);
        foreach (var p in _createdPages.Values.Append(PageDash))
        {
            bool isTarget = p.Name == name;
            Visibility desired = isTarget ? Visibility.Visible : Visibility.Collapsed;
            if (p.Visibility != desired)
            {
                p.Visibility = desired;
                if (isTarget)
                {
                    p.BeginAnimation(UIElement.OpacityProperty, null);
                    if (_settings?.PerformanceMode == true)
                    {
                        p.Opacity = 1;
                    }
                    else
                    {
                        p.Opacity = 0;
                        p.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140))
                        {
                            EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                        });
                    }
                }
            }
            else if (isTarget && p.Opacity < 1)
            {
                p.BeginAnimation(UIElement.OpacityProperty, null);
                p.Opacity = 1;
            }
        }
    }

    /// <summary>Navegação usada pela Visão geral: marca o item da sidebar ou abre direto quando não há item.</summary>
    private void NavigateToPage(string page)
    {
        if (CoreLogic.NavNameForPage(page) is string navName && FindName(navName) is RadioButton nav)
        {
            nav.IsChecked = true;
            return;
        }
        ShowPage(page);
        LoadPageData(page);
        SetCurrentPage(page);
        SyncRailSelection(page);
        RecordPageVisit(page);
    }

    // ---------------- Atalhos globais: Ctrl+F abre o filtro; Alt+setas navega o histórico ----------------

    /// <summary>Ctrl+F abre Otimização no filtro; Alt+←/Alt+→ repetem os botões de histórico; Ctrl+K abre busca global.</summary>
    private void Root_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (SearchOverlay?.Visibility == Visibility.Visible && e.Key == Key.Escape)
        { CloseSearchAndRestoreFocus(); e.Handled = true; return; }
        // Alt+setas chegam como Key.System: a tecla real está em SystemKey.
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            if (key == Key.Left && BtnBack.IsEnabled) { GoBack(); e.Handled = true; return; }
            if (key == Key.Right && BtnForward.IsEnabled) { GoForward(); e.Handled = true; return; }
        }
        if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)
        { OpenSearch(); e.Handled = true; return; }
        if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control) return;
        e.Handled = true;
        if (_currentPage != "PageOptimize") NavigateToPage("PageOptimize");
        PageOptimize.FocusTweakSearch();
    }

    // ---------------- Histórico: botões laterais do mouse e setas da barra ----------------

    private void BtnBack_Click(object sender, RoutedEventArgs e) => GoBack();
    private void BtnForward_Click(object sender, RoutedEventArgs e) => GoForward();

    /// <summary>XButton1/2 existem em qualquer controle: captura no túnel antes dos filtros da página.</summary>
    private void Root_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.XButton1)
        {
            GoBack();
            e.Handled = true;
        }
        else if (e.ChangedButton == MouseButton.XButton2)
        {
            GoForward();
            e.Handled = true;
        }
    }

    private void GoBack()
    {
        if (_historyIndex <= 0) return;
        _restoringHistory = true;
        try
        {
            _historyIndex--;
            RestoreHistoryPage(_pageHistory[_historyIndex]);
        }
        finally
        {
            _restoringHistory = false;
            UpdateHistoryButtons();
        }
    }

    private void GoForward()
    {
        if (_historyIndex < 0 || _historyIndex >= _pageHistory.Count - 1) return;
        _restoringHistory = true;
        try
        {
            _historyIndex++;
            RestoreHistoryPage(_pageHistory[_historyIndex]);
        }
        finally
        {
            _restoringHistory = false;
            UpdateHistoryButtons();
        }
    }

    private void RestoreHistoryPage(string page)
    {
        // Marcar o botão da sidebar reaproveita Nav_Checked: título, grupo, dados e recolhimento.
        if (CoreLogic.NavNameForPage(page) is string navName && FindName(navName) is RadioButton nav)
        {
            if (nav.IsChecked != true) { nav.IsChecked = true; return; }
        }
        ShowPage(page);
        LoadPageData(page);
        SetCurrentPage(page);
        SyncRailSelection(page);
    }

    private void RecordPageVisit(string page)
    {
        if (_restoringHistory || string.IsNullOrWhiteSpace(page)) return;
        if (_historyIndex >= 0 && _historyIndex < _pageHistory.Count &&
            string.Equals(_pageHistory[_historyIndex], page, StringComparison.OrdinalIgnoreCase)) return;
        if (_historyIndex >= 0 && _historyIndex < _pageHistory.Count - 1)
            _pageHistory.RemoveRange(_historyIndex + 1, _pageHistory.Count - _historyIndex - 1);
        _pageHistory.Add(page);
        _historyIndex = _pageHistory.Count - 1;
        UpdateHistoryButtons();
    }

    private void UpdateHistoryButtons()
    {
        BtnBack.IsEnabled = _historyIndex > 0;
        BtnForward.IsEnabled = _historyIndex >= 0 && _historyIndex < _pageHistory.Count - 1;
    }

    // ---------------- Unidades e dispositivos conectados ----------------

    private List<DriveCard> _drives { get => _perf.Drives; set => _perf.Drives = value; }
    private Dictionary<string, UsbDevice> _usbPresent = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _lastVolumeEvent = DateTime.MinValue;
    private DispatcherTimer? _usbDebounce;
    private ToastWindow? _toast;
    private bool _exiting;
    private WinForms.NotifyIcon? _tray;

    private async void RefreshDrives()
    {
        _drives = await Task.Run(DriveMap.Read);
        PageSystem.SetDrives(_drives);
        long total = _drives.Sum(d => d.Total), free = _drives.Sum(d => d.Free);
        PageSystem.SetDrivesSummary($"{_drives.Count} unidades \u00B7 {DriveCard.Fmt(free)} livres de {DriveCard.Fmt(total)}");
    }

    private void Toast(string title, string text, string icon)
    {
        AddEvent(icon, title, text.Split('\n')[0], "");
        _toast ??= new ToastWindow();
        _toast.Notify(title, text, icon);
    }

    private async void SnapshotUsb()
    {
        try
        {
            var list = await Task.Run(UsbCleaner.List);
            _usbPresent = list.Where(d => d.Present).GroupBy(d => d.InstanceId).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        }
        catch { }
    }

    /// <summary>WM_DEVICECHANGE: unidades (pendrive, HD externo) e qualquer dispositivo USB.</summary>
    private void OnDeviceChange(int ev, IntPtr lParam)
    {
        const int DBT_DEVNODES_CHANGED = 0x0007, DBT_DEVICEARRIVAL = 0x8000, DBT_DEVICEREMOVECOMPLETE = 0x8004, DBT_DEVTYP_VOLUME = 2;
        if ((ev == DBT_DEVICEARRIVAL || ev == DBT_DEVICEREMOVECOMPLETE) && lParam != IntPtr.Zero &&
            Marshal.ReadInt32(lParam, 4) == DBT_DEVTYP_VOLUME)
        {
            int mask = Marshal.ReadInt32(lParam, 12); // DEV_BROADCAST_VOLUME.dbcv_unitmask: bit 0 = A:
            var letters = Enumerable.Range(0, 26).Where(i => (mask & (1 << i)) != 0).Select(i => $"{(char)('A' + i)}:").ToList();
            _lastVolumeEvent = DateTime.Now;
            OnVolumes(letters, ev == DBT_DEVICEARRIVAL);
        }
        else if (ev == DBT_DEVNODES_CHANGED)
        {
            // Chega várias vezes seguidas por dispositivo: espera assentar e compara com a lista anterior.
            _usbDebounce ??= new DispatcherTimer(TimeSpan.FromMilliseconds(1500), DispatcherPriority.Normal, (_, _) =>
            {
                _usbDebounce!.Stop();
                DiffUsb();
            }, Dispatcher);
            _usbDebounce.Stop();
            _usbDebounce.Start();
        }
    }

    private async void OnVolumes(List<string> letters, bool arrived)
    {
        if (arrived) await Task.Delay(800); // o sistema de arquivos leva um instante para montar
        var before = _drives;
        var now = await Task.Run(DriveMap.Read);
        foreach (var l in letters)
        {
            if (arrived && now.FirstOrDefault(d => d.Letter.Equals(l, StringComparison.OrdinalIgnoreCase)) is { } d)
                if (_settings.NotifyDevices)
                Toast(d.Removable ? "Pendrive conectado" : "Unidade conectada",
                      $"{d.Title} \u00B7 {DriveCard.Fmt(d.Free)} livres de {DriveCard.Fmt(d.Total)}" + (d.Disk.Length > 0 ? $"\n{d.Disk}" : ""), "");
            else if (!arrived)
            {
                var old = before.FirstOrDefault(d => d.Letter.Equals(l, StringComparison.OrdinalIgnoreCase));
                if (_settings.NotifyDevices)
                Toast("Unidade removida", old != null ? $"{old.Title} pode ser desconectada." : $"{l} removida.", "");
            }
        }
        _drives = now;

        // Discos físicos (lista abaixo dos cartões) também mudam com pendrive/HD externo.
        await PageSystem.RefreshStorageNodeAsync();
        if (PageSystem.StorageVisible) RefreshDrives();
    }

    private async void DiffUsb()
    {
        List<UsbDevice> list;
        try { list = await Task.Run(UsbCleaner.List); } catch { return; }
        var present = list.Where(d => d.Present).GroupBy(d => d.InstanceId)
                          .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var added = present.Values.Where(d => !_usbPresent.ContainsKey(d.InstanceId)).ToList();
        var removed = _usbPresent.Values.Where(d => !present.ContainsKey(d.InstanceId)).ToList();
        _usbPresent = present;
        if (PageMakerPorts.IsVisible) PageMakerPorts.Reload();
        if (PageMakerDrv.IsVisible) PageMakerDrv.RefreshDevices(); // placa plugada/removida: atualiza o diagnóstico

        // Pendrives já geram aviso de unidade: não repete com o nome genérico "armazenamento em massa".
        bool volumeJustNow = (DateTime.Now - _lastVolumeEvent).TotalSeconds < 4;
        static bool Storage(UsbDevice d) => d.Name.Contains("Mass Storage", StringComparison.OrdinalIgnoreCase) ||
                                            d.Name.Contains("Armazenamento", StringComparison.OrdinalIgnoreCase);
        // Um dispositivo composto (ex.: Arduino Leonardo) gera vários registros: anuncia o mais descritivo.
        static UsbDevice? Best(List<UsbDevice> l) =>
            l.FirstOrDefault(d => d.Port != null) ?? l.FirstOrDefault(d => d.Maker != null) ??
            l.FirstOrDefault(d => !d.Name.Contains("Composite", StringComparison.OrdinalIgnoreCase) &&
                                  !d.Name.Contains("Hub", StringComparison.OrdinalIgnoreCase)) ?? l.FirstOrDefault();

        added = added.Where(d => !Storage(d)).ToList();
        removed = removed.Where(d => !Storage(d)).ToList();
        if (_settings.NotifyDevices)
        {
            if (!volumeJustNow && Best(added) is { } a)
                Toast("Dispositivo USB conectado", a.Name + (a.Maker != null && !a.Name.Contains(a.Maker) ? $" · {a.Maker}" : ""), "??");
            else if (!volumeJustNow && Best(removed) is { } r)
                Toast("Dispositivo USB desconectado", r.Name, "??");
        }
    }

    // ---------------- Placa de vídeo ----------------

    private void UpdateGpuLive()
    {
        // Barra lateral: GPU principal (dedicada = primeira da lista).
        if (_gpus.Count > 0)
        {
            var load = _monitor.Rows.FirstOrDefault(r => r.Hardware == _gpus[0].Name && r.Type == SensorType.Load
                                                          && r.Name == "GPU Core");
            SideGpuTemp.Text = MainGpuTemp() is float t ? $"{t:0.#} °C" : "—";
            SideGpuLoad.Text = load?.RawValue is float l ? $"{l:0} %" : "—";
        }
        PageGpu.UpdateLive();
        PageSystem.UpdateGpuLive();
    }

    // ---------------- Jogos ----------------

    private void InitGames()
    {
        PageGames.Init(_gpus, _settings);
        _cpuName = PageGames.CpuName;
        _gpuName = PageGames.GpuName;
        _cpuIdx = PageGames.CpuIdx;
        _gpuIdx = PageGames.GpuIdx;
    }
    // ---------------- PURGEX BENCH ----------------

    /// <summary>Nunca mexe na memória enquanto algo intenso está rodando (jogo, benchmark ou stress test).</summary>
    private bool IsPerformanceWorkloadRunning(out string reason)
    {
        if (_stress.Running) { reason = "teste de estresse de CPU em andamento"; return true; }
        if (_burn.Running || _gpuBenchActive) { reason = "benchmark de GPU em andamento"; return true; }
        if (BenchRunning) { reason = "PURGEX BENCH em andamento"; return true; }
        if (_perf.BnSessionActive || _perf.OverlayVisible) { reason = "jogo com overlay em andamento"; return true; }
        if (FullscreenWindowIsActive()) { reason = "aplicativo em tela cheia (jogo)"; return true; }
        reason = "";
        return false;
    }

    /// <summary>Procura qualquer janela visível que ocupe o monitor onde está, não só a que está em primeiro plano.</summary>
    private static bool FullscreenWindowIsActive()
    {
        try
        {
            bool found = false;
            EnumWindows((hwnd, _) =>
            {
                if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return true; // ignora ocultas/minimizadas
                GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == Environment.ProcessId) return true; // a própria janela do PURGEX/overlay
                if (!GetWindowRect(hwnd, out var r)) return true;

                IntPtr monitor = MonitorFromWindow(hwnd, 2); // MONITOR_DEFAULTTONEAREST
                var mi = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                if (!GetMonitorInfo(monitor, ref mi)) return true;

                int mw = mi.Monitor.Right - mi.Monitor.Left;
                int mh = mi.Monitor.Bottom - mi.Monitor.Top;
                if (CoreLogic.IsFullscreen(r.Right - r.Left, r.Bottom - r.Top, mw, mh))
                {
                    found = true;
                    return false; // para de enumerar
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }
        catch { return false; }
    }

    private bool RequireAdmin()
    {
        if (SensorMonitor.IsElevated) return true;
        ThemedDialog.Show("Esta ação precisa do PURGEX aberto como administrador.", "PURGEX",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    // ---------------- Overlay ----------------

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        System.Windows.Interop.HwndSource.FromHwnd(hwnd)?.AddHook(HotkeyHook);
        System.Windows.Interop.HwndSource.FromHwnd(hwnd)?.AddHook(MaximizeHook);
        // Ctrl + Shift + O, sem repetição ao segurar
        if (!RegisterHotKey(hwnd, HotkeyId, 0x0002 | 0x0004 | 0x4000, 0x4F))
            NotifyHotkeyConflict("Ctrl + Shift + O");
        if (!RegisterHotKey(hwnd, HotkeyIdOverlayProfile, 0x0002 | 0x0004 | 0x4000, 0x50)) // Ctrl+Shift+P
            NotifyHotkeyConflict("Ctrl + Shift + P");
    }

    private void NotifyHotkeyConflict(string combo)
    {
        // Aviso depois da inicialização: nunca bloqueia a abertura da janela.
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try { Toast("Atalho já em uso", $"O atalho {combo} está ocupado por outro programa e não vai funcionar até ser liberado.", "\uE7BA"); }
            catch { /* o aviso nunca pode travar o app */ }
        }));
    }

    // ---- Maximizar sem cobrir a barra de tarefas (em qualquer lado da tela e em qualquer monitor) ----

    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo { public NativePoint Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public int Flags; }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    /// <summary>
    /// Sem borda nativa, o Windows maximiza a janela para a tela inteira e a barra de tarefas (principalmente em cima ou
    /// nas laterais) cobre parte dela. Aqui a área máxima passa a ser a área útil do monitor onde a janela está.
    /// </summary>
    private IntPtr MaximizeHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != 0x0024) return IntPtr.Zero; // WM_GETMINMAXINFO
        try
        {
            var monitor = MonitorFromWindow(hwnd, 2); // MONITOR_DEFAULTTONEAREST
            var mi = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref mi))
            {
                var info = Marshal.PtrToStructure<MinMaxInfo>(lParam);
                info.MaxPosition = new NativePoint { X = mi.Work.Left - mi.Monitor.Left, Y = mi.Work.Top - mi.Monitor.Top };
                info.MaxSize = new NativePoint { X = mi.Work.Right - mi.Work.Left, Y = mi.Work.Bottom - mi.Work.Top };
                Marshal.StructureToPtr(info, lParam, true);
                handled = true;
            }
        }
        catch { }
        return IntPtr.Zero;
    }

    private IntPtr HotkeyHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == (int)ShowMessage)
        {
            Show();
            ShowInTaskbar = true;
            WindowState = WindowState.Normal;
            Activate();
            handled = true;
        }
        else if (msg == 0x0312 && wParam.ToInt32() == HotkeyId) // WM_HOTKEY
        {
            PageOverlay.Toggle();
            handled = true;
        }
        else if (msg == 0x0312 && wParam.ToInt32() == HotkeyIdOverlayProfile)
        {
            PageOverlay?.SaveCurrentGameProfile();
            handled = true;
        }
        else if (msg == 0x0219) // WM_DEVICECHANGE
            OnDeviceChange(wParam.ToInt32(), lParam);
        return IntPtr.Zero;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string lpString);

    private static readonly uint ShowMessage = RegisterWindowMessage("PurgeX.Show");

    private void CheckSelfCpuUsage()
    {
        try
        {
            var now = DateTime.UtcNow;
            if ((now - _lastSelfCpuCheck).TotalSeconds < 5) return;
            using var proc = System.Diagnostics.Process.GetCurrentProcess();
            var cpuTime = proc.TotalProcessorTime;
            if (_lastSelfCpuCheck != DateTime.MinValue)
            {
                double elapsedMs = (now - _lastSelfCpuCheck).TotalMilliseconds;
                double cpuMs = (cpuTime - _lastSelfCpuTime).TotalMilliseconds;
                if (elapsedMs > 0)
                {
                    double cpuPct = (cpuMs / (elapsedMs * Environment.ProcessorCount)) * 100.0;
                    if (cpuPct >= 25.0) _highSelfCpuStreak++; else _highSelfCpuStreak = 0;
                    if ((_settings?.AlertHighCpuUsage ?? true) && _highSelfCpuStreak >= 6 && (now - _lastHighSelfCpuAlert).TotalMinutes >= 10)
                    {
                        _lastHighSelfCpuAlert = now;
                        _highSelfCpuStreak = 0;
                        ShowToastFromPage("PurgeX usando CPU alto",
                            "O PurgeX ficou com uso de CPU alto por um tempo. Quando minimizado, o modo leve já reduz as atualizações.",
                            "\uE7BA");
                        AddEvent("!", "PURGEX", "CPU alta do app", "Uso de CPU do PurgeX ficou alto por período sustentado.");
                    }
                }
            }
            _lastSelfCpuCheck = now;
            _lastSelfCpuTime = cpuTime;
        }
        catch { }
    }

    private void MaybeAutoGameMode()
    {
        if ((DateTime.Now - _lastAutoGameModeCheckAt).TotalSeconds < 10) return;
        _lastAutoGameModeCheckAt = DateTime.Now;
        try
        {
            if (_settings is null) return;
            if (!_settings.AutoGameModeEnabled)
            {
                if (_autoGameModeActive) RestoreAutoGameMode();
                return;
            }

            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) { if (_autoGameModeActive) RestoreAutoGameMode(); return; }
            if (!GetWindowRect(hwnd, out var r)) { if (_autoGameModeActive) RestoreAutoGameMode(); return; }
            double w = r.Right - r.Left;
            double h = r.Bottom - r.Top;
            double sw = SystemParameters.PrimaryScreenWidth;
            double sh = SystemParameters.PrimaryScreenHeight;
            bool fullscreenLike = w >= sw * 0.95 && h >= sh * 0.95;
            _ = GetWindowThreadProcessId(hwnd, out uint pid);
            string name = "";
            if (pid != 0)
            {
                try { name = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; } catch { name = ""; }
            }
            string lower = name.ToLowerInvariant();
            bool isSystem = lower is "" or "explorer" or "applicationframehost" or "searchhost" or "shellexperiencehost" or "purgex";
            bool matchesList = !string.IsNullOrWhiteSpace(lower)
                && (_settings.AutoGameModeProcesses?.Any(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase) || string.Equals(p, lower, StringComparison.OrdinalIgnoreCase)) == true);
            bool gameActive = (!isSystem && fullscreenLike) || matchesList;

            if (gameActive)
            {
                if (_autoGameModeActive) return; // j? aplicado, não repetir
                var gm = TweakDefinitions.FirstOrDefault(t => string.Equals(t.Id, "gamemode", StringComparison.OrdinalIgnoreCase));
                if (gm == null) return;
                gm.Refresh();
                _autoGameModePrev = gm.IsOn;
                if (!gm.IsOn)
                {
                    gm.Write(true, _settings);
                    gm.Refresh();
                }
                _autoGameModeActive = true;
                _autoGameModeProcess = name;
                AddEvent("?", "MODO JOGO", "Ativado automaticamente", $"Detectado: {name} (tela cheia).");
                if (_settings.NotifyActionResults)
                    Toast("Modo Jogo automático", $"Ativado para {name}. Ao sair, o estado anterior ser\xc3\xa1 restaurado.", "\uE7FC");
            }
            else
            {
                if (_autoGameModeActive) RestoreAutoGameMode();
            }
        }
        catch { }
    }

    private void RestoreAutoGameMode()
    {
        try
        {
            var gm = TweakDefinitions.FirstOrDefault(t => string.Equals(t.Id, "gamemode", StringComparison.OrdinalIgnoreCase));
            if (gm != null)
            {
                gm.Refresh();
                if (gm.IsOn != _autoGameModePrev)
                {
                    gm.Write(_autoGameModePrev, _settings);
                    gm.Refresh();
                }
            }
            string proc = _autoGameModeProcess;
            _autoGameModeActive = false;
            _autoGameModeProcess = "";
            AddEvent("?", "MODO JOGO", "Estado restaurado", string.IsNullOrWhiteSpace(proc) ? "Jogo/app saiu da tela cheia." : $"{proc} saiu da tela cheia.");
            if (_settings.NotifyActionResults)
                Toast("Modo Jogo automático", "Jogo/app saiu da tela cheia. Estado anterior restaurado.", "\uE7FC");
        }
        catch { _autoGameModeActive = false; _autoGameModeProcess = ""; }
    }

    private void MaybeSuggestGameProfile()
    {
        _lastGameSuggestAt = DateTime.Now;
        try
        {
            if (_settings is null || !_settings.SuggestGameProfile) return;
            if (string.Equals(_settings.SelectedOptimizationProfile, "games", StringComparison.OrdinalIgnoreCase)) return;
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return;
            if (!GetWindowRect(hwnd, out var r)) return;
            double w = r.Right - r.Left;
            double h = r.Bottom - r.Top;
            double sw = SystemParameters.PrimaryScreenWidth;
            double sh = SystemParameters.PrimaryScreenHeight;
            bool fullscreenLike = w >= sw * 0.95 && h >= sh * 0.95;
            if (!fullscreenLike) return;
            _ = GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return;
            string name;
            try { name = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; } catch { return; }
            if (string.IsNullOrWhiteSpace(name)) return;
            string lower = name.ToLowerInvariant();
            if (lower is "explorer" or "applicationframehost" or "searchhost" or "shellexperiencehost" or "purgex") return;
            if (string.Equals(_lastGameSuggestProcess, name, StringComparison.OrdinalIgnoreCase)) return;
            _lastGameSuggestProcess = name;
            Toast("Jogo/app detectado", $"'{name}' em tela cheia. Quer aplicar o perfil Jogos? Abra Visão geral > Perfil Jogos.", "\uE7FC");
        }
        catch { }
    }

    // ---------------- Busca global ----------------

    private sealed record SearchCommand(string Title, string Detail, string Page, string? TweakTitle = null);

    private static readonly SearchCommand[] SearchCommands =
    {
        new("Visão geral", "Dashboard, perfis e saúde do PC", "PageDash"),
        new("Otimização", "Perfis, tweaks e histórico de ações", "PageOptimize"),
        new("Limpeza", "Arquivos temporários e manutenção", "PageClean"),
        new("Corrigir erros", "Reparos do Windows", "PageRepair"),
        new("Sensores", "Temperaturas e leituras", "PageSensors"),
        new("Discos", "Uso e saúde dos discos", "PageDisks"),
        new("Drivers", "Drivers e dispositivos", "PageDriver"),
        new("Overlay", "OSD em jogos", "PageOverlay"),
        new("Gargalo", "CPU/GPU bottleneck", "PageBottleneck"),
        new("Média FPS", "Média de FPS em jogos", "PageGames"),
        new("Benchmark", "Teste de desempenho", "PageBench"),
        new("Stress test", "Estabilidade CPU/GPU", "PageStress"),
        new("Overclock", "Análise e recomendações", "PageOc"),
        new("Inicialização", "Apps na inicialização", "PageStartup"),
        new("Instalar App", "Instalar programas pós-formatação", "PageApps"),
        new("Rede", "Testes e informações de rede", "PageNet"),
        new("Energia", "Planos e consumo", "PageEnergy"),
        new("Atualizações", "Versão e update", "PageUpdate"),
        new("Diagnóstico", "Logs e diagnósticos", "PageDiag"),
        new("Sistema", "Inventário e informações do PC", "PageSystem"),
        new("Placa de vídeo", "GPU, VRAM e drivers", "PageGpu"),
        new("Biblioteca", "Launchers e jogos instalados", "PageLauncher"),
        new("Integração", "Iluminação e dispositivos RGB", "PageInteg"),
        new("Portas COM", "Portas seriais disponíveis", "PageMakerPorts"),
        new("Drivers seriais", "Drivers de dispositivos seriais", "PageMakerDrv"),
        new("Limpar RAM", "Ação · liberar memória agora", "__cleanram__"),
        new("Desfazer última ação", "Ação · reverter última otimização", "__undo__"),
        new("Copiar relatório de suporte", "Ação · relatório sanitizado", "__support__"),
        new("Exportar relatório de suporte", "Ação · salvar relatório sanitizado", "__exportreport__"),
        new("Verificar atualizações", "Ação · consultar nova versão", "__checkupdate__"),
        new("Sugestão de perfil Jogos", "Configuração · opt-in na Visão geral", "PageDash"),
        new("Snapshot automático antes de perfil", "Configuração · opt-in na Visão geral", "PageDash"),
        new("Limpeza automática de RAM", "Configuração · Limpeza", "PageClean"),
        new("Avisos de atualização", "Configuração · Atualizações", "PageUpdate"),
        new("Canal de atualização", "Configuração · Atualizações", "PageUpdate"),
        new("Overlay automático por jogo", "Configuração · Overlay", "PageOverlay"),
        new("Ações rápidas da Visão Geral", "Configuração · personalizar atalhos", "PageDash"),
    };

    // Elemento que tinha o foco antes da busca; devolvido a ele quando o usuario fecha com Esc.
    private IInputElement? _focusBeforeSearch;

    public void OpenSearchFromPage() => OpenSearch();
    public void ShowToastFromPage(string title, string text, string icon = "\uE946") => Toast(title, text, icon);

    private void OpenSearch()
    {
        if (SearchOverlay == null) return;
        _focusBeforeSearch = FocusManager.GetFocusedElement(this);
        SearchOverlay.Opacity = 0;
        SearchOverlay.Visibility = Visibility.Visible;
        SearchOverlay.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140))
        {
            EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
        });
        SearchBox.Text = "";
        FilterSearch("");
        SearchBox.Focus();
    }

    private void CloseSearch()
    {
        if (SearchOverlay == null) return;
        SearchOverlay.BeginAnimation(UIElement.OpacityProperty, null);
        SearchOverlay.Opacity = 1;
        SearchOverlay.Visibility = Visibility.Collapsed;
    }

    // Esc devolve o foco a quem abriu a busca; mouse/Enter nao (a navegacao ja troca de pagina).
    private void CloseSearchAndRestoreFocus()
    {
        CloseSearch();
        if (_focusBeforeSearch is UIElement previous && previous.IsVisible && previous.IsEnabled)
            Keyboard.Focus(previous);
        _focusBeforeSearch = null;
    }

    private void SearchOverlay_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == SearchOverlay) CloseSearch();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => FilterSearch(SearchBox.Text);

    private List<SearchCommand>? _tweakSearchCommands;

    private void FilterSearch(string query)
    {
        query = (query ?? "").Trim();
        var items = string.IsNullOrWhiteSpace(query)
            ? SearchCommands.ToList()
            : SearchCommands.Where(c => (c.Title + " " + c.Detail).Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        if (query.Length >= 2)
        {
            _tweakSearchCommands ??= WindowsTweaks.All()
                .Select(t => new SearchCommand(t.Title, "Otimização · ajuste", "PageOptimize", t.Title))
                .GroupBy(c => c.Title, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();
            items.AddRange(_tweakSearchCommands.Where(c => c.Title.Contains(query, StringComparison.OrdinalIgnoreCase)));
        }
        SearchResults.ItemsSource = items;
        SearchNoResults.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SearchResults.Visibility = items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (items.Count > 0) SearchResults.SelectedIndex = 0;
    }

    private async void RunSearchCommand(SearchCommand? cmd)
    {
        if (cmd == null) return;
        CloseSearch();
        switch (cmd.Page)
        {
            case "__support__":
                BtnCopySupportReport_Click(this, new RoutedEventArgs());
                return;
            case "__exportreport__":
                try
                {
                    var dlg = new Microsoft.Win32.SaveFileDialog { FileName = "purgex-diagnostico.html", Filter = "HTML|*.html|JSON|*.json|Texto|*.txt" };
                    if (dlg.ShowDialog() == true)
                    {
                        SupportReport.Export(dlg.FileName, _currentPage ?? "—");
                        if (_settings.NotifyActionResults)
                Toast("Relatório exportado", "Diagnóstico sanitizado salvo.", "\uE8C8");
                    }
                }
                catch (Exception ex) { if (_settings.NotifyActionResults) Toast("Não foi possível exportar", ex.Message, "\uE7BA"); }
                return;
            case "__cleanram__":
                try
                {
                    if (_settings.NotifyActionResults)
                Toast("Limpeza de RAM", await Optimizer.CleanMemoryFormattedAsync(), "\uE964");
                }
                catch (Exception ex) { if (_settings.NotifyActionResults) Toast("Não foi possível limpar a RAM", ex.Message, "\uE7BA"); }
                return;
            case "__undo__":
                PageOptimize.UndoLastAction();
                return;
            case "__checkupdate__":
                NavigateToPage("PageUpdate");
                _ = PageUpdate.CheckForUpdatesAsync(true);
                return;
        }
        NavigateToPage(cmd.Page);
        if (!string.IsNullOrWhiteSpace(cmd.TweakTitle) && cmd.Page == "PageOptimize")
            PageOptimize.FocusTweak(cmd.TweakTitle);
    }

    private void SearchResults_MouseDoubleClick(object sender, MouseButtonEventArgs e) => RunSearchCommand(SearchResults.SelectedItem as SearchCommand);

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { CloseSearchAndRestoreFocus(); e.Handled = true; }
        else if (e.Key == Key.Down) { SearchResults.Focus(); if (SearchResults.Items.Count > 0) SearchResults.SelectedIndex = Math.Min(SearchResults.SelectedIndex + 1, SearchResults.Items.Count - 1); e.Handled = true; }
        else if (e.Key == Key.Enter) { RunSearchCommand(SearchResults.SelectedItem as SearchCommand); e.Handled = true; }
    }

    private void SearchResults_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { CloseSearchAndRestoreFocus(); e.Handled = true; }
        else if (e.Key == Key.Enter) { RunSearchCommand(SearchResults.SelectedItem as SearchCommand); e.Handled = true; }
    }

    // ---------------- Sensores ----------------

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
}
