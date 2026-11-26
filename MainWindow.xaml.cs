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
using System.Windows.Threading;
using LibreHardwareMonitor.Hardware;

namespace PurgeX;

public partial class MainWindow : Window
{
    private readonly SensorMonitor _monitor;
    private readonly PerfRuntime _perf;
    private readonly StressTester _stress;
    private readonly DispatcherTimer _timer;

    // Troca de pÃ¡gina: dados caros nÃ£o sÃ£o refeitos ao alternar rapidamente entre abas.
    private static readonly Dictionary<string, DateTime> _pageLoadedAt = new();
    private const double PageCacheSeconds = 15;
    // PÃ¡ginas abertas antes do hardware ficar pronto sÃ£o inicializadas assim que a coleta termina.
    private readonly HashSet<string> _pendingPageInit = new(StringComparer.OrdinalIgnoreCase);
    private bool _hardwareReady;
    // HistÃ³rico de navegaÃ§Ã£o: voltar e avanÃ§ar (botÃµes laterais do mouse ou setas na barra).
    private readonly List<string> _pageHistory = new();
    private int _historyIndex = -1;
    private bool _restoringHistory;
    // DiagnÃ³stico de sensores consulta registry + identidade do usuÃ¡rio: no mÃ¡ximo a cada 10 s.
    private DateTime _cpuSensorCheckedAt = DateTime.MinValue;

    // Placa de vÃ­deo
    private List<GpuInfo> _gpus { get => _perf.Gpus; set => _perf.Gpus = value; }


    // Jogos (a pÃ¡gina mantÃ©m os dados de FPS; a janela reusa nome/Ã­ndices do hardware)
    private readonly AppSettings _settings = AppSettings.Load();
    private string _cpuName { get => _perf.CpuName; set => _perf.CpuName = value; }
    private string _gpuName { get => _perf.GpuName; set => _perf.GpuName = value; }
    private double _cpuIdx { get => _perf.CpuIdx; set => _perf.CpuIdx = value; }
    private double _gpuIdx { get => _perf.GpuIdx; set => _perf.GpuIdx = value; }

    // Gargalo + overlay
    private readonly FrameMonitor _frames;
    private const int HotkeyId = 0x5245; // "RE"

    // PURGEX BENCH
    private readonly BenchRenderer _bench;
    private CancellationTokenSource? _benchCts { get => _perf.BenchCts; set => _perf.BenchCts = value; }

    // PURGEX OTIMIZA / LIMPEZA
    // As listas ficam na janela: dashboard e "Restaurar tudo" tambÃ©m as usam. Os controles recebem as mesmas instÃ¢ncias.
    // Uma Ãºnica leitura das definiÃ§Ãµes: antes eram trÃªs chamadas idÃªnticas no arranque.
    private static readonly List<Tweak> TweakDefinitions = WindowsTweaks.All();
    private readonly List<Tweak> _tweaks = TweakDefinitions.Where(t => t.Category == "Jogos").ToList(); // sÃ³ as definiÃ§Ãµes; o estado Ã© lido ao abrir a pÃ¡gina
    private readonly List<Tweak> _cleanTweaks = TweakDefinitions.Where(t => t.Category == "Limpeza").ToList();
    // Ajustes de sistema/desempenho (visualfx, serviÃ§os, recursos legados) ficam em OtimizaÃ§Ã£o, mas fora dos presets.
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

    /// <summary>Ajusta o tamanho inicial Ã  Ã¡rea Ãºtil do monitor e centraliza nela.</summary>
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

