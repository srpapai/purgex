using Microsoft.Win32;

namespace PurgeX;

/// <summary>Detecta o Ryzen Master pelo registro, sem precisar abrir ou instalar nada.</summary>
public static class RyzenMasterDetector
{
    public static bool Installed()
    {
        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            foreach (string root in new[]
                     {
                         @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                         @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
                     })
            {
                using var key = hklm.OpenSubKey(root);
                if (key == null) continue;
                foreach (string sub in key.GetSubKeyNames())
                {
                    using var entry = key.OpenSubKey(sub);
                    string? name = entry?.GetValue("DisplayName")?.ToString();
                    if (!string.IsNullOrWhiteSpace(name) && name.Contains("Ryzen Master", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
        }
        catch { }
        return false;
    }
}
