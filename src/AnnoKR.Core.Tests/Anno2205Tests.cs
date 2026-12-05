using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AnnoKR.Core.Games.Anno2205;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    /// <summary>Anno 2205 pieces (font table, PNG, texts, file.db, RDA seed and memory-resident blocks, font pack).
    /// The whole build is compared with the Python reference by games/2205/tools/compare_patcher.py.</summary>
    [TestClass]
    public class Anno2205Tests
    {
        static Ffd SampleFfd() => new Ffd
        {
            Head = new byte[] { 9, 1, 0, 1 },
            Hash = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray(),
            Mid = new byte[] { 0xfd, 0x0f, 0x84, 0x12 },
            Name = Encoding.ASCII.GetBytes("Roboto"),
            Metrics = new ushort[] { 100, 200, 300 },
            Texture = Encoding.ASCII.GetBytes("roboto_default_1.png"),
            Tail = new byte[] { 0xAB, 0xCD },
            Glyphs =
            {
                new FfdGlyph { Code = 66, Page = 0, Uv = new[] { 0.5f, 0.25f, 0.75f, 0.5f }, Box = new short[] { -8, 16, 80, 120 }, Advance = 5000 },
                new FfdGlyph { Code = 65, Page = 0, Uv = new[] { 0f, 0f, 0.25f, 0.25f }, Box = new short[] { 1, 2, 3, 4 }, Advance = 4000, A2 = 17, E8 = 8 },
            },
        };

        [TestMethod]
        public void Ffd_WriteRead_RoundTrip_SortsByCode()
        {
            var bytes = SampleFfd().Write();
            var f = Ffd.Read(bytes);
            CollectionAssert.AreEqual(new[] { 65, 66 }, f.Glyphs.Select(g => g.Code).ToList());
            CollectionAssert.AreEqual(new[] { 0.5f, 0.25f, 0.75f, 0.5f }, f.Glyphs[1].Uv);
            CollectionAssert.AreEqual(new short[] { -8, 16, 80, 120 }, f.Glyphs[1].Box);
            Assert.AreEqual(5000, f.Glyphs[1].Advance);
            CollectionAssert.AreEqual(bytes, f.Write());
        }

        [TestMethod]
        public void Ffd_Read_RejectsTruncated()
        {
            var bytes = SampleFfd().Write();
            Assert.ThrowsException<InvalidDataException>(() => Ffd.Read(bytes.Take(bytes.Length - 1).ToArray()));
        }

        // 5 x 4 grey PNG whose rows use filters 1 (sub), 2 (up), 3 (average), 4 (Paeth), made with Python zlib.
        const string FilteredGreyPng = "iVBORw0KGgoAAAANSUhEUgAAAAUAAAAECAAAAABjWKqcAAAAHklEQVR4nGNkUAUCpuiM0qZ+5s6QqIfpLNE+pT4+AEmXBxsC4eImAAAAAElFTkSuQmCC";
        static readonly byte[] FilteredGreyPixels = { 0, 37, 74, 111, 148, 91, 141, 191, 241, 35, 182, 245, 52, 115, 178, 17, 93, 169, 245, 65 };

        [TestMethod]
        public void Png_Read_AllFilters()
        {
            var im = Png.Read(Convert.FromBase64String(FilteredGreyPng));
            Assert.AreEqual(5, im.Width);
            Assert.AreEqual(4, im.Height);
            Assert.AreEqual(1, im.Channels);
            CollectionAssert.AreEqual(FilteredGreyPixels, im.Pixels);
        }

        [TestMethod]
        public void Png_WriteRgba_ReadBack()
        {
            var px = Enumerable.Range(0, 3 * 2 * 4).Select(i => (byte)(i * 11)).ToArray();
            var im = Png.Read(Png.WriteRgba(3, 2, px));
            Assert.AreEqual(4, im.Channels);
            CollectionAssert.AreEqual(px, im.Pixels);
        }

        [TestMethod]
        public void ApplyTexts_ReplacesListedGuids_KeepsBomLineEndsAndQuotes()
        {
            var src = "\ufeff<TextExport>\r\n  <Text>\r\n    <GUID>10</GUID>\r\n    <Text>Old \"ten\"</Text>\r\n  </Text>\r\n"
                    + "  <Text>\r\n    <GUID>11</GUID>\r\n    <Text>Eleven</Text>\r\n  </Text>\r\n</TextExport>";
            var outBytes = Patch2205.ApplyTexts(Encoding.UTF8.GetBytes(src), new Dictionary<string, string> { { "10", "열 \"따옴표\" & <태그>" } }, out int n);
            Assert.AreEqual(1, n);
            var s = Encoding.UTF8.GetString(outBytes);
            Assert.IsTrue(s.StartsWith("\ufeff<TextExport>\r\n"));
            StringAssert.Contains(s, "<Text>열 \"따옴표\" &amp; &lt;태그&gt;</Text>");
            StringAssert.Contains(s, "<Text>Eleven</Text>");
        }

        [TestMethod]
        public void ApplyTexts_MissingGuid_Throws()
        {
            var src = Encoding.UTF8.GetBytes("<GUID>1</GUID><Text>a</Text>");
            Assert.ThrowsException<InvalidDataException>(() => Patch2205.ApplyTexts(src, new Dictionary<string, string> { { "2", "b" } }, out _));
        }

        static byte[] DbRecord(string name, int archive, long o, long c, long s)
        {
            var n = Encoding.Unicode.GetBytes(name);
            var ms = new MemoryStream();
            ms.WriteByte(0x80);
            var l = Games.Anno1404.FileDb.Leb128(n.Length); ms.Write(l, 0, l.Length);
            ms.Write(n, 0, n.Length);
            ms.Write(new byte[] { 2, 0x80, 4 }, 0, 3); ms.Write(BitConverter.GetBytes(archive), 0, 4);
            foreach (var (tag, v) in new[] { (3, o), (4, c), (5, s) })
            {
                ms.WriteByte((byte)tag); ms.WriteByte(0x80); ms.WriteByte(8);
                ms.Write(BitConverter.GetBytes(v), 0, 8);
            }
            return ms.ToArray();
        }

        [TestMethod]
        public void PatchFileDb_UpdatesFieldsAndArchive_LengthUnchanged()
        {
            var db = new byte[] { 1, 2, 3 }.Concat(DbRecord("data/ui/a.ffd", 17, 1, 2, 3)).Concat(DbRecord("data/b.xml", 18, 4, 5, 6)).ToArray();
            int len = db.Length;
            Patch2205.PatchFileDb(db, new[] { new RdaEntry { Name = "data/ui/a.ffd", Offset = 100, CSize = 200, Size = 300 } }, 18);
            Assert.AreEqual(len, db.Length);
            Assert.AreEqual((18, 100L, 200L, 300L), Patch2205.ReadFileDb(db, "data/ui/a.ffd"));
            Assert.AreEqual((18, 4L, 5L, 6L), Patch2205.ReadFileDb(db, "data/b.xml"));
            Patch2205.PatchFileDb(db, new[] { new RdaEntry { Name = "data/b.xml", Offset = 7, CSize = 8, Size = 9 } });
            Assert.AreEqual((18, 7L, 8L, 9L), Patch2205.ReadFileDb(db, "data/b.xml"));
        }

        [TestMethod]
        public void PatchFileDb_NameMissingOrTwice_Throws()
        {
            var rec = DbRecord("x", 1, 1, 1, 1);
            var db = rec.Concat(rec).ToArray();
            Assert.ThrowsException<InvalidDataException>(() => Patch2205.PatchFileDb(db, new[] { new RdaEntry { Name = "x" } }));
            Assert.ThrowsException<InvalidDataException>(() => Patch2205.PatchFileDb(rec, new[] { new RdaEntry { Name = "y" } }));
        }

        [TestMethod]
        public void Rda22_Additions_NewPlainBlock_RoundTrip()
        {
            var src = Fixtures.Path22;
            var files = Fixtures.Files("v22");
            var dst = Path.Combine(Fixtures.TempDir(), "dst.rda");
            var add = new List<KeyValuePair<string, byte[]>> { new KeyValuePair<string, byte[]>("data/ui/new.ffd", new byte[] { 1, 2, 3 }) };
            Rda22.WritePatched(src, dst, new Dictionary<string, byte[]> { { "data/texts.xml", Encoding.UTF8.GetBytes("<a>한</a>") } }, add, RdaCrypt.DefaultSeed);
            var es = Rda22.ReadEntries(dst).ToDictionary(e => e.Name);
            Assert.AreEqual(files.Count + 1, es.Count);
            Assert.AreEqual(0, es["data/ui/new.ffd"].Flags);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, Rda22.ReadFile(dst, es["data/ui/new.ffd"]));
            Assert.ThrowsException<ArgumentException>(() => Rda22.WritePatched(dst, Path.Combine(Fixtures.TempDir(), "x.rda"),
                new Dictionary<string, byte[]>(), add, RdaCrypt.DefaultSeed));
        }

        [TestMethod]
        public void RdaCrypt_SeedsDiffer_AndRoundTrip()
        {
            var data = Encoding.ASCII.GetBytes("Anno 2205 cipher test!");
            var a = RdaCrypt.Encode(data, RdaFlags.Encrypted | RdaFlags.Compressed, RdaCrypt.Anno2205Seed);
            var b = RdaCrypt.Encode(data, RdaFlags.Encrypted | RdaFlags.Compressed, RdaCrypt.DefaultSeed);
            CollectionAssert.AreNotEqual(a, b);
            CollectionAssert.AreEqual(data, RdaCrypt.Decode(a, RdaFlags.Encrypted | RdaFlags.Compressed, RdaCrypt.Anno2205Seed));
        }

        /// <summary>One memory-resident block: [blob][dir][u64 blob csize, u64 blob usize][32-byte header].</summary>
        static string MemResArchive(uint seed, out byte[] one, out byte[] two)
        {
            one = Encoding.ASCII.GetBytes("first file");
            two = Encoding.ASCII.GetBytes("second, longer file");
            int flags = RdaFlags.MemoryResident | RdaFlags.Compressed | RdaFlags.Encrypted;
            var blob = one.Concat(two).ToArray();
            var encBlob = RdaCrypt.Encode(blob, flags, seed);
            var dir = new byte[2 * 560];
            void Put(int i, string name, long off, long size)
            {
                var n = Encoding.Unicode.GetBytes(name);
                Buffer.BlockCopy(n, 0, dir, i * 560, n.Length);
                long[] v = { off, size, size, 0, 0 };
                for (int k = 0; k < 5; k++) Buffer.BlockCopy(BitConverter.GetBytes(v[k]), 0, dir, i * 560 + 520 + 8 * k, 8);
            }
            Put(0, "a.txt", 0, one.Length);
            Put(1, "b.txt", one.Length, two.Length);
            var encDir = RdaCrypt.Encode(dir, flags, seed);
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("Resource File V2.2"));
            w.Write(new byte[784 - 18]);
            long first = 792 + encBlob.Length + encDir.Length + 16;
            w.Write(first);
            w.Write(encBlob);
            w.Write(encDir);
            w.Write((long)encBlob.Length); w.Write((long)blob.Length);
            w.Write(flags); w.Write(2); w.Write((long)encDir.Length); w.Write((long)dir.Length); w.Write(first + 32);
            w.Flush();
            var path = Path.Combine(Fixtures.TempDir(), "memres.rda");
            File.WriteAllBytes(path, ms.ToArray());
            return path;
        }

        [TestMethod]
        public void Rda22_ReadsMemoryResidentBlock()
        {
            var path = MemResArchive(RdaCrypt.Anno2205Seed, out var one, out var two);
            var es = Rda22.ReadEntries(path, RdaCrypt.Anno2205Seed).ToDictionary(e => e.Name);
            CollectionAssert.AreEqual(one, Rda22.ReadFile(path, es["a.txt"], RdaCrypt.Anno2205Seed));
            CollectionAssert.AreEqual(two, Rda22.ReadFile(path, es["b.txt"], RdaCrypt.Anno2205Seed));
            Assert.ThrowsException<NotSupportedException>(() =>
                Rda22.WritePatched(path, path + ".out", new Dictionary<string, byte[]>(), null, RdaCrypt.Anno2205Seed));
        }

        [TestMethod]
        public void ApplyFontPack_GrowsAtlas_ScalesOldUv_AddsGlyphs()
        {
            int ow = 2, oh = 2, W = 4, H = 4;
            var dds = new byte[128 + ow * oh * 4];
            Buffer.BlockCopy(BitConverter.GetBytes(oh), 0, dds, 12, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(ow), 0, dds, 16, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(ow * 4), 0, dds, 20, 4);
            dds[0] = (byte)'D';
            for (int i = 128; i < dds.Length; i++) dds[i] = (byte)(i - 128 + 1);
            var ffd = SampleFfd();
            ffd.Glyphs.RemoveAt(0);   // keep 'A' (uv 0..0.25)
            var ffdBytes = ffd.Write();
            var alpha = Enumerable.Range(0, W * H).Select(i => (byte)(200 + i)).ToArray();
            var alphaPng = GreyPng(W, H, alpha);
            var meta = new FontPackMeta
            {
                Font = "test",
                Source = new Dictionary<string, string> { { ".ffd", Patch2205.Sha256(ffdBytes) }, { "_1_0.dds", Patch2205.Sha256(dds) } },
                Orig = new[] { ow, oh },
                Atlas = new[] { W, H },
                Glyphs = new List<double[]> { new double[] { 0xAC00, 0, 0.5, 0.5, 0.75, 0.75, 1, 2, 3, 4, 20480, 17, 8 } },
            };
            var r = Patch2205.ApplyFontPack(dds, ffdBytes, meta, alphaPng);

            var f = Ffd.Read(r[".ffd"]);
            CollectionAssert.AreEqual(new[] { 65, 0xAC00 }, f.Glyphs.Select(g => g.Code).ToList());
            CollectionAssert.AreEqual(new[] { 0f, 0f, 0.125f, 0.125f }, f.Glyphs[0].Uv);
            CollectionAssert.AreEqual(new[] { 0.5f, 0.5f, 0.75f, 0.75f }, f.Glyphs[1].Uv);

            var nd = r["_1_0.dds"];
            Assert.AreEqual(128 + W * H * 4, nd.Length);
            Assert.AreEqual(H, BitConverter.ToInt32(nd, 12));
            Assert.AreEqual(W, BitConverter.ToInt32(nd, 16));
            Assert.AreEqual(W * 4, BitConverter.ToInt32(nd, 20));
            Assert.AreEqual((byte)'D', nd[0]);
            var png = Png.Read(r["_1.png"]);
            CollectionAssert.AreEqual(nd.Skip(128).ToArray(), png.Pixels);
            // top-left 2x2 = original pixels; elsewhere white with the pack's alpha
            CollectionAssert.AreEqual(dds.Skip(128).Take(8).ToArray(), png.Pixels.Take(8).ToArray());
            CollectionAssert.AreEqual(new byte[] { 255, 255, 255, (byte)(200 + 2) }, png.Pixels.Skip(8).Take(4).ToArray());
            CollectionAssert.AreEqual(new byte[] { 255, 255, 255, (byte)(200 + 15) }, png.Pixels.Skip(60).Take(4).ToArray());

            meta.Source[".ffd"] = new string('0', 64);
            Assert.ThrowsException<InvalidDataException>(() => Patch2205.ApplyFontPack(dds, ffdBytes, meta, alphaPng));
        }

        /// <summary>Grey PNG through the RGBA writer's chunk layout: build RGBA, write, then rewrite as grey by hand.</summary>
        static byte[] GreyPng(int w, int h, byte[] grey)
        {
            var raw = new byte[(w + 1) * h];
            for (int y = 0; y < h; y++) Buffer.BlockCopy(grey, y * w, raw, y * (w + 1) + 1, w);
            var ms = new MemoryStream();
            ms.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, 0, 8);
            void Chunk(string type, byte[] d)
            {
                var len = BitConverter.GetBytes(d.Length).Reverse().ToArray();
                ms.Write(len, 0, 4);
                var t = Encoding.ASCII.GetBytes(type);
                ms.Write(t, 0, 4);
                ms.Write(d, 0, d.Length);
                ms.Write(new byte[4], 0, 4);   // CRC is not checked by the reader
            }
            var ihdr = new byte[13];
            Buffer.BlockCopy(BitConverter.GetBytes(w).Reverse().ToArray(), 0, ihdr, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(h).Reverse().ToArray(), 0, ihdr, 4, 4);
            ihdr[8] = 8; ihdr[9] = 0;
            Chunk("IHDR", ihdr);
            Chunk("IDAT", Zlib.Compress(raw));
            Chunk("IEND", new byte[0]);
            return ms.ToArray();
        }
    }
}
