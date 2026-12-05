using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using Flotilla.Mods;
using Flotilla.UI;
using Flotilla.Views;

var passed = 0;
void Check(bool condition, string name) { if (!condition) throw new Exception(name); passed++; Console.WriteLine("ok " + name); }
Exception? failure = null;
var thread = new Thread(() =>
{
    try
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var part in new[] { "Sonar", "Icons", "Controls" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            { Source = new Uri($"pack://application:,,,/Flotilla.ImportTest;component/Theme/{part}.xaml") });
        var parent = new MenuItem { Header = "Status", Style = (Style)app.FindResource(typeof(MenuItem)) };
        parent.Items.Add(new MenuItem { Header = "All" });
        parent.Measure(new Size(300, 80));
        parent.ApplyTemplate();
        var popup = parent.Template.FindName("PART_Popup", parent) as Popup;
        Check(popup is not null, "theme provides the submenu popup missing in the recorded failure");
        Check(popup!.Placement == PlacementMode.Right, "submenu opens beside its parent item");
        Check(popup.Child is Border { Child: ScrollViewer { Content: ItemsPresenter } }, "submenu presents the actual child choices");
        Check(((Path)parent.Template.FindName("SubmenuArrow", parent)).Visibility == Visibility.Visible, "submenu headers show a visible arrow");
        var leaf = new MenuItem { Header = "On", IsCheckable = true, Style = parent.Style };
        leaf.Measure(new Size(300, 80)); leaf.ApplyTemplate();
        var check = (Path)leaf.Template.FindName("CheckMark", leaf);
        Check(check.Visibility == Visibility.Collapsed, "unchecked choices have no selection mark");
        leaf.IsChecked = true;
        Check(check.Visibility == Visibility.Visible, "selected choices render their checkmark");
        leaf.IsChecked = false;
        Check(check.Visibility == Visibility.Collapsed, "deselecting a choice clears its mark");
        Check(((Path)leaf.Template.FindName("SubmenuArrow", leaf)).Visibility == Visibility.Collapsed, "leaf choices do not show a false submenu arrow");
        Check(!popup.IsOpen, "constructing the template does not open menus or modify the active setup");
        var view = new InstalledView();
        Check(new SettingsView().FindName("WorkshopFolderButton") is Button { IsEnabled: true }, "Folders exposes a usable Workshop shortcut");
        var creatorTile = new ModTile(new Flotilla.Steam.WorkshopItem(3342143865, "Fixture radio", "", "", 0, DateTime.UtcNow, DateTime.UtcNow, 0, [], Creator: 1));
        creatorTile.ShowCreators([new(1, "MaGlas"), new(2, "Landomatic")]);
        var modPage = new ModPage { DataContext = creatorTile };
        modPage.Measure(new Size(1000, 800)); modPage.Arrange(new Rect(0, 0, 1000, 800)); modPage.UpdateLayout();
        var creatorNames = (ItemsControl)modPage.FindName("CreatorNames");
        Check(creatorNames.Items.Count == 2 && ((Flotilla.Steam.WorkshopCreator)creatorNames.Items[1]).Separator == ", ",
            "actual mod page binds both creators with a comma before the collaborator");
        Flotilla.Steam.WorkshopCreator? clickedCreator = null;
        modPage.AuthorRequested += person => clickedCreator = person;
        var collaboratorButton = new Button { DataContext = creatorTile.Creators[1] };
        typeof(ModPage).GetMethod("OnAuthor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(modPage, [collaboratorButton, new RoutedEventArgs()]);
        Check(clickedCreator?.Name == "Landomatic" && clickedCreator.Id == 2, "mod-page collaborator action selects that person's identity");
        var order = (ListBox)view.FindName("Order");
        var row = (Grid)order.ItemTemplate.LoadContent();
        var mod = new InstalledMod(new ModFolder("Fixture", ModSource.Local, @"C:\fixture\Fixture", null)) { Enabled = true };
        row.DataContext = mod;
        void Refresh()
        {
            row.Measure(new Size(1000, 72)); row.Arrange(new Rect(0, 0, 1000, 72)); row.UpdateLayout();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        }
        Refresh();
        var positions = row.Children.OfType<UniformGrid>().Single().Children.OfType<Button>().ToList();
        Check(positions.Select(b => b.Content.ToString()).SequenceEqual(["Hidden", "Off", "On"]), "real row template presents Hidden, Off and On left to right");
        Check(((System.Windows.Media.SolidColorBrush)positions[0].Background).Color == System.Windows.Media.Colors.Black, "left Hidden button is black");
        Check(positions.All(b => Math.Abs(b.ActualWidth - positions[0].ActualWidth) < 0.1 && b.ActualHeight == 28) && positions[0].ActualWidth >= 50,
            "all three positions have equal full-size hit areas with room for Hidden");
        Check(positions.All(b => b.Opacity >= 0.75), "unselected states retain readable contrast");
        var more = (Button)view.FindName("MoreButton");
        Check(more.ContextMenu.Items.OfType<MenuItem>().Select(i => i.Header?.ToString()).Contains("Hide all mods")
            && more.ContextMenu.Items.OfType<MenuItem>().Select(i => i.Header?.ToString()).Contains("Turn on all mods"),
            "More exposes explicit hide-all and turn-on-all actions beside disable-all");
        Check(Equals(positions[1].Background, app.FindResource("Muted")) && Equals(positions[2].Background, app.FindResource("Accent")), "Off and On retain the existing grey and accent colors");
        Check(positions.All(b => Equals(b.ToolTip, "Load this mod when UBOAT starts")), "On selection supplies the current-state tooltip to the whole control");
        mod.Enabled = false; Refresh();
        Check(positions.All(b => Equals(b.ToolTip, "Disable this Mod")) && positions[1].Opacity == 1, "middle selection updates its highlight and tooltip");
        mod.IsHidden = true; Refresh();
        Check(positions.All(b => Equals(b.ToolTip, "Disable and Hide this Mod from the Launcher")) && positions[0].Opacity == 1, "Hidden selection updates the black position and current-state tooltip");
        Check(positions[0].BorderThickness == new Thickness(2) && positions.Skip(1).All(b => b.BorderThickness == new Thickness(0))
            && Equals(positions[0].BorderBrush, app.FindResource("Warn")), "only selected Hidden has a gold ring; unselected options are borderless");
        mod.Enabled = true; Refresh();
        Check(positions[2].Opacity == 1 && !mod.IsHidden, "selecting On clears Hidden in the actual row bindings");
        Check(positions[2].BorderThickness == new Thickness(2) && positions.Take(2).All(b => b.BorderThickness == new Thickness(0))
            && Equals(positions[2].BorderBrush, app.FindResource("Warn")), "gold selection ring moves to On and clears the previous border");
        Check(view.FindName("StatusHidden") is MenuItem { Header: "Hidden" }, "Hidden is selectable in the real status filter menu");
        row.DataContext = new InstalledMod(ModFolder.Missing("Missing fixture")); Refresh();
        Check(!positions[0].IsEnabled && !positions[2].IsEnabled && positions[1].IsEnabled, "missing mods cannot claim successful hiding or loading");
        app.Shutdown();
    }
    catch (Exception e) { failure = e; }
});
thread.SetApartmentState(ApartmentState.STA);
thread.Start(); thread.Join();
if (failure is not null) throw failure;
Console.WriteLine($"{passed} real-theme menu assertions passed. No live app settings or mod state changed.");
