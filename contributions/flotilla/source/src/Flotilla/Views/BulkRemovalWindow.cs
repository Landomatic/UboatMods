using System.Windows;
using System.Windows.Controls;
using System.IO;
using Flotilla.Mods;

namespace Flotilla.Views;

public sealed class BulkRemovalWindow : Window
{
    public BulkRemovalWindow(string message, IReadOnlyList<ModFolder> kept, bool confirmation, Action openLocalFolder)
    {
        Title = confirmation ? "Delete all — local mods will be kept" : "Delete all — result and local mods kept";
        Width = 760; Height = 620; MinWidth = 520; MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(20) };
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock
        {
            Text = $"Local mods being kept ({kept.Count})", FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 20, 0, 10)
        });
        if (kept.Count == 0) panel.Children.Add(new TextBlock { Text = "No local mods are currently listed." });
        var folderHelp = new TextBlock
        {
            Text = "To remove a kept mod manually, close UBOAT and its launcher and inspect the folder path listed below. Hidden local mods use a holding folder outside Mods; choose Off to restore them first, or open their folder from the mod row. This button only opens Mods; it does not delete anything or confirm removal.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14)
        };
        panel.Children.Add(folderHelp);
        foreach (var mod in kept)
        {
            var name = mod.Manifest?.Name is { Length: > 0 } title ? title : mod.Key;
            panel.Children.Add(new TextBlock { Text = "• " + name, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(new TextBlock
            {
                Text = mod.Path ?? mod.Key, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(12, 2, 0, 12), Opacity = 0.8
            });
        }
        grid.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        Grid.SetRow(buttons, 1);
        var open = new Button
        {
            Content = "Open local mods folder", MinHeight = 32, Padding = new Thickness(12, 4, 12, 4),
            Margin = new Thickness(0, 0, 12, 6), ToolTip = "Opens your configured UBOAT Mods folder. No files are removed."
        };
        open.Click += (_, _) =>
        {
            try { openLocalFolder(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
            { folderHelp.Text = "Couldn't open the local mods folder: " + e.Message; }
        };
        buttons.Children.Add(open);
        var cancel = new Button
        {
            Content = confirmation ? "Cancel — keep everything" : "Close", IsCancel = true, IsDefault = true,
            MinHeight = 32, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 0, 6)
        };
        cancel.Click += (_, _) => DialogResult = false;
        buttons.Children.Add(cancel);
        if (confirmation)
        {
            var remove = new Button { Content = "Delete managed mods", Margin = new Thickness(12, 0, 0, 6), MinHeight = 32, Padding = new Thickness(12, 4, 12, 4) };
            remove.Click += (_, _) => DialogResult = true;
            buttons.Children.Add(remove);
        }
        grid.Children.Add(buttons);
        Content = grid;
    }
}
