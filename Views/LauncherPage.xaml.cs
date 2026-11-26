using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PurgeX;

/// <summary>Aba PURGEX JOGOS: lista os jogos instalados, guarda um perfil por jogo e inicia aplicando o perfil.</summary>
public partial class LauncherPage : UserControl
{
    public LauncherPage() => InitializeComponent();

    /// <summary>ConfiguraÃ§Ãµes compartilhadas com a janela (perfis por jogo e jogos adicionados Ã  mÃ£o).</summary>
    public AppSettings Settings { get; set; } = null!;

    /// <summary>Grava o perfil pendente e cancela o acompanhamento do jogo ao fechar a janela.</summary>
    public void Shutdown()
    {
        FlushProfileSave();
        _launchCts?.Cancel();
    }

    private const int ProfileSaveDelayMs = 400;
    private DispatcherTimer? _profileSaveTimer;
    private bool _profileSavePending;

    private List<LibGame> _libGames = new();
    private LibGame? _lg;
    private GameProfile? _lp;
    private bool _lLoading, _launcherInited;
    private CancellationTokenSource? _launchCts;
    private readonly Dictionary<string, string?> _exeGuess = new();

    private static readonly (string Label, string Token, string? Hint)[] ExtraPresets =
    {
        ("Pular intro (-novid)", "-novid", null), ("Prioridade alta (-high)", "-high", null), ("Sem limite de FPS (+fps_max 0)", "+fps_max 0", null),
        ("Sem joystick (-nojoy)", "-nojoy", null), ("Abrir console (-console)", "-console", null),
        ("Programas de terceiros (-allow_third_party_software)", "-allow_third_party_software",
         "CS2: libera programas que o modo confiÃ¡vel bloqueia, como a captura de jogo do OBS, ReShade e alguns overlays.\n" +
         "AtenÃ§Ã£o: a Valve diz que usar esta opÃ§Ã£o pode reduzir o seu Fator de ConfianÃ§a (Trust Factor) no matchmaking."),
    };

    public void Init()
    {
        if (_launcherInited) return;
        _launcherInited = true;
        foreach (var (label, token, hint) in ExtraPresets)
        {
            var b = new Button
            {
                Content = label, Tag = token, Style = (Style)FindResource("OutlineButton"),
                Padding = new Thickness(10, 4, 10, 4), FontSize = 11, Margin = new Thickness(0, 0, 6, 6),
                ToolTip = hint,
            };
            b.Click += (_, _) =>
            {
                string t = (string)b.Tag;
                if (!LExtra.Text.Contains(t, StringComparison.OrdinalIgnoreCase))
                    LExtra.Text = (LExtra.Text.Trim() + " " + t).Trim();
            };
            LExtraPresets.Children.Add(b);
        }
        _ = ScanGamesAsync();
    }

    // ---------------- Lista ----------------

    private async Task ScanGamesAsync()
    {
        BtnScanGames.IsEnabled = false;
        LGameCount.Text = "Procurando seus jogosâ€¦";
        try
        {
            var custom = Settings.CustomGames.ToList();
            _libGames = await Task.Run(() => GameLibrary.Scan(custom));
            ApplyGameFilter();
            var byStore = _libGames.GroupBy(g => g.Store).Select(x => $"{x.Key} {x.Count()}");
            LGameCount.Text = _libGames.Count == 0
                ? "Nenhum jogo encontrado. Use + ADICIONAR .EXE para incluir um Ã  mÃ£o."
                : $"{_libGames.Count} jogos Â· {string.Join(" Â· ", byStore)}";
        }
        catch (Exception ex) { LGameCount.Text = "Falhou: " + ex.Message; }
        finally { BtnScanGames.IsEnabled = true; }
    }

