using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AnnoKR.Core.Games.Anno1404
{
    public class LocaLine
    {
        public string Raw, End = "", Key, Value, Lead = "";
    }

    public class LocaFile
    {
        public byte[] Prefix;
        public Encoding Encoding;
        public List<LocaLine> Lines = new List<LocaLine>();

        public Dictionary<string, string> Entries()
        {
            var d = new Dictionary<string, string>();
            foreach (var l in Lines.Where(l => l.Key != null)) d[l.Key] = l.Value;
            return d;
        }
    }

    /// <summary>Anno 1404 loca txt files: `key=value` lines. UTF-16LE with one or more BOMs, or UTF-8 with BOM.
    /// The prefix bytes and every line ending are preserved. Mirrors tools/loca.py.</summary>
    public static class Loca
    {
        static readonly Regex KeyRe = new Regex(@"^(\s*)(\d+)(\s*)=(.*)$", RegexOptions.Singleline);
        static readonly Encoding Utf8 = new UTF8Encoding(false), Utf16 = new UnicodeEncoding(false, false);

        public static LocaFile Parse(byte[] data)
        {
            int i;
            Encoding enc;
            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF) { i = 3; enc = Utf8; }
            else
            {
                i = 0; enc = Utf16;
                while (i + 1 < data.Length && data[i] == 0xFF && data[i + 1] == 0xFE) i += 2;
            }
            var lf = new LocaFile { Prefix = data.Take(i).ToArray(), Encoding = enc };
            var text = enc.GetString(data, i, data.Length - i);
            var parts = Regex.Split(text, "(\r\n|\n)");
            for (int j = 0; j < parts.Length; j += 2)
            {
                var raw = parts[j];
                var end = j + 1 < parts.Length ? parts[j + 1] : "";
                if (raw == "" && end == "" && j > 0) break;
                var m = KeyRe.Match(raw);
                if (m.Success)
                    lf.Lines.Add(new LocaLine { Raw = raw, End = end, Key = m.Groups[2].Value, Value = m.Groups[4].Value,
                                                Lead = m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + "=" });
                else
                    lf.Lines.Add(new LocaLine { Raw = raw, End = end });
            }
            return lf;
        }

        public static byte[] Render(LocaFile lf, IDictionary<string, string> values)
        {
            var sb = new StringBuilder();
            foreach (var l in lf.Lines)
            {
                if (l.Key != null && values.TryGetValue(l.Key, out var v)) sb.Append(l.Lead).Append(v).Append(l.End);
                else sb.Append(l.Raw).Append(l.End);
            }
            return lf.Prefix.Concat(lf.Encoding.GetBytes(sb.ToString())).ToArray();
        }
    }
}
