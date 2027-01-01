using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Vanadreams.Services
{
    /// <summary>
    /// Carries a few chunks of a pack author's game file onto the player's own current copy of that file.
    ///
    /// A DAT is a run of chunks, each with a 16-byte header: four letters of name, then a 32-bit word whose low 7 bits are
    /// the chunk's type and whose next 19 bits are its size in 16-byte units. XI-Vision's ROM/119/51.DAT is an older
    /// client's interface file; loaded as it is, it lacks what newer clients draw and can crash them. Its own changes are a
    /// few textures (arrows, buttons, font, gauge), so the launcher lays exactly those chunks over the player's own current
    /// file and writes the result into the overlay. Nothing of Square Enix's is hosted and the author's file is only read.
    /// A chunk is carried only when both files hold it with the same name, type and size; anything else is left as it is.
    /// </summary>
    public static class DatPatch
    {
        public sealed class Chunk
        {
            public int Pos { get; set; }
            public string Name { get; set; }
            public int Type { get; set; }
            public int Size { get; set; }
        }

        /// <summary>The chunks of a DAT, in order. Stops at the first header that does not fit the file.</summary>
        public static List<Chunk> Chunks(byte[] d)
        {
            var list = new List<Chunk>();
            var p = 0;
            while (d != null && p + 16 <= d.Length)
            {
                var w = BitConverter.ToUInt32(d, p + 4);
                var size = (int)((w >> 7) & 0x7ffff) * 16;
                if (size < 16 || p + size > d.Length) break;
                list.Add(new Chunk { Pos = p, Name = Encoding.ASCII.GetString(d, p, 4), Type = (int)(w & 0x7f), Size = size });
                p += size;
            }
            return list;
        }

        /// <summary>A catalogue spec is the four-letter chunk name, a colon and the type: "anc :32".</summary>
        public static bool TryParseSpec(string spec, out string name, out int type)
        {
            name = null; type = 0;
            if (string.IsNullOrEmpty(spec) || spec.Length < 6 || spec[4] != ':') return false;
            name = spec.Substring(0, 4);
            return int.TryParse(spec.Substring(5), out type);
        }

        /// <summary>
        /// A copy of target with the named chunks taken from donor. Copied counts the chunks carried over; Skipped says why
        /// each of the others was not (missing from one file, or a different size).
        /// </summary>
        public static byte[] Transplant(byte[] target, byte[] donor, IEnumerable<string> specs, out int copied, out List<string> skipped)
        {
            copied = 0;
            skipped = new List<string>();
            var result = (byte[])target.Clone();
            var t = Chunks(target);
            var d = Chunks(donor);
            foreach (var spec in specs ?? Enumerable.Empty<string>())
            {
                if (!TryParseSpec(spec, out var name, out var type)) { skipped.Add(spec + ": not a name:type spec"); continue; }
                var from = d.FirstOrDefault(c => c.Name == name && c.Type == type);
                var to = t.FirstOrDefault(c => c.Name == name && c.Type == type);
                if (from == null || to == null) { skipped.Add(spec + ": not in " + (from == null ? "the pack's file" : "your file")); continue; }
                if (from.Size != to.Size) { skipped.Add(spec + ": different size"); continue; }
                Buffer.BlockCopy(donor, from.Pos, result, to.Pos, to.Size);
                copied++;
            }
            return result;
        }

        /// <summary>
        /// True when own holds every menu layout and data chunk (types 48 and 49) that reference holds, by name and count.
        /// A current client's file has all of a clean March 2026 file's and more; an old mod's copy, such as XI-Vision's
        /// 2018 51.DAT, lacks twelve and carries an older, smaller quest menu layout, which crashes the game on Quests.
        /// </summary>
        public static bool HasLayoutOf(byte[] own, byte[] reference)
        {
            Func<byte[], Dictionary<string, int>> layouts = d => Chunks(d).Where(c => c.Type == 48 || c.Type == 49)
                .GroupBy(c => c.Name + ":" + c.Type).ToDictionary(g => g.Key, g => g.Count());
            var mine = layouts(own);
            return layouts(reference).All(r => mine.TryGetValue(r.Key, out var n) && n >= r.Value);
        }

        /// <summary>Menu layouts Square Enix added to 51.DAT in the March 2026 update; XI-Vision's 2018 copy and every older interface mod lack them.</summary>
        public static readonly string[] CurrentLayouts = { "acop", "fp_1", "fp_c", "fp_h", "fp_i", "hold", "itm1", "itm2", "mast", "scml", "sto1", "stor" };

        /// <summary>
        /// True for a ROM/119/51.DAT from an old client, such as XI-Vision's: it reads as a DAT but lacks a current menu
        /// layout, so the game crashes when it opens that menu (Quests). Needs no clean copy to tell, so it is cheap at start.
        /// </summary>
        public static bool IsOldInterface(byte[] d)
        {
            var layouts = new HashSet<string>(Chunks(d).Where(c => c.Type == 48).Select(c => c.Name.TrimEnd(' ', '\0')));
            return layouts.Count > 0 && CurrentLayouts.Any(n => !layouts.Contains(n));
        }

        /// <summary>
        /// When the player's own file is missing or an old mod's copy (see HasLayoutOf), puts the clean file in its place,
        /// keeping theirs beside it as name.old-mod, and returns true: the patch then builds on the clean file. A healthy
        /// file is left exactly as it is. said tells what was done, or why the game folder could not be written.
        /// </summary>
        public static bool RepairOwnFile(string ownFile, string cleanFile, out string said)
        {
            said = null;
            if (File.Exists(ownFile) && HasLayoutOf(File.ReadAllBytes(ownFile), File.ReadAllBytes(cleanFile))) return false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ownFile));
                if (File.Exists(ownFile))
                {
                    var keep = ownFile + ".old-mod";
                    if (File.Exists(keep)) File.Delete(keep);
                    File.Move(ownFile, keep);
                }
                File.Copy(cleanFile, ownFile, true);
                said = "your " + Path.GetFileName(ownFile) + " was an old mod's copy with out-of-date menu layouts; a clean current one was put back (yours is kept as " + Path.GetFileName(ownFile) + ".old-mod)";
            }
            catch (Exception ex) { said = "your " + Path.GetFileName(ownFile) + " is an old mod's copy and could not be replaced in the game folder (" + ex.Message + "); the overlay is built on a clean one"; }
            return true;
        }

        /// <summary>
        /// Reads the player's own file and the pack's, writes the patched copy to outFile (replacing it) and returns a sentence
        /// on what it did. Nothing is written when no chunk could be carried, and the player's own file is never touched.
        /// </summary>
        public static string ApplyToFile(string ownFile, string donorFile, string outFile, IEnumerable<string> specs)
        {
            if (!File.Exists(ownFile)) return "Your own " + Path.GetFileName(ownFile) + " was not found, so the pack's interface tweaks were not applied.";
            var patched = Transplant(File.ReadAllBytes(ownFile), File.ReadAllBytes(donorFile), specs, out var copied, out var skipped);
            if (copied == 0) return "No interface chunk could be carried over" + (skipped.Count > 0 ? " (" + string.Join("; ", skipped) + ")" : "") + ".";
            Directory.CreateDirectory(Path.GetDirectoryName(outFile));
            var temp = outFile + ".vdtmp";
            File.WriteAllBytes(temp, patched);
            if (File.Exists(outFile)) File.Delete(outFile);
            File.Move(temp, outFile);
            return copied + " interface chunk(s) carried onto your file" + (skipped.Count > 0 ? "; left as they were: " + string.Join("; ", skipped) : "") + ".";
        }

        /// <summary>
        /// Builds an overlay's patched file again from the game's current one, keeping the pack's own chunks. Our client packs
        /// change menus in the game's file after the overlay was made; without this the overlay would go on showing the old
        /// menus. The overlay's own file already holds the pack's chunks, so nothing is downloaded. Returns whether it wrote.
        /// </summary>
        public static bool RefreshFile(string ownFile, string overlayFile, IEnumerable<string> specs)
        {
            if (!File.Exists(ownFile) || !File.Exists(overlayFile)) return false;
            var own = File.ReadAllBytes(ownFile);
            var was = File.ReadAllBytes(overlayFile);
            if (IsOldInterface(own)) return false;
            var now = Transplant(own, was, specs, out var copied, out _);
            if (copied == 0 || now.SequenceEqual(was)) return false;
            var temp = overlayFile + ".vdtmp";
            File.WriteAllBytes(temp, now);
            File.Delete(overlayFile);
            File.Move(temp, overlayFile);
            return true;
        }

        /// <summary>How many rows a menu window has (the title counts as one); 0 when the file has no such window.</summary>
        public static int MenuRows(byte[] d, string window)
        {
            var c = Chunks(d).FirstOrDefault(x => x.Type == 48 && x.Name == window);
            return c == null || c.Size < 64 ? 0 : d[c.Pos + 33];
        }

        /// <summary>True when pack has the auction house's category window with fewer rows than the game's: it would hide Wanted.</summary>
        public static bool HidesAuctionRows(byte[] own, byte[] pack)
        {
            var theirs = MenuRows(pack, "auc2");
            return theirs > 0 && theirs < MenuRows(own, "auc2");
        }
    }
}
