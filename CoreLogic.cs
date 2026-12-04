using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace PurgeX;

/// <summary>
/// Regras puras do Otimizador (sem WPF, registro ou hardware). Ficam isoladas aqui para poderem
/// ser executadas pelos testes automatizados em PurgeX.Tests.
/// </summary>
public static class CoreLogic
{
    /// <summary>
    /// Tamanho/posição iniciais da janela dentro da área útil do monitor. Nunca devolve valores
    /// maiores que a área útil, mesmo que os mínimos do XAML sejam maiores que ela.
    /// </summary>
    public static (double Width, double Height, double Left, double Top) FitWindowToWorkArea(
        double width, double height, double minWidth, double minHeight,
        double workLeft, double workTop, double workWidth, double workHeight)
    {
        if (workWidth <= 0 || workHeight <= 0) return (width, height, double.NaN, double.NaN);
        minWidth = Math.Min(minWidth, workWidth);
        minHeight = Math.Min(minHeight, workHeight);
        width = Math.Clamp(Math.Min(width, workWidth), minWidth, workWidth);
        height = Math.Clamp(Math.Min(height, workHeight), minHeight, workHeight);
        return (width, height,
                workLeft + Math.Max(0, (workWidth - width) / 2),
                workTop + Math.Max(0, (workHeight - height) / 2));
    }

