using System.Diagnostics;
using System.IO;
using System.Management;
using System.Text;
using System.Text.Json;

namespace PurgeX;

/// <summary>Tipo de reparo executado pela aba Corrigir erros.</summary>
public enum RepairKind
{
    Command,
    Service,
    Services,
    NetworkAdapters,
    ProblemDevices,
    UsbControllers,
    WindowsUpdate
}

/// <summary>Ferramenta disponível na aba Corrigir erros.</summary>
public sealed record RepairTool(
    string Id,
    string Category,
    string Title,
    string Description,
    string Impact,
    RepairKind Kind,
    string Command = "",
    string[] Targets = null!,
    bool Reversible = false)
{
    public string TargetText => Targets is { Length: > 0 } ? string.Join(", ", Targets) : Command;

    /// <summary>Texto curto do último resultado, mostrado na linha da ferramenta.</summary>
    public string LastStatus { get; set; } = "";
}

/// <summary>Resultado de uma ferramenta executada.</summary>
public sealed record RepairResult(bool Ok, string Message, string Output = "");

/// <summary>Estado de um serviço capturado antes de um reparo.</summary>
public sealed record RepairServiceState(string Name, string StartType, string Status);

/// <summary>Estado de um adaptador de rede capturado antes de um reparo.</summary>
public sealed record RepairAdapterState(string Name, string DeviceId, bool Enabled);

/// <summary>Pasta renomeada durante um reparo (Windows Update).</summary>
public sealed record RepairRename(string From, string To);

/// <summary>Estado necessário para desfazer a última correção.</summary>
public sealed class RepairSnapshot
{
    public DateTime At { get; set; } = DateTime.Now;
    public List<RepairServiceState> Services { get; set; } = new();
    public List<RepairAdapterState> Adapters { get; set; } = new();
    public List<RepairRename> Renames { get; set; } = new();

    public bool IsEmpty => Services.Count == 0 && Adapters.Count == 0 && Renames.Count == 0;
}

/// <summary>
/// Catálogo e execução das ferramentas de conectividade, dispositivos e reparo do Windows.
/// Toda mudança de estado é registrada em %AppData%\PurgeX\repair-undo.json para a tecla R.
/// </summary>
public static class RepairTools
{
    public static string SnapshotPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PurgeX", "repair-undo.json");

