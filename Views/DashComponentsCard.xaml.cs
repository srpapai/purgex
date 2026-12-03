using System.Collections;
using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

public partial class DashComponentsCard : UserControl
{
    public event RoutedEventHandler? NavigateRequested;

    public DashComponentsCard()
    {
        InitializeComponent();
    }

    public void SetItems(IEnumerable? items) => ComponentsList.ItemsSource = items;

    private void Go_Click(object sender, RoutedEventArgs e) => NavigateRequested?.Invoke(sender, e);
}
