using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PurgeX;

public partial class DashBeginnerIndicators : UserControl
{
    public event RoutedEventHandler? NavigateRequested;

    public DashBeginnerIndicators()
    {
        InitializeComponent();
    }

    private void Go_Click(object sender, RoutedEventArgs e) => NavigateRequested?.Invoke(sender, e);

    private Brush Tone(CoreLogic.DashIndicatorTone tone) => (Brush)FindResource(tone switch
    {
        CoreLogic.DashIndicatorTone.Alert => "Accent",
        CoreLogic.DashIndicatorTone.Unavailable => "Muted",
        _ => "Fg",
    });

    public void Update(PerfRuntime runtime, (long Total, long Available) mem)
    {
        bool hasMem = mem.Total > 0;
        int memUsedPercent = hasMem ? CoreLogic.UsedPercent(mem.Total, mem.Available) : 0;
        bool lowRam = hasMem && (double)mem.Available / mem.Total < CoreLogic.BeginnerLowRamFraction;
        BeginnerMem.Text = hasMem ? $"{mem.Available / 1073741824.0:0.0} GB" : "—";
        BeginnerMemSub.Text = hasMem
            ? $"{CoreLogic.UsedPercent(mem.Total, mem.Available)}% em uso · de {mem.Total / 1073741824.0:0} GB instalados"
            : "sem leitura";
        BeginnerMemBar.Value = memUsedPercent;
        BeginnerMem.Foreground = Tone(CoreLogic.BeginnerIndicatorTone(hasMem, lowRam));
        if (hasMem && !lowRam && memUsedPercent < 80)
            BeginnerMem.Foreground = (Brush)FindResource("Info");
        if (hasMem && !lowRam && memUsedPercent >= 80)
            BeginnerMem.Foreground = (Brush)FindResource("Warn");
        BeginnerMemBar.Foreground = BeginnerMem.Foreground;

        var drives = runtime.Drives.Where(d => !d.Removable).ToList();
        bool hasDrives = drives.Count > 0;
        double minFreeGb = hasDrives ? drives.Min(d => d.Free) / 1073741824.0 : 0;
        DriveCard? smallest = hasDrives ? drives.MinBy(d => d.Free) : null;
        bool lowDiskGb = hasDrives && minFreeGb < CoreLogic.BeginnerLowDiskGb;
        string diskNoun = drives.Count == 1 ? "disco" : "discos";
        BeginnerDisks.Text = hasDrives ? $"{drives.Count}" : "—";
        BeginnerDisksSub.Text = hasDrives
            ? $"{drives.Count} {diskNoun} · {smallest!.Letter}: {DriveCard.Fmt(smallest.Free)} livres ({smallest.UsedPercent.Replace(" ", "").Replace("\u00A0", "")})"
            : "detectando unidades…";
        BeginnerDisksBar.Value = hasDrives && smallest != null && smallest.Total > 0
            ? Math.Clamp(smallest.UsedFraction * 100.0, 0, 100)
            : 0;
        BeginnerDisks.Foreground = Tone(CoreLogic.BeginnerIndicatorTone(hasDrives, lowDiskGb));
        if (hasDrives && !lowDiskGb && smallest != null && smallest.Total > 0 && (double)smallest.Free / smallest.Total >= 0.10)
            BeginnerDisks.Foreground = (Brush)FindResource("Info");
        if (hasDrives && lowDiskGb && smallest != null && smallest.Total > 0 &&
            (double)smallest.Free / smallest.Total >= 0.10)
            BeginnerDisks.Foreground = (Brush)FindResource("Warn");
        if (hasDrives && smallest != null && smallest.Total > 0 && (double)smallest.Free / smallest.Total < 0.10)
            BeginnerDisks.Foreground = (Brush)FindResource("Accent");
        BeginnerDisksBar.Foreground = BeginnerDisks.Foreground;

        string current = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
        string? tag = runtime.Settings.LastUpdateTag;
        bool newer = CoreLogic.IsNewerVersion(current, tag);
        bool failed = runtime.Settings.LastUpdateCheckFailed;
        string emDia = runtime.Settings.LastUpdateCheckUtc.HasValue
            ? $"em dia · verificado às {runtime.Settings.LastUpdateCheckUtc.Value.ToLocalTime():HH:mm}"
            : "em dia";
        string state = failed ? "verificação falhou"
                     : newer ? $"v{tag} disponível"
                     : tag != null ? emDia
                     : runtime.Settings.LastUpdateCheckUtc.HasValue ? "verificada" : "sem verificação";
        BeginnerUpdate.Text = $"v{current}";
        BeginnerUpdateSub.Text = state;
        BeginnerUpdate.Foreground = failed ? (Brush)FindResource("Accent")
                                   : newer ? (Brush)FindResource("Warn")
                                   : tag != null ? (Brush)FindResource("Success")
                                   : (Brush)FindResource("Muted");
    }
}
