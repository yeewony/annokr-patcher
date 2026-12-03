using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    [TestClass]
    public class PatchBuilderTests
    {
        internal static string MiniGame => Path.Combine(Fixtures.Dir, "mini_game");
        static string MiniPython => Path.Combine(Fixtures.Dir, "mini_python");

        /// <summary>Payload equivalent to fixtures/mini_payload + the fake font fixtures_gen.py used.</summary>
        internal static Payload MiniPayload()
        {
            var dir = Path.Combine(Fixtures.Dir, "mini_payload");
            var p = new Payload
            {
                Version = 1,
                Font = Encoding.ASCII.GetBytes("GOWUNFONT"),
                FontLicense = Encoding.ASCII.GetBytes("OFL"),
                VersionDll = new byte[] { 0x4D, 0x5A, 1 },
                Logo = new byte[0],
                KnownEditions = new List<KnownEdition>(),
                HeTexts = Payload.ReadJson<Dictionary<string, string>>(File.ReadAllBytes(Path.Combine(dir, "data", "he", "texts_ko.json"))),
            };
            var loca = Path.Combine(dir, "data", "loca");
            foreach (var f in Directory.GetFiles(loca, "*.tsv", SearchOption.AllDirectories))
            {
                var rel = f.Substring(loca.Length + 1).Replace('\\', '/');
                p.Loca[rel.Substring(0, rel.Length - 4)] = Tsv.Parse(File.ReadAllText(f, Encoding.UTF8));
            }
            return p;
        }

        /// <summary>Copy of the mini game in a fresh folder whose path contains Korean and spaces.</summary>
        internal static string CopyMiniGame()
        {
            var dst = Fixtures.TempDir();
            foreach (var f in Directory.GetFiles(MiniGame, "*", SearchOption.AllDirectories))
            {
                var t = Path.Combine(dst, f.Substring(MiniGame.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(t));
                File.Copy(f, t);
            }
            return dst;
        }

        static void AssertSameArchive(string expected, string actual, bool v22)
        {
            var a = v22 ? Rda22.ReadEntries(expected) : Rda2.ReadEntries(expected);
            var b = v22 ? Rda22.ReadEntries(actual) : Rda2.ReadEntries(actual);
            CollectionAssert.AreEqual(a.Select(e => e.Name).ToList(), b.Select(e => e.Name).ToList(), actual);
            for (int i = 0; i < a.Count; i++)
                CollectionAssert.AreEqual(Rda2.ReadFile(expected, a[i]), Rda2.ReadFile(actual, b[i]), a[i].Name);
        }

        [TestMethod]
        public void Build_MatchesPythonReference()
        {
            var outDir = Fixtures.TempDir();
            var stats = PatchBuilder.Build(GameFiles.In(MiniGame), GameFiles.In(outDir), MiniPayload(), null);
            var py = GameFiles.In(MiniPython);
            var cs = GameFiles.In(outDir);
            AssertSameArchive(py.MainEng0, cs.MainEng0, false);
            AssertSameArchive(py.AddonEng0, cs.AddonEng0, false);
            AssertSameArchive(py.HeRda, cs.HeRda, true);
            Assert.IsTrue(FileDb.IsConsistent(File.ReadAllBytes(cs.HeDb), Rda22.ReadEntries(cs.HeRda), out var bad), bad);
            Assert.AreEqual(1, stats.HeLines);
            Assert.AreEqual(2, stats.KeysApplied);
        }

        [TestMethod]
        public void Build_LeavesInputUntouched()
        {
            var game = CopyMiniGame();
            var before = Directory.GetFiles(game, "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);
            PatchBuilder.Build(GameFiles.In(game), GameFiles.In(Fixtures.TempDir()), MiniPayload(), null);
            foreach (var kv in before) CollectionAssert.AreEqual(kv.Value, File.ReadAllBytes(kv.Key), kv.Key);
        }

        [TestMethod]
        public void Build_CountsMissingKeys()
        {
            var p = MiniPayload();
            p.Loca["data/loca/eng/txt/interface.txt"]["777"] = "없는 키";
            p.Loca["data/loca/eng/txt/nope.txt"] = new Dictionary<string, string> { { "1", "x" } };
            var stats = PatchBuilder.Build(GameFiles.In(MiniGame), GameFiles.In(Fixtures.TempDir()), p, null);
            Assert.AreEqual(2, stats.KeysMissingInOriginal);
            Assert.IsTrue(stats.Warnings.Any(w => w.Contains("nope.txt")));
        }

        [TestMethod]
        public void Verify_DetectsCorruption()
        {
            var outDir = Fixtures.TempDir();
            var p = MiniPayload();
            PatchBuilder.Build(GameFiles.In(MiniGame), GameFiles.In(outDir), p, null);
            PatchBuilder.Verify(GameFiles.In(outDir), p);
            File.Copy(Path.Combine(MiniGame, "ahe", "file.db"), GameFiles.In(outDir).HeDb, true);
            Assert.ThrowsException<InvalidDataException>(() => PatchBuilder.Verify(GameFiles.In(outDir), p));
        }
    }
}

namespace AnnoKR.Core.Tests
{
    [TestClass]
    public class DryRunReportTests
    {
        [TestMethod]
        public void Render_ListsHashesStatsCopiesAndTraces()
        {
            var s = new BuildStats { LocaFiles = 19, KeysApplied = 22000, KeysMissingInOriginal = 3, HeLines = 727 };
            s.Warnings.Add("원본에 없는 번역 파일: x");
            var sha = new Dictionary<string, string> { { @"maindata\eng0.rda", "aa" } };
            var ed = new KnownEdition { Name = "Ubisoft Connect 4.0.4253", Files = new Dictionary<string, string>() };
            var r = DryRunReport.Render(@"E:\게임", 5, s, sha, ed, new[] { "version.dll" }, new[] { "흔적 하나" });
            StringAssert.Contains(r, @"E:\게임");
            StringAssert.Contains(r, "v5");
            StringAssert.Contains(r, @"maindata\eng0.rda  aa");
            StringAssert.Contains(r, "Ubisoft Connect 4.0.4253");
            StringAssert.Contains(r, "22000");
            StringAssert.Contains(r, "727");
            StringAssert.Contains(r, "version.dll");
            StringAssert.Contains(r, "흔적 하나");
            StringAssert.Contains(r, "원본에 없는 번역 파일: x");
            StringAssert.Contains(DryRunReport.Render(@"E:\g", 1, s, sha, null, new string[0], new string[0]), "알려진 원본과 다름");
        }
    }
}
