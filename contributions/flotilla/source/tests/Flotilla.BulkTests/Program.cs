using System.IO;
using Flotilla.Mods;
using Flotilla.Views;
using Flotilla.Steam;
using System.Windows;
using System.Windows.Controls;

var passed = 0;
void Check(bool condition, string text) { if (!condition) throw new Exception(text); passed++; Console.WriteLine("ok " + text); }
var scratch = Path.Combine(Path.GetTempPath(), "FlotillaBulkFixtures-" + Guid.NewGuid().ToString("N"));
var mods = Path.Combine(scratch, "Mods");
var workshop = Path.Combine(scratch, "Workshop");
var recycle = Path.Combine(scratch, "SimulatedRecycleBin");
Directory.CreateDirectory(recycle);
string Folder(string root, string name, string? manifest = null)
{
    var folder = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
    if (manifest is not null) File.WriteAllText(Path.Combine(folder, "Manifest.json"), manifest);
    return folder;
}
var local = Folder(mods, "MyLocalPatch", "{\"name\":\"My local patch\"}");
var data = Folder(mods, "OmniView");
File.WriteAllText(Path.Combine(data, "OmniViewConfig.txt"), "user data");
Folder(mods, "EmptyData");
var broken = Folder(mods, "BrokenMod", "{ invalid JSON");
var download = Folder(mods, "123", "{}");
Folder(workshop, "456", "{}");
Folder(workshop, "789");
var found = ModFolder.Scan(mods, workshop).ToList();
Check(found.Select(m => m.Key).Order().SequenceEqual(new[] { "123", "BrokenMod", "MyLocalPatch", "steam:456" }.Order()), "scanner excludes data-only and incomplete Workshop folders");
Check(found.Single(m => m.Key == "BrokenMod").Manifest is null, "malformed actual mods remain visible for diagnosis");
var excluded = ModFolder.DataFolderKeys(mods);
Check(excluded.SetEquals(["OmniView", "EmptyData"]), "data exclusion identifies only folders lacking a manifest");
var merged = ModList.Merge(new[] { "OmniView", "MyLocalPatch" }.Where(k => !excluded.Contains(k)).ToList(),
    new[] { "OmniView", "MyLocalPatch", "MissingRealMod" }.Where(k => !excluded.Contains(k)).ToList(), found.Select(m => m.Key));
Check(merged.All(m => m.Key != "OmniView") && merged.Any(m => m.Key == "MissingRealMod" && m.Enabled), "stale enabled data-folder entries are excluded while genuinely missing mods remain");
Check(ModFolder.DataFolderKeys(mods).Count == 2 && File.ReadAllText(Path.Combine(data, "OmniViewConfig.txt")) == "user data", "scanning never edits data folders");

var calls = new List<ulong>();
Task<ImportAttempt> Unsubscribe(ulong id) { calls.Add(id); return Task.FromResult(new ImportAttempt(true)); }
var targets = found.Append(ModFolder.Missing("MissingRealMod")).ToList();
var addedLater = Folder(mods, "AddedAfterConfirmation", "{}");
var result = await BulkModRemoval.RunAsync(targets, Unsubscribe, () => false);
Check(result.Removed.Count == 2 && result.Failures.Count == 0 && result.Kept.Count == 3, "only Steam and missing entries are removed; all local sources are kept");
Check(calls.SequenceEqual([456UL]), "local Workshop IDs never trigger unsubscription");
Check(Directory.Exists(Path.Combine(workshop, "456")), "Steam file cleanup is left to Steam");
Check(Directory.Exists(addedLater) && Directory.Exists(broken) && Directory.Exists(download), "only confirmed entries are affected; later additions are kept");
Check(File.ReadAllText(Path.Combine(data, "OmniViewConfig.txt")) == "user data", "bulk removal preserves data-only folders");
Check(Directory.Exists(local) && Directory.Exists(download) && Directory.Exists(broken), "genuine local mods, Flotilla downloads and malformed local mods remain on disk");
Check(result.Kept.Select(m => m.Key).Order().SequenceEqual(new[] { "123", "BrokenMod", "MyLocalPatch" }.Order()), "result explicitly lists every protected local mod");
Check(result.Kept.All(m => !result.Removed.Contains(m.Key)), "protected local mods are never counted as removed");

