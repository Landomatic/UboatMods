namespace Flotilla.Mods;

public enum InstalledStatusFilter { All, On, Off, Hidden }
public enum InstalledSourceFilter { All, Local, Workshop, Missing }

public static class InstalledFilters
{
    public static bool Matches(bool enabled, ModSource source, InstalledStatusFilter status, InstalledSourceFilter origin,
        string query = "", string name = "", string key = "", bool hidden = false)
    {
        var search = query.Trim();
        if (search.Length > 0)
            return name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || key.Contains(search, StringComparison.OrdinalIgnoreCase);
        return
        (status switch { InstalledStatusFilter.On => enabled && !hidden, InstalledStatusFilter.Off => !enabled && !hidden,
            InstalledStatusFilter.Hidden => hidden, _ => true }) &&
        (origin switch
        {
            InstalledSourceFilter.Local => source is ModSource.Local or ModSource.Download,
            InstalledSourceFilter.Workshop => source == ModSource.Steam,
            InstalledSourceFilter.Missing => source == ModSource.Missing,
            _ => true
        });
    }
}
