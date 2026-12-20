using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class IniAndProfileTests
    {
        private const string Example = @"; example boot config
[ashita.launcher]
autoclose   = 1
name        = Example Configuration

[ashita.boot]
; Private Server Usage
file        = .\\bootloader\\pol.exe
command     = --server homepointxi.com
gamemodule  = ffximain.dll
script      = default.txt
args        =

[ashita.polplugins]
sandbox = 0

[ffxi.registry]
0000 = 6
0001 = 1920
0002 = 1080
0034 = 1
0037 = 1920
0038 = 1080
";

        [TestMethod]
        public void New_vanadreams_profile_disables_the_block_inherited_from_ashita()
        {
            var store = new ProfileStore(_dir);
            File.WriteAllText(store.PathFor("example-privateserver"),
                Example + "\n[ashita.input]\nkeyboard.blockbindsduringinput = 1\nmouse.blockinput = 1\n");
            var profile = Profile.Load(store.TemplatePath()).DuplicateTo(store.PathFor("vanadreams"), "Vanadreams");
            profile.Command = new LoaderCommand { Server = LoaderCommand.VanadreamsServer };
            profile.Script = "vanadreams.txt";
            profile.Save();

            var ini = IniFile.Load(profile.Path);
            Assert.AreEqual("0", ini.Get("ashita.input", "keyboard.blockbindsduringinput"));
            Assert.AreEqual("1", ini.Get("ashita.input", "mouse.blockinput"));
            Assert.AreEqual("vanadreams.txt", ini.Get("ashita.boot", "script"));
            Assert.AreEqual("1", IniFile.Load(store.TemplatePath()).Get("ashita.input", "keyboard.blockbindsduringinput"));
            StringAssert.Contains(ScriptWriter.Build(new ScriptEntry[0], ""), "/bind $^v /paste");
        }

        [TestMethod]
        public void Legacy_named_vanadreams_profile_is_repaired_before_each_launch()
        {
            var path = new ProfileStore(_dir).PathFor("Terie");
            var legacy = Example.Replace("homepointxi.com", LoaderCommand.VanadreamsServer) +
                "\n[ashita.input]\nkeyboard.blockbindsduringinput = 1\n";
            File.WriteAllText(path, legacy);
            var profile = Profile.Load(path);
            Assert.IsTrue(profile.IsVanadreams);

            profile.PrepareChatPasteForLaunch();
            var launchIni = IniFile.Load(path);
            Assert.AreEqual("0", launchIni.Get("ashita.input", "keyboard.blockbindsduringinput"));
            Assert.AreEqual("default.txt", launchIni.Get("ashita.boot", "script"));
            var first = File.ReadAllText(path);
            profile.PrepareChatPasteForLaunch();
            Assert.AreEqual(first, File.ReadAllText(path), "no rewrite when already fixed");

            File.WriteAllText(path, legacy);
            profile.PrepareChatPasteForLaunch();
            Assert.AreEqual("0", IniFile.Load(path).Get("ashita.input", "keyboard.blockbindsduringinput"));
        }

        [TestMethod]
        public void Downloaded_default_ini_gets_explicit_setting_even_when_missing_in_upstream()
        {
            var path = new ProfileStore(_dir).PathFor("default");
            File.WriteAllText(path, Example);
            Profile.EnableChatPaste(path);
            var ini = IniFile.Load(path);
            Assert.AreEqual("0", ini.Get("ashita.input", "keyboard.blockbindsduringinput"));
            Assert.AreEqual("default.txt", ini.Get("ashita.boot", "script"));
            Assert.AreEqual("--server homepointxi.com", ini.Get("ashita.boot", "command"));
        }

        [TestMethod]
        public void Non_vanadreams_profile_keeps_its_chat_input_preference()
        {
            var path = new ProfileStore(_dir).PathFor("other-server");
            var original = Example + "\n[ashita.input]\nkeyboard.blockbindsduringinput = 1\n";
            File.WriteAllText(path, original);
            var profile = Profile.Load(path);
            profile.PrepareChatPasteForLaunch();
            Assert.AreEqual(original, File.ReadAllText(path));
            profile.Save();
            Assert.AreEqual("1", IniFile.Load(path).Get("ashita.input", "keyboard.blockbindsduringinput"));
        }

        [TestMethod]
        public void Old_managed_script_gets_one_paste_bind_without_changing_player_commands()
        {
            var path = Path.Combine(_dir, "vanadreams.txt");
            File.WriteAllLines(path, new[] { "/load addons", ScriptWriter.YoursMarker, "/echo player settings" });
            ScriptWriter.EnsureChatPasteBinding(path);
            ScriptWriter.EnsureChatPasteBinding(path);
            CollectionAssert.AreEqual(new[] { "/load addons", "/bind $^v /paste", ScriptWriter.YoursMarker, "/echo player settings" },
                File.ReadAllLines(path));

            File.AppendAllText(path, "/unbind $^v" + Environment.NewLine);
            var optedOut = File.ReadAllText(path).Replace("/bind $^v /paste" + Environment.NewLine, "");
            File.WriteAllText(path, optedOut);
            ScriptWriter.EnsureChatPasteBinding(path);
            Assert.AreEqual(optedOut, File.ReadAllText(path));
        }

        private string _dir;

        [TestInitialize]
        public void Setup()
        {
            _dir = Path.Combine(Path.GetTempPath(), "vdl-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_dir, "config", "boot"));
        }

        [TestCleanup]
        public void Cleanup() { try { Directory.Delete(_dir, true); } catch { } }

        [TestMethod]
        public void Ini_reads_values_through_comments_and_padding()
        {
            var ini = IniFile.FromText(Example);
            Assert.AreEqual("Example Configuration", ini.Get("ashita.launcher", "name"));
            Assert.AreEqual(".\\\\bootloader\\\\pol.exe", ini.Get("ashita.boot", "file"));
            Assert.AreEqual("", ini.Get("ashita.boot", "args"));
            Assert.IsNull(ini.Get("ashita.boot", "missing"));
            Assert.AreEqual("1", ini.Get("ffxi.registry", "0034"));
        }

        [TestMethod]
        public void Ini_set_edits_in_place_and_keeps_everything_else()
        {
            var ini = IniFile.FromText(Example);
            var before = ini.Lines.Count;
            ini.Set("ashita.launcher", "name", "Claudette");
            ini.Set("ffxi.registry", "0034", "2");
            Assert.AreEqual(before, ini.Lines.Count, "in-place edits add no lines");
            Assert.AreEqual(1, ini.Lines.Count(l => l == "name = Claudette"));
            Assert.AreEqual(1, ini.Lines.Count(l => l.StartsWith("; example")), "comment preserved");
            Assert.AreEqual(1, ini.Lines.Count(l => l.Trim() == "[ffxi.registry]"), "no duplicate section");
        }

        [TestMethod]
        public void Ini_set_inserts_missing_key_and_appends_missing_section()
        {
            var ini = IniFile.FromText(Example);
            ini.Set("ffxi.registry", "0045", "0");
            Assert.AreEqual("0", ini.Get("ffxi.registry", "0045"));
            ini.Set("brand.new", "k", "v");
            Assert.AreEqual("v", ini.Get("brand.new", "k"));
            Assert.AreEqual(1, ini.Lines.Count(l => l.Trim() == "[brand.new]"));
        }

        [TestMethod]
        public void Profile_runs_as_the_player_unless_it_asks_for_administrator()
        {
            var path = Path.Combine(_dir, "config", "boot", "vanadreams.ini");
            File.WriteAllText(path, Example);
            var p = Profile.Load(path);
            Assert.IsFalse(p.RunAsAdmin, "absent means no permission prompt");
            p.Save();
            Assert.IsNull(IniFile.Load(path).Get("ashita.launcher", "admin"), "an untouched profile gains no key");
            p.RunAsAdmin = true;
            p.Save();
            Assert.AreEqual("1", IniFile.Load(path).Get("ashita.launcher", "admin"));
            Assert.IsTrue(Profile.Load(path).RunAsAdmin);
            p.RunAsAdmin = false;
            p.Save();
            Assert.IsFalse(Profile.Load(path).RunAsAdmin);
        }

        [TestMethod]
        public void Profile_menu_scale_divides_the_window_into_registry_0037_and_0038()
        {
            var path = Path.Combine(_dir, "config", "boot", "vanadreams.ini");
            File.WriteAllText(path, Example);
            var p = Profile.Load(path);
            p.Width = 2560; p.Height = 1600;
            p.MenuWidth = 2560; p.MenuHeight = 1600;
            Assert.AreEqual(1, p.MenuScale, 0.001, "menu the size of the window is 1:1");
            p.SetMenuScale(2);
            p.Save();
            var again = Profile.Load(path);
            Assert.AreEqual("1280", again.Ini.Get("ffxi.registry", "0037"));
            Assert.AreEqual("800", again.Ini.Get("ffxi.registry", "0038"));
            Assert.AreEqual(2, again.MenuScale, 0.001);
            Assert.AreEqual(2560, again.Width, "the window size is left as it was");
        }

        [TestMethod]
        public void Default_menu_scale_keeps_the_menu_at_most_1200_tall()
        {
            Assert.AreEqual(1, Profile.DefaultMenuScale(1080));
            Assert.AreEqual(1.5, Profile.DefaultMenuScale(1600));
            Assert.AreEqual(1.25, Profile.DefaultMenuScale(1440));
            Assert.AreEqual(2, Profile.DefaultMenuScale(2160));
            Assert.AreEqual(1, Profile.DefaultMenuScale(-1), "unknown window");
        }

        [TestMethod]
        public void Profile_background_resolution_is_registry_0003_and_0004()
        {
            var path = Path.Combine(_dir, "config", "boot", "vanadreams.ini");
            File.WriteAllText(path, Example);
            var p = Profile.Load(path);
            Assert.AreEqual(-1, p.BackgroundWidth, "absent means automatic for private servers");
            Assert.AreEqual(-1, p.BackgroundHeight);
            p.BackgroundWidth = 4096; p.BackgroundHeight = 4096;
            p.Save();
            var again = Profile.Load(path);
            Assert.AreEqual(4096, again.BackgroundWidth);
            Assert.AreEqual(4096, again.BackgroundHeight);
            Assert.AreEqual("4096", again.Ini.Get("ffxi.registry", "0003"));
            Assert.AreEqual("4096", again.Ini.Get("ffxi.registry", "0004"));
            Assert.AreEqual(1920, again.Width, "the window size is left as it was");
        }

        [DataTestMethod]
        [DataRow(1280, 720, 1280, 720, 2560, 1440)]
        [DataRow(1920, 1080, 3840, 2160, 3840, 2160)]
        [DataRow(3840, 2160, 0, 0, 4096, 2304)]
        [DataRow(1080, 1920, 0, 0, 2160, 3840)]
        [DataRow(-1, -1, 1600, 900, 3200, 1800)]
        public void Private_server_background_auto_uses_the_window_then_the_display(int w, int h, int dw, int dh, int expectedW, int expectedH)
        {
            var p = new Profile { Width = w, Height = h };
            var ini = IniFile.FromText(Example);
            Assert.IsTrue(p.ApplyAutomaticBackground(ini, dw, dh));
            Assert.AreEqual(expectedW.ToString(), ini.Get("ffxi.registry", "0003"));
            Assert.AreEqual(expectedH.ToString(), ini.Get("ffxi.registry", "0004"));
            Assert.AreEqual(-1, p.BackgroundWidth, "keep Auto in the saved profile");
            Assert.AreEqual(-1, p.BackgroundHeight);
            Assert.AreEqual("1920", ini.Get("ffxi.registry", "0001"), "leave window and UI settings alone");
        }

        [TestMethod]
        public void Background_auto_leaves_explicit_values_and_retail_untouched()
        {
            var ini = IniFile.FromText("[ffxi.registry]\r\n0003=4096\r\n0004=-1\r\n");
            var p = new Profile { Width = 1600, Height = 900, BackgroundWidth = 4096 };
            Assert.IsTrue(p.ApplyAutomaticBackground(ini, 0, 0));
            Assert.AreEqual("4096", ini.Get("ffxi.registry", "0003"));
            Assert.AreEqual("1800", ini.Get("ffxi.registry", "0004"));
            p.BackgroundHeight = 768;
            Assert.IsFalse(p.ApplyAutomaticBackground(ini, 0, 0));
            Assert.IsFalse(new Profile().ApplyAutomaticBackground(ini, 0, 0), "no usable size");
            p.BackgroundHeight = -1;
            p.BootFile = @"C:\PlayOnlineViewer\pol.exe";
            Assert.IsFalse(p.ApplyAutomaticBackground(ini, 1920, 1080), "leave retail alone");
        }

        [TestMethod]
        public void Profile_round_trips_through_a_real_file()
        {
            var path = Path.Combine(_dir, "config", "boot", "vanadreams.ini");
            File.WriteAllText(path, Example);
            var p = Profile.Load(path);
            Assert.AreEqual("Example Configuration", p.Name);
            Assert.AreEqual(".\\bootloader\\pol.exe", p.BootFile, "path unescaped on read");
            Assert.AreEqual("homepointxi.com", p.Command.Server);
            Assert.AreEqual(1920, p.Width);
            Assert.AreEqual(WindowMode.Windowed, p.Mode);
            Assert.IsFalse(p.PolPlugins["sandbox"]);

            p.Name = "Vanadreams";
            p.BootFile = @"C:\Games\Vanadreams\bootloader\xiloader.exe";
            p.Command.Server = "vanadreams.fairywitch.ca";
            p.Command.User = "Ferrin"; p.Command.Password = "secret";
            p.Mode = WindowMode.Borderless;
            p.Height = -1;
            p.PolPlugins["pivot"] = true;
            p.Save();

            var raw = File.ReadAllText(path);
            StringAssert.Contains(raw, "file = C:\\\\Games\\\\Vanadreams\\\\bootloader\\\\xiloader.exe");
            StringAssert.Contains(raw, "command = --server vanadreams.fairywitch.ca");
            Assert.IsFalse(raw.Contains("secret"), "credentials never reach the ini");
            StringAssert.Contains(raw, "0034 = 2");
            StringAssert.Contains(raw, "0002 = -1");
            StringAssert.Contains(raw, "pivot = 1");

            var again = Profile.Load(path);
            Assert.AreEqual(@"C:\Games\Vanadreams\bootloader\xiloader.exe", again.BootFile);
            Assert.AreEqual("vanadreams.fairywitch.ca", again.Command.Server);
            Assert.IsTrue(again.PolPlugins["pivot"]);
        }

        [TestMethod]
        public void ProfileStore_orders_examples_last_and_duplicates()
        {
            var boot = Path.Combine(_dir, "config", "boot");
            File.WriteAllText(Path.Combine(boot, "example-privateserver.ini"), Example);
            File.WriteAllText(Path.Combine(boot, "zed.ini"), Example.Replace("Example Configuration", "Zed"));
            var store = new ProfileStore(_dir);
            var all = store.LoadAll();
            Assert.AreEqual("Zed", all[0].Name);
            Assert.IsTrue(all[1].IsExample);
            var copy = all[1].DuplicateTo(store.PathFor("mine"), "Mine");
            Assert.AreEqual("Mine", copy.Name);
            Assert.AreEqual(3, store.LoadAll().Count);
            Assert.IsFalse(ProfileStore.IsValidId("a:b"));
            Assert.IsTrue(ProfileStore.IsValidId("Ferrin on Vanadreams"));
        }

        [TestMethod]
        public void Vanadreams_profile_moved_to_another_drive_boots_this_folders_loader()
        {
            // 11 Oct 2026: the install sat on B: and the profile still named a loader on another drive
            var loader = Loader.PathIn(_dir);
            Directory.CreateDirectory(Path.GetDirectoryName(loader));
            File.WriteAllText(loader, "");
            var p = new Profile { BootFile = @"C:\Games\Vanadreams\bootloader\xiloader.exe", Command = LoaderCommand.Parse("--server " + LoaderCommand.TailscaleServer + " --hairpin") };
            Assert.IsTrue(p.PointLoaderAt(_dir));
            Assert.AreEqual(loader, p.BootFile);
            Assert.IsFalse(p.PointLoaderAt(_dir), "already right: nothing to save");

            var other = new Profile { BootFile = @"C:\HorizonXI\bootloader\xiloader.exe", Command = LoaderCommand.Parse("--server homepointxi.com") };
            Assert.IsFalse(other.PointLoaderAt(_dir), "other servers keep their own loader");

            File.Delete(loader);
            var noLoader = new Profile { BootFile = @"C:\old\xiloader.exe", Command = LoaderCommand.Parse("--server vanadreams.fairywitch.ca") };
            Assert.IsFalse(noLoader.PointLoaderAt(_dir), "no loader here yet: left for Repair");
        }
    }
}
