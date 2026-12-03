using System.IO;
using System.IO.Compression;
using System.Text;
using AnnoKR.Core.Games.Anno1404;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    [TestClass]
    public class PayloadTests
    {
        internal static MemoryStream MakeZip(string tsvName = "data/loca/eng/txt/x.txt", string tsv = "123\t가\\n나\n")
        {
            var ms = new MemoryStream();
            using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                void Add(string name, byte[] data)
                {
                    using (var s = z.CreateEntry(name).Open()) s.Write(data, 0, data.Length);
                }
                Add("data/loca/" + tsvName + ".tsv", Encoding.UTF8.GetBytes(tsv));
                Add("data/he/texts_ko.json", Encoding.UTF8.GetBytes("{\"5\": \"경고\"}"));
                Add("data/known_hashes.json", Encoding.UTF8.GetBytes(
                    "{\"editions\": [{\"name\": \"Ubisoft Connect 4.0.4253\", \"files\": {\"maindata/eng0.rda\": \"aa\"}}]}"));
                Add("fonts/GowunDodum-Regular.ttf", new byte[] { 1, 2, 3 });
                Add("fonts/GowunDodum-OFL.txt", Encoding.ASCII.GetBytes("OFL"));
                Add("native/version.dll", new byte[] { 0x4D, 0x5A });
                Add("assets/anno1404_logo.png", new byte[] { 0x89, 0x50 });
            }
            ms.Position = 0;
            return ms;
        }

        [TestMethod]
        public void Load_SmallZip()
        {
            var p = Payload1404.Load(MakeZip(), 3);
            Assert.AreEqual(3, p.Version);
            Assert.AreEqual("가\n나", p.Loca["data/loca/eng/txt/x.txt"]["123"]);
            Assert.AreEqual("경고", p.HeTexts["5"]);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, p.Font);
            CollectionAssert.AreEqual(Encoding.ASCII.GetBytes("OFL"), p.FontLicense);
            CollectionAssert.AreEqual(new byte[] { 0x4D, 0x5A }, p.VersionDll);
            CollectionAssert.AreEqual(new byte[] { 0x89, 0x50 }, p.Logo);
            Assert.AreEqual(1, p.KnownEditions.Count);
            Assert.AreEqual("Ubisoft Connect 4.0.4253", p.KnownEditions[0].Name);
            Assert.AreEqual("aa", p.KnownEditions[0].Files["maindata/eng0.rda"]);
        }

        [TestMethod]
        public void Load_MissingFont_Throws()
        {
            var ms = new MemoryStream();
            using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true)) z.CreateEntry("data/he/texts_ko.json");
            ms.Position = 0;
            Assert.ThrowsException<InvalidDataException>(() => Payload1404.Load(ms, 1));
        }
    }
}
