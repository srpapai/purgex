using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Ponte da janela com a página Visão geral: eventos, amostras e leituras compartilhadas.</summary>
public partial class MainWindow
{
    private float? MainGpuTemp() => _perf.MainGpuTemp();
    private float? MainGpuPower() => _perf.MainGpuPower();
    private string MainGpuPerfCap() => _perf.MainGpuPerfCap();
    private float? MainGpuLoad() => _perf.MainGpuLoad();
    private (float? Active, float? Max) CpuClockStats() => _perf.CpuClockStats();
    private float? CpuClockAvg() => CpuClockStats().Active;

    private void UpdateDashboard(bool full = true) => PageDash.Update(full);

    private void CollectDashSample()
    {
        PageDash.CollectSample();
        PageUpdate.HardwareAlertsTick();
        PageDash.TryGenerateWeeklyReport(false);
        _ = PageClean.TryRunScheduledCleanupAsync(false);
    }

    private void AddEvent(string icon, string title, string detail, string value)
    {
        // Só memória: o relatório de suporte mostra o último resultado sem ler arquivos.
        if (icon == "!")
        {
            SupportReportContext.LastResult = string.IsNullOrWhiteSpace(detail) ? title : detail;
            SupportReportContext.LastErrorPage = _currentPage ?? "—";
        }
        PageDash.AddEvent(icon, title, detail, value);
    }
}