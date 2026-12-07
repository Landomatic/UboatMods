using System.Text.Json;
using Flotilla.Mods;

var passed = 0;
void Check(bool value, string name)
{
    if (!value) throw new Exception(name);
    passed++;
    Console.WriteLine("ok " + name);
}
const ulong water = 3744423004;
var hidden = new PackEntry(water.ToString(), 0, "Water Quality Enhancement");
var subscribedCalls = 0;
Task<ImportAttempt> Subscribe(ulong id)
{
    Check(id == water, "passes the exact shared Workshop ID");
    subscribedCalls++;
    return Task.FromResult(new ImportAttempt(true));
}
var empty = new Dictionary<ulong, ulong>();
var result = await WorkshopImport.ResolveAsync(hidden, [], empty, Subscribe);
Check(result.Key == "steam:" + water, "metadata-free import resolves to the Steam subscription key");
Check(subscribedCalls == 1, "one explicit import invokes subscription once");
Check(result.Reason is null && !result.UsesSteamVersion, "latest request does not claim a pinned version changed");

result = await WorkshopImport.ResolveAsync(hidden, ["steam:" + water], empty, Subscribe);
Check(result.Key == "steam:" + water && subscribedCalls == 1, "already subscribed items require no lookup or new subscription");
result = await WorkshopImport.ResolveAsync(hidden, [water.ToString()], empty, Subscribe);
Check(result.Key == water.ToString() && subscribedCalls == 1, "installed anonymous download is usable despite unavailable metadata");
var pinned = hidden with { Manifest = 12345 };
result = await WorkshopImport.ResolveAsync(pinned, [water.ToString()], new Dictionary<ulong, ulong> { [water] = 12345 }, Subscribe);
Check(result.Key == water.ToString() && subscribedCalls == 1, "matching installed pinned version is retained");
result = await WorkshopImport.ResolveAsync(pinned, [], empty, Subscribe);
Check(result.UsesSteamVersion && result.Key == "steam:" + water, "direct subscription explicitly reports Steam-managed version for a pinned request");

result = await WorkshopImport.ResolveAsync(hidden, [], empty, _ => Task.FromResult(new ImportAttempt(false, "Access denied")));
Check(result.Key is null && result.Reason == "Access denied", "Steam refusal retains the actual failure reason");
Check(hidden.Name == "Water Quality Enhancement" && hidden.Key == water.ToString(), "failure does not rewrite the shared entry");
result = await WorkshopImport.ResolveAsync(hidden, [], empty, _ => throw new InvalidOperationException("offline"));
Check(result.Key is null && result.Reason!.Contains("offline"), "subscription exceptions are reported rather than dropped");
result = await WorkshopImport.ResolveAsync(new("0", 0, "Invalid"), [], empty, _ => throw new Exception("must not call Steam"));
Check(result.Key is null, "zero ID cannot trigger a subscription");
result = await WorkshopImport.ResolveAsync(new("Local Mod", 0, "Local"), [], empty, _ => throw new Exception("must not call Steam"));
Check(result.Key is null, "local names are not sent to Steam");

var wanted = new[] { new PackEntry("3806002226", 42, "Community Patch"), hidden, new PackEntry("MyLocalMod", 0, "My local mod") };
var installed = new[] { "steam:3806002226", "MyLocalMod", "steam:999", "DisabledLocalMod" };
var keys = WorkshopImport.ProfileKeys(wanted, installed);
Check(keys.SequenceEqual(["steam:3806002226", water.ToString(), "MyLocalMod"]), "mixed profile keeps unresolved mod in the original middle position");
Check(!keys.Contains("steam:999") && !keys.Contains("DisabledLocalMod"), "unrelated disabled library entries never join the imported profile");
var packed = ModPack.Read(ModPack.Write(wanted));
Check(packed.SequenceEqual(wanted), "share serialization retains order, ID, manifest and saved name without public metadata");
Check(!ModPack.Write(packed).Contains("999") && !ModPack.Write(packed).Contains("DisabledLocalMod"), "re-sharing the requested setup excludes the unrelated library");
var pending = new UnresolvedSetup(wanted, [new(2, hidden, "Steam did not accept the subscription")]);
var restored = JsonSerializer.Deserialize<UnresolvedSetup>(JsonSerializer.Serialize(pending))!;
Check(restored.Missing.Single().Position == 2, "pending record retains the saved load position across restart");
Check(restored.Wanted.SequenceEqual(wanted), "pending retry record retains the entire requested setup");
Check(restored.Missing.Single().WorkshopUrl.EndsWith("id=" + water), "open-Workshop action uses the original numeric ID");
var profile = new Profile("Shared test", keys, wanted);
var restoredProfile = JsonSerializer.Deserialize<Profile>(JsonSerializer.Serialize(profile))!;
Check(restoredProfile.RequestedSetup!.SequenceEqual(wanted), "saved shared profile retains unresolved names and pinned versions");
var oldProfile = JsonSerializer.Deserialize<Profile>("{\"Name\":\"Old profile\",\"Mods\":[\"steam:1\"]}")!;
Check(oldProfile.RequestedSetup is null && oldProfile.Mods.Single() == "steam:1", "existing profile files remain backward compatible");
var callsBeforeRetry = subscribedCalls;
result = await WorkshopImport.ResolveAsync(hidden, ["steam:" + water], empty, Subscribe);
Check(subscribedCalls == callsBeforeRetry && result.Key == "steam:" + water, "retry after Steam finished uses the installed subscription");

