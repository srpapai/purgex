using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Visão geral reutilizável de energia e bateria: status, leitura e cartões.</summary>
public partial class EnergyOverview : UserControl
{
    private SensorMonitor? _monitor;
    private SensorMonitor? _loadedMonitor;
    private bool _busy;

    public EnergyOverview() => InitializeComponent();

    /// <summary>Fonte de sensores injetada pela página (ou pela página de Sensores).</summary>
    public SensorMonitor? Monitor
    {
        get => _monitor;
        set
        {
            if (ReferenceEquals(_monitor, value)) return;
            _monitor = value;
            Clear();
            if (value is not null && !ReferenceEquals(_loadedMonitor, value)) _ = ReloadAsync();
        }
    }

    /// <summary>Indica se uma leitura está em andamento.</summary>
    public bool Busy => _busy;

    public Task ReloadAsync() => RefreshAsync();

    /// <summary>Volta ao estado vazio, sem cartões nem leitura de energia.</summary>
    public void Clear()
    {
        EnergyCards.ItemsSource = null;
        NoEnergyText.Visibility = Visibility.Visible;
        EnergyStatus.Text = "Clique em ATUALIZAR para ler as informações.";
    }

    private void BtnEnergyRefresh_Click(object sender, RoutedEventArgs e) => _ = ReloadAsync();

    private async Task RefreshAsync()
    {
        if (_busy) return;
        var monitor = Monitor;
        if (monitor is null) { EnergyStatus.Text = "Aguardando leitura dos sensores..."; return; }
        _loadedMonitor = monitor;
        _busy = true;
        BtnEnergyRefresh.IsEnabled = false;
        EnergyStatus.Text = "Lendo informações de energia...";
        try
        {
            var sensors = monitor.Rows.ToList();
            var cards = await Task.Run(() => BatteryInfo.Read(sensors));
            if (!ReferenceEquals(_monitor, monitor)) return; // descarta leitura de um monitor já substituído
            var list = cards?.ToList() ?? new List<DiskHealthCard>();
            EnergyCards.ItemsSource = list;
            NoEnergyText.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            bool hasBattery = list.Count > 1;
            EnergyStatus.Text = list.Count == 0
                ? "Nenhuma informação de energia disponível."
                : (hasBattery ? "Bateria detectada" : "PC de mesa — sem bateria") + $" \u00B7 atualizado às {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex) { EnergyStatus.Text = "Não foi possível ler as informações de energia. Tente novamente. (" + ex.Message + ")"; }
        finally
        {
            _busy = false;
            BtnEnergyRefresh.IsEnabled = true;
        }
    }
}
