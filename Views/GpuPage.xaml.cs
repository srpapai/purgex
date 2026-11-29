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
        if (gpus.Count == 0)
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
            GpuStatus.Text = "Nenhuma placa de vídeo foi detectada.";
            return;
        }

        for (int i = 0; i < gpus.Count && gpus.Count > 1; i++)
        {
            var g = gpus[i];
            var chip = new RadioButton
            {
                Content = g.Name,
                GroupName = "Gpu",
                Style = (Style)FindResource("Chip"),
                IsChecked = i == 0,
                ToolTip = g.Name
            };
            System.Windows.Automation.AutomationProperties.SetName(chip, "Selecionar placa de vídeo: " + g.Name);
            chip.Checked += (_, _) => ShowGpu(g);
            GpuChips.Children.Add(chip);
        }
        ShowGpu(gpus[0]);
        GpuStatus.Text = gpus.Count > 1
            ? $"{gpus.Count} placas de vídeo detectadas. Selecione uma acima."
            : "Detalhes e leituras ao vivo da sua placa de vídeo.";
    }

    private void ShowGpu(GpuInfo g)
    {
        _gpu = g;
        GpuName.Text = g.Name;
        GpuSubtitle.Text = g.Subtitle;
        GpuVendor.Text = g.Vendor;
        GpuSections.ItemsSource = g.Sections;
        NoSpecsText.Visibility = g.Sections.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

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
            UpdateLiveEmpty(live);
        }
        else
        {
            GpuLive.ItemsSource = null;
            NoLiveText.Visibility = Visibility.Visible;
        }
        var extras = g.LiveExtras();
        GpuExtras.ItemsSource = extras;
        GpuExtras.Visibility = extras is System.Collections.ICollection c && c.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateLiveEmpty(ListCollectionView? live = null)
    {
        live ??= GpuLive.ItemsSource as ListCollectionView;
        bool has = live != null && !live.IsEmpty;
        NoLiveText.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Chamado pelo timer da janela para atualizar os extras da GPU selecionada.</summary>
    public void UpdateLive()
    {
        if (_gpu == null || !IsVisible) return;
        var extras = _gpu.LiveExtras();
        if (!ReferenceEquals(GpuExtras.ItemsSource, extras)) GpuExtras.ItemsSource = extras;
        GpuExtras.Visibility = extras is System.Collections.ICollection c && c.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        UpdateLiveEmpty();
    }
}