var subscriptionCalls = 0;
var downloadCalls = 0;
Task<bool> Accept() { subscriptionCalls++; return Task.FromResult(true); }
Task<string?> Download() { downloadCalls++; return Task.FromResult<string?>(null); }
var attempt = await DirectSubscription.RunAsync(water, () => Task.FromResult(new SteamItemCheck(false)), Accept, Download);
Check(attempt.Success && subscriptionCalls == 1 && downloadCalls == 1, "failed authenticated details lookup does not gate direct subscription/download");
attempt = await DirectSubscription.RunAsync(water, () => throw new TimeoutException(), Accept, Download);
Check(attempt.Success && subscriptionCalls == 2, "details timeout still permits the explicit subscription request");
attempt = await DirectSubscription.RunAsync(water, () => Task.FromResult(new SteamItemCheck(true, 494840, Title: "Verified title")), Accept, Download);
Check(attempt.Success && attempt.Title == "Verified title", "successful Steam details can supply a verified title");
var previousSubscriptions = subscriptionCalls;
var previousDownloads = downloadCalls;
attempt = await DirectSubscription.RunAsync(water, () => Task.FromResult(new SteamItemCheck(true, 123)), Accept, Download);
Check(!attempt.Success && subscriptionCalls == previousSubscriptions, "known different-game items are refused before subscribing");
attempt = await DirectSubscription.RunAsync(water, () => Task.FromResult(new SteamItemCheck(true, 494840, true)), Accept, Download);
Check(!attempt.Success && subscriptionCalls == previousSubscriptions, "known banned items are refused before subscribing");
attempt = await DirectSubscription.RunAsync(water, () => Task.FromResult(new SteamItemCheck(false)), () => Task.FromResult(false), Download);
Check(!attempt.Success && downloadCalls == previousDownloads, "Steam subscription refusal never starts a download");
attempt = await DirectSubscription.RunAsync(water, () => Task.FromResult(new SteamItemCheck(false)), Accept, () => Task.FromResult<string?>("Still downloading"));
Check(!attempt.Success && attempt.Reason == "Still downloading", "incomplete download is not reported as a successful install");
attempt = await DirectSubscription.RunAsync(0, () => throw new Exception("must not query"), Accept, Download);
Check(!attempt.Success, "invalid direct ID is rejected before any Steam request");
// Exercise the exact routing policy used by both file and share-code imports.
// Known/unavailable metadata and existing local copies must not override the setting.
foreach (var latest in new ulong[] { 0, 500 })
foreach (var pin in new ulong[] { 0, 500, 123 })
foreach (var localCopy in new[] { false, true })
{
    var entry = hidden with { Manifest = pin };
    var available = localCopy ? new[] { water.ToString() } : Array.Empty<string>();
    var localVersions = new Dictionary<ulong, ulong> { [water] = 500 };
    var route = ImportDestination.Select(entry, true, available, localVersions, latest);
    Check(route == ImportRoute.Subscribe, $"subscription mode stays with Steam (metadata {latest}, pinned {pin}, local {localCopy})");
    var subCalls = 0;
    var localCalls = 0;
    var routed = await ImportDestination.ExecuteAsync(route,
        () => { subCalls++; return Task.FromResult(new ImportAttempt(false, "Steam unavailable")); },
        () => { localCalls++; return Task.FromResult(new ImportAttempt(true)); });
    Check(!routed.Success && subCalls == 1 && localCalls == 0, "Steam refusal does not silently create an OS-drive local copy");
}
foreach (var mode in new[] { false, true })
{
    var route = ImportDestination.Select(pinned, mode, ["steam:" + water, water.ToString()], empty, 99);
    Check(route == ImportRoute.ExistingSteam, "existing Workshop subscription takes precedence over duplicate local copy");
}
Check(ImportDestination.Select(hidden, false, [], empty, 500) == ImportRoute.DownloadLatest, "local mode downloads current public items through SteamCMD");
Check(ImportDestination.Select(hidden, false, [], empty, 0) == ImportRoute.DownloadLatest, "local mode with missing metadata still downloads latest by ID without subscribing");
Check(ImportDestination.Select(pinned, false, [], empty, 500) == ImportRoute.DownloadPinned, "local mode honors a separate historical manifest");
Check(ImportDestination.Select(pinned, false, [], empty, 0) == ImportRoute.DownloadPinned, "unknown current manifest does not erase the requested historical manifest");
Check(ImportDestination.Select(hidden, false, [water.ToString()], empty, 500) == ImportRoute.ExistingLocal, "local mode retains an existing local copy");
Check(ImportDestination.Select(pinned, false, [water.ToString()], new Dictionary<ulong, ulong> { [water] = 12345 }, 500) == ImportRoute.ExistingLocal, "local mode retains the matching historical copy");
Check(ImportDestination.Select(pinned, false, [water.ToString()], new Dictionary<ulong, ulong> { [water] = 999 }, 500) == ImportRoute.DownloadPinned, "mismatched local historical copy is not mistaken for the requested version");
var anonymousCalls = 0;
var unwantedSubscriptions = 0;
foreach (var route in new[] { ImportRoute.DownloadLatest, ImportRoute.DownloadPinned })
{
    await ImportDestination.ExecuteAsync(route,
        () => { unwantedSubscriptions++; return Task.FromResult(new ImportAttempt(true)); },
        () => { anonymousCalls++; return Task.FromResult(new ImportAttempt(true)); });
}
Check(anonymousCalls == 2 && unwantedSubscriptions == 0, "local routes never subscribe through Steam");
var staleLocal = await WorkshopImport.ResolveAsync(hidden, [water.ToString()], empty, Subscribe, preferSubscriptions: true);
Check(staleLocal.Key == "steam:" + water, "subscription preference can select Workshop even with a local download already present");
var failedMigration = await WorkshopImport.ResolveAsync(hidden, [water.ToString()], empty,
    _ => Task.FromResult(new ImportAttempt(false, "Not signed in")), preferSubscriptions: true);
