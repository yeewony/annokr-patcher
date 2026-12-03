using System;
using System.IO;
using AnnoKR.Core.Games;
using System.Linq;
using AnnoKR.Core.Games.Anno1404;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    [TestClass]
    public class ModuleTests
    {
        [TestMethod]
        public void Anno1404Module_DeclaresSpecValues()
        {
            var m = new Anno1404Module(TestPayload.Mini());
            Assert.AreEqual("anno1404", m.Id);
            Assert.AreEqual("Anno1404Addon.exe", m.RequiredExe);
            Assert.AreEqual(1281630, m.SteamAppId);
            Assert.AreEqual(16232, m.UbisoftInstallId);
            CollectionAssert.AreEqual(new[] { @"maindata\eng0.rda", @"addon\eng0.rda", @"ahe\a4he0.rda", @"ahe\file.db" }, m.TargetFiles);
            CollectionAssert.AreEquivalent(new[] { "version.dll", @"korean_fonts\GowunDodum-Regular.ttf", @"korean_fonts\GowunDodum-OFL.txt" },
                                           m.AddedFiles.Select(a => a.RelPath).ToArray());
            Assert.AreEqual("version.dll", m.ProxyDll.RelPath);
        }

        [TestMethod]
        public void Catalog_Order_And_Readiness()
        {
            var all = GameCatalog.All(new PatcherPayload { Anno1404 = TestPayload.Mini() });
            CollectionAssert.AreEqual(new[] { "anno1404", "anno2070", "anno2205" }, all.Select(m => m.Id).ToArray());
            CollectionAssert.AreEqual(new[] { true, false, false }, all.Select(m => m.Ready).ToArray());
            var none = GameCatalog.All(new PatcherPayload());
            Assert.IsFalse(none[0].Ready);
            Assert.AreEqual("anno1404", none[0].Id);
            Assert.AreEqual(1281630, none[0].SteamAppId);
        }

        [TestMethod]
        public void Pending2205_ValidWithExeInBinWin64()
        {
            var m = GameCatalog.All(new PatcherPayload())[2];
            var dir = Fixtures.TempDir();
            Assert.IsFalse(m.IsValidGameDir(dir));
            Directory.CreateDirectory(Path.Combine(dir, "Bin", "Win64"));
            File.WriteAllBytes(Path.Combine(dir, "Bin", "Win64", "Anno2205.exe"), new byte[] { 1 });
            Assert.IsTrue(m.IsValidGameDir(dir));
            Assert.AreEqual(0, m.TargetFiles.Length);
            Assert.AreEqual(0, m.AddedFiles.Count);
            Assert.IsNull(m.ProxyDll);
            Assert.AreEqual(0, m.FindTraces(dir).Count);
            Assert.IsNull(m.UnsupportedEdition(dir));
            Assert.IsFalse(m.IsOurProxyDll(Path.Combine(dir, "version.dll")));
            Assert.AreEqual(0, m.Byproducts(dir).Count());
            Assert.AreEqual(0, m.KnownEditions.Count);
            Assert.AreEqual(0, m.DataVersion);
            Assert.IsNull(m.GameVersion(Fixtures.TempDir()));
            Assert.ThrowsException<NotSupportedException>(() => m.Build(dir, dir, null));
            Assert.ThrowsException<NotSupportedException>(() => m.Verify(dir));
            CollectionAssert.AreEqual(new[] { "Anno2205", "Anno2205_plus" }, m.ProcessNames);
            Assert.AreEqual(1253, m.UbisoftInstallId);
        }

        [TestMethod]
        public void Installer_PendingModule_InstallThrows_DetectTouchesNothing()
        {
            var m = GameCatalog.All(new PatcherPayload())[1];
            var dir = Fixtures.TempDir();
            File.WriteAllBytes(Path.Combine(dir, "Anno5.exe"), new byte[] { 1 });
            // A manifest that would fail to parse proves Detect never reads the folder.
            Directory.CreateDirectory(Path.Combine(dir, Installer.BackupDirName));
            File.WriteAllText(Path.Combine(dir, Installer.BackupDirName, "manifest.json"), "{ not json");
            Func<string[]> snap = () => Directory.GetFileSystemEntries(dir, "*", SearchOption.AllDirectories)
                .OrderBy(p => p).Select(p => p + "|" + File.GetLastWriteTimeUtc(p).Ticks).ToArray();
            var before = snap();
            var inst = new Installer(dir, m, () => false);
            Assert.AreEqual(InstallState.NotInstalled, inst.Detect().State);
            Assert.ThrowsException<NotSupportedException>(() => inst.Install(null, false));
            Assert.ThrowsException<NotSupportedException>(() => inst.Uninstall(null));
            CollectionAssert.AreEqual(before, snap());
        }
    }
}
