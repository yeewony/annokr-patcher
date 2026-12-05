using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AnnoKR.Core.Games.Anno2070
{
    /// <summary>Anno 2070 text files (data/loca/eng/txt/*): key=value lines, credits HTML, epilepsy.json.
    /// Port of games/2070/tools/build_test.py (render, _apply) and extras.py, keeping Python's string rules
    /// (str.splitlines separators, str.isspace, \w) so the result is the same byte for byte.</summary>
    public static class Text2070
    {
        public const string Prefix = "data/loca/eng/txt/";
        public static readonly string[] CreditsFiles = { "credits.txt", "addon/credits.txt" };
        public const string EpilepsyFile = "epilepsy.json";

        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        static readonly UnicodeEncoding Utf16 = new UnicodeEncoding(false, false, true);

        /// <summary>Text keeping any BOM character, and the encoding that gives the same bytes back (build_test._decode).</summary>
        public static string Decode(byte[] b, out Encoding enc)
        {
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) { enc = Utf8; return Utf8.GetString(b); }
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) { enc = Utf16; return Utf16.GetString(b); }
            enc = Utf8;
            return Utf8.GetString(b);
        }

        /// <summary>Python str.isspace()</summary>
        public static bool IsPySpace(char c)
        {
            if (c >= '\t' && c <= '\r') return true;
            if (c >= '\x1c' && c <= ' ') return true;
            switch (c)
            {
                case '\x85': case '\xa0': case '\u1680': case '\u2028': case '\u2029': case '\u202f': case '\u205f': case '\u3000':
                    return true;
            }
            return c >= '\u2000' && c <= '\u200a';
        }

        public static string PyStrip(string s)
        {
            int a = 0, b = s.Length;
            while (a < b && IsPySpace(s[a])) a++;
            while (b > a && IsPySpace(s[b - 1])) b--;
            return s.Substring(a, b - a);
        }

        static bool IsLineBreak(char c) =>
            c == '\n' || c == '\r' || c == '\x0b' || c == '\x0c' || c == '\x1c' || c == '\x1d' || c == '\x1e'
            || c == '\x85' || c == '\u2028' || c == '\u2029';

        /// <summary>Python str.splitlines(keepends=True)</summary>
        public static List<string> SplitLinesKeepEnds(string s)
        {
            var res = new List<string>();
            int start = 0, i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (IsLineBreak(c))
                {
                    int end = i + 1;
                    if (c == '\r' && end < s.Length && s[end] == '\n') end++;
                    res.Add(s.Substring(start, end - start));
                    start = i = end;
                }
                else i++;
            }
            if (start < s.Length) res.Add(s.Substring(start));
            return res;
        }

        static readonly Regex LineRx = new Regex(@"^([A-Za-z0-9_.]+)=", RegexOptions.CultureInvariant);

        /// <summary>key=value file: lines whose key is in <paramref name="ko"/> get the Korean value; BOM, line ends,
        /// comments and every other line stay (build_test.render).</summary>
        public static byte[] Render(byte[] original, IDictionary<string, string> ko, out int applied)
        {
            var text = Decode(original, out var enc);
            var sb = new StringBuilder(text.Length);
            var seen = new HashSet<string>(StringComparer.Ordinal);   // a key may appear on two lines; count it once
            foreach (var line in SplitLinesKeepEnds(text))
            {
                var body = line.TrimEnd('\r', '\n');
                var m = LineRx.Match(body.TrimStart('\ufeff'));
                if (m.Success && ko.TryGetValue(m.Groups[1].Value, out var v))
                {
                    var bom = body.StartsWith("\ufeff", StringComparison.Ordinal) ? "\ufeff" : "";
                    sb.Append(bom).Append(m.Groups[1].Value).Append('=').Append(v).Append(line, body.Length, line.Length - body.Length);
                    seen.Add(m.Groups[1].Value);
                }
                else sb.Append(line);
            }
            applied = seen.Count;
            return enc.GetBytes(sb.ToString());
        }

        // ---- credits (extras.py) ----

        static readonly Regex BlockRx = new Regex("(<div class=\"(?:creditsHeadline|creditsblock|creditslegal)\">)(.*?)(</div>)",
                                                  RegexOptions.Singleline | RegexOptions.CultureInvariant);
        static readonly Regex RunRx = new Regex("<[^>]*>|[^<]+", RegexOptions.CultureInvariant);

        /// <summary>Python [^\W\d_]: \w minus digits and underscore = str.isalnum() and not str.isdecimal().</summary>
        static bool IsPyLetter(string s, int i)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(s, i);
            switch (cat)
            {
                case UnicodeCategory.UppercaseLetter: case UnicodeCategory.LowercaseLetter: case UnicodeCategory.TitlecaseLetter:
                case UnicodeCategory.ModifierLetter: case UnicodeCategory.OtherLetter:
                case UnicodeCategory.LetterNumber: case UnicodeCategory.OtherNumber:
                    return true;
            }
            return false;
        }

        static bool HasLetter(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (IsPyLetter(s, i)) return true;
                if (char.IsHighSurrogate(s[i])) i++;
            }
            return false;
        }

        /// <summary>(start, end) of each translatable run: text with letters inside the credits divs, without its
        /// leading/trailing whitespace.</summary>
        static IEnumerable<(int start, int end)> Runs(string text)
        {
            foreach (Match m in BlockRx.Matches(text))
            {
                int b = m.Groups[2].Index;
                foreach (Match r in RunRx.Matches(m.Groups[2].Value))
                {
                    var s = r.Value;
                    if (s.StartsWith("<", StringComparison.Ordinal) || !HasLetter(s)) continue;
                    int lead = 0;
                    while (lead < s.Length && IsPySpace(s[lead])) lead++;
                    int trail = s.Length;
                    while (trail > 0 && IsPySpace(s[trail - 1])) trail--;
                    yield return (b + r.Index + lead, b + r.Index + trail);
                }
            }
        }

        /// <summary>Runs numbered c0001.. replaced as a whole by the Korean unit (extras.credits_apply).</summary>
        public static string CreditsApply(string text, IDictionary<string, string> ko, out int applied)
        {
            var sb = new StringBuilder();
            int pos = 0, i = 0;
            applied = 0;
            foreach (var (s, e) in Runs(text))
            {
                var k = "c" + (++i).ToString("D4", CultureInfo.InvariantCulture);
                if (!ko.TryGetValue(k, out var v)) continue;
                sb.Append(text, pos, s - pos).Append(v);
                pos = e;
                applied++;
            }
            sb.Append(text, pos, text.Length - pos);
            return sb.ToString();
        }

        // ---- epilepsy.json ----

        const string PyWs = @"[\t\n\x0b\x0c\r\x1c-\x20\x85\xa0\u1680\u2000-\u200a\u2028\u2029\u202f\u205f\u3000]";
        static readonly Regex TextRx = new Regex("(\"text\"" + PyWs + "*:" + PyWs + "*)(\"(?:[^\"\\\\]|\\\\.)*\")", RegexOptions.CultureInvariant);

        /// <summary>Python json.dumps(s, ensure_ascii=False)</summary>
        public static string JsonDumps(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (var c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }

        /// <summary>"text" values numbered line00.. replaced in place (extras.epilepsy_apply).</summary>
        public static string EpilepsyApply(string text, IDictionary<string, string> ko, out int applied)
        {
            int n = -1, count = 0;
            var res = TextRx.Replace(text, m =>
            {
                n++;
                var k = "line" + n.ToString("D2", CultureInfo.InvariantCulture);
                if (!ko.TryGetValue(k, out var v)) return m.Value;
                count++;
                return m.Groups[1].Value + JsonDumps(v);
            });
            applied = count;
            return res;
        }

        /// <summary>One text file with its Korean (build_test._apply).</summary>
        public static byte[] Apply(string file, byte[] original, IDictionary<string, string> ko, out int applied)
        {
            if (Array.IndexOf(CreditsFiles, file) >= 0)
            {
                var t = Decode(original, out var enc);
                return enc.GetBytes(CreditsApply(t, ko, out applied));
            }
            if (file == EpilepsyFile)
            {
                var t = Decode(original, out var enc);
                return enc.GetBytes(EpilepsyApply(t, ko, out applied));
            }
            return Render(original, ko, out applied);
        }
    }
}
