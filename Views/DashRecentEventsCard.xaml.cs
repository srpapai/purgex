using System.Collections;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

public partial class DashRecentEventsCard : UserControl
{
    public DashRecentEventsCard()
    {
        InitializeComponent();
    }

    public void SetItems(IEnumerable? items)
    {
        var list = items as IList ?? items?.Cast<object>().ToList();
        EventsList.ItemsSource = list;
        int count = list?.Count ?? 0;
        EmptyText.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
