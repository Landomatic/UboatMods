using System.IO;
using System.Text.Json;
using Flotilla.Mods;
using Flotilla.Steam;
using Flotilla.UI;

var passed = 0;
void Check(bool condition, string name) { if (!condition) throw new Exception(name); passed++; Console.WriteLine("ok " + name); }
string Vdf() => "\"494840\"\n{\n\t\"0\"\n\t{\n\t\t\"publishedfileid\" \"1\"\n\t\t\"disabled_locally\" \"0\"\n\t\t\"time_subscribed\" \"12\"\n\t}\n\t\"1\"\n\t{\n\t\t\"publishedfileid\" \"2\"\n\t\t\"disabled_locally\" \"1\"\n\t}\n\t\"2\"\n\t{\n\t\t\"publishedfileid\" \"3\"\n\t\t\"disabled_locally\" \"1\"\n\t}\n}\n";
var root = Path.Combine(Path.GetTempPath(), "FlotillaVisibilityFixtures-" + Guid.NewGuid().ToString("N"));
var mods = Directory.CreateDirectory(Path.Combine(root, "Game", "Mods")).FullName;
var appData = Directory.CreateDirectory(Path.Combine(root, "AppData")).FullName;
var vdfPath = Path.Combine(root, "subscriptions.vdf");
File.WriteAllText(vdfPath, Vdf());
var visibility = new LauncherVisibility(mods, appData);
var steam = new ModFolder("steam:1", ModSource.Steam, Path.Combine(root, "Workshop", "1"), null);
var model = new InstalledMod(steam) { Enabled = true };
Check(ModActivationRules.FromSaved(true, true, ModSource.Steam) == ModActivation.On, "existing enabled Steam entries are preserved when legacy visibility data disagrees");
Check(ModActivationRules.FromSaved(false, true, ModSource.Steam) == ModActivation.Hidden, "already hidden disabled Steam entries retain their current launcher state");
Check(ModActivationRules.FromSaved(false, false, ModSource.Local) == ModActivation.Off, "ordinary disabled local mods default to the middle position");
Check(ModActivationRules.FromSaved(true, true, ModSource.Local) == ModActivation.Hidden, "parked local files are not falsely shown as loadable before restoration");
Check(ModActivationRules.FromSaved(false, true, ModSource.Missing) == ModActivation.Off, "a missing entry cannot claim hidden-file operations succeeded");
Check(visibility.HiddenKeys([vdfPath]).Contains("steam:2"), "legacy launcher-hidden entries can be recognized without inventing new visibility metadata");
Check(model.Activation == ModActivation.On && model.ActivationToolTip == "Load this mod when UBOAT starts", "existing enabled mods retain On and its tooltip");
model.Enabled = false;
Check(model.IsOff && model.ActivationToolTip == "Disable this Mod", "middle Off gets its own tooltip");
model.IsHidden = true;
Check(!model.Enabled && !model.IsOff && model.ActivationToolTip == "Disable and Hide this Mod from the Launcher", "Hidden is disabled with a distinct tooltip");
model.Enabled = true;
Check(!model.IsHidden && model.Activation == ModActivation.On, "enabling a profile/import member clears its hidden state");
model.IsHidden = true; model.Enabled = false;
Check(model.IsHidden, "disabling all does not unhide a hidden mod");
Check(!new InstalledMod(ModFolder.Missing("gone")).CanHide, "missing files cannot claim successful hiding");
Check(!new InstalledMod(new ModFolder("steam:0", ModSource.Steam, null, null)).CanHide, "invalid Steam IDs cannot claim successful hiding or loading");
Check(InstalledFilters.Matches(false, ModSource.Steam, InstalledStatusFilter.Hidden, InstalledSourceFilter.Workshop, hidden: true), "Hidden combines with Workshop source");
Check(!InstalledFilters.Matches(false, ModSource.Steam, InstalledStatusFilter.Off, InstalledSourceFilter.All, hidden: true), "Off selects middle-state mods rather than Hidden");
Check(!InstalledFilters.Matches(false, ModSource.Local, InstalledStatusFilter.Hidden, InstalledSourceFilter.All), "Hidden excludes ordinary Off entries");
Check(InstalledFilters.Matches(false, ModSource.Local, InstalledStatusFilter.On, InstalledSourceFilter.Workshop, "patch", "Patch", "local", true), "search still overrides Hidden, status and source filters");
var visible = SteamOrder.ArrangeVisibility(Vdf(), [(1, false), (2, false)], false);
var states = SteamOrder.HiddenStates(visible);
Check(!states[1] && !states[2] && states[3], "Off and On stay launcher-visible; unknown subscriptions keep their visibility");
Check(visible.IndexOf("\"1\"", visible.IndexOf("publishedfileid")) < visible.IndexOf("\"2\"", visible.IndexOf("publishedfileid")), "visibility changes need not reorder Steam subscriptions");
Check(visible.Contains("\"time_subscribed\" \"12\""), "Steam timestamps and other metadata are retained");
using (var change = visibility.Begin([new(steam, ModActivation.Hidden)], [vdfPath], false))
{ change.Apply(); change.Commit(); Check(change.SteamChanged, "explicit Hidden updates Steam even when order synchronization is off"); }
Check(SteamOrder.HiddenStates(File.ReadAllText(vdfPath))[1] && visibility.HiddenKeys([vdfPath]).Contains("steam:1"), "Steam Hidden persists and is verified against its actual VDF flag");
var external = File.ReadAllText(vdfPath);
File.WriteAllText(vdfPath, SteamOrder.ArrangeVisibility(external, [(1, false)], false));
Check(!visibility.HiddenKeys([vdfPath]).Contains("steam:1"), "a metadata-only hidden intent cannot falsely claim Steam actually hid it");
using (var change = visibility.Begin([new(steam, ModActivation.Off)], [vdfPath], false)) { change.Apply(); change.Commit(); }
Check(!visibility.HiddenKeys([vdfPath]).Contains("steam:1") && !SteamOrder.HiddenStates(File.ReadAllText(vdfPath))[1], "Off restores launcher visibility without enabling the mod");
try { using var bad = visibility.Begin([new(new("steam:99", ModSource.Steam, null, null), ModActivation.Hidden)], [vdfPath], false); Check(false, "unknown Steam item accepted"); }
catch (IOException) { Check(true, "unknown Steam subscriptions are refused instead of falsely marked hidden"); }