    public MainWindow(string? startPage = null, string? licenseNote = null, bool showFirstRunGuide = false)
    {
        _showFirstRunGuide = showFirstRunGuide;
        InitializeComponent();
        FitToWorkArea(); // 1320x840 nÃ£o cabe em notebook 1366x768: sem isto a barra ficava cortada
        App.Mark("ctor: XAML + paginas");
        BuildNavRail();
        ApplySidebarCollapsed(_settings.SidebarCollapsed, save: false);
        _hoverCollapseTimer.Tick += HoverCollapseTimer_Tick;
        ApplyContentFrame();
        ApplyAdvancedMode(_settings.AdvancedMode, save: false, discover: true);
        App.Mark("ctor: navegacao + gates");
        // PadrÃµes do build: sem-update.txt desativa; update-feed.txt aponta para outro repositÃ³rio.
        // A escolha feita pelo usuÃ¡rio na pÃ¡gina AtualizaÃ§Ãµes sempre vence esses padrÃµes.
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
        var asmVer = Assembly.GetExecutingAssembly().GetName().Version;
        SideVersion.Text = "v" + (asmVer is null ? "0.0.0" : $"{asmVer.Major}.{asmVer.Minor}.{asmVer.Build}");
        LicenseStatusText.Text = licenseNote ?? "";
        ThemeManager.Apply(_settings.LightTheme);
        UpdateThemeButton();
        // Sensores primeiro: a navegaÃ§Ã£o inicial pode disparar LoadPageData, que usa _monitor.Rows.
        App.Mark("ctor: licenca/eula/theme");
        _monitor = new SensorMonitor();
        _frames = new FrameMonitor();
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
            ApplyBeginnerPreset = () => PageOptimize.ApplyBeginnerPreset(),
            SetAdvancedMode = () => RequestAdvancedMode(),
        };
        App.Mark("ctor: servicos");
        PageSensors.Monitor = _monitor;
        PageSensors.Bind();
        PageGpu.Monitor = _monitor;
        PageDiag.Monitor = _monitor;
        PageEnergy.Monitor = _monitor;
        PageDisks.Monitor = _monitor;
        PageNet.OtherTestRunning = () => AnyBenchRunning || TestRunning;
        PageApps.Settings = _settings;
        PageStartup.Settings = _settings;
        PageStartup.RequireAdmin = RequireAdmin;
        PageMakerPorts.Settings = _settings;
        PageMakerPorts.RequireAdmin = RequireAdmin;
        PageMakerDrv.Settings = _settings;
        PageMakerDrv.RequireAdmin = RequireAdmin;
        PageOptimize.Settings = _settings;
        PageOptimize.GameTweaks = _tweaks;
        PageOptimize.SystemTweaks = _systemTweaks;
        PageOptimize.PrivacyTweaks = _cleanTweaks;
        PageOptimize.AddEvent = AddEvent;
        PageOptimize.RefreshChangeHistory = PageUpdate.RefreshChangeHistory;
        PageOptimize.RestoreTweaks = all => { RestoreAllTweaksCore(all, "Restaurar originais", showMessages: true); };

        PageClean.Settings = _settings;
        PageClean.AddEvent = AddEvent;
        PageClean.WorkloadReason = () => IsPerformanceWorkloadRunning(out string reason) ? reason : null;
        PageRepair.AddEvent = AddEvent;
        PageDriver.OpenRepairDevices = () =>
        {
            PageRepair.SetCategoryFilter(CoreLogic.RepairDevicesCategory);
            NavigateToPage("PageRepair");
        };
        PageSystem.RefreshDrives = RefreshDrives;
        PageSystem.ReportButton.Click += BtnReport_Click;
        PageSystem.Status = "Lendo informaÃ§Ãµes do sistemaâ€¦";
        PageInteg.Monitor = _monitor;

        PageDash.Runtime = _perf;
        PageBottleneck.Runtime = _perf;
        PageOverlay.Runtime = _perf;
        PageBench.Runtime = _perf;
        PageStress.Runtime = _perf;
        PageOc.Runtime = _perf;

        PageLauncher.Settings = _settings;
        App.Mark("ctor: injecoes");

        PageUpdate.Settings = _settings;
        PageUpdate.Monitor = _monitor;
        PageUpdate.AddEvent = AddEvent;
        PageUpdate.Toast = (title, msg, icon) => Toast(title, msg, icon);
        PageUpdate.IsRestoringAll = () => _restoringAll;
        PageUpdate.SetSidebarStatus = msg =>
        {
            UpdateStatus.Text = msg;
            SupportReportContext.LastResult = msg ?? "";
        };
        PageUpdate.SetUpdateDots = v => { UpdateDot.Visibility = v; UpdateNavDot.Visibility = v; };
        PageUpdate.RestoreAllChanges = () => RestoreAllChangesAsync();
        PageUpdate.RefreshUpdatePage();
        PageSensors.Status = "Detectando o hardwareâ€¦";

