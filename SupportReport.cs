using System;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PurgeX;

/// <summary>
/// Contexto do relatório de suporte: vive só na memória do processo. Nada é gravado em arquivo,
/// registry ou settings.json, e nenhuma rede é usada.
/// </summary>
internal static class SupportReportContext
{
    public static string CurrentPage { get; set; } = "—";
    public static string LastErrorPage { get; set; } = "nenhuma nesta sessão";
    public static string LastResult { get; set; } = "nenhum nesta sessão";
    public static string HealthSummary { get; set; } = "";
    public static string LastProfileAction { get; set; } = "";
    public static string LastUpdateTag { get; set; } = "";
    public static string LastUpdateCheckUtc { get; set; } = "";
    public static string LastActionsSummary { get; set; } = "";
    public static string CurrentProfile { get; set; } = "";
    public static string SnapshotsSummary { get; set; } = "";
}

/// <summary>
/// Formata um resumo curto e sanitizado para o usuário copiar. A formatação é pura (testável);
/// a captura apenas lê versão do assembly, versão do Windows e o contexto acima.
/// </summary>
internal static class SupportReport
{
    private const int ResultLimit = 160;

    public static string Build(string version, string windows, string currentPage,
                               string lastErrorPage, string lastResult,
                               string healthSummary = "", string lastProfileAction = "")
    {
        var sb = new StringBuilder();
        sb.AppendLine("PURGEX \u00B7 RELATÓRIO DE SUPORTE (sanitizado)");
        sb.AppendLine("Versão: " + Short(version, 40));
        sb.AppendLine("Windows: " + Short(windows, 80));
        sb.AppendLine("Página atual: " + Short(currentPage, 60));
        sb.AppendLine("Página do último erro: " + Short(lastErrorPage, 60));
        if (!string.IsNullOrWhiteSpace(healthSummary))
            sb.AppendLine("Saúde do PC: " + Short(Sanitize(healthSummary), 120));
        if (!string.IsNullOrWhiteSpace(lastProfileAction))
            sb.AppendLine("Última ação/perfil: " + Short(Sanitize(lastProfileAction), 120));
        sb.AppendLine("Último resultado: " + Sanitize(lastResult));
        sb.Append("Nada foi enviado; nenhum arquivo foi gravado por esta ação.");
        return sb.ToString();
    }

    public static string Capture(string currentPage)
    {
        string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "desconhecida";
        return Build(version, Environment.OSVersion.VersionString, currentPage,
                     SupportReportContext.LastErrorPage, SupportReportContext.LastResult,
                     SupportReportContext.HealthSummary, SupportReportContext.LastProfileAction);
    }

    private static string Short(string? value, int limit)
    {
        string text = string.IsNullOrWhiteSpace(value) ? "—" : value;
        text = Regex.Replace(text, @"\s+", " ").Trim();
        return text.Length <= limit ? text : text[..(limit - 3)] + "...";
    }

    private static string Sanitize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "nenhum nesta sessão";

        // Descarta quadros de stack trace: são longos e podem conter caminhos do usuário.
        var lines = value.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                         .Where(l => !Regex.IsMatch(l, @"^\s*(at|em)\s+\S+\s*\("));
        string text = string.Join(" ", lines);

        if (Environment.MachineName.Length > 2)
        {
            text = Regex.Replace(text, @"\b" + Regex.Escape(Environment.MachineName) + @"\b",
                                 "[computador]", RegexOptions.IgnoreCase);
        }
        text = Regex.Replace(text, @"(?i)[A-Za-z]:\\Users\\[^\\\s]+", "[perfil]");
        text = Regex.Replace(text, @"(?i)%(USERPROFILE|APPDATA|LOCALAPPDATA)%((\\[^\s]+)?)", "[perfil]");
        text = Regex.Replace(text, @"(?i)\bPX-[A-Za-z0-9-]+\b", "[identificador]");
        text = Regex.Replace(text,
            @"(?i)\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b",
            "[identificador]");
        text = Regex.Replace(text, @"(?i)\b(https?://|www\.)\S+", "[link]");
        text = Regex.Replace(text, @"\s+", " ").Trim();

