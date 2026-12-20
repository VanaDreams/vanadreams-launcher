using System;
using System.IO;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass, DoNotParallelize]
    public class AddonActionsTests
    {
        [TestMethod]
        public void AddonsExposeToolsWithoutAnInstall()
        {
            Assert.IsFalse(string.IsNullOrEmpty(AddonActions.Detail("vanafish")));
            Assert.IsFalse(string.IsNullOrEmpty(AddonActions.Detail("vanatunes")));
            Assert.IsNull(AddonActions.Detail("unrelated"));
            Assert.AreNotEqual(AddonActions.Startup(true,true,false), AddonActions.Startup(false,true,false));
            Assert.AreNotEqual(AddonActions.Startup(true,true,false), AddonActions.Startup(true,true,true));
        }

        [TestMethod]
        public void FirstInstallEnablesMusicButUpdatesRespectTheSavedPreference()
        {
            var music = new CatalogItem { Id = "vanatunes", Source = SourceType.RepoFolder };
            var ids = new List<string>();
            AddonActions.EnableOnInstall(ids, music, true);
            Assert.AreEqual(0, ids.Count);
            AddonActions.EnableOnInstall(ids, music, false);
            AddonActions.EnableOnInstall(ids, music, true);
            CollectionAssert.AreEqual(new[] { "vanatunes" }, ids);
        }

        [TestMethod]
        public void SaveDistinguishesNoAshitaMissingAddonWrittenScriptAndFailedWrite()
        {
            var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "vl-" + Guid.NewGuid().ToString("N"))).FullName;
            var previous = LauncherSettings.DataOverride;
            var log = Log.Path;
            try
            {
                LauncherSettings.DataOverride = root;
                var app = new AppState();
                app.Settings.AshitaRoot = root;
                app.Catalog.Items.Clear();
                app.Catalog.Items.Add(new CatalogItem { Id = "vanafish", Kind = "addon", Source = SourceType.RepoFolder, Load = "/addon load vanafish" });
                app.Settings.EnabledAddons = new List<string> { "vanafish" };
                Assert.IsFalse(app.ApplyEnabledAddons());
                File.WriteAllText(Path.Combine(root, "Ashita-cli.exe"), "");
                Assert.IsTrue(app.ApplyEnabledAddons());
                var script = Path.Combine(root, "scripts", "vanadreams.txt");
                Assert.IsFalse(File.ReadAllText(script).Contains("/addon load vanafish"));
                var marker = app.Catalog.Find("vanafish").InstalledMarker(root);
                Directory.CreateDirectory(Path.GetDirectoryName(marker));
                File.WriteAllText(marker, "");
                Assert.IsTrue(app.ApplyEnabledAddons());
                StringAssert.Contains(File.ReadAllText(script), "/addon load vanafish");
                using (File.Open(script, FileMode.Open, FileAccess.Read, FileShare.Read))
                    Assert.ThrowsException<IOException>(() => app.ApplyEnabledAddons());
            }
            finally
            {
                LauncherSettings.DataOverride = previous;
                Log.Path = log;
                LoaderCommand.ResetServers();
                Directory.Delete(root, true);
            }
        }
    }
}