        string page = string.IsNullOrWhiteSpace(startPage) ? "PageDash" : startPage;
        if (page == "PageDash")
        {
            ShowPage(page);
            SetCurrentPage(page);
            SyncRailSelection(page);
        }
        else if (CoreLogic.NavNameForPage(page) is string navName && FindName(navName) is RadioButton nav)
        {
            // Marcar o RadioButton dispara Nav_Checked: visibilidade, tÃ­tulo, grupo da sidebar e dados da pÃ¡gina.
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
        if (page == "PageDash") TitlePage.Text = "VisÃ£o geral";
        RecordPageVisit(page);
        // UpdateDashboard() completo antes de Show() fazia Event Log, registry e SetupDi de forma sÃ­ncrona.
        // Os dados chegam em LoadHardwareAsync e o timer atualiza a tela com calma depois de aberta.

        // A janela aparece jÃ¡; as coletas pesadas (WMI, sensores, GPU) rodam em paralelo fora da thread da janela.
        Loaded += async (_, _) =>
        {
            await LoadHardwareAsync();
            if (AppSettings.LoadIssue.Length > 0)
                Toast("ConfiguraÃ§Ã£o recuperada",
                      "settings.json estava corrompido e foi separado em settings.json.invalid.*. " +
                      "O app comeÃ§ou com valores padrÃ£o; nada foi enviado para fora.", "î¢¹");
            if (CoreLogic.ShouldCheckForUpdates(_settings.AutoCheckUpdates, _settings.UpdateFeedUrl,
                                                _settings.LastUpdateCheckUtc, _settings.UpdateCheckIntervalHours,
                                                DateTime.UtcNow))
                _ = PageUpdate.CheckForUpdatesAsync(false);
            ShowFirstRunGuideOnce();
        };

        // A limpeza automÃ¡tica de memÃ³ria pertence Ã  pÃ¡gina Limpeza, mas o timer deve iniciar no arranque.
        PageClean.RestoreAutoCleanSettings();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) =>
        {
            // Durante a cena de GPU as leituras de sensores (NVML/driver) ficam pausadas: cada consulta trava o driver
            // por um instante e aparecia como engasgo no 1% low do benchmark.
            if (_gpuBenchActive) return;
            _monitor.Refresh();
            PageSensors.UpdateStatus();
            PageStress.UpdateSidebar();
            if (PageStress.IsVisible || TestRunning || _gpuBurnOn) PageStress.UpdatePanel();
            UpdateGpuLive();
            UpdateCpuSensorWarning();
            CollectDashSample();
            if (PageBottleneck.IsVisible || PageBottleneck.SessionActive) PageBottleneck.Update();
            if (PageBench.IsVisible) PageBench.UpdateLive();
            if (PageOptimize.IsVisible) PageOptimize.UpdateRamStatus();
        };
        _timer.Start();
        App.Mark("ctor: timer + auto-clean");