    private void ApplyGameFilter()
    {
        string q = LGameSearch.Text.Trim();
        string? keep = _lg?.Key;
        var list = _libGames.Where(g => q.Length == 0 || g.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList();
        LGameList.ItemsSource = list;
        if (keep != null) LGameList.SelectedItem = list.FirstOrDefault(g => g.Key == keep);
    }

    private void LGameSearch_Changed(object sender, TextChangedEventArgs e)
    {
        if (LGameList == null) return;
        ApplyGameFilter();
    }

    private async void BtnScanGames_Click(object sender, RoutedEventArgs e) => await ScanGamesAsync();

    private async void BtnAddExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Programas (*.exe)|*.exe", Title = "Escolha o .exe do jogo" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        if (!Settings.CustomGames.Any(c => c.Exe.Equals(dlg.FileName, StringComparison.OrdinalIgnoreCase)))
        {
            Settings.CustomGames.Add(new CustomGame { Name = Path.GetFileNameWithoutExtension(dlg.FileName), Exe = dlg.FileName });
            Settings.Save();
        }
        await ScanGamesAsync();
        LGameList.SelectedItem = (LGameList.ItemsSource as IEnumerable<LibGame>)?.FirstOrDefault(g => g.Store == "Manual" && g.Id == dlg.FileName);
    }

    // ---------------- Perfil ----------------

    private static void SetChip(Panel panel, string tag)
    {
        var chips = panel.Children.OfType<RadioButton>().ToList();
        var hit = chips.FirstOrDefault(c => (string)c.Tag == tag) ?? chips.FirstOrDefault();
        if (hit != null) hit.IsChecked = true;
    }

    private async void LGameList_Changed(object sender, SelectionChangedEventArgs e)
    {
        _lg = LGameList.SelectedItem as LibGame;
        if (_lg == null) { LDetail.Visibility = Visibility.Collapsed; LEmpty.Visibility = Visibility.Visible; _lp = null; return; }
        LDetail.Visibility = Visibility.Visible;
        LEmpty.Visibility = Visibility.Collapsed;

        var g = _lg;
        if (!Settings.GameProfiles.TryGetValue(g.Key, out var p)) { p = new GameProfile(); Settings.GameProfiles[g.Key] = p; }
        _lLoading = true;
        _lp = p;
        LTitle.Text = g.Name;
        LSub.Text = $"{g.Store} Â· {g.InstallDir}";
        SetChip(LPriorityPanel, p.Priority);
        LChkPlan.IsChecked = p.HighPerfPlan;
        LChkGpu.IsChecked = p.GpuHigh;
        LChkFso.IsChecked = p.DisableFso;
        SetChip(LModePanel, p.WinMode);
        SetChip(LResPanel, p.Res);
        SetChip(LHzPanel, p.Hz.ToString());
        SetChip(LStylePanel, p.Style);
        LExtra.Text = p.Extra;
        LHelpers.ItemsSource = null;
        LHelpers.ItemsSource = p.Helpers;
        LSteamBox.Visibility = g.IsSteam ? Visibility.Visible : Visibility.Collapsed;
        LSteamNow.Text = g.IsSteam ? "OpÃ§Ãµes atuais na Steam: " + (SteamInfo.GetLaunchOptions(g.Id) is { Length: > 0 } cur ? cur : "(nenhuma)") : "";
        LGfxNote.Text = g.IsSteam
            ? "Os argumentos sÃ³ passam a valer na Steam depois de APLICAR NAS OPÃ‡Ã•ES DA STEAM (a Steam Ã© fechada nessa hora). Depois, o JOGAR abre pela Steam normalmente."
            : g.LaunchUri != null
                ? "Esta loja abre o jogo por um atalho que nÃ£o aceita argumentos: use as opÃ§Ãµes de inicializaÃ§Ã£o da prÃ³pria loja. Desempenho e programas auxiliares funcionam normalmente."
                : "Os argumentos sÃ£o enviados direto ao .exe quando vocÃª clica em JOGAR.";
        LStatus.Text = "";
        _lLoading = false;
        UpdateLauncherPreview();
        await ShowExeAsync(g, p);
    }

