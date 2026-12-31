using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class InstallationSafetyTests
    {
        private readonly string parent = Path.Combine(Path.GetTempPath(), "vd-selection-" + Guid.NewGuid().ToString("N"));
        private string Ours => Path.Combine(parent, "vd");
        private string Retail => Path.Combine(parent, "retail");
        private string Other => Path.Combine(parent, "other");

        private Profile Private(string root) => new Profile { Path = "other.ini", GameFolder = ClientInstall.GameFolder(root),
            Command = new LoaderCommand { Server = "other.example.com" } };

        [TestMethod]
        public void HonorExplicitChoiceAndDefaultToDedicatedInstall()
        {
            var none = Array.Empty<string>();
            Assert.AreEqual(Ours, InstallationSafety.Choose(Retail, Ours, null, none, none, x => true, x => true));
            Assert.AreEqual(Other, InstallationSafety.Choose(Retail, Ours, Other, none, none, x => true, x => x == Retail));
            Assert.AreEqual(Other, InstallationSafety.Choose(Retail, null, Other, none, none, x => true, x => true));
            Assert.IsNull(InstallationSafety.Choose(Retail, Ours, null, none, none, x => x != Ours, x => true));
            Assert.IsNull(InstallationSafety.Choose(Retail, Ours, null, none, new[] { Ours }, x => true, x => true));
            Assert.AreEqual(Retail, InstallationSafety.Choose(Retail, null, null, none, none, x => true, x => true));
        }

        [TestMethod]
        public void ProtectOtherServersAndRetailEvenWhenRegisteredOrPinned()
        {
            var retail = new Profile { Path = "retail.ini", BootFile = Path.Combine(ClientInstall.ViewerFolder(Retail), "pol.exe") };
            var roots = InstallationSafety.ProtectedRoots(new[] { retail, Private(Other) }, Ours, Retail);
            CollectionAssert.AreEquivalent(new[] { Retail, Other }, roots);
            Assert.AreEqual(Ours, InstallationSafety.Choose(Other, Ours, Retail, Array.Empty<string>(), roots, x => true, x => true));
            Assert.IsNull(InstallationSafety.Choose(Other, null, Retail, Array.Empty<string>(), roots, x => true, x => true));
            Assert.IsFalse(InstallationSafety.Separate(Path.Combine(Other, "child"), roots));
            Assert.IsFalse(InstallationSafety.Separate(parent, roots));
            Assert.IsFalse(InstallationSafety.Separate(Retail, roots));
            Assert.IsFalse(InstallationSafety.Separate(Other, InstallationSafety.ProtectedRoots(new[] { Private(Other) }, Ours, null)));
            Assert.IsTrue(InstallationSafety.Separate(Ours, roots));
        }

        [TestMethod]
        public void ExplicitSingleInstallSharedByPrivateProfilesDoesNotNeedMigration()
        {
            var roots = InstallationSafety.ProtectedRoots(new[] { Private(Ours) }, Ours, null);
            Assert.AreEqual(0, roots.Length);
            Assert.IsTrue(InstallationSafety.Separate(Ours, roots));
        }

        [TestMethod]
        public void ExplicitPrivateFolderCanBeSharedEvenWithAnExistingLauncherInstall()
        {
            var profiles = new[] { Private(Other), Private(Ours) };
            var selected = GameRegistration.RootOf(ClientInstall.GameFolder(Other).Replace('\\', '/'));
            var roots = InstallationSafety.ProtectedRoots(profiles, Ours, selected);
            Assert.IsTrue(InstallationSafety.Separate(Other, roots, true));
            Assert.AreEqual(selected, InstallationSafety.Choose(Retail, Ours, selected, Array.Empty<string>(),
                roots, x => true, x => false));
        }

        [TestMethod]
        public void OnlyTheLaunchersOwnInstallIsEverWritten()
        {
            var none = Array.Empty<Profile>();
            Assert.IsTrue(InstallationSafety.CanWrite(Ours, none, Ours));
            Assert.IsTrue(InstallationSafety.CanWrite(Ours, new[] { Private(Ours), Private(Other) }, Ours));
            Assert.IsFalse(InstallationSafety.CanWrite(Other, new[] { Private(Other) }, Ours));
            Assert.IsFalse(InstallationSafety.CanWrite(Other, none, Ours));   // picked for Vanadreams, no profile names it
            Assert.IsFalse(InstallationSafety.CanWrite(Other, none, ""));
            Assert.IsFalse(InstallationSafety.CanWrite(null, none, null));
            var retail = new Profile { Path = "retail.ini", BootFile = Path.Combine(ClientInstall.ViewerFolder(Ours), "pol.exe") };
            Assert.IsFalse(InstallationSafety.CanWrite(Ours, new[] { retail }, Ours));
        }

        [TestMethod]
        public void OnlyARealGameElsewhereIsGivenBackAfterPlay()
        {
            var steam = ClientInstall.GameFolder(Retail);
            RegisteredGame At(string folder) => new RegisteredGame { GameFolder = folder };
            Assert.IsFalse(GameRegistration.HoldsAnotherGame(Ours, lang => At(null)));
            Assert.IsFalse(GameRegistration.HoldsAnotherGame(Ours, lang => At(steam)));   // leftovers of a deleted game
            Assert.IsFalse(GameRegistration.HoldsAnotherGame(Ours, lang => At(ClientInstall.GameFolder(Ours) + "\\")));
            Directory.CreateDirectory(steam);
            try
            {
                File.WriteAllText(Path.Combine(steam, "FFXi.dll"), "");
                Assert.IsTrue(GameRegistration.HoldsAnotherGame(Ours, lang => At(lang == 1 ? steam + "\\" : null)));
                Assert.IsTrue(GameRegistration.HoldsAnotherGame(Ours, lang => At(lang == 2 ? steam : null)));
            }
            finally { Directory.Delete(parent, true); }
        }

        [TestMethod]
        public void APrivateProfileCannotExemptTheSameFolderFromRetailProtection()
        {
            var retail = new Profile { Path = "retail.ini", BootFile = Path.Combine(ClientInstall.ViewerFolder(Other), "pol.exe") };
            var roots = InstallationSafety.ProtectedRoots(new[] { Private(Other), retail }, Ours, Other);
            CollectionAssert.AreEqual(new[] { Other }, roots);
            Assert.IsFalse(InstallationSafety.Separate(Other, roots));
            Assert.IsFalse(InstallationSafety.Separate(Path.Combine(Other, "child"), roots));
        }
    }
}