var blocked = await BulkModRemoval.RunAsync([found.Single(m => m.Source == ModSource.Steam)], Unsubscribe, () => true);
Check(blocked.Removed.Count == 0 && blocked.Failures.Count == 1, "opening the game stops removal before the next operation");
var failedSteam = await BulkModRemoval.RunAsync([found.Single(m => m.Source == ModSource.Steam), ModFolder.Missing("gone")],
    _ => Task.FromResult(new ImportAttempt(false, "Access denied")), () => false);
Check(failedSteam.Failures.Single().Reason == "Access denied" && failedSteam.Removed.SequenceEqual(["gone"]), "partial failures retain the reason without falsely reporting Steam removal");
var outside = Folder(scratch, "UnrelatedFolder", "{}");
var invalid = new[] { new ModFolder("outside", ModSource.Local, outside, null), new ModFolder("root", ModSource.Local, mods, null), new ModFolder("data", ModSource.Local, data, null) };
var refused = await BulkModRemoval.RunAsync(invalid, Unsubscribe, () => false);
Check(refused.Removed.Count == 0 && refused.Kept.Count == 3 && Directory.Exists(outside) && Directory.Exists(data), "bulk action has no local deletion backend, even for unexpected local paths");
var protectedOnly = await BulkModRemoval.RunAsync([found.Single(m => m.Key == "123")],
    _ => throw new Exception("Local-only removal must never call Steam"), () => false);
Check(protectedOnly.Removed.Count == 0 && protectedOnly.Failures.Count == 0 && protectedOnly.Kept.Single().Key == "123", "local-only bulk action is a successful no-op with an explicit kept list");
var sameIdLocal = new ModFolder("456", ModSource.Download, download, null);
var sameId = await BulkModRemoval.RunAsync([sameIdLocal, found.Single(m => m.Source == ModSource.Steam)], Unsubscribe, () => false);
Check(sameId.Removed.SequenceEqual(["steam:456"]) && sameId.Kept.Single().Key == "456" && Directory.Exists(download), "a local copy stays protected when its matching Steam copy is removed");

var owned = new HashSet<ulong> { 123 };
Check(BulkModRemoval.CanRemove(found.Single(m => m.Key == "123"), owned), "recorded Flotilla downloads qualify for bulk removal");
Check(!BulkModRemoval.CanRemove(new ModFolder("Custom", ModSource.Local, local, new Manifest("Custom", "1", [], 123)), owned), "a manual local mod with a recorded Workshop ID stays protected");
Check(!BulkModRemoval.CanRemove(new ModFolder("999", ModSource.Download, local, null), owned), "a numeric folder without matching download records stays protected");
var ownedResult = await BulkModRemoval.RunAsync([found.Single(m => m.Key == "123"), found.Single(m => m.Key == "MyLocalPatch")],
    _ => throw new Exception("Local downloads must not unsubscribe Steam"), () => false, managedDownloads: owned, mods: mods,
    recycleDownload: path => Directory.Move(path, Path.Combine(recycle, Path.GetFileName(path))));
Check(ownedResult.Removed.SequenceEqual(["123"]) && ownedResult.Kept.Single().Key == "MyLocalPatch", "managed local downloads are removed while authored local mods remain in the kept list");
Check(!Directory.Exists(download) && Directory.Exists(Path.Combine(recycle, "123")) && Directory.Exists(local), "managed download uses the recycle backend without touching manual mods");
var invalidOwned = new ModFolder("123", ModSource.Download, outside, null);
var wrongPath = await BulkModRemoval.RunAsync([invalidOwned], Unsubscribe, () => false, managedDownloads: owned, mods: mods,
    recycleDownload: _ => throw new Exception("Invalid path reached deletion backend"));
