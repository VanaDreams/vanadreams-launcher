using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Vanadreams.Services
{
    /// <summary>One addon folder or LuAshitacast profile the guard keeps out of the game.</summary>
    public sealed class BlockedAddon
    {
        public string Name { get; set; }        // the addon folder's name, or the profile's file name
        public string Path { get; set; }        // what was found: an addons\ folder or a profile .lua
        public string File { get; set; }        // the Lua file that gave it away (null for a match on the name alone)
        public int Line { get; set; }           // 1-based line in File, 0 when there is none
        public string Rule { get; set; }        // AddonGuard.NpcCollision | AddonGuard.AutoWeaponskill | AddonGuard.ByName
        public string Reason { get; set; }
        public bool IsProfile { get; set; }
        public string BoxPath { get; set; }     // where it goes under blocked-addons\, for a find in another client's folder; null for Ashita's
        public string MovedTo { get; set; }     // where Quarantine put it; null when it could not be moved
    }

    /// <summary>
    /// Keeps addons Vanadreams does not allow out of the Ashita folder before every Vanadreams Play.
    ///
    /// 29 Nov 2026, Ferrin: Casper2, a modified casper that also removes collision with NPCs and monsters, is not
    /// allowed; the original casper (players only) still is. Addons that use weaponskills by themselves are not
    /// allowed either.
    ///
    /// Collision is worked out by the client alone and the server is never told, and a weaponskill an addon queues
    /// reaches the server exactly like one from a macro, so the server cannot tell either apart. The launcher is
    /// where it can be stopped: Ashita loads an addon from addons\&lt;name&gt;\&lt;name&gt;.lua, so a folder that is not
    /// there cannot be loaded, by the startup script or by hand.
    ///
    /// Addons are recognised by what they do, not only by name, so a renamed copy is caught as well:
    /// - NPC collision: the file writes Render.Flags0 (the no-collide bit casper sets) and handles packet 0x000E,
    ///   the NPC and monster update. The original casper handles only 0x000D, the player update.
    /// - Auto weaponskill: the file holds a /ws or /weaponskill command, and somewhere a TP test (tp &gt;= x,
    ///   GetTP() or GetMemberTP(0) &gt; x) is followed within 12 lines, in the same function, by a command or packet being sent. That is AutoWS (lorand,
    ///   Icydeath, Lygre, GTTFFXI, ChrisTitusTech), autoWeaponskill, ws, AutoChain, AutoSkillchains and AutoMe, Singer's
    ///   Mordant Rime, and the auto-WS parts of Selindrile's libs. None of Ashita's 82 own addons, LuAshitacast,
    ///   XIUI, VanaGear or any other Vanadreams addon match.
    /// - By name: autows and the names in catalog.json's "blockedAddons", for anything the two tests miss.
    ///
    /// What is found is moved, never deleted, to blocked-addons\ beside addons\, silently: the player is not told
    /// (Ferrin, 29 Nov 2026). The launcher log records each move. LuAshitacast profiles (config\addons\luashitacast) are checked the same way, because a profile is
    /// run every frame and can fire weaponskills on its own.
    /// </summary>
    public static class AddonGuard
    {
        public const string NpcCollision = "npc-collision";
        public const string AutoWeaponskill = "auto-weaponskill";
        public const string ByName = "name";
        public const string QuarantineFolderName = "blocked-addons";

        /// <summary>Names blocked even when no catalogue was read. Compared without case, spaces, '-', '_' or '.'.</summary>
        public static readonly IReadOnlyDictionary<string, string> BuiltInNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["casper2"] = "Casper2 removes collision with NPCs and monsters. The original casper (players only) is still allowed.",
            ["autows"] = "Uses weaponskills by itself.",
            ["autoweaponskill"] = "Uses weaponskills by itself.",
        };

        private const int MaxFileBytes = 2 * 1024 * 1024;
        private const int MaxFilesPerAddon = 400;
        private const int SendWindow = 12;

        private static readonly Regex FlagsWrite = new Regex(@"Flags0\s*=(?!=)", RegexOptions.CultureInvariant);
        private static readonly Regex NpcPacket = new Regex(@"\b0x0*E\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex WsCommand = new Regex(@"['""]\s*(input\s+)?/(ws|weaponskill)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex TpTest = new Regex(@"((\btp\b|get\w*tp\s*\([^)]*\))\s*(>=|>))|((<=|<)\s*(\w+[.:])*(tp\b|get\w*tp\s*\())", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex NewFunction = new Regex(@"\bfunction\b", RegexOptions.CultureInvariant);
        private static readonly Regex Send = new Regex(@"QueueCommand|vana\.(chat\.)?(run|command|send|say)\w*|send_command|chat\.input|AddOutgoingPacket", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>The folders under addons\ that are Ashita's own shared code, never an addon of their own.</summary>
        private static readonly HashSet<string> NotAddons = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "libs" };

        public static string Normalise(string name) =>
            new string((name ?? "").Where(c => !char.IsWhiteSpace(c) && c != '-' && c != '_' && c != '.').ToArray()).ToLowerInvariant();

        /// <summary>The rule one Lua file breaks, or null. line is the 1-based line that shows it (0 when it is the whole file).</summary>
        public static string Check(string text, out int line)
        {
            line = 0;
            if (string.IsNullOrEmpty(text)) return null;
            var lines = text.Replace("\r\n", "\n").Split('\n');
            if (FlagsWrite.IsMatch(text) && NpcPacket.IsMatch(text))
            {
                line = Array.FindIndex(lines, l => NpcPacket.IsMatch(l)) + 1;
                return NpcCollision;
            }
            if (!WsCommand.IsMatch(text)) return null;
            for (var i = 0; i < lines.Length; i++)
            {
                if (!TpTest.IsMatch(lines[i])) continue;
                var end = Math.Min(lines.Length, i + SendWindow + 1);
                for (var j = i; j < end; j++)
                {
                    if (j > i && NewFunction.IsMatch(lines[j])) break;   // a command handler further down is the player's own key
                    if (Send.IsMatch(lines[j])) { line = i + 1; return AutoWeaponskill; }
                }
            }
            return null;
        }

        public static string ReasonFor(string rule)
        {
            switch (rule)
            {
                case NpcCollision: return "Removes collision with NPCs and monsters (like Casper2). The original casper, players only, is allowed.";
                case AutoWeaponskill: return "Uses weaponskills by itself when TP is high enough.";
                default: return "Not allowed on Vanadreams.";
            }
        }

        /// <summary>Everything under the Ashita folder that must not load. extraNames: catalogue "blockedAddons", name to reason.</summary>
        public static List<BlockedAddon> Scan(string ashitaRoot, IReadOnlyDictionary<string, string> extraNames = null)
        {
            var found = new List<BlockedAddon>();
            if (string.IsNullOrWhiteSpace(ashitaRoot)) return found;
            ScanAddons(Path.Combine(ashitaRoot, "addons"), NamesWith(extraNames), found);
            ScanProfiles(Path.Combine(ashitaRoot, "config", "addons", "luashitacast"), found);
            return found;
        }

        /// <summary>
        /// The same rules over VanaCore's folder, where Ashita and Windower addons each have their own place and a
        /// plugin is one .dll. GearSwap's player files are checked one by one, like LuAshitacast's: a bad one must not
        /// take GearSwap with it.
        /// </summary>
        public static List<BlockedAddon> ScanVanaCore(string root, IReadOnlyDictionary<string, string> extraNames = null)
        {
            var found = new List<BlockedAddon>();
            if (string.IsNullOrWhiteSpace(root)) return found;
            var names = NamesWith(extraNames);
            var gearswap = Path.Combine(root, "addons", "windower", "gearswap");
            var playerFiles = Path.Combine(gearswap, "data") + "\\";
            foreach (var kind in new[] { "ashita", "windower", "vanacore" })
            {
                ScanAddons(Path.Combine(root, "addons", kind), names, found, playerFiles);
                var plugins = Path.Combine(root, "plugins", kind);
                if (!Directory.Exists(plugins)) continue;
                foreach (var dll in SafeFiles(plugins, "*.dll"))
                {
                    string reason;
                    if (names.TryGetValue(Normalise(Path.GetFileNameWithoutExtension(dll)), out reason))
                        found.Add(new BlockedAddon { Name = Path.GetFileName(dll), Path = dll, Rule = ByName, Reason = reason });
                }
            }
            ScanProfiles(playerFiles.TrimEnd('\\'), found);
            ScanProfiles(Path.Combine(root, "config", "addons", "luashitacast"), found);
            foreach (var b in found) b.BoxPath = b.Path.Substring(root.TrimEnd('\\').Length + 1);
            return found;
        }

        /// <summary>The same rules over each profile's mods in VanaClient's folder.</summary>
        public static List<BlockedAddon> ScanVanaClient(string root, IReadOnlyDictionary<string, string> extraNames = null)
        {
            var found = new List<BlockedAddon>();
            var profiles = Path.Combine(root ?? "", "profiles");
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(profiles)) return found;
            var names = NamesWith(extraNames);
            foreach (var profile in SafeDirs(profiles)) ScanAddons(Path.Combine(profile, "mods"), names, found);
            foreach (var b in found) b.BoxPath = b.Path.Substring(root.TrimEnd('\\').Length + 1);
            return found;
        }

        private static Dictionary<string, string> NamesWith(IReadOnlyDictionary<string, string> extraNames)
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in BuiltInNames) names[Normalise(kv.Key)] = kv.Value;
            if (extraNames != null)
                foreach (var kv in extraNames)
                    if (!string.IsNullOrWhiteSpace(kv.Key)) names[Normalise(kv.Key)] = string.IsNullOrWhiteSpace(kv.Value) ? ReasonFor(ByName) : kv.Value;
            return names;
        }

        private static void ScanAddons(string addons, Dictionary<string, string> names, List<BlockedAddon> found, string except = null)
        {
            if (!Directory.Exists(addons)) return;
            foreach (var dir in SafeDirs(addons))
            {
                var name = Path.GetFileName(dir);
                if (NotAddons.Contains(name)) continue;
                string reason;
                if (names.TryGetValue(Normalise(name), out reason))
                {
                    found.Add(new BlockedAddon { Name = name, Path = dir, Rule = ByName, Reason = reason });
                    continue;
                }
                foreach (var file in LuaFiles(dir).Where(f => except == null || !f.StartsWith(except, StringComparison.OrdinalIgnoreCase)).Take(MaxFilesPerAddon))
                {
                    int line;
                    var rule = Check(Read(file), out line);
                    if (rule == null) continue;
                    found.Add(new BlockedAddon { Name = name, Path = dir, File = file, Line = line, Rule = rule, Reason = ReasonFor(rule) });
                    break;
                }
            }
        }

        private static void ScanProfiles(string profiles, List<BlockedAddon> found)
        {
            if (!Directory.Exists(profiles)) return;
            foreach (var file in LuaFiles(profiles))
            {
                int line;
                var rule = Check(Read(file), out line);
                if (rule == null) continue;
                found.Add(new BlockedAddon { Name = Path.GetFileName(file), Path = file, File = file, Line = line, Rule = rule, Reason = ReasonFor(rule), IsProfile = true });
            }
        }

        /// <summary>
        /// Moves each find to blocked-addons\ (addons\x to blocked-addons\x, a profile to blocked-addons\luashitacast\...),
        /// with a date added when that name is already taken. Returns the ones that could not be moved.
        /// </summary>
        public static List<BlockedAddon> Quarantine(string ashitaRoot, IEnumerable<BlockedAddon> found, DateTime now)
        {
            var failed = new List<BlockedAddon>();
            var box = Path.Combine(ashitaRoot, QuarantineFolderName);
            var profiles = Path.Combine(ashitaRoot, "config", "addons", "luashitacast");
            foreach (var b in found ?? Enumerable.Empty<BlockedAddon>())
            {
                try
                {
                    string target;
                    if (b.BoxPath != null)
                    {
                        target = Free(Path.Combine(box, b.BoxPath), now);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        if (System.IO.File.Exists(b.Path)) System.IO.File.Move(b.Path, target);
                        else Directory.Move(b.Path, target);
                    }
                    else if (b.IsProfile)
                    {
                        var rel = b.Path.Substring(profiles.Length).TrimStart('\\', '/');
                        target = Free(Path.Combine(box, "luashitacast", rel), now);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        System.IO.File.Move(b.Path, target);
                    }
                    else
                    {
                        target = Free(Path.Combine(box, b.Name), now);
                        Directory.CreateDirectory(box);
                        Directory.Move(b.Path, target);
                    }
                    b.MovedTo = target;
                    Log.Info("addon guard moved " + b.Path + " to " + target + " (" + b.Rule + (b.File != null ? ", " + b.File + (b.Line > 0 ? ":" + b.Line : "") : "") + ")");
                }
                catch (Exception ex)
                {
                    Log.Warn("addon guard could not move " + b.Path + ": " + ex.Message);
                    failed.Add(b);
                }
            }
            return failed;
        }

        /// <summary>What to tell the player when something could not be moved and Play is stopped, or null.</summary>
        public static string StuckSentence(IList<BlockedAddon> stuck, OtherClient client = null)
        {
            if (stuck == null || stuck.Count == 0) return null;
            if (client != null) return UiText.T(client.InUse);
            return UiText.T("Some files in the Ashita folder are in use, so the game cannot start yet. Close the game if it is open, and any program showing the Ashita folder, then press Play again.");
        }

        private static string Free(string path, DateTime now)
        {
            if (!System.IO.File.Exists(path) && !Directory.Exists(path)) return path;
            var dir = Path.GetDirectoryName(path);
            var ext = Path.GetExtension(path);
            var stem = Path.GetFileNameWithoutExtension(path);
            for (var n = 0; ; n++)
            {
                var candidate = Path.Combine(dir, stem + "-" + now.ToString("yyyyMMdd-HHmmss") + (n > 0 ? "-" + n : "") + ext);
                if (!System.IO.File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
            }
        }

        private static IEnumerable<string> SafeDirs(string dir)
        {
            try { return Directory.GetDirectories(dir); }
            catch (Exception ex) { Log.Warn("addon guard: " + ex.Message); return new string[0]; }
        }

        private static IEnumerable<string> SafeFiles(string dir, string pattern)
        {
            try { return Directory.GetFiles(dir, pattern); }
            catch (Exception ex) { Log.Warn("addon guard: " + ex.Message); return new string[0]; }
        }

        private static IEnumerable<string> LuaFiles(string dir)
        {
            try { return Directory.EnumerateFiles(dir, "*.lua", SearchOption.AllDirectories).ToList(); }
            catch (Exception ex) { Log.Warn("addon guard: " + ex.Message); return new string[0]; }
        }

        private static string Read(string file)
        {
            try
            {
                var info = new FileInfo(file);
                if (info.Length > MaxFileBytes) return null;
                return System.IO.File.ReadAllText(file);
            }
            catch (Exception) { return null; }
        }
    }
}
