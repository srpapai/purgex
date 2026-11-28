using System;
using System.Linq;
using System.Reflection;
using System.Text;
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
}