Check(wrongPath.Removed.Count == 0 && wrongPath.Failures.Count == 1 && Directory.Exists(outside), "recorded ID cannot authorize deletion outside the expected local download folder");
var missingBackend = await BulkModRemoval.RunAsync([found.Single(m => m.Key == "123")], Unsubscribe, () => false, managedDownloads: owned);
Check(missingBackend.Removed.Count == 0 && missingBackend.Failures.Count == 1, "recorded downloads cannot be reported removed without a removal backend");
var recordsRoot = Directory.CreateDirectory(Path.Combine(scratch, "SteamCmdRecords")).FullName;
Directory.CreateDirectory(Path.Combine(recordsRoot, "steamapps", "workshop"));
File.WriteAllText(Path.Combine(recordsRoot, "steamapps", "workshop", "appworkshop_494840.acf"),
    "\"WorkshopItemsInstalled\" { \"123\" { \"manifest\" \"567\" } } \"WorkshopItemDetails\" { \"999\" { \"manifest\" \"888\" } }");
File.WriteAllText(Path.Combine(recordsRoot, "versions.txt"), "456 789\n");
var records = new SteamCmd(recordsRoot).InstalledManifests();
Check(records.GetValueOrDefault(123UL) == 567 && records.GetValueOrDefault(456UL) == 789, "SteamCMD installation records include downloaded and pinned versions");
Check(!records.ContainsKey(999), "catalogue detail entries are not mistaken for completed download records");
Check(new SteamCmd(Path.Combine(scratch, "NoRecords")).InstalledManifests().Count == 0, "absent installation records do not invent managed ownership");

var attempts = 0;
var delays = 0;
Check(await SubscriptionRetry.RunAsync(() => true, () => { attempts++; return Task.FromResult(false); }, () => Task.CompletedTask)
    && attempts == 0, "already subscribed items bypass a redundant subscription request");
Check(await SubscriptionRetry.RunAsync(() => false, () => Task.FromResult(++attempts == 3), () => { delays++; return Task.CompletedTask; })
    && attempts == 3 && delays == 2, "temporary subscription refusals are retried a bounded number of times");
attempts = 0;
Check(!await SubscriptionRetry.RunAsync(() => false, () => { attempts++; return Task.FromResult(false); }, () => Task.CompletedTask)
    && attempts == 3, "persistent unavailable items remain unresolved after bounded retries");
attempts = 0;
Check(await SubscriptionRetry.RunAsync(() => attempts == 1, () => { attempts++; throw new TimeoutException(); }, () => Task.CompletedTask),
    "a subscription that completes despite a response timeout is recognized");
foreach (var enabled in new[] { false, true })
{
    Check(InstalledFilters.Matches(enabled, ModSource.Local, InstalledStatusFilter.All, InstalledSourceFilter.All), "All includes " + (enabled ? "enabled" : "disabled") + " local mods");
    Check(InstalledFilters.Matches(enabled, ModSource.Steam, InstalledStatusFilter.On, InstalledSourceFilter.Workshop) == enabled, "On + Workshop respects the saved enabled state");
    Check(InstalledFilters.Matches(enabled, ModSource.Download, InstalledStatusFilter.Off, InstalledSourceFilter.Local) == !enabled, "Off + Local includes only disabled local downloads");
}
Check(!InstalledFilters.Matches(false, ModSource.Steam, InstalledStatusFilter.Off, InstalledSourceFilter.Local), "Off + Local excludes Workshop subscriptions");
Check(!InstalledFilters.Matches(false, ModSource.Local, InstalledStatusFilter.Off, InstalledSourceFilter.Workshop), "Off + Workshop excludes local mods");
Check(InstalledFilters.Matches(false, ModSource.Missing, InstalledStatusFilter.Off, InstalledSourceFilter.Missing), "Missing source can be combined with Off");
Check(!InstalledFilters.Matches(true, ModSource.Steam, InstalledStatusFilter.All, InstalledSourceFilter.Missing), "Missing source excludes installed subscriptions");

