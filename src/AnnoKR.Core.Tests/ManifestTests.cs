using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AnnoKR.Core.Games.Anno1404;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    /// <summary>Manifests written by the v1/v2 installers (no game/patcher), and the version checks (design 5.3, 5.4).</summary>
    [TestClass]
    public class ManifestTests
    {
        static string LegacyPath(string name) => Path.Combine(Fixtures.Dir, "manifests", name);

        static Installer Make(string game, int dataVersion, int patcherVersion = 0)
        {
            var p = PatchBuilderTests.MiniPayload();
            p.Version = dataVersion;
            return new Installer(game, new Anno1404Module(p), () => false, patcherVersion);
        }

        static string ManifestPath(string game) => Path.Combine(game, Installer.BackupDirName, "manifest.json");

        static Dictionary<string, byte[]> Snapshot(string root) =>
            Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                     .Where(f => !f.Substring(root.Length + 1).StartsWith(Installer.BackupDirName + "\\"))
                     .ToDictionary(f => f.Substring(root.Length + 1), File.ReadAllBytes);

        /// <summary>Install the mini game with a module of <paramref name="installedVersion"/>, then replace the
        /// manifest with the legacy fixture (its real shape and field order), carrying over this install's hashes.</summary>
        static string InstallWithLegacyManifest(string fixture, int installedVersion, Func<string, string> edit = null)
        {
            var game = PatchBuilderTests.CopyMiniGame();
            Make(game, installedVersion).Install(null, false);
            var actual = Manifest.Load(ManifestPath(game));
            var text = File.ReadAllText(LegacyPath(fixture), Encoding.UTF8);
            var legacy = Manifest.Load(LegacyPath(fixture));
            foreach (var kv in legacy.OriginalSha256) text = text.Replace(kv.Value, actual.OriginalSha256[kv.Key]);
            foreach (var kv in legacy.OutputSha256) text = text.Replace(kv.Value, actual.OutputSha256[kv.Key]);
            if (edit != null) text = edit(text);
            Assert.IsFalse(text.Contains("\"game\"") || text.Contains("\"patcher\""));
            File.WriteAllText(ManifestPath(game), text, new UTF8Encoding(false));
            return game;
        }

        [TestMethod]
        public void Detect_LegacyV2Manifest_IsInstalledAnno1404()
        {
            var game = InstallWithLegacyManifest("v2.json", 2);
            var st = Make(game, 2).Detect();
            Assert.AreEqual(InstallState.Installed, st.State);
            Assert.AreEqual(2, st.InstalledVersion);
            var m = Manifest.Load(ManifestPath(game));
            Assert.IsNull(m.Game);
            Assert.IsNull(m.Patcher);
            Assert.AreEqual("anno1404", m.GameOrDefault);
        }

        [TestMethod]
        public void Detect_LegacyV1_WithDataV2_IsInstalledOlder()
        {
            var game = InstallWithLegacyManifest("v1.json", 1);
            var inst = Make(game, 2, 3);
            var st = inst.Detect();
            Assert.AreEqual(InstallState.Installed, st.State);
            Assert.AreEqual(1, st.InstalledVersion);
            Assert.IsTrue(st.InstalledVersion < 2);
            // The update itself goes through and records the new fields.
            inst.Install(null, false);
            var m = Manifest.Load(ManifestPath(game));
            Assert.AreEqual(2, m.Version);
            Assert.AreEqual("anno1404", m.Game);
            Assert.AreEqual(3, m.Patcher);
            Assert.AreEqual(InstallState.Installed, inst.Detect().State);
        }

        static string Version3(string text) => text.Replace("\"version\": 2,", "\"version\": 3,");

        [TestMethod]
        public void Detect_NewerInstalled()
        {
            var game = InstallWithLegacyManifest("v2.json", 2, Version3);
            var st = Make(game, 2).Detect();
            Assert.AreEqual(InstallState.NewerInstalled, st.State);
            Assert.AreEqual(3, st.InstalledVersion);
        }

        [TestMethod]
        public void Install_Refuses_WhenNewerInstalled()
        {
            var game = InstallWithLegacyManifest("v2.json", 2, Version3);
            var before = Snapshot(game);
            var manifest = File.ReadAllBytes(ManifestPath(game));
            var ex = Assert.ThrowsException<InvalidOperationException>(() => Make(game, 2).Install(null, false));
            Assert.AreEqual("이 패처보다 새 한글패치(v3)가 설치되어 있습니다. 사이트에서 최신 패처를 받으세요.", ex.Message);
            var after = Snapshot(game);
            CollectionAssert.AreEquivalent(before.Keys.ToList(), after.Keys.ToList());
            foreach (var k in before.Keys) CollectionAssert.AreEqual(before[k], after[k], k);
            CollectionAssert.AreEqual(manifest, File.ReadAllBytes(ManifestPath(game)));
        }

        [TestMethod]
        public void Uninstall_Allowed_WhenNewerInstalled()
        {
            var orig = PatchBuilderTests.CopyMiniGame();
            var origSha = Directory.GetFiles(orig, "*", SearchOption.AllDirectories)
                                   .ToDictionary(f => f.Substring(orig.Length + 1), Installer.Sha256);
            var game = InstallWithLegacyManifest("v2.json", 2, Version3);
            Make(game, 2).Uninstall(null);
            var now = Directory.GetFiles(game, "*", SearchOption.AllDirectories)
                               .ToDictionary(f => f.Substring(game.Length + 1), Installer.Sha256);
            CollectionAssert.AreEquivalent(origSha.Keys.ToList(), now.Keys.ToList());
            foreach (var k in origSha.Keys) Assert.AreEqual(origSha[k], now[k], k);
        }

        static Dictionary<string, byte[]> SnapshotAll(string root) =>
            Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToDictionary(f => f.Substring(root.Length + 1), File.ReadAllBytes);

        static void AssertSame(Dictionary<string, byte[]> a, Dictionary<string, byte[]> b)
        {
            CollectionAssert.AreEquivalent(a.Keys.ToList(), b.Keys.ToList());
            foreach (var k in a.Keys) CollectionAssert.AreEqual(a[k], b[k], k);
        }

        static void EditManifest(string game, Action<Manifest> edit)
        {
            var m = Manifest.Load(ManifestPath(game));
            edit(m);
            m.Save(ManifestPath(game));
        }

        [TestMethod]
        public void Uninstall_NewerInstall_RestoresManifestOnlyTargets_AndDeletesItsAddedFiles()
        {
            var game = InstallWithLegacyManifest("v2.json", 2, Version3);
            var orig = Encoding.ASCII.GetBytes("ORIGINAL NEW TARGET");
            var patched = Encoding.ASCII.GetBytes("PATCHED BY V3");
            // What a future v3 patcher would have done: one more target file and more added files.
            var rel = @"extra\new.rda";
            Directory.CreateDirectory(Path.Combine(game, "extra"));
            Directory.CreateDirectory(Path.Combine(game, Installer.BackupDirName, "extra"));
            File.WriteAllBytes(Path.Combine(game, Installer.BackupDirName, rel), orig);
            File.WriteAllBytes(Path.Combine(game, rel), patched);
            Directory.CreateDirectory(Path.Combine(game, "v3_added"));
            File.WriteAllBytes(Path.Combine(game, "v3_added", "a.bin"), new byte[] { 1 });
            File.WriteAllBytes(Path.Combine(game, "korean_fonts", "v3.ttf"), new byte[] { 2 });
            EditManifest(game, m =>
            {
                m.OriginalSha256[rel] = Installer.Sha256(Path.Combine(game, Installer.BackupDirName, rel));
                m.OutputSha256[rel] = Installer.Sha256(Path.Combine(game, rel));
                m.AddedFiles.Add(@"v3_added\a.bin");
                m.AddedFiles.Add(@"korean_fonts\v3.ttf");
            });
            var origGame = PatchBuilderTests.CopyMiniGame();
            Make(game, 2).Uninstall(null);
            var now = SnapshotAll(game);
            CollectionAssert.AreEqual(orig, now[rel]);
            var want = SnapshotAll(origGame);
            want[rel] = orig;
            AssertSame(want, now);
            Assert.IsFalse(Directory.Exists(Path.Combine(game, "v3_added")));
            Assert.IsFalse(Directory.Exists(Path.Combine(game, "korean_fonts")));
            Assert.IsFalse(Directory.Exists(Path.Combine(game, Installer.BackupDirName)));
        }

        /// <summary>A newer install with one manifest-only target <c>extra\new.rda</c>; returns its original bytes.</summary>
        static byte[] AddManifestOnlyTarget(string game, string rel, byte[] current, bool alsoAdded = false)
        {
            var orig = Encoding.ASCII.GetBytes("ORIGINAL NEW TARGET");
            var patched = Encoding.ASCII.GetBytes("PATCHED BY V3");
            Directory.CreateDirectory(Path.Combine(game, Path.GetDirectoryName(rel)));
            Directory.CreateDirectory(Path.Combine(game, Installer.BackupDirName, Path.GetDirectoryName(rel)));
            File.WriteAllBytes(Path.Combine(game, Installer.BackupDirName, rel), orig);
            File.WriteAllBytes(Path.Combine(game, rel), patched);
            EditManifest(game, m =>
            {
                m.OriginalSha256[rel] = Installer.Sha256(Path.Combine(game, Installer.BackupDirName, rel));
                m.OutputSha256[rel] = Installer.Sha256(Path.Combine(game, rel));
                if (alsoAdded) m.AddedFiles.Add(rel.ToUpperInvariant());
            });
            File.WriteAllBytes(Path.Combine(game, rel), current ?? patched);
            return orig;
        }

        [TestMethod]
        public void Uninstall_NewerInstall_ManifestOnlyTargetChanged_IsStillRestored()
        {
            var game = InstallWithLegacyManifest("v2.json", 2, Version3);
            var rel = @"extra\new.rda";
            var orig = AddManifestOnlyTarget(game, rel, Encoding.ASCII.GetBytes("CHANGED LATER"));
            Make(game, 2).Uninstall(null);
            CollectionAssert.AreEqual(orig, File.ReadAllBytes(Path.Combine(game, rel)));
        }

        [TestMethod]
        public void Uninstall_NewerInstall_AddedFileThatIsAlsoATarget_IsRestoredNotDeleted()
        {
            var game = InstallWithLegacyManifest("v2.json", 2, Version3);
            var rel = @"extra\new.rda";
            var orig = AddManifestOnlyTarget(game, rel, null, alsoAdded: true);
            Make(game, 2).Uninstall(null);
            CollectionAssert.AreEqual(orig, File.ReadAllBytes(Path.Combine(game, rel)));
        }

        [TestMethod]
        public void Detect_ManifestHashKeysInOtherCase_IsInstalled()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            Make(game, 2).Install(null, false);
            EditManifest(game, m =>
            {
                m.OutputSha256 = m.OutputSha256.ToDictionary(kv => kv.Key.ToUpperInvariant(), kv => kv.Value);
                m.OriginalSha256 = m.OriginalSha256.ToDictionary(kv => kv.Key.ToUpperInvariant(), kv => kv.Value);
            });
            var inst = Make(game, 2);
            Assert.AreEqual(InstallState.Installed, inst.Detect().State);
            inst.Install(null, false);   // reinstall reads OriginalSha256[rel]
            Assert.AreEqual(InstallState.Installed, inst.Detect().State);
        }

        [TestMethod]
        public void Save_ReplacesExistingManifest_AndLeavesNoTemp()
        {
            var dir = Fixtures.TempDir();
            var path = Path.Combine(dir, "manifest.json");
            new Manifest { Version = 1 }.Save(path);
            new Manifest { Version = 2 }.Save(path);
            Assert.AreEqual(2, Manifest.Load(path).Version);
            CollectionAssert.AreEqual(new[] { "manifest.json" }, Directory.GetFiles(dir).Select(Path.GetFileName).ToArray());
        }

        [TestMethod]
        public void Uninstall_Refuses_ManifestPathOutsideGame()
        {
            var game = InstallWithLegacyManifest("v2.json", 2);
            var outside = Path.Combine(Path.GetDirectoryName(game), "x");
            File.WriteAllBytes(outside, new byte[] { 7 });
            EditManifest(game, m => m.AddedFiles.Add(@"..\x"));
            var before = SnapshotAll(game);
            Assert.ThrowsException<InvalidDataException>(() => Make(game, 2).Uninstall(null));
            AssertSame(before, SnapshotAll(game));
            CollectionAssert.AreEqual(new byte[] { 7 }, File.ReadAllBytes(outside));
        }

        [TestMethod]
        public void Install_Refuses_WhenNewerInstallInterrupted()
        {
            var game = InstallWithLegacyManifest("v2.json", 2, Version3);
            EditManifest(game, m => m.InProgress = true);
            var inst = Make(game, 2);
            Assert.AreEqual(InstallState.Interrupted, inst.Detect().State);
            var before = SnapshotAll(game);
            var ex = Assert.ThrowsException<InvalidOperationException>(() => inst.Install(null, false));
            Assert.AreEqual("이 패처보다 새 한글패치(v3)가 설치되어 있습니다. 사이트에서 최신 패처를 받으세요.", ex.Message);
            AssertSame(before, SnapshotAll(game));
        }

        [TestMethod]
        public void Detect_ManifestOfOtherGame_IsOtherGame()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            Make(game, 2).Install(null, false);
            var m = Manifest.Load(ManifestPath(game));
            m.Game = "anno2070";
            m.Save(ManifestPath(game));
            var inst = Make(game, 2);
            Assert.AreEqual(InstallState.OtherGame, inst.Detect().State);
            var before = Snapshot(game);
            Assert.AreEqual("다른 게임의 설치 기록입니다.",
                Assert.ThrowsException<InvalidOperationException>(() => inst.Install(null, false)).Message);
            Assert.AreEqual("다른 게임의 설치 기록입니다.",
                Assert.ThrowsException<InvalidOperationException>(() => inst.Uninstall(null)).Message);
            var after = Snapshot(game);
            CollectionAssert.AreEquivalent(before.Keys.ToList(), after.Keys.ToList());
            foreach (var k in before.Keys) CollectionAssert.AreEqual(before[k], after[k], k);
        }

        [TestMethod]
        public void Install_WritesGameAndPatcher()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            Make(game, 2, 5).Install(null, false);
            var m = Manifest.Load(ManifestPath(game));
            Assert.AreEqual("anno1404", m.Game);
            Assert.AreEqual(5, m.Patcher);
            Assert.AreEqual(2, m.Version);
        }

        [TestMethod]
        public void LegacyManifest_RoundTrip_KeepsAllFields()
        {
            var a = Manifest.Load(LegacyPath("v2.json"));
            var path = Path.Combine(Fixtures.TempDir(), "manifest.json");
            a.Save(path);
            var text = File.ReadAllText(path, Encoding.UTF8);
            Assert.IsFalse(text.Contains("\"game\"") || text.Contains("\"patcher\""), text);
            var b = Manifest.Load(path);
            Assert.AreEqual(2, b.Version);
            Assert.AreEqual(a.InstalledUtc, b.InstalledUtc);
            CollectionAssert.AreEquivalent(a.OriginalSha256.ToList(), b.OriginalSha256.ToList());
            CollectionAssert.AreEquivalent(a.OutputSha256.ToList(), b.OutputSha256.ToList());
            CollectionAssert.AreEqual(a.AddedFiles, b.AddedFiles);
            Assert.AreEqual(a.ForeignVersionDllBackedUp, b.ForeignVersionDllBackedUp);
            Assert.AreEqual(a.InProgress, b.InProgress);
            Assert.AreEqual(4, b.OriginalSha256.Count);
            Assert.AreEqual(3, b.AddedFiles.Count);
            Assert.IsNull(b.Game);
            Assert.IsNull(b.Patcher);
        }
    }
}
