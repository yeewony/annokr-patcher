using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AnnoKR.Core
{
    /// <summary>The four game files the patch rewrites, under one root.</summary>
    public class GameFiles
    {
        public static readonly string[] Relative = { @"maindata\eng0.rda", @"addon\eng0.rda", @"ahe\a4he0.rda", @"ahe\file.db" };
        public string Root, MainEng0, AddonEng0, HeRda, HeDb;

        public static GameFiles In(string root) => new GameFiles
        {
            Root = root,
            MainEng0 = Path.Combine(root, Relative[0]),
            AddonEng0 = Path.Combine(root, Relative[1]),
            HeRda = Path.Combine(root, Relative[2]),
            HeDb = Path.Combine(root, Relative[3]),
        };

        public string[] All => new[] { MainEng0, AddonEng0, HeRda, HeDb };
    }

    public class BuildStats
    {
        public int LocaFiles, KeysApplied, KeysMissingInOriginal, HeLines;
        public List<string> Warnings = new List<string>();
    }

    /// <summary>Builds the patched files from originals. Same result as tools/build.py + tools/he_build.py.</summary>
    public static class PatchBuilder
    {
        public const string FontFile = "GowunDodum-Regular.ttf", FontName = "Gowun Dodum";
        public const int MinWeight = 700;
        public const string FontEntry = "data/loca/eng/fonts/" + FontFile;
        public static readonly string[] XmlNames = { "data/loca/eng/localisation.xml", "data/loca/eng/localisation_addon.xml" };
        public const string HeXml = "data/texts.xml", HeFontDir = "data/ui/studio/fonts/", HeKoFont = "md_cgothic_l.ttf";
        public static readonly string[] HeTargets = { "metaoffcpro-norm.ttf", "metapro.ttf", "metaserifoffcpro-medium.ttf", "metaserifpro-medium.ttf" };

        static Dictionary<string, byte[]> PatchXmls(string path, List<RdaEntry> entries)
        {
            var d = new Dictionary<string, byte[]>();
            foreach (var e in entries.Where(e => XmlNames.Contains(e.Name)))
                d[e.Name] = LocaXml.Patch(Rda2.ReadFile(path, e), FontFile, FontName, MinWeight);
            return d;
        }

        public static BuildStats Build(GameFiles input, GameFiles output, Payload p, IProgress<string> progress)
        {
            var s = new BuildStats();
            foreach (var f in output.All) Directory.CreateDirectory(Path.GetDirectoryName(f));

            progress?.Report(GameFiles.Relative[0]);
            var entries = Rda2.ReadEntries(input.MainEng0);
            var repl = PatchXmls(input.MainEng0, entries);
            var seen = new HashSet<string>();
            foreach (var e in entries)
            {
                if (!p.Loca.TryGetValue(e.Name, out var ko)) continue;
                seen.Add(e.Name);
                var lf = Loca.Parse(Rda2.ReadFile(input.MainEng0, e));
                var orig = lf.Entries();
                var values = ko.Where(kv => orig.ContainsKey(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
                s.KeysApplied += values.Count;
                s.KeysMissingInOriginal += ko.Count - values.Count;
                repl[e.Name] = Loca.Render(lf, values);
                s.LocaFiles++;
            }
            foreach (var missing in p.Loca.Keys.Where(k => !seen.Contains(k)))
            {
                s.KeysMissingInOriginal += p.Loca[missing].Count;
                s.Warnings.Add("원본에 없는 번역 파일: " + missing);
            }
            Rda2.WritePatched(input.MainEng0, output.MainEng0, repl, new Dictionary<string, byte[]> { { FontEntry, p.Font } });

            progress?.Report(GameFiles.Relative[1]);
            Rda2.WritePatched(input.AddonEng0, output.AddonEng0, PatchXmls(input.AddonEng0, Rda2.ReadEntries(input.AddonEng0)), null);

            progress?.Report(GameFiles.Relative[2]);
            var he = Rda22.ReadEntries(input.HeRda).ToDictionary(e => e.Name);
            var xml = HeTexts.Patch(Encoding.UTF8.GetString(Rda22.ReadFile(input.HeRda, he[HeXml])), p.HeTexts, out s.HeLines);
            var heRepl = new Dictionary<string, byte[]> { { HeXml, new UTF8Encoding(false).GetBytes(xml) } };
            var koFont = Rda22.ReadFile(input.HeRda, he[HeFontDir + HeKoFont]);
            foreach (var t in HeTargets) heRepl[HeFontDir + t] = koFont;
            Rda22.WritePatched(input.HeRda, output.HeRda, heRepl);

            progress?.Report(GameFiles.Relative[3]);
            var outHe = Rda22.ReadEntries(output.HeRda).ToDictionary(e => e.Name);
            File.WriteAllBytes(output.HeDb, FileDb.Patch(File.ReadAllBytes(input.HeDb), heRepl.Keys.Select(k => outHe[k])));
            return s;
        }

        /// <summary>Re-read the outputs and check they hold what the payload says. Throws InvalidDataException.</summary>
        public static void Verify(GameFiles output, Payload p)
        {
            try
            {
                var main = Rda2.ReadEntries(output.MainEng0).ToDictionary(e => e.Name);
                if (!main.TryGetValue(FontEntry, out var fe) || !Rda2.ReadFile(output.MainEng0, fe).SequenceEqual(p.Font))
                    throw new InvalidDataException("eng0.rda: 글꼴 항목이 없거나 다릅니다");
                foreach (var name in XmlNames.Where(main.ContainsKey))
                    if (!Encoding.ASCII.GetString(Rda2.ReadFile(output.MainEng0, main[name])).Contains("<FontName>" + FontName + "</FontName>"))
                        throw new InvalidDataException("eng0.rda: 글꼴 설정이 적용되지 않았습니다: " + name);
                Rda2.ReadEntries(output.AddonEng0);
                var he = Rda22.ReadEntries(output.HeRda);
                var heD = he.ToDictionary(e => e.Name);
                var ko = Rda22.ReadFile(output.HeRda, heD[HeFontDir + HeKoFont]);
                foreach (var t in HeTargets)
                    if (!Rda22.ReadFile(output.HeRda, heD[HeFontDir + t]).SequenceEqual(ko))
                        throw new InvalidDataException("a4he0.rda: 경고 화면 글꼴이 바뀌지 않았습니다: " + t);
                if (!FileDb.IsConsistent(File.ReadAllBytes(output.HeDb), he, out var bad))
                    throw new InvalidDataException("file.db가 a4he0.rda와 맞지 않습니다: " + bad);
            }
            catch (InvalidDataException) { throw; }
            catch (Exception ex) when (ex is IOException || ex is KeyNotFoundException || ex is FormatException || ex is NotSupportedException)
            {
                throw new InvalidDataException("만든 파일을 다시 읽지 못했습니다: " + ex.Message, ex);
            }
        }
    }
}