var localPath = Directory.CreateDirectory(Path.Combine(mods, "MyPatch")).FullName;
File.WriteAllText(Path.Combine(localPath, "Manifest.json"), "{\"name\":\"My patch\"}");
File.WriteAllText(Path.Combine(localPath, "Settings.txt"), "my settings");
var local = new ModFolder("MyPatch", ModSource.Local, localPath, Manifest.Read(localPath));
using (var change = visibility.Begin([new(local, ModActivation.Hidden), new(steam, ModActivation.Off)], [vdfPath], false)) { change.Apply(); change.Commit(); }
var parked = visibility.ParkedFolders().Single();
Check(!Directory.Exists(localPath) && Directory.Exists(parked.Path), "local Hidden moves the mod outside the launcher's Mods scan");
Check(File.ReadAllText(Path.Combine(parked.Path!, "Settings.txt")) == "my settings", "hiding preserves local mod files and settings");
Check(parked.Source == ModSource.Local && parked.Key == local.Key, "hidden files retain their source and stable identity in Flotilla");
Check(new LauncherVisibility(mods, appData).HiddenKeys([vdfPath]).Contains(local.Key), "local Hidden survives app restart");
using (var change = visibility.Begin([new(parked, ModActivation.Off), new(steam, ModActivation.Off)], [vdfPath], false)) { change.Apply(); change.Commit(); }
Check(Directory.Exists(localPath) && !visibility.ParkedFolders().Any() && !visibility.HiddenKeys([vdfPath]).Contains(local.Key), "Off restores a local mod to the same folder without enabling it");
using (var change = visibility.Begin([new(local, ModActivation.Hidden)], [vdfPath], false)) { change.Apply(); change.Commit(); }
parked = visibility.ParkedFolders().Single();
Directory.CreateDirectory(localPath); File.WriteAllText(Path.Combine(localPath, "Unrelated.txt"), "keep me");
try { using var blocked = visibility.Begin([new(parked, ModActivation.On)], [vdfPath], false); Check(false, "collision accepted"); }
catch (IOException) { Check(File.ReadAllText(Path.Combine(localPath, "Unrelated.txt")) == "keep me" && Directory.Exists(parked.Path), "restoration never overwrites a newly occupied original path"); }
var conflictStore = File.ReadAllText(visibility.RecordFile);
Directory.Move(localPath, Path.Combine(root, "ConflictKept"));
using (var change = visibility.Begin([new(parked, ModActivation.On)], [vdfPath], false)) { change.Apply(); change.Commit(); }
Check(Directory.Exists(localPath), "On can restore a hidden local mod after its path conflict is resolved");

