using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

public partial class DashQuickActionsCard : UserControl
{
    public event EventHandler<string>? ActionRequested;
    public event RoutedEventHandler? CustomizeRequested;

    public DashQuickActionsCard()
    {
        InitializeComponent();
    }

    public void SetActions(IReadOnlyList<(string Id, string Label)> actions)
    {
        ActionsGrid.Children.Clear();
        for (int i = 0; i < actions.Count; i++)
        {
            var (id, label) = actions[i];
            var btn = new Button
            {
                Content = label,
                Tag = id,
                Padding = new Thickness(10, 10, 10, 10),
                Margin = new Thickness(0, 0, i < actions.Count - 1 ? 8 : 0, 0),
                Style = (Style)FindResource("OutlineButton")
            };
            btn.Click += (_, _) => ActionRequested?.Invoke(this, id);
            ActionsGrid.Children.Add(btn);
        }
    }

    private void Customize_Click(object sender, RoutedEventArgs e) => CustomizeRequested?.Invoke(this, e);
}
