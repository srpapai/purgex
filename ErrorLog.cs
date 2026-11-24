using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace PurgeX;

/// <summary>
/// Registro local de exceções não tratadas. Os handlers de eventos do WPF são <c>async void</c> em vários pontos;
/// sem isto, uma falha nesses handlers desaparecia sem deixar rastro.
/// </summary>
internal static class ErrorLog
{
    private static readonly object Gate = new();

    private static string LogPath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PurgeX", "erros.log");

    public static void Append(string origin, Exception ex)
    {
        try
        {
            lock (Gate)
            {
                string dir = System.IO.Path.GetDirectoryName(LogPath) ?? "";
                Directory.CreateDirectory(dir);
                File.AppendAllText(LogPath,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{origin}] {ex.GetType().Name}: {ex.Message}{Environment.NewLine}" +
                    $"{ex.StackTrace}{Environment.NewLine}{Environment.NewLine}");
            }
        }
        catch { } // nunca deixar o registro de erro causar outro erro
    }

    /// <summary>Últimas exceções registradas (uma linha de cabeçalho por erro), para o relatório.</summary>
    public static IReadOnlyList<string> ReadRecent(int max = 20)
    {
        try
        {
            lock (Gate)
            {
                if (!File.Exists(LogPath)) return Array.Empty<string>();
                var entries = new List<string>();
                var current = new StringBuilder();
                foreach (string line in File.ReadLines(LogPath))
                {
                    if (Regex.IsMatch(line, @"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} \["))
                    {
                        if (current.Length > 0) entries.Add(current.ToString().TrimEnd());
                        current.Clear();
                        current.AppendLine(line);
                    }
                    else if (current.Length > 0) current.AppendLine(line);
                }
                if (current.Length > 0) entries.Add(current.ToString().TrimEnd());
                return entries.Skip(Math.Max(0, entries.Count - max)).ToList();
            }
        }
        catch { return Array.Empty<string>(); }
    }
}
