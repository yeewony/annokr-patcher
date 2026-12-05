using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AnnoKR.Core.Games.Anno2070
{
    /// <summary>Points Anno 2070's fonts at ours. Port of games/2070/tools/fontlist.py (reasons are written there):
    /// the font list properties.xml (newest original: patch8), textstyles.css (newest original: patch7) and the
    /// "fontFamily" of epilepsy.json. Our three fonts are added as data/loca/eng/fonts/annokr_*.ttf.</summary>
    public static class FontList2070
    {
        public const string Head = "AnnoKR Head", Body = "AnnoKR Body", Text = "AnnoKR Text";
        public const string Props = "data/config/texteditor/properties.xml", Css = "data/config/gui/textstyles.css";
        public const string FontDir = "data/loca/eng/fonts/";
        public static readonly Dictionary<string, string> Files = new Dictionary<string, string>
        {
            { Head, "annokr_head" }, { Body, "annokr_body" }, { Text, "annokr_text" },
        };
        /// <summary>fonts.FONTS scale of each family (outlines enlarged inside the same em).</summary>
        static readonly Dictionary<string, double> Scale = new Dictionary<string, double> { { Head, 1.1 }, { Body, 1.5 }, { Text, 1.0 } };
        /// <summary>fontlist.LIFT: (ascent - 1085) / 1000 of fonts.LINE (body: 1170).</summary>
        static readonly Dictionary<string, double> Lift = new Dictionary<string, double> { { Body, (1170 - 1085) / 1000.0 } };
        const double Fit = 0.9;
        public const int BodyBump = 2;

        const RegexOptions Opt = RegexOptions.CultureInvariant;

        static string Swap(string xml, string oldFamily, string oldFile, string fam)
        {
            xml = xml.Replace("<FontFamilyName>" + oldFamily + "</FontFamilyName>", "<FontFamilyName>" + fam + "</FontFamilyName>");
            return Regex.Replace(xml, "<FontFileName>fonts/" + Regex.Escape(oldFile) + "</FontFileName>",
                                 "<FontFileName>fonts/" + Files[fam] + ".ttf</FontFileName>", Opt | RegexOptions.IgnoreCase);
        }

        static readonly Regex FontNameLine = new Regex(@"(<FontName>[^<]*</FontName>\r?\n)", Opt);

        static string FillItem(Match m)
        {
            var s = m.Value;
            if (s.Contains("<FontFamilyName>") || s.Contains("<FontName>ConsoleFont<")) return s;
            var fam = s.Contains("<FontName>SuperFont<") ? Text : Body;
            return FontNameLine.Replace(s, n => n.Groups[1].Value + "              <FontFamilyName>" + fam + "</FontFamilyName>\r\n"
                                                + "              <FontFileName>fonts/" + Files[fam] + ".ttf</FontFileName>\r\n", 1);
        }

        static string BumpItem(Match m)
        {
            var s = m.Value;
            if (!s.Contains("<FontFamilyName>" + Body + "</FontFamilyName>")) return s;
            return Regex.Replace(s, @"<FontSize>(\d+)</FontSize>",
                n => "<FontSize>" + (int.Parse(n.Groups[1].Value, CultureInfo.InvariantCulture) + BodyBump).ToString(CultureInfo.InvariantCulture) + "</FontSize>", Opt);
        }

        const string PyWs = @"[\t\n\x0b\x0c\r\x1c-\x20\x85\xa0\u1680\u2000-\u200a\u2028\u2029\u202f\u205f\u3000]";

        public static string PatchFontList(string xml)
        {
            xml = Swap(xml, "DejaVu Sans Condensed", "DejaVuSansCondensed.ttf", Body);
            xml = Swap(xml, "MagistralTT Bold", "MGS65__U.TTF", Head);
            xml = Regex.Replace(xml, "<Item>" + PyWs + "*<FontName>.*?</Item>", FillItem, Opt | RegexOptions.Singleline);
            return Regex.Replace(xml, "<Item>.*?</Item>", BumpItem, Opt | RegexOptions.Singleline);
        }

        static readonly Regex FamilyRx = new Regex("(font-family" + PyWs + "*:" + PyWs + @"*)([^;}\r\n]+)", Opt);
        static readonly Regex FamilySearch = new Regex("font-family" + PyWs + "*:" + PyWs + @"*([^;}\r\n]+)", Opt);
        static readonly Regex SizeSearch = new Regex("font-size" + PyWs + "*:" + PyWs + @"*(\d+)px", Opt);
        static readonly Regex LineHeightSearch = new Regex("(line-height" + PyWs + "*:" + PyWs + @"*)(\d+)px", Opt);
        static readonly Regex DejaVuRx = new Regex("'?DejaVu Sans Condensed'?", Opt);

        static string FitLineHeight(Match m)
        {
            var body = m.Value;
            var fam = FamilySearch.Match(body);
            var size = SizeSearch.Match(body);
            var lh = LineHeightSearch.Match(body);
            if (!(fam.Success && size.Success && lh.Success)) return body;
            var name = Text2070.PyStrip(fam.Groups[1].Value).Trim('\'', '"');
            if (!Scale.TryGetValue(name, out var scale)) return body;
            Lift.TryGetValue(name, out var lift);
            int need = (int)Math.Ceiling((Fit * scale - lift) * int.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture));
            if (int.Parse(lh.Groups[2].Value, CultureInfo.InvariantCulture) >= need) return body;
            var g = lh.Groups[2];
            return body.Substring(0, g.Index) + need.ToString(CultureInfo.InvariantCulture) + body.Substring(g.Index + g.Length);
        }

        /// <summary>fontlist.OWN_BOX, in its order.</summary>
        static readonly KeyValuePair<string, string>[] OwnBox =
        {
            new KeyValuePair<string, string>("senatesubhead", "\tline-height: 26px;\r\n"),
            new KeyValuePair<string, string>("senatesubheadfix", "\tdisplay: inline-block;\r\n\tline-height: 26px;\r\n"),
        };

        public static string PatchCss(string css)
        {
            css = FamilyRx.Replace(css, m =>
            {
                var v = m.Groups[2].Value;
                v = v.Replace("MagistralTT", "'" + Head + "'");
                v = DejaVuRx.Replace(v, "'" + Body + "'");
                v = v.Replace("Arial", "'" + Body + "'");
                return m.Groups[1].Value + v;
            });
            css = Regex.Replace(css, @"\{[^{}]*\}", FitLineHeight, Opt);
            foreach (var kv in OwnBox)
            {
                var add = kv.Value;
                css = new Regex("(^" + Regex.Escape(kv.Key) + @" \{[^{}]*?)(\})", Opt | RegexOptions.Multiline)
                    .Replace(css, m => m.Groups[1].Value + add + m.Groups[2].Value, 1);
            }
            return css;
        }

        static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

        /// <summary>"fontFamily" of epilepsy.json → AnnoKR Text (on the raw bytes, like the reference).</summary>
        public static byte[] PatchEpilepsyFont(byte[] raw)
        {
            var s = Latin1.GetString(raw);   // byte-for-byte, so the regex sees the same bytes as Python's bytes regex
            s = Regex.Replace(s, "\"fontFamily\":[ \\t\\n\\r\\x0b\\x0c]*\"[^\"]*\"", "\"fontFamily\": \"" + Text + "\"", Opt);
            return Latin1.GetBytes(s);
        }

        public static byte[] PatchCssBytes(byte[] raw) => Latin1.GetBytes(PatchCss(Latin1.GetString(raw)));

        public static byte[] PatchFontListBytes(byte[] raw)
        {
            var enc = new UTF8Encoding(false, true);
            return enc.GetBytes(PatchFontList(enc.GetString(raw)));
        }
    }
}
