using System.Windows;

namespace PurgeX;

/// <summary>Alerta/confirmação com o tema do PURGEX, no lugar do MessageBox do Windows.</summary>
public partial class ConfirmWindow : Window
{
    public ConfirmWindow(string title, string message, bool yesNo, MessageBoxImage icon, Window? owner)
    {
        InitializeComponent();

        Owner = owner;
        WindowStartupLocation = owner is null
            ? WindowStartupLocation.CenterScreen
            : WindowStartupLocation.CenterOwner;
        Title = title;
        Heading.Text = title;
        Body.Text = message;

        BtnNo.Visibility = yesNo ? Visibility.Visible : Visibility.Collapsed;
        BtnYes.Content = yesNo ? "Sim" : "OK";
        Glyph.Text = icon switch
        {
            MessageBoxImage.Warning or MessageBoxImage.Error => "!",
            MessageBoxImage.Information => "i",
            _ => "?",
        };
    }

    private void Yes_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void No_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
