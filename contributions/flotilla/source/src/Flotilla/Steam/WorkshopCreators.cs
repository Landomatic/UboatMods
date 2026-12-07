using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Flotilla.Steam;

public sealed record WorkshopCreator(ulong Id, string Name, string Separator = "");
public sealed record CreatorCache(DateTime Checked, List<WorkshopCreator> Creators);

public sealed class WorkshopCreators(HttpClient http, string cacheFolder)
{
    readonly Dictionary<ulong, string> errors = [];
    readonly Dictionary<ulong, DateTimeOffset> retryAfter = [];
    public string? Error(ulong mod) => errors.GetValueOrDefault(mod);
    static readonly Lazy<WorkshopCreators> shared = new(() => new(Web.Client, Path.Combine(Paths.AppData, "creator-cache")));
    public static WorkshopCreators Shared => shared.Value;
    static readonly Regex Div = new(@"<div\b[^>]*>|</div\s*>", RegexOptions.IgnoreCase);
    static bool HasClass(string tag, string name) => Regex.IsMatch(tag, @"\bclass\s*=\s*[""'][^""']*\b" + name + @"\b[^""']*[""']", RegexOptions.IgnoreCase);

    // Read only Steam's official creator panel, never names in comments or credits.
    static IEnumerable<string> Blocks(string html, string css)
    {
        var tokens = Div.Matches(html);
        for (var i = 0; i < tokens.Count; i++)
        {
            var start = tokens[i];
            if (!HasClass(start.Value, css)) continue;
            var depth = 1;
            for (var j = i + 1; j < tokens.Count; j++)
            {
                depth += tokens[j].Value.StartsWith("</") ? -1 : 1;
                if (depth != 0) continue;
                yield return html[start.Index..(tokens[j].Index + tokens[j].Length)];
                i = j;
                break;
            }
        }
    }

    public static List<WorkshopCreator> Parse(string html)
    {
        var result = new List<WorkshopCreator>();
        foreach (var panel in Blocks(html, "creatorsBlock"))
        foreach (var block in Blocks(panel, "friendBlock"))
        {
            var id = Regex.Match(block, @"\bdata-miniprofile\s*=\s*[""'](\d+)[""']", RegexOptions.IgnoreCase);
            if (!uint.TryParse(id.Groups[1].Value, out var account) || account == 0) continue;
            var content = Blocks(block, "friendBlockContent").FirstOrDefault();
            if (content is null) continue;
            var name = Regex.Replace(content, @"^<div\b[^>]*>", "", RegexOptions.IgnoreCase);
            name = Regex.Split(name, @"<br\s*/?>|<span\b", RegexOptions.IgnoreCase)[0];
            name = WebUtility.HtmlDecode(Regex.Replace(name, "<[^>]*>", "")).Trim();
            var steamId = 76561197960265728UL + account;
            if (name.Length > 0 && result.All(c => c.Id != steamId)) result.Add(new(steamId, name));
        }
        return result;
    }

    public async Task<List<WorkshopCreator>?> GetAsync(ulong mod, bool fresh = false)
    {
        var file = Path.Combine(cacheFolder, mod + ".json");
        CreatorCache? cached = null;
        try { if (File.Exists(file)) cached = JsonSerializer.Deserialize<CreatorCache>(await File.ReadAllTextAsync(file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        if (!fresh && cached is { Creators.Count: > 0 } && DateTime.UtcNow - cached.Checked < TimeSpan.FromDays(1)) return cached.Creators;
        if (retryAfter.TryGetValue(mod, out var waitUntil) && waitUntil > DateTimeOffset.UtcNow) return cached?.Creators;
        try
        {
            using var response = await http.GetAsync($"https://steamcommunity.com/sharedfiles/filedetails/?id={mod}");
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var resume = response.Headers.RetryAfter?.Date
                    ?? DateTimeOffset.UtcNow.Add(response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(30));
                if (resume < DateTimeOffset.UtcNow.AddSeconds(1)) resume = DateTimeOffset.UtcNow.AddSeconds(30);
                retryAfter[mod] = resume;
                errors[mod] = $"Steam temporarily limited creator requests (429). Showing available names; this may omit collaborators. Use Refresh creators after {resume.LocalDateTime:t}.";
                return cached?.Creators;
            }
            response.EnsureSuccessStatusCode();
            var found = Parse(await response.Content.ReadAsStringAsync());
            if (found.Count == 0)
            {
                errors[mod] = "Steam didn't return its creator list. Showing available names; use Refresh creators to try again.";
                return cached?.Creators;
            }
            errors.Remove(mod);
            retryAfter.Remove(mod);
            try
            {
                Directory.CreateDirectory(cacheFolder);
                await File.WriteAllTextAsync(file, JsonSerializer.Serialize(new CreatorCache(DateTime.UtcNow, found)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return found;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            errors[mod] = "Couldn't fetch Steam's creator list. Showing available names; use Refresh creators to try again.";
            return cached?.Creators;
        }
    }

    public async Task<HashSet<ulong>?> AuthorItemsAsync(ulong author, CancellationToken cancel)
    {
        var ids = new HashSet<ulong>();
        try
        {
            for (var page = 1; page <= 500; page++)
            {
                var html = await http.GetStringAsync($"https://steamcommunity.com/profiles/{author}/myworkshopfiles/?appid={Workshop.AppId}&section=items&numperpage=30&p={page}", cancel);
                var before = ids.Count;
                ids.UnionWith(Workshop.ParseIds(html));
                if (ids.Count == before) return ids.Count == 0 ? null : ids;
            }
            return ids;
        }
        catch (HttpRequestException) { return null; }
    }
}
