using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using LibreHardwareMonitor.Hardware;
namespace PurgeX;

public partial class OverlayPage : System.Windows.Controls.UserControl
{
    public OverlayPage() => InitializeComponent();

    public PerfRuntime Runtime { get; set; } = null!;

    private OverlayWindow? _overlay;
    private DispatcherTimer? _overlayTimer;
    private bool _overlayReady;
    private string? _lastOverlayProcess;
    private string? _activeProfileProcess;
    private DispatcherTimer? _previewTimer;

    private void EnsurePreviewTimer()
    {
        if (_previewTimer != null) return;
        _previewTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => UpdatePreview(), Dispatcher);
        Loaded += (_, _) => _previewTimer?.Start();
        Unloaded += (_, _) => _previewTimer?.Stop();
        if (IsLoaded) _previewTimer.Start();
    }

    private void ChkOverlay_Changed(object sender, RoutedEventArgs e)
    {
        Runtime.OverlayVisible = ChkOverlay.IsChecked == true;
        if (ChkOverlay.IsChecked == true)
        {
            _overlay ??= new OverlayWindow();
            ApplyOverlayOptions();
            _overlay.Show();
            _overlayTimer ??= new DispatcherTimer(
                TimeSpan.FromMilliseconds(Math.Max(100, Runtime.Settings.OverlayRefreshMs)),
                DispatcherPriority.Normal, (_, _) => UpdateOverlay(), Dispatcher);
            _overlayTimer.Start();
            UpdateOverlay();
        }
        else
        {
            _overlayTimer?.Stop();
            _overlay?.Hide();
            SetOvStatus("Overlay desligado", "Muted");
        }
    }

    private void OvOption_Changed(object sender, RoutedEventArgs e)
    {
        if (!_overlayReady) return;
        Runtime.Settings.OverlayCorner = CheckedTag(OvCornerPanel) ?? "TL";
        Runtime.Settings.OverlayLayout = CheckedTag(OvLayoutPanel) ?? "default";
        Runtime.Settings.OverlayScale = CheckedDouble(OvScalePanel, 1.0);
        Runtime.Settings.OverlayOpacity = CheckedDouble(OvOpacityPanel, 0.78);
        Runtime.Settings.OverlayRefreshMs = CheckedInt(OvRefreshPanel, 500);
        Runtime.Settings.Save();
        if (_overlayTimer != null)
            _overlayTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(100, Runtime.Settings.OverlayRefreshMs));
        ApplyOverlayOptions();
    }

    private void ApplyOverlayOptions()
    {
        if (_overlay != null)
        {
            _overlay.Corner = Runtime.Settings.OverlayCorner;
            _overlay.SetLayout(Runtime.Settings.OverlayLayout);
            _overlay.SetScale(Runtime.Settings.OverlayScale);
            _overlay.SetOpacity(Runtime.Settings.OverlayOpacity);
            _overlay.Reposition();
        }
        UpdatePreview();
    }

    /// <summary>Prévia local: mostra posição, escala, opacidade e métricas escolhidas sem abrir o OSD.</summary>
    /// <summary>Pr?via local ao vivo: mostra posi??o, escala, opacidade, layout e m?tricas escolhidas sem abrir o OSD.</summary>
    private void UpdatePreview()
    {
        if (OvPreviewCard == null || Runtime == null) return;

        string corner = Runtime.Settings.OverlayCorner ?? "TL";
        OvPreviewCard.HorizontalAlignment = corner.EndsWith("R") ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        OvPreviewCard.VerticalAlignment = corner.StartsWith("B") ? VerticalAlignment.Bottom : VerticalAlignment.Top;

        double scale = Math.Clamp(Runtime.Settings.OverlayScale, 0.75, 1.5);
        OvPreviewScale.ScaleX = OvPreviewScale.ScaleY = scale;

        double a = Math.Clamp(Runtime.Settings.OverlayOpacity, 0.30, 0.95);
        byte bg = (byte)Math.Round(a * 255);
        byte edge = (byte)Math.Min(255, bg + 40);
        OvPreviewCard.Background = new SolidColorBrush(Color.FromArgb(bg, 0, 0, 0));
        OvPreviewCard.BorderBrush = new SolidColorBrush(Color.FromArgb(edge, 255, 255, 255));

        string layout = Runtime.Settings.OverlayLayout ?? "default";
        bool bar = layout == "bar";
        OvPreviewDefault.Visibility = bar ? Visibility.Collapsed : Visibility.Visible;
        OvPreviewBar.Visibility = bar ? Visibility.Visible : Visibility.Collapsed;
        OvPreviewCard.Padding = bar ? new Thickness(10, 4, 10, 4) : new Thickness(10, 7, 10, 7);
        OvPreviewCard.CornerRadius = new CornerRadius(bar ? 3 : 4);

        bool fps = OvShow.Contains("fps");
        bool frame = OvShow.Contains("frametime");
        FrameStats? f = null;
        try { f = Runtime.Frames?.GetForegroundStats(); } catch { }

        string fpsText = f != null ? $"{f.Fps:0}" : "60";
        string frameText = f != null ? $"{f.FrameTimeMs:0.0} ms" : "16,7 ms";

        // layout padr?o/vertical
        OvPreviewFps.Visibility = fps ? Visibility.Visible : Visibility.Collapsed;
        OvPreviewFpsSuffix.Visibility = fps ? Visibility.Visible : Visibility.Collapsed;
        OvPreviewFrame.Visibility = frame ? Visibility.Visible : Visibility.Collapsed;
        OvPreviewFrame.Margin = new Thickness(fps ? 12 : 0, 0, 0, 3);
        OvPreviewFps.Text = fpsText;
        OvPreviewFrame.Text = frameText;

        var rows = BuildPreviewRows(f);
        var previewBrush = GetPreviewStateBrush(f);
        OvPreviewRows.Text = rows.Count == 0 ? "Marque as m\u00e9tricas ao lado" : string.Join("\n", rows);
        OvPreviewRows.Foreground = previewBrush;
        OvPreviewRows.Visibility = rows.Count == 0 && !fps && !frame ? Visibility.Visible : (rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed);

        // layout barra
        OvPreviewBarFps.Text = fpsText;
        OvPreviewBarFrame.Text = frameText;
        OvPreviewBarFps.Visibility = OvPreviewBarFpsSuffix.Visibility = fps ? Visibility.Visible : Visibility.Collapsed;
        OvPreviewBarFrame.Visibility = frame ? Visibility.Visible : Visibility.Collapsed;
        var barStats = rows.Count > 0 ? string.Join("  \u00b7  ", rows) : (fps || frame ? "" : "Marque as m\u00e9tricas ao lado");
        OvPreviewBarStats.Text = barStats;
        OvPreviewBarStats.Foreground = previewBrush;
        OvPreviewBarStats.Visibility = string.IsNullOrWhiteSpace(barStats) ? Visibility.Collapsed : Visibility.Visible;
    }

    private List<string> BuildPreviewRows(FrameStats? f)
    {
        var show = OvShow;
        // tenta valores reais; se n?o houver leitura, usa exemplos
        bool hasMonitor = Runtime.Monitor != null;
        var rows = new List<string>();
        string T(float? v, string fallback) => v is float x && x > 0 ? $"{x:0} \u00b0C" : fallback;
        string P(double? v, string fallback) => v is double x ? $"{x:0}%" : fallback;

        LoadSample? s = null;
        try { if (Runtime.Monitor != null) s = BottleneckAnalyzer.Sample(Runtime.Monitor, Runtime.Gpus.FirstOrDefault(), f); } catch { }

        if (show.Overlaps(new[] { "gpu_load", "gpu_temp", "gpu_hotspot", "gpu_clock", "gpu_memclock", "gpu_power", "gpu_volt", "gpu_fan", "gpu_perfcap" }))
        {
            var parts = new List<string>();
            if (show.Contains("gpu_load")) parts.Add(P(s?.GpuLoad, "98%"));
            if (show.Contains("gpu_temp")) parts.Add(T(s?.GpuTemp, "62 \u00b0C"));
            if (show.Contains("gpu_hotspot")) parts.Add("HS " + T(GpuRow(SensorType.Temperature, "GPU Hot Spot")?.RawValue, "68 \u00b0C"));
            if (show.Contains("gpu_clock")) parts.Add(MainGpuClock(Nvml.ClockGraphics, "GPU Core") is uint c ? $"{c} MHz" : "2100 MHz");
            if (show.Contains("gpu_memclock")) parts.Add(MainGpuClock(Nvml.ClockMem, "GPU Memory") is uint mc ? $"mem {mc} MHz" : "mem 7000 MHz");
            if (show.Contains("gpu_power")) parts.Add(Runtime.MainGpuPower() is float w && w > 0 ? $"{w:0} W" : "120 W");
            if (show.Contains("gpu_volt")) parts.Add(GpuRow(SensorType.Voltage, "GPU Core")?.RawValue is float v ? $"{v:0.000} V" : "1,000 V");
            if (show.Contains("gpu_fan"))
                parts.Add(GpuRow(SensorType.Fan, "GPU Fan", true)?.RawValue is float rpm && rpm > 0 ? $"{rpm:0} RPM"
                      : GpuRow(SensorType.Control, "GPU Fan", true)?.RawValue is float pct ? $"fan {pct:0}%" : "fan 45%");
            if (show.Contains("gpu_perfcap") && Runtime.MainGpuPerfCap() is { Length: > 0 } cap) parts.Add(cap);
            if (parts.Count > 0) rows.Add("GPU  " + string.Join("  ", parts));
        }
        if (show.Overlaps(new[] { "vram_used", "vram_pct", "vram_temp" }))
        {
            var vr = MainGpuVram();
            var parts = new List<string>();
            if (show.Contains("vram_used")) parts.Add(vr is { } a ? $"{a.Used:0.0} GB" : "7,8 GB");
            if (show.Contains("vram_pct")) parts.Add(P(s?.VramPct, "65%"));
            if (show.Contains("vram_temp")) parts.Add(T(GpuRow(SensorType.Temperature, "GPU Memory")?.RawValue, "70 \u00b0C"));
            if (parts.Count > 0) rows.Add("VRAM " + string.Join("  ", parts));
        }
        if (show.Overlaps(new[] { "cpu_load", "cpu_maxcore", "cpu_temp", "cpu_clock", "cpu_clockmax", "cpu_power" }))
        {
            var (avg, max) = hasMonitor ? Runtime.CpuClockStats() : (null, null);
            var parts = new List<string>();
            if (show.Contains("cpu_load")) parts.Add(P(s?.CpuTotal, "54%"));
            if (show.Contains("cpu_maxcore")) parts.Add(s?.CpuMaxCore is float mx ? $"n\u00facleo {mx:0}%" : "n\u00facleo 72%");
            if (show.Contains("cpu_temp")) parts.Add(T(s?.CpuTemp, "68 \u00b0C"));
            if (show.Contains("cpu_clock")) parts.Add(avg is float ca && ca > 0 ? $"{ca / 1000:0.00} GHz" : "4,20 GHz");
            if (show.Contains("cpu_clockmax")) parts.Add(max is float cm && cm > 0 ? $"pico {cm / 1000:0.00} GHz" : "pico 4,80 GHz");
            if (show.Contains("cpu_power")) parts.Add(Runtime.Monitor?.CpuPower is float cw && cw > 0 ? $"{cw:0} W" : "65 W");
            if (parts.Count > 0) rows.Add("CPU  " + string.Join("  ", parts));
        }
        if (show.Overlaps(new[] { "ram_used", "ram_pct" }))
        {
            var (total, availB) = Optimizer.MemoryStatus();
            var parts = new List<string>();
            if (show.Contains("ram_used")) parts.Add(total > 0 ? $"{(total - availB) / 1073741824.0:0.0} GB" : "12,4 GB");
            if (show.Contains("ram_pct")) parts.Add(P(s?.RamPct, "62%"));
            if (parts.Count > 0) rows.Add("RAM  " + string.Join("  ", parts));
        }
        return rows;
    }

    private void UpdateOverlay()
    {
        var f = Runtime.Frames.GetForegroundStats();
        if (f != null && !string.IsNullOrWhiteSpace(f.ProcessName) && f.ProcessName != _lastOverlayProcess)
        {
            _lastOverlayProcess = f.ProcessName;
            if (Runtime.Settings.OverlayAutoProfile)
                ApplyOverlayProfileForProcess(f.ProcessName);
            else
                UpdateProfileStatus();
        }
        if (_overlay != null && _overlay.IsVisible)
        {
            var extras = new List<string>();
            if (OvShow.Contains("clock")) extras.Add(DateTime.Now.ToString("HH:mm"));
            extras.Add(GetOverlayProfileLabel(f?.ProcessName));
            _overlay.Update(f, BuildOverlayLines(f), OvShow, string.Join("  ·  ", extras));
            _overlay.KeepOnTop(); // o jogo pode ter passado na frente (janela sem borda "sempre no topo")
        }
        UpdateOverlayStatus(f);
    }

    private string GetOverlayProfileLabel(string? processName)
    {
        string proc = processName ?? _lastOverlayProcess ?? "";
        bool has = !string.IsNullOrWhiteSpace(proc)
            && Runtime.Settings.OverlayProfiles != null
            && Runtime.Settings.OverlayProfiles.ContainsKey(proc);
        if (string.IsNullOrWhiteSpace(proc)) return "Perfil: padrão";
        if (has) return Runtime.Settings.OverlayAutoProfile ? $"Perfil: {proc}" : $"Perfil salvo: {proc}";
        return $"Perfil: padrão ({proc})";
    }

    private void SetOvStatus(string text, string brush = "Muted")
    {
        if (OvStatus == null) return;
        OvStatus.Text = text;
        OvStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brush);
    }

    private void UpdateOverlayStatus(FrameStats? f)
    {
        if (ChkOverlay?.IsChecked != true) { SetOvStatus("Overlay desligado", "Muted"); return; }
        if (Runtime.Frames.Error != null) SetOvStatus($"Não foi possível detectar FPS: {Runtime.Frames.Error}", "Warn");
        else if (f != null) SetOvStatus($"Ligado — mostrando em {f.ProcessName}: {f.Fps:0} FPS", "Success");
        else SetOvStatus("Ligado — esperando um jogo em primeiro plano", "Info");
    }

    private HashSet<string>? _ovShow;
    private HashSet<string> OvShow => _ovShow ??= Runtime.Settings.OverlayItems is { } l ? l.ToHashSet() : OverlayMetrics.Defaults();

    /// <summary>Cria as caixas de seleção da aba Overlay, agrupadas por componente.</summary>
    private void BuildOverlayPicker()
    {
        OvItemsPanel.Children.Clear();
        foreach (var group in OverlayMetrics.All.GroupBy(m => m.Group))
        {
            OvItemsPanel.Children.Add(new TextBlock
            {
                Text = group.Key.ToUpperInvariant(), Style = (Style)FindResource("SectionLabel"), Margin = new Thickness(0, 10, 0, 4),
            });
            var wrap = new WrapPanel();
            foreach (var m in group)
            {
                var cb = new CheckBox { Content = m.Label, Tag = m.Key, IsChecked = OvShow.Contains(m.Key), Margin = new Thickness(0, 0, 18, 6) };
                System.Windows.Automation.AutomationProperties.SetName(cb, "Mostrar " + m.Label);
                cb.Click += (_, _) =>
                {
                    if (cb.IsChecked == true) OvShow.Add(m.Key); else OvShow.Remove(m.Key);
                    SaveOverlayItems();
                };
                wrap.Children.Add(cb);
            }
            OvItemsPanel.Children.Add(wrap);
        }
        SyncQuickToggles();
    }

    private void SyncQuickToggles()
    {
        if (OvQuickFps == null) return;
        OvQuickFps.IsChecked = OvShow.Contains("fps");
        OvQuickFt.IsChecked = OvShow.Contains("frametime");
        OvQuickGpuTemp.IsChecked = OvShow.Contains("gpu_temp");
        OvQuickCpuTemp.IsChecked = OvShow.Contains("cpu_temp");
        OvQuickRam.IsChecked = OvShow.Contains("ram_used");
        OvQuickGame.IsChecked = OvShow.Contains("game");
        if (OvQuickLow1 != null) OvQuickLow1.IsChecked = OvShow.Contains("low1");
        if (OvQuickGpuLoad != null) OvQuickGpuLoad.IsChecked = OvShow.Contains("gpu_load");
        if (OvQuickGpuPower != null) OvQuickGpuPower.IsChecked = OvShow.Contains("gpu_power");
        if (OvQuickCpuLoad != null) OvQuickCpuLoad.IsChecked = OvShow.Contains("cpu_load");
        if (OvQuickVram != null) OvQuickVram.IsChecked = OvShow.Contains("vram_used");
        if (OvQuickClock != null) OvQuickClock.IsChecked = OvShow.Contains("clock");
    }

    private void OvQuick_Click(object sender, RoutedEventArgs e)
    {
        if (!_overlayReady || sender is not CheckBox cb || cb.Tag is not string key) return;
        if (cb.IsChecked == true) OvShow.Add(key); else OvShow.Remove(key);
        SaveOverlayItems();
        BuildOverlayPicker();
    }

    private void SaveOverlayItems()
    {
        Runtime.Settings.OverlayItems = OverlayMetrics.All.Select(m => m.Key).Where(OvShow.Contains).ToList();
        Runtime.Settings.Save();
        SyncQuickToggles();
        UpdatePreview();
        UpdateOverlay();
    }

    private void BtnOverlayReset_Click(object sender, RoutedEventArgs e)
    {
        Runtime.Settings.OverlayCorner = "TL";
        Runtime.Settings.OverlayLayout = "default";
        Runtime.Settings.OverlayScale = 1.0;
        Runtime.Settings.OverlayOpacity = 0.78;
        Runtime.Settings.OverlayRefreshMs = 500;
        _ovShow = OverlayMetrics.Defaults();
        Runtime.Settings.OverlayItems = OverlayMetrics.All.Select(m => m.Key).Where(_ovShow.Contains).ToList();
        Runtime.Settings.Save();

        foreach (var rb in OvCornerPanel.Children.OfType<RadioButton>())
            rb.IsChecked = (rb.Tag as string) == Runtime.Settings.OverlayCorner;
        foreach (var rb in OvLayoutPanel.Children.OfType<RadioButton>())
            rb.IsChecked = (rb.Tag as string) == Runtime.Settings.OverlayLayout;
        foreach (var rb in OvScalePanel.Children.OfType<RadioButton>())
            rb.IsChecked = Math.Abs(double.TryParse(rb.Tag as string, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var sv) ? sv : -1 - Runtime.Settings.OverlayScale) < 0.01;
        foreach (var rb in OvOpacityPanel.Children.OfType<RadioButton>())
            rb.IsChecked = Math.Abs(double.TryParse(rb.Tag as string, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var ov) ? ov : -1 - Runtime.Settings.OverlayOpacity) < 0.01;
        foreach (var rb in OvRefreshPanel.Children.OfType<RadioButton>())
            rb.IsChecked = (int.TryParse(rb.Tag as string, out var rv) ? rv : -1) == Runtime.Settings.OverlayRefreshMs;

        SyncQuickToggles();
        UpdatePreview();
        UpdateOverlay();
        SetOvStatus("Configurações do overlay restauradas para o padrão.", "Success");
    }

    private void OvPreset_Click(object sender, RoutedEventArgs e)
    {
        string tag = (string)((FrameworkElement)sender).Tag;
        if (tag == "barpreset")
        {
            Runtime.Settings.OverlayLayout = "bar";
            foreach (var rb in OvLayoutPanel.Children.OfType<RadioButton>())
                rb.IsChecked = (rb.Tag as string) == "bar";
            _ovShow = new HashSet<string> { "fps", "frametime", "gpu_temp", "cpu_temp", "ram_used" };
        }
        else if (tag == "minimal")
        {
            Runtime.Settings.OverlayLayout = "default";
            foreach (var rb in OvLayoutPanel.Children.OfType<RadioButton>())
                rb.IsChecked = (rb.Tag as string) == "default";
            _ovShow = new HashSet<string> { "fps", "gpu_temp", "cpu_temp" };
        }
        else
        {
            var keys = tag switch
            {
                "all" => OverlayMetrics.All.Select(m => m.Key).ToHashSet(),
                "min" => new HashSet<string> { "fps", "frametime", "low1" },
                "competitive" => new HashSet<string> { "fps", "frametime", "low1", "graph", "gpu_temp", "cpu_temp", "ram_used" },
                "streaming" => new HashSet<string> { "fps", "frametime", "gpu_load", "gpu_temp", "cpu_load", "cpu_temp", "ram_used", "clock" },
                "diagnostic" => new HashSet<string> { "fps", "frametime", "low1", "graph", "gpu_load", "gpu_temp", "gpu_clock", "gpu_power", "vram_used", "cpu_load", "cpu_temp", "cpu_clock", "cpu_power", "ram_used", "ram_pct", "game" },
                "performance" => new HashSet<string> { "fps", "frametime", "low1", "gpu_load", "gpu_temp", "gpu_clock", "gpu_power", "vram_used", "vram_pct", "cpu_load", "cpu_temp", "cpu_clock", "cpu_power", "ram_used", "ram_pct", "game" },
                "frametime" => new HashSet<string> { "fps", "frametime", "low1", "graph" },
                _ => OverlayMetrics.Defaults(),
            };
            _ovShow = keys;
        }
        Runtime.Settings.Save();
        SaveOverlayItems();
        BuildOverlayPicker();
        ApplyOverlayOptions();
    }

    // ------------------------------------------------------------------ leitura dos sensores

    private SensorRow? GpuRow(SensorType type, string name, bool startsWith = false) =>
        Runtime.Gpus.Count == 0 ? null : Runtime.Monitor.Rows.FirstOrDefault(r => r.Hardware == Runtime.Gpus[0].Name && r.Type == type &&
                                                                    (startsWith ? r.Name.StartsWith(name) : r.Name == name) && r.RawValue != null);

    private uint? MainGpuClock(int nvmlType, string lhmName)
    {
        if (Runtime.Gpus.Count > 0 && Runtime.Gpus[0].NvmlHandle != IntPtr.Zero && Nvml.Clock(Runtime.Gpus[0].NvmlHandle, nvmlType) is uint c) return c;
        return GpuRow(SensorType.Clock, lhmName)?.RawValue is float v && v > 0 ? (uint)v : null;
    }

    /// <summary>VRAM usada e total em GB: NVML quando disponível, senão LibreHardwareMonitor (MB).</summary>
    private (double Used, double Total)? MainGpuVram()
    {
        if (Runtime.Gpus.Count == 0) return null;
        if (Runtime.Gpus[0].NvmlHandle != IntPtr.Zero && Nvml.MemoryInfo(Runtime.Gpus[0].NvmlHandle) is Nvml.Memory m && m.Total > 0)
            return (m.Used / 1073741824.0, m.Total / 1073741824.0);
        if (GpuRow(SensorType.SmallData, "GPU Memory Used")?.RawValue is float u && GpuRow(SensorType.SmallData, "GPU Memory Total")?.RawValue is float t && t > 0)
            return (u / 1024.0, t / 1024.0);
        return null;
    }

    private static readonly SolidColorBrush OvBrushOk = new(Color.FromRgb(0x6E, 0xD3, 0x9A));
    private static readonly SolidColorBrush OvBrushWarn = new(Color.FromRgb(0xF2, 0xC9, 0x4C));
    private static readonly SolidColorBrush OvBrushBad = new(Color.FromRgb(0xFF, 0x6B, 0x6B));
    private static readonly SolidColorBrush OvBrushNeutral = new(Color.FromRgb(0xE6, 0xE6, 0xE6));

    private Brush TempBrush(float? value, int hotC)
    {
        if (value is not float t || t <= 0) return OvBrushNeutral;
        if (t >= hotC) return OvBrushBad;
        if (t >= hotC - 8) return OvBrushWarn;
        return OvBrushOk;
    }

    private Brush PctBrush(double? value, int highPct)
    {
        if (value is not double v) return OvBrushNeutral;
        if (v >= highPct) return OvBrushBad;
        if (v >= Math.Max(0, highPct - 10)) return OvBrushWarn;
        return OvBrushOk;
    }

    private Brush UsageBrush(float? value)
    {
        if (value is not float v) return OvBrushNeutral;
        if (v >= 95) return OvBrushBad;
        if (v >= 85) return OvBrushWarn;
        return OvBrushOk;
    }

    private Brush GetPreviewStateBrush(FrameStats? f)
    {
        try
        {
            var s = (Runtime?.Monitor != null) ? BottleneckAnalyzer.Sample(Runtime.Monitor, Runtime.Gpus.FirstOrDefault(), f) : null;
            Brush worst = OvBrushNeutral;
            void Consider(Brush b)
            {
                if (ReferenceEquals(b, OvBrushBad)) worst = OvBrushBad;
                else if (ReferenceEquals(b, OvBrushWarn) && !ReferenceEquals(worst, OvBrushBad)) worst = OvBrushWarn;
                else if (ReferenceEquals(b, OvBrushOk) && ReferenceEquals(worst, OvBrushNeutral)) worst = OvBrushOk;
            }
            if (OvShow.Contains("cpu_temp")) Consider(TempBrush(s?.CpuTemp, Runtime.Settings.CpuHotC));
            if (OvShow.Contains("gpu_temp")) Consider(TempBrush(s?.GpuTemp, Runtime.Settings.GpuHotC));
            if (OvShow.Contains("ram_pct")) Consider(PctBrush(s?.RamPct, Runtime.Settings.RamHighPercent));
            if (OvShow.Contains("cpu_load") || OvShow.Contains("cpu_maxcore")) Consider(UsageBrush(s?.CpuMaxCore ?? s?.CpuTotal));
            if (OvShow.Contains("gpu_load")) Consider(UsageBrush(s?.GpuLoad));
            return worst;
        }
        catch { return OvBrushNeutral; }
    }

    /// <summary>Monta as linhas GPU / VRAM / CPU / RAM s? com o que foi escolhido; linha vazia n?o aparece.</summary>
    private List<OverlayLine> BuildOverlayLines(FrameStats? f)
    {
        var show = OvShow;
        var s = BottleneckAnalyzer.Sample(Runtime.Monitor, Runtime.Gpus.FirstOrDefault(), f);
        var lines = new List<OverlayLine>();
        string T(float? v) => v is float x ? $"{x:0} ?C" : "?";
        string P(double? v) => v is double x ? $"{x:0}%" : "?";
        Brush worst(params Brush[] brushes)
        {
            if (brushes.Any(b => ReferenceEquals(b, OvBrushBad))) return OvBrushBad;
            if (brushes.Any(b => ReferenceEquals(b, OvBrushWarn))) return OvBrushWarn;
            if (brushes.Any(b => ReferenceEquals(b, OvBrushOk))) return OvBrushOk;
            return OvBrushNeutral;
        }
        void Line(string label, List<string> parts, Brush brush) { if (parts.Count > 0) lines.Add(new OverlayLine(label, string.Join("  ", parts), brush)); }

        var gpu = new List<string>();
        var gpuBrushes = new List<Brush>();
        if (show.Contains("gpu_load")) { gpu.Add(P(s.GpuLoad)); gpuBrushes.Add(UsageBrush(s.GpuLoad)); }
        if (show.Contains("gpu_temp")) { gpu.Add(T(s.GpuTemp)); gpuBrushes.Add(TempBrush(s.GpuTemp, Runtime.Settings.GpuHotC)); }
        if (show.Contains("gpu_hotspot")) { var hs = GpuRow(SensorType.Temperature, "GPU Hot Spot")?.RawValue; gpu.Add("HS " + T(hs)); gpuBrushes.Add(TempBrush(hs, Runtime.Settings.GpuHotC)); }
        if (show.Contains("gpu_clock")) { gpu.Add(MainGpuClock(Nvml.ClockGraphics, "GPU Core") is uint c ? $"{c} MHz" : "? MHz"); gpuBrushes.Add(OvBrushNeutral); }
        if (show.Contains("gpu_memclock")) { gpu.Add(MainGpuClock(Nvml.ClockMem, "GPU Memory") is uint mc ? $"mem {mc} MHz" : "mem ?"); gpuBrushes.Add(OvBrushNeutral); }
        if (show.Contains("gpu_power")) { gpu.Add(Runtime.MainGpuPower() is float w ? $"{w:0} W" : "? W"); gpuBrushes.Add(OvBrushNeutral); }
        if (show.Contains("gpu_volt")) { gpu.Add(GpuRow(SensorType.Voltage, "GPU Core")?.RawValue is float v ? $"{v:0.000} V" : "? V"); gpuBrushes.Add(OvBrushNeutral); }
        if (show.Contains("gpu_fan"))
        {
            gpu.Add(GpuRow(SensorType.Fan, "GPU Fan", true)?.RawValue is float rpm && rpm > 0 ? $"{rpm:0} RPM"
                  : GpuRow(SensorType.Control, "GPU Fan", true)?.RawValue is float pct ? $"fan {pct:0}%" : "fan ?");
            gpuBrushes.Add(OvBrushNeutral);
        }
        if (show.Contains("gpu_perfcap") && Runtime.MainGpuPerfCap() is { Length: > 0 } cap) { gpu.Add(cap); gpuBrushes.Add(OvBrushWarn); }
        Line("GPU", gpu, worst(gpuBrushes.ToArray()));

        var vram = new List<string>();
        var vramBrushes = new List<Brush>();
        var vr = MainGpuVram();
        if (show.Contains("vram_used")) { vram.Add(vr is { } a ? $"{a.Used:0.0} GB" : "?"); vramBrushes.Add(OvBrushNeutral); }
        if (show.Contains("vram_pct")) { vram.Add(P(s.VramPct)); vramBrushes.Add(PctBrush(s.VramPct, 90)); }
        if (show.Contains("vram_temp")) { var vt = GpuRow(SensorType.Temperature, "GPU Memory")?.RawValue; vram.Add(T(vt)); vramBrushes.Add(TempBrush(vt, Runtime.Settings.GpuHotC)); }
        Line("VRAM", vram, worst(vramBrushes.ToArray()));

        var cpu = new List<string>();
        var cpuBrushes = new List<Brush>();
        var (avg, max) = Runtime.CpuClockStats();
        if (show.Contains("cpu_load")) { cpu.Add(P(s.CpuTotal)); cpuBrushes.Add(UsageBrush(s.CpuTotal)); }
        if (show.Contains("cpu_maxcore")) { cpu.Add(s.CpuMaxCore is float mx ? $"n?cleo {mx:0}%" : "n?cleo ?"); cpuBrushes.Add(UsageBrush(s.CpuMaxCore)); }
        if (show.Contains("cpu_temp")) { cpu.Add(T(s.CpuTemp)); cpuBrushes.Add(TempBrush(s.CpuTemp, Runtime.Settings.CpuHotC)); }
        if (show.Contains("cpu_clock")) { cpu.Add(avg is float ca ? $"{ca / 1000:0.00} GHz" : "? GHz"); cpuBrushes.Add(OvBrushNeutral); }
        if (show.Contains("cpu_clockmax")) { cpu.Add(max is float cm ? $"pico {cm / 1000:0.00} GHz" : "pico ?"); cpuBrushes.Add(OvBrushNeutral); }
        if (show.Contains("cpu_power")) { cpu.Add(Runtime.Monitor.CpuPower is float cw && cw > 0 ? $"{cw:0} W" : "? W"); cpuBrushes.Add(OvBrushNeutral); }
        Line("CPU", cpu, worst(cpuBrushes.ToArray()));

        var ram = new List<string>();
        var ramBrushes = new List<Brush>();
        var (total, availB) = Optimizer.MemoryStatus();
        if (show.Contains("ram_used")) { ram.Add(total > 0 ? $"{(total - availB) / 1073741824.0:0.0} GB" : "?"); ramBrushes.Add(OvBrushNeutral); }
        if (show.Contains("ram_pct")) { ram.Add(P(s.RamPct)); ramBrushes.Add(PctBrush(s.RamPct, Runtime.Settings.RamHighPercent)); }
        Line("RAM", ram, worst(ramBrushes.ToArray()));
        return lines;
    }

    /// <summary>Carrega as preferências e monta a lista de métricas.</summary>
    public void Init()
    {
        _overlayReady = false;
        foreach (var rb in OvCornerPanel.Children.OfType<RadioButton>())
            rb.IsChecked = (string)rb.Tag == Runtime.Settings.OverlayCorner;
        foreach (var rb in OvLayoutPanel.Children.OfType<RadioButton>())
            rb.IsChecked = (string)rb.Tag == Runtime.Settings.OverlayLayout;
        foreach (var rb in OvScalePanel.Children.OfType<RadioButton>())
            rb.IsChecked = Math.Abs(CheckedDoubleOf(rb, 1.0) - Runtime.Settings.OverlayScale) < 0.01;
        foreach (var rb in OvOpacityPanel.Children.OfType<RadioButton>())
            rb.IsChecked = Math.Abs(CheckedDoubleOf(rb, 0.78) - Runtime.Settings.OverlayOpacity) < 0.01;
        foreach (var rb in OvRefreshPanel.Children.OfType<RadioButton>())
            rb.IsChecked = CheckedIntOf(rb, 500) == Runtime.Settings.OverlayRefreshMs;

        OvAutoProfile.IsChecked = Runtime.Settings.OverlayAutoProfile;
        BuildOverlayPicker();
        _overlayReady = true;
        ApplyOverlayOptions();
        EnsurePreviewTimer();
        UpdateOverlayStatus(null);
        UpdateProfileStatus();
    }

    /// <summary>Atalho Ctrl+Shift+O da janela.</summary>
    public void Toggle() => ChkOverlay.IsChecked = ChkOverlay.IsChecked != true;

    /// <summary>Usado por benchmarks para pausar as consultas à GPU enquanto medem.</summary>
    public void SetEnabled(bool on) => ChkOverlay.IsChecked = on;

    public bool IsOverlayVisible => _overlay?.IsVisible == true;

    private static string? CheckedTag(Panel panel)
        => panel.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string;

    private static double CheckedDouble(Panel panel, double fallback)
        => double.TryParse(CheckedTag(panel), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : fallback;

    private static int CheckedInt(Panel panel, int fallback)
        => int.TryParse(CheckedTag(panel), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

    private static double CheckedDoubleOf(FrameworkElement el, double fallback)
        => double.TryParse(el.Tag as string, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : fallback;

    private static int CheckedIntOf(FrameworkElement el, int fallback)
        => int.TryParse(el.Tag as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

    private void ApplyOverlayProfileForProcess(string processName)
    {
        if (Runtime.Settings.OverlayProfiles == null) { _activeProfileProcess = null; UpdateProfileStatus(); return; }
        if (!Runtime.Settings.OverlayProfiles.TryGetValue(processName, out var p) || p == null) { _activeProfileProcess = null; UpdateProfileStatus(); return; }
        _activeProfileProcess = processName;
        Runtime.Settings.OverlayCorner = p.Corner;
        Runtime.Settings.OverlayLayout = p.Layout;
        Runtime.Settings.OverlayScale = p.Scale;
        Runtime.Settings.OverlayOpacity = p.Opacity;
        Runtime.Settings.OverlayRefreshMs = p.RefreshMs;
        if (p.Items != null) Runtime.Settings.OverlayItems = p.Items.ToList();
        _ovShow = null;
        Init();
        ApplyOverlayOptions();
        SetOvStatus($"Perfil ativo para {processName}.", "Success");
        UpdateProfileStatus();
    }

    public void SaveCurrentGameProfile()
    {
        var f = Runtime.Frames.GetForegroundStats();
        if (f == null || string.IsNullOrWhiteSpace(f.ProcessName))
        {
            SetOvStatus("Abra um jogo/app em primeiro plano para salvar o perfil.", "Warn");
            return;
        }
        Runtime.Settings.OverlayProfiles ??= new Dictionary<string, OverlayProfile>(StringComparer.OrdinalIgnoreCase);
        Runtime.Settings.OverlayProfiles[f.ProcessName] = new OverlayProfile
        {
            Corner = Runtime.Settings.OverlayCorner,
            Layout = Runtime.Settings.OverlayLayout,
            Scale = Runtime.Settings.OverlayScale,
            Opacity = Runtime.Settings.OverlayOpacity,
            RefreshMs = Runtime.Settings.OverlayRefreshMs,
            Items = Runtime.Settings.OverlayItems?.ToList() ?? OverlayMetrics.Defaults().ToList()
        };
        Runtime.Settings.Save();
        _activeProfileProcess = f.ProcessName;
        SetOvStatus($"Perfil salvo para {f.ProcessName} (ativo). Ctrl+Shift+P salva rápido.", "Success");
        UpdateProfileStatus();
        UpdateOverlay();
    }

    private void BtnSaveOverlayProfile_Click(object sender, RoutedEventArgs e) => SaveCurrentGameProfile();

    private void UpdateProfileStatus()
    {
        var f = Runtime.Frames.GetForegroundStats();
        string proc = f?.ProcessName ?? _lastOverlayProcess ?? "";
        bool has = !string.IsNullOrWhiteSpace(proc)
            && Runtime.Settings.OverlayProfiles != null
            && Runtime.Settings.OverlayProfiles.ContainsKey(proc);
        if (string.IsNullOrWhiteSpace(proc))
            OvProfileStatus.Text = "Nenhum jogo detectado — usando perfil padrão.";
        else if (has)
            OvProfileStatus.Text = Runtime.Settings.OverlayAutoProfile
                ? $"Usando perfil de: {proc}"
                : $"Perfil salvo para {proc} (auto-aplicar desligado).";
        else
            OvProfileStatus.Text = $"Usando perfil padrão para {proc}.";
    }

    private void OvAutoProfile_Changed(object sender, RoutedEventArgs e)
    {
        if (!_overlayReady) return;
        Runtime.Settings.OverlayAutoProfile = OvAutoProfile.IsChecked == true;
        Runtime.Settings.Save();
        UpdateProfileStatus();
    }

    private void BtnRemoveOverlayProfile_Click(object sender, RoutedEventArgs e)
    {
        var f = Runtime.Frames.GetForegroundStats();
        string? proc = f?.ProcessName ?? _lastOverlayProcess;
        if (string.IsNullOrWhiteSpace(proc) || Runtime.Settings.OverlayProfiles == null || !Runtime.Settings.OverlayProfiles.Remove(proc))
        {
            SetOvStatus("Nenhum perfil salvo para o jogo/app atual.", "Warn");
            UpdateProfileStatus();
            return;
        }
        Runtime.Settings.Save();
        _activeProfileProcess = null;
        SetOvStatus($"Perfil removido para {proc}.", "Info");
        UpdateProfileStatus();
    }

    private void BtnExportOverlayProfiles_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { FileName = "purgex-overlay-perfis.json", Filter = "JSON|*.json" };
            if (dlg.ShowDialog() != true) return;
            var json = System.Text.Json.JsonSerializer.Serialize(Runtime.Settings.OverlayProfiles ?? new Dictionary<string, OverlayProfile>(), new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            System.IO.File.WriteAllText(dlg.FileName, json);
            SetOvStatus("Perfis de overlay exportados.", "Success");
        }
        catch (Exception ex) { SetOvStatus("Não foi possível exportar os perfis. (" + ex.Message + ")", "Warn"); }
    }

    private void BtnImportOverlayProfiles_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "JSON|*.json" };
            if (dlg.ShowDialog() != true) return;
            var json = System.IO.File.ReadAllText(dlg.FileName);
            var imported = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, OverlayProfile>>(json);
            if (imported == null) { SetOvStatus("Arquivo inválido.", "Warn"); return; }
            Runtime.Settings.OverlayProfiles ??= new Dictionary<string, OverlayProfile>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in imported) Runtime.Settings.OverlayProfiles[kv.Key] = kv.Value;
            Runtime.Settings.Save();
            SetOvStatus($"Perfis importados: {imported.Count}.", "Success");
            UpdateProfileStatus();
        }
        catch (Exception ex) { SetOvStatus("Não foi possível importar os perfis. (" + ex.Message + ")", "Warn"); }
    }

    public void Shutdown()
    {
        _overlayTimer?.Stop();
        _overlay?.Close();
        _overlay = null;
    }
}
