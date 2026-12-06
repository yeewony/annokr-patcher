using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AnnoKR.Core.Games;
using AnnoKR.Core.Games.Anno1404;
using AnnoKR.Core.Locate;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    [TestClass]
    public class GameLocatorTests
    {
        const string Installs = GameLocator.UbisoftInstallsKey;

        /// <summary>Registry from dictionaries; files and folders fall back to the real (temp) disk.</summary>
        class FakeEnv : ILocatorEnv
        {
            public Dictionary<string, string> Values = new Dictionary<string, string>();
            public Dictionary<string, List<string>> Keys = new Dictionary<string, List<string>>();
            public Dictionary<string, string> Texts = new Dictionary<string, string>();
            public string LocalAppData { get; set; } = Fixtures.TempDir();

            public string RegGetString(string path, string name) => Values.TryGetValue(path + "|" + name, out var v) ? v : null;
            public IEnumerable<string> RegSubKeys(string path) => Keys.TryGetValue(path, out var k) ? k : new List<string>();
            public string ReadText(string path) => Texts.TryGetValue(path, out var t) ? t : File.Exists(path) ? File.ReadAllText(path) : null;
            public bool FileExists(string path) => Texts.ContainsKey(path) || File.Exists(path);
            public IEnumerable<string> SubDirs(string dir) => Directory.Exists(dir) ? Directory.GetDirectories(dir) : new string[0];

            public void Ubisoft(string id, string installDir)
            {
                Keys[Installs] = Keys.TryGetValue(Installs, out var l) ? l : new List<string>();
                Keys[Installs].Add(id);
                Values[Installs + "\\" + id + "|InstallDir"] = installDir;
            }

            public void Steam(string root) => Values[GameLocator.SteamKey + "|InstallPath"] = root;

            public void Uninstall(string sub, string display, string location)
            {
                var u = GameLocator.UninstallKeys[0];
                Keys[u] = Keys.TryGetValue(u, out var l) ? l : new List<string>();
                Keys[u].Add(sub);
                Values[u + "\\" + sub + "|DisplayName"] = display;
                Values[u + "\\" + sub + "|InstallLocation"] = location;
            }
        }

        class FakeModule : IGameModule
        {
            public Func<string, string> Unsupported = d => null;
            public string Id { get; set; }
            public string RequiredExe { get; set; }
            public int? SteamAppId { get; set; }
            public int? UbisoftInstallId { get; set; }
            public bool IsValidGameDir(string dir) => !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, RequiredExe));
            public string UnsupportedEdition(string dir) => Unsupported(dir);
            public string[] OtherEditionExes => new string[0];

            public string Title => throw new NotImplementedException();
            public string EditionLabel => throw new NotImplementedException();
            public bool Ready => throw new NotImplementedException();
            public string[] ProcessNames => throw new NotImplementedException();
            public string[] TargetFiles => throw new NotImplementedException();
            public string GameVersion(string dir) => throw new NotImplementedException();
            public int DataVersion => throw new NotImplementedException();
            public IReadOnlyList<AddedFile> AddedFiles => throw new NotImplementedException();
            public AddedFile ProxyDll => throw new NotImplementedException();
            public bool IsOurProxyDll(string path) => throw new NotImplementedException();
            public IEnumerable<string> Byproducts(string root) => throw new NotImplementedException();
            public IReadOnlyList<KnownEdition> KnownEditions => throw new NotImplementedException();
            public BuildStats Build(string inputRoot, string gameRoot, string outputRoot, IProgress<string> progress) => throw new NotImplementedException();
            public void Verify(string outputRoot) => throw new NotImplementedException();
            public List<string> FindTraces(string root, ICollection<string> only = null) => throw new NotImplementedException();
            public IReadOnlyDictionary<string, string> OriginalCopies(string root) => new Dictionary<string, string>();
        }

        static FakeModule M2070() => new FakeModule { Id = "anno2070", RequiredExe = "Anno5.exe", SteamAppId = 48240 };
        static FakeModule M2205() => new FakeModule { Id = "anno2205", RequiredExe = @"Bin\Win64\Anno2205.exe", SteamAppId = 375910, UbisoftInstallId = 1253 };

        static string Game(string exeRel, string parent = null, string name = null)
        {
            var root = Path.Combine(parent ?? Fixtures.TempDir(), name ?? "game");
            var exe = Path.Combine(root, exeRel);
            Directory.CreateDirectory(Path.GetDirectoryName(exe));
            File.WriteAllBytes(exe, new byte[] { 1 });
            return root;
        }

        static List<Candidate> Find(IGameModule m, ILocatorEnv env) => GameLocator.Find(m, env).ToList();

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
            var m = new Anno1404Module(PatchBuilderTests.MiniPayload());
            var game = PatchBuilderTests.CopyMiniGame();
            var steamLib = Path.Combine(Path.GetDirectoryName(game), "lib");
            var steamGame = Path.Combine(steamLib, "steamapps", "common", "Anno 1404 - History Edition");
            Directory.CreateDirectory(steamGame);   // exists but has no game files -> excluded
            var env = new FakeEnv();
            env.Ubisoft("16232", game.Replace('\\', '/') + "/");
            env.Uninstall("Uplay Install 16232", "Anno 1404 - History Edition", game);
            env.Uninstall("Other", "Something", @"C:\Nope");
            env.Steam(@"C:\NoSteam");
            env.Texts[@"C:\NoSteam\steamapps\libraryfolders.vdf"] = "\"libraryfolders\" { \"0\" { \"path\" \"" + steamLib.Replace("\\", "\\\\") + "\" } }";
            var c = Find(m, env);
            CollectionAssert.AreEqual(new[] { game }, c.Select(x => x.Dir).ToList());
            Assert.AreEqual("Ubisoft Connect", c[0].Source);
        }

        [TestMethod]
        public void Find_UbisoftUnknownId_FoundByScanningAllInstalls()
        {
            var game = Game("Anno5.exe");
            var env = new FakeEnv();
            env.Ubisoft("99999", game + "/");
            var c = Find(M2070(), env);
            Assert.AreEqual(1, c.Count);
            Assert.AreEqual(game, c[0].Dir);
            Assert.AreEqual("Ubisoft Connect", c[0].Source);
        }

        [TestMethod]
        public void Find_SteamAppManifest_UsesInstallDir()
        {
            var steam = Fixtures.TempDir();
            var game = Game(@"Bin\Win64\Anno2205.exe", Path.Combine(steam, "steamapps", "common"), "Anno 2205 X");
            File.WriteAllText(Path.Combine(steam, "steamapps", "appmanifest_375910.acf"),
                "\"AppState\"\n{\n\t\"appid\"\t\t\"375910\"\n\t\"installdir\"\t\t\"Anno 2205 X\"\n}");
            var env = new FakeEnv();
            env.Steam(steam);
            var c = Find(M2205(), env);
            Assert.AreEqual(1, c.Count);   // found by manifest, then deduped against the common\* scan
            Assert.AreEqual(game, c[0].Dir);
            Assert.AreEqual("Steam", c[0].Source);
        }

        [TestMethod]
        public void Find_SteamManifestInstallDirNotNamedAnno_Found()
        {
            var steam = Fixtures.TempDir();
            var game = Game("Anno5.exe", Path.Combine(steam, "steamapps", "common"), "Renamed");
            File.WriteAllText(Path.Combine(steam, "steamapps", "appmanifest_48240.acf"), "\"installdir\"\t\t\"Renamed\"");
            var env = new FakeEnv();
            env.Steam(steam);
            Assert.AreEqual(game, Find(M2070(), env).Single().Dir);
        }

        [TestMethod]
        public void Find_SteamCommonAnnoFolder_WithoutManifest()
        {
            var steam = Fixtures.TempDir();
            var game = Game("Anno5.exe", Path.Combine(steam, "steamapps", "common"), "Anno 2070");
            Game("Anno5.exe", Path.Combine(steam, "steamapps", "common"), "Other Game");   // not Anno-named -> ignored
            var env = new FakeEnv();
            env.Steam(steam);
            var c = Find(M2070(), env);
            Assert.AreEqual(1, c.Count);
            Assert.AreEqual(game, c[0].Dir);
        }

        [TestMethod]
        public void Find_UninstallDisplayNameContainsAnno()
        {
            var game = Game("Anno5.exe");
            var env = new FakeEnv();
            env.Uninstall("Steam App 48240", "Anno 2070", game);
            env.Uninstall("X", "Unrelated", Game("Anno5.exe"));
            var c = Find(M2070(), env);
            Assert.AreEqual(1, c.Count);
            Assert.AreEqual("프로그램 목록", c[0].Source);
        }

        [TestMethod]
        public void Find_UbisoftSettingsYamlGamesPath()
        {
            var games = Fixtures.TempDir();
            var game = Game("Anno5.exe", games, "Anno 2070");
            var env = new FakeEnv();
            env.Texts[Path.Combine(env.LocalAppData, "Ubisoft Game Launcher", "settings.yaml")] =
                "version: 2\r\nmisc:\r\n  game_installation_path: " + games.Replace('\\', '/') + "/\r\n  other: 1\r\n";
            var c = Find(M2070(), env);
            Assert.AreEqual(1, c.Count);
            Assert.AreEqual(game, c[0].Dir);
            Assert.AreEqual("Ubisoft Connect", c[0].Source);
        }

        [TestMethod]
        public void Find_UbisoftLauncherInstallDirGamesFolder()
        {
            var launcher = Fixtures.TempDir();
            var game = Game("Anno5.exe", Path.Combine(launcher, "games"), "Anno 2070");
            var env = new FakeEnv();
            env.Values[GameLocator.UbisoftLauncherKey + "|InstallDir"] = launcher + "\\";
            Assert.AreEqual(game, Find(M2070(), env).Single().Dir);
        }

        [TestMethod]
        public void Candidates_SteamAndUbisoft_BothListed()
        {
            var steam = Fixtures.TempDir();
            var steamGame = Game(@"Bin\Win64\Anno2205.exe", Path.Combine(steam, "steamapps", "common"), "Anno 2205");
            var ubiGame = Game(@"Bin\Win64\Anno2205.exe");
            var env = new FakeEnv();
            env.Ubisoft("1253", ubiGame);
            env.Steam(steam);
            var c = Find(M2205(), env);
            CollectionAssert.AreEqual(new[] { ubiGame, steamGame }, c.Select(x => x.Dir).ToList());
            CollectionAssert.AreEqual(new[] { "Ubisoft Connect", "Steam" }, c.Select(x => x.Source).ToList());
        }

        [TestMethod]
        public void Candidates_SameDirDifferentSpelling_Deduped()
        {
            var game = Game(@"Bin\Win64\Anno2205.exe");
            var env = new FakeEnv();
            env.Ubisoft("1253", game.Replace('\\', '/') + "/");
            env.Uninstall("U", "Anno 2205", game.ToUpperInvariant());
            var c = Find(M2205(), env);
            Assert.AreEqual(1, c.Count);
            Assert.AreEqual("Ubisoft Connect", c[0].Source);
        }

        [TestMethod]
        public void Find_PendingModule2205_ViaUbisoftInstalls()
        {
            var game = Game(@"Bin\Win64\Anno2205.exe");
            var env = new FakeEnv();
            env.Ubisoft("1253", game + "/");
            var m = GameCatalog.All(new PatcherPayload())[2];
            var c = Find(m, env);
            Assert.AreEqual(1, c.Count);
            Assert.AreEqual(game, c[0].Dir);
            Assert.AreEqual("Ubisoft Connect", c[0].Source);
        }

        [TestMethod]
        public void Find_InvalidDirs_Excluded()
        {
            var empty = Path.Combine(Fixtures.TempDir(), "empty");
            Directory.CreateDirectory(empty);
            var env = new FakeEnv();
            env.Ubisoft("99999", empty);
            env.Ubisoft("98", Path.Combine(empty, "missing"));
            Assert.AreEqual(0, Find(M2070(), env).Count);
        }

        [TestMethod]
        public void Find_UnsupportedEdition_KeptWithReason()
        {
            var game = Game("Anno5.exe");
            var other = Fixtures.TempDir();   // no exe at all, and no notice -> excluded
            var marked = Path.Combine(Fixtures.TempDir(), "orig");
            Directory.CreateDirectory(marked);
            var m = M2070();
            m.Unsupported = d => d == marked ? "지원하지 않는 판입니다." : null;
            var env = new FakeEnv();
            env.Ubisoft("1", game);
            env.Ubisoft("2", other);
            env.Ubisoft("3", marked);
            var c = Find(m, env);
            Assert.AreEqual(2, c.Count);
            Assert.IsNull(c[0].Unsupported);
            Assert.AreEqual(marked, c[1].Dir);
            Assert.AreEqual("지원하지 않는 판입니다.", c[1].Unsupported);
        }

        [TestMethod]
        public void Find_MalformedAcfAndLauncherValues_DropOnlyThemselves()
        {
            var steam = Fixtures.TempDir();
            var good = Game("Anno5.exe", Path.Combine(steam, "steamapps", "common"), "Anno 2070");
            File.WriteAllText(Path.Combine(steam, "steamapps", "appmanifest_48240.acf"), "\"installdir\"\t\t\"a|b\"");
            var env = new FakeEnv();
            env.Steam(steam);
            env.Values[GameLocator.UbisoftLauncherKey + "|InstallDir"] = "C:\\<bad>\\";
            env.Ubisoft("1", "C:\\a|b");
            Assert.AreEqual(good, Find(M2070(), env).Single().Dir);
        }

        [TestMethod]
        public void Find_ThrowingModuleChecks_DoNotAbort()
        {
            var game = Game("Anno5.exe");
            var other = Fixtures.TempDir();
            var m = M2070();
            m.Unsupported = d => { throw new InvalidOperationException(); };
            var env = new FakeEnv();
            env.Ubisoft("1", other);
            env.Ubisoft("2", game);
            Assert.AreEqual(game, Find(m, env).Single().Dir);
        }

        [TestMethod]
        public void Module1404_UnsupportedEdition_OriginalOnly()
        {
            var m = new Anno1404Module(PatchBuilderTests.MiniPayload());
            var orig = Fixtures.TempDir();
            File.WriteAllBytes(Path.Combine(orig, "Anno4.exe"), new byte[0]);
            var env = new FakeEnv();
            env.Ubisoft("16232", orig);
            var c = Find(m, env);
            Assert.AreEqual(1, c.Count);
            Assert.AreEqual("History Edition만 지원합니다.", c[0].Unsupported);
            var he = PatchBuilderTests.CopyMiniGame();
            File.WriteAllBytes(Path.Combine(he, "Anno4.exe"), new byte[0]);
            Assert.IsNull(m.UnsupportedEdition(he));
            Assert.IsNull(m.UnsupportedEdition(Fixtures.TempDir()));
        }

        [TestMethod]
        public void ResolvePicked_BinWin64_ReturnsRoot()
        {
            var root = Game(@"Bin\Win64\Anno2205.exe");
            var env = new FakeEnv();
            Assert.AreEqual(root, GameLocator.ResolvePicked(M2205(), Path.Combine(root, "Bin", "Win64"), env));
            Assert.AreEqual(root, GameLocator.ResolvePicked(M2205(), Path.Combine(root, "Bin"), env));
            Assert.AreEqual(root, GameLocator.ResolvePicked(M2205(), root + "\\", env));
        }

        [TestMethod]
        public void ResolvePicked_ParentOfGame_ReturnsChild()
        {
            var parent = Fixtures.TempDir();
            var game = Game("Anno5.exe", parent, "Anno 2070");
            Assert.AreEqual(game, GameLocator.ResolvePicked(M2070(), parent, new FakeEnv()));
        }

        [TestMethod]
        public void ResolvePicked_Unrelated_ReturnsNull()
        {
            var env = new FakeEnv();
            Assert.IsNull(GameLocator.ResolvePicked(M2070(), Fixtures.TempDir(), env));
            Assert.IsNull(GameLocator.ResolvePicked(M2070(), null, env));
        }

        [TestMethod]
        public void Settings_RememberedDirFirst()
        {
            var steam = Fixtures.TempDir();
            var steamGame = Game("Anno5.exe", Path.Combine(steam, "steamapps", "common"), "Anno 2070");
            var picked = Game("Anno5.exe");
            var env = new FakeEnv();
            env.Steam(steam);
            var s = new PatcherSettings();
            s.PickedDirs["anno2070"] = picked;
            s.Save(env.LocalAppData);
            Assert.IsFalse(File.Exists(PatcherSettings.PathIn(env.LocalAppData) + ".tmp"));
            var c = Find(M2070(), env);
            CollectionAssert.AreEqual(new[] { picked, steamGame }, c.Select(x => x.Dir).ToList());
            Assert.AreEqual("직접 선택", c[0].Source);
            Assert.AreEqual(picked, PatcherSettings.Load(env).PickedDirs["anno2070"]);
        }

        [TestMethod]
        public void Settings_CorruptOrMissingDir_Ignored()
        {
            var game = Game("Anno5.exe");
            var env = new FakeEnv();
            env.Ubisoft("1", game);
            Directory.CreateDirectory(Path.GetDirectoryName(PatcherSettings.PathIn(env.LocalAppData)));
            File.WriteAllText(PatcherSettings.PathIn(env.LocalAppData), "{ not json ]]");
            Assert.AreEqual(0, PatcherSettings.Load(env).PickedDirs.Count);
            Assert.AreEqual(game, Find(M2070(), env).Single().Dir);

            File.WriteAllText(PatcherSettings.PathIn(env.LocalAppData), "{\"pickedDirs\":{\"anno2070\":\"Z:\\\\gone\"}}");
            Assert.AreEqual(game, Find(M2070(), env).Single().Dir);

            File.Delete(PatcherSettings.PathIn(env.LocalAppData));
            Assert.AreEqual(0, PatcherSettings.Load(env).PickedDirs.Count);
        }

        [TestMethod]
        public void AcfInstallDir_Parses()
        {
            Assert.AreEqual("Anno 2070", GameLocator.AcfInstallDir("\"AppState\"\n{\n\t\"appid\"\t\t\"48240\"\n\t\"installdir\"\t\t\"Anno 2070\"\n}"));
            Assert.IsNull(GameLocator.AcfInstallDir("\"AppState\" { }"));
            Assert.IsNull(GameLocator.AcfInstallDir(null));
        }

        [TestMethod]
        public void Module1404_IsValidGameDir_RequiresExeAndFourFiles()
        {
            var m = new Anno1404Module(PatchBuilderTests.MiniPayload());
            var game = PatchBuilderTests.CopyMiniGame();
            Assert.IsTrue(m.IsValidGameDir(game));
            File.Delete(Path.Combine(game, "ahe", "file.db"));
            Assert.IsFalse(m.IsValidGameDir(game));
            Assert.IsFalse(m.IsValidGameDir(null));
        }
    }
}
