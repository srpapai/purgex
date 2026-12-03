using System.Windows.Controls;
using System.Windows.Media;

namespace PurgeX;

public partial class DashHealthSummaryCard : UserControl
{
    public DashHealthSummaryCard()
    {
        InitializeComponent();
    }

    public void SetSummary(string text, Brush? foreground = null)
    {
        SummaryTextBlock.Text = text;
        if (foreground != null) SummaryTextBlock.Foreground = foreground;
    }
}
