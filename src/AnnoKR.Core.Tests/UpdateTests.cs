using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using AnnoKR.Core.Ui;
using AnnoKR.Core.Update;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    [TestClass]
    public class UpdateTests
    {
        static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);

        static string ManifestJson(int version = 3, int minDll = 1, string file = "anno1404-data.zip", string sha = null, long size = 10,
                                   string patcher = "") =>
            "{\"schema\": 1, \"games\": {\"anno1404\": {\"version\": " + version + ", \"min_dll\": " + minDll + ", \"file\": \"" + file
            + "\", \"sha256\": \"" + (sha ?? new string('A', 64)) + "\", \"size\": " + size + "}}" + patcher + "}";

        /// <summary>A release zip for 1404 (an annokr-db anno1404/data folder), entries below data/ like the release script makes them.</summary>
        static byte[] DataZip(string version = "3\n", string extraName = null, bool prefix = true, string ko = "새 번역")
        {
            var ms = new MemoryStream();
            using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                void Add(string name, byte[] data)
                {
                    using (var s = z.CreateEntry((prefix ? "data/" : "") + name).Open()) s.Write(data, 0, data.Length);
                }
                Add("version.txt", Encoding.ASCII.GetBytes(version));
                Add("loca/data/loca/eng/txt/x.txt.tsv", Utf8("123\t" + ko + "\n"));
                Add("he/texts_ko.json", Utf8("{\"5\": \"경고\"}"));
                Add("known_hashes.json", Utf8("{\"editions\": []}"));
                Add("fonts/GowunDodum-Regular.ttf", new byte[] { 9, 9 });
                Add("fonts/GowunDodum-OFL.txt", Utf8("OFL"));
                if (extraName != null) Add(extraName, new byte[] { 1 });
            }
            return ms.ToArray();
        }

        static PatcherPayload Embedded() => PatcherPayload.Load(PayloadTests.MakeZip());   // anno1404 v2

        static DataRelease ReleaseFor(byte[] zip, int version = 3, int minDll = 1) => new DataRelease
        {
            Version = version, MinDll = minDll, File = "anno1404-data.zip", Sha256 = DataUpdates.Sha256Hex(zip), Size = zip.Length,
        };

        static string TempDir()
        {
            var d = Path.Combine(Path.GetTempPath(), "annokr-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        // ---- manifest ----

        [TestMethod]
        public void Manifest_Parse_ReadsGamesAndLowersSha()
        {
            var m = DataManifest.Parse(Utf8(ManifestJson(patcher: ", \"patcher\": {\"version\": 4}")));
            var r = m.Games["anno1404"];
            Assert.AreEqual(3, r.Version);
            Assert.AreEqual(1, r.MinDll);
            Assert.AreEqual("anno1404-data.zip", r.File);
            Assert.AreEqual(new string('a', 64), r.Sha256);
            Assert.AreEqual(10, r.Size);
            Assert.AreEqual(4, m.Patcher.Version);
            Assert.IsNull(DataManifest.Parse(Utf8(ManifestJson())).Patcher);
        }

        [TestMethod]
        public void Manifest_Parse_RefusesUnknownSchemaAndBadEntries()
        {
            Assert.ThrowsException<InvalidDataException>(() => DataManifest.Parse(Utf8("{\"schema\": 2, \"games\": {}}")));
            Assert.ThrowsException<InvalidDataException>(() => DataManifest.Parse(Utf8("not json")));
            Assert.ThrowsException<InvalidDataException>(() => DataManifest.Parse(Utf8(ManifestJson(file: "../x.zip"))));
            Assert.ThrowsException<InvalidDataException>(() => DataManifest.Parse(Utf8(ManifestJson(file: "x.dll"))));
            Assert.ThrowsException<InvalidDataException>(() => DataManifest.Parse(Utf8(ManifestJson(sha: "12"))));
            Assert.ThrowsException<InvalidDataException>(() => DataManifest.Parse(Utf8(ManifestJson(size: 0))));
            Assert.ThrowsException<InvalidDataException>(() => DataManifest.Parse(Utf8(ManifestJson(version: 0))));
        }

        // ---- decisions ----

        [TestMethod]
        public void Offer_OnlyNewerData_AndMinDllAboveOursNeedsNewPatcher()
        {
            var m = DataManifest.Parse(Utf8(ManifestJson(version: 3, minDll: 1)));
            var o = DataUpdates.Offer(m, "anno1404", 2);
            Assert.IsNotNull(o);
            Assert.AreEqual(3, o.Version);
            Assert.IsFalse(o.NeedsNewPatcher);
            Assert.IsNull(DataUpdates.Offer(m, "anno1404", 3));
            Assert.IsNull(DataUpdates.Offer(m, "anno1404", 4));
            Assert.IsNull(DataUpdates.Offer(m, "anno1404", 0), "game not ready in this patcher");
            Assert.IsNull(DataUpdates.Offer(m, "anno2070", 1), "not in the release");
            Assert.IsNull(DataUpdates.Offer(null, "anno1404", 2));
            var later = DataManifest.Parse(Utf8(ManifestJson(version: 3, minDll: DllVersions.Of("anno1404") + 1)));
            Assert.IsTrue(DataUpdates.Offer(later, "anno1404", 2).NeedsNewPatcher);
        }

        [TestMethod]
        public void PatcherOutdated_OnlyForReleaseBuildsBehindTheManifest()
        {
            var m = DataManifest.Parse(Utf8(ManifestJson(patcher: ", \"patcher\": {\"version\": 3}")));
            Assert.IsTrue(DataUpdates.PatcherOutdated(m, 2));
            Assert.IsFalse(DataUpdates.PatcherOutdated(m, 3));
            Assert.IsFalse(DataUpdates.PatcherOutdated(m, 0), "development build");
            Assert.IsFalse(DataUpdates.PatcherOutdated(DataManifest.Parse(Utf8(ManifestJson())), 1));
        }

        // ---- zip and payload ----

        [TestMethod]
        public void ReadZip_StripsDataFolder_RefusesUnsafeEntries()
        {
            var f = DataStore.ReadZip(DataZip());
            Assert.IsTrue(f.ContainsKey("version.txt"));
            Assert.IsTrue(f.ContainsKey("loca/data/loca/eng/txt/x.txt.tsv"));
            Assert.IsTrue(DataStore.ReadZip(DataZip(prefix: false)).ContainsKey("he/texts_ko.json"));
            Assert.ThrowsException<InvalidDataException>(() => DataStore.ReadZip(DataZip(extraName: "../evil.txt")));
            Assert.ThrowsException<InvalidDataException>(() => DataStore.ReadZip(DataZip(extraName: "native/version.dll")));
            Assert.ThrowsException<InvalidDataException>(() => DataStore.ReadZip(DataZip(extraName: "x/run.EXE")));
            Assert.ThrowsException<InvalidDataException>(() => DataStore.ReadZip(new byte[] { 1, 2, 3 }));
        }

        [TestMethod]
        public void WithData_ReplacesDataKeepsEmbeddedDll()
        {
            var p = Embedded();
            var up = p.WithData("anno1404", DataStore.ReadZip(DataZip()));
            Assert.AreEqual(3, up.Anno1404.Version);
            Assert.AreEqual(3, up.DataVersion("anno1404"));
            Assert.AreEqual("새 번역", up.Anno1404.Loca["data/loca/eng/txt/x.txt"]["123"]);
            CollectionAssert.AreEqual(new byte[] { 9, 9 }, up.Anno1404.Font);
            CollectionAssert.AreEqual(new byte[] { 0x4D, 0x5A }, up.Anno1404.VersionDll, "the DLL is never downloaded");
            Assert.AreEqual(2, p.Anno1404.Version, "the original payload is not changed");
            Assert.ThrowsException<InvalidDataException>(() => p.WithData("anno1404", new Dictionary<string, byte[]>
                { { "version.txt", Utf8("3") }, { "a.dll", new byte[] { 1 } } }));
            Assert.ThrowsException<InvalidDataException>(() => p.WithData("anno2070", DataStore.ReadZip(DataZip())), "game not embedded");
        }

        [TestMethod]
        public void Accept_ChecksSizeShaAndVersion()
        {
            var zip = DataZip();
            var files = DataUpdates.Accept(zip, ReleaseFor(zip), Embedded(), "anno1404", out var up);
            Assert.AreEqual(3, up.Anno1404.Version);
            Assert.IsTrue(files.ContainsKey("version.txt"));
            var wrongSize = ReleaseFor(zip); wrongSize.Size++;
            Assert.ThrowsException<InvalidDataException>(() => DataUpdates.Accept(zip, wrongSize, Embedded(), "anno1404", out _));
            var wrongSha = ReleaseFor(zip); wrongSha.Sha256 = new string('0', 64);
            Assert.ThrowsException<InvalidDataException>(() => DataUpdates.Accept(zip, wrongSha, Embedded(), "anno1404", out _));
            Assert.ThrowsException<InvalidDataException>(() => DataUpdates.Accept(zip, ReleaseFor(zip, version: 4), Embedded(), "anno1404", out _));
        }

        // ---- saved data ----

        [TestMethod]
        public void Store_SaveLoadAndVersions_IgnoreUnfinishedFolders()
        {
            var root = TempDir();
            try
            {
                var store = new DataStore(root);
                var files = DataStore.ReadZip(DataZip());
                store.Save("anno1404", 3, 1, files);
                store.Save("anno1404", 3, 1, files);   // again: replaces
                Directory.CreateDirectory(Path.Combine(root, "anno1404", "v9"));   // no marker = cut off
                var vs = store.Versions("anno1404");
                Assert.AreEqual(1, vs.Count);
                Assert.AreEqual((3, 1), vs[0]);
                var back = store.Load("anno1404", 3);
                Assert.AreEqual(files.Count, back.Count);
                CollectionAssert.AreEqual(files["loca/data/loca/eng/txt/x.txt.tsv"], back["loca/data/loca/eng/txt/x.txt.tsv"]);
                Assert.AreEqual(0, store.Versions("anno2070").Count);
            }
            finally { Directory.Delete(root, true); }
        }

        [TestMethod]
        public void UseSaved_TakesNewestUsable()
        {
            var root = TempDir();
            try
            {
                var store = new DataStore(root);
                var p = Embedded();
                Assert.AreEqual(2, DataUpdates.UseSaved(p, store).Anno1404.Version, "nothing saved");
                store.Save("anno1404", 3, 1, DataStore.ReadZip(DataZip(ko: "셋")));
                store.Save("anno1404", 5, DllVersions.Of("anno1404") + 1, DataStore.ReadZip(DataZip("5")));   // needs a newer DLL
                store.Save("anno1404", 4, 1, DataStore.ReadZip(DataZip("7")));   // folder name and version.txt differ
                var used = DataUpdates.UseSaved(p, store);
                Assert.AreEqual(3, used.Anno1404.Version);
                Assert.AreEqual("셋", used.Anno1404.Loca["data/loca/eng/txt/x.txt"]["123"]);
                store.Save("anno1404", 2, 1, DataStore.ReadZip(DataZip("2", ko: "둘")));
                Assert.AreEqual("셋", DataUpdates.UseSaved(p, store).Anno1404.Loca["data/loca/eng/txt/x.txt"]["123"]);
            }
            finally { Directory.Delete(root, true); }
        }

        // ---- screen ----

        [TestMethod]
        public void WithOffer_ShowsDownloadForPatchableStatesOnly()
        {
            var offer = new DataOffer { GameId = "anno1404", Release = new DataRelease { Version = 3 } };
            var notInstalled = new GameView { Dot = Dot.NotInstalled, StateText = "설치 안 됨", Primary = GameAction.Install };
            var v = StatusPresenter.WithOffer(notInstalled, offer);
            Assert.AreEqual(GameAction.DownloadData, v.Primary);
            Assert.AreEqual(GameAction.Install, v.Secondary);
            Assert.AreEqual("번역 업데이트", v.PrimaryLabel);
            StringAssert.Contains(v.Hint, "v3");

            var installed = new GameView { Dot = Dot.Installed, StateText = "설치됨 (v2)", Primary = GameAction.Reinstall, Secondary = GameAction.Uninstall };
            v = StatusPresenter.WithOffer(installed, offer);
            Assert.AreEqual(GameAction.DownloadData, v.Primary);
            Assert.AreEqual(GameAction.Uninstall, v.Secondary);

            var problem = new GameView { Dot = Dot.Problem, StateText = "원본이 아님", Primary = GameAction.CleanLeftovers };
            Assert.AreSame(problem, StatusPresenter.WithOffer(problem, offer));
            Assert.AreSame(installed, StatusPresenter.WithOffer(installed, null));

            offer.NeedsNewPatcher = true;
            v = StatusPresenter.WithOffer(installed, offer);
            Assert.AreEqual(GameAction.Reinstall, v.Primary);
            StringAssert.Contains(v.HintSub, "새 패처");
        }
    
        // ---- home: patch data check ----

        [TestMethod]
        public void DataCheck_Result_LatestUpdateNeedPatcherOffline()
        {
            var modules = new List<Games.IGameModule>(Games.GameCatalog.All(Embedded()));   // 1404 v2 ready
            var r = DataCheck.Result(modules, false, null);
            Assert.AreEqual(DataCheckKind.Offline, r.Kind);
            StringAssert.Contains(r.Text, "1404 v2");
            Assert.AreEqual(DataCheckKind.Latest, DataCheck.Result(modules, true, null).Kind);   // no release yet
            Assert.AreEqual(DataCheckKind.Latest, DataCheck.Result(modules, true, DataManifest.Parse(Utf8(ManifestJson(version: 2)))).Kind);
            r = DataCheck.Result(modules, true, DataManifest.Parse(Utf8(ManifestJson(version: 3))));
            Assert.AreEqual(DataCheckKind.Update, r.Kind);
            StringAssert.Contains(r.Text, "1404 v3");
            Assert.AreEqual(DataCheckKind.NeedPatcher, DataCheck.Result(modules, true, DataManifest.Parse(Utf8(ManifestJson(version: 3, minDll: 9)))).Kind);
        }
    }
}
