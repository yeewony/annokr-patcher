using System.Collections.Generic;
using System.Text;

namespace AnnoKR.Core
{
    /// <summary>Public translation files: one `key&lt;TAB&gt;value` row per line (LF). Value escapes:
    /// \\ \n \t \r. Empty lines and lines starting with # are ignored. Same rules as tools/export_public.py.</summary>
    public static class Tsv
    {
        public static string Escape(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (var c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\r': sb.Append("\\r"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        public static string Unescape(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c != '\\' || i + 1 == s.Length) { sb.Append(c); continue; }
                char n = s[++i];
                switch (n)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case '\\': sb.Append('\\'); break;
                    default: sb.Append('\\').Append(n); break;
                }
            }
            return sb.ToString();
        }

        public static string Write(IEnumerable<KeyValuePair<string, string>> rows)
        {
            var sb = new StringBuilder();
            foreach (var kv in rows) sb.Append(kv.Key).Append('\t').Append(Escape(kv.Value)).Append('\n');
            return sb.ToString();
        }

        public static Dictionary<string, string> Parse(string text)
        {
            var d = new Dictionary<string, string>();
            foreach (var line in text.Split('\n'))
            {
                var l = line.TrimEnd('\r');
                if (l.Length == 0 || l[0] == '#') continue;
                int t = l.IndexOf('\t');
                if (t < 0) throw new System.FormatException("TSV row without tab: " + l);
                d[l.Substring(0, t)] = Unescape(l.Substring(t + 1));
            }
            return d;
        }
    }
}
