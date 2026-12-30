using System;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class RegistrationSwitchTests
    {
        private const string Root = @"D:\VanaDreams";
        private const string Us = @"SOFTWARE\PlayOnlineUS\InstallFolder";
        private const string Eu = @"SOFTWARE\PlayOnlineEU\InstallFolder";
        private const string Ffxi = @"SOFTWARE\Classes\CLSID\{989D790D-6236-11D4-80E9-00105A81E890}\InprocServer32";
        private readonly string sandbox = @"Software\VanadreamsTests-" + Guid.NewGuid().ToString("N");
        private RegistryKey machine;

        [TestInitialize]
        public void Setup()
        {
            machine = Registry.CurrentUser.CreateSubKey(sandbox);
        }

        [TestCleanup]
        public void Cleanup()
        {
            machine.Dispose();
            Registry.CurrentUser.DeleteSubKeyTree(sandbox, false);
        }

        [TestMethod]
        public void RestoreSteamPathsAndTypesEvenAfterFailedLaunch()
        {
            const string steam = @"%ProgramFiles(x86)%\Steam\steamapps\common\FFXI\";
            using (var key = machine.CreateSubKey(Us))
            {
                key.SetValue("0001", steam, RegistryValueKind.ExpandString);
                key.SetValue("1000", @"E:\Steam\Viewer");
                key.SetValue("Other", 42);
            }
            using (var key = machine.CreateSubKey(Ffxi))
                key.SetValue("", steam + "FFXi.dll", RegistryValueKind.ExpandString);
            Assert.ThrowsException<ApplicationException>(() =>
            {
                using (var changes = new RegistrationChanges(machine, Root, 1))
                {
                    changes.Apply();
                    using (var key = machine.OpenSubKey(Us))
                    {
                        Assert.AreEqual(ClientInstall.GameFolder(Root) + "\\", key.GetValue("0001"));
                        Assert.AreEqual(ClientInstall.ViewerFolder(Root), key.GetValue("1000"));
                    }
                    using (var key = machine.OpenSubKey(Ffxi))
                        Assert.AreEqual(Path.Combine(ClientInstall.GameFolder(Root), "FFXi.dll"), key.GetValue(""));
                    throw new ApplicationException();
                }
            });
            using (var key = machine.OpenSubKey(Us))
            {
                Assert.AreEqual(RegistryValueKind.ExpandString, key.GetValueKind("0001"));
                Assert.AreEqual(steam, key.GetValue("0001", null, RegistryValueOptions.DoNotExpandEnvironmentNames));
                Assert.AreEqual(@"E:\Steam\Viewer", key.GetValue("1000"));
                Assert.AreEqual(42, key.GetValue("Other"));
            }
            using (var key = machine.OpenSubKey(Ffxi))
            {
                Assert.AreEqual(RegistryValueKind.ExpandString, key.GetValueKind(""));
                Assert.AreEqual(steam + "FFXi.dll", key.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames));
            }
        }

        [TestMethod]
        public void AmericanPlayLeavesEuropeanSteamAloneAndRemovesNewKeys()
        {
            using (var key = machine.CreateSubKey(Eu)) key.SetValue("0001", @"E:\Steam\FFXI");
            using (var changes = new RegistrationChanges(machine, Root, 1))
            {
                changes.Apply();
                using (var key = machine.OpenSubKey(Eu)) Assert.AreEqual(@"E:\Steam\FFXI", key.GetValue("0001"));
                using (var key = machine.OpenSubKey(Us)) Assert.IsNotNull(key);
            }
            using (var key = machine.OpenSubKey(@"SOFTWARE\PlayOnlineUS")) Assert.IsNull(key);
            using (var key = machine.OpenSubKey(@"SOFTWARE\Classes")) Assert.IsNull(key);
            using (var key = machine.OpenSubKey(Eu)) Assert.AreEqual(@"E:\Steam\FFXI", key.GetValue("0001"));
        }

        [TestMethod]
        public void PreserveMissingValuesAndNewerChanges()
        {
            using (var key = machine.CreateSubKey(Us)) key.SetValue("0001", @"E:\Steam");
            using (var changes = new RegistrationChanges(machine, Root, 1))
            {
                changes.Apply();
                using (var key = machine.OpenSubKey(Us, true)) key.SetValue("0001", @"F:\NewGame");
            }
            using (var key = machine.OpenSubKey(Us))
            {
                Assert.AreEqual(@"F:\NewGame", key.GetValue("0001"));
                Assert.IsNull(key.GetValue("1000"));
            }
        }

        [TestMethod]
        public void ActiveGameBlocksSwitchBeforeAnyWrites()
        {
            using (var connection = new MemoryStream())
            {
                Assert.ThrowsException<InvalidOperationException>(() =>
                    RegistrationSession.RunSwitch(machine, Root, 1, connection, () => true, () => true));
                Assert.AreEqual(0, connection.Length);
            }
            Assert.AreEqual(0, machine.SubKeyCount);
        }

        [TestMethod]
        public void FailedVerificationRollsBackBeforeSignallingReady()
        {
            using (var connection = new MemoryStream())
            {
                Assert.ThrowsException<InvalidOperationException>(() =>
                    RegistrationSession.RunSwitch(machine, Root, 1, connection, () => false, () => false));
                Assert.AreEqual(0, connection.Length);
            }
            Assert.AreEqual(0, machine.SubKeyCount);
        }

        [TestMethod]
        public void ClosingLauncherLeavesGameRegisteredUntilLastWindowExits()
        {
            var name = Guid.NewGuid().ToString("N");
            using (var server = new NamedPipeServerStream(name, PipeDirection.InOut))
            using (var client = new NamedPipeClientStream(".", name, PipeDirection.InOut))
            using (var active = new ManualResetEventSlim())
            using (var checkedGame = new ManualResetEventSlim())
            {
                var task = Task.Run(() =>
                {
                    client.Connect(5000);
                    RegistrationSession.RunSwitch(machine, Root, 1, client, () => true, () =>
                    {
                        if (!active.IsSet) return false;
                        checkedGame.Set();
                        return true;
                    });
                });
                server.WaitForConnection();
                Assert.AreEqual(1, server.ReadByte());
                active.Set();
                server.Dispose();
                try
                {
                    Assert.IsTrue(checkedGame.Wait(5000));
                    using (var key = machine.OpenSubKey(Us))
                        Assert.AreEqual(ClientInstall.ViewerFolder(Root), key.GetValue("1000"));
                }
                finally { active.Reset(); }
                Assert.IsTrue(task.Wait(5000));
                Assert.AreEqual(0, machine.SubKeyCount);
            }
        }

        [TestMethod]
        public void OnlyTheRequestedRegionalCoreCanSatisfyTheLoader()
        {
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var game = Directory.CreateDirectory(ClientInstall.GameFolder(path));
            var core = Directory.CreateDirectory(Path.Combine(ClientInstall.ViewerFolder(path), "viewer", "com"));
            try
            {
                File.WriteAllText(Path.Combine(game.FullName, "FFXi.dll"), "");
                File.WriteAllText(Path.Combine(game.FullName, "FFXiMain.dll"), "");
                File.WriteAllText(Path.Combine(core.FullName, "polcore.dll"), "");
                using (var changes = new RegistrationChanges(machine, path, 1))
                {
                    changes.Apply();
                    using (var classes = machine.OpenSubKey(@"SOFTWARE\Classes"))
                    {
                        Assert.IsTrue(RegistrationChanges.RequiredClassesMatch(classes, path, 1));
                        Assert.IsFalse(RegistrationChanges.RequiredClassesMatch(classes, path, 2));
                        using (var entry = machine.OpenSubKey(Ffxi, true)) entry.DeleteValue("");
                        Assert.IsFalse(RegistrationChanges.RequiredClassesMatch(classes, path, 1));
                    }
                }
            }
            finally { Directory.Delete(path, true); }
        }

        [TestMethod]
        public void OtherServerCanUseItsOwnCopyOrTheRememberedGameAfterVanadreams()
        {
            var parent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var other = Path.Combine(parent, "Classic");
            var steam = Path.Combine(parent, "Steam");
            try
            {
                foreach (var copy in new[] { other, steam })
                {
                    var game = Directory.CreateDirectory(ClientInstall.GameFolder(copy));
                    var core = Directory.CreateDirectory(Path.Combine(ClientInstall.ViewerFolder(copy), "viewer", "com"));
                    File.WriteAllText(Path.Combine(game.FullName, "FFXi.dll"), "");
                    File.WriteAllText(Path.Combine(game.FullName, "FFXiMain.dll"), "");
                    File.WriteAllText(Path.Combine(core.FullName, "polcore.dll"), "");
                }
                var profile = new Profile { Command = new LoaderCommand { Server = "classic.example.org" },
                    GameFolder = ClientInstall.GameFolder(other) };
                Assert.IsFalse(profile.IsVanadreams);
                using (var key = machine.CreateSubKey(Us))
                    key.SetValue("0001", ClientInstall.GameFolder(steam));
                foreach (var target in new[] { Root, ProfileClient.OtherGameRoot(profile, steam) })
                {
                    using (var connection = new MemoryStream())
                        RegistrationSession.RunSwitch(machine, target, 1, connection, () =>
                        {
                            using (var key = machine.OpenSubKey(Us))
                                return Equals(ClientInstall.GameFolder(target) + "\\", key.GetValue("0001"));
                        }, () => false);
                    using (var key = machine.OpenSubKey(Us))
                        Assert.AreEqual(ClientInstall.GameFolder(steam), key.GetValue("0001"));
                }
                Assert.AreEqual(other, ProfileClient.OtherGameRoot(profile, steam));
                profile.GameFolder = "";
                Assert.AreEqual(steam, ProfileClient.OtherGameRoot(profile, steam));
                Assert.IsNull(ProfileClient.OtherGameRoot(profile, null));
            }
            finally { Directory.Delete(parent, true); }
        }
    }
}
