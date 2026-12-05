using Flotilla.Mods;
using Flotilla.UI;

namespace Flotilla;

public sealed partial class Library
{
    public void OpenWorkshopFolder()
    {
        try
        {
            var folders = Steam.SteamLibrary.WorkshopFolders();
            if (folders.Count == 0)
            {
                Status.Warn("No UBOAT Workshop folder was found in Steam's libraries. Check that Steam is installed and has downloaded at least one UBOAT Workshop mod.");
                return;
            }
            if (!Shell.Open(folders[0])) { Status.Warn("Couldn't open the Workshop folder: " + folders[0]); return; }
            Status.Say("Opened UBOAT's Workshop folder: " + folders[0]
                + (folders.Count > 1 ? " — other detected locations: " + string.Join("; ", folders.Skip(1)) : ""));
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { Status.Warn("Couldn't locate Steam's Workshop folder: " + e.Message); }
    }

    public void OpenHiddenModsFolder()
    {
        if (System.IO.Directory.Exists(visibility.HoldingFolder)) Shell.Open(visibility.HoldingFolder);
        else Status.Say("No local mods have been moved to the hidden holding folder yet.");
    }

    public void SetActivation(InstalledMod mod, ModActivation state)
    {
        if (!Enum.IsDefined(state)) { Status.Warn("Unknown mod state."); return; }
        if (Busy) { Status.Warn("Wait for the current mod operation to finish."); return; }
        if (GameIsRunning()) { Status.Warn("Close UBOAT and its launcher before changing mod states."); return; }
        if (state != ModActivation.Off && !mod.CanHide) { Status.Warn("Missing files can't be loaded or hidden from the launcher."); return; }
        if (state == ModActivation.On) mod.Enabled = true;
        else { mod.Enabled = false; mod.IsHidden = state == ModActivation.Hidden; }
        if (!Save("Changed " + mod.Name + " to " + state)) return;
        Status.Say(state switch
        {
            ModActivation.Hidden when mod.Source == ModSource.Steam => "Disabled and marked hidden from the launcher. Running Steam may need restarting before its cached list refreshes; Play UBOAT handles the refresh before launch.",
            ModActivation.Hidden => "Disabled and hidden from the launcher. Files were moved to the holding folder; Off or On restores them without overwriting existing folders.",
            _ when mod.Source == ModSource.Steam => "Saved " + state + ". Steam may need restarting to refresh launcher visibility; Play UBOAT handles the refresh before launch.",
            _ => "Saved " + state + ". The mod stays listed in the launcher."
        });
    }
}
