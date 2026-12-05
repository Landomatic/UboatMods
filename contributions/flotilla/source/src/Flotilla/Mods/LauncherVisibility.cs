using System.IO;
using System.Text;
using System.Text.Json;
using Flotilla.Steam;

namespace Flotilla.Mods;

public sealed record ParkedMod(string Key, ModSource Source, string Original, string Parked);
public sealed record VisibilityRecord(List<string> HiddenSteam, List<ParkedMod> Local);

// Local files are parked outside Mods, never deleted. Steam uses disabled_locally
// only for Hidden, independently of whether the mod is loaded in modlist.txt.
public sealed class LauncherVisibility(string mods, string appData)
{
    public string HoldingFolder => Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(mods)))!, "Flotilla hidden mods");
    public string RecordFile => Path.Combine(appData, "launcher-visibility.json");
    static readonly StringComparer Keys = StringComparer.OrdinalIgnoreCase;

    VisibilityRecord Read()
    {
        if (!File.Exists(RecordFile)) return new([], []);
        VisibilityRecord data;
        try { data = JsonSerializer.Deserialize<VisibilityRecord>(File.ReadAllText(RecordFile)) ?? throw new JsonException("Empty visibility record."); }
        catch (JsonException e) { throw new IOException("Couldn't read launcher-visibility.json. Hidden files were kept; check the holding folder. " + e.Message, e); }
        if (data.HiddenSteam is null || data.Local is null || data.Local.Any(e => e is null)) throw new IOException("Invalid visibility record; hidden files were kept.");
        if (data.Local.Select(e => e.Key).Distinct(Keys).Count() != data.Local.Count)
            throw new IOException("Duplicate hidden local-mod records need manual review. Files were kept.");
        foreach (var entry in data.Local)
        {
            if (string.IsNullOrWhiteSpace(entry.Key) || string.IsNullOrWhiteSpace(entry.Original) || string.IsNullOrWhiteSpace(entry.Parked)
                || entry.Source is not (ModSource.Local or ModSource.Download)
                || !DirectChild(entry.Original, mods, entry.Key) || !DirectChild(entry.Parked, HoldingFolder, entry.Key))
                throw new IOException("Unsafe hidden-mod path in the visibility record. Files were kept for manual review.");
        }
        return data;
    }

    public IEnumerable<ModFolder> ParkedFolders()
    {
        foreach (var entry in Read().Local)
            if (File.Exists(Path.Combine(entry.Parked, "Manifest.json")))
                yield return new(entry.Key, entry.Source, entry.Parked, Manifest.Read(entry.Parked));
    }

    public HashSet<string> HiddenKeys(IReadOnlyList<string> subscriptionFiles)
    {
        var record = Read();
        var steam = subscriptionFiles.SelectMany(file => SteamOrder.HiddenStates(File.ReadAllText(file)))
            .Where(item => item.Value).Select(item => ModFolder.SteamPrefix + item.Key).ToHashSet(Keys);
        return steam
            .Concat(record.Local.Where(e => Directory.Exists(e.Parked) && !Directory.Exists(e.Original)).Select(e => e.Key)).ToHashSet(Keys);
    }

    public Change Begin(IReadOnlyList<VisibilitySelection> selections, IReadOnlyList<string> subscriptionFiles,
        bool reorder, IEnumerable<string>? capture = null)
    {
        var record = Read();
        var next = new VisibilityRecord(selections.Where(s => s.Folder.Source == ModSource.Steam && s.State == ModActivation.Hidden)
            .Select(s => s.Folder.Key).Distinct(Keys).ToList(), [.. record.Local]);
        var moves = new List<(string From, string To)>();
        foreach (var selection in selections)
        {
            var folder = selection.Folder;
            if (folder.Source == ModSource.Steam && selection.State == ModActivation.Hidden && folder.WorkshopId is not > 0)
                throw new IOException("This Steam entry has no valid Workshop ID and cannot be hidden.");
            if (folder.Source == ModSource.Missing && selection.State == ModActivation.Hidden)
                throw new IOException("Missing files cannot be hidden from the launcher.");
            if (folder.Source is not (ModSource.Local or ModSource.Download)) continue;
            var entry = next.Local.FirstOrDefault(e => Keys.Equals(e.Key, folder.Key));
            if (selection.State == ModActivation.Hidden)
            {
                entry ??= new(folder.Key, folder.Source, Path.Combine(mods, folder.Key), Path.Combine(HoldingFolder, folder.Key));
                if (!DirectChild(entry.Original, mods, folder.Key) || !DirectChild(entry.Parked, HoldingFolder, folder.Key))
                    throw new IOException("Refused an unsafe local hiding path.");
                ValidateParents(Path.GetDirectoryName(entry.Parked)!);
                if (Directory.Exists(entry.Original) && Directory.Exists(entry.Parked))
                    throw new IOException($"Both copies of {folder.Key} exist. Nothing was overwritten; resolve the local folder conflict first.");
                if (!Directory.Exists(entry.Parked))
                {
                    ValidateTree(entry.Original);
                    moves.Add((entry.Original, entry.Parked));
                }
                if (!next.Local.Any(e => Keys.Equals(e.Key, folder.Key))) next.Local.Add(entry);
            }
            else if (entry is not null)
            {
                if (Directory.Exists(entry.Parked))
                {
                    if (Directory.Exists(entry.Original)) throw new IOException($"Can't restore {folder.Key}: its original folder is occupied. Both copies were kept.");
                    ValidateTree(entry.Parked);
                    ValidateParents(Path.GetDirectoryName(entry.Original)!);
                    moves.Add((entry.Parked, entry.Original));
                }
                else if (!Directory.Exists(entry.Original)) throw new IOException($"The hidden files for {folder.Key} could not be found. The record was kept.");
                next.Local.Remove(entry);
            }
        }
        var writes = new Dictionary<string, byte[]>(Keys);
        var wanted = selections.Where(s => s.Folder.Source == ModSource.Steam && s.Folder.WorkshopId is > 0)
            .Select(s => (Id: s.Folder.WorkshopId!.Value, Hidden: s.State == ModActivation.Hidden)).ToList();
        var known = new HashSet<ulong>();
        foreach (var file in subscriptionFiles)
        {
            var text = File.ReadAllText(file);
            known.UnionWith(SteamOrder.HiddenStates(text).Keys);
            var updated = SteamOrder.ArrangeVisibility(text, wanted, reorder);
            if (text != updated) writes.Add(file, new UTF8Encoding(false).GetBytes(updated));
        }
        foreach (var (id, hidden) in wanted)
            if (hidden && !known.Contains(id)) throw new IOException($"Steam has no subscription record for {id}. It was not marked hidden.");
        var steamChanged = writes.Count > 0 || !new HashSet<string>(record.HiddenSteam, Keys).SetEquals(next.HiddenSteam);
        var json = new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(next, new JsonSerializerOptions { WriteIndented = true }));
        if (!File.Exists(RecordFile) || !File.ReadAllBytes(RecordFile).SequenceEqual(json)) writes[RecordFile] = json;
        return new Change(writes, moves, capture ?? [], Path.Combine(appData, "visibility backups"), steamChanged, RecordFile);
    }

    static bool DirectChild(string path, string root, string key) =>
        !string.IsNullOrWhiteSpace(key) && Keys.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path))), key)
        && Keys.Equals(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path))), Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)));

    static void ValidateTree(string path)
    {
        if (!File.Exists(Path.Combine(path, "Manifest.json"))) throw new IOException("No Manifest.json was found. This may be a data folder and was kept.");
        for (var parent = new DirectoryInfo(path); parent is not null; parent = parent.Parent)
            if ((parent.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked folders cannot be hidden or restored automatically.");
        var pending = new Stack<string>(); pending.Push(path);
        while (pending.TryPop(out var directory))
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                var flags = File.GetAttributes(entry);
                if ((flags & FileAttributes.ReparsePoint) != 0) throw new IOException("This mod contains a linked file or folder. It was kept for manual handling.");
                if ((flags & FileAttributes.Directory) != 0) pending.Push(entry);
            }
    }

    static void ValidateParents(string path)
    {
        for (var parent = new DirectoryInfo(path); parent is not null; parent = parent.Parent)
            if (parent.Exists && (parent.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("A destination contains a linked folder. Files were kept for manual handling.");
    }

    public sealed class Change : IDisposable
    {
        readonly Dictionary<string, byte[]?> before = new(Keys);
        readonly Dictionary<string, byte[]> writes;
        readonly List<(string From, string To)> moves;
        readonly List<(string From, string To)> moved = [];
        readonly HashSet<string> written = new(Keys);
        readonly string recordFile;
        bool applied;
        bool committed;
        public bool SteamChanged { get; }
        public bool LocalChanged => moves.Count > 0;
        public string BackupFolder { get; }

        internal Change(Dictionary<string, byte[]> writes, List<(string From, string To)> moves,
            IEnumerable<string> capture, string backups, bool steamChanged, string recordFile)
        {
            this.writes = writes; this.moves = moves; SteamChanged = steamChanged;
            this.recordFile = recordFile;
            foreach (var path in writes.Keys.Concat(capture).Distinct(Keys)) before[path] = File.Exists(path) ? File.ReadAllBytes(path) : null;
            BackupFolder = Path.Combine(backups, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
        }

        public void Apply()
        {
            if (applied) throw new InvalidOperationException("Visibility change was already applied.");
            if (writes.Count == 0 && moves.Count == 0 && before.Count == 0) { applied = true; return; }
            // Snapshot before any move/write. The mapping is written before moves
            // so parked files remain discoverable if the process stops mid-change.
            Directory.CreateDirectory(BackupFolder);
            var index = 0;
            foreach (var (path, bytes) in before)
            {
                if (bytes is not null) File.WriteAllBytes(Path.Combine(BackupFolder, $"{index}-{Path.GetFileName(path)}"), bytes);
                index++;
            }
            File.WriteAllText(Path.Combine(BackupFolder, "paths.json"), JsonSerializer.Serialize(before.Keys));
            applied = true;
            if (writes.TryGetValue(recordFile, out var recordBytes)) { Write(recordFile, recordBytes); written.Add(recordFile); }
            foreach (var move in moves)
            {
                if (Directory.Exists(move.To)) throw new IOException("The destination folder became occupied; nothing was overwritten.");
                ValidateParents(Path.GetDirectoryName(move.To)!);
                Directory.CreateDirectory(Path.GetDirectoryName(move.To)!);
                Directory.Move(move.From, move.To); moved.Add(move);
            }
            foreach (var (path, bytes) in writes.Where(p => !Keys.Equals(p.Key, recordFile)))
            {
                var current = File.Exists(path) ? File.ReadAllBytes(path) : null;
                if (!(current is null && before[path] is null) && !(current?.SequenceEqual(before[path] ?? []) ?? false))
                    throw new IOException("Steam's subscription data changed during saving. Retry after Steam settles.");
                Write(path, bytes); written.Add(path);
            }
        }

        public void Commit() { if (!applied) throw new InvalidOperationException("Change was not applied."); committed = true; }

        public void Dispose()
        {
            if (!applied || committed) return;
            var failures = new List<string>();
            foreach (var move in moved.AsEnumerable().Reverse())
                try
                {
                    if (Directory.Exists(move.From)) throw new IOException("Original path is occupied: " + move.From);
                    Directory.Move(move.To, move.From);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failures.Add(e.Message); }
            foreach (var (path, bytes) in before)
                try
                {
                    if (writes.ContainsKey(path) && !written.Contains(path)) continue;
                    if (Path.GetFileName(path) == "launcher-visibility.json" && failures.Count > 0) continue;
                    if (written.Contains(path) && (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(writes[path])))
                        throw new IOException("A file changed outside Flotilla and was kept: " + path);
                    if (bytes is null) File.Delete(path); else Write(path, bytes);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failures.Add(e.Message); }
            if (failures.Count > 0) throw new IOException("Couldn't completely restore the visibility change. Files were kept. Backup: " + BackupFolder + ". " + string.Join("; ", failures));
        }

        static void Write(string path, byte[] bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".visibility-" + Guid.NewGuid().ToString("N");
            try { File.WriteAllBytes(temporary, bytes); File.Move(temporary, path, true); }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
