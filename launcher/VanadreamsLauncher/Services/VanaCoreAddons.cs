using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Vanadreams.Services
{
    /// <summary>
    /// Ticked addons in VanaCore (Seeder, "VanaCore in the launcher: contract", "Ticked addons go to VanaCore").
    ///
    /// Only the items the catalogue marks "vanacore" are ever copied. The files come from the player's Ashita folder,
    /// which the launcher has already brought up to date. VanaCore loads what its own scripts\boot.txt names, and takes
    /// a line out when the player switches that addon off in the game. So a line is added once, when the tick is new,
    /// and removed once, when the tick goes; in between it is the player's.
    /// </summary>
    public static class VanaCoreAddons
    {
        private const string GivenFile = ".vanadreams-addons";
        // one byte, one character: what the player wrote in the script comes back out as it was, whatever its encoding
        private static readonly Encoding Bytes = Encoding.GetEncoding(28591);
        private static readonly string[] Kinds = { "ashita", "vanacore", "windower" };

        /// <summary>The addons that can go to VanaCore.</summary>
        public static List<CatalogItem> Offered(Catalog catalog) =>
            catalog.Items.Where(i => i.InVanaCore && i.LoadKind == LoadKind.Addon && IsPlainName(i.LoadName)).ToList();

        /// <summary>Bring VanaCore in step with the ticks. enabled is the player's list, as the Ashita script gets it.</summary>
        public static void Apply(string root, string ashitaRoot, Catalog catalog, IEnumerable<string> enabled)
        {
            if (VanaCore.IsRunning(root)) return;
            var ticked = catalog.ScriptEntries(AddonActions.Available(catalog, enabled, ashitaRoot)).Select(e => e.Id).ToList();
            var boot = Path.Combine(root, "scripts", "boot.txt");
            var givenPath = Path.Combine(root, GivenFile);
            var before = File.Exists(boot) ? File.ReadAllText(boot, Bytes) : "";
            var given = File.Exists(givenPath) ? File.ReadAllLines(givenPath).Where(IsPlainName).ToList() : new List<string>();
            var now = new List<string>();
            var script = before;
            foreach (var item in Offered(catalog))
            {
                var name = item.LoadName;
                if (!ticked.Contains(item.Id, StringComparer.OrdinalIgnoreCase)) continue;
                var was = given.Contains(name, StringComparer.OrdinalIgnoreCase);
                try { CopyAddon(Path.Combine(ashitaRoot, "addons", name), Path.Combine(root, "addons", "ashita", name)); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    Log.Warn(name + " not copied to VanaCore, will try again: " + ex.Message);
                    if (was) now.Add(name);
                    continue;
                }
                if (!was) script = AddLine(script, name);
                now.Add(name);
            }
            // also what the catalogue no longer marks: an addon found to be bad in VanaCore stops loading there
            foreach (var name in given.Where(n => !now.Contains(n, StringComparer.OrdinalIgnoreCase))) script = RemoveLine(script, name);

            if (script != before)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(boot));
                File.WriteAllText(boot, script, Bytes);
            }
            if (!now.SequenceEqual(given)) File.WriteAllLines(givenPath, now);
            Log.Info("VanaCore addons: " + (now.Count == 0 ? "none" : string.Join(", ", now)));
        }

        /// <summary>
        /// The files the launcher installed (RepoSync's list), copied where they differ. What the addon or the player
        /// put beside them stays. A folder with no list is from before there was one: all of it is the addon.
        /// </summary>
        private static void CopyAddon(string from, string to)
        {
            var files = RepoSync.ReadManifest(from).Where(RepoSync.IsSafeRel).ToList();
            if (files.Count == 0)
                files = Directory.GetFiles(from, "*", SearchOption.AllDirectories).Select(f => f.Substring(from.Length + 1).Replace('\\', '/')).ToList();
            files = files.Where(f => File.Exists(RepoSync.LocalPath(from, f))).ToList();
            foreach (var rel in files)
            {
                var source = RepoSync.LocalPath(from, rel);
                var target = RepoSync.LocalPath(to, rel);
                if (File.Exists(target) && new FileInfo(target).Length == new FileInfo(source).Length &&
                    RepoSync.GitBlobSha(target) == RepoSync.GitBlobSha(source)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(source, target, true);
            }
            foreach (var old in RepoSync.ReadManifest(to).Where(RepoSync.IsSafeRel).Except(files, StringComparer.OrdinalIgnoreCase))
                if (File.Exists(RepoSync.LocalPath(to, old))) File.Delete(RepoSync.LocalPath(to, old));
            RepoSync.WriteManifest(to, files);
        }

        // ---- scripts\boot.txt ----

        public static string AddLine(string script, string name)
        {
            if (Lines(script).Any(l => NamesIn(l).Contains(name, StringComparer.OrdinalIgnoreCase))) return script;
            var end = script.Length == 0 || script.EndsWith("\n") ? "" : "\r\n";
            return script + end + "/addon load " + name + " ashita\r\n";
        }

        public static string RemoveLine(string script, string name)
        {
            var kept = new StringBuilder();
            foreach (var line in Lines(script))
            {
                var names = NamesIn(line);
                if (!names.Contains(name, StringComparer.OrdinalIgnoreCase)) { kept.Append(line); continue; }
                var others = names.Where(n => !string.Equals(n, name, StringComparison.OrdinalIgnoreCase)).ToList();
                if (others.Count == 0) continue;
                var kind = Words(line).Skip(2).Where(w => Kinds.Contains(w, StringComparer.OrdinalIgnoreCase));
                kept.Append(string.Join(" ", new[] { "/addon load" }.Concat(others).Concat(kind))).Append("\r\n");
            }
            return kept.ToString();
        }

        /// <summary>The addons a line loads: "/addon load a [b] [ashita]", with one slash or two. None for any other line.</summary>
        private static List<string> NamesIn(string line)
        {
            var words = Words(line);
            if (words.Length < 3 || !string.Equals(words[0].TrimStart('/'), "addon", StringComparison.OrdinalIgnoreCase) || words[0][0] != '/' ||
                !string.Equals(words[1], "load", StringComparison.OrdinalIgnoreCase)) return new List<string>();
            return words.Skip(2).Where(w => !Kinds.Contains(w, StringComparer.OrdinalIgnoreCase)).ToList();
        }

        private static string[] Words(string line) => line.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

        /// <summary>Each line with its own line ending, so the ones not touched go back exactly as they were.</summary>
        private static IEnumerable<string> Lines(string script)
        {
            for (int at = 0, next; at < script.Length; at = next)
            {
                var cut = script.IndexOf('\n', at);
                next = cut < 0 ? script.Length : cut + 1;
                yield return script.Substring(at, next - at);
            }
        }

        private static bool IsPlainName(string name) =>
            !string.IsNullOrEmpty(name) && name.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_');
    }
}
