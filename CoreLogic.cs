using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace PurgeX;

/// <summary>
/// Regras puras do Otimizador (sem WPF, registro ou hardware). Ficam isoladas aqui para poderem
/// ser executadas pelos testes automatizados em PurgeX.Tests.
/// </summary>
public static class CoreLogic
{
    /// <summary>
    /// Tamanho/posição iniciais da janela dentro da área útil do monitor. Nunca devolve valores
    /// maiores que a área útil, mesmo que os mínimos do XAML sejam maiores que ela.
    /// </summary>
    public static (double Width, double Height, double Left, double Top) FitWindowToWorkArea(
        double width, double height, double minWidth, double minHeight,
        double workLeft, double workTop, double workWidth, double workHeight)
    {
        if (workWidth <= 0 || workHeight <= 0) return (width, height, double.NaN, double.NaN);
        minWidth = Math.Min(minWidth, workWidth);
        minHeight = Math.Min(minHeight, workHeight);
        width = Math.Clamp(Math.Min(width, workWidth), minWidth, workWidth);
        height = Math.Clamp(Math.Min(height, workHeight), minHeight, workHeight);
        return (width, height,
                workLeft + Math.Max(0, (workWidth - width) / 2),
                workTop + Math.Max(0, (workHeight - height) / 2));
    }

