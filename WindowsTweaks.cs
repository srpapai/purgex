using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PurgeX;

/// <summary>
/// Ajuste do Windows para jogos: lê o estado atual, aplica e guarda o valor original (em AppSettings.TweakBackup)
/// na primeira vez que é alterado, para "Restaurar originais" desfazer tudo.
/// Só ajustes documentados e reversíveis; nada que reduza a segurança (Defender, VBS/HVCI, UAC, Windows Update).
/// </summary>
public sealed class Tweak : INotifyPropertyChanged
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string Effect { get; init; } = "";
    public bool NeedsRestart { get; init; }
    /// <summary>Grupo para a UI: "Jogos" (PURGEX OTIMIZA) ou "Limpeza" (telemetria/serviços/recursos).</summary>
    public string Category { get; init; } = "Jogos";
    /// <summary>Impacto percebido: Baixo, Médio.</summary>
    public string Impact { get; init; } = "Baixo";
    /// <summary>Tweak avançado: exige aviso/confirmação extra e é explicado com mais cuidado.</summary>
    public bool IsAdvanced { get; init; }
    /// <summary>Explicação simples do risco/impacto para iniciantes (usada quando IsAdvanced=true).</summary>
    public string AdvancedNote { get; init; } = "";
    internal Func<bool?> Read { get; init; } = () => null;
    /// <summary>Recursos do DISM que este ajuste lê. Usado para pré-carregá-los em paralelo.</summary>
    internal string[] Features { get; init; } = Array.Empty<string>();
    internal Action<bool, AppSettings> Write { get; init; } = (_, _) => { };
    internal Action<AppSettings> Restore { get; init; } = _ => { };

    private bool _isOn;
    public bool IsOn { get => _isOn; set { _isOn = value; Changed(nameof(IsOn)); } }
    private string _status = "";
    public string Status { get => _status; set { _status = value; Changed(nameof(Status)); } }
    public string Badge => NeedsRestart ? "REQUER REINICIAR" : "";
    public string RestartBadge => NeedsRestart ? "Pode pedir reinício" : "Sem reinício";
    public string ImpactBadge => $"Impacto {Impact.ToLower()}";
    public string SafetyBadge => IsAdvanced ? "Avançado · Reversível" : "Seguro · Reversível";
    public string AdvancedBadge => IsAdvanced ? "Avançado" : "";

    public void Refresh() => IsOn = Read() ?? false;

    private void Changed(string p) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
    public event PropertyChangedEventHandler? PropertyChanged;
}

public static class WindowsTweaks
{
    private const string HighPerformance = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

    /// <summary>
    /// Specs que viraram alias dos ajustes legados gamedvr/mouse: seguem no catálogo, mas fora da lista exibida.
    /// </summary>
    private static bool IsDuplicateHiddenSpec(string id) =>
        id.Equals("game_dvr_off", StringComparison.OrdinalIgnoreCase) ||
        id.Equals("mouse_no_accel", StringComparison.OrdinalIgnoreCase);

