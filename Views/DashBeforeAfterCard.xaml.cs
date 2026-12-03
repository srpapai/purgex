using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

public partial class DashBeforeAfterCard : UserControl
{
    public DashBeforeAfterCard()
    {
        InitializeComponent();
    }

    public void SetResult(string? text)
    {
        bool has = !string.IsNullOrEmpty(text);
        ResultText.Text = text ?? "";
        RootPanel.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
    }
}
