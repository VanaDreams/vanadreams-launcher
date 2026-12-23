using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class ClientInstallTests
    {
        private const string Manifest = @"{
  ""schema"": 1, ""client_ver"": ""30260904_1"",
  ""create_dirs"": [""USER"", ""SYS"", ""TEMP""], ""viewer_create_dirs"": [""usr/all"", ""tmp""],
  ""chunks"": [
    { ""name"": ""base.zip"", ""size"": 100, ""sha256"": ""aa"", ""files"": 3, ""unpacked"": 300 },
    { ""name"": ""ROM-01.zip"", ""size"": 200, ""sha256"": ""bb"", ""files"": 5, ""unpacked"": 400 },
    { ""name"": ""pol-viewer.zip"", ""size"": 50, ""sha256"": ""cc"", ""files"": 2, ""unpacked"": 90, ""dest"": ""PlayOnlineViewer"" }
  ]
}";

        [TestMethod]
        public void Manifest_ReadsChunksAndWhereEachGoes()
        {
            var m = ClientManifest.Parse(Manifest);
            Assert.AreEqual("30260904_1", m.Version);
            Assert.AreEqual(3, m.Chunks.Count);
            Assert.AreEqual(350, m.TotalSize);
            Assert.AreEqual(790, m.TotalUnpacked);
            Assert.AreEqual("FINAL FANTASY XI", m.Chunks[0].Dest);   // no dest means the game folder
            Assert.AreEqual("PlayOnlineViewer", m.Chunks[2].Dest);
            CollectionAssert.AreEqual(new[] { "usr/all", "tmp" }, m.ViewerCreateDirs);
        }

        [TestMethod]
        public void Manifest_WithNoChunksIsRefused()
        {
            Assert.ThrowsException<InvalidDataException>(() => ClientManifest.Parse(@"{ ""client_ver"": ""30260904_1"", ""chunks"": [] }"));
        }

        [TestMethod]
        public void Record_AtTheTopOfADrive_GoesToTheLauncherDataFolder()
        {
            var data = Path.Combine(Path.GetTempPath(), "vdl-data-" + Guid.NewGuid().ToString("N"));
            var before = LauncherSettings.DataOverride;
            LauncherSettings.DataOverride = data;
            try
            {
                // 30 Oct 2026: a game installed into C:\ stopped on "Access to the path 'C:\.vanadreams-client.txt' is denied"
                foreach (var top in new[] { @"C:\", "C:", "c:/", " C:\\ " })
                {
                    Assert.IsTrue(ClientInstall.IsDriveTop(top), top);
                    Assert.AreEqual(Path.Combine(data, "client-record-C.txt"), ClientInstall.RecordPath(top), top);
                }
                Assert.AreEqual(Path.Combine(data, "client-record-D.txt"), ClientInstall.RecordPath(@"D:\"));
                foreach (var folder in new[] { @"C:\Games\Vanadreams", @"D:\FFXI", "", null })
                    Assert.IsFalse(ClientInstall.IsDriveTop(folder), folder ?? "null");
                Assert.AreEqual(Path.Combine(@"C:\Games\Vanadreams", ClientInstall.RecordName), ClientInstall.RecordPath(@"C:\Games\Vanadreams"));

                // what was recorded there is read back for that drive
                Directory.CreateDirectory(data);
                File.WriteAllLines(Path.Combine(data, "client-record-C.txt"), new[] { "30260904_1 base.zip aa" });
                var m = ClientManifest.Parse(Manifest);
                var left = ClientInstall.Remaining(m, ClientInstall.Done(@"C:\", m.Version)).Select(c => c.Name).ToList();
                CollectionAssert.AreEqual(new[] { "ROM-01.zip", "pol-viewer.zip" }, left);
            }
            finally
            {
                LauncherSettings.DataOverride = before;
                if (Directory.Exists(data)) Directory.Delete(data, true);
            }
        }

        [TestMethod]
        public void Remaining_SkipsWhatTheRecordSaysIsDone_ButOnlyWithTheSameHash()
        {
            var root = Path.Combine(Path.GetTempPath(), "vdl-client-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                File.WriteAllLines(Path.Combine(root, ClientInstall.RecordName), new[]
                {
                    "30260904_1 base.zip aa",      // done
                    "30260904_1 ROM-01.zip old",   // an older copy of this zip: not done
                    "30260805_0 pol-viewer.zip cc" // another version: not done
                });
                var m = ClientManifest.Parse(Manifest);
                var left = ClientInstall.Remaining(m, ClientInstall.Done(root, m.Version)).Select(c => c.Name).ToList();
                CollectionAssert.AreEqual(new[] { "ROM-01.zip", "pol-viewer.zip" }, left);
            }
            finally { Directory.Delete(root, true); }
        }

        private const string LooksManifest = @"{
  ""client_ver"": ""30260904_1"",
  ""chunks"": [
    { ""name"": ""base.zip"", ""size"": 100, ""sha256"": ""aa"" },
    { ""name"": ""looks-01.zip"", ""size"": 30, ""sha256"": ""dd"" },
    { ""name"": ""effects.zip"", ""size"": 5, ""sha256"": ""ee"", ""dest"": ""{ashita}/bootloader"" }
  ]
}";

        private static string TempDir()
        {
            var d = Path.Combine(Path.GetTempPath(), "vdl-client-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        [TestMethod]
        public void DestFolder_AshitaChunksGoUnderTheAshitaFolder()
        {
            var m = ClientManifest.Parse(LooksManifest);
            Assert.IsFalse(m.Chunks[1].ToAshita);
            Assert.IsTrue(m.Chunks[2].ToAshita);
            Assert.AreEqual(Path.Combine("G", "FINAL FANTASY XI"), ClientInstall.DestFolder(m.Chunks[1], "G", "A"));
            Assert.AreEqual(Path.Combine("A", "bootloader"), ClientInstall.DestFolder(m.Chunks[2], "G", "A"));
            Assert.IsNull(ClientInstall.DestFolder(m.Chunks[2], "G", null));   // no Ashita folder yet: wait
            Assert.AreEqual("A", ClientInstall.RecordFolder(m.Chunks[2], "G", "A"));
            var escape = new ClientChunk { Name = "x.zip", Dest = "{ashita}/../Windows" };
            Assert.ThrowsException<InvalidDataException>(() => ClientInstall.DestFolder(escape, "G", "A"));
        }

        [TestMethod]
        public void Updates_OffersOnlyNewParts_ToACopyInstalledFromThisVersion()
        {
            var game = TempDir(); var ashita = TempDir();
            try
            {
                var m = ClientManifest.Parse(LooksManifest);
                // installed before the looks were appended: only base.zip in the record
                File.WriteAllLines(Path.Combine(game, ClientInstall.RecordName), new[] { "30260904_1 base.zip aa" });
                CollectionAssert.AreEqual(new[] { "looks-01.zip", "effects.zip" }, ClientInstall.Updates(m, game, ashita).Select(c => c.Name).ToList());
                // with no Ashita folder the effects wait
                CollectionAssert.AreEqual(new[] { "looks-01.zip" }, ClientInstall.Updates(m, game, null).Select(c => c.Name).ToList());
                // the effects are recorded in the Ashita folder; a new Ashita folder gets them again
                File.AppendAllText(Path.Combine(game, ClientInstall.RecordName), "30260904_1 looks-01.zip dd\n");
                File.WriteAllLines(Path.Combine(ashita, ClientInstall.RecordName), new[] { "30260904_1 effects.zip ee" });
                Assert.AreEqual(0, ClientInstall.Updates(m, game, ashita).Count);
                var fresh = TempDir();
                try { CollectionAssert.AreEqual(new[] { "effects.zip" }, ClientInstall.Updates(m, game, fresh).Select(c => c.Name).ToList()); }
                finally { Directory.Delete(fresh, true); }
            }
            finally { Directory.Delete(game, true); Directory.Delete(ashita, true); }
        }

        [TestMethod]
        public void Updates_NothingForACopyThisVersionNeverInstalled()
        {
            var game = TempDir();
            try
            {
                var m = ClientManifest.Parse(LooksManifest);
                Assert.AreEqual(0, ClientInstall.Updates(m, game, null).Count);   // no record: not ours to patch
                File.WriteAllLines(Path.Combine(game, ClientInstall.RecordName), new[] { "30260805_0 base.zip aa" });
                Assert.AreEqual(0, ClientInstall.Updates(m, game, null).Count);   // older version: the version check's job
            }
            finally { Directory.Delete(game, true); }
        }

        [TestMethod]
        public void RegisterScript_WritesFoldersLanguageControllerAndAllNineServers()
        {
            var s = ClientInstall.RegisterScript(@"C:\Games\Vanadreams");
            StringAssert.Contains(s, @"/v 0001 /t REG_SZ /d ""C:\Games\Vanadreams\FINAL FANTASY XI\\"" /f /reg:32");
            StringAssert.Contains(s, @"/v 1000 /t REG_SZ /d ""C:\Games\Vanadreams\PlayOnlineViewer"" /f /reg:32");
            StringAssert.Contains(s, "/v Language /t REG_DWORD /d 1");
            // the controller is only added where the player has none
            StringAssert.Contains(s, @"reg query ""HKLM\SOFTWARE\PlayOnlineUS\SquareEnix\FinalFantasyXI"" /v padsin000 /reg:32 >nul 2>&1 || reg add");
            foreach (var dll in ClientInstall.ComServers) StringAssert.Contains(s, @"\SysWOW64\regsvr32.exe"" /s ""C:\Games\Vanadreams\" + dll + @"""");
            Assert.AreEqual(9, ClientInstall.ComServers.Length);
            StringAssert.Contains(s, "exit /b " + ClientInstall.RegisterSteps);
        }

        [TestMethod]
        public void RegisterScript_Japanese_WritesTheJapaneseKeyOnlyAndKeepsTheirSettings()
        {
            var s = ClientInstall.RegisterScript(@"C:\Games\JP", 0);
            StringAssert.Contains(s, @"reg add ""HKLM\SOFTWARE\PlayOnline\InstallFolder"" /v 0001 /t REG_SZ /d ""C:\Games\JP\FINAL FANTASY XI\\"" /f /reg:32 || exit /b 1");
            StringAssert.Contains(s, @"/v 1000 /t REG_SZ /d ""C:\Games\JP\PlayOnlineViewer"" /f /reg:32 || exit /b 2");
            StringAssert.Contains(s, @"reg query ""HKLM\SOFTWARE\PlayOnline\Square\PlayOnlineViewer\Settings"" /v Language /reg:32 >nul 2>&1 || reg add");
            Assert.IsFalse(s.Contains("PlayOnlineUS"));
            Assert.IsFalse(s.Contains("padsin000"));
            foreach (var dll in ClientInstall.ComServers) StringAssert.Contains(s, @"/s ""C:\Games\JP\" + dll + @"""");
            StringAssert.Contains(s, "exit /b " + ClientInstall.RegisterStepsFor(0));
            Assert.AreEqual(3 + ClientInstall.ComServers.Length, ClientInstall.RegisterStepsFor(0));
        }

        [TestMethod]
        public void RegisterScript_Japanese_OnlyThePartsTheLoaderUsesCanStopIt()
        {
            var lines = ClientInstall.RegisterScript(@"C:\Games\JP", 0).Split(new[] { "\r\n" }, StringSplitOptions.None);
            for (var i = 0; i < ClientInstall.ComServers.Length; i++)
            {
                var rel = ClientInstall.ComServers[i];
                var line = lines.Single(l => l.Contains(@"""C:\Games\JP\" + rel + @""""));
                // a part keeps its step number whether or not the ones before it can fail
                if (ClientInstall.LoaderNeeds.Contains(rel)) StringAssert.EndsWith(line, "|| exit /b " + (4 + i));
                else Assert.IsFalse(line.Contains("exit"), line);
            }
            Assert.IsTrue(ClientInstall.LoaderNeeds.All(ClientInstall.ComServers.Contains));
            Assert.IsFalse(ClientInstall.LoaderNeeds.Any(r => r.EndsWith("PolContents.dll")));
        }

        [TestMethod]
        public void RegisterScript_European_WritesTheEuropeanKeyWithoutALanguage()
        {
            var s = ClientInstall.RegisterScript(@"C:\Games\EU", 2);
            StringAssert.Contains(s, @"HKLM\SOFTWARE\PlayOnlineEU\InstallFolder");
            Assert.IsFalse(s.Contains("Language"));
            Assert.AreEqual(2 + ClientInstall.ComServers.Length, ClientInstall.RegisterStepsFor(2));
        }

        [TestMethod]
        public void LoaderCommand_Lang_ReadsTheLoadersFlag()
        {
            Assert.AreEqual(1, LoaderCommand.Parse("--server x").Lang);
            Assert.AreEqual(0, LoaderCommand.Parse("--server x --lang JP").Lang);
            Assert.AreEqual(0, LoaderCommand.Parse("--lang jp --hairpin").Lang);
            Assert.AreEqual(0, LoaderCommand.Parse("--lang 0").Lang);
            Assert.AreEqual(2, LoaderCommand.Parse("--lang EU").Lang);
            Assert.AreEqual(1, LoaderCommand.Parse("--lang US").Lang);
            Assert.AreEqual(1, LoaderCommand.Parse("--lang").Lang);
            Assert.AreEqual("--lang JP", LoaderCommand.Parse("--server x --lang JP").Extra);   // kept for the loader
        }

        [TestMethod]
        public void RegisterScript_AddsRetailPlayOnlineSettingsOnlyWhereMissing()
        {
            var s = ClientInstall.RegisterScript(@"C:\Games\Vanadreams");
            foreach (var v in ClientInstall.RetailDefaults)
                StringAssert.Contains(s, $@"reg query ""{v[0]}"" /v {v[1]} /reg:32 >nul 2>&1 || reg add ""{v[0]}"" /v {v[1]} /t {v[2]}");
            StringAssert.Contains(s, @"/v CommonFilesFolder /t REG_SZ /d ""C:\Program Files\Common Files\\"" /f");
            StringAssert.Matches(s, new System.Text.RegularExpressions.Regex(@"Interface"" /v 1000 /t REG_SZ /d ""[0-9A-F]{8}"" /f"));
            StringAssert.Contains(s, @"Product"" /v 0001 /t REG_BINARY /f /reg:32");
            Assert.IsFalse(s.Contains("SPS"), "sign-in data is never written");
            StringAssert.Contains(s, "exit /b " + ClientInstall.RegisterSteps);
        }

        private static Registration Ours() => new Registration
        {
            GameFolder = @"C:\Games\Vanadreams\FINAL FANTASY XI\",
            ViewerFolder = @"C:\Games\Vanadreams\PlayOnlineViewer",
            FfxiDll = @"C:\Games\Vanadreams\FINAL FANTASY XI\FFXi.dll",
            PolcoreDll = @"C:\Games\Vanadreams\PlayOnlineViewer\viewer\com\polcore.dll",
        };

        [TestMethod]
        public void PointsAt_IsTrueOnlyWhenBothFoldersAndBothDllsAreOurs()
        {
            const string root = @"C:\Games\Vanadreams";
            const string old = @"C:\Program Files (x86)\PlayOnline\SquareEnix";
            Assert.IsTrue(ClientInstall.PointsAt(Ours(), root));

            var r = Ours(); r.GameFolder = old + @"\FINAL FANTASY XI\";
            Assert.IsFalse(ClientInstall.PointsAt(r, root));

            r = Ours(); r.ViewerFolder = old + @"\PlayOnlineViewer";
            Assert.IsFalse(ClientInstall.PointsAt(r, root));

            // folders right, the game's DLL still the old install's: the old game would run
            r = Ours(); r.FfxiDll = old + @"\FINAL FANTASY XI\FFXi.dll";
            Assert.IsFalse(ClientInstall.PointsAt(r, root));
            StringAssert.Contains(ClientInstall.FirstStray(r, root), "FFXi.dll");

            r = Ours(); r.PolcoreDll = null;
            Assert.IsFalse(ClientInstall.PointsAt(r, root));
        }

        [TestMethod]
        public void PointsAt_IgnoresCaseAndTrailingSlashes()
        {
            var r = new Registration
            {
                GameFolder = @"c:\games\vanadreams\final fantasy xi",
                ViewerFolder = @"C:\Games\Vanadreams\PlayOnlineViewer\",
                FfxiDll = @"c:\games\vanadreams\FINAL FANTASY XI\ffxi.dll",
                PolcoreDll = @"C:\GAMES\VANADREAMS\PlayOnlineViewer\viewer\com\polcore.dll",
            };
            Assert.IsTrue(ClientInstall.PointsAt(r, @"C:\Games\Vanadreams\"));
        }

        [TestMethod]
        public void PointsAt_IsNotFooledByAFolderWithTheSameStart()
        {
            var r = Ours();
            r.FfxiDll = @"C:\Games\Vanadreams\FINAL FANTASY XI old\FFXi.dll";
            Assert.IsFalse(ClientInstall.PointsAt(r, @"C:\Games\Vanadreams"));
        }

        [TestMethod]
        public void ReadRegistration_ReadsWhatThisPcHoldsWithoutThrowing()
        {
            var r = ClientInstall.ReadRegistration();
            Assert.IsNotNull(r);
            // a PC with the game registered names FFXi.dll under the class xiloader asks for
            if (r.FfxiDll != null) StringAssert.EndsWith(r.FfxiDll.ToLowerInvariant(), "ffxi.dll");
        }
    }
}
