using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace PurgeX;

/// <summary>Benchmark de disco (PURGEX BENCH) e exportaÃ§Ã£o de relatÃ³rio. SaÃºde dos discos estÃ¡ em Views/DisksPage.xaml.</summary>
public partial class MainWindow
{
    // ================= RelatÃ³rio exportÃ¡vel =================

    private async void BtnReport_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Exportar relatÃ³rio",
            Filter = "RelatÃ³rio HTML (*.html)|*.html|Dados JSON (*.json)|*.json",
            DefaultExt = ".html",
            FileName = $"PURGEX-relatorio-{DateTime.Now:yyyyMMdd-HHmm}",
        };
        if (dlg.ShowDialog(this) != true) return;
        string path = dlg.FileName;
        bool json = string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase);

        PageSystem.ReportButton.IsEnabled = false;
        PageSystem.ReportButton.Content = "GERANDOâ€¦";
        try
        {
            // Dados que vivem na interface sÃ£o copiados aqui (thread da tela); a leitura dos discos roda em segundo plano.
            var sensorsSnapshot = _monitor.Rows.ToList();
            var data = new ReportData
            {
                Date = DateTime.Now,
                Machine = Environment.MachineName,
                AppVersion = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "",
                LogoBase64 = LoadLogoBase64(),
                System = (PageSystem.Categories ?? Enumerable.Empty<InfoNode>())
                         .Select(ReportBuilder.ToNode).Where(n => n != null).Cast<ReportNode>().ToList(),
                Gpus = _gpus.Select(g => new ReportGpu(g.Name, g.Subtitle,
                         g.Sections.Select(ReportBuilder.ToNode).Where(n => n != null).Cast<ReportNode>().ToList())).ToList(),
                Sensors = sensorsSnapshot.Select(s => new ReportSensor(s.Hardware, s.Category, s.Name, s.Value, s.Min, s.Max)).ToList(),
                Benchmarks = BuildBenchList(),
                Changes = _settings.Changes.Select(c => new ReportChange(c.When, c.Kind, c.Name, c.Detail,
                    ChangeJournal.UndoLabel(c.UndoKind))).ToList(),
                Alerts = _settings.AlertHistory.Select(a => new ReportAlert(a.When, a.Kind, a.Message, a.Value)).ToList(),
                Errors = ErrorLog.ReadRecent(20).ToList(),
                OcAdvice = PageOc.Advice.Select(a => $"{a.Title}: {a.Suggestion} Â· onde: {a.Where} Â· risco: {a.Risk}").ToList(),
            };
            var disks = await Task.Run(() => DiskHealth.Read(sensorsSnapshot));
            data.Disks.AddRange(disks.Select(d => new ReportDisk(d.Title, d.Meta, d.VerdictText, d.Reasons, d.Metrics)));
            var power = await Task.Run(() => BatteryInfo.Read(sensorsSnapshot));
            data.Power.AddRange(power.Select(d => new ReportDisk(d.Title, d.Meta, d.VerdictText, d.Reasons, d.Metrics)));
            if (PageNet.LastNet != null)
                data.Network.AddRange(PageNet.LastNet.Select(d => new ReportDisk(d.Title, d.Meta, d.VerdictText, d.Reasons, d.Metrics)));

            string text = json ? ReportBuilder.Json(data) : ReportBuilder.Html(data);
            await File.WriteAllTextAsync(path, text, new UTF8Encoding(true));

            PageSystem.Status = $"RelatÃ³rio salvo em {path}";
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
        }
        catch (Exception ex)
        {
            ThemedDialog.Show(this, "NÃ£o foi possÃ­vel gerar o relatÃ³rio:\n" + ex.Message, "PURGEX", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            PageSystem.ReportButton.Content = "EXPORTAR RELATÃ“RIO";
            PageSystem.ReportButton.IsEnabled = true;
        }
    }

    private List<ReportBench> BuildBenchList()
    {
        string TestName(string t) => t switch
        {
            "gpu" => "Cena de jogo (GPU)", "sim" => "SimulaÃ§Ã£o de jogo (CPU)", "mem" => "MemÃ³ria e carregamento",
            "disk" => "Disco", "oc" => "PURGEX OC (estabilidade)", _ => t
        };
        var list = _settings.BenchRecords.Select(r => new ReportBench(r.Date, TestName(r.Test), r.Summary)).ToList();
        foreach (var r in _settings.BenchRuns)
        {
            var parts = new List<string>();
            if (r.Multi is double mt) parts.Add($"multi-core {mt:N0} pts");
            if (r.Single is double st) parts.Add($"single-core {st:N0} pts");
            if (r.Sustained) parts.Add("sustentado");
            list.Add(new ReportBench(r.Date, "Render (CPU)", string.Join(" Â· ", parts) + (string.IsNullOrEmpty(r.Cpu) ? "" : $" Â· {r.Cpu}")));
        }
        return list.OrderByDescending(b => b.Date).ToList();
    }

    private static string? LoadLogoBase64()
    {
        try
        {
            var info = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/logo-badge.png"));
            using var ms = new MemoryStream();
            info.Stream.CopyTo(ms);
            return Convert.ToBase64String(ms.ToArray());
        }
        catch { return null; }
    }
}
