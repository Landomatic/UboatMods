using System.IO;
using System.Text.Json;
using Flotilla.Mods;

namespace Flotilla;

public sealed class Settings
{
    static readonly string Location = Path.Combine(Paths.AppData, "settings.json");

    public bool TutorialSeen { get; set; }
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool Maximized { get; set; }

    public bool ClearCacheBeforePlay { get; set; } = true;
    public bool PrioritiseGame { get; set; }
    public bool QuietWhilePlaying { get; set; } = true;
    public bool SyncSteamOrder { get; set; } = true;
    public bool InstallAsSubscriptions { get; set; } = true;
    public int ModsInstalled { get; set; }
    public int UpdatesApplied { get; set; }
    public int GamesLaunched { get; set; }
    public int ErrorsCaught { get; set; }
    public string? CacheStamp { get; set; }
    public bool CheckForUpdates { get; set; } = false;
    public bool InstallRequirements { get; set; } = true;
    public bool WarnGameVersion { get; set; } = true;
    public bool CheckGameLog { get; set; }
    public bool SendErrorReports { get; set; } = false;
    public bool CountMe { get; set; } = false;
    public string InstallId { get; set; } = Guid.NewGuid().ToString("N");
    public string? DataFolder { get; set; }
    public string? GameVersion { get; set; }
    public DateTime LogChecked { get; set; }
    public DateTime SteamOrderSaved { get; set; }
    public DateTime LauncherVisibilitySaved { get; set; }
    public bool HideSwitchedOff { get; set; }
    public InstalledStatusFilter? ModStatusFilter { get; set; }
    public InstalledSourceFilter ModSourceFilter { get; set; }
    public string Theme { get; set; } = "Sonar";
    public List<ulong> Favourites { get; set; } = [];
    public Dictionary<string, bool> Votes { get; set; } = [];

    public static Settings Load()
    {
        try
        {
            return File.Exists(Location) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(Location)) ?? new() : new();
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return new();
        }
    }

    public void Save()
    {
        try
        {
            var temporary = Location + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(this));
            File.Move(temporary, Location, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
