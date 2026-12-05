using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Flotilla.Views;

public sealed record ProfilePreviewRow(int Position, string Name, string Key, string Availability, string CurrentState, string Version);

public sealed class ProfilePreviewWindow : Window
{
    public ProfilePreviewWindow(string name, IReadOnlyList<ProfilePreviewRow> rows, Action apply)
    {
        Title = "Profile preview - " + name;
        Width = 1100; Height = 650; MinWidth = 850; MinHeight = 450;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)Application.Current.FindResource("Bg");
        Foreground = (Brush)Application.Current.FindResource("Text");
        var panel = new DockPanel { Margin = new Thickness(20) };
        var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 15) };
        heading.Children.Add(new TextBlock { Text = name, FontSize = 24, FontWeight = FontWeights.Bold });
        heading.Children.Add(new TextBlock
        {
            Text = $"{rows.Count} saved entries in load order. Preview only: nothing changes until you press Switch to this profile.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0)
        });
        DockPanel.SetDock(heading, Dock.Top); panel.Children.Add(heading);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 15, 0, 0) };
        var use = new Button { Content = "Switch to this profile", Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 12, 0) };
        use.Click += (_, _) => { Close(); apply(); };
        var close = new Button { Content = "Close preview", Padding = new Thickness(14, 8, 14, 8) };
        close.Click += (_, _) => Close();
        buttons.Children.Add(use); buttons.Children.Add(close);
        DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
        var view = new GridView();
        foreach (var column in new[] { ("#", "Position", 42d), ("Mod", "Name", 290d), ("ID / folder", "Key", 170d),
            ("Availability", "Availability", 110d), ("Current setup", "CurrentState", 120d), ("Installed version", "Version", 160d) })
            view.Columns.Add(new GridViewColumn { Header = column.Item1, DisplayMemberBinding = new System.Windows.Data.Binding(column.Item2), Width = column.Item3 });
        panel.Children.Add(new ListView { ItemsSource = rows, View = view,
            Background = (Brush)Application.Current.FindResource("Card"), Foreground = Foreground });
        Content = panel;
    }
}
