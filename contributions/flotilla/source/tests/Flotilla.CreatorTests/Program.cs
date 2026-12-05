using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using Flotilla.Steam;
using Flotilla.UI;

var passed = 0;
void Check(bool condition, string name) { if (!condition) throw new Exception(name); passed++; Console.WriteLine("ok " + name); }
const string html = """
<div data-miniprofile="999" class="friendBlock"><div class="friendBlockContent">Commenter<br></div></div>
<div class="creatorsBlock">
 <div class="friendBlock persona offline" data-miniprofile="59361227"><a href="https://steamcommunity.com/id/custom"></a><div><img src="x"></div><div class="friendBlockContent">MaGlas<br><span>Offline</span></div></div>
 <div data-miniprofile='413923' class='friendBlock persona online'><div class='friendBlockContent'>Landomatic<br/><span>Online</span></div></div>
 <div class="friendBlock" data-miniprofile="413923"><div class="friendBlockContent">Duplicate<br></div></div>
 <div class="friendBlock" data-miniprofile="42"><div class="friendBlockContent">A &amp; B<br></div></div>
 <div class="friendBlock" data-miniprofile="bad"><div class="friendBlockContent">Invalid<br></div></div>
</div><div class="friendBlock" data-miniprofile="888"><div class="friendBlockContent">Other commenter<br></div></div>
""";
var parsed = WorkshopCreators.Parse(html);
Check(parsed.Select(c => c.Name).SequenceEqual(["MaGlas", "Landomatic", "A & B"]), "official creators retain order, decode names and exclude comments and duplicates");
Check(parsed[0].Id == 76561198019626955 && parsed[1].Id == 76561197960679651, "creator account IDs match actual uploader and collaborator");
Check(WorkshopCreators.Parse("<html>description credits only</html>").Count == 0, "missing official panel invents no creators");
Check(WorkshopCreators.Parse("<div class=\"creatorsBlock\"><div>").Count == 0, "incomplete markup does not read unrelated identities");
var item = new WorkshopItem(3342143865, "World War Radio", "", "", 0, DateTime.UtcNow, DateTime.UtcNow, 0, [], Creator: parsed[0].Id);
var tile = new ModTile(item);
tile.ShowCreators(parsed);
Check(tile.Author == "MaGlas, Landomatic, A & B", "mod view uses comma-separated full names");
Check(tile.Creators.Select(c => c.Separator).SequenceEqual(["", ", ", ", "]), "name links have commas without leading or trailing separators");
Check(tile.HasCreator(parsed[1].Id) && tile.HasCreator(parsed[0].Id) && !tile.HasCreator(123), "both owner and collaborators match author filtering by stable identity");
var root = Path.Combine(Path.GetTempPath(), "FlotillaCreatorFixtures-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var handler = new FixtureHandler(html);
using var http = new HttpClient(handler);
var service = new WorkshopCreators(http, root);
var fetched = await service.GetAsync(item.Id);
Check(fetched?.Count == 3 && handler.Requests == 1, "creator lookup reads page and saves reusable metadata");
Check((await service.GetAsync(item.Id))?.Count == 3 && handler.Requests == 1, "fresh cached contributors avoid repeat page requests");
var cache = Path.Combine(root, item.Id + ".json");
await File.WriteAllTextAsync(cache, JsonSerializer.Serialize(new CreatorCache(DateTime.UtcNow.AddDays(-2), parsed)));
handler.Fail = true;
Check((await service.GetAsync(item.Id))?.Count == 3, "Steam failure preserves stale cached collaborator names");
Check(await service.GetAsync(999) is null, "failed uncached lookup permits the existing uploader-name fallback");
handler.Fail = false;
Check((await service.GetAsync(item.Id, fresh: true))?.Count == 3 && service.Error(item.Id) is null, "manual refresh recovers after a failed lookup and clears its message");
handler.Status = HttpStatusCode.TooManyRequests;
var beforeLimited = handler.Requests;
Check((await service.GetAsync(item.Id, fresh: true))?.Count == 3 && service.Error(item.Id)?.Contains("429") == true,
    "rate limiting keeps known names and explains why collaborators may be missing");
await service.GetAsync(item.Id, fresh: true);
Check(handler.Requests == beforeLimited + 1, "refresh respects Steam Retry-After instead of repeating requests during cooldown");
handler.Status = HttpStatusCode.OK;
var restartedService = new WorkshopCreators(http, root);
Check((await restartedService.GetAsync(item.Id, fresh: true))?.Count == 3 && restartedService.Error(item.Id) is null,
    "fresh lookup bypasses the disk cache and can recover without deleting it");
var authorMods = await service.AuthorItemsAsync(parsed[1].Id, CancellationToken.None);
Check(authorMods is not null && authorMods.SetEquals([3342143865UL, 3836632681UL]), "author lookup follows all pages and includes contributed items");
Check(handler.AuthorPages == 3, "author pagination stops when no new items appear");
using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
try { await service.AuthorItemsAsync(parsed[1].Id, cancelled.Token); Check(false, "cancel ignored"); }
catch (OperationCanceledException) { Check(true, "switching author can cancel stale requests"); }
if (args.Length > 0)
{
    var live = WorkshopCreators.Parse(await File.ReadAllTextAsync(args[0]));
    Check(live.Any(c => c.Id == parsed[0].Id && c.Name == "MaGlas") && live.Any(c => c.Id == parsed[1].Id && c.Name == "Landomatic"), "saved live WWRadio page resolves both official creators");
}
Console.WriteLine($"{passed} creator assertions passed. Mock HTTP and temporary metadata only.");

sealed class FixtureHandler(string html) : HttpMessageHandler
{
    public int Requests, AuthorPages;
    public bool Fail;
    public HttpStatusCode Status = HttpStatusCode.OK;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Requests++;
        if (Fail) throw new HttpRequestException("Simulated failure");
        var body = html;
        if (request.RequestUri!.AbsolutePath.Contains("myworkshopfiles"))
        {
            AuthorPages++;
            body = request.RequestUri.Query.Contains("p=1") ? "<a href='sharedfiles/filedetails/?id=3342143865'>Radio</a>"
                : "<a href='sharedfiles/filedetails/?id=3836632681'>Speaker fix</a>";
        }
        var response = new HttpResponseMessage(Status) { Content = new StringContent(body) };
        if (Status == HttpStatusCode.TooManyRequests)
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMinutes(2));
        return Task.FromResult(response);
    }
}
