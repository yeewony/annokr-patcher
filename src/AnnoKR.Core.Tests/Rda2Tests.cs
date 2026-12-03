using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    [TestClass]
    public class Rda2Tests
    {
        [TestMethod]
        public void Crypt_IsSymmetric()
        {
            var orig = Enumerable.Range(1, 17).Select(i => (byte)(i * 13)).ToArray();
            var buf = (byte[])orig.Clone();
            RdaCrypt.Apply(buf);
            CollectionAssert.AreNotEqual(orig, buf);
            RdaCrypt.Apply(buf);
            CollectionAssert.AreEqual(orig, buf);
        }

        [TestMethod]
        public void Crypt_KnownVector()
        {
            var buf = new byte[8];
            RdaCrypt.Apply(buf);
            CollectionAssert.AreEqual(Fixtures.Hex(Fixtures.Value("crypt_zero8")), buf);
        }

        [TestMethod]
        public void Zlib_RoundTrip_AndPythonCompat()
        {
            var text = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("hello", 50)));
            CollectionAssert.AreEqual(text, Zlib.Decompress(Fixtures.Hex(Fixtures.Value("zlib_hello50"))));
            var c = Zlib.Compress(text);
            Assert.AreEqual(0x78, c[0]);
            CollectionAssert.AreEqual(text, Zlib.Decompress(c));
        }

        [TestMethod]
        public void Zlib_BadChecksum_Throws()
        {
            var c = Zlib.Compress(Encoding.ASCII.GetBytes("abcdef"));
            c[c.Length - 1] ^= 1;
            Assert.ThrowsException<InvalidDataException>(() => Zlib.Decompress(c));
        }

        [TestMethod]
        public void ReadEntries_Fixture()
        {
            var exp = Fixtures.Files("v20");
            var es = Rda2.ReadEntries(Fixtures.Path20);
            CollectionAssert.AreEqual(exp.Keys.ToList(), es.Select(e => e.Name).ToList());
            foreach (var e in es)
                CollectionAssert.AreEqual(exp[e.Name], Rda2.ReadFile(Fixtures.Path20, e));
        }

        [TestMethod]
        public void WritePatched_ReplaceAndAdd()
        {
            var dst = Path.Combine(Fixtures.TempDir(), "out.rda");
            var newA = Encoding.Unicode.GetBytes("﻿1=하나\r\n");
            var font = new byte[] { 0, 1, 0, 0, 9 };
            Rda2.WritePatched(Fixtures.Path20, dst,
                new Dictionary<string, byte[]> { { "data/a.txt", newA } },
                new Dictionary<string, byte[]> { { "data/new.ttf", font } });
            var es = Rda2.ReadEntries(dst).ToDictionary(e => e.Name);
            Assert.AreEqual(3, es.Count);
            CollectionAssert.AreEqual(newA, Rda2.ReadFile(dst, es["data/a.txt"]));
            CollectionAssert.AreEqual(font, Rda2.ReadFile(dst, es["data/new.ttf"]));
            CollectionAssert.AreEqual(Fixtures.Files("v20")["data/b.bin"], Rda2.ReadFile(dst, es["data/b.bin"]));
            Assert.AreEqual(1234L, es["data/new.ttf"].Timestamp);
        }

        [TestMethod]
        public void WritePatched_MissingReplacement_Throws()
        {
            var dst = Path.Combine(Fixtures.TempDir(), "out.rda");
            Assert.ThrowsException<KeyNotFoundException>(() => Rda2.WritePatched(Fixtures.Path20, dst,
                new Dictionary<string, byte[]> { { "nope", new byte[0] } }, null));
        }

        [TestMethod]
        public void WritePatched_DuplicateAddition_Throws()
        {
            var dst = Path.Combine(Fixtures.TempDir(), "out.rda");
            Assert.ThrowsException<ArgumentException>(() => Rda2.WritePatched(Fixtures.Path20, dst, null,
                new Dictionary<string, byte[]> { { "data/b.bin", new byte[1] } }));
        }
    }
}
