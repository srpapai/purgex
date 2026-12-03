using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

public partial class DashProfileDetailsCard : UserControl
{
    public DashProfileDetailsCard()
    {
        InitializeComponent();
    }

    public void SetDetails(string impact, string changes, string delta, string noTouch)
    {
        ImpactText.Text = impact;
        ChangesText.Text = changes;
        DeltaText.Text = delta;
        NoTouchText.Text = noTouch;
    }

    public void SetVisible(bool visible) => RootPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
}
