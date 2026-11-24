using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PurgeX;

/// <summary>Painel de diagnóstico das fontes de leitura usadas pelo app.</summary>
public partial class MainWindow
{
    private void RefreshSensorSources()
    {
        if (SensorSources == null) return;
        SensorSources.Children.Clear();

        string lhm = _monitor.IsOpen ? $"ativo · {_monitor.Rows.Count} leituras" : "iniciando…";
        AddSourceChip("LibreHardwareMonitor", lhm, "CPU, placa-mãe, memória, discos e rede");

        string pawn = SensorMonitor.IsPawnIOInstalled ? "instalado" : "não instalado";
        AddSourceChip("PawnIO", pawn, "temperatura/consumo da CPU");

        string nvml = Nvml.Available ? "disponível" : "sem driver NVIDIA";
        AddSourceChip("NVML", nvml, "somente GPU NVIDIA");

        string admin = SensorMonitor.IsElevated ? "sim" : "não";
        AddSourceChip("Administrador", admin, "acesso aos registradores e ao registro");

        float? temp = _monitor.CpuTemperature;
        string value = temp is float t ? $"{t:0} °C" : "sem leitura";
        string note = temp is not null ? "temperatura do pacote" : _monitor.DiagnoseCpuSensors() switch
        {
            SensorMonitor.CpuSensorProblem.NotElevated => "abra como administrador",
            SensorMonitor.CpuSensorProblem.PawnIOMissing => "instale o PawnIO",
            SensorMonitor.CpuSensorProblem.ReadFailed => "driver presente, leitura falhou",
            _ => ""
        };
        AddSourceChip("CPU", value, note);
    }

    private void AddSourceChip(string label, string value, string note)
    {
        var border = new Border
        {
            Background = (Brush)FindResource("Card"),
            BorderBrush = (Brush)FindResource("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 0, 8, 8)
        };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)FindResource("Faint")
        });
        stack.Children.Add(new TextBlock
        {
            Text = value,
            FontSize = 13,
            Foreground = (Brush)FindResource("Fg"),
            Margin = new Thickness(0, 2, 0, 0)
        });
        if (!string.IsNullOrWhiteSpace(note))
            stack.Children.Add(new TextBlock
            {
                Text = note,
                FontSize = 10,
                Foreground = (Brush)FindResource("Muted"),
                Margin = new Thickness(0, 2, 0, 0)
            });
        border.Child = stack;
        SensorSources.Children.Add(border);
    }
}
