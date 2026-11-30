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
        string hint = string.IsNullOrWhiteSpace(reason) ? "" : HintFor(reason);
        StatusText.Text = string.IsNullOrWhiteSpace(reason)
            ? "Sem chave o PURGEX não abre. O ID acima identifica somente este computador."
            : reason + (string.IsNullOrWhiteSpace(hint) ? "" : " " + hint);
    }

    private static string HintFor(string reason)
    {
        if (reason.Contains("inválida", StringComparison.OrdinalIgnoreCase) ||
            reason.Contains("outro computador", StringComparison.OrdinalIgnoreCase) ||
            reason.Contains("não encontrada", StringComparison.OrdinalIgnoreCase))
            return "Envie o ID acima para receber a chave.";
        if (reason.Contains("expirada", StringComparison.OrdinalIgnoreCase) ||
            reason.Contains("revogada", StringComparison.OrdinalIgnoreCase))
            return "Peça uma renovação ao vendedor.";
        if (reason.Contains("conexão", StringComparison.OrdinalIgnoreCase) ||
            reason.Contains("indisponível", StringComparison.OrdinalIgnoreCase) ||
            reason.Contains("temporariamente", StringComparison.OrdinalIgnoreCase))
            return "Conecte-se à internet e tente novamente.";
        if (reason.Contains("Muitas tentativas", StringComparison.OrdinalIgnoreCase))
            return "Aguarde um minuto antes de tentar de novo.";
        return "";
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

    private static void Diag(string passo)
    {
        try
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "purgex-ativacao-diag.txt");
            System.IO.File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss") + " " + passo + Environment.NewLine);
        }
        catch { }
    }

    private async void BtnActivate_Click(object sender, RoutedEventArgs e)
    {
        Diag("clique recebido; chaveLen=" + (TxtKey?.Text?.Length ?? 0));
        if (BtnActivate != null) BtnActivate.IsEnabled = false;
        if (BtnActivate != null) BtnActivate.Content = "VALIDANDO...";
        StatusText.Text = "Validando a chave...";
        try
        {
            Diag("chamando Licensing.ActivateAsync");
            var (ok, message) = await Licensing.ActivateAsync(TxtKey?.Text ?? "");
            Diag("ActivateAsync retornou " + ok + "; msg=" + (message is null ? "" : message.Substring(0, Math.Min(120, message.Length))));
            if (ok)
            {
                DialogResult = true;
                Close();
                return;
            }
            StatusText.Text = message;
        }
        catch (Exception ex)
        {
            Diag("EXCECAO: " + ex.GetType().Name);
            ErrorLog.Append("ativacao", ex);
            StatusText.Text = "Não foi possível validar a chave agora. Tente novamente em instantes.";
        }
        finally
        {
            Diag("finally; reabilitando botao");
            if (BtnActivate != null) BtnActivate.IsEnabled = true;
            if (BtnActivate != null) BtnActivate.Content = "ATIVAR";
        }
    }

    private void BtnExit_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
