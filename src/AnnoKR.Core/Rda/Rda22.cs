using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AnnoKR.Core
{
    /// <summary>RDA V2.2 (Anno 1404 History Edition overlay ahe/a4he0.rda, Anno 2205 maindata/data*.rda). Same as V2.0
    /// with wider fields: ASCII magic, u64 first-block offset at 784, 32-byte block header (u32 flags, u32 count,
    /// u64 dir size, u64 dir unpacked size, u64 next), 560-byte entries (520-byte name + 5 x u64).
    /// Memory-resident blocks (flag 4, Anno 2205 data17): [blob][dir][u64 blob csize, u64 blob usize][header], entry
    /// offsets point into the decoded blob. The cipher seed differs per game (<see cref="RdaCrypt"/>).
    /// Mirrors games/1404/tools/rda22.py and games/2205/tools/rda22.py.</summary>
    public static class Rda22
    {
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("Resource File V2.2");
        const int FirstBlockPtr = 784, EntrySize = 560, NameSize = 520;

        class Block { public int Flags; public List<RdaEntry> Entries; }

        static List<Block> ReadAll(string path, uint seed)
        {
            var res = new List<Block>();
            using (var f = File.OpenRead(path))
            using (var r = new BinaryReader(f))
            {
                if (!r.ReadBytes(Magic.Length).SequenceEqual(Magic)) throw new InvalidDataException("not an RDA V2.2 file: " + path);
                f.Position = FirstBlockPtr;
                long off = r.ReadInt64(), size = f.Length;
                while (off < size)
                {
                    f.Position = off;
                    int flags = r.ReadInt32(), count = r.ReadInt32();
                    long dsize = r.ReadInt64();
                    r.ReadInt64();
                    long next = r.ReadInt64();
                    if ((flags & RdaFlags.Deleted) == 0 && count > 0)
                    {
                        long dirOff = off - dsize, blobOff = -1, blobCSize = 0;
                        if ((flags & RdaFlags.MemoryResident) != 0)
                        {
                            dirOff -= 16;
                            f.Position = dirOff + dsize;
                            blobCSize = r.ReadInt64();
                            blobOff = dirOff - blobCSize;
                        }
                        f.Position = dirOff;
                        var d = RdaCrypt.Decode(r.ReadBytes((int)dsize), flags, seed);
                        var es = new List<RdaEntry>(count);
                        for (int i = 0; i < count; i++)
                        {
                            int p = i * EntrySize;
                            var name = Encoding.Unicode.GetString(d, p, NameSize);
                            int z = name.IndexOf('\0');
                            es.Add(new RdaEntry
                            {
                                Name = z >= 0 ? name.Substring(0, z) : name,
                                Offset = BitConverter.ToInt64(d, p + NameSize),
                                CSize = BitConverter.ToInt64(d, p + NameSize + 8),
                                Size = BitConverter.ToInt64(d, p + NameSize + 16),
                                Timestamp = BitConverter.ToInt64(d, p + NameSize + 24),
                                Unknown = BitConverter.ToInt64(d, p + NameSize + 32),
                                Flags = flags,
                                BlobOffset = blobOff,
                                BlobCSize = blobCSize,
                            });
                        }
                        res.Add(new Block { Flags = flags, Entries = es });
                    }
                    if (next <= off) break;
                    off = next;
                }
            }
            return res;
        }

        public static List<RdaEntry> ReadEntries(string path, uint seed = RdaCrypt.DefaultSeed) =>
            ReadAll(path, seed).SelectMany(b => b.Entries).ToList();

        public static byte[] ReadFile(string path, RdaEntry e, uint seed = RdaCrypt.DefaultSeed)
        {
            using (var f = File.OpenRead(path))
            {
                if (e.BlobOffset >= 0)
                {
                    f.Position = e.BlobOffset;
                    var blobRaw = new byte[e.BlobCSize];
                    Rda2.ReadExactly(f, blobRaw);
                    var blob = RdaCrypt.Decode(blobRaw, e.Flags, seed);
                    if (e.Offset < 0 || e.Offset + e.Size > blob.Length) throw new InvalidDataException("RDA entry outside its blob: " + e.Name);
                    var res = new byte[e.Size];
                    Buffer.BlockCopy(blob, (int)e.Offset, res, 0, (int)e.Size);
                    return res;
                }
                f.Position = e.Offset;
                var buf = new byte[e.CSize];
                Rda2.ReadExactly(f, buf);
                return RdaCrypt.Decode(buf, e.Flags, seed);
            }
        }

        static byte[] PackDir(List<RdaEntry> es)
        {
            var out_ = new byte[es.Count * EntrySize];
            for (int i = 0; i < es.Count; i++)
            {
                var e = es[i];
                var name = Encoding.Unicode.GetBytes(e.Name);
                if (name.Length > NameSize - 2) throw new ArgumentException("name too long: " + e.Name);
                int p = i * EntrySize;
                Buffer.BlockCopy(name, 0, out_, p, name.Length);
                long[] v = { e.Offset, e.CSize, e.Size, e.Timestamp, e.Unknown };
                for (int k = 0; k < 5; k++)
                    Buffer.BlockCopy(BitConverter.GetBytes(v[k]), 0, out_, p + NameSize + 8 * k, 8);
            }
            return out_;
        }

        public static void WritePatched(string src, string dst, IDictionary<string, byte[]> replacements) =>
            WritePatched(src, dst, replacements, null, RdaCrypt.DefaultSeed);

        /// <summary>Copy src to dst, append replaced data (encoded with the entry's own flags), then rewrite every block
        /// directory at the end and relink. <paramref name="additions"/> are new files, stored as they are (flags 0) in
        /// one new block after the others, in the given order. Archives with memory-resident blocks are refused.</summary>
        public static void WritePatched(string src, string dst, IDictionary<string, byte[]> replacements,
                                        IList<KeyValuePair<string, byte[]>> additions, uint seed)
        {
            var blocks = ReadAll(src, seed);
            if (blocks.Any(b => (b.Flags & RdaFlags.MemoryResident) != 0))
                throw new NotSupportedException("memory-resident block in " + src + ": not supported");
            var existing = new HashSet<string>(blocks.SelectMany(b => b.Entries).Select(e => e.Name));
            var missing = replacements.Keys.Where(n => !existing.Contains(n)).ToList();
            if (missing.Count > 0) throw new KeyNotFoundException("not in archive: " + string.Join(", ", missing.Take(5)));
            additions = additions ?? new KeyValuePair<string, byte[]>[0];
            var clash = additions.Select(a => a.Key).Where(existing.Contains).ToList();
            if (clash.Count > 0) throw new ArgumentException("already in archive: " + string.Join(", ", clash.Take(5)));
            File.Copy(src, dst, true);
            File.SetAttributes(dst, FileAttributes.Normal);   // originals may be read-only
            using (var f = new FileStream(dst, FileMode.Open, FileAccess.ReadWrite))
            {
                foreach (var b in blocks)
                    foreach (var e in b.Entries)
                    {
                        if (!replacements.TryGetValue(e.Name, out var data)) continue;
                        var enc = RdaCrypt.Encode(data, e.Flags, seed);
                        f.Position = f.Length;
                        e.Offset = f.Position;
                        f.Write(enc, 0, enc.Length);
                        e.CSize = enc.Length;
                        e.Size = data.Length;
                    }
                if (additions.Count > 0)
                {
                    var added = new List<RdaEntry>();
                    foreach (var a in additions)
                    {
                        f.Position = f.Length;
                        added.Add(new RdaEntry { Name = a.Key, Offset = f.Position, CSize = a.Value.Length, Size = a.Value.Length, Flags = 0 });
                        f.Write(a.Value, 0, a.Value.Length);
                    }
                    blocks.Add(new Block { Flags = 0, Entries = added });
                }
                var headers = new List<long>();
                foreach (var b in blocks)
                {
                    var d = RdaCrypt.Encode(PackDir(b.Entries), b.Flags, seed);
                    f.Position = f.Length;
                    f.Write(d, 0, d.Length);
                    headers.Add(f.Position);
                    var w = new BinaryWriter(f);
                    w.Write(b.Flags); w.Write(b.Entries.Count); w.Write((long)d.Length); w.Write((long)b.Entries.Count * EntrySize); w.Write(0L);
                    w.Flush();
                }
                long end = f.Length;
                var bw = new BinaryWriter(f);
                for (int i = 0; i < headers.Count; i++)
                {
                    f.Position = headers[i] + 24;
                    bw.Write(i + 1 < headers.Count ? headers[i + 1] : end);
                }
                f.Position = FirstBlockPtr;
                bw.Write(headers.Count > 0 ? headers[0] : end);
                bw.Flush();
            }
        }
    }
}
