using System;
using AnnoKR.Patcher;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    [TestClass]
    public class CliTests
    {
        [TestMethod]
        public void Parse_DryRunWithGameAndOut()
        {
            var a = CliArgs.Parse(new[] { "--dry-run", "--game", @"E:\게임 폴더", "--out", @"C:\o" });
            Assert.IsTrue(a.DryRun);
            Assert.AreEqual(@"E:\게임 폴더", a.Game);
            Assert.AreEqual(@"C:\o", a.Out);
            Assert.IsTrue(a.IsCommandLine);
        }

        [TestMethod]
        public void Parse_Unknown_Throws()
        {
            Assert.ThrowsException<ArgumentException>(() => CliArgs.Parse(new[] { "--nope" }));
            Assert.ThrowsException<ArgumentException>(() => CliArgs.Parse(new[] { "--game" }));
        }

        [TestMethod]
        public void Parse_Empty_IsGui()
        {
            var a = CliArgs.Parse(new string[0]);
            Assert.IsFalse(a.DryRun);
            Assert.IsFalse(a.IsCommandLine);
        }
    }
}
