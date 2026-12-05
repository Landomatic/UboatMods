namespace Flotilla.Mods;

public enum ModActivation { Hidden, Off, On }

public sealed record VisibilitySelection(ModFolder Folder, ModActivation State);

public static class ModActivationRules
{
    public static ModActivation FromSaved(bool enabled, bool hidden, ModSource source)
    {
        // Preserve an enabled Steam entry if old launcher metadata disagrees;
        // its next save makes it visible. Parked local files cannot load until restored.
        if (source == ModSource.Missing) return enabled ? ModActivation.On : ModActivation.Off;
        if (source == ModSource.Steam && enabled) return ModActivation.On;
        return hidden ? ModActivation.Hidden : enabled ? ModActivation.On : ModActivation.Off;
    }
}
