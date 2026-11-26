using System.Windows;

namespace PurgeX;

/// <summary>Confirmação do modo avançado com o tema do app, no lugar do MessageBox do Windows.</summary>
public partial class AdvancedConfirmWindow : Window
{
    public AdvancedConfirmWindow() => InitializeComponent();

    private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
