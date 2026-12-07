using System.IO;
using System.Text.Json;
using Flotilla.Mods;
using Flotilla.Steam;
using Microsoft.VisualBasic.FileIO;

namespace Flotilla;

public sealed partial class Library
{
    public HashSet<ulong> ManagedDownloadIds()
    {
        var regular = new SteamCmd(Path.Combine(Path.GetDirectoryName(Paths.RegularProfiles)!, "steamcmd"));
        return steam.InstalledManifests().Concat(regular.InstalledManifests())
            .Where(item => item.Key > 0 && item.Value > 0).Select(item => item.Key).ToHashSet();
    }

    public void DisableAllMods()
    {
        if (Busy) { Status.Warn("Wait for the current mod operation to finish."); return; }
        if (GameIsRunning()) { Status.Warn("Close UBOAT and its launcher before disabling mods."); return; }
        foreach (var mod in Installed) mod.Enabled = false;
        if (Save("Disabled all mods")) Status.Say("Disabled all mods. Files and saved profiles were kept.");
    }

    public void HideAllMods()
    {
        if (Busy) { Status.Warn("Wait for the current mod operation to finish."); return; }
        if (GameIsRunning()) { Status.Warn("Close UBOAT and its launcher before hiding mods."); return; }
        var targets = Installed.Where(m => m.CanHide).ToList();
        if (targets.Count == 0) { Status.Say("There are no installed mods that can be hidden."); return; }
        var skipped = Installed.Count - targets.Count;
        foreach (var mod in targets) mod.IsHidden = true;
        if (Save("Hid all installed mods"))
            Status.Say("Hid all available mods without deleting files or unsubscribing. Local folders were parked outside Mods; Off or On restores them. Steam may need restarting; Play UBOAT handles the refresh."
                + (skipped > 0 ? $" Skipped {skipped} missing or invalid entries." : ""));
    }

    public void TurnOnAllMods()
    {
        if (Busy) { Status.Warn("Wait for the current mod operation to finish."); return; }
        if (GameIsRunning()) { Status.Warn("Close UBOAT and its launcher before enabling mods."); return; }
        var targets = Installed.Where(m => m.CanHide).ToList();
        if (targets.Count == 0) { Status.Say("There are no installed mods that can be turned on."); return; }
        foreach (var mod in targets) mod.Enabled = true;
        if (Save("Turned on all installed mods"))
            Status.Say("Turned on all available mods and made them visible. Missing or invalid entries were left unchanged. Steam may need restarting; Play UBOAT handles the refresh.");
    }

    public async Task<string?> DeleteAllModsAsync(IReadOnlyList<ModFolder> confirmed, IReadOnlySet<ulong> managedDownloads)
    {
        if (Busy) return "Wait for the current mod operation to finish.";
        if (GameIsRunning()) return "Close UBOAT and its launcher before deleting mods.";
        // Reject a stale confirmation if the library changed while the dialog was open.
        var current = Installed.Select(m => m.Folder).ToList();
        if (!confirmed.SequenceEqual(current)) return "The installed list changed. Review Delete all mods again.";
        if (confirmed.Count == 0) return "There are no mods to delete.";
        // Use the exact ownership snapshot from the confirmation, and require its
        // supporting record still to exist before any recorded download is removed.
        var receipts = ManagedDownloadIds();
        if (confirmed.Any(m => m.Source == ModSource.Download && managedDownloads.Contains(m.WorkshopId ?? 0) && !receipts.Contains(m.WorkshopId ?? 0)))
            return "Download records changed. Nothing was deleted; review the confirmation again.";
        if (!confirmed.Any(m => BulkModRemoval.CanRemove(m, managedDownloads))) return "Only protected local mods remain. Nothing was changed.";
        var backup = Path.Combine(Paths.AppData, "bulk removal backups", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(backup);
            foreach (var path in new[] { Paths.ModList, profilesFile, Path.Combine(Paths.AppData, "order.txt") })
                if (File.Exists(path)) File.Copy(path, Path.Combine(backup, Path.GetFileName(path)));
            File.WriteAllText(Path.Combine(backup, "inventory.json"), JsonSerializer.Serialize(confirmed, new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(Path.Combine(backup, "managed-download-ids.json"), JsonSerializer.Serialize(managedDownloads));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { return "Nothing was deleted: couldn't back up the current lists. " + e.Message; }

        foreach (var mod in Installed.Where(m => BulkModRemoval.CanRemove(m.Folder, managedDownloads)))
        { mod.Enabled = false; mod.IsHidden = false; }
        if (!Save("Disabled removable Workshop mods before bulk removal")) return "Nothing was deleted: couldn't save the updated setup.";
        var actualTargets = confirmed.Select(m => Installed.FirstOrDefault(current => current.Key.Equals(m.Key, StringComparison.OrdinalIgnoreCase))?.Folder ?? m).ToList();
        Importing = true;
        RemovalResult result;
        try
        {
            result = await BulkModRemoval.RunAsync(actualTargets, SteamDirectImport.UnsubscribeAsync,
                GameIsRunning, (done, total) => Status.Work("Deleting all mods", $"Removing {done} of {total}", (double)done / total),
                managedDownloads, Paths.Mods,
                path => FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException));
            // Record failures before updating the UI so a partial result is reviewable.
            File.WriteAllText(Path.Combine(backup, "result.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e)
        {
            Reload();
            return "Removal stopped: " + e.Message + " Some mods may already have been removed. Lists were backed up in: " + backup;
        }
        finally { Importing = false; Status.Idle(); }

        Reload();
        var removed = result.Removed.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var mod in Installed.Where(m => removed.Contains(m.Key)).ToList()) Installed.Remove(mod);
        var saved = Save("Removed all confirmed mods that could be removed");
        SyncTiles();
        var message = $"Removed {result.Removed.Count} of {confirmed.Count - result.Kept.Count} removable entries. Kept all {result.Kept.Count} local mods. " +
            "Protected local mod files and their enabled/disabled states were kept. Recorded Flotilla downloads were sent to the Recycle Bin. Steam manages removal of unsubscribed Workshop files. " +
            "Settings/data-only folders, saved profiles and update backups were kept. " +
            "A saved profile does not back up mod files. List backup and removal report: " + backup;
        if (!saved) message += " The final mod-list save failed; check the active setup before launching UBOAT.";
        if (result.Failures.Count > 0)
            message += "\n\nCould not remove:\n" + string.Join("\n", result.Failures.Take(12).Select(f => f.Key + ": " + f.Reason)) +
                (result.Failures.Count > 12 ? "\nSee result.json for the remaining failures." : "");
        Status.Say($"Bulk removal: {result.Removed.Count} removed; {result.Failures.Count} failed; {result.Kept.Count} local mods kept.");
        return message;
    }
}
