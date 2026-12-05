using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AnnoKR.Core.Games.Anno2205
{
    /// <summary>One glyph record of an Anno 2205 .ffd font table.</summary>
    public sealed class FfdGlyph
    {
        public int Code, Page;
        /// <summary>u0, v0, u1, v1 (atlas, 0..1)</summary>
        public float[] Uv = new float[4];
        /// <summary>x, y, w, h</summary>
        public short[] Box = new short[4];
        public int Advance, A2 = 17, E8 = 8;
    }

    /// <summary>Anno 2205 UI font table (data/ui/&lt;font&gt;.ffd). Port of games/2205/tools/ffd.py (layout described there):
    /// u8 9, u16 a, u8 1, u16 N, u16 hash length, hash, u32 S, 4 bytes, u8 len, name, u16 N, u16[N+1] offsets,
    /// u16[N] a2, u16[N] codes, u16[3] metrics, u16[N] advances, u16[N] e8, u16 0, texture name + NUL,
    /// N records of 27 bytes (u16 code, u8 page, f32 x4 uv, i16 x4 box), 2-byte tail.</summary>
    public sealed class Ffd
    {
        const int RecSize = 27;

        public byte[] Head, Hash, Mid, Name, Texture, Tail;
        public ushort[] Metrics;
        public List<FfdGlyph> Glyphs = new List<FfdGlyph>();

        public static Ffd Read(byte[] b)
        {
            var f = new Ffd { Head = Slice(b, 0, 4) };
            int n = U16(b, 4), hl = U16(b, 6), j = 8;
            f.Hash = Slice(b, j, hl); j += hl;
            uint s = BitConverter.ToUInt32(b, j); j += 4;
            f.Mid = Slice(b, j, 4); j += 4;
            int ln = b[j]; j += 1;
            f.Name = Slice(b, j, ln); j += ln;
            int nameEnd = j;
            int n2 = U16(b, j); j += 2;
            var idx = new int[n + 1];
            for (int i = 0; i <= n; i++) idx[i] = U16(b, j + 2 * i);
            j += 2 * (n + 1);
            var a2 = Arr(b, ref j, n);
            var codes = Arr(b, ref j, n);
            f.Metrics = new[] { (ushort)U16(b, j), (ushort)U16(b, j + 2), (ushort)U16(b, j + 4) }; j += 6;
            var adv = Arr(b, ref j, n);
            var e8 = Arr(b, ref j, n);
            int zero = U16(b, j); j += 2;
            int k = Array.IndexOf(b, (byte)0, j);
            if (k < 0) throw new InvalidDataException("unexpected .ffd layout");
            f.Texture = Slice(b, j, k - j); j = k + 1;
            bool idxOk = Enumerable.Range(0, n + 1).All(i => idx[i] == 2 * n + 2 + 2 * i);
            if (n2 != n || zero != 0 || !idxOk || s != (uint)(j - 10 - nameEnd))
                throw new InvalidDataException("unexpected .ffd layout");
            int tailStart = j + RecSize * n;
            if (b.Length - tailStart != 2) throw new InvalidDataException("unexpected .ffd size");
            f.Tail = Slice(b, tailStart, 2);
            for (int i = 0; i < n; i++)
            {
                int p = j + RecSize * i;
                var g = new FfdGlyph
                {
                    Code = U16(b, p),
                    Page = b[p + 2],
                    Advance = adv[i],
                    A2 = a2[i],
                    E8 = e8[i],
                };
                for (int q = 0; q < 4; q++) g.Uv[q] = BitConverter.ToSingle(b, p + 3 + 4 * q);
                for (int q = 0; q < 4; q++) g.Box[q] = BitConverter.ToInt16(b, p + 19 + 2 * q);
                if (g.Code != codes[i]) throw new InvalidDataException("record " + i + " code mismatch");
                f.Glyphs.Add(g);
            }
            return f;
        }

        public byte[] Write()
        {
            var gs = Glyphs.OrderBy(g => g.Code).ToList();
            int n = gs.Count;
            if (n > 0xFFFF || gs.Select(g => g.Code).Distinct().Count() != n) throw new InvalidDataException("bad glyph list");
            var body = new MemoryStream();
            var bw = new BinaryWriter(body);
            bw.Write((ushort)n);
            for (int i = 0; i <= n; i++) bw.Write((ushort)(2 * n + 2 + 2 * i));
            foreach (var g in gs) bw.Write((ushort)g.A2);
            foreach (var g in gs) bw.Write((ushort)g.Code);
            foreach (var m in Metrics) bw.Write(m);
            foreach (var g in gs) bw.Write((ushort)g.Advance);
            foreach (var g in gs) bw.Write((ushort)g.E8);
            bw.Write((ushort)0);
            bw.Write(Texture);
            bw.Write((byte)0);
            bw.Flush();
            uint s = (uint)(body.Length - 10);

            var outS = new MemoryStream();
            var w = new BinaryWriter(outS);
            w.Write(Head);
            w.Write((ushort)n);
            w.Write((ushort)Hash.Length);
            w.Write(Hash);
            w.Write(s);
            w.Write(Mid);
            w.Write((byte)Name.Length);
            w.Write(Name);
            w.Write(body.ToArray());
            foreach (var g in gs)
            {
                w.Write((ushort)g.Code);
                w.Write((byte)g.Page);
                foreach (var u in g.Uv) w.Write(u);
                foreach (var x in g.Box) w.Write(x);
            }
            w.Write(Tail);
            w.Flush();
            return outS.ToArray();
        }

        static int U16(byte[] b, int p) => BitConverter.ToUInt16(b, p);

        static int[] Arr(byte[] b, ref int j, int n)
        {
            var a = new int[n];
            for (int i = 0; i < n; i++) a[i] = U16(b, j + 2 * i);
            j += 2 * n;
            return a;
        }

        static byte[] Slice(byte[] b, int start, int len)
        {
            if (start < 0 || len < 0 || start + len > b.Length) throw new InvalidDataException("unexpected .ffd size");
            var r = new byte[len];
            Buffer.BlockCopy(b, start, r, 0, len);
            return r;
        }
    }
}
