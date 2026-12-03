using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Página isolada de placa de vídeo: especificações e sensores ao vivo.</summary>
public partial class GpuPage : UserControl
{
    private GpuInfo? _gpu;
    private SensorMonitor? _monitor;

    public GpuPage() => InitializeComponent();

    /// <summary>Mantém o texto visível e o nome de automação do status sempre sincronizados.</summary>
    private void SetStatus(string text)
    {
        GpuStatus.Text = text;
        System.Windows.Automation.AutomationProperties.SetName(GpuStatus, text);
    }

    /// <summary>Monitor compartilhado, também injetado no card de visão geral.</summary>
    public SensorMonitor? Monitor
    {
        get => _monitor;
        set
        {
            _monitor = value;
            GpuOverview.Monitor = value;
        }
    }

    /// <summary>Chips das GPUs detectadas e seleção da primeira (dedicada).</summary>
    public void SetGpus(IReadOnlyList<GpuInfo> gpus)
    {
        GpuChips.Children.Clear();
        if (gpus.Count == 0)
        {
            _gpu = null;
            GpuOverview.Clear();
            SetStatus("Nenhuma placa de vídeo foi detectada.");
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
        SetStatus(gpus.Count > 1
            ? $"{gpus.Count} placas de vídeo detectadas. Selecione uma acima."
            : "Detalhes e leituras ao vivo da sua placa de vídeo.");
    }

    private void ShowGpu(GpuInfo g)
    {
        _gpu = g;
        GpuOverview.SetGpu(g);
    }

    /// <summary>Chamado pelo timer da janela para atualizar os extras da GPU selecionada.</summary>
    public void UpdateLive()
    {
        if (_gpu == null || !IsVisible) return;
        GpuOverview.UpdateLive();
    }
}
