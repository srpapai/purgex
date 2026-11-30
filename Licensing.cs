using System.Globalization;
using System.IO;
using System.Management;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PurgeX;

/// <summary>Resultado da checagem de licença feita na abertura do app.</summary>
public sealed record LicenseStatus(bool Ok, string MachineId, string Message, string? Name, DateTime? ExpiresUtc)
{
    public bool IsTrial { get; init; }
}

internal sealed record LicensePayload(string Name, DateTime? ExpiresUtc);

/// <summary>
/// Tranca do PURGEX. A chave é um JSON assinado com a chave privada do dono do app;
/// o app só tem a chave pública, então ninguém consegue forjar uma chave editando arquivos.
/// </summary>
public static class Licensing
{
    /// <summary>Dias de teste antes de exigir chave. Use 0 para travar desde a primeira abertura.</summary>
    public static readonly int TrialDays = 0;

    private static readonly string DataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PurgeX");
    private static readonly string LicenseFile = Path.Combine(DataFolder, "license.json");
    private static readonly string MachineFile = Path.Combine(DataFolder, "machine-id.txt");
    private static readonly string ClockFile = Path.Combine(DataFolder, "license-clock.txt");

    private static string? _machineIdCache;

    /// <summary>ID estável da máquina (placa-mãe + CPU + disco), gravado para o gerador de chaves ler.</summary>
    public static string MachineId()
    {
        if (_machineIdCache is not null) return _machineIdCache;
        try
        {
            string id = ComputeMachineId();
            Directory.CreateDirectory(DataFolder);
            string? saved = File.Exists(MachineFile) ? File.ReadAllText(MachineFile).Trim() : null;
            if (!string.Equals(saved, id, StringComparison.Ordinal))
                CoreLogic.AtomicWriteAllText(MachineFile, id);
            return _machineIdCache = id;
        }
        catch { return _machineIdCache ?? "PX-DESCONHECIDO"; }
    }

