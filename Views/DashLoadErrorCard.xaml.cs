using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

public partial class DashLoadErrorCard : UserControl
{
    public event RoutedEventHandler? RetryRequested;

    public DashLoadErrorCard()
    {
        InitializeComponent();
    }

    public bool IsShowing => RootPanel.Visibility == Visibility.Visible;

    public void Show(string message)
    {
        ErrorTextBlock.Text = message;
        RootPanel.Visibility = Visibility.Visible;
    }

    public void Hide()
    {
        RootPanel.Visibility = Visibility.Collapsed;
    }

    private void BtnRetry_Click(object sender, RoutedEventArgs e)
    {
        RetryRequested?.Invoke(this, e);
    }
}
