using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Flotilla.Mods;

namespace Flotilla.Steam;

public static class SteamLibrary
{
    const string DefaultSteam = @"C:\Program Files (x86)\Steam";

    static readonly Regex LibraryPath = new("\"path\"\\s+\"([^\"]+)\"", RegexOptions.Compiled);

    static string Root => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string ?? DefaultSteam;

    public static IEnumerable<string> SubscriptionFiles()
    {
        var users = Path.Combine(Root, "userdata");
        return Directory.Exists(users)
            ? Directory.EnumerateDirectories(users).Select(user => Path.Combine(user, "ugc", $"{Workshop.AppId}_subscriptions.vdf")).Where(File.Exists)
            : [];
    }

    public static List<string> WorkshopFolders()
    {
        var steam = Root;
        var folders = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        string[] libraries = File.Exists(folders) ? [steam, .. LibraryPaths(File.ReadAllText(folders))] : [steam];

        return WorkshopLocations.Find(libraries);
    }

    public static string? WorkshopFolder() => WorkshopFolders().FirstOrDefault();

    public static Dictionary<ulong, ulong> Manifests()
    {
        var result = new Dictionary<ulong, ulong>();
        foreach (var folder in WorkshopFolders())
            foreach (var pair in SteamCmd.Manifests(SteamCmd.ReadText(Path.Combine(folder, "..", "..", $"appworkshop_{Workshop.AppId}.acf"))))
                result.TryAdd(pair.Key, pair.Value);
        return result;
    }

    public static IEnumerable<string> LibraryPaths(string vdf) =>
        LibraryPath.Matches(vdf).Select(m => m.Groups[1].Value.Replace(@"\\", @"\"));
}
