using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Visão geral reutilizável dos discos: cartões, veredito, razões, métricas e aviso.</summary>
public partial class DiskOverview : UserControl
{
    private bool _busy;

    public DiskOverview() => InitializeComponent();

    /// <summary>Fonte de sensores injetada pela página (ou pelo painel do Sistema).</summary>
    public SensorMonitor? Monitor { get; set; }

    /// <summary>Indica se uma leitura está em andamento.</summary>
    public bool Busy => _busy;

    public Task ReloadAsync() => RefreshAsync();

    private void BtnDiskRefresh_Click(object sender, RoutedEventArgs e) => _ = ReloadAsync();

    private async Task RefreshAsync()
    {
        if (_busy || Monitor is null) return;
        _busy = true;
        BtnDiskRefresh.IsEnabled = false;
        DiskHealthStatus.Text = "Lendo os discos…";
        try
        {
            var sensors = Monitor.Rows.ToList();
            var cards = await Task.Run(() => DiskHealth.Read(sensors));
            DiskCards.ItemsSource = cards;
            NoDisksText.Visibility = cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            int bad = cards.Count(c => c.Verdict is DiskVerdict.Warning or DiskVerdict.Critical);
            DiskHealthStatus.Text = cards.Count == 0
                ? "Nenhum disco encontrado."
                : bad == 0
                    ? $"{cards.Count} disco(s) \u00B7 nenhum problema encontrado \u00B7 lido às {DateTime.Now:HH:mm:ss}"
                    : $"{cards.Count} disco(s) \u00B7 {bad} precisa(m) de atenção \u00B7 lido às {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex) { DiskHealthStatus.Text = "Não foi possível ler os discos: " + ex.Message; }
        finally
        {
            _busy = false;
            BtnDiskRefresh.IsEnabled = true;
        }
    }
}
