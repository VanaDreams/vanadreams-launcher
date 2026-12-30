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
        public void PreferDedicatedInstallAndHonorPinOnlyWithoutAnInstall()
        {
            var none = Array.Empty<string>();
            Assert.AreEqual(Ours, InstallationSafety.Choose(Retail, Ours, null, none, none, x => true, x => true));
            Assert.AreEqual(Ours, InstallationSafety.Choose(Retail, Ours, Other, none, none, x => true, x => x == Retail));
            Assert.AreEqual(Other, InstallationSafety.Choose(Retail, null, Other, none, none, x => true, x => true));
            Assert.IsNull(InstallationSafety.Choose(Retail, Ours, Other, none, none, x => x != Ours, x => true));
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
            Assert.IsFalse(InstallationSafety.Separate(Other, InstallationSafety.ProtectedRoots(new[] { Private(Other) }, Ours, Other)));
            Assert.IsTrue(InstallationSafety.Separate(Ours, roots));
        }

        [TestMethod]
        public void ExplicitSingleInstallSharedByPrivateProfilesDoesNotNeedMigration()
        {
            var roots = InstallationSafety.ProtectedRoots(new[] { Private(Ours) }, Ours, null);
            Assert.AreEqual(0, roots.Length);
            Assert.IsTrue(InstallationSafety.Separate(Ours, roots));
        }
    }
}
