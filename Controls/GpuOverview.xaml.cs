using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace PurgeX;

/// <summary>Card reutilizável com especificações e sensores ao vivo de uma GPU.</summary>
public partial class GpuOverview : UserControl
{
    private GpuInfo? _gpu;

    public GpuOverview() => InitializeComponent();

    /// <summary>Monitor compartilhado, usado para filtrar as leituras da GPU exibida.</summary>
    public SensorMonitor? Monitor { get; set; }

    /// <summary>Preenche nome, subtítulo, vendor, seções e o filtro de sensores de uma GPU.</summary>
    public void SetGpu(GpuInfo gpu)
    {
        _gpu = gpu;
        GpuName.Text = gpu.Name;
        GpuSubtitle.Text = gpu.Subtitle;
        GpuVendor.Text = gpu.Vendor;
        GpuSections.ItemsSource = gpu.Sections;
        NoSpecsText.Visibility = gpu.Sections.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        // Sensores do LibreHardwareMonitor deste hardware, em ordem fixa (clock, temperatura, carga...).
        if (Monitor is not null)
        {
            var live = new ListCollectionView(Monitor.Rows)
            {
                Filter = o => ((SensorRow)o).Hardware == gpu.Name
            };
            live.SortDescriptions.Add(new SortDescription(nameof(SensorRow.Order), ListSortDirection.Ascending));
            live.SortDescriptions.Add(new SortDescription(nameof(SensorRow.Name), ListSortDirection.Ascending));
            GpuLive.ItemsSource = live;
            UpdateLiveEmpty(live);
        }
        else
        {
            GpuLive.ItemsSource = null;
            NoLiveText.Visibility = Visibility.Visible;
        }
        var extras = gpu.LiveExtras();
        GpuExtras.ItemsSource = extras;
        GpuExtras.Visibility = extras is System.Collections.ICollection c && c.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Chamado pelo timer para atualizar os extras da GPU exibida.</summary>
    public void UpdateLive()
    {
        if (_gpu == null || !IsVisible) return;
        var extras = _gpu.LiveExtras();
        if (!ReferenceEquals(GpuExtras.ItemsSource, extras)) GpuExtras.ItemsSource = extras;
        GpuExtras.Visibility = extras is System.Collections.ICollection c && c.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        UpdateLiveEmpty();
    }

    /// <summary>Volta ao estado vazio, sem especificações nem leituras ao vivo.</summary>
    public void Clear()
    {
        _gpu = null;
        GpuName.Text = "Nenhuma placa de vídeo detectada";
        GpuSubtitle.Text = "Verifique se os drivers da placa de vídeo estão instalados e tente novamente.";
        GpuVendor.Text = "";
        GpuSections.ItemsSource = null;
        GpuLive.ItemsSource = null;
        GpuExtras.ItemsSource = null;
        NoSpecsText.Visibility = Visibility.Visible;
        NoLiveText.Visibility = Visibility.Visible;
    }

    private void UpdateLiveEmpty(ListCollectionView? live = null)
    {
        live ??= GpuLive.ItemsSource as ListCollectionView;
        bool has = live != null && !live.IsEmpty;
        NoLiveText.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
    }
}
