using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class MultiClientTests
    {
        private string dir;
        [TestInitialize] public void Start() => dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "vd-isolated-" + Guid.NewGuid().ToString("N"))).FullName;
        [TestCleanup] public void End() => Directory.Delete(dir, true);

        [TestMethod]
        public void TwoOtherServersKeepDifferentClientVersionsAndOwnStartupScripts()
        {
            var store = new ProfileStore(dir);
            Directory.CreateDirectory(store.BootDir);
            foreach (var version in new[] { "30240901_0", "30251101_1" })
            {
                var folder = Directory.CreateDirectory(ClientInstall.GameFolder(Path.Combine(dir, version))).FullName;
                File.WriteAllText(Path.Combine(folder, "patch.cfg"), version + "\n");
                File.WriteAllText(store.PathFor(version), "[ashita.launcher]\nname=" + version + "\ngame=" + Profile.EscapePath(folder) +
                    "\n[ashita.boot]\ncommand=--server realm" + version + ".example\nscript=custom.txt\n");
            }
            var profiles = store.LoadAll();
            var rows = InstallationSafety.OtherVersions(profiles, root => ClientVersion.ReadInstalled(ClientInstall.GameFolder(root)));
            Assert.AreEqual(2, rows.Length);
            foreach (var p in profiles)
            {
                Assert.IsFalse(p.IsVanadreams);
                Assert.IsFalse(p.IsRetail);
                Assert.IsTrue(rows.Contains(p.Name + " · " + p.Name));
                Assert.AreEqual("custom.txt", p.Script);
            }
        }

        [TestMethod]
        public void RetailKeepsEnabledCaptureWithoutRunningSharedStartup()
        {
            var scripts = Directory.CreateDirectory(Path.Combine(dir, "scripts")).FullName;
            var shared = Path.Combine(scripts, "vanadreams.txt");
            const string original = "/load addons\n/addon load charcapture\n/exec private-server.txt";
            File.WriteAllText(shared, original);
            var ini = IniFile.FromText("[ashita.boot]\nscript=vanadreams.txt");
            ScriptWriter.PrepareRetail(ini, dir);
            var file = Path.Combine(scripts, ini.Get("ashita.boot", "script", ""));
            CollectionAssert.AreEqual(new[] { "/load addons", "/addon load charcapture" }, File.ReadAllLines(file));
            Assert.AreEqual(original, File.ReadAllText(shared));
            ini.Set("ashita.boot", "script", "mine.txt");
            ScriptWriter.PrepareRetail(ini, dir);
            Assert.AreEqual("mine.txt", ini.Get("ashita.boot", "script", ""));
        }

        [TestMethod]
        public void SameCharacterIdAndTimestampDoNotShareBackups()
        {
            var now = DateTime.Now;
            var backup = Path.Combine(dir, "backup");
            var archives = new System.Collections.Generic.List<string>();
            foreach (var client in new[] { "main", "retail", "other" })
            {
                var game = ClientInstall.GameFolder(Path.Combine(dir, client));
                var user = Directory.CreateDirectory(Path.Combine(game, "USER", "0001")).FullName;
                var macro = Path.Combine(user, "mcr.ttl");
                File.WriteAllText(macro, client.Substring(0, 1));
                File.SetLastWriteTime(macro, now);
                var folder = UserFolderBackup.FolderFor(backup, game, client == "main");
                if (client == "main") Assert.AreEqual(backup, folder);
                archives.Add(UserFolderBackup.Take(game, folder, now));
                Assert.AreEqual(client.Substring(0, 1), File.ReadAllText(macro));
            }
            Assert.AreEqual(3, archives.Distinct().Count());
            Assert.IsTrue(archives.All(File.Exists));
        }

        [TestMethod]
        public async System.Threading.Tasks.Task CachedPatchUpdatesOnlyDedicatedCopyAndDoesNotMigrateUser()
        {
            var root = Path.Combine(dir, "vd");
            var retail = Path.Combine(dir, "retail");
            var era = Path.Combine(dir, "era");
            foreach (var install in new[] { root, retail, era })
            {
                var game = Directory.CreateDirectory(ClientInstall.GameFolder(install)).FullName;
                File.WriteAllText(Path.Combine(game, "patch.cfg"), "30240901_0");
                File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(game, "USER")).FullName, "macro"), install);
            }
            var protectedRoots = new [] { retail, era };
            Assert.IsTrue(InstallationSafety.Separate(root, protectedRoots, true));
            foreach (var other in protectedRoots) Assert.IsFalse(InstallationSafety.Separate(other, protectedRoots, true));
            var m = new ClientManifest { Version = "30260904_1" };
            var zip = Path.Combine(Directory.CreateDirectory(Path.Combine(dir, "client", m.Version)).FullName, "sample.zip");
            using (var archive = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
            using (var writer = new StreamWriter(archive.CreateEntry("patch.cfg").Open())) writer.Write(m.Version);
            m.Chunks.Add(new ClientChunk { Name = "sample.zip", Size = new FileInfo(zip).Length, Sha256 = ClientInstall.Sha256Of(zip) });
            await ClientInstall.InstallFilesAsync(new Downloader(), m, root, dir, null, System.Threading.CancellationToken.None);
            foreach (var install in new[] { root, retail, era })
            {
                var game = ClientInstall.GameFolder(install);
                Assert.AreEqual(install == root ? m.Version : "30240901_0", ClientVersion.ReadInstalled(game));
                Assert.AreEqual(install, File.ReadAllText(Path.Combine(game, "USER", "macro")));
            }
        }

        [TestMethod]
        public void DriveRootGameAllowsDistinctSiblingButProtectsActualData()
        {
            var root = Path.GetPathRoot(dir);
            Assert.IsTrue(RetailClientIsolation.IsSeparate(root, dir));
            Assert.IsFalse(RetailClientIsolation.IsSeparate(root, Path.Combine(ClientInstall.GameFolder(root), "nested")));
        }
    }
}
