using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Flotilla.Mods;
using Steamworks;
using Steamworks.Ugc;

namespace Flotilla;

// Steam is initialized only in a short-lived worker, never in the WPF process.
internal static class SteamDirectImport
{
    internal const string Worker = "--import-workshop-id";
    internal const string RemoveWorker = "--unsubscribe-workshop-id";

    internal static Task<ImportAttempt> SubscribeAsync(ulong id) => RunAsync(id, Worker);
    internal static Task<ImportAttempt> UnsubscribeAsync(ulong id) => RunAsync(id, RemoveWorker);

    static async Task<ImportAttempt> RunAsync(ulong id, string operation)
    {
        if (Environment.ProcessPath is not { } exe) return new(false, "Cannot locate the Steam import worker.");
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.ArgumentList.Add(operation);
        start.ArgumentList.Add(id.ToString(CultureInfo.InvariantCulture));
        using var process = Process.Start(start);
        if (process is null) return new(false, "Could not start the Steam import worker.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(7));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            return new(false, operation == RemoveWorker ? "Steam unsubscribe timed out. Check Steam before retrying." : "Steam import timed out. A subscription may finish downloading in Steam; retry to check.");
        }
        var text = await output;
        await error; // Drain both pipes even on failure; never publish arbitrary worker output.
        foreach (var line in text.Split('\n').Reverse())
        {
            if (!line.StartsWith("FLOTILLA_IMPORT ", StringComparison.Ordinal)) continue;
            try { return JsonSerializer.Deserialize<ImportAttempt>(line[16..]) ?? new(false, "Steam returned no result."); }
            catch (JsonException) { break; }
        }
        return new(false, "Steam import worker stopped without a result. Start Steam and try again.");
    }

    internal static async Task<int> WorkAsync(string[] args)
    {
        if (args.Length != 2 || !ulong.TryParse(args[1], out var id) || id == 0) return 2;
        ImportAttempt result;
        try
        {
            SteamClient.Init(494840, false);
            try
            {
                result = args[0] == RemoveWorker
                    ? await RemoveAsync(id)
                    : await InstallAsync(id);
            }
            finally { SteamClient.Shutdown(); }
        }
        catch (Exception e) when (e is DllNotFoundException or InvalidOperationException or TypeInitializationException)
        { result = new(false, "Start Steam, sign in and own UBOAT, then retry the import."); }
        catch (Exception e) { result = new(false, "Steam import failed: " + e.Message); }
        Console.WriteLine("FLOTILLA_IMPORT " + JsonSerializer.Serialize(result));
        return result.Success ? 0 : 1;
    }

    static async Task<ImportAttempt> RemoveAsync(ulong id)
    {
        var item = new Item(id);
        // Always ask Steam, even if its cached item-state flags have not loaded.
        return await Pump(item.Unsubscribe(), TimeSpan.FromSeconds(30))
            ? new(true) : new(false, "Steam did not confirm unsubscribing. Check Steam and retry.");
    }

    static async Task<ImportAttempt> InstallAsync(ulong id)
    {
        // Querying may work while the public Web API fails. Do not require it
        // to succeed before asking Steam to subscribe by the supplied ID.
        var item = new Item(id);
        return await DirectSubscription.RunAsync(id, async () =>
        {
            var details = await Pump(Item.GetAsync(id, 0), TimeSpan.FromSeconds(20));
            return details is { Result: Result.OK } known
                ? new SteamItemCheck(true, (uint)known.ConsumerApp, known.IsBanned, known.Title)
                : new SteamItemCheck(false);
        }, () => SubscriptionRetry.RunAsync(() => item.IsSubscribed,
            () => Pump(item.Subscribe(), TimeSpan.FromSeconds(30)), () => Task.Delay(1000)), async () =>
        {
        item.Download(true);
        var quietSince = DateTime.UtcNow;
        var lastBytes = -1L;
        while (!item.IsInstalled || item.IsDownloading || item.IsDownloadPending || item.NeedsUpdate)
        {
            SteamClient.RunCallbacks();
            if (item.DownloadBytesDownloaded != lastBytes)
            { lastBytes = item.DownloadBytesDownloaded; quietSince = DateTime.UtcNow; }
            if (DateTime.UtcNow - quietSince > TimeSpan.FromMinutes(5))
                return "Subscribed, but Steam has not finished downloading it. Check Steam and retry.";
            await Task.Delay(250);
        }
        return null;
        });
    }

    static async Task<T> Pump<T>(Task<T> task, TimeSpan timeout)
    {
        var until = DateTime.UtcNow + timeout;
        while (!task.IsCompleted)
        {
            if (DateTime.UtcNow >= until) throw new TimeoutException("Steam did not answer in time.");
            SteamClient.RunCallbacks();
            await Task.Delay(50);
        }
        return await task;
    }
}