Exception? windowFailure = null;
Check(InstalledFilters.Matches(false, ModSource.Local, InstalledStatusFilter.On, InstalledSourceFilter.Workshop, "depth", "True Depth Gauge", "local-depth"), "search finds disabled local mods despite On + Workshop filters");
Check(InstalledFilters.Matches(true, ModSource.Steam, InstalledStatusFilter.Off, InstalledSourceFilter.Local, "DEPTH", "True Depth Gauge", "steam:123"), "search finds enabled Workshop mods despite Off + Local filters");
Check(InstalledFilters.Matches(false, ModSource.Missing, InstalledStatusFilter.On, InstalledSourceFilter.Workshop, "steam:42", "Missing mod", "steam:42"), "ID search also bypasses source and status filters for missing entries");
Check(!InstalledFilters.Matches(true, ModSource.Steam, InstalledStatusFilter.All, InstalledSourceFilter.All, "depth", "Radio", "steam:123"), "search returns only matches even when filters allow everything");
Check(!InstalledFilters.Matches(false, ModSource.Local, InstalledStatusFilter.On, InstalledSourceFilter.Workshop, "", "True Depth Gauge", "local-depth"), "clearing search restores the selected filters");
Check(!InstalledFilters.Matches(false, ModSource.Local, InstalledStatusFilter.On, InstalledSourceFilter.Workshop, "   ", "True Depth Gauge", "local-depth"), "whitespace search does not accidentally override filters");
Check(InstalledFilters.Matches(true, ModSource.Steam, InstalledStatusFilter.Off, InstalledSourceFilter.Local, " depth ", "True Depth Gauge", "steam:123"), "search ignores surrounding whitespace");
var uiChecks = new Thread(() =>
{
    try
    {
        var retained = Enumerable.Range(1, 80).Select(i => new ModFolder("Local" + i, ModSource.Local,
            Path.Combine(mods, "Local" + i), new Manifest("Custom patch " + i, "1", [], 0))).ToList();
        var opened = 0;
        var window = new BulkRemovalWindow("Confirmation fixture", retained, true, () => opened++);
        var grid = (Grid)window.Content;
        var scroll = grid.Children.OfType<ScrollViewer>().Single();
        var text = ((StackPanel)scroll.Content).Children.OfType<TextBlock>().Select(t => t.Text).ToList();
        var buttons = grid.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().ToList();
        Check(retained.All(m => text.Contains("• " + m.Manifest!.Name) && text.Contains(m.Path!)), "confirmation lists all 80 protected local names and paths without truncation");
        Check(scroll.VerticalScrollBarVisibility == ScrollBarVisibility.Auto, "long kept-mod lists are scrollable");
        Check(buttons.Single(b => b.IsDefault).IsCancel && buttons.Count(b => b.IsDefault) == 1, "confirmation defaults to cancelling, never deletion");
        Check(buttons.Single(b => b.Content.ToString() == "Delete managed mods").IsDefault == false, "confirmation action explicitly limits deletion to managed mods");
        var open = buttons.Single(b => b.Content.ToString() == "Open local mods folder");
        open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(opened == 1 && window.DialogResult is null, "opening the folder from confirmation does not close or confirm deletion");
        Check(!open.IsDefault && !open.IsCancel, "folder shortcut never replaces the default Cancel action");
        window.Close();
        var resultWindow = new BulkRemovalWindow("Result fixture", retained, false, () => opened++);
        var resultGrid = (Grid)resultWindow.Content;
        var resultButtons = resultGrid.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().ToList();
        Check(resultButtons.All(b => b.IsCancel || b.Content.ToString() == "Open local mods folder"), "result dialog offers no destructive follow-up action");
        resultButtons.Single(b => b.Content.ToString() == "Open local mods folder").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(opened == 2 && resultWindow.DialogResult is null, "folder shortcut also works from the report while leaving it open");
        resultWindow.Close();
        var failureWindow = new BulkRemovalWindow("Failure fixture", [], false, () => throw new IOException("Folder unavailable"));
        var failureGrid = (Grid)failureWindow.Content;
        failureGrid.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().Single(b => b.Content.ToString() == "Open local mods folder").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(((StackPanel)failureGrid.Children.OfType<ScrollViewer>().Single().Content).Children.OfType<TextBlock>().Any(t => t.Text.Contains("Folder unavailable")), "folder-opening failures are explained in the existing report dialog");
        failureWindow.Close();
    }
    catch (Exception e) { windowFailure = e; }
});
uiChecks.SetApartmentState(ApartmentState.STA);
uiChecks.Start(); uiChecks.Join();
if (windowFailure is not null) throw windowFailure;
Console.WriteLine($"{passed} bulk-removal, data-folder, retry, filter and confirmation assertions passed. Temporary fixtures and simulated Steam only; no live files or subscriptions changed.");
