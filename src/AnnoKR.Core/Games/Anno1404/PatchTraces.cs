using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AnnoKR.Core.Games.Anno1404
{
    /// <summary>Finds signs that a game file is already patched (ours, the 2020 community patch, or another
    /// Korean patch). A patched file must never be backed up as "original". Empty list = looks original.</summary>
    public static class PatchTraces
    {
        static readonly Regex Hangul = new Regex("[가-힣]");
        static readonly string[] OriginalFontNames = { "Arial", "Times New Roman", "Courier New" };
        const string OriginalFontFile = "fonts/GEORGIA.ttf", OriginalFontEntry = "data/loca/eng/fonts/georgia.ttf";

        /// <param name="only">relative paths (GameFiles.Relative) to check; null = all four</param>
        public static List<string> Find(GameFiles g, ICollection<string> only = null)
        {
            var t = new List<string>();
            bool Want(int i) => only == null || only.Contains(GameFiles.Relative[i]);
            try
            {
                if (Want(0)) Eng0(g.MainEng0, GameFiles.Relative[0], t);
                if (Want(1)) Eng0(g.AddonEng0, GameFiles.Relative[1], t);
                if (Want(2)) He(g.HeRda, GameFiles.Relative[2], t);
                if (Want(3) && !FileDb.IsConsistent(System.IO.File.ReadAllBytes(g.HeDb), Rda22.ReadEntries(g.HeRda), out var bad))
                    t.Add(GameFiles.Relative[3] + ": a4he0.rda와 맞지 않음 (" + bad + ")");
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                t.Add("파일을 읽을 수 없음: " + ex.Message);
            }
            return t;
        }

        static void Eng0(string path, string rel, List<string> t)
        {
            var es = Rda2.ReadEntries(path);
            foreach (var e in es.Where(e => e.Name.StartsWith("data/loca/eng/fonts/", StringComparison.OrdinalIgnoreCase)
                                            && !e.Name.Equals(OriginalFontEntry, StringComparison.OrdinalIgnoreCase)))
                t.Add(rel + ": 원본에 없는 글꼴 " + e.Name);
            foreach (var e in es.Where(e => PatchBuilder.XmlNames.Contains(e.Name)))
            {
                var xml = Encoding.UTF8.GetString(Rda2.ReadFile(path, e));
                foreach (Match m in Regex.Matches(xml, "<FontFilename>([^<]*)</FontFilename>"))
                    if (!m.Groups[1].Value.Equals(OriginalFontFile, StringComparison.OrdinalIgnoreCase))
                        t.Add(rel + ": 글꼴 파일 설정이 바뀜 (" + m.Groups[1].Value + ")");
                var names = Regex.Matches(xml, "<FontName>([^<]*)</FontName>").Cast<Match>().Select(m => m.Groups[1].Value)
                                 .Where(n => !OriginalFontNames.Contains(n)).Distinct().ToList();
                if (names.Count > 0) t.Add(rel + ": 글꼴 이름이 바뀜 (" + string.Join(", ", names) + ")");
            }
            foreach (var e in es.Where(e => e.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)))
            {
                var lf = Loca.Parse(Rda2.ReadFile(path, e));
                if (lf.Lines.Any(l => l.Value != null && Hangul.IsMatch(l.Value)))
                {
                    t.Add(rel + ": 번역 파일에 한글이 있음 (" + e.Name + ")");
                    break;
                }
            }
        }

        static void He(string path, string rel, List<string> t)
        {
            var es = Rda22.ReadEntries(path).ToDictionary(e => e.Name);
            if (es.TryGetValue(PatchBuilder.HeXml, out var x))
            {
                var xml = Encoding.UTF8.GetString(Rda22.ReadFile(path, x));
                foreach (Match m in Regex.Matches(xml, "<translation languageID=\"1\">(.*?)</translation>", RegexOptions.Singleline))
                    if (Hangul.IsMatch(m.Groups[1].Value)) { t.Add(rel + ": 경고 화면 문장에 한글이 있음"); break; }
            }
            if (es.TryGetValue(PatchBuilder.HeFontDir + PatchBuilder.HeKoFont, out var ko))
            {
                var kb = Rda22.ReadFile(path, ko);
                foreach (var name in PatchBuilder.HeTargets)
                    if (es.TryGetValue(PatchBuilder.HeFontDir + name, out var f) && f.Size == ko.Size && Rda22.ReadFile(path, f).SequenceEqual(kb))
                    { t.Add(rel + ": 경고 화면 글꼴이 이미 바뀜 (" + name + ")"); break; }
            }
        }
    }
}
