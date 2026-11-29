using System;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace PurgeX;

/// <summary>Origem da resposta da validação online.</summary>
public enum LicenseValidationOutcome
{
    /// <summary>Servidor respondeu 200 com ok=true.</summary>
    Ok,
    /// <summary>Servidor respondeu 200 com ok=false (recusa autoritativa).</summary>
    Refused,
    /// <summary>Servidor respondeu, mas com status não-2xx ou JSON inválido.</summary>
    ServerError,
    /// <summary>Não houve resposta HTTP: é este o único caso que autoriza o ticket offline.</summary>
    Unreachable
}

/// <summary>Resposta do servidor de licenças. TicketText já vem verificado pelo chamador.</summary>
public sealed record OnlineLicenseResult(bool Ok, string Reason, string? Name, DateTime? ExpiresUtc,
    DateTime ServerUtc, string TicketText, LicenseValidationOutcome Outcome);

/// <summary>Ticket offline assinado pelo servidor: permite abrir o app por um prazo curto sem conexão.</summary>
public sealed record LicenseTicket(string MachineId, DateTime? ExpiresUtc, DateTime ServerUtc, DateTime GraceUtc);

/// <summary>
/// Comunicação opcional com o servidor de licenças. Sem o arquivo license-service.txt ao lado do .exe,
/// nenhuma requisição é feita e o app continua com a validação local da v0.66.0.
/// </summary>
public static class LicenseService
{
    public const string EndpointFileName = "license-service.txt";
    public const string TicketFileName = "license-ticket.txt";

    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(4) };

    /// <summary>Ponto de injeção para testes de fluxo: quando definido, substitui a chamada de rede.</summary>
    internal static Func<string, string, Task<OnlineLicenseResult?>>? ValidatorOverride = null;

    private static void Diag(string passo)
    {
        try
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "purgex-ativacao-diag.txt");
            System.IO.File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss") + " [SVC] " + passo + Environment.NewLine);
        }
        catch { }
    }

    private static string DataFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PurgeX");

    private static string TicketPath => Path.Combine(DataFolder, TicketFileName);

    /// <summary>URL configurada pelo vendedor, ou null quando a validação online está desligada.</summary>
    public static string? Endpoint()
    {
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, EndpointFileName);
            if (!File.Exists(path)) return null;
            string url = File.ReadAllText(path).Trim();
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
            if (uri.Scheme == Uri.UriSchemeHttps) return url;
            if (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback) return url; // apenas localhost em desenvolvimento
            return null;
        }
        catch { return null; }
    }

    /// <summary>
    /// Consulta o Worker. Só devolve null quando não há servidor configurado.
    /// Resposta não-2xx (429/5xx/etc.) é erro do servidor e bloqueia; apenas a ausência total de
    /// resposta HTTP é tratada como offline, autorizando o ticket assinado salvo anteriormente.
    /// </summary>
    public static async Task<OnlineLicenseResult?> ValidateAsync(string code, string machineId)
    {
        if (ValidatorOverride is not null) return await ValidatorOverride(code, machineId).ConfigureAwait(false);
        string? endpoint = Endpoint();
        if (endpoint is null) return null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint.TrimEnd('/') + "/v1/validate");
            string body = JsonSerializer.Serialize(new { code, machineId, appVersion = AppVersion() });
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await Client.SendAsync(request).ConfigureAwait(false);
            Diag("HTTP status=" + (int)response.StatusCode);
            if (!response.IsSuccessStatusCode) return await FailureAsync(response).ConfigureAwait(false);
            string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            Diag("body len=" + json.Length);
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                bool ok = root.TryGetProperty("ok", out var okValue) && okValue.GetBoolean();
                string reason = root.TryGetProperty("reason", out var reasonValue) ? reasonValue.GetString() ?? "" : "";
                Diag("parsed ok=" + ok + " reason=" + reason);
                string? name = root.TryGetProperty("name", out var nameValue) && nameValue.ValueKind == JsonValueKind.String
                    ? nameValue.GetString() : null;
                DateTime? expires = ParseDate(root, "expiresUtc");
                DateTime server = ParseDate(root, "serverUtc") ?? DateTime.UtcNow;
                string ticket = root.TryGetProperty("offlineTicket", out var ticketValue) ? ticketValue.GetString() ?? "" : "";
                return new OnlineLicenseResult(ok, reason, name, expires, server, ticket,
                    ok ? LicenseValidationOutcome.Ok : LicenseValidationOutcome.Refused);
            }
            catch
            {
                return Failure("server_unavailable", DateTime.UtcNow);
            }
        }
        catch
        {
            return Failure("offline_unreachable", DateTime.UtcNow, LicenseValidationOutcome.Unreachable);
        }
    }

    /// <summary>Lê o último ticket salvo, conferindo assinatura e máquina antes de usar.</summary>
    public static LicenseTicket? LoadTicket()
    {
        try
        {
            string text = File.ReadAllText(TicketPath);
            return Licensing.VerifyTicket(text, Licensing.MachineId());
        }
        catch { return null; }
    }

    /// <summary>Guarda o ticket somente depois de verificar assinatura e máquina.</summary>
    public static void SaveTicket(string text, string machineId)
    {
        if (Licensing.VerifyTicket(text, machineId) is null) return;
        try
        {
            Directory.CreateDirectory(DataFolder);
            CoreLogic.AtomicWriteAllText(TicketPath, text.Trim());
        }
        catch { /* sem gravação: a validação online do próximo uso resolve */ }
    }

    private static async Task<OnlineLicenseResult> FailureAsync(HttpResponseMessage response)
    {
        int status = (int)response.StatusCode;
        string reason = LicenseRules.ServerFailureReason(status, null);
        DateTime server = DateTime.UtcNow;
        try
        {
            string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string? informed = root.TryGetProperty("reason", out var r) && r.ValueKind == JsonValueKind.String
                ? r.GetString() : null;
            Diag("failure body reason=" + (informed ?? "(vazio)") + "; mapped=" + reason);
            reason = LicenseRules.ServerFailureReason(status, informed);
            server = ParseDate(root, "serverUtc") ?? server;
        }
        catch { /* corpo sem JSON: mantém o motivo pelo status HTTP */ }
        return Failure(reason, server);
    }

    private static OnlineLicenseResult Failure(string reason, DateTime serverUtc,
        LicenseValidationOutcome outcome = LicenseValidationOutcome.ServerError)
        => new(false, reason, null, null, serverUtc, "", outcome);

    private static DateTime? ParseDate(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String &&
           DateTime.TryParse(value.GetString(), CultureInfo.InvariantCulture,
                             DateTimeStyles.RoundtripKind | DateTimeStyles.AdjustToUniversal, out var date)
            ? date
            : null;

    private static string AppVersion()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        return version is null ? "0.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
    }
}
