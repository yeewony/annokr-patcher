using System;
using System.Text;
using System.Text.RegularExpressions;

namespace AnnoKR.Core.Games.Anno1404
{
    /// <summary>localisation.xml font patch (fontcfg.patch_localisation_xml): point &lt;FontFilename&gt; at
    /// fonts/&lt;file&gt;, every &lt;FontName&gt; at the font, and raise each &lt;Font&gt;'s &lt;Weight&gt; to at least
    /// minWeight (inserting one where missing). The file is ASCII; everything else stays byte-identical.</summary>
    public static class LocaXml
    {
        static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

        public static byte[] Patch(byte[] xml, string fontFile, string fontName, int minWeight)
        {
            var s = Latin1.GetString(xml);
            s = Regex.Replace(s, "(<FontFilename>)[^<]*(</FontFilename>)", m => m.Groups[1].Value + "fonts/" + fontFile + m.Groups[2].Value);
            s = Regex.Replace(s, "(<FontName>)[^<]*(</FontName>)", m => m.Groups[1].Value + fontName + m.Groups[2].Value);
            if (minWeight > 0)
            {
                s = Regex.Replace(s, "<Font>.*?</Font>", m =>
                {
                    var b = m.Value;
                    var w = Regex.Match(b, @"<Weight>(\d+)</Weight>");
                    if (w.Success)
                        return ReplaceFirst(b, w.Value, "<Weight>" + Math.Max(minWeight, int.Parse(w.Groups[1].Value)) + "</Weight>");
                    return ReplaceFirst(b, "<FontName>", "<Weight>" + minWeight + "</Weight>\r\n    <FontName>");
                }, RegexOptions.Singleline);
            }
            return Latin1.GetBytes(s);
        }

        static string ReplaceFirst(string s, string old, string repl)
        {
            int i = s.IndexOf(old, StringComparison.Ordinal);
            return i < 0 ? s : s.Substring(0, i) + repl + s.Substring(i + old.Length);
        }
    }
}
