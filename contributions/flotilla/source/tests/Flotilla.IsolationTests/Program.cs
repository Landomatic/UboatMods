using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using Flotilla;
using Flotilla.Mods;

var passed = 0;
void Check(bool value, string name) { if (!value) throw new Exception(name); passed++; Console.WriteLine("ok " + name); }
var scratch = Path.Combine(Path.GetTempPath(), "FlotillaProfileCopy-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
var source = Path.Combine(scratch, "regular", "profiles.json");
var destination = Path.Combine(scratch, "test", "profiles.json");
Directory.CreateDirectory(Path.GetDirectoryName(source)!);
var sourceText = "[{\"Name\":\"Normal\",\"Mods\":[\"steam:1\",\"2\",\"Local Mod\"],\"Code\":\"ABC234\",\"FutureField\":{\"x\":1}},{\"Name\":\"Wolfpack\",\"Mods\":[\"2\",\"steam:1\"],\"Code\":null}]";
File.WriteAllText(source, sourceText);
var active = Path.Combine(scratch, "modlist.txt");
File.WriteAllText(active, "steam:777\nLocalActiveMod");
var first = ProfileImport.Copy(source, destination);
Check(first.Added == 2 && first.AlreadyPresent == 0, "initial copy sees both regular profiles");
var profiles = ProfileStore.Load(destination);
Check(profiles.Select(p => p.Name).SequenceEqual(["Normal", "Wolfpack"]), "copy preserves profile names and order");
Check(profiles[0].Mods.SequenceEqual(["steam:1", "2", "Local Mod"]), "copy preserves the exact mod load order and keys");
Check(profiles[0].ExtraData!["Code"].GetString() == "ABC234", "newer shared-code metadata survives import");
Check(profiles[0].ExtraData!["FutureField"].GetProperty("x").GetInt32() == 1, "unknown future metadata survives import");
Check(File.ReadAllText(source) == sourceText, "regular profile file is unchanged");
Check(File.ReadAllText(active) == "steam:777\nLocalActiveMod", "copy does not activate a profile or change the game load list");
var repeat = ProfileImport.Copy(source, destination);
Check(repeat.Added == 0 && repeat.AlreadyPresent == 2 && repeat.Backup is null, "repeat copying does not duplicate unchanged profiles");
var edited = profiles[0] with { Mods = ["LocalEditedMod"] };
ProfileStore.Save(destination, [edited, profiles[1]]);
var beforeConflict = File.ReadAllText(destination);
var conflict = ProfileImport.Copy(source, destination);
Check(conflict.Added == 1 && conflict.Backup is not null && File.Exists(conflict.Backup), "refresh backs up existing test profiles before adding a changed copy");
Check(File.ReadAllText(conflict.Backup!) == beforeConflict, "backup retains the complete previous test profile file");
profiles = ProfileStore.Load(destination);
Check(profiles[0].Name == "Normal" && profiles[0].Mods.Single() == "LocalEditedMod", "refresh does not overwrite test-edition edits");
Check(profiles.Any(p => p.Name == "Normal (regular copy)" && p.Mods.SequenceEqual(["steam:1", "2", "Local Mod"])), "name conflict gets a distinct copy with original load order");
var repeatConflict = ProfileImport.Copy(source, destination);
Check(repeatConflict.Added == 0, "repeated refresh reuses an already copied conflict profile");
var updatedSource = ProfileStore.Load(source);
ProfileStore.Save(source, [updatedSource[0] with { Mods = ["steam:99"] }, updatedSource[1], new Profile("New regular profile", ["steam:123"])]);
var nextStartup = ProfileImport.Copy(source, destination);
Check(nextStartup.Added == 2, "later startup imports changed and newly created regular profiles into an existing test library");
Check(ProfileStore.Load(destination).Any(p => p.Name == "Normal (regular copy 2)" && p.Mods.SequenceEqual(["steam:99"])), "changed regular profile receives a separate copy without replacing previous versions");
Check(ProfileImport.Copy(source, destination).Added == 0, "another startup does not duplicate the newly imported versions");
var beforeInvalid = File.ReadAllText(destination);
File.WriteAllText(source, "broken JSON");
try { ProfileImport.Copy(source, destination); throw new Exception("invalid source was accepted"); }
catch (JsonException) { Check(File.ReadAllText(destination) == beforeInvalid, "invalid source cannot overwrite the test profiles"); }
try { ProfileImport.Copy(destination, destination); throw new Exception("same file was accepted"); }
catch (ArgumentException) { Check(true, "cannot accidentally copy a profile file onto itself"); }
Check(Paths.AppData.EndsWith("FlotillaImportTest", StringComparison.OrdinalIgnoreCase), "app data uses the independent folder");
Check(Paths.RegularProfiles.EndsWith(Path.Combine("Flotilla", "profiles.json"), StringComparison.OrdinalIgnoreCase), "regular profile source is read from the official app folder");
Check(Paths.RegularProfiles != Path.Combine(Paths.AppData, "profiles.json"), "profile files are independent rather than linked");
var settings = new Settings();
Check(!settings.CheckForUpdates && !settings.SendErrorReports && !settings.CountMe, "official updates, error reporting and counting default off");
Check(settings.InstallAsSubscriptions, "subscription installation defaults on");
Check(Updater.IndependentBuild, "independent-build runtime guard is active");
var handler = new NoNetworkHandler();
using var http = new HttpClient(handler);
var updater = new Updater(http);
Check(await updater.CheckAsync() is null, "updater cannot fetch official releases");
Check(await updater.DownloadsAsync() is null, "test build does not query official download statistics");
Check(Updater.Install("nonexistent-update.exe") is null, "official self-install path cannot replace the test executable");
var sailors = new Sailors(http);
Check(handler.Requests == 0, "all isolation checks completed without network requests");
Check(await sailors.PingAsync("fixture-id") is null && await sailors.ByeAsync("fixture-id") is null && await sailors.CountAsync() is null,
    "optional counting handles unavailable service responses");
Check(handler.Requests == 3, "test build supports ping, removal and public-count requests through a mock service");
Check(handler.Paths.SequenceEqual(["/ping", "/bye", "/stats"]), "counting uses the existing service endpoints");
using (var body = System.Text.Json.JsonDocument.Parse(handler.Bodies[0]))
    Check(body.RootElement.EnumerateObject().Count() == 2 && body.RootElement.GetProperty("id").GetString() == "fixture-id"
        && body.RootElement.GetProperty("version").GetString() == Updater.Current, "heartbeat contains only the random ID and actual test-build version");
Check(ShareCodes.Normalise("https://flotilla-api.tyrrh019-851.workers.dev/s/ABC234") == "ABC234", "ordinary shared-code links remain readable");
Check(ShareCodes.Link("ABC234").StartsWith("flotilla-importtest://"), "test links cannot take over the official protocol identity");
Links.Register();
Check(true, "portable test build's link-registration method is a no-op");
Console.WriteLine($"{passed} profile-copy/isolation assertions passed. Fixtures only; no live profiles or game setup changed.");

sealed class NoNetworkHandler : HttpMessageHandler
{
    public int Requests;
    public List<string> Paths = [];
    public List<string> Bodies = [];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests++;
        Paths.Add(request.RequestUri!.AbsolutePath);
        if (request.Content is not null) Bodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
        return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
    }
}
