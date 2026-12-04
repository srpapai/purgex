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

    private async Task RefreshAsync()
    {
        DiskHealthStatus.Text = "Carregando informações dos discos...";
        DiskOverview.Monitor = _monitor;
        try
        {
            await DiskOverview.ReloadAsync();
            DiskHealthStatus.Text = "Veja a saúde, temperatura e uso dos seus discos.";
        }
        catch
        {
            DiskHealthStatus.Text = "Não foi possível carregar as informações dos discos agora.";
        }
    }
}
