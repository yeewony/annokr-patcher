using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AnnoKR.Core
{
    public class RdaEntry
    {
        public string Name;
        public long Offset, CSize, Size, Timestamp, Unknown;
        public int Flags;
        /// <summary>Memory-resident block (flag 4): file offset and encoded size of the block's blob; Offset is then
        /// a position inside the decoded blob. BlobOffset is -1 for ordinary entries.</summary>
        public long BlobOffset = -1, BlobCSize;

        public RdaEntry Clone() => (RdaEntry)MemberwiseClone();
    }

    /// <summary>RDA V2.0 (Anno 1404 eng0.rda, Anno 2070 maindata/*.rda). Layout: 1044-byte header (UTF-16 magic), u32 first-block
    /// offset at 1044. Each block is [file data][directory][20-byte header: flags, count, dir size,
    /// dir unpacked size, next]. Mirrors tools/rda.py.</summary>
    public static class Rda2
    {
        const string Magic = "Resource File V2.0";
        const int FirstBlockPtr = 1044, EntrySize = 540, NameSize = 520, HeaderSize = 20;

        class Block { public int Flags; public List<RdaEntry> Entries; }

        static List<Block> ReadAll(string path)
        {
            var res = new List<Block>();
            using (var f = File.OpenRead(path))
            using (var r = new BinaryReader(f))
            {
                var magic = Encoding.Unicode.GetString(r.ReadBytes(Magic.Length * 2));
                if (magic != Magic) throw new InvalidDataException("not an RDA V2.0 file: " + path);
                f.Position = FirstBlockPtr;
                long off = r.ReadUInt32(), size = f.Length;
                while (off < size)
                {
                    f.Position = off;
                    int flags = r.ReadInt32(), count = r.ReadInt32();
                    long dsize = r.ReadUInt32();
                    r.ReadUInt32();
                    long next = r.ReadUInt32();
                    if ((flags & RdaFlags.Deleted) == 0 && count == 0)
                        res.Add(new Block { Flags = flags, Entries = new List<RdaEntry>() });   // empty block (Anno 2070); its flags may still say compressed
                    else if ((flags & RdaFlags.Deleted) == 0)
                    {
                        // memory-resident block (Anno 2070 Data*/patch1..8): [blob][dir][u32 blob csize, u32 blob usize][header],
                        // entry offsets point into the decoded blob
                        long dirOff = off - dsize, blobOff = -1, blobCSize = 0;
                        if ((flags & RdaFlags.MemoryResident) != 0)
                        {
                            dirOff -= 8;
                            f.Position = dirOff + dsize;
                            blobCSize = r.ReadUInt32();
                            blobOff = dirOff - blobCSize;
                        }
                        f.Position = dirOff;
                        var d = RdaCrypt.Decode(r.ReadBytes((int)dsize), flags);
                        var es = new List<RdaEntry>(count);
                        for (int i = 0; i < count; i++)
                        {
                            int p = i * EntrySize;
                            var name = Encoding.Unicode.GetString(d, p, NameSize);
                            int z = name.IndexOf('\0');
                            es.Add(new RdaEntry
                            {
                                Name = z >= 0 ? name.Substring(0, z) : name,
                                Offset = BitConverter.ToUInt32(d, p + NameSize),
                                CSize = BitConverter.ToUInt32(d, p + NameSize + 4),
                                Size = BitConverter.ToUInt32(d, p + NameSize + 8),
                                Timestamp = BitConverter.ToUInt32(d, p + NameSize + 12),
                                Unknown = BitConverter.ToUInt32(d, p + NameSize + 16),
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

        public static List<RdaEntry> ReadEntries(string path) => ReadAll(path).SelectMany(b => b.Entries).ToList();

        public static byte[] ReadFile(string path, RdaEntry e)
        {
            using (var f = File.OpenRead(path))
            {
                if (e.BlobOffset >= 0)
                {
                    f.Position = e.BlobOffset;
                    var raw = new byte[e.BlobCSize];
                    ReadExactly(f, raw);
                    var blob = RdaCrypt.Decode(raw, e.Flags);
                    if (e.Offset < 0 || e.Offset + e.Size > blob.Length) throw new InvalidDataException("RDA entry outside its blob: " + e.Name);
                    var res = new byte[e.Size];
                    Buffer.BlockCopy(blob, (int)e.Offset, res, 0, (int)e.Size);
                    return res;
                }
                f.Position = e.Offset;
                var buf = new byte[e.CSize];
                ReadExactly(f, buf);
                return RdaCrypt.Decode(buf, e.Flags);
            }
        }

        internal static void ReadExactly(Stream s, byte[] buf)
        {
            int got = 0;
            while (got < buf.Length)
            {
                int n = s.Read(buf, got, buf.Length - got);
                if (n <= 0) throw new EndOfStreamException();
                got += n;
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
                    Buffer.BlockCopy(BitConverter.GetBytes(checked((uint)v[k])), 0, out_, p + NameSize + 4 * k, 4);
            }
            return out_;
        }

        /// <summary>Copy src to dst, append new data for replaced/added files, rewrite every block's
        /// directory + header at the end. Original data bytes stay where they are.</summary>
        public static void WritePatched(string src, string dst, IDictionary<string, byte[]> replacements,
                                        IDictionary<string, byte[]> additions)
        {
            replacements = replacements ?? new Dictionary<string, byte[]>();
            additions = additions ?? new Dictionary<string, byte[]>();
            var blocks = ReadAll(src);
            if (blocks.Any(b => (b.Flags & RdaFlags.MemoryResident) != 0))
                throw new NotSupportedException("memory-resident block in " + src + ": rewriting is not supported");
            var existing = new HashSet<string>(blocks.SelectMany(b => b.Entries).Select(e => e.Name));
            var missing = replacements.Keys.Where(n => !existing.Contains(n)).ToList();
            if (missing.Count > 0) throw new KeyNotFoundException("not in archive: " + string.Join(", ", missing.Take(5)));
            var dup = additions.Keys.Where(existing.Contains).ToList();
            if (dup.Count > 0) throw new ArgumentException("already in archive: " + string.Join(", ", dup.Take(5)));

            File.Copy(src, dst, true);
            File.SetAttributes(dst, FileAttributes.Normal);   // originals may be read-only
            const int flags = RdaFlags.Compressed | RdaFlags.Encrypted;
            long ts = blocks.SelectMany(b => b.Entries).Select(e => e.Timestamp).DefaultIfEmpty(0).Max();
            using (var f = new FileStream(dst, FileMode.Open, FileAccess.ReadWrite))
            {
                var added = new List<RdaEntry>();
                foreach (var kv in replacements.Concat(additions))
                {
                    var enc = RdaCrypt.Encode(kv.Value, flags);
                    f.Position = f.Length;
                    added.Add(new RdaEntry { Name = kv.Key, Offset = f.Position, CSize = enc.Length, Size = kv.Value.Length, Timestamp = ts, Flags = flags });
                    f.Write(enc, 0, enc.Length);
                }
                var chain = blocks.Select(b => new Block { Flags = b.Flags, Entries = b.Entries.Where(e => !replacements.ContainsKey(e.Name)).ToList() })
                                  .Where(b => b.Entries.Count > 0).ToList();
                chain.Add(new Block { Flags = flags, Entries = added });
                var headers = new List<long>();
                foreach (var b in chain)
                {
                    var d = RdaCrypt.Encode(PackDir(b.Entries), b.Flags);
                    f.Position = f.Length;
                    f.Write(d, 0, d.Length);
                    headers.Add(f.Position);
                    WriteU32s(f, (uint)b.Flags, (uint)b.Entries.Count, (uint)d.Length, (uint)(b.Entries.Count * EntrySize), 0);
                }
                long end = f.Length;
                for (int i = 0; i < headers.Count; i++)
                {
                    f.Position = headers[i] + 16;
                    WriteU32s(f, (uint)(i + 1 < headers.Count ? headers[i + 1] : end));
                }
                f.Position = FirstBlockPtr;
                WriteU32s(f, (uint)(headers.Count > 0 ? headers[0] : end));
            }
        }

        static void WriteU32s(Stream s, params uint[] vals)
        {
            foreach (var v in vals) s.Write(BitConverter.GetBytes(v), 0, 4);
        }
    }
}
