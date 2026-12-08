using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PurgeX;

public sealed record BenchRun(DateTime Date, double? Multi, double? Single, bool Sustained, string Cpu);

/// <summary>Resultado dos benchmarks de jogo (Test = "gpu", "sim" ou "mem"). Score é usado para a barra do histórico.</summary>
public sealed record BenchRecord(DateTime Date, string Test, double Score, string Summary);

public sealed class TweakSnapshot
{
    public string Name { get; set; } = "";
    public DateTime When { get; set; }
    public Dictionary<string, bool> States { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Uma ação do Otimizador que pode ser desfeita isoladamente (estado dos ajustes antes da mudança).</summary>
public sealed class AppActionLogEntry
{
    public DateTime When { get; set; } = DateTime.Now;
    public string Action { get; set; } = "";
    public string Result { get; set; } = ""; // ok/falha/info
}

public sealed class TweakActionRecord
{
    public DateTime When { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Estado ligado/desligado de cada ajuste logo antes da ação.</summary>
    public Dictionary<string, bool> States { get; set; } = new();
    /// <summary>Cópia dos valores originais antes da ação, para não perder o "Restaurar originais".</summary>
    public Dictionary<string, string?> Backup { get; set; } = new();
    // Antes x Depois (métricas leves, opcionais para registros antigos)
    public double RamUsedGbBefore { get; set; }
    public double RamUsedGbAfter { get; set; }
    public double RamTotalGb { get; set; }
    public int ProcessCountBefore { get; set; }
    public int ProcessCountAfter { get; set; }
}

/// <summary>
/// Uma mudança feita pelo PURGEX, guardada para histórico, relatório e "Restaurar tudo".
/// Não guarda delegates: o tipo de desfazer está em <see cref="UndoKind"/> e os dados em <see cref="Backup"/>.
/// </summary>
public sealed class ChangeRecord
{
    public DateTime When { get; set; }
    /// <summary>Tweak | Startup | ComDb | Driver | Usb | Cleanup | Oc | App | Lighting | System.</summary>
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public string Detail { get; set; } = "";
    /// <summary>TweakBackup | StartupRemoved | ComDbBackup | MakerDrivers | RebootOrOcReset | "" (irreversível).</summary>
    public string UndoKind { get; set; } = "";
    public Dictionary<string, string?> Backup { get; set; } = new();
    public byte[]? BinaryBackup { get; set; }
}

/// <summary>Aviso de hardware já mostrado ao usuário (fica só neste PC e entra no relatório).</summary>
public sealed class AlertRecord
{
    public DateTime When { get; set; }
    public string Kind { get; set; } = "";
    public string Message { get; set; } = "";
    public string Value { get; set; } = "";
}

/// <summary>Programa extra que abre antes do jogo (ex.: ferramenta de comando/monitoramento) e pode fechar junto com ele.</summary>
public sealed class HelperProgram
{
    public string Path { get; set; } = "";
    public string Args { get; set; } = "";
    public bool CloseWithGame { get; set; } = true;
    public string Display => System.IO.Path.GetFileName(Path) + (string.IsNullOrWhiteSpace(Args) ? "" : " " + Args);
}

/// <summary>Perfil de um jogo na aba PURGEX JOGOS: desempenho, argumentos de gráficos e programas auxiliares.</summary>
public sealed class GameProfile
{
    public string Priority { get; set; } = "normal";   // normal | above | high
    public bool HighPerfPlan { get; set; }
    public bool GpuHigh { get; set; }
    public bool DisableFso { get; set; }
    public string? ExePath { get; set; }
    public string WinMode { get; set; } = "default";   // default | full | borderless | window
    public string Res { get; set; } = "default";       // default | 1280x720 | 1920x1080 | 2560x1440 | 3840x2160
    public int Hz { get; set; }                        // 0 = não definir
    public string Style { get; set; } = "source";      // source | unity | unreal
    public string Extra { get; set; } = "";
    public List<HelperProgram> Helpers { get; set; } = new();
}

/// <summary>Jogo adicionado à mão (qualquer .exe).</summary>
public sealed class CustomGame
{
    public string Name { get; set; } = "";
    public string Exe { get; set; } = "";
    public string Args { get; set; } = "";
}

/// <summary>Configurações em %AppData%\PurgeX. A chave da API é cifrada com DPAPI (só este usuário do Windows a lê).</summary>
public sealed class AppSettings
{
    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PurgeX");
    private static string FilePath => Path.Combine(Folder, "settings.json");

    public string? HowManyFpsKeyProtected { get; set; }

    // PURGEX BENCH: últimos resultados (mais recente primeiro)
    public List<BenchRun> BenchRuns { get; set; } = new();
    public List<BenchRecord> BenchRecords { get; set; } = new();

    // PURGEX OTIMIZA: valores originais dos ajustes do Windows antes da primeira alteração ("<ausente>" = não existia)
    public Dictionary<string, string?> TweakBackup { get; set; } = new();
    /// <summary>Últimas ações do Otimizador, para desfazer apenas a mais recente.</summary>
    public List<TweakActionRecord> ActionHistory { get; set; } = new();
    public List<AppActionLogEntry> AppActionLog { get; set; } = new();
    public List<string> FavoriteGames { get; set; } = new();
    public List<TweakSnapshot> TweakSnapshots { get; set; } = new();
    /// <summary>ComDB original (reservas de números COM) antes da primeira "liberação".</summary>
    public byte[]? ComDbBackup { get; set; }
    /// <summary>Programas de inicialização removidos, para "Restaurar removidos".</summary>
    public List<StartupBackup> StartupRemoved { get; set; } = new();
    /// <summary>Histórico persistido de mudanças (também alimenta o relatório e o "Restaurar tudo").</summary>
    public List<ChangeRecord> Changes { get; set; } = new();

    // Alertas de hardware: tudo local, sem envio para a internet.
        // Alertas de hardware: tudo local, sem envio para a internet.
    public bool HardwareAlerts { get; set; } = true;
    public bool NotifyActionResults { get; set; } = true;
    public bool NotifyDevices { get; set; } = true;

    // Relatório semanal automático (local)
    public bool WeeklyReportEnabled { get; set; } = false;
    public DateTime? LastWeeklyReportUtc { get; set; }
    public string? LastWeeklyReportPath { get; set; }

    // Limpeza agendada segura (local)
    public bool ScheduledCleanupEnabled { get; set; } = false;
    public string ScheduledCleanupFrequency { get; set; } = "Weekly"; // Daily | Weekly
    public DateTime? LastScheduledCleanupUtc { get; set; }

    // Modo Jogo automático
    // Modo leve / alertas do pr\u00f3prio app
    public bool LightModeWhenMinimized { get; set; } = true;
    public bool AlertHighCpuUsage { get; set; } = true;

    // Acessibilidade
    public double UiFontScale { get; set; } = 1.0; // 1.0, 1.15, 1.3
    public bool HighContrastMode { get; set; } = false;

    public bool AutoGameModeEnabled { get; set; } = false;
    public List<string> AutoGameModeProcesses { get; set; } = new();
    public int TempAlertC { get; set; } = 90;
    public int DiskMinFreeGb { get; set; } = 15;
    public int RamHighPercent { get; set; } = 85;
    public int CpuHotC { get; set; } = 85;
    public int GpuHotC { get; set; } = 82;
    public DateTime? LastWheaCheckUtc { get; set; }
    public DateTime? LastWheaAlertUtc { get; set; }
    public DateTime? LastTempAlertUtc { get; set; }
    // Dados locais de tendências (RAM / hardware) — para gráficos de 7 dias.
    public List<AlertRecord> AlertHistory { get; set; } = new();

    // PURGEX JOGOS
    public Dictionary<string, GameProfile> GameProfiles { get; set; } = new();
    public List<CustomGame> CustomGames { get; set; } = new();

    // Otimização automática em segundo plano (opt-in): apenas limpeza segura de memória.
    public bool AutoCleanMemory { get; set; }
    public int AutoCleanMemoryMinutes { get; set; } = 5;
    public int AutoCleanRamThresholdPercent { get; set; } = 70;
    public DateTime? LastAutoOptimizeUtc { get; set; }
    public string? LastAutoOptimizeSummary { get; set; }

    /// <summary>URL da release usada pela página Atualizações. Vazio desativa a consulta.</summary>
    public string UpdateFeedUrl { get; set; } = CoreLogic.DefaultUpdateFeedUrl;
    /// <summary>True quando o usuário escolheu o feed na interface (essa escolha vence o padrão do build).</summary>
    public bool UpdateFeedConfigured { get; set; }
    public bool AutoCheckUpdates { get; set; } = true;
    public int UpdateCheckIntervalHours { get; set; } = 24;
    public bool UpdateNotify { get; set; } = true;
    public string? LastUpdateNotifiedTag { get; set; }
    public DateTime? LastUpdateCheckUtc { get; set; }
    /// <summary>Última tentativa de checagem falhou (evita que o cartão mostre "em dia" após erro de rede).</summary>
    public bool LastUpdateCheckFailed { get; set; }
    public string? LastUpdateTag { get; set; }
    public string? LastUpdateNotes { get; set; }
    public string? LastSeenAppVersion { get; set; }
    /// <summary>Pasta com pacotes PurgeX-v*; vazio = detectar automaticamente.</summary>
    public string LocalPackagesRoot { get; set; } = "";
    /// <summary>A opção de pacote local é manual: só aparece habilitada quando o usuário ativa.</summary>
    public bool EnableLocalUpdates { get; set; }
    public DateTime? FirstRunUtc { get; set; }

    // Resumo "última ação" exibido no Dashboard (somente leitura; não altera regras)
    /// <summary>Descrição da última ação relevante registrada (limpeza, otimização, verificação).</summary>
    public string? LastActionText { get; set; }
    public DateTime? LastActionUtc { get; set; }
    public void RecordLastAction(string text)
    {
        LastActionText = text;
        LastActionUtc = DateTime.UtcNow;
    }

    // Aparência
    /// <summary>Tema visual: "dark" (padrão) ou "warm".</summary>
    public string ThemePreference { get; set; } = "dark";
    public string AccentPreference { get; set; } = "red";
    /// <summary>Conteúdo centralizado numa largura confortável em telas largas/maximizadas.</summary>
    public bool FramedContent { get; set; } = true;
    /// <summary>Listas de ajustes mostram só o título e o interruptor, sem descrição/efeito/status.</summary>
    public bool CompactTweaks { get; set; }
    /// <summary>Menu lateral permanecer em ícones depois de escolher uma página.</summary>
    /// <summary>Reduz animações/efeitos visuais para deixar o app mais leve.</summary>
    public bool PerformanceMode { get; set; }
    /// <summary>Menu lateral permanecer em ?cones depois de escolher uma página.</summary>
    public bool SidebarCollapsed { get; set; }
    /// <summary>Estado aberto/fechado das categorias do menu lateral (chave = nome do ToggleButton do grupo).</summary>
    public Dictionary<string, bool> SidebarGroupExpanded { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Libera ações com efeito permanente ou de alto impacto (BIOS, drivers, OC, stress).</summary>
    public bool AdvancedMode { get; set; }
    /// <summary>Usuário dispensou o checklist de primeiros passos no dashboard.</summary>
    public bool OnboardingChecklistDismissed { get; set; }

    // Overlay
    public string OverlayCorner { get; set; } = "TL";
    public string OverlayLayout { get; set; } = "default";
    public double OverlayScale { get; set; } = 1.0;
    /// <summary>Opacidade do fundo do OSD (0,45 a 0,95). Quanto menor, mais discreto sobre o jogo.</summary>
    public double OverlayOpacity { get; set; } = 0.78;
    /// <summary>Intervalo de atualização do OSD em milissegundos.</summary>
    public int OverlayRefreshMs { get; set; } = 500;
    /// <summary>Itens escolhidos para o overlay (chaves de OverlayMetrics); null = padrão.</summary>
    public List<string>? OverlayItems { get; set; }
    /// <summary>Perfis de overlay por processo/jogo (chave = ProcessName).</summary>
    public Dictionary<string, OverlayProfile>? OverlayProfiles { get; set; }
    /// <summary>Aplica perfil de overlay automaticamente quando o jogo/app em primeiro plano muda.</summary>
    public bool OverlayAutoProfile { get; set; } = true;
    /// <summary>Sugere perfil Jogos quando um app em tela cheia é detectado (opt-in, nunca automático).</summary>
    public bool SuggestGameProfile { get; set; } = false;
    /// <summary>Cria snapshot automático antes de aplicar perfil de otimização.</summary>
    public bool AutoSnapshotBeforeProfile { get; set; } = false;

    /// <summary>Último perfil de otimização selecionado na Visão Geral.</summary>
    public string SelectedOptimizationProfile { get; set; } = "normal";
    /// <summary>IDs do perfil personalizado "Meu perfil" (quando existir).</summary>
    public List<string>? CustomOptimizationProfileIds { get; set; }
    /// <summary>Ações rápidas fixadas na Visão Geral (ids: cleanram, profile_games, export_report, undo, checkupdate, optimize).</summary>
    public List<string>? QuickActions { get; set; }

    [System.Text.Json.Serialization.JsonIgnore] // nunca gravar a chave em texto puro
    public string? HowManyFpsKey
    {
        get
        {
            if (string.IsNullOrEmpty(HowManyFpsKeyProtected)) return null;
            try
            {
                var bytes = ProtectedData.Unprotect(Convert.FromBase64String(HowManyFpsKeyProtected), null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch { return null; }
        }
        set
        {
            HowManyFpsKeyProtected = string.IsNullOrWhiteSpace(value)
                ? null
                : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value.Trim()), null, DataProtectionScope.CurrentUser));
        }
    }

    private static bool _quarantineAttempted;

    /// <summary>Aviso da primeira leitura: arquivo corrompido foi separado e o app usou valores padrão.</summary>
    public static string LoadIssue { get; private set; } = "";

    /// <summary>
    /// Instalação nova: não havia settings.json antes desta leitura. Fica só em memória —
    /// abrir páginas não grava nada; a marcação de "onboarding visto" acontece só por ação do usuário.
    /// </summary>
    public static bool FreshInstall { get; private set; }

    public static AppSettings Load()
    {
        FreshInstall = !File.Exists(FilePath);
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath));
                if (s == null) throw new JsonException("settings.json vazio.");
                Normalize(s);
                return s;
            }
        }
        catch (Exception ex)
        {
            // Antes isto caía silenciosamente no "novo AppSettings": perfis, histórico e backups desapareciam sem aviso.
            LoadIssue = "configuração corrompida";
            QuarantineSettings();
            ErrorLog.Append("AppSettings.Load", ex);
        }
        return new AppSettings();
    }

    private static void Normalize(AppSettings s)
    {
        // Um settings.json antigo (ou editado à mão) pode trazer listas nulas.
        s.BenchRuns ??= new();
        s.BenchRecords ??= new();
        s.TweakBackup ??= new();
        s.ActionHistory ??= new();
        s.AppActionLog ??= new();
        s.FavoriteGames ??= new();
        s.TweakSnapshots ??= new();
        s.StartupRemoved ??= new();
        s.Changes ??= new();
        s.AlertHistory ??= new();
        s.GameProfiles ??= new();
        s.CustomGames ??= new();
        s.SidebarGroupExpanded = s.SidebarGroupExpanded == null
            ? new(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, bool>(s.SidebarGroupExpanded, StringComparer.OrdinalIgnoreCase);
    }

    private static void QuarantineSettings()
    {
        if (_quarantineAttempted) return;
        _quarantineAttempted = true;
        try
        {
            string dest = FilePath + ".invalid." + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            File.Move(FilePath, dest);
            string prefix = Path.GetFileName(FilePath) + ".invalid.";
            foreach (string old in Retention.SelectQuarantinesToDelete(
                         Directory.GetFiles(Folder, prefix + "*"), Retention.QuarantineKeep))
            {
                try { File.Delete(old); } catch { }
            }
        }
        catch
        {
            try { File.Delete(FilePath); } catch { }
        }
    }

    public void AddActionLog(string action, string result)
    {
        AppActionLog ??= new();
        AppActionLog.Add(new AppActionLogEntry { When = DateTime.Now, Action = action ?? "", Result = result ?? "" });
        if (AppActionLog.Count > 50) AppActionLog.RemoveRange(0, AppActionLog.Count - 50);
        Save();
    }

    public void Save()
    {
        // Escreve num arquivo temporário e troca de uma vez: se o app fechar no meio, o settings.json anterior continua íntegro.
        CoreLogic.AtomicWriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Marca o cartão inicial como visto. Chamado só depois de uma ação do usuário.</summary>
    public void MarkOnboardingSeen()
    {
        FirstRunUtc ??= DateTime.UtcNow;
        Save();
    }
}

public sealed class OverlayProfile
{
    public string Corner { get; set; } = "TL";
    public string Layout { get; set; } = "default";
    public double Scale { get; set; } = 1.0;
    public double Opacity { get; set; } = 0.78;
    public int RefreshMs { get; set; } = 500;
    public List<string>? Items { get; set; }
}