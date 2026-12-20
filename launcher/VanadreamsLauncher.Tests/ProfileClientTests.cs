using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class ProfileClientTests
    {
        private const string Main = @"D:\VD";
        private const string Other = @"D:\Classic";
        private static string Pick(Profile profile) => ProfileClient.SelectedRoot(profile, () => Main, p => Other, () => @"D:\Registered");

        [TestMethod]
        public void FooterFollowsExplicitProfileEvenWhenWindowsPointsElsewhere()
        {
            Assert.AreEqual(Main, Pick(new Profile { Command = new LoaderCommand { Server = LoaderCommand.VanadreamsServer } }));
            Assert.AreEqual(@"D:\Era", Pick(new Profile { GameFolder = @"D:\Era\FINAL FANTASY XI" }));
            Assert.AreEqual(Other, Pick(new Profile()));
            Assert.AreEqual(@"D:\Retail", Pick(new Profile { BootFile = @"D:\Retail\PlayOnlineViewer\pol.exe" }));
        }

        [TestMethod]
        public void InstallAndPatchDistinguishFolderChangesFromSpelling()
        {
            Assert.IsFalse(ProfileClient.Different(null, Main));
            Assert.IsFalse(ProfileClient.Different(Main, @"D:\vd\"));
            ProfileClient.RequirePatchTarget(Main, Main, new ClientUpdate { Root = Main });
            Assert.ThrowsException<InvalidOperationException>(() => ProfileClient.RequirePatchTarget(Main, Other, null));
            Assert.ThrowsException<InvalidOperationException>(() => ProfileClient.RequirePatchTarget(Main, Main, new ClientUpdate { Root = Other }));
        }

        [TestMethod]
        public void ExternalChapterUpdateFollowsOnlyTheSelectedGame()
        {
            var update = new ClientUpdate { Root = Other, ChapterOnlyExternal = true };
            ProfileClient.RequirePatchTarget(Other, Main, update);
            Assert.ThrowsException<InvalidOperationException>(() => ProfileClient.RequirePatchTarget(Main, Main, update));
            Assert.ThrowsException<InvalidOperationException>(() => ProfileClient.RequirePatchTarget(null, Main, update));
        }
    }
}
