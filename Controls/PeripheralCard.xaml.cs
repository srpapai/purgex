using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Card reutilizável com a lista de periféricos detectados e links de suporte.</summary>
public partial class PeripheralCard : UserControl
{
    public PeripheralCard() => InitializeComponent();

    /// <summary>Atualiza o texto de status da detecção.</summary>
    public void SetHint(string text) => PeriphHint.Text = text;

    /// <summary>Atualiza a lista de periféricos exibida no card.</summary>
    public void SetDevices(IEnumerable<PeriphVm> devices) => PeriphList.ItemsSource = devices;

    private void PeriphSupport_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string url && !string.IsNullOrWhiteSpace(url))
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { PeriphHint.Text = "Não foi possível abrir o link de suporte. Tente novamente."; }
        }
    }
}
