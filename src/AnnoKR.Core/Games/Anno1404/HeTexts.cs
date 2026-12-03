using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace AnnoKR.Core.Games.Anno1404
{
    /// <summary>HE overlay data/texts.xml: put the Korean text into languageID 1 (en_us) of each line.
    /// Mirrors he_build.patch_texts.</summary>
    public static class HeTexts
    {
        static readonly Regex LineRe = new Regex("<line lineID=\"(\\d+)\">.*?</line>", RegexOptions.Singleline);
        static readonly Regex Lang1Re = new Regex("(<translation languageID=\"1\">)(.*?)(</translation>)", RegexOptions.Singleline);

        public static string Patch(string xml, IDictionary<string, string> ko, out int changed)
        {
            int n = 0;
            var result = LineRe.Replace(xml, m =>
            {
                if (!ko.TryGetValue(m.Groups[1].Value, out var text)) return m.Value;
                n++;
                return Lang1Re.Replace(m.Value, k => k.Groups[1].Value + text + k.Groups[3].Value, 1);
            });
            changed = n;
            return result;
        }
    }
}
