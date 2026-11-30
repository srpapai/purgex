using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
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
        if (!ok)
            return new LocalScanResult($"Pacote v{package.Tag} encontrado, mas o SHA-256 NÃO confere. Não instale.",
                package, true, false);

        // SHA-256 só prova integridade: o arquivo de hash está junto do exe, então exige autenticidade também.
        if (!VerifySignature(package.ExePath))
            return new LocalScanResult($"Pacote v{package.Tag} encontrado, mas a assinatura digital não é válida. Não instale.",
                package, true, false);

        return new LocalScanResult($"Pacote v{package.Tag} encontrado. SHA-256 confere e assinatura válida.",
            package, true, true);
    }

    /// <summary>Permite testar a decisão sobre a assinatura sem depender de um certificado real.</summary>
    internal static Func<string, bool>? SignatureVerifierOverride { get; set; }

    /// <summary>Exige WinVerifyTrust OK e certificado com CN=Srpapai (mesmo critério de DriverManager.VerifyPublisher).</summary>
    private static bool VerifySignature(string exePath)
    {
        try
        {
            bool trusted = SignatureVerifierOverride?.Invoke(exePath) ?? SignatureIsTrusted(exePath);
            if (!trusted) return false;
            // Com override (testes), ele já representa a decisão completa sobre a assinatura.
            if (SignatureVerifierOverride is not null) return true;
#pragma warning disable SYSLIB0057
            using var cert = X509Certificate.CreateFromSignedFile(exePath);
            string subject = new X509Certificate2(cert).Subject;
#pragma warning restore SYSLIB0057
            return subject.Contains("CN=Srpapai", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    // ---- WinVerifyTrust autocontido: nenhuma dependência de outro arquivo do projeto ----
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct LocalWinTrustFileInfo
    {
        public uint cbStruct;
        [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LocalWinTrustData
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false)]
    private static extern int LocalWinVerifyTrust(IntPtr hwnd,
        [MarshalAs(UnmanagedType.LPStruct)] Guid pgActionID, ref LocalWinTrustData pWVTData);

    /// <summary>Confere a assinatura Authenticode pelo Windows; true somente se WinVerifyTrust retornar 0.</summary>
    private static bool SignatureIsTrusted(string path)
    {
        var file = new LocalWinTrustFileInfo { pcwszFilePath = path };
        file.cbStruct = (uint)Marshal.SizeOf<LocalWinTrustFileInfo>();
        IntPtr pFile = Marshal.AllocHGlobal(Marshal.SizeOf<LocalWinTrustFileInfo>());
        try
        {
            Marshal.StructureToPtr(file, pFile, false);
            var data = new LocalWinTrustData
            {
                dwUIChoice = 2,          // WTD_UI_NONE
                fdwRevocationChecks = 0, // WTD_REVOKE_NONE
                dwUnionChoice = 1,       // WTD_CHOICE_FILE
                pFile = pFile,
                dwStateAction = 0,       // WTD_STATEACTION_IGNORE
                dwProvFlags = 0x10,      // WTD_REVOCATION_CHECK_NONE
            };
            data.cbStruct = (uint)Marshal.SizeOf<LocalWinTrustData>();
            return LocalWinVerifyTrust(new IntPtr(-1),
                new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"), ref data) == 0;
        }
        finally
        {
            Marshal.DestroyStructure<LocalWinTrustFileInfo>(pFile);
            Marshal.FreeHGlobal(pFile);
        }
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
        try
        {
            var psi = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
            psi.ArgumentList.Add(folder);
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            try { ErrorLog.Append("LocalUpdateService.OpenInExplorer" + ": " + folder, ex); } catch { }
        }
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
        try
        {
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            try { ErrorLog.Append("LocalUpdateService.StartInstaller" + ": " + package.Folder, ex); } catch { }
            throw new InvalidOperationException("Não foi possível iniciar o instalador. Tente abrir a pasta da atualização e executar o instalador manualmente.", ex);
        }
    }
}
