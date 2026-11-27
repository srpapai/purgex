using System.IO;
using System.Text.Json;

namespace PurgeX;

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

    public bool IsEmpty
        => (Services?.Count ?? 0) == 0 && (Adapters?.Count ?? 0) == 0 && (Renames?.Count ?? 0) == 0;
}

/// <summary>Informação lida de sc.exe (números estáveis, independentes do idioma do Windows).</summary>
public sealed record ScServiceInfo(string StartType, string Status);

/// <summary>
/// Regras puras do "Corrigir erros": leitura/normalização do snapshot, validação de alvos
/// e conversão de tipos de inicialização. Sem WMI, processo ou WPF — testável isoladamente.
/// </summary>
public static class RepairLogic
{
    /// <summary>
    /// Lê um snapshot serializado. Devolve o problema encontrado antes da limpeza para que a
    /// interface avise o usuário em vez de fingir que o arquivo estava íntegro.
    /// </summary>
    public static bool TryFromJson(string json, out RepairSnapshot? snapshot, out string problem)
    {
        snapshot = null;
        problem = "";
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            var raw = JsonSerializer.Deserialize<RepairSnapshot>(json);
            if (raw is null) return false;
            problem = Validate(raw);
            snapshot = Normalize(raw);
            return true;
        }
        catch { return false; }
    }

    public static RepairSnapshot? FromJson(string json)
        => TryFromJson(json, out var snapshot, out _) ? snapshot : null;

    public static string ToJson(RepairSnapshot snapshot)
        => JsonSerializer.Serialize(Normalize(snapshot), new JsonSerializerOptions { WriteIndented = true });

    /// <summary>Remove entradas inválidas e normaliza listas nulas vindas de JSON editado à mão.</summary>
    public static RepairSnapshot Normalize(RepairSnapshot snapshot)
    {
        snapshot.Services ??= new List<RepairServiceState>();
        snapshot.Adapters ??= new List<RepairAdapterState>();
        snapshot.Renames ??= new List<RepairRename>();
        snapshot.Services.RemoveAll(s => s is null || !IsSafeServiceName(s.Name) || !IsKnownStartType(s.StartType));
        snapshot.Adapters.RemoveAll(a => a is null || !IsSafeDeviceId(a.DeviceId));
        snapshot.Renames.RemoveAll(r => r is null || !IsOwnBackupPath(r.From, r.To));
        return snapshot;
    }

    public static bool IsSafeServiceName(string? name)
        => !string.IsNullOrWhiteSpace(name) && name.Length <= 256
           && name.All(c => char.IsLetterOrDigit(c) || c is '_' or '.' or '-' or '@');

    public static bool IsSafeDeviceId(string? id)
        => !string.IsNullOrWhiteSpace(id) && id.Length <= 512
           && !id.Contains('\'') && !id.Contains('\r') && !id.Contains('\n');

    /// <summary>
    /// Só aceita renomes feitos por nós: destino é a pasta original com sufixo .purgex-...
    /// Assim um arquivo editado não pode fazer o R mover pastas arbitrárias.
    /// </summary>
    public static bool IsOwnBackupPath(string? from, string? to)
    {
        if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to)) return false;
        if (!Path.IsPathFullyQualified(from) || !Path.IsPathFullyQualified(to)) return false;
        if (from.Contains("..", StringComparison.Ordinal) || to.Contains("..", StringComparison.Ordinal)) return false;
        return to.StartsWith(from + ".purgex-", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Descreve o que será descartado, para a interface avisar em vez de aceitar cegamente.</summary>
    public static string Validate(RepairSnapshot snapshot)
    {
        var services = snapshot.Services ?? new List<RepairServiceState>();
        var adapters = snapshot.Adapters ?? new List<RepairAdapterState>();
        var renames = snapshot.Renames ?? new List<RepairRename>();
        var problems = new List<string>();

        if (services.Any(s => s is null || !IsSafeServiceName(s.Name) || !IsKnownStartType(s.StartType)))
            problems.Add("serviço com nome ou inicialização inválida");
        if (adapters.Any(a => a is null || !IsSafeDeviceId(a.DeviceId)))
            problems.Add("adaptador com identificador inválido");
        if (renames.Any(r => r is null || !IsOwnBackupPath(r.From, r.To)))
            problems.Add("pasta de backup fora do padrão");
        return problems.Count == 0 ? "" : string.Join("; ", problems);
    }

    /// <summary>Parsing estrito: saída inesperada do sc.exe não vira "manual" chutado.</summary>
    public static bool TryParseScService(string qcOutput, string queryOutput, out ScServiceInfo? info)
    {
        info = null;
        string startNumber = FirstNumber(qcOutput, "START_TYPE");
        string statusNumber = FirstNumber(queryOutput, "STATE");
        if (startNumber.Length == 0 || statusNumber.Length == 0) return false;
        if (!int.TryParse(startNumber, out int start) || start is < 0 or > 4) return false;
        if (!int.TryParse(statusNumber, out int status) || status is < 1 or > 4) return false;
        string[] starts = { "BOOT_START", "SYSTEM_START", "AUTO_START", "DEMAND_START", "DISABLED" };
        string[] states = { "", "STOPPED", "START_PENDING", "STOP_PENDING", "RUNNING" };
        info = new ScServiceInfo(starts[start], states[status]);
        return true;
    }

    /// <summary>Compatibilidade com a API antiga; devolve o padrão antigo se não der para ler.</summary>
    public static ScServiceInfo ParseScService(string qcOutput, string queryOutput)
        => TryParseScService(qcOutput, queryOutput, out var info)
           ? info!
           : new ScServiceInfo("DEMAND_START", "UNKNOWN");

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

    public static bool IsKnownStartType(string value) => value is
        "BOOT_START" or "SYSTEM_START" or "AUTO_START" or "DEMAND_START" or "DISABLED" or
        "Automatic" or "AutomaticDelayedStart" or "Manual" or "Disabled";

    /// <summary>Valor aceito por sc config. Valor desconhecido é erro: nunca chutar "demand".</summary>
    public static string StartTypeToSc(string value) => value switch
    {
        "BOOT_START" => "boot",
        "SYSTEM_START" => "system",
        "AUTO_START" or "Automatic" or "AutomaticDelayedStart" => "auto",
        "DEMAND_START" or "Manual" => "demand",
        "DISABLED" or "Disabled" => "disabled",
        _ => throw new InvalidOperationException($"tipo de inicialização desconhecido: {value}")
    };

    /// <summary>
    /// Depois de uma reversão parcial, tira da snapshot só o que voltou com sucesso para que
    /// uma nova tentativa não repita trabalho já feito.
    /// </summary>
    public static void PruneRestored(RepairSnapshot snapshot,
        IReadOnlyCollection<RepairServiceState> services,
        IReadOnlyCollection<RepairAdapterState> adapters,
        IReadOnlyCollection<RepairRename> renames)
    {
        var byRef = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var item in services) byRef.Add(item);
        snapshot.Services?.RemoveAll(s => byRef.Contains(s));
        byRef.Clear();
        foreach (var item in adapters) byRef.Add(item);
        snapshot.Adapters?.RemoveAll(a => byRef.Contains(a));
        byRef.Clear();
        foreach (var item in renames) byRef.Add(item);
        snapshot.Renames?.RemoveAll(r => byRef.Contains(r));
    }

    private static string StartLabel(string value) => value switch
    {
        "BOOT_START" => "boot",
        "SYSTEM_START" => "system",
        "AUTO_START" or "Automatic" or "AutomaticDelayedStart" => "automática",
        "DEMAND_START" or "Manual" => "manual",
        "DISABLED" or "Disabled" => "desativada",
        _ => value
    };

    private static string StatusLabel(string value) => value switch
    {
        "RUNNING" => "em execução",
        "STOPPED" => "parado",
        _ => value
    };

    /// <summary>
    /// Linhas da prévia do que a reversão vai tocar. Somente leitura: usa os dados já validados
    /// pela snapshot e os mesmos gates de RevertDetailedAsync; não lê registry, WMI nem arquivos.
    /// </summary>
    public static IReadOnlyList<string> RevertPreviewLines(RepairSnapshot snapshot)
    {
        var lines = new List<string>();
        foreach (var s in snapshot.Services ?? new())
            lines.Add(IsSafeServiceName(s.Name) && IsKnownStartType(s.StartType)
                ? $"Serviço {s.Name}: {StartLabel(s.StartType)} \u00B7 {StatusLabel(s.Status)} → " +
                  $"sc config start={StartTypeToSc(s.StartType)}, {(s.Status == "RUNNING" ? "iniciar" : "manter parado")}"
                : $"Serviço {s.Name}: inválido no registro — será ignorado e removido");
        foreach (var a in snapshot.Adapters ?? new())
            lines.Add(IsSafeDeviceId(a.DeviceId)
                ? $"Adaptador {a.Name} [{a.DeviceId}]: → {(a.Enabled ? "ativar" : "desativar")}"
                : $"Adaptador {a.Name}: identificador inválido — será ignorado e removido");
        foreach (var r in snapshot.Renames ?? new())
            lines.Add(IsOwnBackupPath(r.From, r.To)
                ? $"Pasta {Path.GetFileName(r.From)}: {r.To} → {r.From}"
                : $"Pasta {r.From}: caminho fora do padrão — será ignorado e removido");
        return lines;
    }
}
