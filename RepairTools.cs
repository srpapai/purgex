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

/// <summary>Resultado detalhado de uma reversão, inclusive do registro em disco.</summary>
public sealed record RevertOutcome(bool Ok, string Message, RepairSnapshot Remaining, bool StorageOk, string StorageProblem);

/// <summary>
/// Catálogo e execução das ferramentas de conectividade, dispositivos e reparo do Windows.
/// Toda mudança de estado é registrada em %AppData%\PurgeX\repair-undo.json para a tecla R.
/// </summary>
public static class RepairTools
{
    public static string SnapshotPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PurgeX", "repair-undo.json");

    // Comandos compartilhados com a aba Limpeza: uma única definição, duas cascas.
    public const string FlushDnsCommand = "ipconfig /flushdns";
    public const string SfcCommand = "sfc /scannow";
    public const string DismCommand = "dism /online /cleanup-image /restorehealth";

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
            RepairKind.Command, FlushDnsCommand),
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
            RepairKind.Command, SfcCommand),
        new RepairTool("Dism", "Windows", "Reparar imagem do Windows",
            "Restaura a imagem de componentes com DISM.",
            "Pode demorar vários minutos e precisar de fonte local.",
            RepairKind.Command, DismCommand),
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
    public static RepairSnapshot? LoadSnapshot() => LoadSnapshot(out _);

    /// <summary>
    /// Carrega o estado e informa problemas de leitura. Um arquivo corrompido é separado em
    /// repair-undo.invalid.* para não ser usado como fonte de reversão.
    /// </summary>
    public static RepairSnapshot? LoadSnapshot(out string problem)
    {
        problem = "";
        PruneQuarantinesOnce();
        try
        {
            if (!File.Exists(SnapshotPath)) return null;
            string json = File.ReadAllText(SnapshotPath);
            if (!RepairLogic.TryFromJson(json, out var snapshot, out string invalid))
            {
                problem = "registro de desfazer corrompido";
                QuarantineSnapshot(out string note);
                if (note.Length > 0) problem += " (" + note + ")";
                return null;
            }
            if (invalid.Length > 0)
            {
                problem = "registro de desfazer com entradas inválidas removidas: " + invalid;
                if (!TrySaveSnapshot(snapshot!, out string saveError))
                    problem += "; não foi possível regravar o registro: " + saveError;
            }
            return snapshot;
        }
        catch (Exception ex)
        {
            problem = "não foi possível ler o registro de desfazer: " + ex.Message;
            return null;
        }
    }

    private static bool _quarantinePruned;

    private static void PruneQuarantinesOnce()
    {
        if (_quarantinePruned) return;
        _quarantinePruned = true;
        PruneQuarantines();
    }

    /// <summary>Mantém apenas as quarentenas mais recentes; o registro ativo nunca é tocado.</summary>
    private static void PruneQuarantines()
    {
        try
        {
            string dir = Path.GetDirectoryName(SnapshotPath)!;
            string prefix = Path.GetFileName(SnapshotPath) + ".invalid.";
            var files = Directory.GetFiles(dir, prefix + "*")
                                 .OrderByDescending(f => f, StringComparer.Ordinal)
                                 .Skip(Retention.QuarantineKeep);
            foreach (string file in files)
            {
                try { File.Delete(file); } catch { }
            }
        }
        catch { }
    }

    private static void QuarantineSnapshot(out string note)
    {
        note = "";
        string dest = SnapshotPath + ".invalid." + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        try
        {
            File.Move(SnapshotPath, dest);
            note = "separado em " + Path.GetFileName(dest);
            PruneQuarantines();
        }
        catch
        {
            try
            {
                File.Delete(SnapshotPath);
                note = "removido (não pôde ser separado)";
            }
            catch { }
        }
    }

    /// <summary>Grava o estado de forma atômica. Falha é informada, nunca silenciosa.</summary>
    public static bool TrySaveSnapshot(RepairSnapshot snapshot, out string error)
    {
        error = "";
        string tmp = SnapshotPath + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SnapshotPath)!);
            File.WriteAllText(tmp, RepairLogic.ToJson(snapshot));
            if (File.Exists(SnapshotPath)) File.Replace(tmp, SnapshotPath, null);
            else File.Move(tmp, SnapshotPath);
            return true;
        }
        catch (Exception ex)
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            error = ex.Message;
            return false;
        }
    }

    /// <summary>Compatibilidade com chamadas que esperavam exceção em caso de falha.</summary>
    public static void SaveSnapshot(RepairSnapshot snapshot)
    {
        if (!TrySaveSnapshot(snapshot, out string error)) throw new IOException(error);
    }

    /// <summary>Apaga o estado depois que a reversão terminou.</summary>
    public static bool TryClearSnapshot(out string error)
    {
        error = "";
        try
        {
            if (File.Exists(SnapshotPath)) File.Delete(SnapshotPath);
            return true;
        }
        catch (Exception ex) { error = ex.Message; return false; }
    }

    public static void ClearSnapshot() => TryClearSnapshot(out _);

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
        var outcome = await RevertDetailedAsync(snapshot, progress, ct).ConfigureAwait(false);
        return new RepairResult(outcome.Ok, outcome.Message);
    }

    /// <summary>
    /// Reversão que também informa o que sobrou no registro. Itens já restaurados são removidos
    /// da snapshot para que uma nova tentativa não repita trabalho feito.
    /// </summary>
    public static async Task<RevertOutcome> RevertDetailedAsync(RepairSnapshot snapshot,
        IProgress<string>? progress, CancellationToken ct)
    {
        var problems = new List<string>();
        var restoredServices = new List<RepairServiceState>();
        var restoredAdapters = new List<RepairAdapterState>();
        var restoredRenames = new List<RepairRename>();

        foreach (var s in snapshot.Services)
        {
            ct.ThrowIfCancellationRequested();
            if (!RepairLogic.IsSafeServiceName(s.Name) || !RepairLogic.IsKnownStartType(s.StartType))
            {
                problems.Add($"serviço {s.Name}: estado inválido no registro, ignorado");
                restoredServices.Add(s);
                continue;
            }
            try
            {
                progress?.Report($"Restaurando serviço {s.Name} ...");
                await RestoreServiceAsync(s, progress, ct).ConfigureAwait(false);
                restoredServices.Add(s);
            }
            catch (Exception ex) { problems.Add($"{s.Name}: {ex.Message}"); }
        }

        foreach (var a in snapshot.Adapters)
        {
            ct.ThrowIfCancellationRequested();
            if (!RepairLogic.IsSafeDeviceId(a.DeviceId))
            {
                problems.Add($"adaptador {a.Name}: identificador inválido no registro, ignorado");
                restoredAdapters.Add(a);
                continue;
            }
            try
            {
                progress?.Report($"Restaurando adaptador {a.Name} ...");
                await SetAdapterAsync(a.DeviceId, a.Enabled, ct).ConfigureAwait(false);
                restoredAdapters.Add(a);
            }
            catch (Exception ex) { problems.Add($"{a.Name}: {ex.Message}"); }
        }

        foreach (var r in snapshot.Renames)
        {
            ct.ThrowIfCancellationRequested();
            string label = Path.GetFileName(r.From);
            if (!RepairLogic.IsOwnBackupPath(r.From, r.To))
            {
                problems.Add($"{label}: pasta de backup fora do padrão, ignorada");
                restoredRenames.Add(r);
                continue;
            }
            try
            {
                progress?.Report($"Restaurando pasta {label} ...");
                if (!Directory.Exists(r.From) && Directory.Exists(r.To)) Directory.Move(r.To, r.From);
                else if (!Directory.Exists(r.To)) problems.Add($"{label}: pasta de backup não encontrada");
                restoredRenames.Add(r);
            }
            catch (Exception ex) { problems.Add($"{label}: {ex.Message}"); }
        }

        RepairLogic.PruneRestored(snapshot, restoredServices, restoredAdapters, restoredRenames);

        string storageProblem = "";
        bool storageOk = true;
        if (!snapshot.IsEmpty && problems.Count > 0)
        {
            if (!TrySaveSnapshot(snapshot, out storageProblem))
            {
                problems.Add("registro parcial não foi salvo: " + storageProblem);
                storageOk = false;
            }
        }
        else if (!TryClearSnapshot(out storageProblem))
        {
            problems.Add("registro não foi apagado: " + storageProblem);
            storageOk = false;
        }

        bool ok = problems.Count == 0;
        string message = ok
            ? "Estado anterior restaurado."
            : "Reversão parcial: " + string.Join("; ", problems);
        return new RevertOutcome(ok, message, snapshot, storageOk, storageProblem);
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
                            : $"{name}: {StatusPt(info.Status)} \u00B7 {StartPt(info.StartType)}");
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
                : $"{name}: {StatusPt(info.Status)} \u00B7 {StartPt(info.StartType)}");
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

    private static IProgress<string>? ToProgress(Action<string>? onOutput)
        => onOutput is null ? null : new Progress<string>(line => onOutput(line));

    /// <summary>
    /// Base comum de execução: devolve o código de saída e o texto integral,
    /// entregando cada linha ao chamador enquanto o processo ainda roda.
    /// </summary>
    public static Task<(int Code, string Output)> RunCommandStreamAsync(string command,
        Action<string>? onOutput = null, CancellationToken ct = default)
        => RunProcessAsync("cmd.exe", "/c " + command, ToProgress(onOutput), ct);

    /// <summary>
    /// Mesmo tratamento de RunAsync: cancelamento e falha viram RepairResult, nunca exceção.
    /// </summary>
    private static async Task<RepairResult> RunGuardedAsync(string command,
        Action<string>? onOutput, CancellationToken ct)
    {
        try { return await RunCommandAsync(command, ToProgress(onOutput), ct).ConfigureAwait(false); }
        catch (OperationCanceledException) { return new RepairResult(false, "Cancelado."); }
        catch (Exception ex) { return new RepairResult(false, ex.Message); }
    }

    /// <summary>Limpa o cache DNS; saída opcional linha a linha.</summary>
    public static Task<RepairResult> RunFlushDnsAsync(Action<string>? onOutput = null,
        CancellationToken ct = default)
        => RunGuardedAsync(FlushDnsCommand, onOutput, ct);

    /// <summary>Executa sfc /scannow; saída opcional linha a linha.</summary>
    public static Task<RepairResult> RunSfcAsync(Action<string>? onOutput = null,
        CancellationToken ct = default)
        => RunGuardedAsync(SfcCommand, onOutput, ct);

    /// <summary>Executa DISM /RestoreHealth; saída opcional linha a linha.</summary>
    public static Task<RepairResult> RunDismAsync(Action<string>? onOutput = null,
        CancellationToken ct = default)
        => RunGuardedAsync(DismCommand, onOutput, ct);

    /// <summary>Executa SFC e, em seguida, DISM — nessa ordem.</summary>
    public static async Task<(RepairResult Sfc, RepairResult Dism)> RunSfcDismAsync(
        Action<string>? onOutput = null, CancellationToken ct = default)
    {
        var sfc = await RunSfcAsync(onOutput, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        var dism = await RunDismAsync(onOutput, ct).ConfigureAwait(false);
        return (sfc, dism);
    }

    /// <summary>Variante com código de saída para a barra da aba Limpeza.</summary>
    public static Task<(int Code, string Output)> RunSfcStreamAsync(
        Action<string>? onOutput = null, CancellationToken ct = default)
        => RunCommandStreamAsync(SfcCommand, onOutput, ct);

    /// <summary>Variante com código de saída para a barra da aba Limpeza.</summary>
    public static Task<(int Code, string Output)> RunDismStreamAsync(
        Action<string>? onOutput = null, CancellationToken ct = default)
        => RunCommandStreamAsync(DismCommand, onOutput, ct);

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

    /// <summary>
    /// Lê START_TYPE e STATE da saída do sc.exe. Os números são estáveis mesmo no Windows em português.
    /// Compatibilidade com a API antiga: use TryParseScService quando a leitura precisar ser estrita.
    /// </summary>
    public static ScServiceInfo ParseScService(string qcOutput, string queryOutput)
        => RepairLogic.ParseScService(qcOutput, queryOutput);

    public static bool TryParseScService(string qcOutput, string queryOutput, out ScServiceInfo? info)
        => RepairLogic.TryParseScService(qcOutput, queryOutput, out info);

    private static async Task<(int Code, string Output)> ScAsync(string name, string command, CancellationToken ct)
        => await RunProcessAsync("sc.exe", $"{command} {name}", null, ct).ConfigureAwait(false);

    private static async Task<ScServiceInfo?> ReadServiceAsync(string name, CancellationToken ct)
    {
        var (code, qc) = await ScAsync(name, "qc", ct).ConfigureAwait(false);
        if (code != 0) return null;
        var (queryCode, query) = await ScAsync(name, "query", ct).ConfigureAwait(false);
        if (queryCode != 0 || !TryParseScService(qc, query, out var info) || info is null)
            throw new InvalidOperationException($"não foi possível ler o estado de {name}");
        return info;
    }

    private static async Task<RepairServiceState> RecordServiceAsync(RepairSnapshot snapshot, string name, CancellationToken ct)
    {
        var info = await ReadServiceAsync(name, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("serviço não encontrado");
        var state = new RepairServiceState(name, info.StartType, info.Status);
        snapshot.Services.RemoveAll(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        snapshot.Services.Add(state);
        return state;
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
                var state = await RecordServiceAsync(snapshot, name, ct).ConfigureAwait(false);
                if (state.Status != "STOPPED")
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
    public static string StartTypeToSc(string value) => RepairLogic.StartTypeToSc(value);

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
                if (!RepairLogic.IsSafeDeviceId(id))
                {
                    problems.Add($"{name}: identificador inesperado, adaptador ignorado");
                    continue;
                }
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
