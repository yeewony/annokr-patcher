using System;
using System.Collections.Generic;
using System.Text;

namespace AnnoKR.Core.Games.Anno1404
{
    /// <summary>ahe/file.db: the index the game actually reads for a4he0.rda. Each file record is a
    /// length-prefixed UTF-16 name node (0x80 + LEB128 byte length + name) followed by tagged u64 fields
    /// 02 80 08 offset, 03 80 08 csize, 04 80 08 size. Mirrors rda22.patch_filedb.</summary>
    public static class FileDb
    {
        static readonly byte[][] Tags = { new byte[] { 2, 0x80, 8 }, new byte[] { 3, 0x80, 8 }, new byte[] { 4, 0x80, 8 } };

        public static byte[] Leb128(int n)
        {
            var out_ = new List<byte>();
            do
            {
                int b = n & 0x7F;
                n >>= 7;
                out_.Add((byte)(b | (n != 0 ? 0x80 : 0)));
            } while (n != 0);
            return out_.ToArray();
        }

        static byte[] Key(string name)
        {
            var n = Encoding.Unicode.GetBytes(name);
            var l = Leb128(n.Length);
            var k = new byte[1 + l.Length + n.Length];
            k[0] = 0x80;
            Buffer.BlockCopy(l, 0, k, 1, l.Length);
            Buffer.BlockCopy(n, 0, k, 1 + l.Length, n.Length);
            return k;
        }

        static int Find(byte[] hay, byte[] needle, int from, int to)
        {
            to = Math.Min(to, hay.Length - needle.Length + 1);
            for (int i = from; i < to; i++)
            {
                int j = 0;
                while (j < needle.Length && hay[i + j] == needle[j]) j++;
                if (j == needle.Length) return i;
            }
            return -1;
        }

        /// <summary>Positions of the three u64 fields for name, or null if the name is not present exactly once.</summary>
        static int[] Fields(byte[] db, string name, bool required)
        {
            var key = Key(name);
            int i = Find(db, key, 0, db.Length);
            if (i < 0 || Find(db, key, i + 1, db.Length) >= 0)
            {
                if (required) throw new KeyNotFoundException("file.db: name not found exactly once: " + name);
                return null;
            }
            int p = i + key.Length;
            var res = new int[3];
            for (int t = 0; t < 3; t++)
            {
                int j = Find(db, Tags[t], p, p + 64);
                if (j < 0) throw new FormatException("file.db: field missing for " + name);
                res[t] = j + 3;
                p = j + 11;
            }
            return res;
        }

        public static byte[] Patch(byte[] db, IEnumerable<RdaEntry> entries)
        {
            var out_ = (byte[])db.Clone();
            foreach (var e in entries)
            {
                var pos = Fields(out_, e.Name, true);
                long[] v = { e.Offset, e.CSize, e.Size };
                for (int t = 0; t < 3; t++) Buffer.BlockCopy(BitConverter.GetBytes(v[t]), 0, out_, pos[t], 8);
            }
            return out_;
        }

        /// <summary>True when every archive entry recorded in db has matching offset/csize/size.</summary>
        public static bool IsConsistent(byte[] db, IList<RdaEntry> archiveEntries, out string firstMismatch)
        {
            foreach (var e in archiveEntries)
            {
                var pos = Fields(db, e.Name, false);
                if (pos == null) continue;
                if (BitConverter.ToInt64(db, pos[0]) != e.Offset || BitConverter.ToInt64(db, pos[1]) != e.CSize
                    || BitConverter.ToInt64(db, pos[2]) != e.Size)
                {
                    firstMismatch = e.Name;
                    return false;
                }
            }
            firstMismatch = null;
            return true;
        }
    }
}