    private static string ComputeMachineId()
    {
        var parts = new List<string>();
        AddWmi(parts, "SELECT SerialNumber FROM Win32_BaseBoard", "SerialNumber");
        AddWmi(parts, "SELECT ProcessorId FROM Win32_Processor", "ProcessorId");
        AddWmi(parts, "SELECT SerialNumber FROM Win32_DiskDrive WHERE MediaType='Fixed hard disk media'", "SerialNumber");
        string raw = string.Join('|', parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        if (string.IsNullOrWhiteSpace(raw)) raw = Environment.MachineName + "|" + Environment.UserName;
        using var sha = SHA256.Create();
        return "PX-" + Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(raw)))[..16];
    }

    private static void AddWmi(List<string> parts, string query, string property)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(query);
            foreach (var obj in searcher.Get())
            {
                string? value = obj[property]?.ToString()?.Trim();
                if (!string.IsNullOrEmpty(value)) parts.Add(value);
                obj.Dispose();
                break;
            }
        }
        catch { /* sem WMI: continua com os outros dados */ }
    }

    /// <summary>Última data em UTC já vista pelo app. Um relógio atrasado não a desfaz.</summary>
    private static DateTime? ReadClockUtc()
    {
        try
        {
            string text = File.ReadAllText(ClockFile).Trim();
            if (DateTime.TryParse(text, CultureInfo.InvariantCulture,
                                  DateTimeStyles.RoundtripKind | DateTimeStyles.AdjustToUniversal, out var d)) return d;
        }
        catch { /* sem arquivo: primeira execução */ }
        return null;
    }

    /// <summary>Hora efetiva: a maior entre a hora real e a última vista, gravada sem voltar.</summary>
    private static DateTime CurrentUtc()
    {
        DateTime real = DateTime.UtcNow;
        DateTime? last = ReadClockUtc();
        DateTime effective = LicenseRules.EffectiveUtc(real, last);
        if (last is null || effective > last.Value) WriteClockUtc(effective);
        return effective;
    }

    /// <summary>Grava a maior data vista, sem nunca voltar.</summary>
    private static void WriteClockUtc(DateTime value)
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            CoreLogic.AtomicWriteAllText(ClockFile, value.ToString("o"));
        }
        catch { /* sem gravação: a memória do processo ainda protege esta sessão */ }
    }

    /// <summary>Código salvo, para a checagem online usar exatamente o que está ativo no PC.</summary>
    public static string? SavedCode()
    {
        return LicenseStorage.ReadCode(LicenseFile);
    }

    /// <summary>Verifica a chave salva. Nunca confia no conteúdo do arquivo: a assinatura é conferida sempre.</summary>
    public static LicenseStatus Status(DateTime? nowUtc = null)
    {
        string id = MachineId();
        DateTime now = nowUtc ?? CurrentUtc();
        bool licenseFileCorrupt = false;
        try
        {
            if (File.Exists(LicenseFile))
            {
                string code = SavedCode() ?? "";
                if (string.IsNullOrWhiteSpace(code))
                {
                    // Arquivo existe, mas o conteúdo não pôde ser lido (JSON corrompido ou DPAPI de outro usuário).
                    licenseFileCorrupt = true;
                    ErrorLog.Append("licenca.arquivo",
                        new InvalidDataException("Não foi possível ler o código salvo em " + LicenseFile));
                }
                else
                {
                    var info = Verify(code, id);
                    if (info == null)
                        return new LicenseStatus(false, id, "Chave inválida ou emitida para outro computador.", null, null);
                    if (info.ExpiresUtc is DateTime exp && exp < now)
                        return new LicenseStatus(false, id, "Licença expirada. Peça uma chave nova.", info.Name, exp);
                    string msg = LicenseRules.StatusMessage(info.Name, info.ExpiresUtc, now);
                    return new LicenseStatus(true, id, msg, info.Name, info.ExpiresUtc);
                }
            }
        }
        catch (Exception ex)
        {
            licenseFileCorrupt = true;
            ErrorLog.Append("licenca.arquivo", ex);
        }

        if (TrialDays > 0)
        {
            var settings = AppSettings.Load();
            settings.FirstRunUtc ??= now;
            settings.Save();
            int days = (int)(now - settings.FirstRunUtc.Value.ToUniversalTime()).TotalDays;
            if (days < TrialDays)
                return new LicenseStatus(true, id, $"Período de teste: {TrialDays - days} dia(s) restante(s).", null, null)
                { IsTrial = true };
            return new LicenseStatus(false, id, "O período de teste terminou. Informe uma chave para continuar.", null, null);
        }
        if (licenseFileCorrupt)
            return new LicenseStatus(false, id, "Arquivo de licença corrompido. Reenvie sua chave para restaurar.", null, null);
        return new LicenseStatus(false, id, "PURGEX bloqueado. Informe a chave de ativação para continuar.", null, null);
    }

    /// <summary>
    /// Checagem usada na abertura do app: validação local de sempre e, se configurada, consulta ao servidor.
    /// Sem license-service.txt, devolve exatamente o resultado de Status().
    /// </summary>
    public static LicenseStatus StatusOnline() => StatusOnlineAsync().GetAwaiter().GetResult();

    public static async Task<LicenseStatus> StatusOnlineAsync()
    {
        var local = Status();
        if (!local.Ok || LicenseService.Endpoint() is null) return local;

        string? code = SavedCode();
        if (string.IsNullOrWhiteSpace(code)) return local;

        var answer = await LicenseService.ValidateAsync(code, local.MachineId).ConfigureAwait(false);
        if (answer is null) return local; // sem servidor configurado

        // Sem resposta HTTP: o ticket assinado reforça a abertura enquanto vale; vencido,
        // a assinatura RSA local válida continua sendo a autoridade e permite abrir.
        if (answer.Outcome == LicenseValidationOutcome.Unreachable)
        {
            var ticket = LicenseService.LoadTicket();
            if (ticket is null)
            {
                // Ativação offline não grava ticket. Não travar a próxima abertura só por isso:
                // Status() já conferiu assinatura RSA, máquina e validade antes de chegar aqui (P1).
                if (LicenseRules.OfflineAllowsLocal(local.Ok, ticketPresent: false,
                                                    ticketExpired: false, graceExpired: false))
                    return new LicenseStatus(true, local.MachineId,
                        LicenseRules.StatusMessage(local.Name ?? "", local.ExpiresUtc, CurrentUtc()) + " (offline)",
                        local.Name, local.ExpiresUtc);
                return new LicenseStatus(false, local.MachineId,
                    "Sem conexão com o servidor de licenças e nenhum ticket salvo. Conecte-se para validar.",
                    local.Name, local.ExpiresUtc);
            }
            DateTime nowOffline = LicenseRules.EffectiveUtc(DateTime.UtcNow, ReadClockUtc(), ticket.ServerUtc);
            bool ticketExpired = LicenseRules.TicketExpired(nowOffline, ticket.ExpiresUtc);
            bool graceExpired = LicenseRules.GraceExpired(nowOffline, ticket.GraceUtc);
            if (ticketExpired || graceExpired)
            {
                // Ticket vencido não revoga a licença: a assinatura RSA local continua sendo a autoridade.
                if (LicenseRules.OfflineAllowsLocal(local.Ok, ticketPresent: true,
                                                    ticketExpired: ticketExpired, graceExpired: graceExpired))
                    return new LicenseStatus(true, local.MachineId,
                        LicenseRules.StatusMessage(local.Name ?? "", local.ExpiresUtc, nowOffline) + " (offline)",
                        local.Name, local.ExpiresUtc);
                return new LicenseStatus(false, local.MachineId,
                    "Sem conexão e o prazo de validação offline terminou. Conecte-se para validar a licença.",
                    local.Name, local.ExpiresUtc);
            }
            return new LicenseStatus(true, local.MachineId,
                LicenseRules.StatusMessage(local.Name ?? "", local.ExpiresUtc, nowOffline) + " (offline)",
                local.Name, local.ExpiresUtc);
        }

        // Erro do servidor (502/5xx) e 429 não são recusa de licença: a RSA local já provou a chave.
        // OnlineLicenseResult não carrega o status HTTP: o outcome ServerError representa a classe
        // não-2xx (cujo reason já vem de ServerFailureReason), então 502 é o stand-in dessa classe
        // na regra pura. Recusa explícita traz reason próprio e cai no bloqueio abaixo.
        int failureStatus = answer.Outcome == LicenseValidationOutcome.ServerError ? 502 : 0;
        if (!answer.Ok && LicenseRules.FailOpenOnServerFailure(failureStatus, answer.Reason))
            return new LicenseStatus(true, local.MachineId,
                LicenseRules.StatusMessage(local.Name ?? "", local.ExpiresUtc, DateTime.UtcNow) + " (local)",
                local.Name, local.ExpiresUtc);

        // Recusa explícita (revogada/expirada/máquina/limite): bloqueia.
        if (!answer.Ok)
            return new LicenseStatus(false, local.MachineId, LicenseRules.ReasonMessage(answer.Reason ?? ""),
                answer.Name ?? local.Name, answer.ExpiresUtc);

        DateTime now = LicenseRules.EffectiveUtc(DateTime.UtcNow, ReadClockUtc(), answer.ServerUtc);
        WriteClockUtc(now);
        // Renova o ticket em cada abertura online: sem isso a graça de 7 dias nunca se renova.
        // Gravação é diagnóstico — a validação já passou e não pode ser desfeita por falha de disco.
        if (answer.Ok && !string.IsNullOrWhiteSpace(answer.TicketText))
        {
            try { LicenseService.SaveTicket(answer.TicketText, local.MachineId); }
            catch (Exception ex) { ErrorLog.Append("licenca.ticket", ex); }
        }
        string name = string.IsNullOrWhiteSpace(answer.Name) ? local.Name ?? "" : answer.Name;
        return new LicenseStatus(true, local.MachineId,
            LicenseRules.StatusMessage(name, answer.ExpiresUtc, now) + " (online)", name, answer.ExpiresUtc);
    }

    /// <summary>Confere o ticket offline com a mesma chave pública das licenças.</summary>
    public static LicenseTicket? VerifyTicket(string ticket, string machineId)
    {
        if (string.IsNullOrWhiteSpace(ticket)) return null;
        try
        {
            string[] parts = ticket.Trim().Split('.');
            if (parts.Length != 2) return null;
            byte[] payload = Convert.FromBase64String(parts[0]);
            byte[] signature = Convert.FromBase64String(parts[1]);
            using var rsa = RSA.Create();
            rsa.FromXmlString(LicensingKeys.PublicXml);
            if (!rsa.VerifyData(payload, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                return null;
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;
            string machine = root.TryGetProperty("m", out var m) ? m.GetString() ?? "" : "";
            if (!string.Equals(machine, machineId, StringComparison.OrdinalIgnoreCase)) return null;
            if (!root.TryGetProperty("t", out var tValue) ||
                !DateTime.TryParse(tValue.GetString(), CultureInfo.InvariantCulture,
                                   DateTimeStyles.RoundtripKind | DateTimeStyles.AdjustToUniversal, out var t)) return null;
            if (!root.TryGetProperty("g", out var gValue) ||
                !DateTime.TryParse(gValue.GetString(), CultureInfo.InvariantCulture,
                                   DateTimeStyles.RoundtripKind | DateTimeStyles.AdjustToUniversal, out var g)) return null;
            DateTime? expires = root.TryGetProperty("e", out var eValue) &&
                DateTime.TryParse(eValue.GetString(), CultureInfo.InvariantCulture,
                                  DateTimeStyles.RoundtripKind | DateTimeStyles.AdjustToUniversal, out var exp)
                ? exp : null;
            return new LicenseTicket(machine, expires, t, g);
        }
        catch { return null; }
    }

    /// <summary>Grava a chave depois de conferir assinatura, máquina e validade.</summary>
    public static async Task<(bool Ok, string Message)> ActivateAsync(string code)
    {
        string id = MachineId();
        var info = Verify(code.Trim(), id);
        DateTime now = CurrentUtc();
        if (info == null) return (false, "Chave inválida. Confira se copiou tudo, inclusive os pontos e o final.");
        if (info.ExpiresUtc is DateTime exp && exp < now) return (false, "Essa chave já expirou.");
        if (LicenseService.Endpoint() is not null)
        {
            var answer = await LicenseService.ValidateAsync(code.Trim(), id).ConfigureAwait(false);
            // Erro do servidor (502/500/timeout) NÃO bloqueia: a chave já passou no RSA local.
            // Só uma recusa explícita (revogada/expirada/máquina divergente/limite) bloqueia.
            if (answer is not null && answer.Outcome == LicenseValidationOutcome.Refused)
                return (false, LicenseRules.ReasonMessage(answer.Reason));
            // Sem conexão não há ticket: a chave local já foi validada pela RSA e segue salva abaixo.
            if (answer?.Ok == true && answer.Outcome != LicenseValidationOutcome.Unreachable)
                LicenseService.SaveTicket(answer.TicketText, id);
        }
        try
        {
            Directory.CreateDirectory(DataFolder);
            LicenseStorage.Save(LicenseFile, code.Trim());
            return (true, LicenseRules.ActivatedMessage(info.Name, info.ExpiresUtc, now));
        }
        catch (Exception ex) { return (false, "Não foi possível salvar a licença: " + ex.Message); }
    }

    private static LicensePayload? Verify(string code, string machineId)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        try
        {
            string[] parts = code.Trim().Split('.');
            if (parts.Length != 2) return null;
            byte[] payload = Convert.FromBase64String(parts[0]);
            byte[] signature = Convert.FromBase64String(parts[1]);
            using var rsa = RSA.Create();
            rsa.FromXmlString(LicensingKeys.PublicXml);
            if (!rsa.VerifyData(payload, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) return null;
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;
            string machine = root.TryGetProperty("m", out var m) ? m.GetString() ?? "" : "";
            if (!string.Equals(machine, machineId, StringComparison.OrdinalIgnoreCase)) return null;
            string name = root.TryGetProperty("n", out var n) ? n.GetString() ?? "" : "";
            DateTime? expires = null;
            if (root.TryGetProperty("e", out var e) && e.ValueKind == JsonValueKind.String &&
                DateTime.TryParse(e.GetString(), CultureInfo.InvariantCulture,
                                  DateTimeStyles.RoundtripKind | DateTimeStyles.AdjustToUniversal, out var d))
                expires = d;
            return new LicensePayload(name, expires);
        }
        catch { return null; }
    }
}
