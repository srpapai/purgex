using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Página isolada de saúde dos discos. Só depende das linhas de sensor injetadas.</summary>
public partial class DisksPage : UserControl
{
    private SensorMonitor? _monitor;

    public DisksPage() => InitializeComponent();

    public SensorMonitor? Monitor
    {
        get => _monitor;
        set
        {
            _monitor = value;
            if (DiskOverview is not null) DiskOverview.Monitor = value;
        }
    }

    public void Reload() => _ = RefreshAsync();

    private void BtnDiskRefresh_Click(object sender, RoutedEventArgs e) => Reload();

    private Task RefreshAsync()
    {
        DiskOverview.Monitor = _monitor;
        return DiskOverview.ReloadAsync();
    }
}
