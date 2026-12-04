using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

public sealed class DashRecommendation
{
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public string ActionLabel { get; init; } = "Ver";
    public string Page { get; init; } = "";
}

public partial class DashRecommendationsCard : UserControl
{
    public event EventHandler<string>? NavigateRequested;

    public DashRecommendationsCard()
    {
        InitializeComponent();
    }

    public void SetItems(IReadOnlyList<DashRecommendation> items)
    {
        RecsList.ItemsSource = items;
        RootBorder.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Action_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string page } && !string.IsNullOrWhiteSpace(page))
            NavigateRequested?.Invoke(this, page);
    }
}
