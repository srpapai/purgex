using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Página isolada de energia (bateria e fonte). Só depende das linhas de sensor injetadas.</summary>
public partial class EnergyPage : UserControl
{
    private bool _busy;

    public EnergyPage() => InitializeComponent();

    public SensorMonitor? Monitor { get; set; }

    public void Reload() => _ = RefreshAsync();

    private void BtnEnergyRefresh_Click(object sender, RoutedEventArgs e) => Reload();

    private async Task RefreshAsync()
    {
        if (_busy || Monitor is null) return;
        _busy = true;
        BtnEnergyRefresh.IsEnabled = false;
        EnergyStatus.Text = "Lendo bateria e energia…";
        try
        {
            var sensors = Monitor.Rows.ToList();
            var cards = await Task.Run(() => BatteryInfo.Read(sensors));
            EnergyCards.ItemsSource = cards;
            bool hasBattery = cards.Count > 1;
            EnergyStatus.Text = (hasBattery ? "Bateria detectada" : "Nenhuma bateria (PC de mesa)") + $" \u00B7 lido às {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex) { EnergyStatus.Text = "Falhou: " + ex.Message; }
        finally
        {
            _busy = false;
            BtnEnergyRefresh.IsEnabled = true;
        }
    }
}
