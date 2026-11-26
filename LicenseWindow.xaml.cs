using System.Diagnostics;
using System.Windows;

namespace PurgeX;

/// <summary>Tela de ativação exibida antes do app principal quando não há licença válida.</summary>
public partial class LicenseWindow : Window
{
    private const string StoreUrl = "https://purgex-license.lyon-alvarenga.workers.dev/loja/";
    private readonly string _machineId;

    public LicenseWindow(string? reason = null)
    {
        InitializeComponent();
        _machineId = Licensing.MachineId();
        MachineIdText.Text = _machineId;
        StatusText.Text = string.IsNullOrWhiteSpace(reason)
            ? "Sem chave o PURGEX não abre. O ID acima identifica somente este computador."
            : reason + " Envie o ID acima para receber a chave.";
    }

    private void StoreLink_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(StoreUrl) { UseShellExecute = true }); }
        catch (Exception ex) { StatusText.Text = "Não foi possível abrir a loja: " + ex.Message; }
    }

    private void BtnCopyId_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(_machineId); StatusText.Text = "ID copiado. Envie junto com o pedido de chave."; }
        catch (Exception ex) { StatusText.Text = "Não foi possível copiar: " + ex.Message; }
    }

    private void BtnActivate_Click(object sender, RoutedEventArgs e)
    {
        if (Licensing.Activate(TxtKey.Text, out string message))
        {
            DialogResult = true;
            Close();
            return;
        }
        StatusText.Text = message;
    }

    private void BtnExit_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