        StateChanged += (_, _) =>
        {
            bool max = WindowState == WindowState.Maximized;
            Root.Margin = new Thickness(0); // MaximizeHook limita a janela Ã  Ã¡rea Ãºtil: nÃ£o hÃ¡ mais sobra de 7 px
            BtnMax.Content = max ? "î¤£" : "î¤¢";
        };
        Closed += (_, _) =>
        {
            _timer.Stop(); PageClean.Shutdown();
            PageRepair.Shutdown();
            PageOverlay.Shutdown(); PageStress.Shutdown();
            PageBench.Shutdown(); PageOc.Shutdown();
            _toast?.Close();
            _frames.Dispose();
            UnregisterHotKey(new System.Windows.Interop.WindowInteropHelper(this).Handle, HotkeyId);
            PageInteg.Shutdown();
            PageLauncher.Shutdown();
            PageNet.Cancel();
            PageGames.CancelFetch();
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
                PageSystem.SetCategories(info, 0);
                PageSystem.Status = $"{Environment.MachineName} Â· {info.Count} categorias";
            }
            catch (Exception ex) { PageSystem.Status = $"NÃ£o foi possÃ­vel ler as informaÃ§Ãµes do sistema: {ex.Message}"; }
        }

        async Task LoadSensors()
        {
            try { await _monitor.OpenAsync(); }
            catch (Exception ex) { PageSensors.Status = $"Sensores indisponÃ­veis: {ex.Message}"; return; }
            App.Mark($"hw: sensores (LHM {_monitor.OpenMs} ms)");
            _monitor.Refresh();
            UpdateCpuSensorWarning();
            PageSensors.AddCategoryChips();
            UpdateDashboard();
        }

        async Task LoadGpu()
        {
            try { _gpus = await Task.Run(GpuInfoCollector.Collect); }
            catch { _gpus = new(); }
            App.Mark("hw: gpu (DXGI/NVML/WMI)");
            PageGpu.SetGpus(_gpus);

            // Dependem do nome da GPU/CPU. Gargalo/OC nÃ£o sÃ£o abertos aqui: ETW e NVML
            // sÃ³ valem o custo quando o usuÃ¡rio entra nessas pÃ¡ginas (EnsurePageReady).
            InitGames();
            PageOverlay.Init();
            UpdateDashboard();
        }

        await Task.WhenAll(LoadInfo(), LoadSensors(), LoadGpu());
        App.Mark("hw: pronto");
        _hardwareReady = true;
        foreach (string page in _pendingPageInit.ToArray()) EnsurePageReady(page);
        _pendingPageInit.Clear();
        // Se o diagnÃ³stico foi a pÃ¡gina inicial, repetir com os sensores jÃ¡ abertos.
        if (_currentPage == "PageDiag") PageDiag.Reload();
        // MemÃ³ria/discos/rede/controladores entram depois: o dashboard jÃ¡ estÃ¡ pronto e a leitura
        // nÃ£o compete com WMI/NVML da abertura. A grade de sensores Ã© atualizada ao terminar.
        _ = LoadExtendedSensorsAsync();
    }

    private async Task LoadExtendedSensorsAsync()
    {
        try { await _monitor.OpenExtendedAsync(); }
        catch { return; } // sensores opcionais nÃ£o podem derrubar a janela
        App.Mark($"hw: sensores estendidos ({_monitor.ExtendedOpenMs} ms)");
        _monitor.Refresh();
        PageSensors.AddMissingCategoryChips();
        PageSensors.UpdateStatus();
        // O diagnÃ³stico lista as fontes: se estiver aberto, reflete tambÃ©m o grupo que chegou depois.
        if (_currentPage == "PageDiag") PageDiag.Reload();
    }

    // ---------------- Sensores da CPU (PawnIO) ----------------

    /// <summary>Mostra o aviso no menu quando temperatura/consumo da CPU nÃ£o respondem, com o motivo provÃ¡vel.</summary>
    private void UpdateCpuSensorWarning(bool force = false)
    {
        if (!_monitor.IsOpen) return; // ainda detectando: nÃ£o acusar falta de sensor antes da hora
        if (!force && (DateTime.Now - _cpuSensorCheckedAt).TotalSeconds < 10) return;
        _cpuSensorCheckedAt = DateTime.Now;
        var p = _monitor.DiagnoseCpuSensors();
        CpuSensorWarn.Visibility = p == SensorMonitor.CpuSensorProblem.None ? Visibility.Collapsed : Visibility.Visible;
        CpuSensorWarnText.Text = p switch
        {
            SensorMonitor.CpuSensorProblem.NotElevated => "Sem permissÃ£o de administrador.",
            SensorMonitor.CpuSensorProblem.PawnIOMissing => "Falta o driver PawnIO.",
            SensorMonitor.CpuSensorProblem.ReadFailed => "O driver nÃ£o respondeu.",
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

        // winget vem com o Windows 11 e com o Windows 10 atualizado (App Installer).
        string winget = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                               @"Microsoft\WindowsApps\winget.exe");
        if (!System.IO.File.Exists(winget))
        {
            ThemedDialog.Show(why + "\n\nO instalador de pacotes do Windows (winget) nÃ£o foi encontrado neste PC. " +
                            "Atualize o \"Instalador de Aplicativo\" pela Microsoft Store e use o botÃ£o de novo, " +
                            "ou instale o PawnIO (autor: namazso) manualmente.",
                            "PURGEX", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var r = ThemedDialog.Show(why + "\n\nInstalar o PawnIO agora? Vai abrir uma janela com o instalador do Windows (winget). " +
                                "Quando terminar, feche o PURGEX e abra de novo.",
                                "PURGEX", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
            "/k winget install --id namazso.PawnIO -e --accept-package-agreements --accept-source-agreements" +
            " && echo. && echo Pronto! Feche esta janela e reabra o PURGEX.")
        { UseShellExecute = true });
    }

    // ---------------- Janela / navegaÃ§Ã£o ----------------

    /// <summary>
    /// Enquadramento: em vez de esticar as linhas, o conteÃºdo fica centralizado numa largura
    /// confortÃ¡vel. PreferÃªncia local; nÃ£o mexe em gates, ajustes nem backup do Windows.
    /// </summary>
    private void ApplyContentFrame()
    {
        if (ContentFrame == null || BtnFrame == null) return;
        bool framed = _settings.FramedContent;
        ContentFrame.MaxWidth = framed ? 1480 : 1600;
        BtnFrame.SetResourceReference(Control.ForegroundProperty, framed ? "Accent" : "Muted");
        BtnFrame.Opacity = framed ? 1 : 0.6;
        BtnFrame.ToolTip = framed ? "ConteÃºdo enquadrado: clicar para ampliar" : "Enquadrar conteÃºdo";
    }

    private void BtnFrame_Click(object sender, RoutedEventArgs e)
    {
        _settings.FramedContent = !_settings.FramedContent;
        _settings.Save();
        ApplyContentFrame();
    }

    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Max_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (PageSystem == null) return; // disparado durante InitializeComponent
        var item = (FrameworkElement)sender;
        string page = (string)item.Tag;
        ShowPage(page);

        // Abre a categoria da pÃ¡gina (ex.: quando o painel pula direto para o Benchmark)
        // e mostra "CATEGORIA Â· pÃ¡gina" na barra de tÃ­tulo.
        // Ignora icones e o pontinho de atualizacao (texto de 1 caractere): o titulo e o ultimo rotulo legivel.
        string name = item is ContentControl { Content: Panel panel }
            ? panel.Children.OfType<TextBlock>().LastOrDefault(t =>
                t.Visibility == Visibility.Visible && !string.IsNullOrWhiteSpace(t.Text) && t.Text.Length > 1)?.Text ?? "" : "";
        if (item.Parent is FrameworkElement { Name: var items } && items.EndsWith("Items")
            && FindName(items[..^5]) is System.Windows.Controls.Primitives.ToggleButton group)
        {
            group.IsChecked = true;
            name = $"{group.Content} Â· {name}";
        }
        TitlePage.Text = name;

        // Algumas pÃ¡ginas carregam dados sÃ³ quando abertas.
        LoadPageData(page);

        // O menu se recolhe assim que uma aÃ§Ã£o da esquerda Ã© escolhida.
        SetCurrentPage(page);
        SyncRailSelection(page);
        CancelSidebarHover();
        RecordPageVisit(page);
        ApplySidebarCollapsed(true);
    }

    /// <summary>
    /// ETW/NVML/bitmap sÃ³ sÃ£o criados quando a pÃ¡gina abre. Se o hardware ainda estÃ¡ sendo lido,
    /// o pedido fica pendente e Ã© atendido no fim de LoadHardwareAsync.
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

    /// <summary>Carrega os dados de uma pÃ¡gina ao abrir (tambÃ©m usado pelo --page= nos testes de UI).</summary>
    private void LoadPageData(string page)
    {
        // WMI, registry, SetupDi e Event Log nÃ£o precisam ser refeitos a cada clique nas mesmas abas.
        // BotÃµes explÃ­citos de "Atualizar" chamam seus prÃ³prios mÃ©todos e ignoram este cache.
        if (_pageLoadedAt.TryGetValue(page, out DateTime loadedAt)
            && (DateTime.Now - loadedAt).TotalSeconds < PageCacheSeconds) return;
        _pageLoadedAt[page] = DateTime.Now;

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
        // Itens criados por DataTemplates (drivers seriais, limpeza) sÃ³ entram na Ã¡rvore quando a pÃ¡gina abre.
        ApplyAdvancedMode(_settings.AdvancedMode, save: false);
    }

    private void ShowPage(string name)
    {
        foreach (var p in new FrameworkElement[] { PageDash, PageSystem, PageSensors, PageDiag, PageRepair, PageGpu, PageGames, PageBottleneck, PageOverlay, PageBench, PageOptimize, PageClean, PageOc, PageInteg, PageLauncher, PageDriver, PageStartup, PageApps, PageMakerPorts, PageMakerDrv, PageDisks, PageEnergy, PageNet, PageStress, PageUpdate })
        {
            // Atribuir Visibility invalida layout mesmo quando o valor Ã© o mesmo.
            Visibility desired = p.Name == name ? Visibility.Visible : Visibility.Collapsed;
            if (p.Visibility != desired) p.Visibility = desired;
        }
    }

    /// <summary>NavegaÃ§Ã£o usada pela VisÃ£o geral: marca o item da sidebar ou abre direto quando nÃ£o hÃ¡ item.</summary>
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

    // ---------------- Atalhos globais: Ctrl+F abre o filtro; Alt+setas navega o histÃ³rico ----------------

    /// <summary>Ctrl+F abre OtimizaÃ§Ã£o no filtro; Alt+â†/Alt+â†’ repetem os botÃµes de histÃ³rico.</summary>
    private void Root_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Alt+setas chegam como Key.System: a tecla real estÃ¡ em SystemKey.
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            if (key == Key.Left && BtnBack.IsEnabled) { GoBack(); e.Handled = true; return; }
            if (key == Key.Right && BtnForward.IsEnabled) { GoForward(); e.Handled = true; return; }
        }
        if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control) return;
        e.Handled = true;
        if (_currentPage != "PageOptimize") NavigateToPage("PageOptimize");
        PageOptimize.FocusTweakSearch();
    }

    // ---------------- HistÃ³rico: botÃµes laterais do mouse e setas da barra ----------------

    private void BtnBack_Click(object sender, RoutedEventArgs e) => GoBack();
    private void BtnForward_Click(object sender, RoutedEventArgs e) => GoForward();

    /// <summary>XButton1/2 existem em qualquer controle: captura no tÃºnel antes dos filtros da pÃ¡gina.</summary>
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
        // Marcar o botÃ£o da sidebar reaproveita Nav_Checked: tÃ­tulo, grupo, dados e recolhimento.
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

    private async void RefreshDrives()
    {
        _drives = await Task.Run(DriveMap.Read);
        PageSystem.SetDrives(_drives);
        long total = _drives.Sum(d => d.Total), free = _drives.Sum(d => d.Free);
        PageSystem.SetDrivesSummary($"{_drives.Count} unidades Â· {DriveCard.Fmt(free)} livres de {DriveCard.Fmt(total)}");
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
            // Chega vÃ¡rias vezes seguidas por dispositivo: espera assentar e compara com a lista anterior.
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
                Toast(d.Removable ? "Pendrive conectado" : "Unidade conectada",
                      $"{d.Title} Â· {DriveCard.Fmt(d.Free)} livres de {DriveCard.Fmt(d.Total)}" + (d.Disk.Length > 0 ? $"\n{d.Disk}" : ""), "î¢Ž");
            else if (!arrived)
            {
                var old = before.FirstOrDefault(d => d.Letter.Equals(l, StringComparison.OrdinalIgnoreCase));
                Toast("Unidade removida", old != null ? $"{old.Title} pode ser desconectada." : $"{l} removida.", "î¢Ž");
            }
        }
        _drives = now;

        // Discos fÃ­sicos (lista abaixo dos cartÃµes) tambÃ©m mudam com pendrive/HD externo.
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
        if (PageMakerDrv.IsVisible) PageMakerDrv.RefreshDevices(); // placa plugada/removida: atualiza o diagnÃ³stico

        // Pendrives jÃ¡ geram aviso de unidade: nÃ£o repete com o nome genÃ©rico "armazenamento em massa".
        bool volumeJustNow = (DateTime.Now - _lastVolumeEvent).TotalSeconds < 4;
        static bool Storage(UsbDevice d) => d.Name.Contains("Mass Storage", StringComparison.OrdinalIgnoreCase) ||
                                            d.Name.Contains("Armazenamento", StringComparison.OrdinalIgnoreCase);
        // Um dispositivo composto (ex.: Arduino Leonardo) gera vÃ¡rios registros: anuncia o mais descritivo.
        static UsbDevice? Best(List<UsbDevice> l) =>
            l.FirstOrDefault(d => d.Port != null) ?? l.FirstOrDefault(d => d.Maker != null) ??
            l.FirstOrDefault(d => !d.Name.Contains("Composite", StringComparison.OrdinalIgnoreCase) &&
                                  !d.Name.Contains("Hub", StringComparison.OrdinalIgnoreCase)) ?? l.FirstOrDefault();

        added = added.Where(d => !Storage(d)).ToList();
        removed = removed.Where(d => !Storage(d)).ToList();
        if (!volumeJustNow && Best(added) is { } a)
            Toast("Dispositivo USB conectado", a.Name + (a.Maker != null && !a.Name.Contains(a.Maker) ? $" Â· {a.Maker}" : ""), "î¢Ž");
        else if (!volumeJustNow && Best(removed) is { } r)
            Toast("Dispositivo USB desconectado", r.Name, "î¢Ž");
    }

    // ---------------- Placa de vÃ­deo ----------------

    private void UpdateGpuLive()
    {
        // Barra lateral: GPU principal (dedicada = primeira da lista).
        if (_gpus.Count > 0)
        {
            var load = _monitor.Rows.FirstOrDefault(r => r.Hardware == _gpus[0].Name && r.Type == SensorType.Load
                                                          && r.Name == "GPU Core");
            SideGpuTemp.Text = MainGpuTemp() is float t ? $"{t:0.#} Â°C" : "â€”";
            SideGpuLoad.Text = load?.RawValue is float l ? $"{l:0} %" : "â€”";
        }
        PageGpu.UpdateLive();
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

    /// <summary>Nunca mexe na memÃ³ria enquanto algo intenso estÃ¡ rodando (jogo, benchmark ou stress test).</summary>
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

    /// <summary>Procura qualquer janela visÃ­vel que ocupe o monitor onde estÃ¡, nÃ£o sÃ³ a que estÃ¡ em primeiro plano.</summary>
    private static bool FullscreenWindowIsActive()
    {
        try
        {
            bool found = false;
            EnumWindows((hwnd, _) =>
            {
                if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return true; // ignora ocultas/minimizadas
                GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == Environment.ProcessId) return true; // a prÃ³pria janela do PURGEX/overlay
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
        ThemedDialog.Show("Esta aÃ§Ã£o precisa do PURGEX aberto como administrador.", "PURGEX",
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
        // Ctrl + Shift + O, sem repetiÃ§Ã£o ao segurar
        RegisterHotKey(hwnd, HotkeyId, 0x0002 | 0x0004 | 0x4000, 0x4F);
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
    /// nas laterais) cobre parte dela. Aqui a Ã¡rea mÃ¡xima passa a ser a Ã¡rea Ãºtil do monitor onde a janela estÃ¡.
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
        if (msg == 0x0312 && wParam.ToInt32() == HotkeyId) // WM_HOTKEY
        {
            PageOverlay.Toggle();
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

    // ---------------- Sensores ----------------

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);
}
