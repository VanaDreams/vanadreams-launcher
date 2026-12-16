using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Vanadreams.Services
{
    // Keep this override tied to the game build VanaDreams distributes, not the Ashita update version.
    public static class AshitaTargetOffsets
    {
        public const string SupportedClient = "30260904_1";
        private const string BackupSuffix = ".vanadreams-target-offset.bak";
        private static readonly Encoding ByteEncoding = Encoding.GetEncoding(28591);
        private static readonly Regex Section = new Regex(@"^[ \t]*\[(?<name>[^\]\r\n]+)\][ \t]*(?:[;#][^\r\n]*)?\r?$",
            RegexOptions.Multiline | RegexOptions.CultureInvariant);
        private static readonly Regex Key = new Regex(@"^[ \t]*offset1[ \t]*=[^\r\n]*\r?$",
            RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex ShippedValue = new Regex(@"^(?<prefix>[ \t]*offset1[ \t]*=[ \t]*)0x02f0(?<end>[ \t]*(?:[;#][^\r\n]*)?\r?)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Return null for unfamiliar or ambiguous settings rather than inserting or guessing.
        public static string Patch(string ini)
        {
            if (string.IsNullOrEmpty(ini)) return null;
            var sections = Section.Matches(ini);
            Match target = null;
            var end = ini.Length;
            foreach (Match section in sections)
            {
                if (string.Equals(section.Groups["name"].Value, "target.target", StringComparison.OrdinalIgnoreCase))
                {
                    if (target != null) return null;
                    target = section;
                }
                else if (target != null && end == ini.Length) end = section.Index;
            }
            if (target == null) return null;
            var start = target.Index + target.Length;
            var keys = Key.Matches(ini.Substring(start, end - start));
            if (keys.Count != 1) return null;
            var line = keys[0];
            if (!ShippedValue.IsMatch(line.Value)) return null;
            var offset = start + line.Index;
            return ini.Substring(0, offset) + ShippedValue.Replace(line.Value, "${prefix}0x02F4${end}") +
                ini.Substring(offset + line.Length);
        }

        public static void PrepareForLaunch(string ashitaRoot, bool vanadreamsProfile, string installedClient)
        {
            if (string.IsNullOrWhiteSpace(ashitaRoot)) return;
            var path = Path.Combine(ashitaRoot, "config", "ashita", "ashita.offsets.ini");
            var backup = path + BackupSuffix;
            try
            {
                if (!File.Exists(path)) return;
                var current = ByteEncoding.GetString(File.ReadAllBytes(path));
                if (vanadreamsProfile && string.Equals(installedClient, SupportedClient, StringComparison.Ordinal))
                {
                    var patched = Patch(current);
                    if (patched == null) return;
                    Replace(path, patched, backup);
                    Log.Info("Adjusted Ashita target offset for the VanaDreams 30260904_1 client.");
                }
                else if (File.Exists(backup))
                {
                    // A shared Ashita install may also run retail. Restore only a byte-for-byte match
                    // of our own change; never overwrite someone's manual edits or a fresh upstream update.
                    var original = ByteEncoding.GetString(File.ReadAllBytes(backup));
                    if (!string.Equals(current, Patch(original), StringComparison.Ordinal)) return;
                    Replace(path, original, null);
                }
            }
            catch (IOException ex) { Log.Warn("Ashita target offset left unchanged: " + ex.Message); }
            catch (UnauthorizedAccessException ex) { Log.Warn("Ashita target offset left unchanged: " + ex.Message); }
        }

        private static void Replace(string path, string text, string backup)
        {
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, ByteEncoding.GetBytes(text));
                File.Replace(temp, path, backup);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }
}
