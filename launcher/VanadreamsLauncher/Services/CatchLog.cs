using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Vanadreams.Services
{
    public static class CatchLog
    {
        public sealed class Entry
        {
            public string When, Kind, What, Bite, Feeling;
            public double Tenths;
        }

        // VanaFish 0.1.5 writes raw game text between two prefix fields and three
        // fixed suffix fields. Unescaped commas and literal quotes belong to that text.
        public static Entry Parse(string line)
        {
            var fields = line.TrimStart('\uFEFF').Split(',');
            int end = fields.Length - 1;
            if (end < 5 || fields[1].Length == 0 ||
                !DateTime.TryParseExact(fields[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out _) ||
                !double.TryParse(fields[end], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var skill))
                return null;
            return new Entry
            {
                When = fields[0], Kind = fields[1], What = string.Join(",", fields, 2, end - 4),
                Bite = fields[end - 2], Feeling = fields[end - 1], Tenths = skill
            };
        }

        // Scan complete records backwards. Lua terminates every saved row with LF.
        // Ignore an unfinished append and cap malformed lines independently of file size.
        public static List<Entry> Latest(string path)
        {
            var results = new List<Entry>();
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var block = new byte[8192];
                var row = new byte[65536];
                long pos = stream.Length;
                int used = -1;
                while (pos > 0)
                {
                    int count = (int)Math.Min(block.Length, pos);
                    pos -= count;
                    stream.Position = pos;
                    for (int read = 0; read < count;)
                    {
                        int got = stream.Read(block, read, count - read);
                        if (got == 0) return results; // rotated or truncated
                        read += got;
                    }
                    for (int i = count - 1; i >= 0; i--)
                    {
                        if (block[i] == '\n')
                        {
                            if (used > 0) AddRow();
                            if (results.Count == 500) return results;
                            used = 0;
                        }
                        else if (used >= 0)
                        {
                            if (used == row.Length) used = -1;
                            else row[row.Length - ++used] = block[i];
                        }
                    }
                }
                if (used > 0) AddRow();

                void AddRow()
                {
                    var entry = Parse(Encoding.UTF8.GetString(row, row.Length - used, used).TrimEnd('\r'));
                    if (entry != null) results.Add(entry);
                }
            }
            return results;
        }
    }
}
