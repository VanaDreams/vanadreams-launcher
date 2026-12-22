using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class RetailClientIsolationTests
    {
        private string _temp;
        private string _retail;
        private string _managed;

        [TestInitialize]
        public void Setup()
        {
            _temp = Path.Combine(Path.GetTempPath(), "vd-retail-tests-" + Guid.NewGuid().ToString("N"));
            _retail = Copy("Retail");
            _managed = Copy("Vanadreams");
        }

        [TestCleanup]
        public void Cleanup() { if (Directory.Exists(_temp)) Directory.Delete(_temp, true); }

        [TestMethod]
        public void ExplicitSeparateRootAndPairedViewerAreRequired()
        {
            var protectedRoots = new[] { _managed };
            Assert.IsFalse(RetailClientIsolation.TryResolve("", Boot(_retail), protectedRoots, out _, out var blank));
            Assert.AreEqual(RetailClientIsolation.PickCopy, blank);
            Assert.IsFalse(RetailClientIsolation.TryResolve(_retail, Boot(_managed), protectedRoots, out _, out var mismatched));
            Assert.AreEqual(RetailClientIsolation.WrongViewer, mismatched);
            Assert.IsFalse(RetailClientIsolation.TryResolve(_managed, Boot(_managed), protectedRoots, out _, out var reused));
            Assert.AreEqual(RetailClientIsolation.SharedCopy, reused);
            Assert.IsTrue(RetailClientIsolation.TryResolve(ClientInstall.GameFolder(_retail), Boot(_retail), protectedRoots,
                out var root, out _, checkTree: true));
            Assert.AreEqual(_retail, root);
        }

        [TestMethod]
        public void LauncherOwnedRecordAndDotDotAliasAreNotRetail()
        {
            File.WriteAllText(ClientInstall.RecordPath(_retail), "launcher-owned fixture");
            Assert.IsFalse(RetailClientIsolation.TryResolve(_retail, Boot(_retail), Array.Empty<string>(), out _, out _));
            var alias = Path.Combine(_retail, "..", "Vanadreams");
            Assert.IsFalse(RetailClientIsolation.TryResolve(alias, Boot(_managed), new[] { _managed }, out _, out _));
        }

        [TestMethod]
        public void LinkedFilesInsideTheRetailTreeAreNotSafeForUpdates()
        {
            var retailDat = Path.Combine(ClientInstall.GameFolder(_retail), "linked.dat");
            var managedDat = Path.Combine(ClientInstall.GameFolder(_managed), "original.dat");
            File.WriteAllText(managedDat, "managed file");
            if (!CreateHardLink(retailDat, managedDat, IntPtr.Zero))
                Assert.Inconclusive("This test filesystem cannot create hardlinks: " + Marshal.GetLastWin32Error());
            Assert.IsFalse(RetailClientIsolation.TryResolve(_retail, Boot(_retail), new[] { _managed },
                out _, out var reason, checkTree: true));
            Assert.AreEqual(RetailClientIsolation.SharedCopy, reason);
            Assert.AreEqual("managed file", File.ReadAllText(managedDat));
        }

        [TestMethod]
        public void RetailRejectsMixedOrIncompleteWindowsRegistration()
        {
            var r = new RegisteredGame
            {
                GameFolder = ClientInstall.GameFolder(_retail) + "\\",
                ViewerFolder = ClientInstall.ViewerFolder(_retail),
            };
            Assert.IsFalse(RetailClientIsolation.RegistrationMatches(r, _retail));
            r.ComServers.Add(Path.Combine(r.GameFolder, "FFXi.dll"));
            r.ComServers.Add(Path.Combine(r.GameFolder, "FFXiMain.dll"));
            r.ComServers.Add(Core(_managed));
            Assert.IsFalse(RetailClientIsolation.RegistrationMatches(r, _retail));
            r.ComServers[2] = Core(_retail);
            Assert.IsTrue(RetailClientIsolation.RegistrationMatches(r, _retail));
            r.GameFolder = ClientInstall.GameFolder(_managed);
            Assert.IsFalse(RetailClientIsolation.RegistrationMatches(r, _retail));
        }

        [TestMethod]
        public void AnotherRegionsPlayOnlineCoreNeverDecidesTheLaunch()
        {
            for (var lang = 0; lang < 3; lang++)
                for (var region = 0; region < 3; region++)
                    Assert.AreEqual(region != lang, GameRegistration.IsOtherRegionsCore(ClientInstall.PolcoreClsids[region], lang));
            // Windows' own casing of the English class, and a class that is not PlayOnline's core
            Assert.IsTrue(GameRegistration.IsOtherRegionsCore("{3501F5DD-7894-42df-866A-A2B6527D8049}", 0));
            Assert.IsFalse(GameRegistration.IsOtherRegionsCore("{3501F5DD-7894-42df-866A-A2B6527D8049}", 1));
            Assert.IsFalse(GameRegistration.IsOtherRegionsCore(ClientInstall.FfxiEntryClsid, 0));
        }

        [TestMethod]
        public void ExistingRetailProfileUsesViewerSiblingWithoutRequiringReselection()
        {
            var profile = new Profile { BootFile = Boot(_retail) };
            Assert.AreEqual(_retail, RetailClientIsolation.ProfileRoot(profile));
            profile.GameFolder = _managed;
            Assert.AreEqual(_managed, RetailClientIsolation.ProfileRoot(profile));
            Assert.IsFalse(RetailClientIsolation.TryResolveProfile(profile, new LauncherSettings { GameInstallRoot = _managed },
                out _, out _));
        }

        [TestMethod]
        public void ProtectedDestinationIncludesMissingNestedPaths()
        {
            Assert.IsTrue(RetailClientIsolation.IsSeparate(Path.Combine(_temp, "new", "game"), _retail));
            Assert.IsFalse(RetailClientIsolation.IsSeparate(Path.Combine(_retail, "missing"), _retail));
            Assert.IsFalse(RetailClientIsolation.IsSeparate(_temp, _retail));
            Assert.IsTrue(RetailClientIsolation.IsSeparate(_managed, _retail, true));
        }

        [TestMethod]
        public void RetailLaunchPinsViewerWithoutWritingSourceProfile()
        {
            var source = Path.Combine(_temp, "retail.ini");
            const string original = "[ashita.polplugins]\npivot=1\npivot_chapter_i=1\n";
            File.WriteAllText(source, original);
            var ini = IniFile.Load(source);
            GameLauncher.ConfigureRetail(ini, _retail, "/game eAZcFcB");
            Assert.AreEqual(Profile.EscapePath(Boot(_retail)), ini.Get("ashita.boot", "file", ""));
            Assert.AreEqual("0", ini.Get("ashita.polplugins", "pivot", ""));
            Assert.AreEqual("0", ini.Get("ashita.polplugins", "pivot_chapter_i", ""));
            Assert.AreEqual("/game eAZcFcB", ini.Get("ashita.boot", "command", ""));
            Assert.AreEqual(original, File.ReadAllText(source));
        }

        private string Copy(string name)
        {
            var root = Path.Combine(_temp, name);
            var game = ClientInstall.GameFolder(root);
            Directory.CreateDirectory(game);
            Directory.CreateDirectory(Path.GetDirectoryName(Core(root)));
            File.WriteAllText(Path.Combine(game, "FFXi.dll"), "");
            File.WriteAllText(Path.Combine(game, "FFXiMain.dll"), "");
            File.WriteAllText(Core(root), "");
            File.WriteAllText(Boot(root), "");
            return root;
        }

        private static string Core(string root) => Path.Combine(ClientInstall.ViewerFolder(root), "viewer", "com", "polcore.dll");
        private static string Boot(string root) => Path.Combine(ClientInstall.ViewerFolder(root), "pol.exe");

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateHardLink(string newFileName, string existingFileName, IntPtr security);
    }
}