    private async Task ShowExeAsync(LibGame g, GameProfile p)
    {
        string? exe = p.ExePath ?? g.ExePath;
        if (exe == null)
        {
            LExeText.Text = "Procurando o executÃ¡velâ€¦";
            if (!_exeGuess.TryGetValue(g.Key, out exe))
            {
                string dir = g.InstallDir, name = g.Name;
                exe = await Task.Run(() => GameLauncher.FindMainExe(dir, name));
                _exeGuess[g.Key] = exe;
            }
            if (_lg != g) return; // o usuÃ¡rio jÃ¡ trocou de jogo
            LExeText.Text = exe != null ? $"ExecutÃ¡vel (detectado, confirme): {exe}" : "ExecutÃ¡vel nÃ£o identificado. Ele Ã© descoberto ao jogar, ou escolha manualmente.";
        }
        else LExeText.Text = "ExecutÃ¡vel: " + exe;
    }

    private void SaveProfileFromControls()
    {
        if (_lLoading || _lp == null || LPreview == null) return;
        _lp.Priority = CheckedTag(LPriorityPanel) ?? "normal";
        _lp.HighPerfPlan = LChkPlan.IsChecked == true;
        _lp.GpuHigh = LChkGpu.IsChecked == true;
        _lp.DisableFso = LChkFso.IsChecked == true;
        _lp.WinMode = CheckedTag(LModePanel) ?? "default";
        _lp.Res = CheckedTag(LResPanel) ?? "default";
        _lp.Hz = int.TryParse(CheckedTag(LHzPanel), out int hz) ? hz : 0;
        _lp.Style = CheckedTag(LStylePanel) ?? "source";
        _lp.Extra = LExtra.Text.Trim();
        QueueProfileSave(); // digitar argumentos nÃ£o pode regravar settings.json a cada tecla
        UpdateLauncherPreview();
    }

