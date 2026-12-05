using System.IO;
using System.Text.Json;

namespace Flotilla.Mods;

public sealed record ProfileCopyResult(int Added, int AlreadyPresent, string? Backup);

public static class ProfileImport
{
    public static ProfileCopyResult Copy(string source, string destination)
    {
        if (Path.GetFullPath(source).Equals(Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Source and destination profile files must be different.");
        // Validate before writing anything. Extension fields (including 1.3.3's
        // Code property) are retained by Profile.ExtraData when the copy saves.
        var incoming = JsonSerializer.Deserialize<List<Profile>>(File.ReadAllText(source))
            ?? throw new JsonException("The regular profile list is empty or invalid.");
        if (incoming.Any(p => p is null || string.IsNullOrWhiteSpace(p.Name) || p.Mods is null || p.Mods.Any(string.IsNullOrWhiteSpace)))
            throw new JsonException("One of the regular profiles has invalid names or mod entries.");
        var local = File.Exists(destination)
            ? JsonSerializer.Deserialize<List<Profile>>(File.ReadAllText(destination)) ?? throw new JsonException("The test profile file is invalid.")
            : [];
        var added = 0;
        var present = 0;
        foreach (var profile in incoming)
        {
            bool Same(Profile p) => p.Mods.SequenceEqual(profile.Mods, StringComparer.OrdinalIgnoreCase)
                && (p.Name.Equals(profile.Name, StringComparison.OrdinalIgnoreCase)
                    || p.Name.StartsWith(profile.Name + " (regular copy", StringComparison.OrdinalIgnoreCase));
            if (local.Any(Same)) { present++; continue; }
            var name = profile.Name;
            for (var n = 1; local.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); n++)
                name = profile.Name + (n == 1 ? " (regular copy)" : $" (regular copy {n})");
            local.Add(profile with { Name = name });
            added++;
        }
        if (added == 0) return new(0, present, null);
        string? backup = null;
        if (File.Exists(destination))
        {
            backup = destination + ".before-copy-" + Guid.NewGuid().ToString("N");
            File.Copy(destination, backup);
        }
        ProfileStore.Save(destination, local);
        return new(added, present, backup);
    }
}