    /// <summary>
    /// Lê o tamanho pedido em "--window=3440x1440" para os testes de layout. Fora desses limites o
    /// argumento é ignorado, para que um valor absurdo não derrube a janela real.
    /// </summary>
    public static (double Width, double Height)? ParseWindowSize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string[] parts = value.Split(new[] { 'x', 'X' }, 2);
        if (parts.Length != 2) return null;
        if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double width) ||
            !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double height)) return null;
        if (width < 320 || width > 7680 || height < 240 || height > 4320) return null;
        return (width, height);
    }

    /// <summary>Ajustes que não entram no preset "Otimizar para jogos" (só em "Máximo desempenho").</summary>
    public static readonly HashSet<string> MaxPerfOnlyTweakIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "hibernation", "compactos"
    };

    public static bool IsGameSafeTweak(string? id) =>
        !string.IsNullOrWhiteSpace(id) && !MaxPerfOnlyTweakIds.Contains(id);

    /// <summary>Ajustes usados no preset "Economia de bateria".</summary>
    public static bool IsBatterySaverTweak(string? id) =>
        id is not null &&
        (id.Equals("backgroundapps", StringComparison.OrdinalIgnoreCase) ||
         id.Equals("visualfx", StringComparison.OrdinalIgnoreCase));

    // ------------------------------------------------------------------ ajustes adicionais de Otimização
    /// <summary>Um valor de registry de um ajuste: estado ligado, estado desligado e chave de backup.</summary>
    public sealed record TweakValueSpec(string Hive, string Path, string Name, object On, object? Off);

    /// <summary>Ajuste declarativo. Vive em CoreLogic para poder ser validado sem WPF/registro.</summary>
    public sealed record TweakSpec(string Id, string Title, string Description, string Effect,
                                   bool NeedsRestart, IReadOnlyList<TweakValueSpec> Values)
    {
        public string Category { get; init; } = "Sistema";
        /// <summary>Tweak avançado: pede aviso/confirmação extra na UI.</summary>
        public bool IsAdvanced { get; init; }
        /// <summary>Explicação simples para iniciantes sobre risco/impacto do tweak avançado.</summary>
        public string AdvancedNote { get; init; } = "";
    }

    private const string Hkcu = "HKCU";
    private const string Hklm = "HKLM";
    private const string Adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string Desk = @"Control Panel\Desktop";
    private const string Mm = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    private const string GameStore = @"System\GameConfigStore";

    private static TweakValueSpec D(string hive, string path, string name, int on, int? off = null) =>
        new(hive, path, name, on, off);
    private static TweakValueSpec S(string hive, string path, string name, string on, string? off = null) =>
        new(hive, path, name, on, off);

    /// <summary>
    /// Número de colunas das listas de ajustes. Puro para poder ser testado sem WPF:
    /// uma coluna em janelas estreitas, duas no notebook comum, três em ultrawide.
    /// No modo compacto cada linha é mais baixa, então cabem mais colunas.
    /// </summary>
    public static int TweakColumnsForWidth(double width, bool compact)
    {
        if (double.IsNaN(width) || width <= 0) return 1;
        if (compact)
            return width < 900 ? 2 : width < 1300 ? 3 : 4;
        return width < 1100 ? 1 : width < 1400 ? 2 : 3;
    }

    /// <summary>
    /// Regra do filtro rápido de Otimização. Pura e sem efeito colateral: apenas decide
    /// se um ajuste aparece na lista, sem ler registry, backup ou mudar qualquer valor.
    /// </summary>
    public static bool TweakMatchesSearch(string? search, params string?[] fields)
    {
        if (string.IsNullOrWhiteSpace(search)) return true;
        string query = FoldForSearch(search.Trim());
        return fields.Any(f => f is not null && FoldForSearch(f).Contains(query, StringComparison.Ordinal));
    }

    /// <summary>Texto do contador do filtro rápido, puro para poder ser testado sem WPF.</summary>
    public static string TweakFilterStatusText(int tweaks, int apps, bool filtered)
    {
        if (!filtered) return $"{tweaks} ajustes \u00B7 {apps} programas";
        int total = tweaks + apps;
        string label = total == 1 ? "1 resultado" : $"{total} resultados";
        return label + (total == 0 ? " \u00B7 limpe a busca" : "");
    }

    /// <summary>Recomendação do cartão iniciante com plural correto; pura e testável sem WPF.</summary>
    public static string BeginnerHardwareWarning(int pending) => pending == 1
        ? "Há 1 aviso de hardware. Clique em OTIMIZAR AGORA para ajustes seguros."
        : $"Há {pending} avisos de hardware. Clique em OTIMIZAR AGORA para ajustes seguros.";

    /// <summary>RAM livre abaixo disto já merece um passo em Limpeza.</summary>
    public const double BeginnerLowRamFraction = 0.10;

    /// <summary>Espaço livre em C: abaixo disto (em GB) já merece um passo em Discos.</summary>
    public const double BeginnerLowDiskGb = 15;

    /// <summary>
    /// Próximo passo do cartão iniciante, priorizando o que mais afeta o PC. Regra pura: não lê
    /// hardware, registry ou settings — o chamador passa os valores já coletados no ciclo de update.
    /// </summary>
    public static string BeginnerNextStep(
        int pendingHealth, long ramTotal, long ramAvailable, double? cFreeGb,
        int benchRuns, bool presetApplied)
    {
        if (ramTotal > 0 && (double)ramAvailable / ramTotal < BeginnerLowRamFraction)
            return "Pouca memória livre. Abra Limpeza para liberar RAM.";

        if (cFreeGb is double free && free < BeginnerLowDiskGb)
            return "Pouco espaço no disco C. Abra Discos para liberar espaço.";

        if (pendingHealth > 0) return BeginnerHardwareWarning(pendingHealth);

        if (benchRuns == 0)
            return presetApplied
                ? "Rode o benchmark para medir seu PC. Sugestão: perfil Jogos."
                : "Clique em OTIMIZAR COM ESTE PERFIL. Sugestão: comece pelo Uso básico.";

        return "Tudo em ordem. Use Jogos antes de jogar ou Trabalho para tarefas pesadas.";
    }

    /// <summary>Tom visual de um indicador do cartão iniciante.</summary>
    public enum DashIndicatorTone { Normal, Alert, Unavailable }

    /// <summary>Regra pura do tom do indicador: sem ler hardware, registry ou settings.</summary>
    public static DashIndicatorTone BeginnerIndicatorTone(bool hasData, bool alert)
        => !hasData ? DashIndicatorTone.Unavailable
         : alert ? DashIndicatorTone.Alert
         : DashIndicatorTone.Normal;

    /// <summary>Selo do cartão: primeira vez, simples ou otimizado (preset já aplicado).</summary>
    public static string BeginnerBadgeText(bool beginner, bool fresh, bool presetApplied)
    {
        if (!beginner) return "acesso liberado";
        if (presetApplied) return "otimizado";
        return fresh ? "comece aqui" : "simples";
    }

    /// <summary>Resumo mínimo/médio/máximo de uma série já coletada, para o gráfico.</summary>
    public static string RangeStatsText(IEnumerable<double?> values, string unit)
    {
        var v = values.Where(x => x is double d && double.IsFinite(d)).Select(x => x!.Value).ToList();
        if (v.Count < 2) return "coletando…";
        return $"mín {v.Min():0.#}{unit} \u00B7 média {v.Average():0.#}{unit} \u00B7 máx {v.Max():0.#}{unit} \u00B7 {v.Count} amostras";
    }

    /// <summary>Remove acentos e caixa para a busca: "Alternancia" encontra "Alternância".</summary>
    private static string FoldForSearch(string value)
    {
        string normalized = value.Normalize(NormalizationForm.FormD);
        var folded = new StringBuilder(normalized.Length);
        foreach (char c in normalized)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                folded.Append(char.ToLowerInvariant(c));
        return folded.ToString();
    }

    private static readonly string[] ForbiddenTweakPathParts =
    {
        "Defender", "WinDefend", "DeviceGuard", "CredentialGuard", "BitLocker",
        "EnableLUA", "ConsentPromptBehavior", "Security Center", "WindowsUpdate", "bcdedit"
    };

    /// <summary>Barreira antes de qualquer escrita: nada de segurança, boot ou Windows Update.</summary>
    public static bool IsOptimizationPathAllowed(string? hive, string? path)
    {
        if (hive is null ||
            (!hive.Equals(Hkcu, StringComparison.OrdinalIgnoreCase) &&
             !hive.Equals(Hklm, StringComparison.OrdinalIgnoreCase))) return false;
        if (string.IsNullOrWhiteSpace(path)) return false;
        foreach (string part in ForbiddenTweakPathParts)
            if (path.Contains(part, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    /// <summary>
    /// Ajustes adaptados como opções individuais e reversíveis. Todos ficam em "Sistema" (Otimização),
    /// fora dos presets atuais e fora do card de privacidade, que mantém os cinco IDs e textos originais.
    /// </summary>
    public static IReadOnlyList<TweakSpec> OptimizationAdditions { get; } = new[]
    {
        new TweakSpec("keyboard_fast", "Teclado com resposta rápida",
            "Reduz o atraso para começar a repetir a tecla e deixa a repetição na velocidade máxima.",
            "Atalhos e digitação respondem logo. O valor original volta ao desligar.", false, new[]
        {
            S(Hkcu, @"Control Panel\Keyboard", "KeyboardDelay", "0"),
            S(Hkcu, @"Control Panel\Keyboard", "KeyboardSpeed", "31"),
        }),
        new TweakSpec("transparency_off", "Desativar transparência da interface",
            "Desliga o efeito de vidro fosco de barras, menus e painéis.",
            "Menos trabalho da GPU, principalmente em placa integrada. A interface fica opaca.", false, new[]
        {
            D(Hkcu, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0, 1),
        }),
        new TweakSpec("aeropeek_off", "Desativar Aero Peek",
            "Remove a prévia da área de trabalho ao passar o mouse no canto da barra de tarefas.",
            "Um efeito a menos em segundo plano; você perde a prévia rápida da área de trabalho.", false, new[]
        {
            D(Hkcu, @"Software\Microsoft\Windows\DWM", "EnableAeroPeek", 0, 1),
            D(Hkcu, Adv, "DisablePreviewDesktop", 1, 0),
        }),
        new TweakSpec("animations_off", "Desativar animações do Windows",
            "Desliga animações de janelas, menu, sombras e rolagem suave.",
            "Interface mais seca e rápida em PCs modestos. Algumas mudanças exigem sair e entrar.", true, new[]
        {
            S(Hkcu, Desk, "DragFullWindows", "0", "1"),
            S(Hkcu, Desk + @"\WindowMetrics", "MinAnimate", "0", "1"),
            D(Hkcu, Adv, "ListviewAlphaSelect", 0, 1),
            D(Hkcu, Adv, "ListviewShadow", 0, 1),
            D(Hkcu, Adv, "TaskbarAnimations", 0, 1),
        }),
        new TweakSpec("copilot_off", "Desativar Copilot",
            "Remove o botão do Copilot da barra e desliga o recurso por política.",
            "Menos processos em segundo plano; o Copilot deixa de ficar disponível.", false, new[]
        {
            D(Hkcu, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1, 0),
            D(Hklm, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1, 0),
            D(Hkcu, Adv, "ShowCopilotButton", 0, 1),
        }),
        new TweakSpec("widgets_off", "Desativar Widgets e notícias",
            "Desliga o painel de Widgets (Windows 11) e a faixa de notícias (Windows 10).",
            "Menos carregamento de notícias em segundo plano; o painel não aparece mais.", false, new[]
        {
            D(Hklm, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0, 1),
            D(Hklm, @"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds", 0, 1),
        }),
        new TweakSpec("chat_off", "Ocultar Chat/Teams na barra",
            "Esconde o ícone de Chat da barra de tarefas do Windows 11.",
            "Barra mais limpa; o Chat continua acessível pelos atalhos do sistema.", false, new[]
        {
            D(Hkcu, Adv, "TaskbarMn", 0, 1),
        }),
        new TweakSpec("start_recommendations_off", "Remover recomendações do Iniciar",
            "Desliga sugestões de apps e dicas no menu Iniciar.",
            "Menu Iniciar mais limpo; nada é desinstalado.", false, new[]
        {
            D(Hkcu, Adv, "Start_IrisRecommendations", 0, 1),
        }),
        new TweakSpec("show_extensions", "Mostrar extensões de arquivo",
            "Exibe .exe, .bat e .pdf no Explorador em vez de escondê-los.",
            "Mais segurança: fica mais difícil cair em arquivo com nome disfarçado.", false, new[]
        {
            D(Hkcu, Adv, "HideFileExt", 0, 1),
        }),
        new TweakSpec("fast_shutdown", "Desligamento mais rápido",
            "Reduz o tempo de espera por programas travados ao desligar ou reiniciar.",
            "Desliga mais rápido; um programa que não responde pode ser fechado antes.", false, new[]
        {
            S(Hklm, @"SYSTEM\CurrentControlSet\Control", "WaitToKillServiceTimeout", "2000", "5000"),
            S(Hkcu, Desk, "WaitToKillAppTimeout", "2000", "20000"),
            S(Hkcu, Desk, "HungAppTimeout", "1000", "5000"),
            S(Hkcu, Desk, "AutoEndTasks", "1", "0"),
        }),
        new TweakSpec("websearch_off", "Buscar apenas neste PC",
            "Desliga Bing, sugestões web, Cortana e busca conectada no menu Iniciar.",
            "Busca local mais direta e menos tráfego; você perde resultados da web no Iniciar.", false, new[]
        {
            D(Hkcu, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0, 1),
            D(Hkcu, @"Software\Microsoft\Windows\CurrentVersion\Search", "CortanaConsent", 0, 1),
            D(Hkcu, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, 0),
            D(Hklm, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCortana", 0, 1),
            D(Hklm, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "ConnectedSearchUseWeb", 0, 1),
        }),
        new TweakSpec("recall_off", "Desativar Recall (Windows AI)",
            "Impede a captura e a análise de tela pelo Recall em dispositivos compatíveis.",
            "Mais privacidade; o recurso deixa de funcionar.", false, new[]
        {
            D(Hklm, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1, 0),
            D(Hkcu, @"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1, 0),
        }),
        new TweakSpec("power_throttling_off", "Desativar Power Throttling",
            "Evita que o Windows reduza o clock de processos em segundo plano.",
            "Menos engasgos ao alternar entre apps; pode gastar mais bateria em notebooks.", true, new[]
        {
            D(Hklm, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1, 0),
        }),
        new TweakSpec("hiberboot_off", "Desativar inicialização rápida",
            "Desliga o Hiberboot, que usa hibernação para acelerar o arranque.",
            "Arranque um pouco mais lento, porém mais previsível e sem mistura com hibernação.", false, new[]
        {
            D(Hklm, @"SYSTEM\CurrentControlSet\Control\Power", "HiberbootEnabled", 0, 1),
        }),
        new TweakSpec("win32_priority", "Prioridade da janela ativa",
            "Usa fatias de tempo curtas e maior prioridade para o programa em primeiro plano.",
            "Pode reduzir latência em jogos; em tarefas de fundo o ganho é pequeno.", false, new[]
        {
            D(Hklm, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 38, 24),
        }),
        new TweakSpec("network_throttle_off", "Remover limite de rede para mídia",
            "Retira a limitação de pacotes que o Windows aplica quando toca áudio ou vídeo.",
            "Latência de rede mais estável durante jogos; pode aumentar o uso de CPU.", false, new[]
        {
            D(Hklm, Mm, "NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF), 10),
        }),
        new TweakSpec("fso", "Tela cheia exclusiva real",
            "Faz jogos DirectX usarem tela cheia exclusiva de verdade quando suportam.",
            "Pode reduzir input lag; em alguns jogos o ALT+TAB fica mais lento.", false, new[]
        {
            D(Hkcu, GameStore, "GameDVR_FSEBehaviorMode", 2),
            D(Hkcu, GameStore, "GameDVR_FSEBehavior", 2),
            D(Hkcu, GameStore, "GameDVR_HonorUserFSEBehaviorMode", 1),
            D(Hkcu, GameStore, "GameDVR_DXGIHonorFSEWindowsCompatible", 1),
            D(Hkcu, GameStore, "GameDVR_EFSEFeatureFlags", 0),
        }),
        new TweakSpec("game_dvr_off", "Desativar Game DVR",
            "Desliga a gravação em segundo plano do Xbox Game Bar e a captura de jogos.",
            "Menos GPU e disco ocupados durante a partida; o atalho de gravação deixa de funcionar.", false, new[]
        {
            D(Hkcu, GameStore, "GameDVR_Enabled", 0, 1),
            D(Hkcu, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0, 1),
            D(Hkcu, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled", 0, 1),
            D(Hklm, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0, 1),
        }),
        new TweakSpec("gamebar_overlay_off", "Impedir overlay do Game Bar",
            "Evita que o painel do Game Bar abra por cima do jogo ao pressionar Win+G.",
            "Menos interrupções durante a partida; o Game Bar continua instalado.", false, new[]
        {
            D(Hkcu, @"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", 0, 1),
            D(Hkcu, @"Software\Microsoft\GameBar", "ShowStartupPanel", 0, 1),
            D(Hkcu, @"Software\Microsoft\GameBar", "GamePanelStartupTipIndex", 3, 0),
        }),
        new TweakSpec("mmcss_games_priority", "Prioridade multimídia para jogos",
            "Dá mais CPU, GPU e disco ao agendador multimídia quando um jogo está em primeiro plano.",
            "Latência mais estável em jogos sensíveis a microtravamentos; em outros apps o ganho é pequeno.", false, new[]
        {
            D(Hklm, Mm, "SystemResponsiveness", 10, 20),
            D(Hklm, Mm + @"\Tasks\Games", "GPU Priority", 8, 2),
            D(Hklm, Mm + @"\Tasks\Games", "Priority", 6, 2),
            S(Hklm, Mm + @"\Tasks\Games", "Scheduling Category", "High", "Medium"),
            S(Hklm, Mm + @"\Tasks\Games", "SFIO Priority", "High", "Normal"),
        }),
        new TweakSpec("mouse_no_accel", "Mouse sem aceleração",
            "Desliga 'Aumentar precisão do ponteiro' para o movimento ser 1:1.",
            "Mira mais previsível em jogos; o ponteiro deixa de acelerar quando você move rápido.", false, new[]
        {
            S(Hkcu, @"Control Panel\Mouse", "MouseSpeed", "0", "1"),
            S(Hkcu, @"Control Panel\Mouse", "MouseThreshold1", "0", "6"),
            S(Hkcu, @"Control Panel\Mouse", "MouseThreshold2", "0", "10"),
        }),
        new TweakSpec("sticky_keys_off", "Sem aviso de Teclas de Aderência",
            "Desliga as Teclas de Aderência e o atalho que abre o aviso ao apertar Shift várias vezes.",
            "Evita a janela do Windows aparecer por cima do jogo; as teclas podem ser reativadas depois.", false, new[]
        {
            S(Hkcu, @"Control Panel\Accessibility\StickyKeys", "Flags", "506", "62"),
        }),
        new TweakSpec("toggle_keys_off", "Sem aviso de Teclas de Alternância",
            "Desliga as Teclas de Alternância e o aviso sonoro ao apertar Num Lock várias vezes.",
            "Evita o aviso do Windows por cima do jogo; as teclas podem ser reativadas depois.", false, new[]
        {
            S(Hkcu, @"Control Panel\Accessibility\ToggleKeys", "Flags", "58", "62"),
        }),
        new TweakSpec("wer_off", "Sem relatório de erro do Windows",
            "Desliga o Windows Error Reporting e a janela que oferece enviar relatórios de erro.",
            "Menos processos e pop-ups em segundo plano; o Windows deixa de coletar e enviar relatórios automáticos.", false, new[]
        {
            D(Hklm, @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled", 1, 0),
            D(Hklm, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled", 1, 0),
        }) { IsAdvanced = true, AdvancedNote = "Avançado: desativa relatórios de erro do Windows. Útil para menos interrupções, mas você perde o envio automático de diagnósticos. Reversível." },
    };

    /// <summary>
    /// Interpreta a resposta do DISM sobre um recurso opcional. Mantém a regra antiga: "Enabled Pending"
    /// também conta como habilitado, porque contém "State : Enabled".
    /// </summary>
    public static bool DismFeatureEnabled(string? output) =>
        output is not null &&
        (output.Contains("State : Enabled", StringComparison.OrdinalIgnoreCase) ||
         output.Contains("Estado : Habilitado", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Acrescenta uma linha ao log rolante de sfc/DISM. Só descarta as linhas mais antigas quando o
    /// leitor está no fim: se ele rolou para ler, remover linhas de cima desloca o texto à vista.
    /// </summary>
    public static string AppendBoundedLog(string existing, string text, bool atEnd, int maxLines = 300)
    {
        string all = existing + text;
        if (!atEnd || maxLines <= 0) return all;
        var lines = all.Split('\n');
        return lines.Length > maxLines ? string.Join("\n", lines.TakeLast(maxLines)) : all;
    }

    /// <summary>Extrai o percentual de saídas como "Verificação 42% concluída" ou "[==== 75% ====]".</summary>
    public static int? ParsePercent(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        foreach (Match m in Regex.Matches(line, @"(\d{1,3}(?:[.,]\d+)?)\s*%"))
        {
            if (double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float,
                                CultureInfo.InvariantCulture, out double v) && v >= 0 && v <= 100)
                return (int)Math.Round(v, MidpointRounding.AwayFromZero);
        }
        return null;
    }

    public static string FormatElapsed(TimeSpan t)
    {
        if (t.TotalHours >= 1) return $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
        return $"{t.Minutes:00}:{t.Seconds:00}";
    }

    /// <summary>Grava um arquivo inteiro trocando o arquivo antigo de uma vez (sem meio-arquivo corrompido).</summary>
    public static void AtomicWriteAllText(string path, string content)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Caminho inválido.", nameof(path));
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = path + ".tmp";
        try
        {
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp))
            {
                try { File.Delete(tmp); } catch { }
            }
        }
    }

    /// <summary>Texto da confirmação para desfazer só a última ação registrada.</summary>
    public static string BuildUndoConfirmation(string actionName, DateTime when, int tweakCount) =>
        $"Desfazer \"{actionName}\" ({when:dd/MM HH:mm})?\n\n" +
        $"Volta {tweakCount} ajuste(s) ao estado em que estavam antes dessa ação. Nada mais será alterado.";

    /// <summary>Feed padrão. Quem distribui o app pode trocar isso na página Atualizações.</summary>
    public const string DefaultUpdateFeedUrl = "https://github.com/srpapai/purgex/releases/latest";

    /// <summary>
    /// Define qual feed usar. A escolha feita pelo usuário na interface vale mais que os arquivos do build
    /// (sem-update.txt / update-feed.txt), que só fornecem um padrão para instalações novas.
    /// </summary>
    public static string EffectiveFeedUrl(string? savedFeed, bool userConfigured, string? buildFeed,
                                          bool disableUpdates, string defaultFeed)
    {
        if (userConfigured) return savedFeed ?? "";
        if (disableUpdates) return "";
        if (!string.IsNullOrWhiteSpace(buildFeed)) return buildFeed;
        return savedFeed ?? defaultFeed;
    }

    /// <summary>Regras da verificação automática: só consulta se ligada, com feed e após o intervalo escolhido.</summary>
    public static bool ShouldCheckForUpdates(bool enabled, string? feedUrl, DateTime? lastCheckUtc,
                                             int intervalHours, DateTime nowUtc)
    {
        if (!enabled || string.IsNullOrWhiteSpace(feedUrl)) return false;
        if (lastCheckUtc is not DateTime last) return true;
        int hours = Math.Clamp(intervalHours, 1, 24 * 30);
        return (nowUtc - last.ToUniversalTime()).TotalHours >= hours;
    }

    /// <summary>Categoria usada pelo atalho da página Drivers para abrir Corrigir erros em Dispositivos.</summary>
    public const string RepairDevicesCategory = "Dispositivos";

    /// <summary>Nome do botão da sidebar que abre uma página (ex.: PageOptimize → NavOptimize).</summary>
    public static string? NavNameForPage(string? page)
    {
        if (string.IsNullOrWhiteSpace(page) || !page.StartsWith("Page", StringComparison.Ordinal) || page.Length <= 4)
            return null;
        return "Nav" + page[4..];
    }

    /// <summary>Converte a URL da página de releases na URL da API do GitHub (null se não for um link do GitHub).</summary>
    public static string? ApiUrlFromReleasesUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        string s = url.Trim().TrimEnd('/');
        const string prefix = "https://github.com/";
        if (!s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        string[] parts = s[prefix.Length..].Split('/');
        if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1])) return null;
        return $"https://api.github.com/repos/{parts[0]}/{parts[1]}/releases/latest";
    }

    /// <summary>Compara a versão instalada com a tag publicada (v0.19, 0.19.0, etc.).</summary>
    public static bool IsNewerVersion(string? current, string? latest)
    {
        if (string.IsNullOrWhiteSpace(latest) || !Version.TryParse(current, out var cur)) return false;
        string tag = latest.Trim().TrimStart('v', 'V');
        if (!Version.TryParse(tag, out var remote)) return false;
        return remote > cur;
    }

    /// <summary>Nome esperado do instalador assinado publicado na release.</summary>
    public static string SetupAssetNameForTag(string? tag)
    {
        string v = (tag ?? "").Trim().TrimStart('v', 'V');
        return Version.TryParse(v, out var ver) ? $"PURGEX-Setup-{ver}.exe" : "PURGEX-Setup.exe";
    }

    /// <summary>Aceita apenas o instalador oficial PURGEX-Setup-*.exe.</summary>
    public static bool IsTrustedSetupAssetName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        string n = name.Trim();
        return n.StartsWith("PURGEX-Setup-", StringComparison.OrdinalIgnoreCase)
            && n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Pacote local encontrado na pasta irmã PurgeX-para-mim (nunca baixado da internet).</summary>
    public sealed record LocalUpdatePackage(string Folder, string Tag, string ExePath, string? HashPath);

    private static readonly Regex PackageFolderPattern = new(
        @"^PurgeX-v(\d+\.\d+(?:\.\d+)?(?:\.\d+)?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Aceita só pastas PurgeX-v&lt;versão&gt;; sufixos como "-old" não são pacotes.</summary>
    public static bool TryVersionFromPackageFolder(string folderName, out string tag)
    {
        tag = "";
        var m = PackageFolderPattern.Match(folderName ?? "");
        if (!m.Success || !Version.TryParse(m.Groups[1].Value, out var version)) return false;
        tag = version.ToString();
        return true;
    }

    /// <summary>Melhor pacote local mais novo que a versão atual. Sem rede e sem executar nada.</summary>
    public static LocalUpdatePackage? BestLocalPackage(string? packagesRoot, string currentVersion)
    {
        if (string.IsNullOrWhiteSpace(packagesRoot) || !Directory.Exists(packagesRoot)) return null;
        LocalUpdatePackage? best = null;
        Version? bestVersion = null;
        try
        {
            foreach (string dir in Directory.EnumerateDirectories(packagesRoot, "PurgeX-v*", SearchOption.TopDirectoryOnly))
            {
                string name = Path.GetFileName(dir);
                if (!TryVersionFromPackageFolder(name, out string tag)) continue;
                if (!Version.TryParse(tag, out var version)) continue;
                string exe = Path.Combine(dir, "PurgeX.exe");
                if (!File.Exists(exe)) continue;
                if (!IsNewerVersion(currentVersion, tag)) continue;
                if (bestVersion is not null && version <= bestVersion) continue;
                string hash = Path.Combine(dir, "SHA256.txt");
                best = new LocalUpdatePackage(Path.GetFullPath(dir), tag, Path.GetFullPath(exe),
                    File.Exists(hash) ? Path.GetFullPath(hash) : null);
                bestVersion = version;
            }
        }
        catch (IOException) { return best; }
        catch (UnauthorizedAccessException) { return best; }
        return best;
    }

    /// <summary>Sobe da pasta do executável até encontrar a pasta de pacotes locais.</summary>
    public static string? FindPackagesRoot(string? startDir, int maxLevels = 5)
    {
        if (string.IsNullOrWhiteSpace(startDir)) return null;
        string dir;
        try { dir = Path.GetFullPath(startDir); } catch { return null; }
        for (int i = 0; i <= Math.Max(0, maxLevels); i++)
        {
            try
            {
                string candidate = Path.Combine(dir, "PurgeX-para-mim");
                if (Directory.Exists(candidate) &&
                    Directory.EnumerateDirectories(candidate, "PurgeX-v*", SearchOption.TopDirectoryOnly).Any())
                    return candidate;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            string? parent = Directory.GetParent(dir)?.FullName;
            if (string.IsNullOrEmpty(parent) || parent == dir) break;
            dir = parent;
        }
        return null;
    }

    /// <summary>Chaves de backup pertencentes a um ajuste: a exata ou as que começam com "id.".</summary>
    public static IEnumerable<string> TweakBackupKeysFor(string id, IEnumerable<string> keys)
    {
        string prefix = (id ?? "") + ".";
        return keys.Where(k => k.Equals(id, StringComparison.OrdinalIgnoreCase)
                            || k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                   .OrderBy(k => k, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Texto legível de um valor de backup (prefixos D:/S: e o marcador de ausência).</summary>
    public static string FormatBackupValue(string? value) => value switch
    {
        null => "(vazio)",
        "<ausente>" => "não existia",
        _ when value.StartsWith("D:", StringComparison.Ordinal) => value[2..],
        _ when value.StartsWith("S:", StringComparison.Ordinal) => value[2..],
        _ => value
    };

    /// <summary>
    /// Preset do modo iniciante: só ajustes do usuário (HKCU), reversíveis, sem reinício, sem BIOS, driver ou energia
    /// (HAGS, powercfg, NIC, BCD, IRQ e MPO ficam de fora).
    /// </summary>
    public static readonly string[] BeginnerPresetIds =
    {
        "gamemode", "gamedvr", "windowed", "visualfx", "backgroundapps", "advertising", "tips",
        "keyboard_fast", "transparency_off", "aeropeek_off", "chat_off",
        "start_recommendations_off", "show_extensions", "fso", "gamebar_overlay_off", "mouse"
    };

    /// <summary>Uma especificação declarativa é segura para o iniciante quando é só HKCU e passa na barreira.</summary>
    public static bool IsBeginnerSafeSpec(TweakSpec spec)
        => spec.Values.Count > 0 && spec.Values.All(v =>
            v.Hive.Equals("HKCU", StringComparison.OrdinalIgnoreCase) &&
            IsOptimizationPathAllowed(v.Hive, v.Path));

    /// <summary>Problemas do preset com o catálogo declarativo (vazio = preset íntegro).</summary>
    public static IReadOnlyList<string> BeginnerPresetProblems(IEnumerable<TweakSpec> additions)
    {
        var problems = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var byId = additions.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
        foreach (string id in BeginnerPresetIds)
        {
            if (!seen.Add(id)) problems.Add($"duplicado: {id}");
            if (!byId.TryGetValue(id, out var spec)) continue; // ajuste legado de WindowsTweaks
            if (!IsBeginnerSafeSpec(spec)) problems.Add($"inseguro: {id}");
            if (spec.NeedsRestart) problems.Add("requer reinício: " + id);
        }
        return problems;
    }

    public sealed record OptimizationProfile(string Id, string Name, string Description, string[] TweakIds);

    public static readonly OptimizationProfile[] OptimizationProfiles =
    {
        new("games", "Jogos", "Foco em FPS e latência: modo de jogo, DVR/barra, prioridade multimídia e rede. Sem hibernação/CompactOS.", new[]
        {
            "gamemode","gamedvr","fso","windowed","backgroundapps","visualfx","power_throttling_off","network_throttle_off",
            "mmcss_games_priority","win32_priority","mouse","gamebar_overlay_off","keyboard_fast","sticky_keys_off","toggle_keys_off"
        }),
        new("editing", "Trabalho", "Menos interrupções e mais resposta para editar, criar ou trabalhar. Mantém o visual estável.", new[]
        {
            "backgroundapps","transparency_off","keyboard_fast","fast_shutdown","websearch_off","tips","advertising","chat_off",
            "widgets_off","copilot_off","recall_off","wer_off","start_recommendations_off","show_extensions","power_throttling_off","win32_priority"
        }),
        new("normal", "Uso básico", "Ajustes seguros e reversíveis para o dia a dia, sem mexer em energia, BIOS ou segurança do Windows.", BeginnerPresetIds),
        new("aggressive", "Agressivo (seguro)", "Mais otimizações reversíveis para desempenho máximo, sem mexer na segurança do Windows, BIOS, drivers, hibernação ou no CompactOS (compressão do sistema).", new[]
        {
            "gamemode","gamedvr","fso","windowed","backgroundapps","visualfx","transparency_off","aeropeek_off","animations_off",
            "keyboard_fast","fast_shutdown","websearch_off","tips","advertising","chat_off","widgets_off","copilot_off","recall_off",
            "start_recommendations_off","show_extensions","power_throttling_off","hiberboot_off","win32_priority","network_throttle_off",
            "mmcss_games_priority","mouse","gamebar_overlay_off","sticky_keys_off","toggle_keys_off","wer_off"
        }),
    };

    public static OptimizationProfile? GetOptimizationProfile(string? id, IReadOnlyList<string>? customIds = null)
    {
        if (string.Equals(id, "custom", StringComparison.OrdinalIgnoreCase) && customIds is { Count: > 0 })
            return new OptimizationProfile("custom", "Meu perfil", "Perfil personalizado salvo por você. Reversível como os outros perfis.",
                                           customIds.Select(CanonicalTweakId).ToArray());
        return OptimizationProfiles.FirstOrDefault(p => p.Id.Equals(id ?? "", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Normaliza IDs legados para o ID canônico exibido na UI. Perfis, histórico e backups salvos
    /// antes da junção guardavam os IDs das specs declarativas; aqui eles seguem valendo como aliases.
    /// </summary>
    public static string CanonicalTweakId(string? id)
        => id switch
        {
            "game_dvr_off" => "gamedvr",
            "mouse_no_accel" => "mouse",
            _ => id ?? ""
        };

    private static readonly Dictionary<string, string> LegacyTweakTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gamemode"] = "Modo de Jogo",
        ["gamedvr"] = "Desativar Game DVR",
        ["hags"] = "Agendamento de GPU por hardware (HAGS)",
        ["windowed"] = "Otimizações para jogos em janela",
        ["mouse"] = "Desligar aceleração do mouse",
        ["power"] = "Plano de energia: Alto desempenho",
        ["telemetry"] = "Desativar telemetria",
        ["advertising"] = "Desativar ID de publicidade",
        ["activity"] = "Desativar histórico de atividades",
        ["tips"] = "Desativar dicas e sugestões",
        ["visualfx"] = "Desempenho visual",
        ["backgroundapps"] = "Desativar apps em segundo plano",
        ["hibernation"] = "Desativar hibernação",
        ["compactos"] = "Compactar o SO (CompactOS)",
    };

    public static string GetTweakTitle(string id)
    {
        string canonical = CanonicalTweakId(id);
        var spec = OptimizationAdditions.FirstOrDefault(s => s.Id.Equals(canonical, StringComparison.OrdinalIgnoreCase));
        if (spec != null) return spec.Title;
        return LegacyTweakTitles.TryGetValue(canonical, out var t) ? t : canonical;
    }

    public static (int count, string[] highlights, string impact, string noTouch) GetProfileUiSummary(string profileId, IReadOnlyList<string>? customIds = null)
    {
        var p = GetOptimizationProfile(profileId, customIds);
        if (p == null) return (0, Array.Empty<string>(), "", "");
        var highlights = p.TweakIds.Take(6).Select(GetTweakTitle).ToArray();
        string impact = p.Id switch
        {
            "normal" => "Seguro · Reversível · Sem reinício esperado",
            "games" => "Seguro · Reversível · Foco em jogos",
            "editing" => "Seguro · Reversível · Foco em criação",
            "aggressive" => "Seguro · Reversível · Alguns ajustes podem pedir reinício",
            "custom" => "Personalizado · Reversível · Revise os ajustes antes de aplicar",
            _ => "Reversível"
        };
        string noTouch = "Não mexe em BIOS, drivers, Windows Defender, controle de conta (UAC) nem no Windows Update" +
            (p.Id == "aggressive" ? ", nem na hibernação ou no CompactOS (compressão do sistema)." : ".");
        return (p.TweakIds.Length, highlights, impact, noTouch);
    }

    /// <summary>Verifica se uma janela ocupa o monitor onde está (jogo em tela cheia/sem bordas).</summary>
    public static bool IsFullscreen(int width, int height, int monitorWidth, int monitorHeight, int tolerance = 8)
    {
        if (width <= 0 || height <= 0 || monitorWidth <= 0 || monitorHeight <= 0) return false;
        tolerance = Math.Clamp(tolerance, 0, 100);
        return width >= monitorWidth - tolerance && height >= monitorHeight - tolerance;
    }

    public static int UsedPercent(long totalBytes, long availableBytes)
    {
        if (totalBytes <= 0 || availableBytes < 0) return 0;
        double used = (1.0 - (double)availableBytes / totalBytes) * 100.0;
        return (int)Math.Clamp(Math.Round(used, MidpointRounding.AwayFromZero), 0, 100);
    }

    /// <summary>Só limpa quando a RAM usada passa do limite (não gasta esforço à toa).</summary>
    public static bool ShouldAutoClean(long totalBytes, long availableBytes, int thresholdPercent)
    {
        if (totalBytes <= 0 || availableBytes < 0) return false;
        thresholdPercent = Math.Clamp(thresholdPercent, 1, 99);
        return UsedPercent(totalBytes, availableBytes) >= thresholdPercent;
    }

    /// <summary>Texto de confirmação mostrado antes de aplicar um preset com vários ajustes.</summary>
    public static string BuildImpactMessage(string presetName, IReadOnlyList<string> items, string note)
    {
        var sb = new StringBuilder();
        int restartCount = items.Count(i => i.Contains("requer reiniciar", StringComparison.OrdinalIgnoreCase));
        sb.AppendLine($"Aplicar o perfil \"{presetName}\"?");
        sb.AppendLine();
        sb.AppendLine($"Serão alterados {items.Count} ajuste(s) do Windows.");
        if (restartCount > 0) sb.AppendLine($"{restartCount} ajuste(s) podem exigir reinício para completar.");
        sb.AppendLine();
        sb.AppendLine("O que vai mudar:");
        foreach (var item in items.Take(12)) sb.AppendLine("  • " + item);
        if (items.Count > 12) sb.AppendLine($"  • ... e mais {items.Count - 12} ajuste(s)");
        sb.AppendLine();
        sb.AppendLine("Segurança: não mexe em Windows Defender, controle de conta (UAC), Windows Update, BIOS nem em drivers.");
        sb.AppendLine("Reversível: os valores originais ficam salvos e você pode usar \"Desfazer última ação\" ou \"Restaurar originais\".");
        if (!string.IsNullOrWhiteSpace(note))
        {
            sb.AppendLine();
            sb.AppendLine(note);
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Linha do histórico persistido (lógica pura para poder ser testada sem WPF).</summary>
    public static string ChangeLine(DateTime when, string name, string detail, bool hasUndo)
    {
        string text = $"{when:dd/MM HH:mm} \u00B7 {(string.IsNullOrWhiteSpace(name) ? "Alteração" : name)}";
        string trimmed = (detail ?? "").Trim();
        if (trimmed.Length > 0) text += " \u00B7 " + (trimmed.Length > 90 ? trimmed[..90] + "…" : trimmed);
        if (!hasUndo) text += " \u00B7 sem desfazer automático";
        return text;
    }
}
