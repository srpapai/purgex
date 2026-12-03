using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

public partial class DashNextStepCard : UserControl
{
    public event RoutedEventHandler? BenchRequested;

    public DashNextStepCard()
    {
        InitializeComponent();
    }

    public void SetText(string text) => NextText.Text = text;

    private void Bench_Click(object sender, RoutedEventArgs e) => BenchRequested?.Invoke(this, e);
}
