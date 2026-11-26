using System.Windows;
using System.Windows.Media;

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
        var (background, foreground, glyph) = icon switch
        {
            MessageBoxImage.Warning => ("DialogWarnBg", "DialogWarnFg", "!"),
            MessageBoxImage.Error => ("DialogDangerBg", "DialogDangerFg", "!"),
            MessageBoxImage.Information => ("DialogInfoBg", "DialogInfoFg", "i"),
            _ => ("DialogDangerBg", "DialogDangerFg", "?"),
        };
        IconTile.Background = (Brush)FindResource(background);
        Glyph.Foreground = (Brush)FindResource(foreground);
        Glyph.Text = glyph;
    }

    private void Yes_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void No_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
