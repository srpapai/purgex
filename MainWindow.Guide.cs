using System.Windows;

namespace PurgeX;

public partial class MainWindow
{
    private readonly bool _showFirstRunGuide;
    private bool _guideShownThisSession;

    /// <summary>
    /// Três avisos curtos na primeira abertura normal. Não persiste nada: nem settings.json,
    /// registry, TweakBackup ou arquivo próprio. Em execuções de teste/captura nem chega a abrir.
    /// </summary>
    private void ShowFirstRunGuideOnce()
    {
        if (!_showFirstRunGuide || _guideShownThisSession || !AppSettings.FreshInstall) return;
        _guideShownThisSession = true;

        ThemedDialog.Show(this,
            "1/3 \u00B7 Licença — a tranca já foi verificada antes da janela abrir. " +
            "Este guia não altera chave nem grava nada.",
            "PURGEX \u00B7 Primeiros passos", MessageBoxButton.OK, MessageBoxImage.Information);

        ThemedDialog.Show(this,
            "2/3 \u00B7 Atualizações — abra a aba Atualizações e use VERIFICAR AGORA se quiser. " +
            "A consulta é opcional e nunca baixa nada sozinha.",
            "PURGEX \u00B7 Primeiros passos", MessageBoxButton.OK, MessageBoxImage.Information);

        var answer = ThemedDialog.Show(this,
            "3/3 \u00B7 Limpeza segura — a aba Limpeza mostra o que pode ser liberado antes de qualquer ação. " +
            "Deseja abrir Limpeza agora?",
            "PURGEX \u00B7 Primeiros passos", MessageBoxButton.YesNo, MessageBoxImage.Question);

        if (answer == MessageBoxResult.Yes) NavigateToPage("PageClean");
    }
}
