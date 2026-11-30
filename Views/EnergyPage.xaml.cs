using System.Windows.Controls;

namespace PurgeX;

/// <summary>Página isolada de energia (bateria e fonte). Só depende das linhas de sensor injetadas.</summary>
public partial class EnergyPage : UserControl
{
    private SensorMonitor? _monitor;

    public EnergyPage() => InitializeComponent();

    public SensorMonitor? Monitor
    {
        get => _monitor;
        set
        {
            _monitor = value;
            if (EnergyOverview is not null) EnergyOverview.Monitor = value;
        }
    }

    /// <summary>Mantido com o mesmo nome para a navegação do MainWindow (case "PageEnergy").</summary>
    public void Reload() => _ = RefreshAsync();

    private Task RefreshAsync()
    {
        EnergyOverview.Monitor = _monitor;
        return EnergyOverview.ReloadAsync();
    }
}
