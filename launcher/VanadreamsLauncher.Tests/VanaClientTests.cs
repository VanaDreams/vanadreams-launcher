using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    /// <summary>VanaClient as the third way to play, against the agreed examples in launcher\contracts\vanaclient.</summary>
    [TestClass]
    public class VanaClientTests
    {
        private string _dir;

        [TestInitialize]
        public void Init()
        {
            _dir = Path.Combine(Path.GetTempPath(), "vdl-vanaclient-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TestCleanup]
        public void Clean()
        {
            if (!Directory.Exists(_dir)) return;
            VanaClient.Unlink(_dir);
            Directory.Delete(_dir, true);
        }

        private static string Contract(string name) => File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Contracts", "vanaclient", name));

        private static Profile Sample() => new Profile
        {
            Path = @"D:\Ashita\config\boot\Ferrin.ini",
            Client = "vanaclient",
            Command = new LoaderCommand { Server = "vanadreams.online" },
            Mode = WindowMode.Windowed, Width = 1600, Height = 900, MenuWidth = 1600, MenuHeight = 900,
        };

        private string Put(string relative, string text)
        {
            var path = Path.Combine(_dir, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
            return path;
        }

        private string Game(string name)
        {
            Put(name + @"\FINAL FANTASY XI\VTABLE.DAT", "table");
            Put(name + @"\FINAL FANTASY XI\FFXiMain.dll", "code");
            Put(name + @"\FINAL FANTASY XI\ROM\0\0.DAT", name);
            Put(name + @"\FINAL FANTASY XI\ROM2\1\2.DAT", name);
            Put(name + @"\FINAL FANTASY XI\USER\3039\mcr.dat", "my macros");
            Put(name + @"\PlayOnlineViewer\data\dic\entryz.dic", "names");
            return Path.Combine(_dir, name);
        }

        private static List<string> Everything(string folder) =>
            Directory.GetFiles(folder, "*", SearchOption.AllDirectories).OrderBy(f => f).Select(f => f + "|" + File.ReadAllText(f)).ToList();

        private static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

        [TestMethod]
        public void Catalogue_entry_is_read_and_an_unofficial_one_is_ignored()
        {
            var text = Contract("catalog.json");
            var catalog = Catalog.Parse(text);
            Assert.AreEqual("1.0.17", catalog.VanaClient.Version);
            Assert.AreEqual(62523392, catalog.VanaClient.Size);
            Assert.IsNull(catalog.VanaCore);
            var client = OtherClient.For(Sample());
            Assert.AreEqual(VanaClient.ClientId, client.Id);
            Assert.IsNotNull(client.Offered(catalog));
            Assert.IsNull(client.Offered(Catalog.Parse(text.Replace("\"enabled\": true", "\"enabled\": false"))));
            Assert.IsNull(Catalog.Parse(text.Replace("github.com/lenonk", "example.com/lenonk")).VanaClient);
            Assert.IsNull(OtherClient.For(new Profile { Client = "vanaclient", Command = new LoaderCommand { Server = "elsewhere.example" } }));
        }

        [TestMethod]
        public void New_settings_match_the_contract()
        {
            var config = new Dictionary<string, object>();
            Assert.IsTrue(VanaClient.ApplySettings(config, true, Sample(), " someone ", @"C:\Data\VanaClient\profiles\Ferrin\game"));
            Assert.AreEqual(Json.Stringify(Json.Parse(Contract("config.json"))), Json.Stringify(config));
        }

        [TestMethod]
        public void Later_plays_keep_the_players_settings_and_the_password_that_fits_the_name()
        {
            const string mine = @"{""server"":""vanadreams.online"",""username"":""one"",""remember_password"":true,""saved_password"":""sealed-one"",""game_dir"":""D:\\game"",""modern_opacity"":0.85,""tool"":{""0034"":3},
                ""logins"":[{""server"":""vanadreams.online"",""username"":""one"",""remember_password"":true,""saved_password"":""sealed-one""},{""server"":""vanadreams.online"",""username"":""two"",""remember_password"":true,""saved_password"":""sealed-two""}]}";
            var config = Json.ParseObject(mine);
            Assert.IsFalse(VanaClient.ApplySettings(config, false, Sample(), "one", @"D:\game"), "nothing to change, so the file is not written");
            Assert.IsFalse(VanaClient.ApplySettings(config, false, Sample(), "", @"D:\game"), "no name typed keeps the one it has");
            Assert.IsTrue(VanaClient.ApplySettings(config, false, Sample(), "two", @"D:\game"));
            Assert.AreEqual("sealed-two", Json.Str(config, "saved_password"));
            Assert.IsTrue(VanaClient.ApplySettings(config, false, Sample(), "three", @"D:\game"));
            Assert.AreEqual("", Json.Str(config, "saved_password"), "a password is never carried over to another name");
            Assert.IsFalse(Json.Bool(config, "remember_password"));
            Assert.AreEqual(3, Json.Int(Json.Obj(config["tool"]), "0034"));
            Assert.AreEqual("0.85", Json.Str(config, "modern_opacity"));
            Assert.AreEqual(2, Json.List(config["logins"]).Count);
        }

        [TestMethod]
        public void The_game_is_linked_so_an_update_cannot_reach_it_and_macros_are_its_own()
        {
            var real = Game("Vana Dreams & friends");
            var before = Everything(real);
            var folder = Path.Combine(_dir, "VanaClient", "profiles", "Ferrin");
            var front = Path.Combine(VanaClient.PrepareGame(folder, real), "FINAL FANTASY XI");
            // VanaClient's updater refuses to write through a link; every folder of game files has to be one
            foreach (var dir in Directory.GetDirectories(front).Where(d => Path.GetFileName(d) != "USER")) Assert.IsTrue(IsLink(dir), dir);
            Assert.AreEqual("Vana Dreams & friends", File.ReadAllText(Path.Combine(front, @"ROM2\1\2.DAT")));
            Assert.IsTrue(File.Exists(Path.Combine(folder, @"game\PlayOnlineViewer\data\dic\entryz.dic")));
            Assert.IsFalse(IsLink(Path.Combine(front, "USER")));
            Assert.AreEqual("my macros", File.ReadAllText(Path.Combine(front, @"USER\3039\mcr.dat")));

            File.WriteAllText(Path.Combine(front, @"USER\3039\mcr.dat"), "changed in VanaClient");
            File.WriteAllText(Path.Combine(front, "VTABLE.DAT"), "changed by an update");
            File.WriteAllText(Path.Combine(front, "patch.sin.tmp2"), "left by an update");
            CollectionAssert.AreEqual(before, Everything(real));
            VanaClient.PrepareGame(folder, real);
            Assert.AreEqual("table", File.ReadAllText(Path.Combine(front, "VTABLE.DAT")));
            Assert.IsFalse(File.Exists(Path.Combine(front, "patch.sin.tmp2")));
            Assert.AreEqual("changed in VanaClient", File.ReadAllText(Path.Combine(front, @"USER\3039\mcr.dat")), "its macros are kept");

            var other = Game("other");
            VanaClient.PrepareGame(folder, other);
            Assert.AreEqual("other", File.ReadAllText(Path.Combine(front, @"ROM\0\0.DAT")), "the links follow the profile's game folder");
            CollectionAssert.AreEqual(before, Everything(real));
        }

        [TestMethod]
        public void Taking_the_links_out_leaves_the_game_whole()
        {
            var real = Game("game");
            var before = Everything(real);
            var root = Path.Combine(_dir, "VanaClient");
            VanaClient.PrepareGame(Path.Combine(root, "profiles", "Ferrin"), real);
            VanaClient.Unlink(root);
            Assert.IsFalse(Directory.GetDirectories(root, "*", SearchOption.AllDirectories).Any(IsLink));
            Directory.Delete(root, true);
            CollectionAssert.AreEqual(before, Everything(real));
            Assert.ThrowsException<InvalidOperationException>(() => VanaClient.Remove(real));
        }

        [TestMethod]
        public async Task The_exact_file_is_installed_and_put_back_when_VanaClient_replaced_itself()
        {
            var downloads = Path.Combine(_dir, "downloads");
            var root = Path.Combine(_dir, "VanaClient");
            Func<ClientRelease> release = () =>
            {
                var file = Put(@"downloads\vana-client-1.0.17.exe", "the one we tried");
                return new ClientRelease { Enabled = true, Version = "1.0.17", Url = VanaClient.OfficialReleases + "x.exe", Size = new FileInfo(file).Length, Sha256 = ClientInstall.Sha256Of(file) };
            };
            await VanaClient.InstallAsync(null, downloads, root, release());
            Assert.AreEqual("1.0.17", VanaClient.InstalledVersion(root));
            Put(@"VanaClient\profiles\Ferrin\config.json", "{}");
            File.WriteAllText(VanaClient.Exe(root), "a newer one");
            await VanaClient.InstallAsync(null, downloads, root, release());
            Assert.AreEqual("the one we tried", File.ReadAllText(VanaClient.Exe(root)));
            Assert.IsTrue(File.Exists(Path.Combine(root, @"profiles\Ferrin\config.json")));
            using (File.Open(VanaClient.Exe(root), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.IsTrue(VanaClient.IsRunning(root));
                await VanaClient.InstallAsync(null, downloads, root, release());   // a second game on the same version still starts
            }
        }

        [TestMethod]
        public void Banned_mods_are_found_in_every_profile_and_moved_out()
        {
            Put(@"profiles\One\mods\autows\main.lua", "-- x");
            Put(@"profiles\Two\mods\hotbars\main.lua", "-- fine");
            Put(@"profiles\Two\mods\Casper2\main.lua", "-- x");
            var found = AddonGuard.ScanVanaClient(_dir);
            CollectionAssert.AreEquivalent(new[] { "autows", "Casper2" }, found.Select(f => f.Name).ToList());
            Assert.AreEqual(0, AddonGuard.Quarantine(_dir, found, DateTime.Now).Count);
            Assert.AreEqual(0, AddonGuard.ScanVanaClient(_dir).Count);
            Assert.IsTrue(Directory.Exists(Path.Combine(_dir, AddonGuard.QuarantineFolderName, @"profiles\Two\mods\Casper2")));
        }

        [TestMethod]
        public void Everything_a_client_says_is_in_both_languages()
        {
            var said = OtherClient.All.SelectMany(c => c.Words()).Concat(new[] { VanaClient.CloseFirst, VanaClient.Starting, VanaClient.GameFiles, VanaClient.DidNotOpen });
            foreach (var s in said) Assert.AreNotEqual(s, UiText.Translate(s, "ja"), s);
        }
    }
}
