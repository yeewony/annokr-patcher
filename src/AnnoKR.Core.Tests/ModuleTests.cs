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
    }
}
