using System.IO;

namespace Flotilla.Mods;

public sealed record RemovalFailure(string Key, string Reason);
public sealed record RemovalResult(IReadOnlyList<string> Removed, IReadOnlyList<RemovalFailure> Failures,
    IReadOnlyList<ModFolder> Kept);

public static class BulkModRemoval
{
    // Operates only on the explicit snapshot shown at confirmation; never rescans
    // or deletes the parent Mods directory (which also contains user data).
    public static bool CanRemove(ModFolder mod, IReadOnlySet<ulong>? managedDownloads = null) =>
        mod.Source is ModSource.Steam or ModSource.Missing
        || mod.Source == ModSource.Download && mod.WorkshopId is > 0 && managedDownloads?.Contains(mod.WorkshopId.Value) == true;

    public static async Task<RemovalResult> RunAsync(IReadOnlyList<ModFolder> targets,
        Func<ulong, Task<ImportAttempt>> unsubscribe,
        Func<bool> mustStop, Action<int, int>? progress = null,
        IReadOnlySet<ulong>? managedDownloads = null, string? mods = null, Action<string>? recycleDownload = null)
    {
        var removed = new List<string>();
        var failed = new List<RemovalFailure>();
        var kept = targets.Where(m => !CanRemove(m, managedDownloads)).ToList();
        var removable = targets.Where(m => CanRemove(m, managedDownloads)).ToList();
        for (var i = 0; i < removable.Count; i++)
        {
            var mod = removable[i];
            if (mustStop())
            {
                failed.AddRange(removable.Skip(i).Select(m => new RemovalFailure(m.Key, "Stopped because UBOAT or its launcher opened.")));
                break;
            }
            progress?.Invoke(i + 1, removable.Count);
            try
            {
                if (mod.Source == ModSource.Steam)
                {
                    if (mod.WorkshopId is not > 0) throw new IOException("Invalid Steam Workshop ID.");
                    var attempt = await unsubscribe(mod.WorkshopId.Value);
                    if (!attempt.Success) throw new IOException(attempt.Reason ?? "Steam refused to unsubscribe.");
                }
                else if (mod.Source == ModSource.Download)
                {
                    if (mods is null || recycleDownload is null) throw new IOException("The managed-download removal backend is unavailable.");
                    ValidateDownload(mod, mods);
                    recycleDownload(mod.Path!);
                }
                removed.Add(mod.Key);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException or InvalidOperationException)
            { failed.Add(new(mod.Key, e.Message)); }
        }
        return new(removed, failed, kept);
    }

    static void ValidateDownload(ModFolder mod, string mods)
    {
        if (mod.Path is null) throw new IOException("The managed download has no local folder.");
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(mods));
        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(mod.Path));
        if (!string.Equals(Path.GetDirectoryName(target), root, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetFileName(target), mod.Key, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Refused to remove a managed download outside its expected Mods folder.");
        if (!File.Exists(Path.Combine(target, "Manifest.json")))
            throw new IOException("No Manifest.json was found; this folder was kept.");
        for (var parent = new DirectoryInfo(target); parent is not null; parent = parent.Parent)
            if ((parent.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked folders are kept for manual removal.");
        var pending = new Stack<string>();
        pending.Push(target);
        while (pending.TryPop(out var directory))
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                var attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("This download contains linked files or folders and was kept for manual removal.");
                if ((attributes & FileAttributes.Directory) != 0) pending.Push(entry);
            }
    }
}
