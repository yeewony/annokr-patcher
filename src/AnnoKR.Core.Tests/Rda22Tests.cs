using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AnnoKR.Core.Games.Anno1404;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    [TestClass]
    public class Rda22Tests
    {
        const string LongName = "data/ui/studio/fonts/metapro.ttf_0dd102dc-1e07-42b2-83b2-d459104399db.json";

        static byte[] Rec(string name, long o, long c, long s)
        {
            var n = Encoding.Unicode.GetBytes(name);
            var ms = new MemoryStream();
            ms.WriteByte(0); ms.WriteByte(0x80);
            var l = FileDb.Leb128(n.Length); ms.Write(l, 0, l.Length);
            ms.Write(n, 0, n.Length);
            foreach (var (tag, v) in new[] { (2, o), (3, c), (4, s) })
            {
                ms.WriteByte((byte)tag); ms.WriteByte(0x80); ms.WriteByte(8);
                ms.Write(System.BitConverter.GetBytes(v), 0, 8);
            }
            return ms.ToArray();
        }

        static byte[] Cat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();

        [TestMethod]
        public void Leb128_148_Is_94_01()
        {
            CollectionAssert.AreEqual(new byte[] { 0x94, 0x01 }, FileDb.Leb128(148));
            CollectionAssert.AreEqual(new byte[] { 0x7F }, FileDb.Leb128(127));
        }

        [TestMethod]
        public void ReadEntries_Fixture()
        {
            var exp = Fixtures.Files("v22");
            var es = Rda22.ReadEntries(Fixtures.Path22);
            CollectionAssert.AreEqual(exp.Keys.ToList(), es.Select(e => e.Name).ToList());
            foreach (var e in es)
                CollectionAssert.AreEqual(exp[e.Name], Rda22.ReadFile(Fixtures.Path22, e));
        }

        [TestMethod]
        public void RoundTrip_ReplaceText()
        {
            var dst = Path.Combine(Fixtures.TempDir(), "out.rda");
            var ko = Encoding.UTF8.GetBytes("<root>한국어</root>");
            Rda22.WritePatched(Fixtures.Path22, dst, new Dictionary<string, byte[]> { { "data/texts.xml", ko } });
            var es = Rda22.ReadEntries(dst).ToDictionary(e => e.Name);
            Assert.AreEqual(3, es.Count);
            CollectionAssert.AreEqual(ko, Rda22.ReadFile(dst, es["data/texts.xml"]));
            CollectionAssert.AreEqual(Fixtures.Files("v22")["x.png"], Rda22.ReadFile(dst, es["x.png"]));
            Assert.AreEqual(7L, es["x.png"].Timestamp);
        }

        [TestMethod]
        public void FileDb_Patch_ExactNameOnly()
        {
            var db = Cat(Rec("x/data/texts.xml", 1, 2, 3), Rec("data/texts.xml", 10, 20, 20), new byte[] { 0 });
            var outp = FileDb.Patch(db, new[] { new RdaEntry { Name = "data/texts.xml", Offset = 99, CSize = 5, Size = 6 } });
            CollectionAssert.AreEqual(Cat(Rec("x/data/texts.xml", 1, 2, 3), Rec("data/texts.xml", 99, 5, 6), new byte[] { 0 }), outp);
        }

        [TestMethod]
        public void FileDb_Patch_LongName()
        {
            var db = Cat(Rec(LongName, 1, 2, 3), new byte[] { 0 });
            var outp = FileDb.Patch(db, new[] { new RdaEntry { Name = LongName, Offset = 77, CSize = 2, Size = 3 } });
            CollectionAssert.AreEqual(Cat(Rec(LongName, 77, 2, 3), new byte[] { 0 }), outp);
        }

        [TestMethod]
        public void FileDb_Patch_MissingName_Throws()
        {
            var db = Cat(Rec("a", 1, 2, 3), new byte[] { 0 });
            Assert.ThrowsException<KeyNotFoundException>(() =>
                FileDb.Patch(db, new[] { new RdaEntry { Name = "b", Offset = 1, CSize = 1, Size = 1 } }));
        }

        [TestMethod]
        public void FileDb_IsConsistent_DetectsStaleOffset()
        {
            var es = Rda22.ReadEntries(Fixtures.Path22);
            var db = File.ReadAllBytes(Fixtures.Db22);
            Assert.IsTrue(FileDb.IsConsistent(db, es, out _));
            var dst = Path.Combine(Fixtures.TempDir(), "out.rda");
            Rda22.WritePatched(Fixtures.Path22, dst, new Dictionary<string, byte[]> { { "x.png", new byte[] { 1, 2, 3 } } });
            var es2 = Rda22.ReadEntries(dst);
            Assert.IsFalse(FileDb.IsConsistent(db, es2, out var bad));
            Assert.AreEqual("x.png", bad);
            Assert.IsTrue(FileDb.IsConsistent(FileDb.Patch(db, es2.Where(e => e.Name == "x.png")), es2, out _));
        }
    }
}
