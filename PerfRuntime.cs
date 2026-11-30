using LibreHardwareMonitor.Hardware;

namespace PurgeX;

// Tipos de linha usados pelos medidores e tabelas. Antes eram aninhados em MainWindow;
// agora são compartilhados entre a janela e os UserControls.
public sealed record MeterItem(string Label, string Value, double Fraction);
public sealed record MemRow(string Label, string Value, string Hint);
public sealed record GuideStep(string Number, string Title, string Where, string Text);

/// <summary>
/// Estado e serviços compartilhados pelas páginas de desempenho (gargalo, overlay, bench, stress e OC).
/// A janela cria uma única instância e a injeta em todas elas: é aqui que vivem os bloqueios
/// de "um teste por vez" e as leituras de sensores usadas por mais de uma aba.
/// </summary>
public sealed class PerfRuntime
{
    public AppSettings Settings { get; init; } = null!;
    public SensorMonitor Monitor { get; init; } = null!;
    public FrameMonitor Frames { get; init; } = null!;
    public BenchRenderer Bench { get; init; } = null!;
    public StressTester Stress { get; init; } = null!;
    public GpuBurn Burn { get; init; } = null!;

    public List<GpuInfo> Gpus { get; set; } = new();
    public string CpuName { get; set; } = "";
    public string GpuName { get; set; } = "";
    public double CpuIdx { get; set; } = 80;
    public double GpuIdx { get; set; } = 50;
    public List<DriveCard> Drives { get; set; } = new();
    public IReadOnlyList<Tweak> Tweaks { get; set; } = Array.Empty<Tweak>();

    // Bandeiras de exclusão mútua: qualquer teste intenso impede os outros.
    public bool BnSessionActive { get; set; }
    public bool OverlayVisible { get; set; }
    public bool GameBenchRunning { get; set; }
    public bool GpuBenchActive { get; set; }
    public bool GpuBurnOn { get; set; }
    public CancellationTokenSource? GameBenchCts { get; set; }
    public CancellationTokenSource? BenchCts { get; set; }

    public bool BenchRunning => BenchCts != null;
    public bool AnyBenchRunning => BenchRunning || GameBenchRunning;
    public bool TestRunning => Stress.Running || GpuBurnOn;

    // Ponte com a janela (sidebar, eventos e elevação).
    public Action<string, string, string, string> AddEvent { get; set; } = (_, _, _, _) => { };
    public Func<bool> RequireAdmin { get; set; } = () => false;
    public Action<string> SetSidebarStress { get; set; } = _ => { };
    public Action<string> SetSidebarTemp { get; set; } = _ => { };
    public Action<string> SetSidebarLoad { get; set; } = _ => { };
    public Action<bool> SetOverlayEnabled { get; set; } = _ => { };
    public Action<string> NavigateTo { get; set; } = _ => { };
    /// <summary>Preset do iniciante: a confirmação vive em Otimização; o dashboard só mostra o resultado.</summary>
    public Func<string> ApplyBeginnerPreset { get; set; } = () => "";
    /// <summary>Aplica um perfil de otimização por id (games/editing/normal/aggressive).</summary>
    public Func<string, string> ApplyOptimizationProfile { get; set; } = _ => "";
    /// <summary>Desfaz a última ação de otimização.</summary>
    public Func<string> UndoLastAction { get; set; } = () => "";

    /// <summary>Temperatura do núcleo da GPU principal (dedicada).</summary>
    public float? MainGpuTemp()
    {
        if (Monitor?.Rows == null || Gpus.Count == 0) return null;
        var temps = Monitor.Rows.Where(r => r.Hardware == Gpus[0].Name && r.Type == SensorType.Temperature).ToList();
        return (temps.FirstOrDefault(r => r.Name == "GPU Core") ?? temps.FirstOrDefault())?.RawValue;
    }

    /// <summary>Carga do núcleo gráfico da GPU principal.</summary>
    public float? MainGpuLoad()
        => (Monitor?.Rows == null || Gpus.Count == 0) ? null : Monitor.Rows.FirstOrDefault(r => r.Hardware == Gpus[0].Name && r.Type == SensorType.Load && r.Name == "GPU Core")?.RawValue;

    /// <summary>Consumo da GPU principal: NVML quando disponível, senão LibreHardwareMonitor.</summary>
    public float? MainGpuPower()
    {
        if (Gpus.Count == 0) return null;
        var g = Gpus[0];
        if (g.NvmlHandle != IntPtr.Zero && g.LivePowerW() is float w) return w;
        if (Monitor?.Rows == null) return null;
        return Monitor.Rows.FirstOrDefault(r => r.Hardware == g.Name && r.Type == SensorType.Power)?.RawValue;
    }

    public string MainGpuPerfCap()
    {
        if (Gpus.Count == 0) return "";
        return Gpus[0].LiveExtras().FirstOrDefault(kv => kv.Key.StartsWith("PerfCap")).Value ?? "";
    }

    /// <summary>Clock médio dos núcleos ocupados, como no Gerenciador de Tarefas.</summary>
    public (float? Active, float? Max) CpuClockStats()
    {
        var clocks = new List<(int Index, float Mhz)>();
        var loads = new Dictionary<int, float>();
        if (Monitor?.Rows == null) return (null, null);
        foreach (var r in Monitor.Rows)
        {
            if (r.HardwareType != HardwareType.Cpu || r.RawValue is not float v) continue;
            if (r.Type == SensorType.Clock && v > 0 && System.Text.RegularExpressions.Regex.Match(r.Name, @"^(?:[PE]-)?Core #(\d+)$") is { Success: true } mc)
                clocks.Add((int.Parse(mc.Groups[1].Value), v));
            else if (r.Type == SensorType.Load && System.Text.RegularExpressions.Regex.Match(r.Name, @"^CPU Core #(\d+)$") is { Success: true } ml)
                loads[int.Parse(ml.Groups[1].Value)] = v;
        }
        if (clocks.Count == 0) return (null, null);
        float max = clocks.Max(c => c.Mhz);
        var busy = clocks.Where(c => loads.TryGetValue(c.Index, out var l) && l >= 10f).Select(c => c.Mhz).ToList();
        return (busy.Count > 0 ? busy.Average() : max, max);
    }
}