    public static List<Tweak> All()
    {
        var list = new List<Tweak>
        {
        new Tweak
        {
            Id = "power", Title = "Plano de energia: Alto desempenho",
            Description = "Mantém a CPU pronta para subir o clock na hora, sem economia agressiva de energia.",
            Effect = "Menos engasgos e 1% low melhor em alguns jogos. Em notebooks gasta mais bateria.",
            Read = () => ActiveScheme()?.Equals(HighPerformance, StringComparison.OrdinalIgnoreCase),
            Write = (on, s) =>
            {
                if (!s.TweakBackup.ContainsKey("power")) s.TweakBackup["power"] = ActiveScheme();
                if (on)
                {
                    // Alguns PCs vêm sem o plano listado: duplicar o modelo padrão o recria com o mesmo GUID.
                    if (!PowerCfg("/list").Contains(HighPerformance, StringComparison.OrdinalIgnoreCase))
                        PowerCfg($"-duplicatescheme {HighPerformance} {HighPerformance}");
                    PowerCfg($"/setactive {HighPerformance}");
                }
                else if (s.TweakBackup["power"] is string prev && !prev.Equals(HighPerformance, StringComparison.OrdinalIgnoreCase))
                    PowerCfg($"/setactive {prev}");
                else PowerCfg("/setactive 381b4222-f694-41f0-9685-ff5bb260df2e"); // Equilibrado
            },
            Restore = s => { if (s.TweakBackup.GetValueOrDefault("power") is string prev) PowerCfg($"/setactive {prev}"); },
        },
        RegTweak("gamemode", "Modo de Jogo",
            "Dá prioridade ao jogo e evita que o Windows Update instale ou reinicie durante a partida.",
            "Recomendado ligado (é o padrão do Windows 11).",
            Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", on: 1, off: 0, absentMeansOn: true),
        new Tweak
        {
            Id = "gamedvr", Title = "Desativar gravação em segundo plano (Game DVR)",
            Description = "Desliga a captura contínua do Xbox Game Bar, que grava os últimos minutos de jogo o tempo todo.",
            Effect = "Recupera alguns FPS e reduz uso de GPU/disco. Você perde o \"gravar o que aconteceu\" do Game Bar.",
            Read = () => (ReadDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled") ?? 1) == 0 &&
                         (ReadDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled") ?? 1) == 0,
            Write = (on, s) =>
            {
                SetDword(s, "gamedvr.a", Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", on ? 0 : 1);
                SetDword(s, "gamedvr.b", Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", on ? 0 : 1);
            },
            Restore = s =>
            {
                RestoreDword(s, "gamedvr.a", Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled");
                RestoreDword(s, "gamedvr.b", Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled");
            },
        },
        RegTweak("hags", "Agendamento de GPU acelerado por hardware",
            "A própria placa de vídeo gerencia sua fila de trabalho, em vez da CPU.",
            "Necessário para o Frame Generation do DLSS 3/4. Pode reduzir latência. Requer GPU e driver compatíveis.",
            Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", on: 2, off: 1,
            absentMeansOn: false, needsRestart: true),
        new Tweak
        {
            Id = "windowed", Title = "Otimizações para jogos em janela",
            Description = "Faz jogos DirectX 10/11 em janela ou \"sem bordas\" usarem o modelo de apresentação moderno (flip).",
            Effect = "Menor latência e suporte a VRR/G-Sync em janela. Recurso do Windows 11.",
            Read = () => DxSettings().GetValueOrDefault("SwapEffectUpgradeEnable") == "1",
            Write = (on, s) =>
            {
                if (!s.TweakBackup.ContainsKey("windowed"))
                    s.TweakBackup["windowed"] = Registry.CurrentUser.OpenSubKey(DxPath)?.GetValue("DirectXUserGlobalSettings") as string ?? "<ausente>";
                var d = DxSettings();
                d["SwapEffectUpgradeEnable"] = on ? "1" : "0";
                using var k = Registry.CurrentUser.CreateSubKey(DxPath);
                k.SetValue("DirectXUserGlobalSettings", string.Concat(d.Select(kv => $"{kv.Key}={kv.Value};")));
            },
            Restore = s =>
            {
                if (s.TweakBackup.GetValueOrDefault("windowed") is not string prev) return;
                using var k = Registry.CurrentUser.CreateSubKey(DxPath);
                if (prev == "<ausente>") k.DeleteValue("DirectXUserGlobalSettings", false);
                else k.SetValue("DirectXUserGlobalSettings", prev);
            },
        },
        new Tweak
        {
            Id = "mouse", Title = "Desligar aceleração do mouse",
            Description = "Desmarca \"Aprimorar precisão do ponteiro\": o cursor anda sempre a mesma distância para o mesmo movimento.",
            Effect = "Não muda FPS, mas deixa a mira consistente em jogos de tiro.",
            Read = () => ReadString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseSpeed") == "0",
            Write = (on, s) =>
            {
                foreach (var n in new[] { "MouseSpeed", "MouseThreshold1", "MouseThreshold2" })
                    if (!s.TweakBackup.ContainsKey($"mouse.{n}")) s.TweakBackup[$"mouse.{n}"] = ReadString(Registry.CurrentUser, @"Control Panel\Mouse", n);
                var v = on ? new[] { "0", "0", "0" } : new[] { "1", "6", "10" }; // padrão do Windows
                ApplyMouse(v);
            },
            Restore = s =>
            {
                if (!s.TweakBackup.ContainsKey("mouse.MouseSpeed")) return;
                ApplyMouse(new[] { "MouseSpeed", "MouseThreshold1", "MouseThreshold2" }
                    .Select(n => s.TweakBackup.GetValueOrDefault($"mouse.{n}") ?? "0").ToArray());
            },
        },
        // ------------------------------------------------------------------ LIMPEZA: telemetria e sugestões (reversível, backup no registro)
        RegTweakCat("telemetry", "Limpeza", "Desativar telemetria do Windows (Connected User Experiences)",
            "Impede o Windows de enviar dados de uso e diagnóstico para a Microsoft.",
            "Reduz tráfego em segundo plano e coleta de dados. Alguns recursos de diagnóstico param de funcionar.",
            Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", on: 0, off: 1, absentMeansOn: false, needsRestart: true),
        RegTweakCat("advertising", "Limpeza", "Desativar ID de publicidade",
            "Impede que apps usem um identificador único para anúncios personalizados.",
            "Sem anúncios personalizados; apps podem mostrar anúncios genéricos.",
            Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", on: 0, off: 1, absentMeansOn: true),
        RegTweakCat("consumer", "Limpeza", "Desativar sugestões e apps recomendados",
            "Desliga \"Sugestões do Windows\", \"Finalizar configuração\" e instalação automática de apps sugeridos.",
            "Menu Iniciar e Configurações ficam mais limpos. Não remove apps já instalados.",
            Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", on: 1, off: 0, absentMeansOn: false),
        RegTweakCat("activity", "Limpeza", "Desativar histórico de atividades",
            "Impede o Windows de registrar o histórico de apps e arquivos (Linha do Tempo).",
            "Privacidade maior; a Linha do Tempo deixa de mostrar histórico.",
            Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", on: 0, off: 1, absentMeansOn: true),
        RegTweakCat("tips", "Limpeza", "Desativar dicas e notificações de sugestão",
            "Desliga dicas, truques e sugestões que aparecem como notificações.",
            "Menos interrupções; você perde dicas de recursos novos.",
            Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled", on: 0, off: 1, absentMeansOn: true),
        // ------------------------------------------------------------------ SISTEMA: desempenho visual, serviços e recursos legados (reversível)
        RegTweakCat("visualfx", "Sistema", "Desempenho visual (desativar animações)",
            "Ajusta o Windows para \"Melhor desempenho\": desliga animações, sombras e transparências.",
            "Interface mais rápida, principalmente em PCs modestos. Visual menos moderno.",
            Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", on: 2, off: 1, absentMeansOn: false),
        // ------------------------------------------------------------------ SISTEMA: serviços em segundo plano (reversível)
        ServiceTweak("svc_diagtrack", "Sistema", "Desativar serviço de telemetria (DiagTrack)",
            "Para o serviço \"Experiências do Usuário Conectado e Telemetria\".",
            "Menos coleta de dados e menos disco/CPU em segundo plano.", "DiagTrack", disableRecommended: true),
        ServiceTweak("svc_dmwappush", "Sistema", "Desativar serviço de push de telemetria (dmwappushservice)",
            "Para o serviço de roteamento de mensagens de telemetria WAP.",
            "Complementa o DiagTrack.", "dmwappushservice", disableRecommended: true),
        ServiceTweak("svc_wer", "Sistema", "Desativar relatório de erros do Windows (WerSvc)",
            "Para o serviço que envia relatórios de travamento para a Microsoft.",
            "Evita uploads em segundo plano. Você perde o envio automático de relatórios de erro.", "WerSvc", disableRecommended: false,
            isAdvanced: true, advancedNote: "Avançado: o Windows deixará de enviar relatórios automáticos de erros. Você pode reativar depois."),
        ServiceTweak("svc_xbox", "Sistema", "Desativar serviços do Xbox (XblAuthManager, XblGameSave, XboxNetApiSvc)",
            "Para os serviços do Xbox no PC. Só use se não joga jogos da Microsoft Store/Xbox.",
            "Libera recursos. Jogos da Xbox/Microsoft Store podem parar de funcionar.", "XblAuthManager", disableRecommended: false, extraServices: new[] { "XblGameSave", "XboxNetApiSvc" },
            isAdvanced: true, advancedNote: "Avançado: pode impedir jogos e apps da Microsoft Store/Xbox de funcionar corretamente. Reversível em \"Restaurar padrão dos ajustes\"."),
        ServiceTweak("svc_maps", "Sistema", "Desativar serviço de mapas offline (MapsBroker)",
            "Para o serviço de download/atualização de mapas offline.",
            "Útil se você não usa o app Mapas do Windows.", "MapsBroker", disableRecommended: false),
        ServiceTweak("svc_remote", "Sistema", "Desativar Registro Remoto (RemoteRegistry)",
            "Para o serviço que permite edição remota do registro.",
            "Reduz superfície de ataque em rede. Não afeta uso local.", "RemoteRegistry", disableRecommended: true,
            isAdvanced: true, advancedNote: "Avançado: desativa o Registro Remoto. Normalmente seguro em PC doméstico, mas pode afetar suporte remoto ou ferramentas de rede. Reversível."),
        // ------------------------------------------------------------------ SISTEMA: recursos opcionais legados
        FeatureTweak("feat_smb1", "Sistema", "Desativar SMB 1.0 (protocolo antigo)",
            "Remove o recurso opcional \"SMB 1.0/CIFS File Sharing Support\".",
            "Recomendado: SMB1 é inseguro e usado por ransomware (EternalBlue). Pode afetar NAS antigos.", "SMB1Protocol", needsRestart: true,
            isAdvanced: true, advancedNote: "Avançado: recomendado por segurança, mas pode impedir acesso a NAS/impressoras muito antigos que só usam SMB1. Reversível (pode pedir reinício)."),
        FeatureTweak("feat_telnet", "Sistema", "Desativar Telnet e TFTP (clientes legados)",
            "Remove os recursos opcionais TelnetClient e TFTP.",
            "Reduz superfície de ataque; raramente usados hoje.", "TelnetClient", needsRestart: false, extraFeatures: new[] { "TFTP" },
            isAdvanced: true, advancedNote: "Avançado: remove clientes Telnet/TFTP. Raramente necessários hoje; pode afetar ferramentas de rede antigas. Reversível."),
        FeatureTweak("feat_ie", "Sistema", "Desativar Internet Explorer 11 (recurso opcional)",
            "Remove o recurso opcional do Internet Explorer 11.",
            "IE11 é descontinuado; Edge o substitui. Pode afetar sistemas legados.", "Internet-Explorer-Optional-amd64", needsRestart: true,
            isAdvanced: true, advancedNote: "Avançado: remove o componente IE11. Pode afetar sistemas/portais legados que dependem dele. Reversível (pode pedir reinício)."),
        // ------------------------------------------------------------------ OTIMIZAÇÃO: apps em segundo plano
        RegTweakCat("backgroundapps", "Jogos", "Desativar apps em segundo plano (UWP)",
            "Impede que apps da Microsoft Store rodem em segundo plano.",
            "Economiza CPU, RAM e bateria. Notificações e atualizações em segundo plano podem parar.",
            Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", on: 1, off: 0, absentMeansOn: false),
        // ------------------------------------------------------------------ LIMPEZA/ESPAÇO: hibernação e CompactOS
        new Tweak
        {
            Id = "hibernation", Title = "Desativar hibernação (libera hiberfil.sys)",
            Description = "Desliga a hibernação e remove o arquivo hiberfil.sys do disco.",
            Effect = "Libera espaço igual à RAM (ex.: 16 GB). Você perde a hibernação (suspender para disco).",
            NeedsRestart = false, Category = "Jogos",
            Read = () => !File.Exists(@"C:\hiberfil.sys"),
            Write = (disable, s) =>
            {
                if (!s.TweakBackup.ContainsKey("hibernation")) s.TweakBackup["hibernation"] = File.Exists(@"C:\hiberfil.sys") ? "on" : "off";
                RunProcess("powercfg.exe", disable ? "/h off" : "/h on");
            },
            Restore = s => RunProcess("powercfg.exe", s.TweakBackup.GetValueOrDefault("hibernation")?.ToString() == "on" ? "/h on" : "/h off"),
        },
        new Tweak
        {
            Id = "compactos", Title = "Compactar o SO (CompactOS)",
            Description = "Compacta os arquivos do Windows com algoritmo XPRESS (como o \"Compactar SO\" do Windows).",
            Effect = "Libera alguns GB no disco do sistema. Uso de CPU um pouco maior ao ler arquivos do SO.",
            NeedsRestart = false, Category = "Jogos",
            Read = () => CompactOsQuery(),
            Write = (enable, s) =>
            {
                if (!s.TweakBackup.ContainsKey("compactos")) s.TweakBackup["compactos"] = CompactOsQuery() ? "on" : "off";
                RunProcess("compact.exe", enable ? "/compactos:always" : "/compactos:never");
            },
            Restore = s => RunProcess("compact.exe", s.TweakBackup.GetValueOrDefault("compactos")?.ToString() == "on" ? "/compactos:always" : "/compactos:never"),
        },
        };

        // Catálogo puro em CoreLogic: mesma lista da Otimização, validada pelos testes sem tocar registro.
        // game_dvr_off e mouse_no_accel continuam registrados como aliases, mas não aparecem na UI:
        // os ajustes canônicos gamedvr e mouse já fazem o mesmo trabalho, com backup e restauração próprios.
        foreach (var spec in CoreLogic.OptimizationAdditions)
            if (!IsDuplicateHiddenSpec(spec.Id)) list.Add(BuildTweak(spec));
        return list;
    }

    private static bool CompactOsQuery()
    {
        var o = RunProcess("compact.exe", "/compactos:query");
        return o.Contains("in the Compact state", StringComparison.OrdinalIgnoreCase) ||
               o.Contains("no estado compactado", StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------ ajustes adicionais vindos do catálogo puro
    private static RegistryKey HiveOf(string hive) => hive.Equals("HKLM", StringComparison.OrdinalIgnoreCase)
        ? Registry.LocalMachine
        : Registry.CurrentUser;

    private static object? ReadValue(CoreLogic.TweakValueSpec v)
    {
        using var k = HiveOf(v.Hive).OpenSubKey(v.Path);
        return k?.GetValue(v.Name);
    }

    private static string BackupValue(CoreLogic.TweakValueSpec v) => ReadValue(v) switch
    {
        int i => "D:" + i,
        string s => "S:" + s,
        _ => "<ausente>"
    };

    private static void WriteValue(CoreLogic.TweakValueSpec v, object value)
    {
        using var k = HiveOf(v.Hive).CreateSubKey(v.Path);
        if (value is int i) k.SetValue(v.Name, i, RegistryValueKind.DWord);
        else k.SetValue(v.Name, value.ToString() ?? "", RegistryValueKind.String);
    }

    private static void RestoreValue(AppSettings s, string key, CoreLogic.TweakValueSpec v)
    {
        if (s.TweakBackup.GetValueOrDefault(key) is not string prev) return;
        using var k = HiveOf(v.Hive).CreateSubKey(v.Path);
        if (prev == "<ausente>") k.DeleteValue(v.Name, false);
        else if (prev.StartsWith("D:", StringComparison.Ordinal) && int.TryParse(prev[2..], out int d))
            k.SetValue(v.Name, d, RegistryValueKind.DWord);
        else if (prev.StartsWith("S:", StringComparison.Ordinal))
            k.SetValue(v.Name, prev[2..], RegistryValueKind.String);
    }

    private static Tweak BuildTweak(CoreLogic.TweakSpec spec)
    {
        var values = spec.Values.Select((v, i) => (v, key: $"{spec.Id}.{i}")).ToArray();
        return new Tweak
        {
            Id = spec.Id,
            Title = spec.Title,
            Description = spec.Description,
            Effect = spec.Effect,
            Category = spec.Category,
            NeedsRestart = spec.NeedsRestart,
            IsAdvanced = spec.IsAdvanced,
            AdvancedNote = spec.AdvancedNote,
            Read = () => values.All(x => Equals(ReadValue(x.v), x.v.On)),
            Write = (on, s) =>
            {
                foreach (var x in values)
                {
                    if (!s.TweakBackup.ContainsKey(x.key)) s.TweakBackup[x.key] = BackupValue(x.v);
                    if (on) WriteValue(x.v, x.v.On);
                    else if (x.v.Off is object off) WriteValue(x.v, off);
                    else RestoreValue(s, x.key, x.v);
                }
            },
            Restore = s =>
            {
                foreach (var x in values) RestoreValue(s, x.key, x.v);
            },
        };
    }

    /// <summary>
    /// Chave de backup pertence ao ajuste, inclusive quando veio de um ID antigo (ex.: game_dvr_off.0).
    /// </summary>
    private static bool BackupKeyBelongsTo(string key, Tweak t)
    {
        string prefix = key.Split('.', 2)[0];
        return CoreLogic.CanonicalTweakId(prefix).Equals(t.Id, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Desfaz tudo que foi alterado pelo app e devolve os ajustes que falharam.</summary>
    public static IReadOnlyList<string> RestoreAll(IEnumerable<Tweak> tweaks, AppSettings s)
    {
        var failed = new List<string>();
        var before = new Dictionary<string, string?>(s.TweakBackup);
        foreach (var t in tweaks)
        {
            // Só mexe no que o PURGEX alterou de fato: hibernação/CompactOS têm fallback que desativaria
            // ajustes que nunca foram tocados se entrassem numa restauração genérica.
            // IDs antigos de backup continuam valendo como aliases do ajuste canônico.
            bool touched = before.Keys.Any(k => BackupKeyBelongsTo(k, t));
            if (!touched) continue;
            try
            {
                t.Restore(s);
                foreach (var key in before.Keys.Where(k => BackupKeyBelongsTo(k, t)).ToList())
                    s.TweakBackup.Remove(key);
            }
            catch (Exception ex) { failed.Add($"{t.Title}: {ex.Message}"); }
        }
        s.Save();
        return failed;
    }

    // ------------------------------------------------------------------ registro

    private static Tweak RegTweak(string id, string title, string desc, string effect, RegistryKey hive, string path, string name,
                                  int on, int off, bool absentMeansOn, bool needsRestart = false, string category = "Jogos", string impact = "", bool isAdvanced = false, string advancedNote = "") => new()
    {
        Id = id, Title = title, Description = desc, Effect = effect, NeedsRestart = needsRestart, Category = category,
        Impact = string.IsNullOrEmpty(impact) ? (needsRestart ? "Médio" : "Baixo") : impact,
        IsAdvanced = isAdvanced, AdvancedNote = advancedNote,
        Read = () => (ReadDword(hive, path, name) is int v) ? v == on : absentMeansOn,
        Write = (enable, s) => SetDword(s, id, hive, path, name, enable ? on : off),
        Restore = s => RestoreDword(s, id, hive, path, name),
    };

    // ------------------------------------------------------------------ helpers de categoria (Limpeza)
    private static Tweak RegTweakCat(string id, string category, string title, string desc, string effect,
                                     RegistryKey hive, string path, string name, int on, int off, bool absentMeansOn,
                                     bool needsRestart = false)
        => RegTweak(id, title, desc, effect, hive, path, name, on, off, absentMeansOn, needsRestart, category);

    // ------------------------------------------------------------------ serviços do Windows (sc.exe)
    private static string ServiceQuery(string name)
    {
        try
        {
            var psi = new ProcessStartInfo("sc.exe", $"qc {name}")
            { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi)!;
            string o = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            return o;
        }
        catch { return ""; }
    }
    private static int ServiceStartType(string name)
    {
        // Retorna 2 (auto), 3 (manual), 4 (disabled) ou -1 se não existir/erro.
        var o = ServiceQuery(name);
        var m = System.Text.RegularExpressions.Regex.Match(o, @"START_TYPE\s*:\s*\d+\s+(\w+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!m.Success) return -1;
        return m.Groups[1].Value.ToUpperInvariant() switch { "AUTO_START" => 2, "DEMAND_START" => 3, "DISABLED" => 4, _ => 3 };
    }
    private static bool ServiceExists(string name) => ServiceStartType(name) != -1;
    private static void ServiceSetStart(string name, int startType)
    {
        string v = startType switch { 2 => "auto", 3 => "demand", 4 => "disabled", _ => "demand" };
        RunProcess("sc.exe", $"config {name} start= {v}");
        if (startType == 4) RunProcess("sc.exe", $"stop {name}");
        else RunProcess("sc.exe", $"start {name}");
    }
    private static string RunProcess(string file, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(file, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi)!;
            string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(10000);
            return o;
        }
        catch (Exception ex) { return ex.Message; }
    }

    private static Tweak ServiceTweak(string id, string category, string title, string desc, string effect,
                                      string serviceName, bool disableRecommended, string[]? extraServices = null, bool isAdvanced = false, string advancedNote = "")
    {
        var services = new[] { serviceName }.Concat(extraServices ?? Array.Empty<string>()).ToArray();
        return new Tweak
        {
            Id = id, Title = title, Description = desc, Effect = effect, NeedsRestart = false, Category = category, Impact = "Médio", IsAdvanced = isAdvanced, AdvancedNote = advancedNote,
            Read = () => services.All(s => !ServiceExists(s) || ServiceStartType(s) == 4),
            Write = (disable, s) =>
            {
                foreach (var svc in services)
                {
                    if (!ServiceExists(svc)) continue;
                    if (!s.TweakBackup.ContainsKey($"{id}.{svc}"))
                        s.TweakBackup[$"{id}.{svc}"] = ServiceStartType(svc).ToString();
                    ServiceSetStart(svc, disable ? 4 : int.TryParse(s.TweakBackup[$"{id}.{svc}"]?.ToString(), out int prev) ? prev : 2);
                }
            },
            Restore = s =>
            {
                foreach (var svc in services)
                {
                    if (!ServiceExists(svc)) continue;
                    if (s.TweakBackup.GetValueOrDefault($"{id}.{svc}") is string prev && int.TryParse(prev, out int st))
                        ServiceSetStart(svc, st);
                }
            },
        };
    }

    // ------------------------------------------------------------------ recursos opcionais do Windows (DISM)
    // Cada consulta ao DISM custa ~1 s. Na abertura da página elas são feitas em paralelo uma única vez;
    // depois, um cache de 15 s evita repeti-las. Escrita sempre invalida o cache.
    private static Dictionary<string, bool>? _featureStates;
    private static DateTime _featureStatesAt = DateTime.MinValue;
    private static readonly TimeSpan FeatureStateTtl = TimeSpan.FromSeconds(15);

    private static bool FeatureEnabledFresh(string name)
    {
        var o = RunProcess("dism.exe", $"/online /get-featureinfo /featurename:{name}");
        return CoreLogic.DismFeatureEnabled(o);
    }

    private static bool FeatureEnabled(string name)
    {
        if (_featureStates is null || DateTime.UtcNow - _featureStatesAt > FeatureStateTtl)
            return FeatureEnabledFresh(name); // fora da página, mantém o comportamento de antes
        return _featureStates.TryGetValue(name, out bool enabled) && enabled;
    }

    /// <summary>Pré-carrega todos os recursos usados pelos ajustes em paralelo, antes de ler a página.</summary>
    public static void RefreshFeatureStates(IEnumerable<Tweak> tweaks)
    {
        string[] names = tweaks.SelectMany(t => t.Features)
                               .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (names.Length == 0) return;
        var tasks = names.Select(n => Task.Run(() => new KeyValuePair<string, bool>(n, FeatureEnabledFresh(n))));
        var states = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in Task.WhenAll(tasks).GetAwaiter().GetResult()) states[pair.Key] = pair.Value;
        _featureStates = states;
        _featureStatesAt = DateTime.UtcNow;
    }

    private static void FeatureSet(string name, bool enable)
    {
        RunProcess("dism.exe", $"/online {(enable ? "/enable-feature" : "/disable-feature")} /featurename:{name} /norestart");
        _featureStates = null;
    }
    private static Tweak FeatureTweak(string id, string category, string title, string desc, string effect,
                                      string featureName, bool needsRestart, string[]? extraFeatures = null, bool isAdvanced = false, string advancedNote = "")
    {
        var features = new[] { featureName }.Concat(extraFeatures ?? Array.Empty<string>()).ToArray();
        return new Tweak
        {
            Id = id, Title = title, Description = desc, Effect = effect, NeedsRestart = needsRestart, Category = category, Impact = "Médio", IsAdvanced = isAdvanced, AdvancedNote = advancedNote,
            Features = features,
            Read = () => features.All(f => !FeatureEnabled(f)),
            Write = (disable, s) =>
            {
                foreach (var f in features)
                {
                    if (!s.TweakBackup.ContainsKey($"{id}.{f}"))
                        s.TweakBackup[$"{id}.{f}"] = FeatureEnabled(f) ? "1" : "0";
                    FeatureSet(f, disable ? false : s.TweakBackup[$"{id}.{f}"]?.ToString() == "1");
                }
            },
            Restore = s =>
            {
                foreach (var f in features)
                {
                    if (s.TweakBackup.GetValueOrDefault($"{id}.{f}") is string prev)
                        FeatureSet(f, prev == "1");
                }
            },
        };
    }

    private static int? ReadDword(RegistryKey hive, string path, string name)
    {
        using var k = hive.OpenSubKey(path);
        return k?.GetValue(name) is int v ? v : null;
    }

    private static string? ReadString(RegistryKey hive, string path, string name)
    {
        using var k = hive.OpenSubKey(path);
        return k?.GetValue(name)?.ToString();
    }

    private static void SetDword(AppSettings s, string backupKey, RegistryKey hive, string path, string name, int value)
    {
        if (!s.TweakBackup.ContainsKey(backupKey))
            s.TweakBackup[backupKey] = ReadDword(hive, path, name)?.ToString() ?? "<ausente>";
        using var k = hive.CreateSubKey(path);
        k.SetValue(name, value, RegistryValueKind.DWord);
    }

    private static void RestoreDword(AppSettings s, string backupKey, RegistryKey hive, string path, string name)
    {
        if (s.TweakBackup.GetValueOrDefault(backupKey) is not string prev) return;
        using var k = hive.CreateSubKey(path);
        if (prev == "<ausente>") k.DeleteValue(name, false);
        else k.SetValue(name, int.Parse(prev), RegistryValueKind.DWord);
    }

    private const string DxPath = @"Software\Microsoft\DirectX\UserGpuPreferences";

    /// <summary>"Chave=Valor;Chave=Valor;" → dicionário (o valor pode ter outras opções do usuário, que preservamos).</summary>
    private static Dictionary<string, string> DxSettings()
    {
        var d = new Dictionary<string, string>();
        string raw = Registry.CurrentUser.OpenSubKey(DxPath)?.GetValue("DirectXUserGlobalSettings") as string ?? "";
        foreach (var part in raw.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length == 2) d[kv[0].Trim()] = kv[1].Trim();
        }
        return d;
    }

    private static void ApplyMouse(string[] v)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(@"Control Panel\Mouse"))
        {
            k.SetValue("MouseSpeed", v[0]);
            k.SetValue("MouseThreshold1", v[1]);
            k.SetValue("MouseThreshold2", v[2]);
        }
        // Aplica na hora, sem precisar sair da conta.
        var p = v.Select(int.Parse).ToArray();
        SystemParametersInfo(0x0004 /* SPI_SETMOUSE */, 0, p, 0x01 | 0x02);
    }

    // ------------------------------------------------------------------ plano de energia

    private static string? ActiveScheme()
    {
        var m = System.Text.RegularExpressions.Regex.Match(PowerCfg("/getactivescheme"), @"[0-9a-fA-F\-]{36}");
        return m.Success ? m.Value.ToLowerInvariant() : null;
    }

    private static string PowerCfg(string args)
    {
        try
        {
            var psi = new ProcessStartInfo("powercfg.exe", args)
            {
                RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return "";
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            return output;
        }
        catch (Exception ex)
        {
            try { ErrorLog.Append("PowerCfg" + ": " + args, ex); } catch { }
            return "";
        }
    }

    [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint param, int[] data, uint winIni);
}
