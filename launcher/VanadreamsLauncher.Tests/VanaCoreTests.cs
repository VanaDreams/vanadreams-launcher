using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    /// <summary>VanaCore as the second way to play (VL-21), against the agreed examples in launcher\contracts\vanacore.</summary>
    [TestClass]
    public class VanaCoreTests
    {
        private string _dir;

        [TestInitialize]
        public void Init()
        {
            _dir = Path.Combine(Path.GetTempPath(), "vdl-vanacore-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TestCleanup]
        public void Clean() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

        private static string Contract(string name) => File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Contracts", "vanacore", name));

        private static Profile Sample() => new Profile
        {
            Path = @"D:\Ashita\config\boot\Ferrin.ini",
            Client = "vanacore",
            Command = new LoaderCommand { Server = "vanadreams.online", User = "someone", Password = "secret" },
            Mode = WindowMode.Windowed, Width = 1600, Height = 900, MenuWidth = 1600, MenuHeight = 900,
        };

        private string Put(string relative, string text)
        {
            var path = Path.Combine(_dir, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
            return path;
        }

        [TestMethod]
        public void Catalogue_entry_is_read_and_an_incomplete_or_unofficial_one_is_ignored()
        {
            var text = Contract("catalog.json");
            var release = Catalog.Parse(text).VanaCore;
            Assert.IsTrue(release.Enabled);
            Assert.AreEqual("0.9.117", release.Version);
            Assert.AreEqual(109759883, release.Size);
            Assert.IsFalse(Catalog.Parse(text.Replace("\"enabled\": true", "\"enabled\": false")).VanaCore.Enabled);
            Assert.IsNull(Catalog.Parse(text.Replace("github.com/CatsAndBoats", "example.com/CatsAndBoats")).VanaCore);
            Assert.IsNull(Catalog.Parse(text.Replace("0d30c680", "")).VanaCore);
            Assert.IsNull(Catalog.Parse("{ \"schema\": 1, \"items\": [] }").VanaCore);
        }

        [TestMethod]
        public void New_settings_match_the_contract_and_never_hold_the_login()
        {
            var ini = new IniFile();
            VanaCore.ApplySettings(ini, true, Sample(), @"D:\VanaDreams", @"D:\Ashita\polplugins\DATs", new[] { "vanadreams-looks", "vanadreams-text" });
            var expected = IniFile.FromText(Contract("settings.ini"));
            foreach (var section in new[] { "client", "server", "mcp", "pivot", "pivot.order", "ffxi" })
                CollectionAssert.AreEquivalent(expected.Section(section).ToList(), ini.Section(section).ToList(), section);
            Assert.IsFalse(string.Join("\n", ini.Lines).Contains("secret"));
            Assert.IsFalse(string.Join("\n", ini.Lines).Contains("someone"));
        }

        [TestMethod]
        public void Later_plays_change_only_the_launchers_lines()
        {
            var ini = IniFile.FromText("; mine\r\n[ffxi]\r\nmode = 3\r\n[graphics]\r\nshadows = 2\r\n[mcp]\r\navailable = 1\r\nenabled = 1\r\nport = 5\r\n[server]\r\npassword = old\r\n[pivot.order]\r\n0 = a\r\n1 = b\r\n2 = c\r\n");
            VanaCore.ApplySettings(ini, false, Sample(), @"D:\VanaDreams", @"D:\Packs", new[] { "only" });
            Assert.AreEqual("3", ini.Get("ffxi", "mode"));
            Assert.IsFalse(ini.Has("ffxi", "resolution.game"));
            Assert.AreEqual("2", ini.Get("graphics", "shadows"));
            Assert.AreEqual("5", ini.Get("mcp", "port"));
            Assert.AreEqual("0", ini.Get("mcp", "available"));
            Assert.AreEqual("0", ini.Get("mcp", "enabled"));
            Assert.IsFalse(ini.Has("server", "password"));
            Assert.AreEqual("only", ini.Section("pivot.order").Single().Value);
            Assert.AreEqual("; mine", ini.Lines[0]);
        }

        [TestMethod]
        public void Packs_follow_Ashitas_list_only_while_the_profile_loads_them()
        {
            Put(@"config\pivot\pivot.ini", "[overlays]\r\n0 = first\r\n1 = second\r\n");
            Directory.CreateDirectory(Path.Combine(_dir, @"polplugins\DATs\first"));
            Directory.CreateDirectory(Path.Combine(_dir, @"polplugins\DATs\second"));
            var profile = Sample();
            Assert.AreEqual(0, VanaCore.Packs(_dir, profile, _dir).Count);
            profile.PolPlugins["pivot"] = true;
            CollectionAssert.AreEqual(PivotConfig.ReadOverlays(_dir), VanaCore.Packs(_dir, profile, _dir));
            Assert.AreEqual("first", VanaCore.Packs(_dir, profile, _dir)[0]);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CommandLineToArgvW(string line, out int count);

        [TestMethod]
        public void A_password_with_spaces_quotes_and_slashes_reaches_VanaCore_unchanged()
        {
            foreach (var password in new[] { "plain", "two words", "a\"b", @"ends\", @"x\\""y", "" })
            {
                int n;
                var list = CommandLineToArgvW("VanaCore.exe " + VanaCore.Arguments("host", "me", password, @"C:\a b\c.ini"), out n);
                var args = Enumerable.Range(0, n).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(list, i * IntPtr.Size))).ToList();
                CollectionAssert.AreEqual(new[] { "VanaCore.exe", "--server", "host", "--user", "me", "--password", password, "--ini", @"C:\a b\c.ini" }, args);
            }
        }

        [TestMethod]
        public void Every_way_it_can_end_has_its_own_words_in_both_languages()
        {
            Assert.AreEqual(VanaCoreOutcome.LoginRefused, VanaCore.OutcomeOf(3));
            Assert.AreEqual(VanaCoreOutcome.ServerUnreachable, VanaCore.OutcomeOf(4));
            Assert.AreEqual(VanaCoreOutcome.GameFiles, VanaCore.OutcomeOf(5));
            Assert.AreEqual(VanaCoreOutcome.DidNotOpen, VanaCore.OutcomeOf(1));
            Assert.IsNull(VanaCore.Sentence(VanaCoreOutcome.GameOpened));
            var said = new List<string> { VanaCore.FirstTime, VanaCore.WrongFile, VanaCore.SwitchedOff, VanaCore.CloseFirst, VanaCore.NeedsLogin, VanaCore.OwnAddons };
            foreach (VanaCoreOutcome o in Enum.GetValues(typeof(VanaCoreOutcome))) if (o != VanaCoreOutcome.GameOpened) said.Add(VanaCore.Sentence(o));
            foreach (var s in said) Assert.AreNotEqual(s, UiText.Translate(s, "ja"), s);
        }

        [TestMethod]
        public void A_profile_starts_on_Ashita_and_only_a_Vanadreams_one_can_use_VanaCore()
        {
            var path = Put("one.ini", "[ashita.launcher]\r\nname = One\r\n[ashita.boot]\r\ncommand = --server vanadreams.online\r\n");
            var p = Profile.Load(path);
            Assert.IsNull(OtherClient.For(p));
            p.Save();
            Assert.IsFalse(File.ReadAllText(path).Contains("client"), "an Ashita profile's file is left as it was");
            p.Client = VanaCore.ClientId;
            p.Save();
            Assert.IsNotNull(OtherClient.For(Profile.Load(path)));
            Assert.IsNull(OtherClient.For(new Profile { Client = "vanacore", Command = new LoaderCommand { Server = "elsewhere.example" } }));
        }

        private ClientRelease Release(string version, params string[] files)
        {
            var downloads = Path.Combine(_dir, "downloads");
            Directory.CreateDirectory(downloads);
            var zip = Path.Combine(downloads, "VanaCore-" + version + ".zip");
            using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
                foreach (var f in files)
                    using (var w = new StreamWriter(z.CreateEntry("VanaCore/" + f).Open())) w.Write(version);
            return new ClientRelease { Enabled = true, Version = version, Url = VanaCore.OfficialReleases + "x.zip", Size = new FileInfo(zip).Length, Sha256 = ClientInstall.Sha256Of(zip) };
        }

        [TestMethod]
        public async Task Install_and_update_keep_the_players_files_and_remove_is_limited_to_its_folder()
        {
            var root = Path.Combine(_dir, "VanaCore");
            var files = new[] { "VanaCore.exe", "VanaCore.Core.dll", "LuaCore.dll", "scripts/boot.txt" };
            await VanaCore.InstallAsync(null, Path.Combine(_dir, "downloads"), root, Release("1.0", files));
            Assert.AreEqual("1.0", VanaCore.InstalledVersion(root));
            Put(@"VanaCore\scripts\boot.txt", "my addons");
            Put(@"VanaCore\vanadreams.Ferrin.ini", "my settings");
            await VanaCore.InstallAsync(null, Path.Combine(_dir, "downloads"), root, Release("1.1", files));
            Assert.AreEqual("1.1", VanaCore.InstalledVersion(root));
            Assert.AreEqual("1.1", File.ReadAllText(VanaCore.Exe(root)));
            Assert.AreEqual("my addons", File.ReadAllText(Path.Combine(root, "scripts", "boot.txt")));
            Assert.AreEqual("my settings", File.ReadAllText(Path.Combine(root, "vanadreams.Ferrin.ini")));
            Assert.IsFalse(Directory.Exists(root + ".new"));
            using (File.Open(VanaCore.Exe(root), FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.IsTrue(VanaCore.IsRunning(root));
            Assert.IsFalse(VanaCore.IsRunning(root));
            File.Delete(Path.Combine(root, "LuaCore.dll"));
            Assert.IsNull(VanaCore.InstalledVersion(root), "a file antivirus took means it is fetched again");
            Assert.ThrowsException<InvalidOperationException>(() => VanaCore.Remove(Path.Combine(_dir, "downloads")));
        }

        private static Catalog Addons() => Catalog.Parse(@"{ ""schema"": 1, ""items"": [
            { ""id"": ""one"", ""kind"": ""addon"", ""load"": ""/addon load one"", ""vanacore"": true, ""source"": { ""type"": ""repo-folder"" } },
            { ""id"": ""two"", ""kind"": ""addon"", ""load"": ""/addon load two"", ""vanacore"": true, ""source"": { ""type"": ""repo-folder"" } },
            { ""id"": ""untried"", ""kind"": ""addon"", ""load"": ""/addon load untried"", ""source"": { ""type"": ""repo-folder"" } } ] }");

        [TestMethod]
        public void Ticked_addons_that_were_tried_go_to_VanaCore_and_are_kept_up_to_date()
        {
            var ashita = Path.Combine(_dir, "ashita");
            var root = Path.Combine(_dir, "VanaCore");
            var there = Path.Combine(root, @"addons\ashita\one");
            foreach (var name in new[] { "one", "two", "untried" }) Put(@"ashita\addons\" + name + @"\" + name + ".lua", "1");
            Put(@"ashita\addons\one\old.lua", "1");
            RepoSync.WriteManifest(Path.Combine(ashita, @"addons\one"), new[] { "one.lua", "old.lua" });
            Put(@"ashita\addons\one\players.txt", "theirs");
            var boot = Put(@"VanaCore\scripts\boot.txt", "# mine\n/addon load freecam vanacore");

            VanaCoreAddons.Apply(root, ashita, Addons(), new[] { "one", "untried" });
            Assert.AreEqual("# mine\n/addon load freecam vanacore\r\n/addon load one ashita\r\n", File.ReadAllText(boot));
            Assert.AreEqual("1", File.ReadAllText(Path.Combine(there, "one.lua")));
            Assert.IsFalse(File.Exists(Path.Combine(there, "players.txt")));
            Assert.IsFalse(Directory.Exists(Path.Combine(root, @"addons\ashita\two")));
            Assert.IsFalse(Directory.Exists(Path.Combine(root, @"addons\ashita\untried")));

            Put(@"ashita\addons\one\one.lua", "2");
            File.Delete(Path.Combine(ashita, @"addons\one\old.lua"));
            RepoSync.WriteManifest(Path.Combine(ashita, @"addons\one"), new[] { "one.lua" });
            Put(@"VanaCore\addons\ashita\one\settings.lua", "set in VanaCore");
            VanaCoreAddons.Apply(root, ashita, Addons(), new[] { "one" });
            Assert.AreEqual("2", File.ReadAllText(Path.Combine(there, "one.lua")));
            Assert.IsFalse(File.Exists(Path.Combine(there, "old.lua")));
            Assert.AreEqual("set in VanaCore", File.ReadAllText(Path.Combine(there, "settings.lua")));
        }

        [TestMethod]
        public void VanaCores_start_list_follows_new_ticks_and_leaves_the_players_choices()
        {
            var ashita = Path.Combine(_dir, "ashita");
            var root = Path.Combine(_dir, "VanaCore");
            foreach (var name in new[] { "one", "two" }) Put(@"ashita\addons\" + name + @"\" + name + ".lua", "1");
            var boot = Put(@"VanaCore\scripts\boot.txt", "# caf\u00e9\r\n//addon load two ashita\r\n");

            VanaCoreAddons.Apply(root, ashita, Addons(), new string[0]);
            Assert.AreEqual("# caf\u00e9\r\n//addon load two ashita\r\n", File.ReadAllText(boot), "a line the player made stays without a tick");

            VanaCoreAddons.Apply(root, ashita, Addons(), new[] { "one", "two" });
            Assert.AreEqual("# caf\u00e9\r\n//addon load two ashita\r\n/addon load one ashita\r\n", File.ReadAllText(boot));

            File.WriteAllText(boot, "# caf\u00e9\r\n");   // both switched off in the game
            VanaCoreAddons.Apply(root, ashita, Addons(), new[] { "one", "two" });
            Assert.AreEqual("# caf\u00e9\r\n", File.ReadAllText(boot));

            VanaCoreAddons.Apply(root, ashita, Addons(), new[] { "two" });
            VanaCoreAddons.Apply(root, ashita, Addons(), new[] { "one", "two" });
            Assert.AreEqual("# caf\u00e9\r\n/addon load one ashita\r\n", File.ReadAllText(boot), "ticked again");

            VanaCoreAddons.Apply(root, ashita, Addons(), new string[0]);
            Assert.AreEqual("# caf\u00e9\r\n", File.ReadAllText(boot));
            Assert.IsTrue(File.Exists(Path.Combine(root, @"addons\ashita\one\one.lua")), "unticking only stops it loading");
            Assert.AreEqual("/addon load b ashita\r\n# a\r\n", VanaCoreAddons.RemoveLine("/addon load a b ashita\r\n# a\r\n", "A"));
        }

        [TestMethod]
        public void Banned_addons_are_found_in_each_of_VanaCores_folders_and_moved_out()
        {
            const string auto = "ashita.events.register('packet_in','x',function() if player.tp >= 1000 then AshitaCore:GetChatManager():QueueCommand(1, '/ws \"Savage Blade\" <t>') end end)";
            int at;
            Assert.IsNotNull(AddonGuard.Check(auto, out at), "the sample must be one the guard already blocks");
            Put(@"addons\ashita\casper2\casper2.lua", "-- x");
            Put(@"addons\windower\AutoWS\AutoWS.lua", "-- x");
            Put(@"addons\windower\libs\a.lua", auto);
            Put(@"addons\vanacore\renamed\renamed.lua", auto);
            Put(@"addons\ashita\distance\distance.lua", "-- fine");
            Put(@"addons\windower\gearswap\gearswap.lua", "-- fine");
            Put(@"addons\windower\gearswap\data\WAR.lua", auto);
            Put(@"config\addons\luashitacast\Ferrin_1\WAR.lua", auto);
            Put(@"plugins\windower\AutoWS.dll", "x");
            var found = AddonGuard.ScanVanaCore(_dir);
            CollectionAssert.AreEquivalent(new[] { "casper2", "AutoWS", "renamed", "WAR.lua", "WAR.lua", "AutoWS.dll" }, found.Select(f => f.Name).ToList());
            Assert.AreEqual(0, AddonGuard.Quarantine(_dir, found, DateTime.Now).Count);
            Assert.AreEqual(0, AddonGuard.ScanVanaCore(_dir).Count);
            Assert.IsTrue(File.Exists(Path.Combine(_dir, AddonGuard.QuarantineFolderName, @"plugins\windower\AutoWS.dll")));
            Assert.IsTrue(File.Exists(Path.Combine(_dir, AddonGuard.QuarantineFolderName, @"addons\windower\gearswap\data\WAR.lua")));
            Assert.IsTrue(File.Exists(Path.Combine(_dir, @"addons\windower\gearswap\gearswap.lua")), "GearSwap itself stays");
        }
    }
}
