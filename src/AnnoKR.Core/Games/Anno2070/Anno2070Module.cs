using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace AnnoKR.Core.Games.Anno2070
{
    /// <summary>Anno 2070 (3.0.8051): Korean text written into the English archives that hold it, our three fonts added
    /// to eng0, the font list and css (from the newest originals, patch8/patch7) added to patch9, plus version.dll
    /// (particle fix after tag values) in the game folder. Reference: games/2070/tools/build_test.py.</summary>
    public sealed class Anno2070Module : IGameModule
    {
        public const string OurDllProduct = "AnnoKR Hook";
        /// <summary>SHA256 of our earlier DLL builds without version info (test build of 2026-12-06).</summary>
        static readonly string[] OldDllSha256 = { "5aecdfbff2bca3152cfe81694414c3a32058087009f8f8398725bd9dd02379d1" };

        /// <summary>English text archives in load order (later wins); patch9 may be missing in old installs.</summary>
        public static readonly string[] TextArchives =
            Enumerable.Range(0, 9).Select(i => @"maindata\eng" + i + ".rda")
                      .Concat(new[] { @"maindata\addon_eng0.rda", @"maindata\addon_eng1.rda", @"maindata\patch9.rda" }).ToArray();
        /// <summary>Archives holding the original font list and css (read only, load order).</summary>
        public static readonly string[] ConfigArchives =
            new[] { @"maindata\Data1.rda" }.Concat(Enumerable.Range(1, 8).Select(i => @"maindata\patch" + i + ".rda")).ToArray();
        static readonly string[] Targets =
        {
            @"maindata\eng0.rda", @"maindata\eng1.rda", @"maindata\eng4.rda", @"maindata\eng7.rda", @"maindata\eng8.rda",
            @"maindata\addon_eng0.rda", @"maindata\addon_eng1.rda", @"maindata\patch9.rda",
        };
        const string LogFile = "annokr2070.log";

        readonly Payload2070 payload;
        readonly AddedFile[] added;

        public Anno2070Module(Payload2070 data)
        {
            payload = data;
            added = new[] { new AddedFile { RelPath = "version.dll", Bytes = data.VersionDll } };
        }

        public string Id => "anno2070";
        public string Title => "Anno 2070";
        public string EditionLabel => "";
        public bool Ready => true;
        public string RequiredExe => "Anno5.exe";
        public int? SteamAppId => 48240;
        public int? UbisoftInstallId => null;
        public string[] ProcessNames => new[] { "Anno5" };
        public string[] TargetFiles => (string[])Targets.Clone();
        public int DataVersion => payload.Version;
        public IReadOnlyList<AddedFile> AddedFiles => added;
        public AddedFile ProxyDll => added[0];
        public IReadOnlyList<KnownEdition> KnownEditions => payload.KnownEditions;
        public string[] OtherEditionExes => new string[0];

        public bool IsValidGameDir(string dir) =>
            !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, RequiredExe))
            && Targets.All(r => File.Exists(Path.Combine(dir, r)));

        public string GameVersion(string dir)
        {
            try { return FileVersionInfo.GetVersionInfo(Path.Combine(dir, RequiredExe)).FileVersion; }
            catch (Exception) { return null; }
        }

        public bool IsOurProxyDll(string path)
        {
            if (!File.Exists(path)) return false;
            try
            {
                if (FileVersionInfo.GetVersionInfo(path).ProductName == OurDllProduct) return true;
            }
            catch (Exception) { }
            var bytes = File.ReadAllBytes(path);
            return (payload.VersionDll != null && bytes.SequenceEqual(payload.VersionDll))
                   || OldDllSha256.Contains(Anno2205.Patch2205.Sha256(bytes));
        }

        public IEnumerable<string> Byproducts(string root) => new[] { Path.Combine(root, LogFile) };
        public string UnsupportedEdition(string dir) => null;

        /// <summary>Target archives come from <paramref name="inputRoot"/>, the other archives from the game folder.</summary>
        static string Src(string rel, string inputRoot, string gameRoot) =>
            Path.Combine(Targets.Contains(rel, StringComparer.OrdinalIgnoreCase) ? inputRoot : gameRoot, rel);

        /// <summary>{entry name: archive rel path} of the last archive holding each name, in first-seen order.</summary>
        static List<KeyValuePair<string, (string rel, RdaEntry entry)>> Last(IEnumerable<string> rels, Func<string, string> path, Func<string, bool> want)
        {
            var order = new List<string>();
            var last = new Dictionary<string, (string, RdaEntry)>();
            foreach (var rel in rels)
            {
                var p = path(rel);
                if (!File.Exists(p)) continue;
                foreach (var e in Rda2.ReadEntries(p).Where(e => want(e.Name)))
                {
                    if (!last.ContainsKey(e.Name)) order.Add(e.Name);
                    last[e.Name] = (rel, e);
                }
            }
            return order.Select(n => new KeyValuePair<string, (string, RdaEntry)>(n, last[n])).ToList();
        }

        public BuildStats Build(string inputRoot, string gameRoot, string outputRoot, IProgress<string> progress)
        {
            var s = new BuildStats();
            string P(string rel) => Src(rel, inputRoot, gameRoot);
            var lastList = Last(TextArchives, P, n => n.StartsWith(Text2070.Prefix) || n.StartsWith(FontList2070.FontDir));
            var last = lastList.ToDictionary(kv => kv.Key, kv => kv.Value);
            var jobs = new Dictionary<string, Dictionary<string, byte[]>>(StringComparer.OrdinalIgnoreCase);
            var adds = new Dictionary<string, Dictionary<string, byte[]>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, byte[]> Of(Dictionary<string, Dictionary<string, byte[]>> d, string rel) =>
                d.TryGetValue(rel, out var x) ? x : (d[rel] = new Dictionary<string, byte[]>());

            progress?.Report("문장");
            foreach (var kv in payload.Loca)
            {
                var name = Text2070.Prefix + kv.Key;
                if (kv.Value.Count == 0) continue;
                if (!last.TryGetValue(name, out var at)) { s.Warnings.Add("원본에 없는 파일: " + kv.Key); continue; }
                Of(jobs, at.rel)[name] = Text2070.Apply(kv.Key, Rda2.ReadFile(P(at.rel), at.entry), kv.Value, out int n);
                s.LocaFiles++;
                s.KeysApplied += n;
                s.KeysMissingInOriginal += kv.Value.Count - n;
            }

            progress?.Report("글꼴");
            var fontAt = lastList.First(kv => kv.Key.StartsWith(FontList2070.FontDir)).Value.rel;
            foreach (var f in Payload2070.FontFiles) Of(adds, fontAt)[FontList2070.FontDir + f] = payload.Fonts[f];
            s.Fonts = Payload2070.FontFiles.Length;
            var ep = last[Text2070.Prefix + Text2070.EpilepsyFile];
            var epJobs = Of(jobs, ep.rel);
            var cur = epJobs.TryGetValue(Text2070.Prefix + Text2070.EpilepsyFile, out var done) && done.Length > 0
                ? done : Rda2.ReadFile(P(ep.rel), ep.entry);
            epJobs[Text2070.Prefix + Text2070.EpilepsyFile] = FontList2070.PatchEpilepsyFont(cur);
            var conf = Last(ConfigArchives, rel => Path.Combine(gameRoot, rel), n => n == FontList2070.Props || n == FontList2070.Css)
                .ToDictionary(kv => kv.Key, kv => kv.Value);
            if (!conf.ContainsKey(FontList2070.Props) || !conf.ContainsKey(FontList2070.Css))
                throw new InvalidDataException("게임 파일에서 글꼴 목록(properties.xml)이나 textstyles.css를 찾지 못했습니다.");
            var props = conf[FontList2070.Props];
            var css = conf[FontList2070.Css];
            Of(adds, ep.rel)[FontList2070.Props] = FontList2070.PatchFontListBytes(Rda2.ReadFile(Path.Combine(gameRoot, props.rel), props.entry));
            Of(adds, ep.rel)[FontList2070.Css] = FontList2070.PatchCssBytes(Rda2.ReadFile(Path.Combine(gameRoot, css.rel), css.entry));

            var extra = jobs.Keys.Concat(adds.Keys).Where(r => !Targets.Contains(r, StringComparer.OrdinalIgnoreCase)).ToList();
            if (extra.Count > 0) throw new InvalidDataException("예상하지 못한 파일을 고쳐야 합니다: " + string.Join(", ", extra));

            foreach (var rel in Targets)
            {
                progress?.Report(rel);
                var dst = Path.Combine(outputRoot, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                jobs.TryGetValue(rel, out var j);
                adds.TryGetValue(rel, out var a);
                if (j == null && a == null) { File.Copy(Path.Combine(inputRoot, rel), dst, true); File.SetAttributes(dst, FileAttributes.Normal); continue; }
                if (a != null)
                {
                    // Not in an original, but another patch may have put a file of that name there already: replace it.
                    var have = new HashSet<string>(Rda2.ReadEntries(Path.Combine(inputRoot, rel)).Select(e => e.Name));
                    foreach (var n in a.Keys.Where(have.Contains).ToList())
                    {
                        if (j == null) j = new Dictionary<string, byte[]>();
                        j[n] = a[n];
                        a.Remove(n);
                    }
                }
                Rda2.WritePatched(Path.Combine(inputRoot, rel), dst, j, a);
                var es = Rda2.ReadEntries(dst).ToDictionary(e => e.Name);
                foreach (var kv in (j ?? new Dictionary<string, byte[]>()).Concat(a ?? new Dictionary<string, byte[]>()))
                    if (!Rda2.ReadFile(dst, es[kv.Key]).SequenceEqual(kv.Value))
                        throw new InvalidDataException(rel + " 확인 실패: " + kv.Key);
            }
            return s;
        }

        public void Verify(string outputRoot)
        {
            foreach (var rel in Targets) Rda2.ReadEntries(Path.Combine(outputRoot, rel));   // every archive still reads
            var names = Targets.SelectMany(r => Rda2.ReadEntries(Path.Combine(outputRoot, r)).Select(e => e.Name)).ToList();
            foreach (var need in Payload2070.FontFiles.Select(f => FontList2070.FontDir + f).Concat(new[] { FontList2070.Props, FontList2070.Css }))
                if (!names.Contains(need)) throw new InvalidDataException("결과에 " + need + "가 없습니다.");
        }

        static readonly Regex Hangul = new Regex("[가-힣]");

        /// <summary>The community Korean patch 1.6 keeps the originals it replaced in the game root as
        /// &lt;name&gt;.rda.bak. A .bak whose SHA256 is a known original stands in for the patched game file.</summary>
        public IReadOnlyDictionary<string, string> OriginalCopies(string root)
        {
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var rel in Targets)
                {
                    var bak = Path.Combine(root, Path.GetFileName(rel) + ".bak");
                    var cur = Path.Combine(root, rel);
                    if (!File.Exists(bak) || !File.Exists(cur)) continue;
                    var key = rel.Replace('\\', '/');
                    var known = new HashSet<string>(KnownEditions.Select(ed => ed.Files.TryGetValue(key, out var h) ? h : null).Where(h => h != null));
                    if (known.Contains(CachedSha(cur)) || !known.Contains(CachedSha(bak))) continue;
                    r[rel] = bak;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            return r;
        }

        static readonly Dictionary<string, (long len, DateTime time, string sha)> shaCache = new Dictionary<string, (long, DateTime, string)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>SHA256 of a file, remembered while its size and write time stay the same (the screen asks often).</summary>
        static string CachedSha(string path)
        {
            var fi = new FileInfo(path);
            lock (shaCache)
                if (shaCache.TryGetValue(path, out var c) && c.len == fi.Length && c.time == fi.LastWriteTimeUtc) return c.sha;
            var sha = Installer.Sha256(path);
            lock (shaCache) shaCache[path] = (fi.Length, fi.LastWriteTimeUtc, sha);
            return sha;
        }

        /// <summary>Signs of a Korean patch (ours, the community 1.6, or another): our font files in the archives, the font
        /// list or css added to patch9 (originals have neither there), Hangul in any text file.</summary>
        public List<string> FindTraces(string root, ICollection<string> only = null)
        {
            var t = new List<string>();
            try
            {
                foreach (var rel in Targets.Where(r => only == null || only.Contains(r)))
                {
                    var path = Path.Combine(root, rel);
                    var es = Rda2.ReadEntries(path);
                    if (es.Any(e => e.Name.StartsWith(FontList2070.FontDir + "annokr_", StringComparison.OrdinalIgnoreCase)))
                        t.Add(rel + ": 한글패치 글꼴이 들어 있음");
                    if (rel.EndsWith("patch9.rda", StringComparison.OrdinalIgnoreCase) && es.Any(e => e.Name == FontList2070.Props || e.Name == FontList2070.Css))
                        t.Add(rel + ": 글꼴 설정 파일이 추가되어 있음");
                    foreach (var e in es.Where(e => e.Name.StartsWith(Text2070.Prefix)))
                    {
                        string text;
                        try { text = Text2070.Decode(Rda2.ReadFile(path, e), out _); }
                        catch (System.Text.DecoderFallbackException) { continue; }   // not text we know; not a sign of a patch
                        if (Hangul.IsMatch(text)) { t.Add(rel + ": 문장에 한글이 있음 (" + e.Name.Substring(Text2070.Prefix.Length) + ")"); break; }
                    }
                }
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                t.Add("파일을 읽을 수 없음: " + ex.Message);
            }
            return t;
        }
    }
}