Check(failedMigration.Key is null && failedMigration.Reason == "Not signed in", "failed migration does not pretend the local copy satisfies subscription mode");

// Build fake Steam libraries entirely in a caller-owned scratch directory.
var scratch = Path.Combine(Path.GetTempPath(), "FlotillaImportRoutes-" + Guid.NewGuid().ToString("N"));
var osLibrary = Path.Combine(scratch, "C_Steam");
var gameLibrary = Path.Combine(scratch, "D_Steam");
var extraLibrary = Path.Combine(scratch, "E_Steam");
string Workshop(string library) => Path.Combine(library, "steamapps", "workshop", "content", "494840");
foreach (var library in new[] { osLibrary, gameLibrary, extraLibrary }) Directory.CreateDirectory(Workshop(library));
File.WriteAllText(Path.Combine(gameLibrary, "steamapps", "appmanifest_494840.acf"), "test fixture");
var locations = WorkshopLocations.Find([osLibrary, gameLibrary, extraLibrary, osLibrary + Path.DirectorySeparatorChar]);
Check(locations.Count == 3, "Steam library discovery deduplicates equivalent paths");
Check(locations[0] == Workshop(gameLibrary), "D-drive game library takes priority over a leftover C-drive Workshop directory");
Check(locations.Contains(Workshop(osLibrary)) && locations.Contains(Workshop(extraLibrary)), "all configured Workshop locations remain discoverable");
Directory.CreateDirectory(Path.Combine(Workshop(gameLibrary), water.ToString()));
File.WriteAllText(Path.Combine(Workshop(gameLibrary), water.ToString(), "Manifest.json"), "{\"name\":\"Water Quality Enhancement\"}");
var discovered = locations.SelectMany(folder => ModFolder.Scan("", folder)).ToList();
Check(discovered.Any(m => m.Key == "steam:" + water && m.Path!.StartsWith(gameLibrary)), "scan finds Workshop subscription in D library even when C folder exists");
Check(WorkshopLocations.Find([Path.Combine(scratch, "missing")]).Count == 0, "missing libraries do not become false install paths");
Check(keys.SequenceEqual(WorkshopImport.ProfileKeys(wanted, installed)), "destination routing does not change shared-profile membership or add disabled mods");