    /// <summary>Agrupa alteraÃ§Ãµes do perfil numa Ãºnica gravaÃ§Ã£o, 400 ms apÃ³s a Ãºltima tecla.</summary>
    private void QueueProfileSave()
    {
        _profileSavePending = true;
        _profileSaveTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(ProfileSaveDelayMs),
            DispatcherPriority.Background, (_, _) => FlushProfileSave(), Dispatcher);
        _profileSaveTimer.Stop();
        _profileSaveTimer.Start();
    }

    private void FlushProfileSave()
    {
        _profileSaveTimer?.Stop();
        if (!_profileSavePending) return;
        _profileSavePending = false;
        try { Settings.Save(); } catch { }
    }

    private void LProfile_Changed(object sender, RoutedEventArgs e) => SaveProfileFromControls();
    private void LExtra_Changed(object sender, TextChangedEventArgs e) => SaveProfileFromControls();

    private void UpdateLauncherPreview()
    {
        if (_lp == null || LPreview == null) return;
        string a = GameLauncher.BuildArgs(_lp);
        LPreview.Text = a.Length > 0 ? a : "(nenhum argumento)";
    }

    private void BtnRecommended_Click(object sender, RoutedEventArgs e)
    {
        if (_lp == null) return;
        _lLoading = true;
        SetChip(LPriorityPanel, "high");
        LChkPlan.IsChecked = true;
        LChkGpu.IsChecked = true;
        LChkFso.IsChecked = true;
        _lLoading = false;
        SaveProfileFromControls();
        LStatus.Text = "Perfil para mais FPS ligado: prioridade alta, Alto desempenho, GPU dedicada e sem otimizaÃ§Ãµes de tela cheia.";
    }

    private async void BtnPickExe_Click(object sender, RoutedEventArgs e)
    {
        if (_lg == null || _lp == null) return;
        var dlg = new OpenFileDialog
        {
            Filter = "Programas (*.exe)|*.exe", Title = "Escolha o .exe do jogo",
            InitialDirectory = Directory.Exists(_lg.InstallDir) ? _lg.InstallDir : "",
        };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        _lp.ExePath = dlg.FileName;
        try { Settings.Save(); } catch { }
        await ShowExeAsync(_lg, _lp);
    }

    // ---------------- Programas auxiliares ----------------

    private void BtnAddHelper_Click(object sender, RoutedEventArgs e)
    {
        if (_lp == null) return;
        var dlg = new OpenFileDialog { Filter = "Programas e scripts|*.exe;*.bat;*.cmd;*.lnk", Title = "Programa para abrir junto com o jogo" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        _lp.Helpers.Add(new HelperProgram { Path = dlg.FileName, CloseWithGame = LHelperClose.IsChecked == true });
        try { Settings.Save(); } catch { }
        LHelpers.ItemsSource = null;
        LHelpers.ItemsSource = _lp.Helpers;
    }

    private void BtnRemoveHelper_Click(object sender, RoutedEventArgs e)
    {
        if (_lp == null || ((FrameworkElement)sender).Tag is not HelperProgram h) return;
        _lp.Helpers.Remove(h);
        try { Settings.Save(); } catch { }
        LHelpers.ItemsSource = null;
        LHelpers.ItemsSource = _lp.Helpers;
    }

    // ---------------- Steam: opÃ§Ãµes de inicializaÃ§Ã£o ----------------

    private async void BtnSteamApply_Click(object sender, RoutedEventArgs e)
    {
        var g = _lg;
        if (g == null || !g.IsSteam || _lp == null) return;
        string opts = GameLauncher.BuildArgs(_lp);
        BtnSteamApply.IsEnabled = false;
        try
        {
            if (SteamInfo.IsRunning)
            {
                var ask = ThemedDialog.Show(Window.GetWindow(this),
                    "A Steam precisa ser fechada para gravar as opÃ§Ãµes de inicializaÃ§Ã£o (senÃ£o ela as sobrescreve ao sair).\n\n" +
                    "Fechar a Steam agora? Jogos abertos serÃ£o encerrados. Feito um backup do arquivo antes de alterar.",
                    "PURGEX JOGOS Â· Steam", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (ask != MessageBoxResult.Yes) return;
                LStatus.Text = "Fechando a Steamâ€¦";
                if (!await SteamInfo.ShutdownAsync()) { LStatus.Text = "A Steam nÃ£o fechou. Feche-a manualmente e tente de novo."; return; }
            }
            string? err = await Task.Run(() => SteamInfo.SetLaunchOptions(g.Id, opts));
            LStatus.Text = err ?? (opts.Length > 0 ? $"OpÃ§Ãµes gravadas na Steam: {opts}. Clique em JOGAR (a Steam abre sozinha)." : "OpÃ§Ãµes da Steam limpas para este jogo.");
            LSteamNow.Text = "OpÃ§Ãµes atuais na Steam: " + (SteamInfo.GetLaunchOptions(g.Id) is { Length: > 0 } cur ? cur : "(nenhuma)");
        }
        finally { BtnSteamApply.IsEnabled = true; }
    }

    // ---------------- Jogar ----------------

    private async void BtnPlay_Click(object sender, RoutedEventArgs e)
    {
        if (_launchCts != null) { _launchCts.Cancel(); return; }
        var g = _lg;
        var p = _lp;
        if (g == null || p == null) return;

        _launchCts = new CancellationTokenSource();
        BtnPlay.Content = "PARAR ACOMPANHAMENTO";
        try
        {
            await GameLauncher.RunAsync(g, p,
                t => Dispatcher.BeginInvoke(new Action(() => LStatus.Text = t)),
                exe => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!string.Equals(p.ExePath, exe, StringComparison.OrdinalIgnoreCase))
                    {
                        p.ExePath = exe;
                        try { Settings.Save(); } catch { }
                        if (_lg == g) LExeText.Text = "ExecutÃ¡vel: " + exe;
                    }
                })),
                _launchCts.Token);
        }
        finally
        {
            _launchCts?.Dispose();
            _launchCts = null;
            BtnPlay.Content = "JOGAR";
        }
    }

    private static string? CheckedTag(Panel panel)
        => panel.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string;
}
