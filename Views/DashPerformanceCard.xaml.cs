using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;

namespace PurgeX;

public partial class DashPerformanceCard : UserControl
{
    public DashPerformanceCard()
    {
        InitializeComponent();
    }

    private static string FirstSummaryPart(string? summary)
        => string.IsNullOrWhiteSpace(summary) ? "—" : summary.Split('\u00B7')[0].Trim();

    public void Update(IReadOnlyList<BenchRun>? benchRuns, IReadOnlyList<BenchRecord>? benchRecords, string cpuName, IReadOnlyList<GpuInfo> gpus)
    {
        var runs = (benchRuns ?? []).Where(r => r.Multi != null).ToList();
        if (runs.Count > 0)
        {
            DashScore.Text = $"{runs[0].Multi:N0}";
            DashScoreSub.Text = $"pontos · teste do processador (todos os núcleos) · {runs[0].Date:dd/MM HH:mm}";
            if (runs.Count > 1)
            {
                double d = runs[0].Multi!.Value - runs[1].Multi!.Value;
                DashScoreDelta.Text = d >= 0 ? $"▲ {d:N0}" : $"▼ {-d:N0}";
            }
            else DashScoreDelta.Text = "";
        }
        else { DashScore.Text = "—"; DashScoreDelta.Text = ""; DashScoreSub.Text = "faça um teste de desempenho para ver sua pontuação"; }

        string Last(string test) => (benchRecords ?? []).FirstOrDefault(r => r.Test == test) is { } record
            ? FirstSummaryPart(record.Summary)
            : "—";
        var single = (benchRuns ?? []).FirstOrDefault(r => r.Single != null)?.Single;
        DashScores.ItemsSource = new[]
        {
            new KeyValuePair<string, string>("Processador (1 núcleo)", single is double s ? $"{s:N0} pts" : "—"),
            new KeyValuePair<string, string>("Cena de jogo (placa de vídeo)", Last("gpu")),
            new KeyValuePair<string, string>("Simulação de jogo", Last("sim")),
        };
        DashCpuName.Text = GameCatalog.ShortCpuName(cpuName);
        DashGpuName.Text = gpus.Count > 0 ? GameCatalog.ShortGpuName(gpus[0].Name) : "—";
    }
}
