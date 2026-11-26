using System;
using System.Windows;

namespace PurgeX;

public partial class MainWindow
{
    /// <summary>
    /// Mantém a página atual em memória só para o relatório de suporte. Não grava nada.
    /// </summary>
    private void SetCurrentPage(string page)
    {
        _currentPage = page;
        SupportReportContext.CurrentPage = page;
    }

    private void BtnCopySupportReport_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(SupportReport.Capture(_currentPage ?? "—"));
            Toast("Relatório copiado",
                  "Resumo sanitizado na área de transferência. Nada foi enviado e nenhum arquivo foi gravado.",
                  "\uE8C8");
        }
        catch (Exception ex)
        {
            ThemedDialog.Show(this, "Não foi possível copiar: " + ex.Message,
                              "PURGEX", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
