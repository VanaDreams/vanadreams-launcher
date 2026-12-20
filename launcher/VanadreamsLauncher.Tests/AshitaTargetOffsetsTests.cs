using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class AshitaTargetOffsetsTests
    {
        private const string Old = "; keep\r\n[other]\r\noffset1 = 0x02F0\r\n[target.target]\r\noffset1 = 0x02F0 ; raw\r\noffset2 = 0x01\r\n[last]\r\noffset1 = 0x02F0\r\n";
        private const string Fixed = "; keep\r\n[other]\r\noffset1 = 0x02F0\r\n[target.target]\r\noffset1 = 0x02F4 ; raw\r\noffset2 = 0x01\r\n[last]\r\noffset1 = 0x02F0\r\n";

        [TestMethod]
        public void OnlyChangesTargetOffsetAndPreservesLayout()
        {
            Assert.AreEqual(Fixed, AshitaTargetOffsets.Patch(Old));
            Assert.AreEqual("[target.target]\noffset1 = 0x02F4", AshitaTargetOffsets.Patch("[target.target]\noffset1 = 0x02f0"));
            Assert.IsNull(AshitaTargetOffsets.Patch(Fixed));
            Assert.IsNull(AshitaTargetOffsets.Patch("[target.target]\noffset1 = 0x02F8"));
            Assert.IsNull(AshitaTargetOffsets.Patch("[other]\noffset1 = 0x02F0"));
            Assert.IsNull(AshitaTargetOffsets.Patch("[target.target]\noffset1 = 0x02F0\noffset1 = 0x02F0"));
            Assert.IsNull(AshitaTargetOffsets.Patch("[target.target]\noffset1 = 0x02F0\n[target.target]\noffset1 = 0x02F0"));
        }

        [TestMethod]
        public void PatchesSupportedLaunchThenRestoresOnDifferentProfile()
        {
            WithFile(Old, (root, path) =>
            {
                var backup = path + ".vanadreams-target-offset.bak";
                AshitaTargetOffsets.PrepareForLaunch(root, true, "30260904_2");
                AshitaTargetOffsets.PrepareForLaunch(root, true, null);
                AshitaTargetOffsets.PrepareForLaunch(root, false, AshitaTargetOffsets.SupportedClient);
                Assert.AreEqual(Old, File.ReadAllText(path));
                Assert.IsFalse(File.Exists(backup));

                AshitaTargetOffsets.PrepareForLaunch(root, true, AshitaTargetOffsets.SupportedClient);
                Assert.AreEqual(Fixed, File.ReadAllText(path));
                Assert.AreEqual(Old, File.ReadAllText(backup));
                AshitaTargetOffsets.PrepareForLaunch(root, true, AshitaTargetOffsets.SupportedClient);
                Assert.AreEqual(Old, File.ReadAllText(backup));

                AshitaTargetOffsets.PrepareForLaunch(root, false, "30261204_0");
                Assert.AreEqual(Old, File.ReadAllText(path));
                AshitaTargetOffsets.PrepareForLaunch(root, true, AshitaTargetOffsets.SupportedClient);
                Assert.AreEqual(Fixed, File.ReadAllText(path));
                AshitaTargetOffsets.PrepareForLaunch(root, true, "30261204_0");
                Assert.AreEqual(Old, File.ReadAllText(path));
            });
        }

        [TestMethod]
        public void DoesNotRevertPlayerEditsOrAlreadyCorrectManualSetting()
        {
            WithFile(Fixed, (root, path) =>
            {
                AshitaTargetOffsets.PrepareForLaunch(root, true, AshitaTargetOffsets.SupportedClient);
                AshitaTargetOffsets.PrepareForLaunch(root, false, null);
                Assert.AreEqual(Fixed, File.ReadAllText(path));
                Assert.IsFalse(File.Exists(path + ".vanadreams-target-offset.bak"));
            });
            WithFile(Old, (root, path) =>
            {
                AshitaTargetOffsets.PrepareForLaunch(root, true, AshitaTargetOffsets.SupportedClient);
                File.AppendAllText(path, "; player edit");
                AshitaTargetOffsets.PrepareForLaunch(root, false, null);
                Assert.AreEqual(Fixed + "; player edit", File.ReadAllText(path));
            });
        }

        private static void WithFile(string contents, Action<string, string> test)
        {
            var root = Path.Combine(Path.GetTempPath(), "vd-offset-test-" + Guid.NewGuid().ToString("N"));
            var config = Path.Combine(root, "config", "ashita");
            Directory.CreateDirectory(config);
            var path = Path.Combine(config, "ashita.offsets.ini");
            try { File.WriteAllText(path, contents); test(root, path); }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                var backup = path + ".vanadreams-target-offset.bak";
                if (File.Exists(backup)) File.Delete(backup);
                Directory.Delete(config);
                Directory.Delete(Path.GetDirectoryName(config));
                Directory.Delete(root);
            }
        }
    }
}