    public static IReadOnlyList<RepairTool> Catalog { get; } = new[]
    {
        // ---------------- Conectividade ----------------
        new RepairTool("RenewIp", "Conectividade", "Renovar IP",
            "Libera e renova o endereço IP de todas as conexões ativas.",
            "Cai a conexão por alguns segundos. Sem volta automática.",
            RepairKind.Command, "ipconfig /release && ipconfig /renew"),
        new RepairTool("FlushDns", "Conectividade", "Limpar cache DNS",
            "Descarta nomes resolvidos e força uma consulta nova.",
            "Sem risco; a primeira consulta pode demorar um pouco mais.",
            RepairKind.Command, "ipconfig /flushdns"),
        new RepairTool("ResetWinsock", "Conectividade", "Redefinir Winsock",
            "Recria o catálogo de sockets do Windows.",
            "Requer reiniciar o PC para concluir.",
            RepairKind.Command, "netsh winsock reset"),
        new RepairTool("ResetTcpIp", "Conectividade", "Redefinir TCP/IP",
            "Restaura a configuração da pilha TCP/IP.",
            "Requer reiniciar o PC; endereços estáticos podem ser perdidos.",
            RepairKind.Command, "netsh int ip reset"),
        new RepairTool("RestartNetworkAdapters", "Conectividade", "Reiniciar adaptadores de rede",
            "Desliga e liga Wi-Fi e Ethernet, preservando o estado original.",
            "Cai a rede por instantes. Pode ser desfeito com R.",
            RepairKind.NetworkAdapters, Reversible: true),

        // ---------------- Dispositivos ----------------
        new RepairTool("RestartProblemDevices", "Dispositivos", "Reiniciar dispositivos com erro",
            "Reinicia apenas dispositivos que o Windows marcou com problema.",
            "Pode desconectar momentaneamente o periférico afetado.",
            RepairKind.ProblemDevices),
        new RepairTool("RestartUsbControllers", "Dispositivos", "Reiniciar controladoras USB",
            "Reinicia as controladoras USB para reconhecer dispositivos ausentes.",
            "Mouse, teclado e pendrives podem parar por alguns segundos.",
            RepairKind.UsbControllers),
        new RepairTool("RestartPrintSpooler", "Dispositivos", "Reiniciar spooler de impressão",
            "Reinicia o serviço de impressão e restaura seu estado anterior.",
            "Filas de impressão ativas são canceladas. Pode ser desfeito com R.",
            RepairKind.Service, Targets: new[] { "Spooler" }, Reversible: true),
        new RepairTool("RestartBluetooth", "Dispositivos", "Reiniciar Bluetooth",
            "Reinicia o serviço de suporte a Bluetooth.",
            "Desconecta aparelhos pareados até que se reconectem. Pode ser desfeito com R.",
            RepairKind.Service, Targets: new[] { "BthServ" }, Reversible: true),
        new RepairTool("RestartAudio", "Dispositivos", "Reiniciar áudio",
            "Reinicia os serviços de ponto de extremidade e áudio do Windows.",
            "O som para por instantes. Pode ser desfeito com R.",
            RepairKind.Services, Targets: new[] { "AudioEndpointBuilder", "Audiosrv" }, Reversible: true),

        // ---------------- Reparos do Windows ----------------
        new RepairTool("Sfc", "Windows", "Verificar arquivos do Windows",
            "Executa o verificador de arquivos de sistema (sfc /scannow).",
            "Pode demorar vários minutos; não interrompa o computador.",
            RepairKind.Command, "sfc /scannow"),
        new RepairTool("Dism", "Windows", "Reparar imagem do Windows",
            "Restaura a imagem de componentes com DISM.",
            "Pode demorar vários minutos e precisar de fonte local.",
            RepairKind.Command, "dism /online /cleanup-image /restorehealth"),
        new RepairTool("ResetWindowsUpdate", "Windows", "Reparar Windows Update",
            "Para os serviços de atualização, renomeia SoftwareDistribution e catroot2 e volta a iniciá-los.",
            "O histórico de atualizações é recriado. Pode ser desfeito com R.",
            RepairKind.WindowsUpdate, Reversible: true),
        new RepairTool("ResetStore", "Windows", "Limpar cache da Loja",
            "Abre a limpeza de cache da Microsoft Store.",
            "Fecha a Loja se ela estiver aberta.",
            RepairKind.Command, "wsreset.exe -i"),
        new RepairTool("ScanDisk", "Windows", "Verificar disco do sistema",
            "Faz uma varredura somente leitura do disco do Windows (chkdsk /scan).",
            "Não altera arquivos; pode demorar em discos grandes.",
            RepairKind.Command, "chkdsk C: /scan")
    };

    /// <summary>Carrega o estado da última correção, se houver.</summary>
    public static RepairSnapshot? LoadSnapshot()
    {
        try
        {
            if (!File.Exists(SnapshotPath)) return null;
            return JsonSerializer.Deserialize<RepairSnapshot>(File.ReadAllText(SnapshotPath));
        }
        catch { return null; }
    }

