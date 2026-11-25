using System.IO;
using System.Linq;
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
                var text = new StringBuilder();
                text.AppendLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{origin}] {ex.GetType().Name}: {ex.Message}");
                for (Exception? current = ex; current != null; current = current.InnerException)
                {
                    if (!ReferenceEquals(current, ex))
                        text.AppendLine($"  --- inner {current.GetType().Name}: {current.Message}");
                    if (!string.IsNullOrWhiteSpace(current.StackTrace))
                        text.AppendLine(current.StackTrace);
                }
                text.AppendLine();
                File.AppendAllText(LogPath, text.ToString());
                RotateIfNeeded();
            }
        }
        catch { } // nunca deixar o registro de erro causar outro erro
    }

    /// <summary>Rotaciona por tamanho sem mudar o formato das linhas: .1 é o backup mais recente.</summary>
    private static void RotateIfNeeded()
    {
        try
        {
            var info = new FileInfo(LogPath);
            if (!info.Exists || info.Length <= Retention.ErrorLogMaxBytes) return;
            foreach (var (from, to) in Retention.RotationSteps(LogPath, Retention.ErrorLogBackups))
            {
                try
                {
                    if (!File.Exists(from)) continue;
                    if (File.Exists(to)) File.Delete(to);
                    File.Move(from, to);
                }
                catch { }
            }
        }
        catch { } // o registro de erro nunca pode causar outro erro
    }

    /// <summary>Últimas exceções registradas (uma linha de cabeçalho por erro), para o relatório.</summary>
    public static IReadOnlyList<string> ReadRecent(int max = 20)
    {
        try
        {
            lock (Gate)
            {
                var files = new List<string>();
                for (int i = Retention.ErrorLogBackups; i >= 1; i--) files.Add(LogPath + "." + i);
                files.Add(LogPath);
                if (!files.Any(File.Exists)) return Array.Empty<string>();

                var entries = new List<string>();
                var current = new StringBuilder();
                foreach (string path in files.Where(File.Exists))
                foreach (string line in File.ReadLines(path))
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
