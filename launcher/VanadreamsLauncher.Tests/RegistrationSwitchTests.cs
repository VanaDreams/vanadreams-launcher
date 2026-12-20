using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class RegistrationSwitchTests
    {
        private const string A = @"D:\OurGame";
        private const string B = @"D:\Retail";
        private string current = A;
        private readonly List<string> writes = new List<string>();
        private bool launched;

        private bool Switch(string target, bool busy = false, bool fail = false, bool wrong = false) =>
            GameRegistration.LaunchWithRegistration(target, current, candidate => current == candidate, () => busy,
                candidate => { writes.Add(candidate); current = wrong && candidate == B ? "mixed" : candidate; return true; },
                () => { if (fail) throw new ApplicationException(); launched = true; });

        [TestMethod]
        public void SameCopyCanMultiboxWithoutSwitching()
        {
            Assert.IsFalse(Switch(A, busy: true));
            Assert.IsTrue(launched);
            Assert.AreEqual(0, writes.Count);
        }

        [TestMethod]
        public void CannotSwitchWithGameOpen()
        {
            Assert.ThrowsException<InvalidOperationException>(() => Switch(B, busy: true));
            Assert.IsFalse(launched);
            Assert.AreEqual(0, writes.Count);
        }

        [TestMethod]
        public void MixedRegistrationStopsBeforeLaunchAndRestores()
        {
            Assert.ThrowsException<InvalidOperationException>(() => Switch(B, wrong: true));
            Assert.IsFalse(launched);
            CollectionAssert.AreEqual(new[] { B, A }, writes);
        }

        [TestMethod]
        public void FailedStartupRestoresOriginal()
        {
            Assert.ThrowsException<ApplicationException>(() => Switch(B, fail: true));
            Assert.AreEqual(A, current);
            CollectionAssert.AreEqual(new[] { B, A }, writes);
        }

        [TestMethod]
        public void SuccessfulSwitchLaunchesAndDefersRestoration()
        {
            Assert.IsTrue(Switch(B));
            Assert.IsTrue(launched);
            Assert.AreEqual(B, current);
            Assert.AreEqual(1, writes.Count);
        }

        [TestMethod]
        public void DelayedRestorationChecksRunningGamesAndCurrentRegionalPaths()
        {
            var script = GameRegistration.WatcherScript(new[] { 123 }, @"C:\restore.cmd", B, 2);
            StringAssert.Contains(script, "PlayOnlineEU");
            StringAssert.Contains(script, "Get-Process -Name");
            StringAssert.Contains(script, ClientInstall.GameFolder(B));
            StringAssert.Contains(script, ClientInstall.ViewerFolder(B));
        }
    }
}
