using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace PurgeX;

/// <summary>Página isolada de placa de vídeo: especificações e sensores ao vivo.</summary>
public partial class GpuPage : UserControl
{
    private GpuInfo? _gpu;

    public GpuPage() => InitializeComponent();

    /// <summary>Monitor compartilhado, usado para filtrar as leituras da GPU selecionada.</summary>
    public SensorMonitor? Monitor { get; set; }

    /// <summary>Chips das GPUs detectadas e seleção da primeira (dedicada).</summary>
    public void SetGpus(IReadOnlyList<GpuInfo> gpus)
    {
        GpuChips.Children.Clear();
        for (int i = 0; i < gpus.Count && gpus.Count > 1; i++)
        {
            var g = gpus[i];
            var chip = new RadioButton
            {
                Content = g.Name,
                GroupName = "Gpu",
                Style = (Style)FindResource("Chip"),
                IsChecked = i == 0
            };
            chip.Checked += (_, _) => ShowGpu(g);
            GpuChips.Children.Add(chip);
        }
        if (gpus.Count > 0) ShowGpu(gpus[0]);
    }

    private void ShowGpu(GpuInfo g)
    {
        _gpu = g;
        GpuName.Text = g.Name;
        GpuSubtitle.Text = g.Subtitle;
        GpuVendor.Text = g.Vendor;
        GpuSections.ItemsSource = g.Sections;

        // Sensores do LibreHardwareMonitor deste hardware, em ordem fixa (clock, temperatura, carga...).
        if (Monitor is not null)
        {
            var live = new ListCollectionView(Monitor.Rows)
            {
                Filter = o => ((SensorRow)o).Hardware == g.Name
            };
            live.SortDescriptions.Add(new SortDescription(nameof(SensorRow.Order), ListSortDirection.Ascending));
            live.SortDescriptions.Add(new SortDescription(nameof(SensorRow.Name), ListSortDirection.Ascending));
            GpuLive.ItemsSource = live;
        }
        GpuExtras.ItemsSource = g.LiveExtras();
    }

    /// <summary>Chamado pelo timer da janela para atualizar os extras da GPU selecionada.</summary>
    public void UpdateLive()
    {
        if (_gpu != null && IsVisible) GpuExtras.ItemsSource = _gpu.LiveExtras();
    }
}
