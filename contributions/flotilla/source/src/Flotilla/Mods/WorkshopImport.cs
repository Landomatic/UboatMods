namespace Flotilla.Mods;

public sealed record ImportAttempt(bool Success, string? Reason = null, string? Title = null);
public sealed record ImportResolution(string? Key, string? Reason, bool UsesSteamVersion = false);
public sealed record UnresolvedImport(int Position, PackEntry Entry, string Reason)
{
    public string WorkshopUrl => $"https://steamcommunity.com/sharedfiles/filedetails/?id={Entry.WorkshopId}";
}
public sealed record UnresolvedSetup(IReadOnlyList<PackEntry> Wanted, IReadOnlyList<UnresolvedImport> Missing);
public sealed record SteamItemCheck(bool HasDetails, uint AppId = 0, bool Banned = false, string? Title = null);

public static class SubscriptionRetry
{
    public static async Task<bool> RunAsync(Func<bool> subscribed, Func<Task<bool>> subscribe, Func<Task> delay)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (subscribed()) return true;
            try { if (await subscribe()) return true; }
            catch (TimeoutException) { }
            if (subscribed()) return true;
            if (attempt < 2) await delay();
        }
        return false;
    }
}

public static class DirectSubscription
{
    public static async Task<ImportAttempt> RunAsync(ulong id,
        Func<Task<SteamItemCheck>> lookup, Func<Task<bool>> subscribe, Func<Task<string?>> download)
    {
        if (id == 0) return new(false, "Invalid Workshop ID.");
        SteamItemCheck check;
        try { check = await lookup(); }
        catch (TimeoutException) { check = new(false); }
        if (check.HasDetails)
        {
            if (check.AppId != 494840) return new(false, "This Workshop item is for a different game.");
            if (check.Banned) return new(false, "Steam reports this Workshop item as banned.");
        }
        if (!await subscribe())
            return new(false, "Steam did not confirm the subscription after retrying. Open Workshop in Steam: if you can subscribe there, wait for the download and retry this setup. If the page is unavailable, this entry stays saved for later. This does not prove the mod was deleted.");
        var failure = await download();
        return failure is null ? new(true, Title: check.Title) : new(false, failure);
    }
}

// A metadata miss is not evidence of deletion. Only an explicit import calls
// the subscription delegate; previews and share-code generation never do.
public static class WorkshopImport
{
    public static async Task<ImportResolution> ResolveAsync(
        PackEntry entry, IEnumerable<string> installed, IReadOnlyDictionary<ulong, ulong> manifests,
        Func<ulong, Task<ImportAttempt>> subscribe, bool preferSubscriptions = false)
    {
        if (entry.WorkshopId is not > 0)
            return new(null, "The shared entry is not a valid Workshop ID.");

        var id = entry.WorkshopId.Value;
        var keys = installed.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (keys.Contains(ModFolder.SteamPrefix + id))
            return new(ModFolder.SteamPrefix + id, null, entry.Manifest != 0);
        if (!preferSubscriptions && keys.Contains(id.ToString()) && (entry.Manifest == 0 || manifests.GetValueOrDefault(id) == entry.Manifest))
            return new(id.ToString(), null);

        ImportAttempt attempt;
        try { attempt = await subscribe(id); }
        catch (Exception e) { return new(null, "Steam subscription failed: " + e.Message); }
        if (!attempt.Success)
            return new(null, attempt.Reason ?? "Steam could not install this item. Open its Workshop page or retry.");
        return new(ModFolder.SteamPrefix + id, null, entry.Manifest != 0);
    }

    // Keep the complete requested profile, including failed items in their
    // original positions. Do not add unrelated disabled library entries.
    public static List<string> ProfileKeys(IEnumerable<PackEntry> wanted, IEnumerable<string> installed)
    {
        var keys = installed.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return wanted.Select(e => e.WorkshopId is > 0 && keys.Contains(ModFolder.SteamPrefix + e.WorkshopId)
            ? ModFolder.SteamPrefix + e.WorkshopId : e.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
