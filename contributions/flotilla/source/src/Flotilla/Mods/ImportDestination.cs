using System.IO;

namespace Flotilla.Mods;

public enum ImportRoute { ExistingSteam, Subscribe, ExistingLocal, DownloadLatest, DownloadPinned }

public static class ImportDestination
{
    public static ImportRoute Select(PackEntry entry, bool preferSubscriptions,
        IEnumerable<string> installed, IReadOnlyDictionary<ulong, ulong> downloaded, ulong latestManifest)
    {
        if (entry.WorkshopId is not > 0) throw new ArgumentException("A positive Workshop ID is required.", nameof(entry));
        var id = entry.WorkshopId.Value;
        var keys = installed.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (keys.Contains(ModFolder.SteamPrefix + id)) return ImportRoute.ExistingSteam;
        // Existing local downloads must not override an explicit choice to subscribe.
        if (preferSubscriptions) return ImportRoute.Subscribe;
        var target = entry.Manifest != 0 ? entry.Manifest : latestManifest;
        if (keys.Contains(id.ToString()) && (entry.Manifest == 0 || downloaded.GetValueOrDefault(id) == target))
            return ImportRoute.ExistingLocal;
        return entry.Manifest == 0 || entry.Manifest == latestManifest ? ImportRoute.DownloadLatest : ImportRoute.DownloadPinned;
    }

    // The selected backend is authoritative: failures never change destination.
    public static Task<ImportAttempt> ExecuteAsync(ImportRoute route,
        Func<Task<ImportAttempt>> subscribe, Func<Task<ImportAttempt>> download) => route switch
    {
        ImportRoute.Subscribe => subscribe(),
        ImportRoute.DownloadLatest or ImportRoute.DownloadPinned => download(),
        _ => Task.FromResult(new ImportAttempt(true))
    };
}

public static class WorkshopLocations
{
    // Prefer the library with UBOAT's appmanifest, but retain every existing
    // Workshop folder so stale directories cannot mask another drive.
    public static List<string> Find(IEnumerable<string> libraries) => libraries
        .Select(p => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p))).Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderByDescending(p => File.Exists(Path.Combine(p, "steamapps", "appmanifest_494840.acf")))
        .Select(p => Path.Combine(p, "steamapps", "workshop", "content", "494840"))
        .Where(Directory.Exists).ToList();
}

public sealed record RepairTarget(string Key, string Name, ulong? WorkshopId, bool ManagedLocalDownload);
public sealed record RepairFailure(int Position, RepairTarget Target, string Reason);
public sealed record WorkshopRepairResult(bool Success, IReadOnlyList<string> ActiveKeys,
    IReadOnlyList<RepairFailure> Failures, int Converted);

public static class WorkshopRepair
{
    // Installation may succeed incrementally, but the active setup is replaced
    // only when every target has a verified Steam Workshop copy. This class
    // never writes configuration, deletes files or changes subscriptions itself.
    public static async Task<WorkshopRepairResult> PrepareAsync(IReadOnlyList<RepairTarget> active,
        Func<ulong, Task<ImportAttempt>> subscribe, Func<IEnumerable<string>> installed)
    {
        var wantedKeys = active.Select(t => t.Key).ToList();
        var failures = new List<RepairFailure>();
        var converted = 0;
        for (var i = 0; i < active.Count; i++)
        {
            var target = active[i];
            if (!target.ManagedLocalDownload || target.WorkshopId is not > 0) continue;
            var steamKey = ModFolder.SteamPrefix + target.WorkshopId.Value;
            if (!installed().Contains(steamKey, StringComparer.OrdinalIgnoreCase))
            {
                ImportAttempt attempt;
                try { attempt = await subscribe(target.WorkshopId.Value); }
                catch (Exception e) { attempt = new(false, "Steam repair failed: " + e.Message); }
                if (!attempt.Success)
                {
                    failures.Add(new(i + 1, target, attempt.Reason ?? "Steam did not install this mod."));
                    continue;
                }
            }
            if (!installed().Contains(steamKey, StringComparer.OrdinalIgnoreCase))
            {
                failures.Add(new(i + 1, target, "Steam has not made the downloaded Workshop files available yet."));
                continue;
            }
            wantedKeys[i] = steamKey;
            converted++;
        }
        return failures.Count == 0
            ? new(true, wantedKeys, failures, converted)
            : new(false, active.Select(t => t.Key).ToList(), failures, 0);
    }
}
