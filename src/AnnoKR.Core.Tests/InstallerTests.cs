using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AnnoKR.Core.Games;
using AnnoKR.Core.Games.Anno1404;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    [TestClass]
    public class InstallerTests
    {
        static Dictionary<string, byte[]> Snapshot(string root) =>
            Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToDictionary(f => f.Substring(root.Length + 1), File.ReadAllBytes);

        static void AssertSame(Dictionary<string, byte[]> a, Dictionary<string, byte[]> b)
        {
            CollectionAssert.AreEquivalent(a.Keys.ToList(), b.Keys.ToList());
            foreach (var k in a.Keys) CollectionAssert.AreEqual(a[k], b[k], k);
        }

        static Installer Make(string game, Func<bool> running = null) =>
            new Installer(game, new Anno1404Module(PatchBuilderTests.MiniPayload()), running ?? (() => false));

        [TestMethod]
        public void Detect_NotInstalled()
        {
            Assert.AreEqual(InstallState.NotInstalled, Make(PatchBuilderTests.CopyMiniGame()).Detect().State);
        }

        class SyncProgress : IProgress<string>
        {
            public List<string> Messages = new List<string>();
            public void Report(string value) => Messages.Add(value);
        }

        [TestMethod]
        public void Install_EndsWithVerifyStep()
        {
            var p = new SyncProgress();
            Make(PatchBuilderTests.CopyMiniGame()).Install(p, false);
            Assert.AreEqual(Installer.StepVerify, p.Messages.Last());
        }

        [TestMethod]
        public void Install_VerifyStep_DetectsTamperedFile_AndRollsBack()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var orig = Snapshot(game);
            var inst = Make(game);
            inst.BeforeVerifyHook = () => File.WriteAllBytes(GameFiles.In(game).AddonEng0, new byte[] { 1, 2, 3 });
            Assert.ThrowsException<InvalidDataException>(() => inst.Install(null, false));
            AssertSame(orig, Snapshot(game));
        }

        [TestMethod]
        public void Install_Then_Detect_Installed_AndOriginalsBackedUp()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var orig = Snapshot(game);
            var inst = Make(game);
            inst.Install(null, false);
            var st = inst.Detect();
            Assert.AreEqual(InstallState.Installed, st.State);
            Assert.AreEqual(1, st.InstalledVersion);
            foreach (var rel in GameFiles.Relative)
                CollectionAssert.AreEqual(orig[rel], File.ReadAllBytes(Path.Combine(game, Installer.BackupDirName, rel)), rel);
            CollectionAssert.AreEqual(new byte[] { 0x4D, 0x5A, 1 }, File.ReadAllBytes(Path.Combine(game, "version.dll")));
            Assert.IsTrue(File.Exists(Path.Combine(game, "korean_fonts", "GowunDodum-Regular.ttf")));
            Assert.IsTrue(File.Exists(Path.Combine(game, "korean_fonts", "GowunDodum-OFL.txt")));
            Assert.IsFalse(Directory.Exists(Path.Combine(game, Installer.TempDirName)));
        }

        [TestMethod]
        public void Uninstall_RestoresByteIdentical_AndRemovesAddedFiles()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var orig = Snapshot(game);
            var inst = Make(game);
            inst.Install(null, false);
            File.WriteAllBytes(Path.Combine(game, "korean_fonts", "warm_fonts.bin"), new byte[] { 1 });
            File.WriteAllText(Path.Combine(game, "annokr_hook_Anno1404Addon.log"), "log");
            inst.Uninstall(null);
            AssertSame(orig, Snapshot(game));
            Assert.IsFalse(Directory.Exists(Path.Combine(game, "korean_fonts")));
            Assert.AreEqual(InstallState.NotInstalled, inst.Detect().State);
        }

        [TestMethod]
        public void Install_Refuses_WhenGameRunning()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var orig = Snapshot(game);
            Assert.ThrowsException<GameRunningException>(() => Make(game, () => true).Install(null, false));
            AssertSame(orig, Snapshot(game));
        }

        [TestMethod]
        public void Install_Refuses_PatchedInput()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var main = GameFiles.In(game).MainEng0;
            var tmp = main + ".x";
            Rda2.WritePatched(main, tmp, new Dictionary<string, byte[]> {
                { "data/loca/eng/txt/interface.txt", Encoding.Unicode.GetBytes("﻿100=길드\r\n") } }, null);
            File.Copy(tmp, main, true);
            File.Delete(tmp);
            var inst = Make(game);
            Assert.AreEqual(InstallState.Abnormal, inst.Detect().State);
            var ex = Assert.ThrowsException<NotOriginalException>(() => inst.Install(null, false));
            Assert.IsTrue(ex.Traces.Count > 0);
            Assert.IsFalse(Directory.Exists(Path.Combine(game, Installer.BackupDirName)));
        }

        static void PatchMainEng0(string game)
        {
            var main = GameFiles.In(game).MainEng0;
            var tmp = main + ".x";
            Rda2.WritePatched(main, tmp, new Dictionary<string, byte[]> {
                { "data/loca/eng/txt/interface.txt", Encoding.Unicode.GetBytes("\ufeff100=길드\r\n") } }, null);
            File.Copy(tmp, main, true);
            File.Delete(tmp);
        }

        [TestMethod]
        public void Install_Overwrite_NotOriginal_BacksUpAsIs_UninstallPutsItBack()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            PatchMainEng0(game);
            var before = Snapshot(game);
            var inst = Make(game);
            inst.Install(null, false, true);
            Assert.AreEqual(InstallState.Installed, inst.Detect().State);
            CollectionAssert.AreEqual(before[@"maindata\eng0.rda"], File.ReadAllBytes(Path.Combine(game, Installer.BackupDirName, @"maindata\eng0.rda")));
            inst.Uninstall(null);
            AssertSame(before, Snapshot(game));
        }

        [TestMethod]
        public void Install_OriginalCopy_UsedAsBackup_UninstallGivesOriginal()
        {
            var pristine = PatchBuilderTests.CopyMiniGame();
            var game = PatchBuilderTests.CopyMiniGame();
            var bak = Path.Combine(game, "eng0.rda.bak");
            File.Copy(GameFiles.In(game).MainEng0, bak);
            PatchMainEng0(game);
            var module = new FreshProxyModule { Copies = r => new Dictionary<string, string> { { @"maindata\eng0.rda", Path.Combine(r, "eng0.rda.bak") } } };
            var inst = new Installer(game, module, () => false);
            var st = inst.Detect();
            Assert.AreEqual(InstallState.NotInstalled, st.State, string.Join("|", st.Problems));
            CollectionAssert.AreEqual(new[] { @"maindata\eng0.rda" }, st.OriginalCopies);
            inst.Install(null, false);
            Assert.AreEqual(InstallState.Installed, inst.Detect().State);
            inst.Uninstall(null);
            CollectionAssert.AreEqual(File.ReadAllBytes(GameFiles.In(pristine).MainEng0), File.ReadAllBytes(GameFiles.In(game).MainEng0));
            Assert.IsTrue(File.Exists(bak));
        }

        [TestMethod]
        public void Install_OriginalCopy_FailedInstall_PutsPatchedFileBack()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            File.Copy(GameFiles.In(game).MainEng0, Path.Combine(game, "eng0.rda.bak"));
            PatchMainEng0(game);
            var before = Snapshot(game);
            var module = new FreshProxyModule { Copies = r => new Dictionary<string, string> { { @"maindata\eng0.rda", Path.Combine(r, "eng0.rda.bak") } } };
            var inst = new Installer(game, module, () => false);
            inst.BeforeVerifyHook = () => File.WriteAllBytes(GameFiles.In(game).AddonEng0, new byte[] { 1, 2, 3 });
            Assert.ThrowsException<InvalidDataException>(() => inst.Install(null, false));
            AssertSame(before, Snapshot(game));
        }

        [TestMethod]
        public void PatchTraces_FindsEachKind()
        {
            var outDir = Fixtures.TempDir();
            PatchBuilder.Build(GameFiles.In(PatchBuilderTests.MiniGame), GameFiles.In(outDir), PatchBuilderTests.MiniPayload(), null);
            Assert.AreEqual(0, PatchTraces.Find(GameFiles.In(PatchBuilderTests.MiniGame)).Count);
            var t = PatchTraces.Find(GameFiles.In(outDir));
            Assert.IsTrue(t.Any(x => x.StartsWith(@"maindata\eng0.rda")), string.Join("|", t));
            Assert.IsTrue(t.Any(x => x.StartsWith(@"addon\eng0.rda")), string.Join("|", t));
            Assert.IsTrue(t.Any(x => x.StartsWith(@"ahe\a4he0.rda")), string.Join("|", t));
            var mixed = GameFiles.In(PatchBuilderTests.MiniGame);
            mixed.HeRda = GameFiles.In(outDir).HeRda;
            Assert.IsTrue(PatchTraces.Find(mixed).Any(x => x.StartsWith(@"ahe\file.db")));
        }

        [TestMethod]
        public void Install_ForeignVersionDll_RequiresAccept_AndRestoredOnUninstall()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var foreign = Encoding.ASCII.GetBytes("FOREIGN-DLL");
            File.WriteAllBytes(Path.Combine(game, "version.dll"), foreign);
            var orig = Snapshot(game);
            var inst = Make(game);
            Assert.ThrowsException<ForeignVersionDllException>(() => inst.Install(null, false));
            AssertSame(orig, Snapshot(game));
            inst.Install(null, true);
            CollectionAssert.AreEqual(new byte[] { 0x4D, 0x5A, 1 }, File.ReadAllBytes(Path.Combine(game, "version.dll")));
            inst.Uninstall(null);
            AssertSame(orig, Snapshot(game));
        }

        [TestMethod]
        public void Install_FailureMidway_LeavesOriginals()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var orig = Snapshot(game);
            var inst = Make(game);
            int n = 0;
            inst.BeforeReplaceHook = rel => { if (++n == 3) throw new IOException("disk full (test)"); };
            Assert.ThrowsException<IOException>(() => inst.Install(null, false));
            AssertSame(orig, Snapshot(game));
            Assert.AreEqual(InstallState.NotInstalled, inst.Detect().State);
        }

        [TestMethod]
        public void Install_ReadOnlyTargets_Succeed_AndUninstallRestores()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var orig = Snapshot(game);
            foreach (var f in GameFiles.In(game).All) File.SetAttributes(f, FileAttributes.ReadOnly);
            var inst = Make(game);
            Assert.IsTrue(inst.DryRun(Fixtures.TempDir(), null).Ok);
            inst.Install(null, false);
            Assert.AreEqual(InstallState.Installed, inst.Detect().State);
            inst.Uninstall(null);
            AssertSame(orig, Snapshot(game));
        }

        [TestMethod]
        public void Install_RollbackFails_KeepsBackups_DetectInterrupted_RecoverRestores()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var orig = Snapshot(game);
            var inst = Make(game);
            FileStream lockStream = null;
            int n = 0;
            inst.BeforeReplaceHook = rel =>
            {
                if (++n != 3) return;
                Assert.IsTrue(Manifest.Load(Path.Combine(game, Installer.BackupDirName, "manifest.json")).InProgress);
                lockStream = new FileStream(GameFiles.In(game).MainEng0, FileMode.Open, FileAccess.Read, FileShare.None);
                throw new IOException("disk full (test)");
            };
            try
            {
                var ex = Assert.ThrowsException<RollbackFailedException>(() => inst.Install(null, false));
                Assert.IsInstanceOfType(ex.InnerException, typeof(IOException));
            }
            finally { lockStream?.Dispose(); }
            foreach (var rel in GameFiles.Relative)
                CollectionAssert.AreEqual(orig[rel], File.ReadAllBytes(Path.Combine(game, Installer.BackupDirName, rel)), rel);
            Assert.AreEqual(InstallState.Interrupted, inst.Detect().State);
            inst.Uninstall(null);
            AssertSame(orig, Snapshot(game));
        }

        [TestMethod]
        public void Reinstall_ForeignDllAppeared_BackedUpAndRestoredOnUninstall()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var orig = Snapshot(game);
            var inst = Make(game);
            inst.Install(null, false);
            var foreign = Encoding.ASCII.GetBytes("RESHADE");
            File.WriteAllBytes(Path.Combine(game, "version.dll"), foreign);
            Assert.ThrowsException<ForeignVersionDllException>(() => inst.Install(null, false));
            inst.Install(null, true);
            inst.Uninstall(null);
            CollectionAssert.AreEqual(foreign, File.ReadAllBytes(Path.Combine(game, "version.dll")));
            File.Delete(Path.Combine(game, "version.dll"));
            AssertSame(orig, Snapshot(game));
        }

        [TestMethod]
        public void Uninstall_ForeignDllRestoreFails_Throws_AndKeepsBackup()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var foreign = Encoding.ASCII.GetBytes("FOREIGN-DLL");
            var dll = Path.Combine(game, "version.dll");
            File.WriteAllBytes(dll, foreign);
            var orig = Snapshot(game);
            var inst = Make(game);
            inst.Install(null, true);
            using (new FileStream(dll, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var ex = Assert.ThrowsException<IOException>(() => inst.Uninstall(null));
                StringAssert.Contains(ex.Message, "백업");
            }
            var backup = Path.Combine(game, Installer.BackupDirName, "version.dll.foreign");
            CollectionAssert.AreEqual(foreign, File.ReadAllBytes(backup));
            Assert.IsTrue(File.Exists(Path.Combine(game, Installer.BackupDirName, "manifest.json")));
            inst.Uninstall(null);
            AssertSame(orig, Snapshot(game));
        }

        [TestMethod]
        public void Uninstall_ForeignDllBackedUp_ThenAnotherModDll_KeepsBoth()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var foreign = Encoding.ASCII.GetBytes("FOREIGN-DLL");
            var other = Encoding.ASCII.GetBytes("ANOTHER-MOD");
            var dll = Path.Combine(game, "version.dll");
            File.WriteAllBytes(dll, foreign);
            var inst = Make(game);
            inst.Install(null, true);
            File.WriteAllBytes(dll, other);
            inst.Uninstall(null);
            CollectionAssert.AreEqual(other, File.ReadAllBytes(dll));
            CollectionAssert.AreEqual(foreign, File.ReadAllBytes(Path.Combine(game, "version.dll.annokr-old")));
            Assert.IsFalse(Directory.Exists(Path.Combine(game, Installer.BackupDirName)));
        }

        [TestMethod]
        public void Reinstall_AnotherModDllOverOurs_KeepsFirstForeignBackup()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var foreign = Encoding.ASCII.GetBytes("FOREIGN-DLL");
            var other = Encoding.ASCII.GetBytes("ANOTHER-MOD");
            var dll = Path.Combine(game, "version.dll");
            File.WriteAllBytes(dll, foreign);
            var inst = Make(game);
            inst.Install(null, true);
            File.WriteAllBytes(dll, other);   // a second mod replaced our DLL after install
            inst.Install(null, true);
            var backup = Path.Combine(game, Installer.BackupDirName, "version.dll.foreign");
            CollectionAssert.AreEqual(foreign, File.ReadAllBytes(backup));
            CollectionAssert.AreEqual(other, File.ReadAllBytes(Path.Combine(game, "version.dll.annokr-old")));
            CollectionAssert.AreEqual(new byte[] { 0x4D, 0x5A, 1 }, File.ReadAllBytes(dll));
            inst.Uninstall(null);
            CollectionAssert.AreEqual(foreign, File.ReadAllBytes(dll));
            CollectionAssert.AreEqual(other, File.ReadAllBytes(Path.Combine(game, "version.dll.annokr-old")));
            Assert.IsFalse(File.Exists(Path.Combine(game, "version.dll.annokr-old2")));
        }

        [TestMethod]
        public void Uninstall_ForeignDllAlreadyPutBack_NoDuplicateOld()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var foreign = Encoding.ASCII.GetBytes("FOREIGN-DLL");
            var dll = Path.Combine(game, "version.dll");
            File.WriteAllBytes(dll, foreign);
            var orig = Snapshot(game);
            var inst = Make(game);
            inst.Install(null, true);
            File.WriteAllBytes(dll, foreign);   // an earlier uninstall put it back, then failed before removing the backup folder
            inst.Uninstall(null);
            AssertSame(orig, Snapshot(game));
            Assert.IsFalse(File.Exists(Path.Combine(game, "version.dll.annokr-old")));
        }

        [TestMethod]
        public void Uninstall_AfterGameUpdate_KeepsUpdatedFiles()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var inst = Make(game);
            inst.Install(null, false);
            var newAddon = Path.Combine(Fixtures.TempDir(), "eng0.rda");
            Rda2.WritePatched(Path.Combine(PatchBuilderTests.MiniGame, "addon", "eng0.rda"), newAddon, null,
                new Dictionary<string, byte[]> { { "data/new_in_update.txt", new byte[] { 7 } } });
            File.Copy(newAddon, GameFiles.In(game).AddonEng0, true);
            inst.Uninstall(null);
            CollectionAssert.AreEqual(File.ReadAllBytes(newAddon), File.ReadAllBytes(GameFiles.In(game).AddonEng0));
            CollectionAssert.AreEqual(File.ReadAllBytes(Path.Combine(PatchBuilderTests.MiniGame, "maindata", "eng0.rda")),
                                      File.ReadAllBytes(GameFiles.In(game).MainEng0));
            Assert.AreEqual(InstallState.NotInstalled, inst.Detect().State);
        }

        [TestMethod]
        public void Leftovers_OurDllWithoutManifest_CleanupMakesNotInstalled()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var orig = Snapshot(game);
            File.WriteAllBytes(Path.Combine(game, "version.dll"), new byte[] { 0x4D, 0x5A, 1 });
            Directory.CreateDirectory(Path.Combine(game, "korean_fonts"));
            File.WriteAllBytes(Path.Combine(game, "korean_fonts", "warm_fonts.bin"), new byte[] { 1 });
            var inst = Make(game);
            var st = inst.Detect();
            Assert.AreEqual(InstallState.Abnormal, st.State);
            Assert.IsTrue(st.HasOurLeftovers);
            inst.RemoveLeftovers();
            Assert.AreEqual(InstallState.NotInstalled, inst.Detect().State);
            AssertSame(orig, Snapshot(game));
        }

        [TestMethod]
        public void Detect_ManifestMissingOutputHash_NoCrash()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var inst = Make(game);
            inst.Install(null, false);
            var mp = Path.Combine(game, Installer.BackupDirName, "manifest.json");
            var m = Manifest.Load(mp);
            m.OutputSha256.Remove(@"ahe\file.db");
            m.Save(mp);
            Assert.AreEqual(InstallState.UpdateDetected, inst.Detect().State);
        }

        [TestMethod]
        public void Reinstall_UsesBackupAsInput()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var inst = Make(game);
            inst.Install(null, false);
            var first = Snapshot(game);
            inst.Install(null, false);
            var second = Snapshot(game);
            foreach (var rel in GameFiles.Relative.Concat(GameFiles.Relative.Select(r => Path.Combine(Installer.BackupDirName, r))))
                CollectionAssert.AreEqual(first[rel], second[rel], rel);
        }

        [TestMethod]
        public void GameUpdate_PartialOverwrite_DetectedAndRebacked()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var inst = Make(game);
            inst.Install(null, false);
            // the "update" puts a new original addon eng0 back (different bytes from the old original)
            var newAddon = Path.Combine(Fixtures.TempDir(), "eng0.rda");
            Rda2.WritePatched(Path.Combine(PatchBuilderTests.MiniGame, "addon", "eng0.rda"), newAddon, null,
                new Dictionary<string, byte[]> { { "data/new_in_update.txt", new byte[] { 7 } } });
            File.Copy(newAddon, GameFiles.In(game).AddonEng0, true);
            var st = inst.Detect();
            Assert.AreEqual(InstallState.UpdateDetected, st.State);
            CollectionAssert.AreEqual(new[] { @"addon\eng0.rda" }, st.Problems);
            inst.Install(null, false);
            Assert.AreEqual(InstallState.Installed, inst.Detect().State);
            CollectionAssert.AreEqual(File.ReadAllBytes(newAddon), File.ReadAllBytes(Path.Combine(game, Installer.BackupDirName, "addon", "eng0.rda")));
            Assert.IsTrue(Rda2.ReadEntries(GameFiles.In(game).AddonEng0).Any(e => e.Name == "data/new_in_update.txt"));
        }

        [TestMethod]
        public void DryRun_WritesNothingToGame()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var orig = Snapshot(game);
            var outDir = Fixtures.TempDir();
            var r = Make(game).DryRun(outDir, null);
            Assert.IsTrue(r.Ok, r.Report);
            AssertSame(orig, Snapshot(game));
            Assert.IsTrue(File.Exists(Path.Combine(outDir, "report.txt")));
            Assert.IsTrue(File.Exists(Path.Combine(outDir, "ahe", "file.db")));
            StringAssert.Contains(r.Report, "패치 흔적 없음");
        }

        /// <summary>1404 module whose ProxyDll is a new object (same path) on every access.</summary>
        class FreshProxyModule : IGameModule
        {
            readonly Anno1404Module m = new Anno1404Module(PatchBuilderTests.MiniPayload());
            public string Id => m.Id;
            public string Title => m.Title;
            public string EditionLabel => m.EditionLabel;
            public bool Ready => m.Ready;
            public string RequiredExe => m.RequiredExe;
            public int? SteamAppId => m.SteamAppId;
            public int? UbisoftInstallId => m.UbisoftInstallId;
            public string[] ProcessNames => m.ProcessNames;
            public string[] TargetFiles => m.TargetFiles;
            public bool IsValidGameDir(string dir) => m.IsValidGameDir(dir);
            public string GameVersion(string dir) => m.GameVersion(dir);
            public int DataVersion => m.DataVersion;
            public IReadOnlyList<AddedFile> AddedFiles => m.AddedFiles;
            public AddedFile ProxyDll => new AddedFile { RelPath = m.ProxyDll.RelPath, Bytes = m.ProxyDll.Bytes };
            public bool IsOurProxyDll(string path) => m.IsOurProxyDll(path);
            public IEnumerable<string> Byproducts(string root) => m.Byproducts(root);
            public IReadOnlyList<KnownEdition> KnownEditions => m.KnownEditions;
            public BuildStats Build(string inputRoot, string gameRoot, string outputRoot, IProgress<string> progress) => m.Build(inputRoot, gameRoot, outputRoot, progress);
            public void Verify(string outputRoot) => m.Verify(outputRoot);
            public List<string> FindTraces(string root, ICollection<string> only = null) => m.FindTraces(root, only);
            public Func<string, IReadOnlyDictionary<string, string>> Copies;
            public IReadOnlyDictionary<string, string> OriginalCopies(string root) => Copies != null ? Copies(root) : m.OriginalCopies(root);
            public string UnsupportedEdition(string dir) => m.UnsupportedEdition(dir);
            public string[] OtherEditionExes => m.OtherEditionExes;
        }

        [TestMethod]
        public void ProxyDll_MatchedByPath_ForeignDllRestoredOnUninstall()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var foreign = Encoding.ASCII.GetBytes("FOREIGN-DLL");
            File.WriteAllBytes(Path.Combine(game, "version.dll"), foreign);
            var orig = Snapshot(game);
            var inst = new Installer(game, new FreshProxyModule(), () => false);
            inst.Install(null, true);
            CollectionAssert.AreEqual(new byte[] { 0x4D, 0x5A, 1 }, File.ReadAllBytes(Path.Combine(game, "version.dll")));
            inst.Uninstall(null);
            CollectionAssert.AreEqual(foreign, File.ReadAllBytes(Path.Combine(game, "version.dll")));
            AssertSame(orig, Snapshot(game));
        }
    }
}
