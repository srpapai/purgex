using System.Windows;

namespace PurgeX;

/// <summary>
/// Substituto drop-in do MessageBox: mesma assinatura e mesmo retorno, mas com a janela
/// de alerta/confirmação do PURGEX. Nenhuma decisão de negócio muda aqui.
/// </summary>
public static class ThemedDialog
{
    public static MessageBoxResult Show(Window? owner, string messageBoxText, string caption,
                                        MessageBoxButton button, MessageBoxImage icon)
    {
        bool yesNo = button != MessageBoxButton.OK;
        var dialog = new ConfirmWindow(caption, messageBoxText, yesNo, icon, owner);
        bool? accepted = dialog.ShowDialog();

        if (!yesNo) return MessageBoxResult.OK;
        return accepted == true ? MessageBoxResult.Yes : MessageBoxResult.No;
    }

    public static MessageBoxResult Show(Window? owner, string messageBoxText, string caption,
                                        MessageBoxButton button) =>
        Show(owner, messageBoxText, caption, button, MessageBoxImage.None);

    public static MessageBoxResult Show(Window? owner, string messageBoxText, string caption) =>
        Show(owner, messageBoxText, caption, MessageBoxButton.OK, MessageBoxImage.Information);

    public static MessageBoxResult Show(string messageBoxText, string caption,
                                        MessageBoxButton button, MessageBoxImage icon) =>
        Show(null, messageBoxText, caption, button, icon);

    public static MessageBoxResult Show(string messageBoxText, string caption, MessageBoxButton button) =>
        Show(null, messageBoxText, caption, button, MessageBoxImage.None);

    public static MessageBoxResult Show(string messageBoxText, string caption) =>
        Show(null, messageBoxText, caption, MessageBoxButton.OK, MessageBoxImage.Information);

    public static MessageBoxResult Show(string messageBoxText) =>
        Show(null, messageBoxText, "PURGEX", MessageBoxButton.OK, MessageBoxImage.Information);
}
