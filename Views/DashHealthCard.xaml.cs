using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PurgeX;

public partial class DashHealthCard : UserControl
{
    public event RoutedEventHandler? OptimizeRequested;
    public event RoutedEventHandler? ExportReportRequested;

    public DashHealthCard()
    {
        InitializeComponent();
    }

    public void SetHealth(IEnumerable? items, string summary, Brush? summaryForeground = null)
    {
        HealthList.ItemsSource = items;
        SummaryText.Text = summary;
        if (summaryForeground != null) SummaryText.Foreground = summaryForeground;
    }

    private void Optimize_Click(object sender, RoutedEventArgs e) => OptimizeRequested?.Invoke(this, e);
    private void ExportReport_Click(object sender, RoutedEventArgs e) => ExportReportRequested?.Invoke(this, e);
}