    /// <summary>Grava o estado de forma atômica para não corromper se o app fechar no meio.</summary>
    public static void SaveSnapshot(RepairSnapshot snapshot)
    {
        var dir = Path.GetDirectoryName(SnapshotPath)!;
        Directory.CreateDirectory(dir);
        string tmp = SnapshotPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }));
        if (File.Exists(SnapshotPath)) File.Replace(tmp, SnapshotPath, null);
        else File.Move(tmp, SnapshotPath);
    }

    /// <summary>Apaga o estado depois que a reversão terminou.</summary>
    public static void ClearSnapshot()
    {
        try { if (File.Exists(SnapshotPath)) File.Delete(SnapshotPath); } catch { }
    }

    /// <summary>Executa uma ferramenta e devolve o resultado para a interface.</summary>
    public static async Task<RepairResult> RunAsync(RepairTool tool, RepairSnapshot snapshot,
        IProgress<string>? progress, CancellationToken ct)
    {
        try
        {
            return tool.Kind switch
            {
                RepairKind.Command => await RunCommandAsync(tool.Command, progress, ct).ConfigureAwait(false),
                RepairKind.Service => await RestartServicesAsync(tool.Targets, snapshot, progress, ct).ConfigureAwait(false),
                RepairKind.Services => await RestartServicesAsync(tool.Targets, snapshot, progress, ct).ConfigureAwait(false),
                RepairKind.NetworkAdapters => await RestartAdaptersAsync(snapshot, progress, ct).ConfigureAwait(false),
                RepairKind.ProblemDevices => await RestartProblemDevicesAsync(progress, ct).ConfigureAwait(false),
                RepairKind.UsbControllers => await RestartUsbAsync(progress, ct).ConfigureAwait(false),
                RepairKind.WindowsUpdate => await ResetWindowsUpdateAsync(snapshot, progress, ct).ConfigureAwait(false),
                _ => new RepairResult(false, "Ferramenta desconhecida.")
            };
        }
        catch (OperationCanceledException) { return new RepairResult(false, "Cancelado."); }
        catch (Exception ex) { return new RepairResult(false, ex.Message); }
    }

    /// <summary>Desfaz serviços, adaptadores e pastas capturados na última correção.</summary>
    public static async Task<RepairResult> RevertAsync(RepairSnapshot snapshot,
        IProgress<string>? progress, CancellationToken ct)
    {
        var problems = new List<string>();

        foreach (var s in snapshot.Services)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                progress?.Report($"Restaurando serviço {s.Name} ...");
                await RestoreServiceAsync(s, progress, ct).ConfigureAwait(false);
            }
            catch (Exception ex) { problems.Add($"{s.Name}: {ex.Message}"); }
        }

        foreach (var a in snapshot.Adapters)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                progress?.Report($"Restaurando adaptador {a.Name} ...");
                await SetAdapterAsync(a.DeviceId, a.Enabled, ct).ConfigureAwait(false);
            }
            catch (Exception ex) { problems.Add($"{a.Name}: {ex.Message}"); }
        }

        foreach (var r in snapshot.Renames)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                progress?.Report($"Restaurando pasta {Path.GetFileName(r.From)} ...");
                if (!Directory.Exists(r.From) && Directory.Exists(r.To)) Directory.Move(r.To, r.From);
            }
            catch (Exception ex) { problems.Add($"{Path.GetFileName(r.From)}: {ex.Message}"); }
        }

        return problems.Count == 0
            ? new RepairResult(true, "Estado anterior restaurado.")
            : new RepairResult(false, "Reversão parcial: " + string.Join("; ", problems));
    }

    // ---------------- Prévia (somente leitura) ----------------

    /// <summary>
    /// Lê o estado atual que a ferramenta vai tocar. Usado pela aba antes da confirmação;
    /// nunca grava nada e nunca altera serviços, adaptadores ou pastas.
    /// </summary>
    public static async Task<string> DescribeStateAsync(RepairTool tool, CancellationToken ct)
    {
        try
        {
            switch (tool.Kind)
            {
                case RepairKind.Service:
                case RepairKind.Services:
                {
                    var lines = new List<string>();
                    foreach (string name in tool.Targets)
                    {
                        ct.ThrowIfCancellationRequested();
                        var info = await ReadServiceAsync(name, ct).ConfigureAwait(false);
                        lines.Add(info is null
                            ? $"{name}: não encontrado"
                            : $"{name}: {StatusPt(info.Status)} · {StartPt(info.StartType)}");
                    }
                    return string.Join("\n", lines);
                }
                case RepairKind.NetworkAdapters:
                    return await Task.Run(() => DescribeAdapters(), ct).ConfigureAwait(false);
                case RepairKind.WindowsUpdate:
                    return await DescribeWindowsUpdateAsync(ct).ConfigureAwait(false);
                case RepairKind.ProblemDevices:
                {
                    const string query = "SELECT DeviceID FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0";
                    return await Task.Run(() => $"{CountWmi(query)} dispositivo(s) com erro.", ct).ConfigureAwait(false);
                }
                case RepairKind.UsbControllers:
                {
                    const string query = "SELECT DeviceID FROM Win32_USBController";
                    return await Task.Run(() => $"{CountWmi(query)} controladora(s) USB.", ct).ConfigureAwait(false);
                }
                default:
                    return "Somente leitura: nenhum estado do Windows é alterado por esta ferramenta.";
            }
        }
        catch (OperationCanceledException) { return "Leitura cancelada."; }
        catch (Exception ex) { return "Não foi possível ler o estado atual: " + ex.Message; }
    }

    private static string DescribeAdapters()
    {
        var lines = new List<string>();
        foreach (var adapter in Query("SELECT NetConnectionID, Name, NetEnabled FROM Win32_NetworkAdapter WHERE NetConnectionID IS NOT NULL"))
        {
            using (adapter)
            {
                string name = adapter["NetConnectionID"]?.ToString() ?? adapter["Name"]?.ToString() ?? "Adaptador";
                bool enabled = adapter["NetEnabled"] is bool b && b;
                lines.Add($"{name}: {(enabled ? "ativado" : "desativado")}");
            }
        }
        return lines.Count == 0 ? "Nenhum adaptador com conexão nomeada." : string.Join("\n", lines);
    }

    private static async Task<string> DescribeWindowsUpdateAsync(CancellationToken ct)
    {
        string[] services = { "wuauserv", "bits", "cryptsvc", "msiserver" };
        var lines = new List<string>();
        foreach (string name in services)
        {
            ct.ThrowIfCancellationRequested();
            var info = await ReadServiceAsync(name, ct).ConfigureAwait(false);
            lines.Add(info is null
                ? $"{name}: não encontrado"
                : $"{name}: {StatusPt(info.Status)} · {StartPt(info.StartType)}");
        }
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string sd = Path.Combine(windows, "SoftwareDistribution");
        string cr = Path.Combine(windows, "System32", "catroot2");
        int backups = 0;
        try
        {
            backups += Directory.GetDirectories(windows, "SoftwareDistribution.purgex-*").Length;
            backups += Directory.GetDirectories(Path.Combine(windows, "System32"), "catroot2.purgex-*").Length;
        }
        catch { }
        lines.Add("SoftwareDistribution: " + (Directory.Exists(sd) ? "presente" : "ausente"));
        lines.Add("catroot2: " + (Directory.Exists(cr) ? "presente" : "ausente"));
        lines.Add($"cópias .purgex guardadas: {backups}");
        return string.Join("\n", lines);
    }

    private static int CountWmi(string query)
    {
        int count = 0;
        foreach (var obj in Query(query)) { using (obj) count++; }
        return count;
    }

    private static string StatusPt(string value) => value switch
    {
        "RUNNING" => "em execução",
        "STOPPED" => "parado",
        "START_PENDING" => "iniciando",
        "STOP_PENDING" => "parando",
        _ => value.ToLowerInvariant()
    };

    private static string StartPt(string value) => value switch
    {
        "AUTO_START" => "automático",
        "DEMAND_START" => "manual",
        "DISABLED" => "desativado",
        "SYSTEM_START" => "sistema",
        "BOOT_START" => "boot",
        _ => value.ToLowerInvariant()
    };

    // ---------------- Comandos ----------------

    private static async Task<RepairResult> RunCommandAsync(string command, IProgress<string>? progress, CancellationToken ct)
    {
        var (code, output) = await RunProcessAsync("cmd.exe", "/c " + command, progress, ct).ConfigureAwait(false);
        string tail = LastMeaningfulLine(output);
        if (ct.IsCancellationRequested) return new RepairResult(false, "Cancelado.", output);
        return new RepairResult(code == 0,
            code == 0 ? (tail.Length == 0 ? "Concluído." : tail) : $"Falha (código {code}).", output);
    }

    private static async Task<(int Code, string Output)> RunProcessAsync(string file, string args,
        IProgress<string>? progress, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(file, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var proc = new Process { StartInfo = psi };
        var output = new StringBuilder();
        object gate = new();
        void Read(object? _, DataReceivedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            string line = e.Data.Trim();
            lock (gate) { if (output.Length > 0) output.AppendLine(); output.Append(line); }
            progress?.Report(line);
        }
        proc.OutputDataReceived += Read;
        proc.ErrorDataReceived += Read;
        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        using var kill = ct.Register(() => { try { proc.Kill(entireProcessTree: true); } catch { } });
        try { await proc.WaitForExitAsync(ct).ConfigureAwait(false); }
        catch (OperationCanceledException) { ct.ThrowIfCancellationRequested(); }
        lock (gate) return (proc.ExitCode, output.ToString());
    }

    private static string LastMeaningfulLine(string output)
    {
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (int i = lines.Length - 1; i >= 0; i--)
            if (!lines[i].StartsWith("C:\\", StringComparison.OrdinalIgnoreCase)) return lines[i];
        return "";
    }

    // ---------------- Serviços (sc.exe: não exige referência extra) ----------------

    public sealed record ScServiceInfo(string StartType, string Status);

    /// <summary>
    /// Lê START_TYPE e STATE da saída do sc.exe. Os números são estáveis mesmo no Windows em português.
    /// </summary>
    public static ScServiceInfo ParseScService(string qcOutput, string queryOutput)
    {
        string start = FirstNumber(qcOutput, "START_TYPE") switch
        {
            "0" => "BOOT_START",
            "1" => "SYSTEM_START",
            "2" => "AUTO_START",
            "3" => "DEMAND_START",
            "4" => "DISABLED",
            _ => "DEMAND_START"
        };
        string status = FirstNumber(queryOutput, "STATE") switch
        {
            "1" => "STOPPED",
            "2" => "START_PENDING",
            "3" => "STOP_PENDING",
            "4" => "RUNNING",
            _ => "UNKNOWN"
        };
        return new ScServiceInfo(start, status);
    }

    private static string FirstNumber(string output, string key)
    {
        foreach (string line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            int p = line.IndexOf(key, StringComparison.OrdinalIgnoreCase);
            if (p < 0) continue;
            string rest = line[(p + key.Length)..];
            foreach (string token in rest.Split(new[] { ' ', '\t', ':', '=' }, StringSplitOptions.RemoveEmptyEntries))
                if (int.TryParse(token, out _)) return token;
        }
        return "";
    }

    private static async Task<(int Code, string Output)> ScAsync(string name, string command, CancellationToken ct)
        => await RunProcessAsync("sc.exe", $"{command} {name}", null, ct).ConfigureAwait(false);

    private static async Task<ScServiceInfo?> ReadServiceAsync(string name, CancellationToken ct)
    {
        var (code, qc) = await ScAsync(name, "qc", ct).ConfigureAwait(false);
        if (code != 0) return null;
        var (_, query) = await ScAsync(name, "query", ct).ConfigureAwait(false);
        return ParseScService(qc, query);
    }

    private static async Task RecordServiceAsync(RepairSnapshot snapshot, string name, CancellationToken ct)
    {
        var info = await ReadServiceAsync(name, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("serviço não encontrado");
        snapshot.Services.RemoveAll(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        snapshot.Services.Add(new RepairServiceState(name, info.StartType, info.Status));
    }

    private static async Task WaitForServiceAsync(string name, string desired, CancellationToken ct)
    {
        for (int i = 0; i < 100; i++)
        {
            ct.ThrowIfCancellationRequested();
            var info = await ReadServiceAsync(name, ct).ConfigureAwait(false);
            if (info?.Status == desired) return;
            await Task.Delay(200, ct).ConfigureAwait(false);
        }
        throw new TimeoutException($"serviço {name} não alcançou {desired}");
    }

    private static async Task<RepairResult> RestartServicesAsync(string[] names, RepairSnapshot snapshot,
        IProgress<string>? progress, CancellationToken ct)
    {
        var done = new List<string>();
        var problems = new List<string>();
        foreach (string name in names)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                progress?.Report($"Reiniciando {name} ...");
                await RecordServiceAsync(snapshot, name, ct).ConfigureAwait(false);
                var (_, qc) = await ScAsync(name, "query", ct).ConfigureAwait(false);
                if (FirstNumber(qc, "STATE") != "1")
                {
                    await ScAsync(name, "stop", ct).ConfigureAwait(false);
                    await WaitForServiceAsync(name, "STOPPED", ct).ConfigureAwait(false);
                }
                await ScAsync(name, "start", ct).ConfigureAwait(false);
                await WaitForServiceAsync(name, "RUNNING", ct).ConfigureAwait(false);
                done.Add(name);
            }
            catch (Exception ex) { problems.Add($"{name}: {ex.Message}"); }
        }
        return Result(done, problems, "serviço reiniciado");
    }

    private static async Task RestoreServiceAsync(RepairServiceState state,
        IProgress<string>? progress, CancellationToken ct)
    {
        var info = await ReadServiceAsync(state.Name, ct).ConfigureAwait(false);
        if (info is null) return;
        if (info.Status != "STOPPED")
        {
            await ScAsync(state.Name, "stop", ct).ConfigureAwait(false);
            await WaitForServiceAsync(state.Name, "STOPPED", ct).ConfigureAwait(false);
        }
        await SetServiceStartTypeAsync(state.Name, state.StartType, ct).ConfigureAwait(false);
        if (state.Status == "RUNNING")
        {
            await ScAsync(state.Name, "start", ct).ConfigureAwait(false);
            await WaitForServiceAsync(state.Name, "RUNNING", ct).ConfigureAwait(false);
        }
    }

    /// <summary>Converte o valor lido de sc.exe para o valor aceito por sc config.</summary>
    public static string StartTypeToSc(string value) => value switch
    {
        "BOOT_START" => "boot",
        "SYSTEM_START" => "system",
        "AUTO_START" or "Automatic" or "AutomaticDelayedStart" => "auto",
        "DEMAND_START" or "Manual" => "demand",
        "DISABLED" or "Disabled" => "disabled",
        _ => "demand"
    };

    private static async Task SetServiceStartTypeAsync(string name, string value, CancellationToken ct)
    {
        var (code, _) = await RunProcessAsync("sc.exe",
            $"config {name} start= {StartTypeToSc(value)}", null, ct).ConfigureAwait(false);
        if (code != 0) throw new InvalidOperationException($"não foi possível restaurar o tipo de inicialização ({code}).");
    }

    // ---------------- Adaptadores de rede ----------------

    private static IEnumerable<ManagementObject> Query(string query)
    {
        using var searcher = new ManagementObjectSearcher(query);
        foreach (ManagementObject obj in searcher.Get()) yield return obj;
    }

    private static async Task<RepairResult> RestartAdaptersAsync(RepairSnapshot snapshot,
        IProgress<string>? progress, CancellationToken ct)
    {
        var done = new List<string>();
        var problems = new List<string>();
        var found = new List<ManagementObject>();
        try
        {
            found = Query("SELECT DeviceID, Name, NetEnabled, NetConnectionID FROM Win32_NetworkAdapter WHERE NetConnectionID IS NOT NULL").ToList();
        }
        catch (Exception ex) { return new RepairResult(false, "Não foi possível listar os adaptadores: " + ex.Message); }

        foreach (var adapter in found)
        {
            using (adapter)
            {
                string name = adapter["NetConnectionID"]?.ToString() ?? adapter["Name"]?.ToString() ?? "Adaptador";
                string id = adapter["DeviceID"]?.ToString() ?? "";
                bool enabled = adapter["NetEnabled"] is bool b && b;
                if (id.Length == 0) continue;
                try
                {
                    snapshot.Adapters.RemoveAll(a => a.DeviceId == id);
                    snapshot.Adapters.Add(new RepairAdapterState(name, id, enabled));
                    progress?.Report($"Reiniciando adaptador {name} ...");
                    if (enabled) await SetAdapterAsync(id, false, ct).ConfigureAwait(false);
                    await SetAdapterAsync(id, true, ct).ConfigureAwait(false);
                    done.Add(name);
                }
                catch (Exception ex) { problems.Add($"{name}: {ex.Message}"); }
            }
        }
        return Result(done, problems, "adaptador reiniciado");
    }

    private static async Task SetAdapterAsync(string deviceId, bool enabled, CancellationToken ct)
    {
        await Task.Run(() =>
        {
            using var adapter = new ManagementObject($"Win32_NetworkAdapter.DeviceID='{deviceId}'");
            adapter.Get();
            adapter.InvokeMethod(enabled ? "Enable" : "Disable", null, null);
        }, ct).ConfigureAwait(false);
        await Task.Delay(350, ct).ConfigureAwait(false);
    }

    // ---------------- Dispositivos ----------------

    private static async Task<RepairResult> RestartProblemDevicesAsync(
        IProgress<string>? progress, CancellationToken ct)
    {
        var ids = new List<(string Name, string Id)>();
        try
        {
            foreach (var dev in Query("SELECT Name, DeviceID FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
            {
                using (dev)
                {
                    string? id = dev["DeviceID"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(id))
                        ids.Add((dev["Name"]?.ToString() ?? "Dispositivo", id));
                }
            }
        }
        catch (Exception ex) { return new RepairResult(false, "Não foi possível listar dispositivos: " + ex.Message); }

        if (ids.Count == 0) return new RepairResult(true, "Nenhum dispositivo com erro foi encontrado.");
        var done = new List<string>();
        var problems = new List<string>();
        foreach (var (name, id) in ids)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report($"Reiniciando {name} ...");
            var (code, _) = await RunProcessAsync("pnputil.exe", $"/restart-device \"{id}\"", null, ct).ConfigureAwait(false);
            if (code == 0) done.Add(name); else problems.Add($"{name}: código {code}");
        }
        return Result(done, problems, "dispositivo reiniciado");
    }

    private static async Task<RepairResult> RestartUsbAsync(IProgress<string>? progress, CancellationToken ct)
    {
        var ids = new List<string>();
        try
        {
            foreach (var dev in Query("SELECT DeviceID FROM Win32_USBController"))
            {
                using (dev)
                {
                    string? id = dev["DeviceID"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(id)) ids.Add(id);
                }
            }
        }
        catch (Exception ex) { return new RepairResult(false, "Não foi possível listar controladoras USB: " + ex.Message); }

        var done = 0;
        var problems = new List<string>();
        foreach (string id in ids)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report($"Reiniciando controladora USB ...");
            var (code, _) = await RunProcessAsync("pnputil.exe", $"/restart-device \"{id}\"", null, ct).ConfigureAwait(false);
            if (code == 0) done++; else problems.Add($"código {code}");
        }
        return problems.Count == 0
            ? new RepairResult(true, $"{done} controladora(s) reiniciada(s).")
            : new RepairResult(false, $"{done} reiniciada(s); falhas: {string.Join("; ", problems)}");
    }

    // ---------------- Windows Update ----------------

    private static async Task<RepairResult> ResetWindowsUpdateAsync(RepairSnapshot snapshot,
        IProgress<string>? progress, CancellationToken ct)
    {
        string[] services = { "wuauserv", "bits", "cryptsvc", "msiserver" };
        var done = new List<string>();
        var problems = new List<string>();
        foreach (string name in services)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var info = await ReadServiceAsync(name, ct).ConfigureAwait(false);
                if (info is null) continue;
                snapshot.Services.RemoveAll(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                snapshot.Services.Add(new RepairServiceState(name, info.StartType, info.Status));
                if (info.Status != "STOPPED")
                {
                    progress?.Report($"Parando {name} ...");
                    await ScAsync(name, "stop", ct).ConfigureAwait(false);
                    await WaitForServiceAsync(name, "STOPPED", ct).ConfigureAwait(false);
                }
                done.Add(name);
            }
            catch (Exception ex) { problems.Add($"{name}: {ex.Message}"); }
        }

        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        foreach (string folder in new[] { "SoftwareDistribution", Path.Combine("System32", "catroot2") })
        {
            ct.ThrowIfCancellationRequested();
            string source = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), folder);
            if (!Directory.Exists(source)) continue;
            string target = source + ".purgex-" + stamp;
            try
            {
                progress?.Report($"Renomeando {Path.GetFileName(source)} ...");
                Directory.Move(source, target);
                snapshot.Renames.Add(new RepairRename(source, target));
            }
            catch (Exception ex) { problems.Add($"{Path.GetFileName(source)}: {ex.Message}"); }
        }

        foreach (string name in done)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var original = snapshot.Services.First(s => s.Name == name);
                if (original.Status == "RUNNING")
                {
                    await ScAsync(name, "start", ct).ConfigureAwait(false);
                    await WaitForServiceAsync(name, "RUNNING", ct).ConfigureAwait(false);
                }
            }
            catch (Exception ex) { problems.Add($"{name}: {ex.Message}"); }
        }
        return problems.Count == 0
            ? new RepairResult(true, "Windows Update reparado. Pode ser desfeito com R.")
            : new RepairResult(false, "Reparo parcial: " + string.Join("; ", problems));
    }

    private static RepairResult Result(List<string> done, List<string> problems, string noun)
        => problems.Count == 0
            ? new RepairResult(true, done.Count == 0 ? "Nada a fazer." : $"{done.Count} {noun}(s): {string.Join(", ", done)}.")
            : new RepairResult(false, $"{done.Count} {noun}(s) OK; falhas: {string.Join("; ", problems)}");
}