var modList = Path.Combine(root, "Game", "modlist.txt"); File.WriteAllText(modList, "MyPatch\nsteam:1");
var beforeList = File.ReadAllText(modList); var beforeRecord = File.ReadAllText(visibility.RecordFile); var beforeSteam = File.ReadAllText(vdfPath);
using (var change = visibility.Begin([new(local, ModActivation.Hidden), new(steam, ModActivation.Hidden)], [vdfPath], false, [modList]))
{ change.Apply(); File.WriteAllText(modList, "temporary failure state"); }
Check(Directory.Exists(localPath) && !visibility.ParkedFolders().Any(), "an uncommitted change moves parked files back");
Check(File.ReadAllText(modList) == beforeList && File.ReadAllText(visibility.RecordFile) == beforeRecord && File.ReadAllText(vdfPath) == beforeSteam, "failed saves restore modlist, visibility record and Steam data together");
var concurrent = visibility.Begin([new(local, ModActivation.Hidden), new(steam, ModActivation.Hidden)], [vdfPath], false);
File.WriteAllText(vdfPath, beforeSteam + "\n// Steam updated this file externally");
var externalSteam = File.ReadAllText(vdfPath);
try { using (concurrent) concurrent.Apply(); Check(false, "concurrent Steam change accepted"); }
catch (IOException) { Check(Directory.Exists(localPath) && File.ReadAllText(vdfPath) == externalSteam, "a concurrent Steam write is preserved while local moves are rolled back"); }
File.WriteAllText(vdfPath, beforeSteam);
var locked = visibility.Begin([new(local, ModActivation.Hidden), new(steam, ModActivation.Hidden)], [vdfPath], false);
using (var hold = new FileStream(vdfPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    try { using (locked) locked.Apply(); Check(false, "locked Steam file accepted"); }
    catch (IOException) { Check(Directory.Exists(localPath), "an unreadable Steam file cannot strand a moved local mod"); }
Check(File.ReadAllText(visibility.RecordFile) == beforeRecord, "failed visibility writes restore the previous local-state record");
Check(Directory.EnumerateFiles(Path.Combine(appData, "visibility backups"), "paths.json", SearchOption.AllDirectories).Any(), "visibility changes keep recovery snapshots before writing");
var race = visibility.Begin([new(local, ModActivation.Hidden)], [vdfPath], false);
var parkedTarget = Path.Combine(visibility.HoldingFolder, local.Key);
Directory.CreateDirectory(parkedTarget); File.WriteAllText(Path.Combine(parkedTarget, "Foreign.txt"), "new folder");
try { using (race) race.Apply(); Check(false, "new collision accepted"); }
catch (IOException) { Check(Directory.Exists(localPath) && File.ReadAllText(Path.Combine(parkedTarget, "Foreign.txt")) == "new folder", "a destination appearing after preparation is kept without overwriting files"); }
Directory.Move(parkedTarget, Path.Combine(root, "RaceFolderKept"));
var outside = new ModFolder("..", ModSource.Local, root, null);
try { using var bad = visibility.Begin([new(outside, ModActivation.Hidden)], [vdfPath], false); Check(false, "unsafe path accepted"); }
catch (IOException) { Check(true, "local hiding cannot target the Mods root or an outside path"); }
var secondLocalPath = Directory.CreateDirectory(Path.Combine(mods, "SecondPatch")).FullName;
File.WriteAllText(Path.Combine(secondLocalPath, "Manifest.json"), "{}");
var secondLocal = new ModFolder("SecondPatch", ModSource.Local, secondLocalPath, null);
var batch = new[] { local, secondLocal, steam };
using (var change = visibility.Begin(batch.Select(m => new VisibilitySelection(m, ModActivation.Hidden)).ToList(), [vdfPath], false))
{ change.Apply(); change.Commit(); }
Check(!Directory.Exists(localPath) && !Directory.Exists(secondLocalPath) && visibility.ParkedFolders().Count() == 2
    && SteamOrder.HiddenStates(File.ReadAllText(vdfPath))[1], "bulk Hidden parks multiple local mods and hides Steam entries in one save");
var restoreBatch = visibility.ParkedFolders().Append(steam).ToList();
using (var change = visibility.Begin(restoreBatch.Select(m => new VisibilitySelection(m, ModActivation.On)).ToList(), [vdfPath], false))
{ change.Apply(); change.Commit(); }
Check(Directory.Exists(localPath) && Directory.Exists(secondLocalPath) && !visibility.ParkedFolders().Any()
    && !SteamOrder.HiddenStates(File.ReadAllText(vdfPath))[1], "bulk On restores every parked folder and clears Steam hiding together");
var malformed = Path.Combine(appData, "launcher-visibility.json");
File.WriteAllText(malformed, "broken JSON");
try { visibility.ParkedFolders().ToList(); Check(false, "broken record accepted"); }
catch (IOException) { Check(Directory.Exists(localPath), "a broken visibility record cannot delete or relocate local files"); }
Console.WriteLine($"{passed} visibility assertions passed. Temporary fixture files only; no live game files or Steam subscriptions changed.");
