using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

public partial class DashOnboardingChecklistCard : UserControl
{
    public event RoutedEventHandler? DismissRequested;

    public DashOnboardingChecklistCard()
    {
        InitializeComponent();
    }

    public bool IsShowing => RootPanel.Visibility == Visibility.Visible;

    public void Show() => RootPanel.Visibility = Visibility.Visible;
    public void Hide() => RootPanel.Visibility = Visibility.Collapsed;

    private void BtnDismiss_Click(object sender, RoutedEventArgs e)
    {
        DismissRequested?.Invoke(this, e);
    }
}
