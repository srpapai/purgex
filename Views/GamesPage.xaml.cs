using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace PurgeX;

/// <summary>
/// Página isolada de jogos: estimativa local de FPS e, com chave configurada, dados reais da HowManyFPS.
/// A janela fornece as GPUs detectadas e as configurações compartilhadas.
/// </summary>
public partial class GamesPage : UserControl
{
    private readonly HowManyFpsClient _fpsApi = new();
    private List<GameRow> _gameRows = new();
    private ListCollectionView? _gameView;
    private CancellationTokenSource? _gameFetch;
    private AppSettings? _settings;
    private string _cpuName = "", _gpuName = "";
    private double _cpuIdx = 80, _gpuIdx = 50;
    private GameRow? _selectedGame;

    public GamesPage() => InitializeComponent();

    /// <summary>Nomes e índices calculados a partir do hardware, compartilhados com gargalo, bench e overclock.</summary>
    public string CpuName => _cpuName;
    public string GpuName => _gpuName;
    public double CpuIdx => _cpuIdx;
    public double GpuIdx => _gpuIdx;

    /// <summary>Prepara a página depois que as GPUs foram coletadas.</summary>
    public void Init(IReadOnlyList<GpuInfo> gpus, AppSettings settings)
    {
        _settings = settings;
        try
        {
            using var s = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_Processor");
            foreach (System.Management.ManagementObject mo in s.Get()) { _cpuName = mo["Name"]?.ToString()?.Trim() ?? ""; break; }
        }
        catch { }
        _gpuName = gpus.Count > 0 ? gpus[0].Name : "";
        _gpuIdx = GameCatalog.GpuPerf(_gpuName) ?? 50;
        _cpuIdx = GameCatalog.CpuPerf(_cpuName) ?? 80;
        GamesSub.Text = $"FPS esperado no seu PC \u00B7 {GameCatalog.ShortGpuName(_gpuName)} \u00B7 {GameCatalog.ShortCpuName(_cpuName)}";

        _fpsApi.ApiKey = settings.HowManyFpsKey;
        if (_fpsApi.Configured) ApiKeyBox.Password = settings.HowManyFpsKey;

        _gameRows = GameCatalog.Games.Select(g => new GameRow(g)).ToList();
        var favs = _settings?.FavoriteGames ?? new System.Collections.Generic.List<string>();
        foreach (var r in _gameRows) r.IsFavorite = favs.Contains(r.Name, StringComparer.OrdinalIgnoreCase);
        _gameView = new ListCollectionView(_gameRows);
        GameList.ItemsSource = _gameView;
        RefreshGames();
        ApplyGameSort();
        UpdateNoGamesText();
        UpdateGamesSummary();
    }

    /// <summary>Cancela a consulta à API quando a janela fecha.</summary>
    public void CancelFetch() => _gameFetch?.Cancel();

    private void GameOption_Changed(object sender, RoutedEventArgs e)
    {
        if (_gameView != null) RefreshGames(); // também dispara durante InitializeComponent
    }

