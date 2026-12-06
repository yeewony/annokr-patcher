using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace AnnoKR.Core.Games.Anno2205
{
    /// <summary>Anno 2205 (Ubisoft Connect): maindata/data18.rda gets the Korean texts_english.xml and the four Roboto
    /// fonts with Korean glyphs (read from data17.rda, which is never changed); maindata/file.db is pointed at them.
    /// No DLL, no added files. Reference: games/2205/tools/apply_public.py.</summary>
    public sealed class Anno2205Module : IGameModule
    {
        readonly Payload2205 payload;

        public Anno2205Module(Payload2205 data) { payload = data; }

        public string Id => "anno2205";
        public string Title => "Anno 2205";
        public string EditionLabel => "";
        public bool Ready => true;
        public string RequiredExe => @"Bin\Win64\Anno2205.exe";
        public int? SteamAppId => 375910;
        public int? UbisoftInstallId => 1253;
        public string[] ProcessNames => new[] { "Anno2205", "Anno2205_plus" };
        public string[] TargetFiles => new[] { Patch2205.Archive, Patch2205.FileDb };
        public int DataVersion => payload.Version;
        public IReadOnlyList<AddedFile> AddedFiles => new AddedFile[0];
        public AddedFile ProxyDll => null;
        public IReadOnlyList<KnownEdition> KnownEditions => payload.KnownEditions;
        public string[] OtherEditionExes => new string[0];

        public bool IsValidGameDir(string dir) =>
            !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, RequiredExe))
            && TargetFiles.Concat(new[] { Patch2205.FontArchive }).All(r => File.Exists(Path.Combine(dir, r)));

        public string GameVersion(string dir)
        {
            try { return FileVersionInfo.GetVersionInfo(Path.Combine(dir, RequiredExe)).FileVersion; }
            catch (Exception) { return null; }
        }

        public bool IsOurProxyDll(string path) => false;
        public IEnumerable<string> Byproducts(string root) => new string[0];
        public string UnsupportedEdition(string dir) => null;

        const uint Seed = RdaCrypt.Anno2205Seed;

        public BuildStats Build(string inputRoot, string gameRoot, string outputRoot, IProgress<string> progress)
        {
            var s = new BuildStats();
            string src = Path.Combine(inputRoot, Patch2205.Archive), dst = Path.Combine(outputRoot, Patch2205.Archive);
            Directory.CreateDirectory(Path.GetDirectoryName(dst));

            progress?.Report("문장");
            var es = Rda22.ReadEntries(src, Seed).ToDictionary(e => e.Name);
            if (!es.TryGetValue(Patch2205.Texts, out var te)) throw new InvalidDataException("data18.rda에 " + Patch2205.Texts + "가 없습니다.");
            var xml = Patch2205.ApplyTexts(Rda22.ReadFile(src, te, Seed), payload.Texts, out int n);
            s.LocaFiles = 1;
            s.KeysApplied = n;

            progress?.Report("글꼴");
            var data17 = Path.Combine(gameRoot, Patch2205.FontArchive);
            var e17 = Rda22.ReadEntries(data17, Seed).GroupBy(e => e.Name).ToDictionary(g => g.Key, g => g.Last());
            var fonts = new List<KeyValuePair<string, byte[]>>();
            foreach (var name in Patch2205.Fonts)
            {
                byte[] Get(string suffix)
                {
                    var key = "data/ui/" + name + suffix;
                    if (!e17.TryGetValue(key, out var e)) throw new InvalidDataException("data17.rda에 " + key + "가 없습니다.");
                    return Rda22.ReadFile(data17, e, Seed);
                }
                var made = Patch2205.ApplyFontPack(Get("_1_0.dds"), Get(".ffd"), payload.FontMeta[name], payload.FontAlpha[name]);
                foreach (var suffix in Patch2205.FontSuffixes)
                    fonts.Add(new KeyValuePair<string, byte[]>("data/ui/" + name + suffix, made[suffix]));
            }
            s.Fonts = Patch2205.Fonts.Length;

            progress?.Report(Patch2205.Archive);
            // Not in an original data18, but another patch may have put fonts of these names there already: replace them.
            var have = new HashSet<string>(Rda22.ReadEntries(src, Seed).Select(e => e.Name));
            var replace = new Dictionary<string, byte[]> { { Patch2205.Texts, xml } };
            foreach (var f in fonts.Where(f => have.Contains(f.Key))) replace[f.Key] = f.Value;
            Rda22.WritePatched(src, dst, replace, fonts.Where(f => !have.Contains(f.Key)).ToList(), Seed);
            var outEs = Rda22.ReadEntries(dst, Seed).ToDictionary(e => e.Name);
            foreach (var kv in new[] { new KeyValuePair<string, byte[]>(Patch2205.Texts, xml) }.Concat(fonts))
                if (!Rda22.ReadFile(dst, outEs[kv.Key], Seed).SequenceEqual(kv.Value))
                    throw new InvalidDataException("data18.rda 확인 실패: " + kv.Key);

            progress?.Report(Patch2205.FileDb);
            var db = File.ReadAllBytes(Path.Combine(inputRoot, Patch2205.FileDb));
            Patch2205.PatchFileDb(db, new[] { outEs[Patch2205.Texts] });
            Patch2205.PatchFileDb(db, fonts.Select(f => outEs[f.Key]), Patch2205.ArchiveNumber);
            File.WriteAllBytes(Path.Combine(outputRoot, Patch2205.FileDb), db);
            return s;
        }

        /// <summary>file.db records of the 13 changed entries point at what data18.rda really holds.</summary>
        public void Verify(string outputRoot)
        {
            var rda = Path.Combine(outputRoot, Patch2205.Archive);
            var es = Rda22.ReadEntries(rda, Seed).ToDictionary(e => e.Name);
            var db = File.ReadAllBytes(Path.Combine(outputRoot, Patch2205.FileDb));
            foreach (var name in new[] { Patch2205.Texts }.Concat(FontEntries))
            {
                if (!es.TryGetValue(name, out var e)) throw new InvalidDataException("data18.rda에 " + name + "가 없습니다.");
                var r = Patch2205.ReadFileDb(db, name);
                if (r.archive != Patch2205.ArchiveNumber || r.offset != e.Offset || r.csize != e.CSize || r.size != e.Size)
                    throw new InvalidDataException("file.db가 data18.rda와 맞지 않음: " + name);
                Rda22.ReadFile(rda, e, Seed);   // decodes (throws on a bad stream)
            }
        }

        static IEnumerable<string> FontEntries =>
            Patch2205.Fonts.SelectMany(f => Patch2205.FontSuffixes.Select(x => "data/ui/" + f + x));

        static readonly Regex Hangul = new Regex("[가-힣]");

        /// <summary>The community patch for 2205 was not studied, so anything but a known original is refused: a file
        /// whose SHA256 is not one of the known originals is a trace, and so are our own marks (fonts in data18,
        /// Korean in texts_english.xml, font records moved to data18 in file.db).</summary>
        public IReadOnlyDictionary<string, string> OriginalCopies(string root) => new Dictionary<string, string>();

        public List<string> FindTraces(string root, ICollection<string> only = null)
        {
            var t = new List<string>();
            try
            {
                foreach (var rel in TargetFiles.Where(r => only == null || only.Contains(r)))
                {
                    var path = Path.Combine(root, rel);
                    var key = rel.Replace('\\', '/');
                    if (KnownEditions.Count > 0 && !KnownEditions.Any(ed => ed.Files.TryGetValue(key, out var h) && h == Installer.Sha256(path)))
                    {
                        var why = rel == Patch2205.Archive ? Data18Traces(path) : FileDbTraces(path);
                        t.Add(rel + ": " + (why ?? "알려진 원본과 다름"));
                    }
                }
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                t.Add("파일을 읽을 수 없음: " + ex.Message);
            }
            return t;
        }

        static string Data18Traces(string path)
        {
            var es = Rda22.ReadEntries(path, Seed);
            if (es.Any(e => e.Name.StartsWith("data/ui/", StringComparison.OrdinalIgnoreCase))) return "글꼴이 이미 들어 있음";
            var x = es.FirstOrDefault(e => e.Name == Patch2205.Texts);
            if (x != null && Hangul.IsMatch(new System.Text.UTF8Encoding(false).GetString(Rda22.ReadFile(path, x, Seed))))
                return "문장에 한글이 있음";
            return null;
        }

        static string FileDbTraces(string path)
        {
            var db = File.ReadAllBytes(path);
            var r = Patch2205.ReadFileDb(db, "data/ui/" + Patch2205.Fonts[0] + ".ffd");
            return r.archive == Patch2205.ArchiveNumber ? "글꼴 기록이 data18을 가리킴" : null;
        }
    }
}
