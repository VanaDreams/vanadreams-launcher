using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Vanadreams.Services
{
    /// <summary>
    /// A temporary switch edits only the paths used by the loader. Running regsvr32 or the
    /// installer here would also change unrelated viewer classes, language and controller settings.
    /// Capture all originals before writing, including missing keys and unexpanded strings.
    /// </summary>
    public sealed class RegistrationChanges : IDisposable
    {
        public const string MainClass = "{1027DC46-750D-4B1F-8834-1D25B8BEBAB8}";
        public const string AliasClass = "{0DF0E951-D03C-4A94-90EF-40AE60668F5F}";
        public const string VersionsClass = "{E636B693-A5A7-4161-9F02-D769178DE989}";
        private const string Classes = @"SOFTWARE\Classes\CLSID\";
        private readonly RegistryKey machine;
        private readonly List<string> missingKeys = new List<string>();
        private readonly List<Change> changes = new List<Change>();

        private sealed class Change
        {
            public string Key;
            public string Name;
            public string Target;
            public object Original;
            public RegistryValueKind Kind;
            public bool Written;
        }

        public RegistrationChanges(RegistryKey machine, string root, int lang)
        {
            this.machine = machine;
            var folders = @"SOFTWARE\" + ClientInstall.VendorKey(lang) + @"\InstallFolder";
            var game = ClientInstall.GameFolder(root);
            var viewer = ClientInstall.ViewerFolder(root);
            Capture(folders, "0001", game + "\\");
            Capture(folders, "1000", viewer);

            var core = Path.Combine(viewer, "viewer", "com", "polcore.dll");
            if (lang == 2 && File.Exists(Path.Combine(viewer, "viewer", "com", "polcoreeu.dll")))
                core = Path.Combine(viewer, "viewer", "com", "polcoreeu.dll");
            CaptureClass(ClientInstall.PolcoreClsids[lang], core, true);
            CaptureClass(ClientInstall.FfxiEntryClsid, Path.Combine(game, "FFXi.dll"));
            CaptureClass(MainClass, Path.Combine(game, "FFXiMain.dll"));
            // Some installations also register a second FFXi class and the version reader.
            CaptureClass(AliasClass, Path.Combine(game, "FFXi.dll"));
            var versions = Path.Combine(game, "FFXiVersions.dll");
            if (File.Exists(versions))
                CaptureClass(VersionsClass, versions, true);
        }

        public static bool RequiredClassesMatch(RegistryKey classes, string root, int lang)
        {
            var game = ClientInstall.GameFolder(root);
            var core = Path.Combine(ClientInstall.ViewerFolder(root), "viewer", "com");
            return MatchesClass(classes, ClientInstall.FfxiEntryClsid, Path.Combine(game, "FFXi.dll")) &&
                   MatchesClass(classes, MainClass, Path.Combine(game, "FFXiMain.dll")) &&
                   (MatchesClass(classes, ClientInstall.PolcoreClsids[lang], Path.Combine(core, "polcore.dll")) ||
                    MatchesClass(classes, ClientInstall.PolcoreClsids[lang], Path.Combine(core, "polcoreeu.dll")));
        }

        private static bool MatchesClass(RegistryKey classes, string id, string expected)
        {
            using (var key = classes.OpenSubKey(@"CLSID\" + id + @"\InprocServer32"))
            {
                var path = key?.GetValue("") as string;
                return GameRegistration.SameFolder(path?.Trim().Trim('"'), expected) && File.Exists(expected);
            }
        }

        private void CaptureClass(string id, string path, bool apartment = false)
        {
            var key = Classes + id + @"\InprocServer32";
            Capture(key, "", path);
            if (apartment && changes.Last().Original == null)
                Capture(key, "ThreadingModel", "Apartment", onlyIfMissing: true);
        }

        private void Capture(string path, string name, string target, bool onlyIfMissing = false)
        {
            using (var key = machine.OpenSubKey(path))
            {
                var change = new Change { Key = path, Name = name, Target = target };
                if (key != null && key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    if (onlyIfMissing) return;
                    change.Kind = key.GetValueKind(name);
                    change.Original = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    if (change.Original == null) throw new IOException("Cannot preserve registry value " + path);
                }
                if (key == null)
                {
                    var parent = path;
                    while (parent != null && !missingKeys.Contains(parent))
                    {
                        using (var existing = machine.OpenSubKey(parent))
                            if (existing != null) break;
                        missingKeys.Add(parent);
                        parent = Path.GetDirectoryName(parent);
                    }
                }
                changes.Add(change);
            }
        }

        public void Apply()
        {
            foreach (var change in changes)
            {
                if (change.Kind == RegistryValueKind.String && Equals(change.Original, change.Target)) continue;
                using (var key = machine.CreateSubKey(change.Key))
                {
                    key.SetValue(change.Name, change.Target, RegistryValueKind.String);
                    change.Written = true;
                }
            }
        }

        public void Dispose()
        {
            // Leave a newer registration alone if another installer changed it during play.
            foreach (var change in changes.Where(c => c.Written).Reverse())
            {
                using (var key = machine.OpenSubKey(change.Key, true))
                {
                    if (key == null || !Equals(key.GetValue(change.Name, null,
                        RegistryValueOptions.DoNotExpandEnvironmentNames), change.Target) ||
                        key.GetValueKind(change.Name) != RegistryValueKind.String) continue;
                    if (change.Original == null) key.DeleteValue(change.Name);
                    else key.SetValue(change.Name, change.Original, change.Kind);
                    change.Written = false;
                }
            }
            foreach (var path in missingKeys.OrderByDescending(p => p.Length))
            {
                using (var key = machine.OpenSubKey(path))
                    if (key == null || key.ValueCount != 0 || key.SubKeyCount != 0) continue;
                machine.DeleteSubKey(path, false);
            }
        }
    }
}
