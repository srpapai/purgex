using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Página isolada de saúde dos discos. Só depende das linhas de sensor injetadas.</summary>
public partial class DisksPage : UserControl
{
    private bool _busy;

    public DisksPage() => InitializeComponent();

    public SensorMonitor? Monitor { get; set; }

    public void Reload() => _ = RefreshAsync();

    private void BtnDiskRefresh_Click(object sender, RoutedEventArgs e) => Reload();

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
