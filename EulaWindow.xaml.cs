using System.Windows;

namespace PurgeX;

public partial class EulaWindow : Window
{
    public EulaWindow()
    {
        InitializeComponent();
        EulaText.Text = Eula.Text;
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
        Eula.Accept();
        DialogResult = true;
        Close();
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