    /// <summary>
    /// Lê o tamanho pedido em "--window=3440x1440" para os testes de layout. Fora desses limites o
    /// argumento é ignorado, para que um valor absurdo não derrube a janela real.
    /// </summary>
    public static (double Width, double Height)? ParseWindowSize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string[] parts = value.Split(new[] { 'x', 'X' }, 2);
        if (parts.Length != 2) return null;
        if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double width) ||
            !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double height)) return null;
        if (width < 320 || width > 7680 || height < 240 || height > 4320) return null;
        return (width, height);
    }

    /// <summary>Ajustes que não entram no preset "Otimizar para jogos" (só em "Máximo desempenho").</summary>
    public static readonly HashSet<string> MaxPerfOnlyTweakIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "hibernation", "compactos"
    };

    public static bool IsGameSafeTweak(string? id) =>
        !string.IsNullOrWhiteSpace(id) && !MaxPerfOnlyTweakIds.Contains(id);

    /// <summary>Ajustes usados no preset "Economia de bateria".</summary>
    public static bool IsBatterySaverTweak(string? id) =>
        id is not null &&
        (id.Equals("backgroundapps", StringComparison.OrdinalIgnoreCase) ||
         id.Equals("visualfx", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Interpreta a resposta do DISM sobre um recurso opcional. Mantém a regra antiga: "Enabled Pending"
    /// também conta como habilitado, porque contém "State : Enabled".
    /// </summary>
    public static bool DismFeatureEnabled(string? output) =>
        output is not null &&
        (output.Contains("State : Enabled", StringComparison.OrdinalIgnoreCase) ||
         output.Contains("Estado : Habilitado", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Acrescenta uma linha ao log rolante de sfc/DISM. Só descarta as linhas mais antigas quando o
    /// leitor está no fim: se ele rolou para ler, remover linhas de cima desloca o texto à vista.
    /// </summary>
    public static string AppendBoundedLog(string existing, string text, bool atEnd, int maxLines = 300)
    {
        string all = existing + text;
        if (!atEnd || maxLines <= 0) return all;
        var lines = all.Split('\n');
        return lines.Length > maxLines ? string.Join("\n", lines.TakeLast(maxLines)) : all;
    }

    /// <summary>Extrai o percentual de saídas como "Verificação 42% concluída" ou "[==== 75% ====]".</summary>
    public static int? ParsePercent(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        foreach (Match m in Regex.Matches(line, @"(\d{1,3}(?:[.,]\d+)?)\s*%"))
        {
            if (double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float,
                                CultureInfo.InvariantCulture, out double v) && v >= 0 && v <= 100)
                return (int)Math.Round(v, MidpointRounding.AwayFromZero);
        }
        return null;
    }

    public static string FormatElapsed(TimeSpan t)
    {
        if (t.TotalHours >= 1) return $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
        return $"{t.Minutes:00}:{t.Seconds:00}";
    }

    /// <summary>Grava um arquivo inteiro trocando o arquivo antigo de uma vez (sem meio-arquivo corrompido).</summary>
    public static void AtomicWriteAllText(string path, string content)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Caminho inválido.", nameof(path));
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = path + ".tmp";
        try
        {
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp))
            {
                try { File.Delete(tmp); } catch { }
            }
        }
    }

    /// <summary>Texto da confirmação para desfazer só a última ação registrada.</summary>
    public static string BuildUndoConfirmation(string actionName, DateTime when, int tweakCount) =>
        $"Desfazer \"{actionName}\" ({when:dd/MM HH:mm})?\n\n" +
        $"Volta {tweakCount} ajuste(s) ao estado em que estavam antes dessa ação. Nada mais será alterado.";

    /// <summary>Feed padrão. Quem distribui o app pode trocar isso na página Atualizações.</summary>
    public const string DefaultUpdateFeedUrl = "https://github.com/srpapai/purgex/releases/latest";

    /// <summary>
    /// Define qual feed usar. A escolha feita pelo usuário na interface vale mais que os arquivos do build
    /// (sem-update.txt / update-feed.txt), que só fornecem um padrão para instalações novas.
    /// </summary>
    public static string EffectiveFeedUrl(string? savedFeed, bool userConfigured, string? buildFeed,
                                          bool disableUpdates, string defaultFeed)
    {
        if (userConfigured) return savedFeed ?? "";
        if (disableUpdates) return "";
        if (!string.IsNullOrWhiteSpace(buildFeed)) return buildFeed;
        return savedFeed ?? defaultFeed;
    }

    /// <summary>Regras da verificação automática: só consulta se ligada, com feed e após o intervalo escolhido.</summary>
    public static bool ShouldCheckForUpdates(bool enabled, string? feedUrl, DateTime? lastCheckUtc,
                                             int intervalHours, DateTime nowUtc)
    {
        if (!enabled || string.IsNullOrWhiteSpace(feedUrl)) return false;
        if (lastCheckUtc is not DateTime last) return true;
        int hours = Math.Clamp(intervalHours, 1, 24 * 30);
        return (nowUtc - last.ToUniversalTime()).TotalHours >= hours;
    }

    /// <summary>Nome do botão da sidebar que abre uma página (ex.: PageOptimize → NavOptimize).</summary>
    public static string? NavNameForPage(string? page)
    {
        if (string.IsNullOrWhiteSpace(page) || !page.StartsWith("Page", StringComparison.Ordinal) || page.Length <= 4)
            return null;
        return "Nav" + page[4..];
    }

    /// <summary>Converte a URL da página de releases na URL da API do GitHub (null se não for um link do GitHub).</summary>
    public static string? ApiUrlFromReleasesUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        string s = url.Trim().TrimEnd('/');
        const string prefix = "https://github.com/";
        if (!s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        string[] parts = s[prefix.Length..].Split('/');
        if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1])) return null;
        return $"https://api.github.com/repos/{parts[0]}/{parts[1]}/releases/latest";
    }

    /// <summary>Compara a versão instalada com a tag publicada (v0.19, 0.19.0, etc.).</summary>
    public static bool IsNewerVersion(string? current, string? latest)
    {
        if (string.IsNullOrWhiteSpace(latest) || !Version.TryParse(current, out var cur)) return false;
        string tag = latest.Trim().TrimStart('v', 'V');
        if (!Version.TryParse(tag, out var remote)) return false;
        return remote > cur;
    }

    /// <summary>Verifica se uma janela ocupa o monitor onde está (jogo em tela cheia/sem bordas).</summary>
    public static bool IsFullscreen(int width, int height, int monitorWidth, int monitorHeight, int tolerance = 8)
    {
        if (width <= 0 || height <= 0 || monitorWidth <= 0 || monitorHeight <= 0) return false;
        tolerance = Math.Clamp(tolerance, 0, 100);
        return width >= monitorWidth - tolerance && height >= monitorHeight - tolerance;
    }

    public static int UsedPercent(long totalBytes, long availableBytes)
    {
        if (totalBytes <= 0 || availableBytes < 0) return 0;
        double used = (1.0 - (double)availableBytes / totalBytes) * 100.0;
        return (int)Math.Clamp(Math.Round(used, MidpointRounding.AwayFromZero), 0, 100);
    }

    /// <summary>Só limpa quando a RAM usada passa do limite (não gasta esforço à toa).</summary>
    public static bool ShouldAutoClean(long totalBytes, long availableBytes, int thresholdPercent)
    {
        if (totalBytes <= 0 || availableBytes < 0) return false;
        thresholdPercent = Math.Clamp(thresholdPercent, 1, 99);
        return UsedPercent(totalBytes, availableBytes) >= thresholdPercent;
    }

    /// <summary>Texto de confirmação mostrado antes de aplicar um preset com vários ajustes.</summary>
    public static string BuildImpactMessage(string presetName, IReadOnlyList<string> items, string note)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Aplicar o preset \"{presetName}\"?");
        sb.AppendLine();
        sb.AppendLine($"Serão alterados {items.Count} ajuste(s) do Windows:");
        foreach (var item in items.Take(10)) sb.AppendLine("  • " + item);
        if (items.Count > 10) sb.AppendLine($"  • ... e mais {items.Count - 10} ajuste(s)");
        sb.AppendLine();
        sb.AppendLine("Os valores originais são guardados e podem ser revertidos com \"Restaurar originais\".");
        if (!string.IsNullOrWhiteSpace(note)) sb.AppendLine(note);
        return sb.ToString().TrimEnd();
    }

    /// <summary>Linha do histórico persistido (lógica pura para poder ser testada sem WPF).</summary>
    public static string ChangeLine(DateTime when, string name, string detail, bool hasUndo)
    {
        string text = $"{when:dd/MM HH:mm} · {(string.IsNullOrWhiteSpace(name) ? "Alteração" : name)}";
        string trimmed = (detail ?? "").Trim();
        if (trimmed.Length > 0) text += " · " + (trimmed.Length > 90 ? trimmed[..90] + "…" : trimmed);
        if (!hasUndo) text += " · sem desfazer automático";
        return text;
    }
}
