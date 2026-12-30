using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class RepoSyncTests
    {
        private string _dir;

        [TestInitialize]
        public void Setup()
        {
            _dir = Path.Combine(Path.GetTempPath(), "vdl-sync-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TestCleanup]
        public void Cleanup() { try { Directory.Delete(_dir, true); } catch { } }

        private string Put(string rel, string text)
        {
            var path = RepoSync.LocalPath(_dir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Encoding.ASCII.GetBytes(text));
            return path;
        }

        private RepoFile Remote(string rel, string text) =>
            new RepoFile { Rel = rel, Url = "https://example.invalid/" + rel, Size = text.Length, Sha = ShaOf(text) };

        private string ShaOf(string text)
        {
            var tmp = Path.Combine(_dir, "sha-" + Guid.NewGuid().ToString("N"));
            File.WriteAllBytes(tmp, Encoding.ASCII.GetBytes(text));
            try { return RepoSync.GitBlobSha(tmp); } finally { File.Delete(tmp); }
        }

        [TestMethod]
        public void GitBlobSha_IsGitsOwnHash()
        {
            // `printf 'hello\n' | git hash-object --stdin` and the well-known hash of the empty blob
            Assert.AreEqual("ce013625030ba8dba906f756967f9e9ca394464a", RepoSync.GitBlobSha(Put("hello.txt", "hello\n")));
            Assert.AreEqual("e69de29bb2d1d6434b8b29ae775ad8c2e48c5391", RepoSync.GitBlobSha(Put("empty.txt", "")));
        }

        [TestMethod]
        public void Plan_DownloadsOnlyWhatIsMissingOrChanged()
        {
            Put("vanatunes.lua", "old code");
            Put("music/one.mp3", "song one");
            var plan = RepoSync.Make(new[]
            {
                Remote("vanatunes.lua", "new code"),      // same length, different content: the hash catches it
                Remote("music/one.mp3", "song one"),      // already here
                Remote("music/two.mp3", "song two"),      // new
            }, _dir);

            CollectionAssert.AreEquivalent(new[] { "vanatunes.lua", "music/two.mp3" }, plan.Download.Select(f => f.Rel).ToList());
            CollectionAssert.AreEquivalent(new[] { "music/one.mp3" }, plan.Keep.Select(f => f.Rel).ToList());
            Assert.AreEqual(0, plan.Delete.Count);
        }

        [TestMethod]
        public void Plan_RemovesOnlyWhatTheLauncherInstalledAndTheRepoDropped()
        {
            Put("music/one.mp3", "song one");
            Put("music/gone.mp3", "pulled from the playlist");
            Put("settings.json", "the addon wrote this beside itself");      // never in any manifest
            RepoSync.WriteManifest(_dir, new[] { "music/one.mp3", "music/gone.mp3" });

            var plan = RepoSync.Make(new[] { Remote("music/one.mp3", "song one") }, _dir);

            CollectionAssert.AreEquivalent(new[] { "music/gone.mp3" }, plan.Delete);
            Assert.IsTrue(File.Exists(RepoSync.LocalPath(_dir, "settings.json")));
        }

        [TestMethod]
        public void Plan_WithNoManifestRemovesNothing()
        {
            Put("music/mine.mp3", "put here by hand");
            var plan = RepoSync.Make(new[] { Remote("vanatunes.lua", "code") }, _dir);
            Assert.AreEqual(0, plan.Delete.Count);
        }

        [TestMethod]
        public void UnsafePathsAreIgnored()
        {
            Assert.IsFalse(RepoSync.IsSafeRel("../outside.txt"));
            Assert.IsFalse(RepoSync.IsSafeRel("music/../../outside.txt"));
            Assert.IsFalse(RepoSync.IsSafeRel(@"C:\Windows\x.dll"));
            Assert.IsFalse(RepoSync.IsSafeRel(""));
            Assert.IsTrue(RepoSync.IsSafeRel("music/songs go here.txt"));

            RepoSync.WriteManifest(_dir, new[] { "../outside.txt" });
            var plan = RepoSync.Make(new[] { new RepoFile { Rel = "../evil.txt", Url = "x", Sha = "0", Size = 1 } }, _dir);
            Assert.AreEqual(0, plan.Download.Count);
            Assert.AreEqual(0, plan.Delete.Count);
        }

        [TestMethod]
        public void ParseFolderListing_ReadsFilesHashesSizesAndFolders()
        {
            const string json = @"[
  { ""name"": ""README.md"", ""type"": ""file"", ""sha"": ""abc"", ""size"": 12, ""download_url"": ""https://raw.example/README.md"" },
  { ""name"": ""music"", ""type"": ""dir"", ""sha"": ""def"", ""size"": 0, ""download_url"": null },
  { ""name"": ""vanatunes.lua"", ""type"": ""file"", ""sha"": ""123"", ""size"": 4096, ""download_url"": ""https://raw.example/vanatunes.lua"" }
]";
            var files = Downloader.ParseFolderListing(json, "vanatunes", out var folders);
            CollectionAssert.AreEqual(new[] { "music" }, folders);
            CollectionAssert.AreEqual(new[] { "vanatunes/README.md", "vanatunes/vanatunes.lua" }, files.Select(f => f.Rel).ToList());
            Assert.AreEqual("123", files[1].Sha);
            Assert.AreEqual(4096, files[1].Size);
        }

        private const string TreeJson = @"{ ""truncated"": false, ""tree"": [
 { ""path"": ""addons/one"", ""type"": ""tree"", ""mode"": ""040000"" },
 { ""path"": ""addons/one/one.lua"", ""type"": ""blob"", ""mode"": ""100644"", ""sha"": ""ce013625030ba8dba906f756967f9e9ca394464a"", ""size"": 6 },
 { ""path"": ""addons/one/data/nested #1.lua"", ""type"": ""blob"", ""mode"": ""100644"", ""sha"": ""ce013625030ba8dba906f756967f9e9ca394464a"", ""size"": 6 },
 { ""path"": ""addons/two/two.lua"", ""type"": ""blob"", ""mode"": ""100644"", ""sha"": ""ce013625030ba8dba906f756967f9e9ca394464a"", ""size"": 6 },
 { ""path"": ""addons/one-more/other.lua"", ""type"": ""blob"", ""mode"": ""100644"", ""sha"": ""ce013625030ba8dba906f756967f9e9ca394464a"", ""size"": 6 }
]}";

        private sealed class ScriptedHttp : HttpMessageHandler
        {
            public readonly List<string> Requests = new List<string>();
            public Func<HttpRequestMessage, HttpResponseMessage> Respond;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests.Add(request.RequestUri.AbsoluteUri);
                return Task.FromResult(Respond(request));
            }
        }

        private static HttpResponseMessage Ok(string text) =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text) };

        [TestMethod]
        public async Task RepoTree_OneLookupForMultipleFoldersAndCorrectRawUrls()
        {
            var handler = new ScriptedHttp { Respond = _ => Ok(TreeJson) };
            using (var http = new HttpClient(handler))
            {
                var downloader = new Downloader(http);
                var first = await downloader.ListRepoFolderAsync("VanaDreams/test", "addons/one", "main");
                var second = await downloader.ListRepoFolderAsync("VanaDreams/test", "addons/two", "main");
                CollectionAssert.AreEqual(new[] { "one.lua", "data/nested #1.lua" }, first.Select(f => f.Rel).ToList());
                Assert.AreEqual("ce013625030ba8dba906f756967f9e9ca394464a", first[0].Sha);
                Assert.AreEqual(6L, first[0].Size);
                Assert.AreEqual("https://raw.githubusercontent.com/VanaDreams/test/main/addons/one/data/nested%20%231.lua", first[1].Url);
                Assert.AreEqual("two.lua", second.Single().Rel);
                CollectionAssert.AreEqual(new[] { "https://api.github.com/repos/VanaDreams/test/git/trees/main?recursive=1" }, handler.Requests);
                await downloader.ListRepoFolderAsync("VanaDreams/test", "addons/one", "other");
                Assert.AreEqual(2, handler.Requests.Count);
            }
        }

        [TestMethod]
        public void RepoTree_RejectsIncompleteOrUnsupportedListings()
        {
            Assert.ThrowsException<InvalidDataException>(() =>
                Downloader.ParseTreeListing(TreeJson.Replace("false", "true"), "owner/repo", "addons/one", "main"));
            Assert.ThrowsException<InvalidDataException>(() =>
                Downloader.ParseTreeListing(TreeJson.Replace("100644", "120000"), "owner/repo", "addons/one", "main"));
            Assert.ThrowsException<InvalidDataException>(() =>
                Downloader.ParseTreeListing(TreeJson, "owner/repo", "missing", "main"));
        }

        [TestMethod]
        public async Task RepoTree_RateLimitDoesNotCacheFailureOrRetryAutomatically()
        {
            var handler = new ScriptedHttp();
            handler.Respond = _ =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.Forbidden);
                response.Headers.Add("X-RateLimit-Remaining", "0");
                response.Headers.Add("X-RateLimit-Reset", "1798603200");
                return response;
            };
            using (var http = new HttpClient(handler))
            {
                var downloader = new Downloader(http);
                var ex = await Assert.ThrowsExceptionAsync<HttpRequestException>(() =>
                    downloader.ListRepoFolderAsync("owner/repo", "addons/one", "main"));
                StringAssert.Contains(ex.Message, "GitHub is limiting");
                Assert.AreEqual(1, handler.Requests.Count);
                handler.Respond = _ => Ok(TreeJson);
                Assert.AreEqual(2, (await downloader.ListRepoFolderAsync("owner/repo", "addons/one", "main")).Count);
                Assert.AreEqual(2, handler.Requests.Count);
            }
        }

        [TestMethod]
        public void ConfigPath_DesktopTokenOrUnderAshita()
        {
            Assert.AreEqual(@"C:\Users\x\Desktop\Vanadreams Music\", CatalogItem.ResolveConfigPath(@"C:\Ashita", @"{desktop}\Vanadreams Music\", @"C:\Users\x\Desktop"));
            Assert.AreEqual(@"C:\Ashita\config\addons\x\", CatalogItem.ResolveConfigPath(@"C:\Ashita", @"config\addons\x\", @"C:\Users\x\Desktop"));
            Assert.IsNull(CatalogItem.ResolveConfigPath(@"C:\Ashita", null, @"C:\Users\x\Desktop"));
        }

        [TestMethod]
        public void OnByDefault_IsGivenOnceAndNeverAHeldBackItem()
        {
            var cat = Catalog.Parse(@"{ ""schema"": 1, ""items"": [
  { ""id"": ""vanatunes"", ""kind"": ""addon"", ""onByDefault"": true, ""source"": { ""type"": ""repo-folder"", ""repo"": ""VanaDreams/vanatunes"", ""path"": ""vanatunes"" }, ""install"": ""copy-to-addons"", ""load"": ""/addon load vanatunes"" },
  { ""id"": ""distance"", ""kind"": ""addon"", ""source"": { ""type"": ""bundled"" }, ""load"": ""/addon load distance"" },
  { ""id"": ""chatfix"", ""kind"": ""addon"", ""onByDefault"": true, ""heldBack"": ""wrong here"", ""source"": { ""type"": ""bundled"" }, ""load"": ""/addon load chatfix"" }
] }");
            Assert.IsTrue(cat.Find("vanatunes").OnByDefault);
            Assert.IsFalse(cat.Find("distance").OnByDefault);

            CollectionAssert.AreEqual(new[] { "vanatunes" }, AddonInstaller.DefaultsToGive(cat, new List<string>()).Select(i => i.Id).ToList());
            // given once already: the player may have unticked it since, and that sticks
            Assert.AreEqual(0, AddonInstaller.DefaultsToGive(cat, new List<string> { "VanaTunes" }).Count);
        }

        [TestMethod]
        public void OldEveryAddonList_IsTidiedButAHandPickedOneIsLeftAlone()
        {
            // a catalogue like the real one: Ashita's own addons plus some of ours
            var items = new List<string>
            {
                @"{ ""id"": ""vanatunes"", ""kind"": ""addon"", ""onByDefault"": true, ""source"": { ""type"": ""repo-folder"", ""repo"": ""VanaDreams/vanatunes"", ""path"": ""vanatunes"" }, ""install"": ""copy-to-addons"", ""load"": ""/addon load vanatunes"" }",
                @"{ ""id"": ""vanagear"", ""kind"": ""addon"", ""source"": { ""type"": ""repo-folder"", ""repo"": ""VanaDreams/vanadreams-launcher"", ""path"": ""addons/vanagear"" }, ""install"": ""copy-to-addons"", ""load"": ""/addon load vanagear"" }",
                @"{ ""id"": ""chatfix"", ""kind"": ""addon"", ""onByDefault"": true, ""heldBack"": ""wrong here"", ""source"": { ""type"": ""bundled"" }, ""load"": ""/addon load chatfix"" }",
            };
            var ashita = new List<string> { "crosshair", "chamcham", "ime", "activemon", "aspect", "distance" };
            for (var n = 0; ashita.Count < 86; n++) ashita.Add("bundled" + n);
            items.AddRange(ashita.Select(id => @"{ ""id"": """ + id + @""", ""kind"": ""addon"", ""source"": { ""type"": ""bundled"" }, ""load"": ""/addon load " + id + @""" }"));
            var cat = Catalog.Parse(@"{ ""schema"": 1, ""items"": [" + string.Join(",", items) + "] }");

            // what setup used to write: every Ashita addon, chatfix included, then the player added ours
            var old = new List<string>(ashita) { "chatfix", "vanatunes", "VanaGear", "gone-from-catalogue" };
            var tidied = AddonInstaller.TidyTickAll(cat, old);
            CollectionAssert.AreEqual(new[] { "vanatunes", "VanaGear", "gone-from-catalogue" }, tidied);

            // a list the player picked: a few of Ashita's own, kept as they are
            Assert.IsNull(AddonInstaller.TidyTickAll(cat, new List<string> { "distance", "chamcham", "vanagear" }));
            var justUnder = ashita.Take(AddonInstaller.TickAllThreshold - 1).ToList();
            Assert.IsNull(AddonInstaller.TidyTickAll(cat, justUnder));
            Assert.IsNotNull(AddonInstaller.TidyTickAll(cat, ashita.Take(AddonInstaller.TickAllThreshold).ToList()));
            Assert.IsNull(AddonInstaller.TidyTickAll(cat, null));
        }

        [TestMethod]
        public void InstalledRepoFolderAddons_AreUpdatedAtStartWhenTheCatalogueMovesOn()
        {
            var cat = Catalog.Parse(@"{ ""schema"": 1, ""items"": [
  { ""id"": ""vanatunes"", ""kind"": ""addon"", ""version"": ""0.3.1"", ""onByDefault"": true, ""source"": { ""type"": ""repo-folder"", ""repo"": ""VanaDreams/vanatunes"", ""path"": ""vanatunes"" }, ""install"": ""copy-to-addons"", ""load"": ""/addon load vanatunes"" },
  { ""id"": ""crafty"", ""kind"": ""addon"", ""version"": ""0.1.0"", ""source"": { ""type"": ""repo-folder"", ""repo"": ""VanaDreams/vanadreams-launcher"", ""path"": ""addons/crafty"" }, ""install"": ""copy-to-addons"", ""load"": ""/addon load crafty"" },
  { ""id"": ""oseem"", ""kind"": ""addon"", ""source"": { ""type"": ""repo-folder"", ""repo"": ""ThornyFFXI/Oseem"", ""path"": """" }, ""install"": ""copy-to-addons"", ""load"": ""/addon load oseem"" },
  { ""id"": ""chatfix"", ""kind"": ""addon"", ""version"": ""9"", ""heldBack"": ""wrong here"", ""source"": { ""type"": ""repo-folder"", ""repo"": ""x/y"", ""path"": ""chatfix"" }, ""install"": ""copy-to-addons"", ""load"": ""/addon load chatfix"" },
  { ""id"": ""bellhop"", ""kind"": ""plugin"", ""version"": ""1.22"", ""source"": { ""type"": ""github-release"", ""repo"": ""ThornyFFXI/Bellhop"", ""asset"": ""*.zip"" }, ""install"": ""unzip-to-root"", ""load"": ""/load bellhop"" }
] }");
            var installed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "VanaTunes", "0.3.0" },   // the crashing version: must be brought up, case-insensitively
                { "crafty", "0.1.0" },      // already current: left alone
                { "oseem", "2026-09-20" },  // no catalogue version: left to Reinstall
                { "chatfix", "1" },         // held back: never touched
                { "bellhop", "1.20" },      // a release archive, not a repo folder: the Addons page handles it
            };
            CollectionAssert.AreEqual(new[] { "vanatunes" }, AddonInstaller.InstalledToUpdate(cat, installed).Select(i => i.Id).ToList());
            // nothing installed yet, or nothing recorded: nothing to update (DefaultsToGive covers first installs)
            Assert.AreEqual(0, AddonInstaller.InstalledToUpdate(cat, new Dictionary<string, string>()).Count);
            Assert.AreEqual(0, AddonInstaller.InstalledToUpdate(cat, null).Count);
        }

        [TestMethod]
        public void Skipping_LeavesOutTheListedFilesAndTheInstallDropsOnesAnEarlierRunPutThere()
        {
            var remote = new List<RepoFile>
            {
                Remote("ROM/17/24.DAT", "map"),
                Remote("ROM/119/51.DAT", "old interface"),
                Remote("ROM/119/57.DAT", "icons"),
                Remote("ROM/0/12.DAT", "other"),
            };
            var kept = RepoSync.Skipping(remote, new[] { "rom/119/*" });   // case-insensitive, * runs across slashes
            CollectionAssert.AreEqual(new[] { "ROM/17/24.DAT", "ROM/0/12.DAT" }, kept.Select(f => f.Rel).ToList());
            Assert.AreEqual(4, RepoSync.Skipping(remote, null).Count);
            Assert.AreEqual(4, RepoSync.Skipping(remote, new string[0]).Count);
            Assert.AreEqual(3, RepoSync.Skipping(remote, new[] { "ROM/119/51.DAT" }).Count);   // an exact name works too
            Assert.AreEqual(4, RepoSync.Skipping(remote, new[] { "ROM/11" }).Count);          // no partial match

            // an earlier install that had the interface file: it is no longer listed, so Make removes it
            Put("ROM/119/51.DAT", "old interface");
            RepoSync.WriteManifest(_dir, remote.Select(f => f.Rel));
            var plan = RepoSync.Make(kept, _dir);
            CollectionAssert.AreEqual(new[] { "ROM/119/51.DAT" }, plan.Delete);
        }

        [TestMethod]
        public void TheCatalogueReadsAnEntrysSkipList()
        {
            var cat = Catalog.Parse(@"{ ""schema"": 1, ""items"": [
  { ""id"": ""xi-vision"", ""kind"": ""overlay"", ""source"": { ""type"": ""repo-folder"", ""repo"": ""Drauku/FFXI-Vision"", ""path"": ""FFXI-map-dats"", ""branch"": ""master"", ""skip"": [ ""ROM/119/*"" ] }, ""install"": ""pivot-overlay"" },
  { ""id"": ""crafty"", ""kind"": ""addon"", ""source"": { ""type"": ""repo-folder"", ""repo"": ""VanaDreams/vanadreams-launcher"", ""path"": ""addons/crafty"" }, ""install"": ""copy-to-addons"", ""load"": ""/addon load crafty"" }
] }");
            CollectionAssert.AreEqual(new[] { "ROM/119/*" }, cat.Find("xi-vision").Skip);
            Assert.AreEqual(InstallAction.PivotOverlay, cat.Find("xi-vision").Install);
            Assert.AreEqual(0, cat.Find("crafty").Skip.Count);
        }
    }
}
