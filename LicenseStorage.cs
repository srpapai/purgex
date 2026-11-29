using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PurgeX;

/// <summary>
/// Formato do arquivo license.json. O DPAPI dá apenas confidencialidade local;
/// a autoridade da licença continua sendo a assinatura RSA conferida em Licensing.Verify().
/// </summary>
internal static class LicenseStorage
{
    /// <summary>Lê o código salvo e migra o formato antigo em texto puro, registrando falhas sem expor o valor.</summary>
    public static string? ReadCode(string path, Func<byte[], byte[]>? unprotect = null)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            if (root.TryGetProperty("CodeProtected", out var protectedCode) &&
                protectedCode.ValueKind == JsonValueKind.String)
            {
                byte[] bytes = Convert.FromBase64String(protectedCode.GetString() ?? "");
                Func<byte[], byte[]> decrypt = unprotect ?? DefaultUnprotect;
                return Encoding.UTF8.GetString(decrypt(bytes));
            }

            // Formato antigo: texto puro. Migrar antes de devolver, sem nunca bloquear o usuário.
            if (root.TryGetProperty("Code", out var plainCode) &&
                plainCode.ValueKind == JsonValueKind.String)
            {
                string? code = plainCode.GetString();
                if (string.IsNullOrWhiteSpace(code)) return null;
                // O arquivo legado permanece intacto se falhar; a próxima leitura repete a migração.
                try { Save(path, code); }
                catch
                {
                    // Sem o valor da chave: não reaproveitamos a mensagem da exceção original.
                    ErrorLog.Append("licenca.migracao",
                        new InvalidOperationException("Migração do código legado para o formato protegido falhou; nova tentativa na próxima leitura."));
                }
                return code;
            }
            return null;
        }
        catch { return null; }
    }

    /// <summary>Grava o código cifrado para o usuário atual, em escrita atômica.</summary>
    public static void Save(string path, string code, Func<byte[], byte[]>? protect = null)
    {
        Func<byte[], byte[]> encrypt = protect ?? DefaultProtect;
        byte[] protectedBytes = encrypt(Encoding.UTF8.GetBytes(code.Trim()));
        CoreLogic.AtomicWriteAllText(path,
            JsonSerializer.Serialize(new { CodeProtected = Convert.ToBase64String(protectedBytes) }));
    }

    private static byte[] DefaultProtect(byte[] plain) =>
        ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);

    private static byte[] DefaultUnprotect(byte[] cipher) =>
        ProtectedData.Unprotect(cipher, null, DataProtectionScope.CurrentUser);
}