    private void GameCard_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not GameRow row) return;
        if (_selectedGame != null && _selectedGame != row) _selectedGame.IsSelected = false;
        _selectedGame = row;
        _selectedGame.IsSelected = true;
        ShowGameDetail();
    }

    private void BtnBackToGames_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedGame != null) _selectedGame.IsSelected = false;
        _selectedGame = null;
        GameListPanel.Visibility = Visibility.Visible;
        GameDetailPanel.Visibility = Visibility.Collapsed;
        GameSearch.Visibility = Visibility.Visible;
    }

    private void ShowGameDetail()
    {
        if (_selectedGame == null) return;
        GameListPanel.Visibility = Visibility.Collapsed;
        GameDetailPanel.Visibility = Visibility.Visible;
        GameSearch.Visibility = Visibility.Collapsed;
        DetailGameName.Text = _selectedGame.Name;
        DetailGameGenre.Text = _selectedGame.Genre;
        UpdateSuggestions();
        UpdateDetailStats();
        ApplyGameSort();
    }


    private void GameFilter_Changed(object sender, RoutedEventArgs e) => GameSearch_Changed(sender, null!);

    private void BtnFavGame_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not GameRow row) return;
        row.IsFavorite = !row.IsFavorite;
        if (_settings != null)
        {
            _settings.FavoriteGames ??= new System.Collections.Generic.List<string>();
            if (row.IsFavorite) { if (!_settings.FavoriteGames.Contains(row.Name, StringComparer.OrdinalIgnoreCase)) _settings.FavoriteGames.Add(row.Name); }
            else _settings.FavoriteGames.RemoveAll(n => string.Equals(n, row.Name, StringComparison.OrdinalIgnoreCase));
            _settings.Save();
        }
        ApplyGameSort();
        _gameView?.Refresh();
        e.Handled = true;
    }
    private void GameSearch_Changed(object sender, TextChangedEventArgs e)
    {
        if (_gameView == null) return;
        string q = GameSearch.Text.Trim();
        bool favOnly = ChkFavOnly?.IsChecked == true;
        _gameView.Filter = (q.Length == 0 && !favOnly) ? null : o =>
        {
            var r = (GameRow)o;
            if (favOnly && !r.IsFavorite) return false;
            if (q.Length > 0 && !r.Name.Contains(q, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        };
        UpdateNoGamesText();
        UpdateGamesSummary();
    }

    private void GameSort_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_gameView == null) return;
        ApplyGameSort();
    }

    private void FpsGoal_Changed(object sender, SelectionChangedEventArgs e)
    {
        UpdateFpsGoalStatus();
    }

    private void UpdateFpsGoalStatus()
    {
        if (FpsGoalStatus == null || FpsGoalCombo == null) return;
        if (_selectedGame == null) { FpsGoalStatus.Text = ""; return; }
        int goal = int.TryParse((FpsGoalCombo.SelectedItem as ComboBoxItem)?.Tag as string, out var g) ? g : 120;
        double fps = _selectedGame.Fps;
        if (fps <= 0) { FpsGoalStatus.Text = ""; return; }
        if (fps >= goal)
        {
            FpsGoalStatus.Text = $"Atinge {goal} FPS (estimado: {fps:0})";
            FpsGoalStatus.Foreground = (TryFindResource("Success") as System.Windows.Media.Brush) ?? System.Windows.Media.Brushes.LightGreen;
        }
        else
        {
            FpsGoalStatus.Text = $"Abaixo de {goal} FPS (estimado: {fps:0})";
            FpsGoalStatus.Foreground = (TryFindResource("Warn") as System.Windows.Media.Brush) ?? System.Windows.Media.Brushes.Orange;
        }
    }

    private void UpdateCompare()
    {
        if (CmpBaixo == null || _selectedGame == null) return;
        string res = CheckedTag(GameResPanel) ?? "1920x1080";
        string up = CheckedTag(GameUpscalePanel) ?? "Native";
        (string preset, System.Windows.Controls.TextBlock tb)[] items = {
            ("Baixo", CmpBaixo), ("Médio", CmpMedio), ("Alto", CmpAlto), ("Ultra", CmpUltra)
        };
        foreach (var (preset, tb) in items)
        {
            var est = GameCatalog.Estimate(_selectedGame.Game, _gpuIdx, _cpuIdx, res, preset, up);
            tb.Text = est.Avg > 0 ? $"{est.Avg:0}" : "?";
        }
    }

    private void ApplyGameSort()
    {
        if (_gameView == null) return;
        string tag = (GameSortCombo?.SelectedItem as ComboBoxItem)?.Tag as string ?? "fps";
        _gameView.SortDescriptions.Clear();
        if (tag == "name")
            _gameView.SortDescriptions.Add(new SortDescription(nameof(GameRow.Name), ListSortDirection.Ascending));
        else
        {
            _gameView.SortDescriptions.Add(new SortDescription(nameof(GameRow.Fps), ListSortDirection.Descending));
            _gameView.SortDescriptions.Add(new SortDescription(nameof(GameRow.Name), ListSortDirection.Ascending));
        }
        _gameView.Refresh();
    }

    private void BtnClearGameSearch_Click(object sender, RoutedEventArgs e)
    {
        GameSearch.Clear(); // dispara GameSearch_Changed, que atualiza filtro e resumo
    }

    private void UpdateNoGamesText()
    {
        if (NoGamesPanel == null) return;
        int visible = _gameView?.Cast<object>().Count() ?? _gameRows.Count;
        NoGamesPanel.Visibility = visible == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateGamesSummary()
    {
        if (GamesSummary == null) return;
        int visible = _gameView?.Cast<object>().Count() ?? _gameRows.Count;
        int total = _gameRows.Count;
        if (visible == 0)
        {
            GamesSummary.Text = "";
            return;
        }
        double avg = _gameView?.Cast<GameRow>().Average(r => r.Fps) ?? 0;
        string src = _fpsApi.Configured ? "dados reais" : "estimativa local";
        GamesSummary.Text = $"{visible} de {total} jogos · FPS médio {avg:0} · {src}";
    }

    private void ApiKeyBox_Changed(object sender, RoutedEventArgs e)
        => ApiKeyHint.Visibility = ApiKeyBox.Password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void BtnApiKey_Click(object sender, RoutedEventArgs e)
    {
        if (_settings == null) return;
        _settings.HowManyFpsKey = ApiKeyBox.Password;
        _settings.Save();
        _fpsApi.ApiKey = _settings.HowManyFpsKey;
        RefreshGames();
        UpdateGamesSummary();
    }

    /// <summary>Recalcula a estimativa local de todos os jogos e, com chave configurada, busca os dados reais na API.</summary>
    private void RefreshGames()
    {
        string res = CheckedTag(GameResPanel) ?? "1920x1080";
        string preset = CheckedTag(GamePresetPanel) ?? "Alto";
        string up = CheckedTag(GameUpscalePanel) ?? "Native";

        foreach (var row in _gameRows)
        {
            var est = GameCatalog.Estimate(row.Game, _gpuIdx, _cpuIdx, res, preset, up);
            string limiter = est.Limiter switch
            {
                Bottleneck.Cpu => "gargalo: CPU",
                Bottleneck.Gpu => "gargalo: GPU",
                Bottleneck.Engine => $"trava do jogo em {row.Game.EngineCap:0} FPS",
                _ => ""
            };
            row.Set(est.Avg, 0, "ESTIMATIVA", limiter);
        }

        UpdateSuggestions();
        UpdateDetailStats();

        _gameFetch?.Cancel();
        if (_fpsApi.Configured)
        {
            GameSourceTitle.Text = "Fonte: HowManyFPS (dados reais)";
            GameSourceText.Text = "FPS médio e 1% low medidos em sessões reais de jogo. Respostas ficam em cache por 7 dias. " +
                                  "A API usa as configurações gráficas dela; \"Gráficos\" vale só para a estimativa.";
            BtnApiKey.Content = "ATUALIZAR CHAVE";
            _gameFetch = new CancellationTokenSource();
            _ = FetchGamesAsync(res, up, _gameFetch.Token);
        }
        else
        {
            GameSourceTitle.Text = "Fonte: estimativa local (aproximada)";
            GameSourceText.Text = "Calculada a partir do desempenho relativo da sua GPU e CPU. Para FPS medido em jogo, " +
                                  "peça uma chave da API em info@howmanyfps.com e cole ao lado.";
            BtnApiKey.Content = "SALVAR CHAVE";
        }
        UpdateNoGamesText();
    }

    private async Task FetchGamesAsync(string res, string up, CancellationToken ct)
    {
        string cpu = GameCatalog.ShortCpuName(_cpuName), gpu = GameCatalog.ShortGpuName(_gpuName);
        bool fatal = false;
        try
        {
            // Requisições independentes em paralelo; cache/flush continuam no cliente.
            var results = await Task.WhenAll(_gameRows.Select(async row =>
            {
                if (ct.IsCancellationRequested) return false;
                try
                {
                    var r = await _fpsApi.GetAsync(cpu, gpu, row.Name, res, up, ct);
                    row.Set(r.AvgFps, r.Min1Fps, "HOWMANYFPS", "");
                    return true;
                }
                catch (OperationCanceledException) { return false; }
                catch (Exception ex)
                {
                    row.Set(row.Fps, 0, "ESTIMATIVA", $"API: {ex.Message}");
                    if (ex.Message.Contains("chave") || ex.Message.Contains("cota"))
                    {
                        fatal = true;
                        GameSourceText.Text = $"A API recusou a consulta ({ex.Message}). Mostrando a estimativa local.";
                    }
                    return false;
                }
            }));
            int ok = results.Count(r => r);
            if (!ct.IsCancellationRequested && !fatal)
                GameSourceText.Text = $"{ok} de {_gameRows.Count} jogos com dados da HowManyFPS; os demais usam a estimativa local.";
            UpdateGamesSummary();
            UpdateDetailStats();
        }
        finally { _fpsApi.Flush(); }
    }

    private System.Windows.Media.Brush SugBrush(string level)
    {
        // Verde = mais desempenho / menor carga; Âmbar = médio; Laranja/Vermelho = alto/ultra
        string key = level switch
        {
            "low" => "Success",
            "mid" => "Info",
            "high" => "Warn",
            "ultra" => "Accent",
            _ => "Fg"
        };
        return (TryFindResource(key) as System.Windows.Media.Brush) ?? System.Windows.Media.Brushes.WhiteSmoke;
    }

    private void SetSug(System.Windows.Controls.TextBlock tb, string text, string level)
    {
        tb.Text = text;
        tb.Foreground = SugBrush(level);
    }

    private void UpdateSuggestions()
    {
        if (SugSombras == null) return; // ainda não inicializado

        if (_selectedGame == null)
        {
            SugHint.Visibility = Visibility.Visible;
            SugGameTitle.Visibility = Visibility.Collapsed;
            SugProfileText.Visibility = Visibility.Collapsed;
            SugDetailsPanel.Visibility = Visibility.Collapsed;
            if (BtnCopySug != null) BtnCopySug.Visibility = Visibility.Collapsed;
            return;
        }

        string preset = CheckedTag(GamePresetPanel) ?? "Alto";
        string up = CheckedTag(GameUpscalePanel) ?? "Native";
        string res = CheckedTag(GameResPanel) ?? "1920x1080";

        string upLabel = up switch
        {
            "Quality" => "Qualidade (DLSS/FSR/XeSS)",
            "Performance" => "Desempenho (DLSS/FSR/XeSS)",
            _ => "Nativo (desligado)"
        };

        switch (preset)
        {
            case "Baixo":
                SetSug(SugSombras, "Baixo / Desligado", "low");
                SetSug(SugTexturas, "Médio ou Alto (conforme VRAM)", "mid");
                SetSug(SugPos, "Baixo", "low");
                SetSug(SugReflexos, "Baixo / Desligado", "low");
                SetSug(SugEfeitos, "Médio / Baixo", "mid");
                SetSug(SugVegetacao, "Baixo", "low");
                SetSug(SugDistancia, "Média / Baixa", "mid");
                SetSug(SugAO, "Baixo / Desligado", "low");
                SetSug(SugAA, "Baixo / TAA", "mid");
                SetSug(SugUpscaling, up == "Native" ? "Qualidade (recomendado p/ mais FPS)" : upLabel, up == "Performance" ? "low" : "mid");
                break;
            case "Médio":
                SetSug(SugSombras, "Médio", "mid");
                SetSug(SugTexturas, "Alto (conforme VRAM)", "high");
                SetSug(SugPos, "Médio", "mid");
                SetSug(SugReflexos, "Médio", "mid");
                SetSug(SugEfeitos, "Médio", "mid");
                SetSug(SugVegetacao, "Médio", "mid");
                SetSug(SugDistancia, "Média", "mid");
                SetSug(SugAO, "Médio / SSAO", "mid");
                SetSug(SugAA, "TAA / Médio", "mid");
                SetSug(SugUpscaling, up == "Native" ? "Nativo (ou Qualidade se precisar)" : upLabel, up == "Native" ? "mid" : "low");
                break;
            case "Ultra":
                SetSug(SugSombras, "Ultra / Alto", "ultra");
                SetSug(SugTexturas, "Ultra (exige mais VRAM)", "ultra");
                SetSug(SugPos, "Alto / Ultra", "ultra");
                SetSug(SugReflexos, "Alto / Ultra", "ultra");
                SetSug(SugEfeitos, "Alto / Ultra", "ultra");
                SetSug(SugVegetacao, "Alto / Ultra", "ultra");
                SetSug(SugDistancia, "Alta / Ultra", "ultra");
                SetSug(SugAO, "Alto", "high");
                SetSug(SugAA, "Alto / TAA", "high");
                SetSug(SugUpscaling, up == "Native" ? "Nativo (pode cair FPS)" : upLabel + " (ajuda a segurar FPS)", up == "Native" ? "high" : "mid");
                break;
            default: // Alto
                SetSug(SugSombras, "Alto", "high");
                SetSug(SugTexturas, "Alto (conforme VRAM)", "high");
                SetSug(SugPos, "Alto", "high");
                SetSug(SugReflexos, "Alto", "high");
                SetSug(SugEfeitos, "Alto", "high");
                SetSug(SugVegetacao, "Alto", "high");
                SetSug(SugDistancia, "Alta", "high");
                SetSug(SugAO, "Médio / Alto", "mid");
                SetSug(SugAA, "TAA / Alto", "mid");
                SetSug(SugUpscaling, up == "Native" ? "Nativo (ou Qualidade se precisar)" : upLabel, up == "Native" ? "mid" : "low");
                break;
        }

        SugHint.Visibility = Visibility.Collapsed;
        SugGameTitle.Visibility = Visibility.Visible;
        SugProfileText.Visibility = Visibility.Visible;
        SugDetailsPanel.Visibility = Visibility.Visible;
        if (BtnCopySug != null) BtnCopySug.Visibility = Visibility.Visible;
        SugGameTitle.Text = $"Jogo selecionado: {_selectedGame.Name}";
        string perfilNome = preset == "Baixo" ? "Baixo (mais desempenho)" : preset == "Ultra" ? "Ultra (melhor gráfico)" : preset;
        SugProfileText.Text = $"Perfil: {perfilNome} · Upscaling: {upLabel} · Resolução: {res}";
        SugProfileText.Foreground = SugBrush(preset == "Baixo" ? "low" : preset == "Médio" ? "mid" : preset == "Ultra" ? "ultra" : "high");

        // Dica por jogo (gargalo da estimativa local do jogo selecionado)
        var est = GameCatalog.Estimate(_selectedGame.Game, _gpuIdx, _cpuIdx, res, preset, up);
        string tip = est.Limiter switch
        {
            Bottleneck.Engine => $"Dica para {_selectedGame.Name}: este jogo parece travado pelo motor/limite interno (engine). Baixar gráficos pode não aumentar muito o FPS.",
            Bottleneck.Cpu => $"Dica para {_selectedGame.Name}: o limite parece ser a CPU. Para ganhar FPS, baixe sombras, distância de visão e efeitos; upscaling ajuda menos quando o gargalo é CPU.",
            Bottleneck.Gpu => $"Dica para {_selectedGame.Name}: o limite parece ser a GPU. Baixar sombras, reflexos, pós-processamento e usar upscaling (DLSS/FSR/XeSS) costuma dar mais FPS.",
            _ => $"Dica para {_selectedGame.Name}: ajuste primeiro sombras, reflexos e pós-processamento para ganhar FPS com pouco impacto visual."
        };
        SugBottleneckTip.Text = tip;
    }


    private void BtnCopySug_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedGame == null) return;
        string preset = CheckedTag(GamePresetPanel) ?? "Alto";
        string up = CheckedTag(GameUpscalePanel) ?? "Native";
        string res = CheckedTag(GameResPanel) ?? "1920x1080";
        string upLabel = up switch { "Quality" => "Qualidade (DLSS/FSR/XeSS)", "Performance" => "Desempenho (DLSS/FSR/XeSS)", _ => "Nativo (desligado)" };
        var lines = new System.Collections.Generic.List<string>
        {
            $"Jogo: {_selectedGame.Name}",
            $"Resolução: {res}",
            $"Gráficos: {preset}",
            $"Upscaling: {upLabel}",
            "",
            "Configurações sugeridas (dentro do jogo):",
            $"- Sombras: {SugSombras.Text}",
            $"- Texturas: {SugTexturas.Text}",
            $"- Pós-processamento: {SugPos.Text}",
            $"- Reflexos: {SugReflexos.Text}",
            $"- Efeitos: {SugEfeitos.Text}",
            $"- Vegetação/folhagem: {SugVegetacao.Text}",
            $"- Distância de visão: {SugDistancia.Text}",
            $"- Oclusão de ambiente: {SugAO.Text}",
            $"- Anti-serrilhado: {SugAA.Text}",
            $"- Upscaling (DLSS/FSR/XeSS): {SugUpscaling.Text}",
            "",
            "Guia geral (cada jogo tem nomes diferentes). Ajuste primeiro sombras, reflexos e pós-processamento para ganhar FPS."
        };
        try
        {
            Clipboard.SetText(string.Join(Environment.NewLine, lines));
            if (BtnCopySug != null) BtnCopySug.Content = "COPIADO!";
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            t.Tick += (_, _) => { t.Stop(); if (BtnCopySug != null) BtnCopySug.Content = "COPIAR SUGESTÕES"; };
            t.Start();
        }
        catch { }
    }
    private void UpdateDetailStats()
    {
        if (_selectedGame == null || DetailFps == null) return;
        DetailGameName.Text = _selectedGame.Name;
        DetailGameGenre.Text = _selectedGame.Genre;
        DetailFps.Text = _selectedGame.Fps > 0 ? $"{_selectedGame.Fps:0}" : "?";
        DetailLow.Text = _selectedGame.LowText;
        DetailSource.Text = _selectedGame.Source;
        DetailGameFpsNote.Text = string.IsNullOrWhiteSpace(_selectedGame.Detail)
            ? "Ajuste Resolução, Gráficos e Upscaling para ver o FPS estimado e as configurações sugeridas para este jogo."
            : _selectedGame.Detail;
        DetailGameFpsNote.ToolTip = DetailGameFpsNote.Text.Contains("gargalo", StringComparison.OrdinalIgnoreCase)
            ? "Gargalo: componente que mais limita o FPS (CPU ou GPU). 1% low = FPS nos piores momentos."
            : "1% low = FPS nos piores momentos (estabilidade).";
        UpdateFpsGoalStatus();
        UpdateCompare();
    }

    private static string? CheckedTag(Panel panel)
        => panel.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string;
}
