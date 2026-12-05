using System.Windows;
using System.Windows.Controls;
using Flotilla.Mods;
using Flotilla.UI;

namespace Flotilla.Views;

public sealed class UnresolvedImportsWindow : Window
{
    public UnresolvedImportsWindow(IReadOnlyList<UnresolvedImport> missing, Func<Task> retry,
        string retryText = "Retry matching this setup")
    {
        Title = "Mods still needed for this setup";
        Width = 700; Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock
        {
            Text = "These entries remain in the requested setup. A failed lookup does not mean a mod was deleted. Their saved positions are shown below.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 15)
        });
        foreach (var entry in missing)
        {
            panel.Children.Add(new TextBlock { Text = $"{entry.Position}. {entry.Entry.Name}", FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(new TextBlock { Text = $"Workshop ID: {entry.Entry.Key}\n{entry.Reason}", TextWrapping = TextWrapping.Wrap });
            var open = new Button { Content = "Open Workshop", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 5, 0, 16) };
            open.Click += (_, _) => Shell.Open(entry.WorkshopUrl);
            panel.Children.Add(open);
        }
        var retryButton = new Button { Content = retryText, HorizontalAlignment = HorizontalAlignment.Left };
        retryButton.Click += async (_, _) => { Close(); await retry(); };
        panel.Children.Add(retryButton);
        var close = new Button { Content = "Close", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        close.Click += (_, _) => Close();
        panel.Children.Add(close);
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
}
