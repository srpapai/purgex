using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace PurgeX;

/// <summary>Resultado da procura por um pacote local (somente leitura; nada é baixado).</summary>
public sealed record LocalScanResult(string Message, CoreLogic.LocalUpdatePackage? Package,
    bool HashFilePresent, bool HashVerified);

/// <summary>
/// Atualização pela pasta local PurgeX-para-mim. Caminho paralelo e manual: não mexe no feed do GitHub,
/// não consulta a internet e não altera LastUpdateTag/LastUpdateCheckUtc.
/// </summary>
public static class LocalUpdateService
{
    /// <summary>Pasta detectada a partir do executável; em instalação padrão, o irmão de Program Files\PurgeX.</summary>
    public static string DefaultRootHint =>
        CoreLogic.FindPackagesRoot(AppContext.BaseDirectory) ??
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "PurgeX-para-mim"));

    /// <summary>Procura o pacote local mais novo e confere o SHA256.txt quando ele existe.</summary>
    public static LocalScanResult Scan(string? root, string currentVersion)
    {
        string folder = string.IsNullOrWhiteSpace(root) ? DefaultRootHint : Path.GetFullPath(root.Trim());
        if (!Directory.Exists(folder))
            return new LocalScanResult($"Pasta de pacotes não encontrada: {folder}", null, false, false);

        var package = CoreLogic.BestLocalPackage(folder, currentVersion);
        if (package is null)
            return new LocalScanResult($"Nenhum pacote mais novo que v{currentVersion} em {folder}", null, false, false);

        if (package.HashPath is null)
            return new LocalScanResult($"Pacote v{package.Tag} encontrado, mas sem SHA256.txt. " +
                "Confira o executável antes de instalar.", package, false, false);

        bool ok = VerifySha256(package.ExePath, package.HashPath);
        return new LocalScanResult(ok
                ? $"Pacote v{package.Tag} encontrado. SHA-256 confere."
                : $"Pacote v{package.Tag} encontrado, mas o SHA-256 NÃO confere. Não instale.",
            package, true, ok);
    }

    /// <summary>Compara o hash do executável com o primeiro token do SHA256.txt.</summary>
    public static bool VerifySha256(string exePath, string hashFile)
    {
        try
        {
            string expected = (File.ReadAllText(hashFile).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault() ?? "").Trim();
            if (expected.Length < 64) return false;
            using var stream = File.OpenRead(exePath);
            string actual = Convert.ToHexString(SHA256.HashData(stream));
            return string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase);
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>Abre a pasta do pacote no Explorer; nunca executa o instalador sem confirmação.</summary>
    public static void OpenInExplorer(string folder)
    {
        var psi = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
        psi.ArgumentList.Add(folder);
        Process.Start(psi);
    }

    /// <summary>
    /// Delega ao instalador já usado pela publicação local. O PURGEX será fechado por ele (-Force).
    /// </summary>
    public static void StartInstaller(CoreLogic.LocalUpdatePackage package)
    {
        string script = Path.Combine(package.Folder, "instalar.ps1");
        if (!File.Exists(script)) throw new FileNotFoundException("instalar.ps1 não está neste pacote.", script);
        var psi = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = true,
            Verb = "RunAs",
            WorkingDirectory = package.Folder
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-File");
        psi.ArgumentList.Add(script);
        psi.ArgumentList.Add("-Exe");
        psi.ArgumentList.Add(package.ExePath);
        psi.ArgumentList.Add("-Force");
        Process.Start(psi);
    }
}
