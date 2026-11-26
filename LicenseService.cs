using System;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace PurgeX;

/// <summary>Resposta do servidor de licenças. TicketText já vem verificado pelo chamador.</summary>
public sealed record OnlineLicenseResult(bool Ok, string Reason, string? Name, DateTime? ExpiresUtc,
    DateTime ServerUtc, string TicketText);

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
            return uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp ? url : null;
        }
        catch { return null; }
    }

    /// <summary>Consulta o Worker. Qualquer falha de rede devolve null para o modo offline assumir.</summary>
    public static async Task<OnlineLicenseResult?> ValidateAsync(string code, string machineId)
    {
        string? endpoint = Endpoint();
        if (endpoint is null) return null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint.TrimEnd('/') + "/v1/validate");
            string body = JsonSerializer.Serialize(new { code, machineId, appVersion = AppVersion() });
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await Client.SendAsync(request).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            bool ok = root.TryGetProperty("ok", out var okValue) && okValue.GetBoolean();
            string reason = root.TryGetProperty("reason", out var reasonValue) ? reasonValue.GetString() ?? "" : "";
            string? name = root.TryGetProperty("name", out var nameValue) && nameValue.ValueKind == JsonValueKind.String
                ? nameValue.GetString() : null;
            DateTime? expires = ParseDate(root, "expiresUtc");
            DateTime server = ParseDate(root, "serverUtc") ?? DateTime.UtcNow;
            string ticket = root.TryGetProperty("offlineTicket", out var ticketValue) ? ticketValue.GetString() ?? "" : "";
            return new OnlineLicenseResult(ok, reason, name, expires, server, ticket);
        }
        catch { return null; }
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

    private static DateTime? ParseDate(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String &&
           DateTime.TryParse(value.GetString(), out var date)
            ? date.ToUniversalTime()
            : null;

    private static string AppVersion()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        return version is null ? "0.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
    }
}
