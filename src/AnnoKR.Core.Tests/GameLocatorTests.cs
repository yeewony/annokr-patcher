using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    [TestClass]
    public class GameLocatorTests
    {
        class FakeRegistry : IRegistryReader
        {
            public Dictionary<string, string> Values = new Dictionary<string, string>();
            public Dictionary<string, List<string>> Keys = new Dictionary<string, List<string>>();
            public string GetString(string path, string name) => Values.TryGetValue(path + "|" + name, out var v) ? v : null;
            public IEnumerable<string> SubKeys(string path) => Keys.TryGetValue(path, out var k) ? k : new List<string>();
        }

        [TestMethod]
        public void SteamLibraries_ParsesPaths()
        {
            var vdf = "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"C:\\\\Program Files (x86)\\\\Steam\"\n\t}\n"
                    + "\t\"1\"\n\t{\n\t\t\"path\"\t\t\"E:\\\\SteamLibrary\"\n\t\t\"label\"\t\t\"\"\n\t}\n}";
            CollectionAssert.AreEqual(new[] { @"C:\Program Files (x86)\Steam", @"E:\SteamLibrary" }, GameLocator.SteamLibraries(vdf).ToList());
        }

        [TestMethod]
        public void Candidates_UbisoftUninstallSteam_NormalizedDedupedValidOnly()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            var steamLib = Path.Combine(Path.GetDirectoryName(game), "lib");
            var steamGame = Path.Combine(steamLib, "steamapps", "common", "Anno 1404 - History Edition");
            Directory.CreateDirectory(steamGame);   // exists but has no game files -> excluded
            var reg = new FakeRegistry();
            reg.Values[GameLocator.UbisoftKey + "|InstallDir"] = game.Replace('\\', '/') + "/";
            reg.Keys[GameLocator.UninstallKeys[0]] = new List<string> { "Uplay Install 16232", "Other" };
            reg.Values[GameLocator.UninstallKeys[0] + @"\Uplay Install 16232|DisplayName"] = "Anno 1404 - History Edition";
            reg.Values[GameLocator.UninstallKeys[0] + @"\Uplay Install 16232|InstallLocation"] = game;
            reg.Values[GameLocator.UninstallKeys[0] + @"\Other|DisplayName"] = "Something";
            reg.Values[GameLocator.SteamKey + "|InstallPath"] = @"C:\NoSteam";
            var vdf = "\"libraryfolders\" { \"0\" { \"path\" \"" + steamLib.Replace("\\", "\\\\") + "\" } }";
            var c = GameLocator.Candidates(reg, p => p == @"C:\NoSteam\steamapps\libraryfolders.vdf" ? vdf : null).ToList();
            CollectionAssert.AreEqual(new[] { game }, c);
        }

        [TestMethod]
        public void IsValidGameDir_RequiresExeAndFourFiles()
        {
            var game = PatchBuilderTests.CopyMiniGame();
            Assert.IsTrue(GameLocator.IsValidGameDir(game));
            File.Delete(Path.Combine(game, "ahe", "file.db"));
            Assert.IsFalse(GameLocator.IsValidGameDir(game));
            Assert.IsFalse(GameLocator.IsValidGameDir(null));
        }
    }
}
