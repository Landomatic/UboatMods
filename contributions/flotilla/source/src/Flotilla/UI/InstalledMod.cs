using Flotilla.Mods;

namespace Flotilla.UI;

public sealed class InstalledMod(ModFolder folder) : Observable
{
    public ModFolder Folder { get; } = folder;
    public string Key => Folder.Key;
    public ModSource Source => Folder.Source;
    public ulong? WorkshopId => Folder.WorkshopId;

    public ModTile? Tile
    {
        get;
        set
        {
            if (Set(ref field, value)) Raise(nameof(Name));
        }
    }

    public bool Enabled
    {
        get;
        set
        {
            if (!Set(ref field, value)) return;
            if (value) IsHidden = false;
            NotifyActivation();
        }
    }
    public bool IsHidden
    {
        get;
        set
        {
            if (!Set(ref field, value)) return;
            if (value) Enabled = false;
            NotifyActivation();
        }
    }
    public bool IsOff => !Enabled && !IsHidden;
    public ModActivation Activation => Enabled ? ModActivation.On : IsHidden ? ModActivation.Hidden : ModActivation.Off;
    public string ActivationToolTip => Activation switch
    {
        ModActivation.Hidden => "Disable and Hide this Mod from the Launcher",
        ModActivation.Off => "Disable this Mod",
        _ => "Load this mod when UBOAT starts"
    };
    public bool CanHide => Source != ModSource.Missing && (Source != ModSource.Steam || WorkshopId is > 0);
    public void NotifyActivation()
    {
        Raise(nameof(Activation)); Raise(nameof(IsOff)); Raise(nameof(ActivationToolTip));
    }
    public string Ordinal { get; set => Set(ref field, value); } = "";

    public bool Confirming { get; set => Set(ref field, value); }

    public string? Issue
    {
        get;
        set
        {
            if (Set(ref field, value)) Raise(nameof(Summary));
        }
    }

    public bool IsError { get; set => Set(ref field, value); }
    public bool HasSettings { get; set => Set(ref field, value); }
    public string? RollbackNote { get; set => Set(ref field, value); }
    public bool CanFix { get; set => Set(ref field, value); }

    public string Summary => Issue?.Split('\n')[0] ?? Details;

    public string Name => Tile?.Title ?? (Folder.Manifest?.Name is { Length: > 0 } name ? name : Key);

    public string Details
    {
        get
        {
            if (Source == ModSource.Missing) return "Its files are gone. Remove it from the list, or reinstall it.";
            if (Folder.Manifest is not { } manifest) return "No manifest";

            var parts = new List<string>();
            if (manifest.Version.Length > 0) parts.Add($"Version {manifest.Version}");
            var releases = manifest.GameVersions.Select(v => v.Split(' ')[0]).Distinct().ToList();
            if (releases.Count > 0) parts.Add($"made for {string.Join(" and ", releases)}");
            return parts.Count > 0 ? string.Join(", ", parts) : "No version given";
        }
    }

    public string SourceLabel => Source switch
    {
        ModSource.Steam => "Steam",
        ModSource.Download => "Flotilla",
        ModSource.Local => "Local",
        _ => "Missing",
    };

    public string SourceTip => Source switch
    {
        ModSource.Steam => "Subscribed in Steam. Steam keeps it up to date.",
        ModSource.Download => "Installed by Flotilla with SteamCMD.",
        ModSource.Local => "A folder you put in UBOAT's Mods folder yourself.",
        _ => "Listed in modlist.txt, but its files aren't on this PC.",
    };

    public string RemoveTip => Source switch
    {
        ModSource.Steam => "Unsubscribe in Steam",
        ModSource.Missing => "Remove from the list",
        _ => "Uninstall",
    };
}