        return text.Length <= ResultLimit ? text : text[..(ResultLimit - 3)] + "...";
    }

    public static string CaptureJson(string currentPage)
    {
        var obj = BuildDiagnosticObject(currentPage);
        return JsonSerializer.Serialize(obj, new JsonSerializerOptions { WriteIndented = true });
    }

    public static string CaptureHtml(string currentPage)
    {
        var o = BuildDiagnosticObject(currentPage);
        static string E(string? s) => System.Net.WebUtility.HtmlEncode(s ?? "");
        var sb = new StringBuilder();
        sb.AppendLine("<!doctype html><html><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>");
        sb.AppendLine("<title>PurgeX Diagnóstico</title><style>body{font-family:Segoe UI,Arial,sans-serif;background:#111;color:#eee;margin:24px} .card{background:#1b1b1b;border:1px solid #333;border-radius:10px;padding:14px;margin:0 0 12px} h1{font-size:20px;margin:0 0 12px} h2{font-size:13px;color:#aaa;margin:0 0 8px;text-transform:uppercase} .k{color:#aaa} pre{white-space:pre-wrap;word-break:break-word;margin:0}</style></head><body>");
        sb.AppendLine("<h1>PurgeX · Diagnóstico (sanitizado)</h1>");
        void Card(string title, params (string k, string v)[] rows)
        {
            sb.AppendLine("<div class='card'><h2>" + E(title) + "</h2>");
            foreach (var (k, v) in rows) sb.AppendLine("<div><span class='k'>" + E(k) + ":</span> " + E(v) + "</div>");
            sb.AppendLine("</div>");
        }
        Card("App", ("Versão", o.Version), ("Windows", o.Windows), ("Página atual", o.CurrentPage), ("Gerado em", o.GeneratedAt));
        Card("Estado", ("Saúde do PC", o.HealthSummary), ("Última ação/perfil", o.LastProfileAction), ("Último resultado", o.LastResult), ("Página do último erro", o.LastErrorPage));
        Card("Atualização", ("Tag conhecida", o.LastUpdateTag), ("Última verificação", o.LastUpdateCheckUtc));
        Card("Perfis/Snapshots", ("Perfil atual", o.CurrentProfile), ("Snapshots", o.SnapshotsSummary));
        sb.AppendLine("<div class='card'><h2>Últimas ações</h2><pre>" + E(o.LastActionsSummary) + "</pre></div>");
        sb.AppendLine("<div class='card'><h2>Observação</h2><div>Nada foi enviado; nenhum arquivo foi gravado por esta ação além do export escolhido.</div></div>");
        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    /// <summary>
    /// Gera o relatório no formato indicado pela extensão de <paramref name="path"/> e grava em UTF-8.
    /// Não abre diálogos nem exibe mensagens: cada chamador mantém seu SaveFileDialog e seu feedback.
    /// </summary>
    public static void Export(string path, string currentPage, string? textPage = null)
    {
        string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        string content = ext switch
        {
            ".json" => CaptureJson(currentPage),
            ".html" or ".htm" => CaptureHtml(currentPage),
            _ => Capture(textPage ?? currentPage)
        };
        System.IO.File.WriteAllText(path, content, System.Text.Encoding.UTF8);
    }

    private sealed record DiagnosticObject(string Version, string Windows, string CurrentPage, string GeneratedAt, string HealthSummary, string LastProfileAction, string LastResult, string LastErrorPage, string LastUpdateTag, string LastUpdateCheckUtc, string LastActionsSummary, string CurrentProfile, string SnapshotsSummary);

    private static DiagnosticObject BuildDiagnosticObject(string currentPage)
    {
        string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "desconhecida";
        return new DiagnosticObject(
            Short(version, 40),
            Short(Environment.OSVersion.VersionString, 80),
            Short(currentPage, 60),
            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Short(Sanitize(SupportReportContext.HealthSummary), 120),
            Short(Sanitize(SupportReportContext.LastProfileAction), 160),
            Sanitize(SupportReportContext.LastResult),
            Short(Sanitize(SupportReportContext.LastErrorPage), 60),
            Short(Sanitize(SupportReportContext.LastUpdateTag ?? ""), 40),
            Short(Sanitize(SupportReportContext.LastUpdateCheckUtc ?? ""), 40),
            Short(Sanitize(SupportReportContext.LastActionsSummary), 1200),
            Short(Sanitize(SupportReportContext.CurrentProfile), 80),
            Short(Sanitize(SupportReportContext.SnapshotsSummary), 400));
    }
}
