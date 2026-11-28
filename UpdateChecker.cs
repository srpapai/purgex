using System.Net.Http;
using System.Text.Json;

namespace PurgeX;

/// <summary>Última release publicada no GitHub, usada apenas para avisar que existe versão nova.</summary>
public sealed record UpdateInfo(string Tag, string Url, string Body = "");

public static class UpdateChecker
{
    public const string ReleasesUrl = CoreLogic.DefaultUpdateFeedUrl;
    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PurgeX-Updater");
        return client;
    }
    /// <summary>Consulta a API pública do GitHub. Nunca baixa nem executa nada automaticamente.</summary>
    /// <param name="releasesUrl">Página de releases configurada; vazia/inválida desativa a consulta (build privado).</param>
    public static async Task<UpdateInfo?> CheckAsync(string? releasesUrl = null, CancellationToken ct = default)
    {
        string? apiUrl = CoreLogic.ApiUrlFromReleasesUrl(releasesUrl);
        if (apiUrl == null) return null;
        using var response = await Client.GetAsync(apiUrl, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        var root = doc.RootElement;
        string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
        string url = root.TryGetProperty("html_url", out var u) ? u.GetString() ?? "" : "";
        string body = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        if (string.IsNullOrWhiteSpace(tag)) return null;
        return new UpdateInfo(tag, string.IsNullOrWhiteSpace(url) ? (releasesUrl ?? ReleasesUrl) : url, body ?? "");
    }
}