var activeRepair = new[]
{
    new RepairTarget(water.ToString(), "Water Quality Enhancement", water, true),
    new RepairTarget("PatchedLocalMod", "My patched local mod", 42, false),
    new RepairTarget("steam:3806002226", "Community Patch", 3806002226, false)
};
var availableRepair = new HashSet<string>(activeRepair.Select(t => t.Key));
var repairCalls = 0;
var repaired = await WorkshopRepair.PrepareAsync(activeRepair, id =>
{
    repairCalls++;
    availableRepair.Add("steam:" + id);
    return Task.FromResult(new ImportAttempt(true));
}, () => availableRepair);
Check(repaired.Success && repaired.Converted == 1 && repairCalls == 1, "repair subscribes the active managed-local Workshop download");
Check(repaired.ActiveKeys.SequenceEqual(["steam:" + water, "PatchedLocalMod", "steam:3806002226"]), "repair preserves active order and leaves authored/patched local mods alone");
Check(activeRepair[0].Key == water.ToString(), "repair preparation does not mutate the existing active setup");
Check(availableRepair.Contains(water.ToString()), "repair does not delete the old local files or their identity");
Check(!repaired.ActiveKeys.Contains("steam:999"), "repair cannot append unrelated disabled library entries");
repaired = await WorkshopRepair.PrepareAsync(activeRepair, _ => throw new Exception("must not subscribe twice"), () => availableRepair);
Check(repaired.Success && repaired.Converted == 1, "existing verified Workshop copy repairs selection without redownloading");
var unverified = await WorkshopRepair.PrepareAsync(activeRepair, _ => Task.FromResult(new ImportAttempt(true)), () => activeRepair.Select(t => t.Key));
Check(!unverified.Success && unverified.ActiveKeys.SequenceEqual(activeRepair.Select(t => t.Key)), "subscription response alone cannot replace the working setup without verified files");
Check(unverified.Failures.Single().Reason.Contains("files available"), "unverified download explains the actual incomplete step");
var refused = await WorkshopRepair.PrepareAsync(activeRepair, _ => Task.FromResult(new ImportAttempt(false, "Access denied")), () => activeRepair.Select(t => t.Key));
Check(!refused.Success && refused.Failures.Single().Reason == "Access denied", "repair retains the Steam refusal reason");
Check(refused.Converted == 0 && refused.ActiveKeys.SequenceEqual(activeRepair.Select(t => t.Key)), "failed repair keeps every previously active key");
var mixedRepair = new[] { activeRepair[0], new RepairTarget("123", "Second local mod", 123, true) };
var partialFiles = new HashSet<string>(mixedRepair.Select(t => t.Key));
var partialRepair = await WorkshopRepair.PrepareAsync(mixedRepair, id =>
{
    if (id == water) { partialFiles.Add("steam:" + id); return Task.FromResult(new ImportAttempt(true)); }
    return Task.FromResult(new ImportAttempt(false, "Steam paused"));
}, () => partialFiles);
Check(!partialRepair.Success && partialRepair.ActiveKeys.SequenceEqual(mixedRepair.Select(t => t.Key)), "partial success does not partially switch the active list");
Check(partialRepair.Failures.Single().Position == 2, "repair failure keeps its original load-order position");
var partialRetryCalls = new List<ulong>();
var retryRepair = await WorkshopRepair.PrepareAsync(mixedRepair, id =>
{
    partialRetryCalls.Add(id); partialFiles.Add("steam:" + id); return Task.FromResult(new ImportAttempt(true));
}, () => partialFiles);
Check(retryRepair.Success && partialRetryCalls.SequenceEqual(new ulong[] { 123 }), "repair retry reuses completed subscriptions and remedies only the remaining download");
Check(retryRepair.ActiveKeys.SequenceEqual(["steam:" + water, "steam:123"]), "successful retry produces the intended Workshop order");
var exceptionalRepair = await WorkshopRepair.PrepareAsync(activeRepair, _ => throw new IOException("Steam stopped"), () => activeRepair.Select(t => t.Key));
Check(!exceptionalRepair.Success && exceptionalRepair.ActiveKeys[0] == water.ToString(), "unexpected transport failure leaves the original setup intact");
var unchangedRepair = await WorkshopRepair.PrepareAsync([activeRepair[1], activeRepair[2]], _ => throw new Exception("must not call"), () => availableRepair);
Check(unchangedRepair.Success && unchangedRepair.Converted == 0, "repair skips genuine local mods and existing active Steam subscriptions");
Check(unchangedRepair.ActiveKeys.SequenceEqual(["PatchedLocalMod", "steam:3806002226"]), "no-op repair keeps the exact active setup");
Console.WriteLine($"{passed} import assertions passed. Steam was simulated; no subscriptions or live configuration changed.");
