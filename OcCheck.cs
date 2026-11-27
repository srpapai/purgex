using System.Diagnostics.Eventing.Reader;
using System.Management;

namespace PurgeX;

/// <summary>Apoio da aba PURGEX OC: procura erros de hardware no registro do Windows e identifica a placa-mãe.</summary>
public static class OcCheck
{
    // O Event Log é caro de varrer (dois EventLogReader completos). Dashboard e PURGEX OC pedem a
    // mesma janela de 7 dias; uma leitura compartilhada com validade curta evita o trabalho duplicado.
    private static readonly object _errorsGate = new();
    private static HardwareErrors? _errorsCached;
    private static DateTime _errorsCachedAt = DateTime.MinValue;
    private static DateTime _errorsSinceCached = DateTime.MinValue;

    /// <summary>
    /// Conta erros WHEA (CPU/RAM/PCIe) e reinícios do driver de vídeo desde o instante informado.
    /// Reaproveita a leitura por até 60 s; use <paramref name="force"/> numa ação explícita do usuário.
    /// </summary>
    public static HardwareErrors ErrorsSince(DateTime since, bool force = false)
    {
        if (!force)
        {
            lock (_errorsGate)
            {
                if (_errorsCached is not null
                    && (DateTime.Now - _errorsCachedAt).TotalSeconds < 60
                    && Math.Abs((since - _errorsSinceCached).TotalMinutes) < 2)
                    return _errorsCached;
            }
        }

        string t = since.ToUniversalTime().ToString("o");
        HardwareErrors result;
        try
        {
            int whea = Count($"*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and TimeCreated[@SystemTime>='{t}']]]", out string? lastWhea);
            int gpu = Count($"*[System[((Provider[@Name='nvlddmkm'] and (EventID=13 or EventID=153)) or (Provider[@Name='Display'] and EventID=4101) or Provider[@Name='amdkmdag']) and TimeCreated[@SystemTime>='{t}']]]", out string? lastGpu);
            result = new HardwareErrors(whea, gpu, lastWhea ?? lastGpu, null);
        }
        catch (Exception ex)
        {
            result = new HardwareErrors(0, 0, null, ex.Message);
        }

        lock (_errorsGate)
        {
            _errorsCached = result;
            _errorsCachedAt = DateTime.Now;
            _errorsSinceCached = since;
        }
        return result;
    }

    private static int Count(string xpath, out string? last)
    {
        last = null;
        int n = 0;
        using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, xpath) { ReverseDirection = true });
        for (EventRecord? rec = reader.ReadEvent(); rec != null; rec = reader.ReadEvent())
        {
            using (rec)
            {
                if (n == 0)
                {
                    string text;
                    try { text = rec.FormatDescription() ?? ""; } catch { text = ""; }
                    last = $"{rec.TimeCreated:dd/MM HH:mm} \u00B7 {rec.ProviderName} {rec.Id}"
                         + (text.Length > 0 ? " \u00B7 " + text.Split('\n')[0].Trim() : "");
                }
                n++;
            }
        }
        return n;
    }

    public static (string Maker, string Model) Motherboard()
    {
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard");
            foreach (ManagementObject mo in s.Get())
                return (mo["Manufacturer"]?.ToString()?.Trim() ?? "", mo["Product"]?.ToString()?.Trim() ?? "");
        }
        catch { }
        return ("", "");
    }
}
