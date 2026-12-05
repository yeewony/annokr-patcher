using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AnnoKR.Core.Games.Anno2205
{
    /// <summary>data/fonts/&lt;font&gt;.json of the public data: the new Korean glyphs of one game font.</summary>
    [DataContract]
    public class FontPackMeta
    {
        [DataMember(Name = "font")] public string Font;
        /// <summary>SHA256 of the original .ffd and _1_0.dds (keys ".ffd", "_1_0.dds").</summary>
        [DataMember(Name = "source")] public Dictionary<string, string> Source;
        /// <summary>[w, h] of the original atlas</summary>
        [DataMember(Name = "orig")] public int[] Orig;
        /// <summary>[W, H] of the new atlas</summary>
        [DataMember(Name = "atlas")] public int[] Atlas;
        /// <summary>[code, page, u0, v0, u1, v1, x, y, w, h, advance, a2, e8] per new glyph</summary>
        [DataMember(Name = "glyphs")] public List<double[]> Glyphs;
    }

    /// <summary>The Anno 2205 patch steps, ported from games/2205/tools (build.py apply_texts / build_maindata,
    /// public.py apply_pack, rda22.py patch_filedb). Results must match apply_public.py file by file
    /// (PNG: same pixels).</summary>
    public static class Patch2205
    {
        public const string Archive = @"maindata\data18.rda", FileDb = @"maindata\file.db", FontArchive = @"maindata\data17.rda";
        public const string Texts = "data/config/gui/texts_english.xml";
        /// <summary>file.db archive number of data18.rda (the fonts move there from data17).</summary>
        public const int ArchiveNumber = 18;
        /// <summary>The four game fonts that get Korean glyphs, in the reference order (Roboto Bold is a 3-glyph dummy).</summary>
        public static readonly string[] Fonts = { "roboto_default", "roboto_light_default", "roboto_medium_default", "roboto_thin_default" };
        public static readonly string[] FontSuffixes = { ".ffd", "_1.png", "_1_0.dds" };

        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        static readonly Regex TextRx = new Regex(@"(<GUID>(\d+)</GUID>\s*<Text>)(.*?)(</Text>)", RegexOptions.Singleline | RegexOptions.CultureInvariant);

        /// <summary>The original escapes only &amp; &lt; &gt; (quotes stay as they are).</summary>
        public static string Escape(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        /// <summary>Replace the &lt;Text&gt; bodies of the given GUIDs (UTF-8, BOM and line ends kept). Every GUID of
        /// <paramref name="ko"/> must be in the file.</summary>
        public static byte[] ApplyTexts(byte[] xml, IDictionary<string, string> ko, out int count)
        {
            var text = Utf8.GetString(xml);   // GetString keeps a leading BOM as U+FEFF, GetBytes writes it back
            var seen = new HashSet<string>();
            var result = TextRx.Replace(text, m =>
            {
                var g = m.Groups[2].Value;
                if (!ko.TryGetValue(g, out var k)) return m.Value;
                seen.Add(g);
                return m.Groups[1].Value + Escape(k) + m.Groups[4].Value;
            });
            var missing = ko.Keys.Where(g => !seen.Contains(g)).OrderBy(g => g, StringComparer.Ordinal).Take(5).ToList();
            if (missing.Count > 0) throw new InvalidDataException("texts_english.xml에 없는 GUID: " + string.Join(", ", missing));
            count = seen.Count;
            return Utf8.GetBytes(result);
        }

        public static string Sha256(byte[] b)
        {
            using (var h = SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>Original _1_0.dds + .ffd + the public pack -> {suffix: bytes} of the patched font (public.py apply_pack).</summary>
        public static Dictionary<string, byte[]> ApplyFontPack(byte[] dds, byte[] ffdBytes, FontPackMeta meta, byte[] alphaPng)
        {
            if (Sha256(dds) != meta.Source["_1_0.dds"] || Sha256(ffdBytes) != meta.Source[".ffd"])
                throw new InvalidDataException("글꼴 파일이 알려진 원본이 아닙니다: " + meta.Font);
            int ow = meta.Orig[0], oh = meta.Orig[1], W = meta.Atlas[0], H = meta.Atlas[1];
            var font = Ffd.Read(ffdBytes);
            foreach (var g in font.Glyphs)
            {
                var uv = g.Uv;
                g.Uv = new[]
                {
                    (float)((double)uv[0] * ow / W), (float)((double)uv[1] * oh / H),
                    (float)((double)uv[2] * ow / W), (float)((double)uv[3] * oh / H),
                };
            }
            foreach (var r in meta.Glyphs)
            {
                if (r.Length != 13) throw new InvalidDataException("font pack: bad glyph row in " + meta.Font);
                font.Glyphs.Add(new FfdGlyph
                {
                    Code = (int)r[0], Page = (int)r[1],
                    Uv = new[] { (float)r[2], (float)r[3], (float)r[4], (float)r[5] },
                    Box = new[] { (short)r[6], (short)r[7], (short)r[8], (short)r[9] },
                    Advance = (int)r[10], A2 = (int)r[11], E8 = (int)r[12],
                });
            }

            // atlas: W x H RGBA, white with the pack's alpha, the original pixels in the top-left corner
            var alpha = Png.Read(alphaPng);
            if (alpha.Width != W || alpha.Height != H || alpha.Channels != 1)
                throw new InvalidDataException("font pack: alpha image size/kind for " + meta.Font);
            int dh = BitConverter.ToInt32(dds, 12), dw = BitConverter.ToInt32(dds, 16);
            if (dw != ow || dh != oh || dds.Length < 128 + ow * oh * 4)
                throw new InvalidDataException("font pack: original atlas size for " + meta.Font);
            var px = new byte[W * H * 4];
            for (int i = 0, n = W * H; i < n; i++)
            {
                px[4 * i] = px[4 * i + 1] = px[4 * i + 2] = 255;
                px[4 * i + 3] = alpha.Pixels[i];
            }
            for (int y = 0; y < oh; y++) Buffer.BlockCopy(dds, 128 + y * ow * 4, px, y * W * 4, ow * 4);

            var newDds = new byte[128 + px.Length];
            Buffer.BlockCopy(dds, 0, newDds, 0, 128);
            Buffer.BlockCopy(BitConverter.GetBytes(H), 0, newDds, 12, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(W), 0, newDds, 16, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(W * 4), 0, newDds, 20, 4);
            Buffer.BlockCopy(px, 0, newDds, 128, px.Length);
            return new Dictionary<string, byte[]>
            {
                { ".ffd", font.Write() },
                { "_1.png", Png.WriteRgba(W, H, px) },
                { "_1_0.dds", newDds },
            };
        }

        static byte[] Leb128(int n)
        {
            var o = new List<byte>();
            while (true)
            {
                int b = n & 0x7F;
                n >>= 7;
                o.Add((byte)(b | (n != 0 ? 0x80 : 0)));
                if (n == 0) return o.ToArray();
            }
        }

        static int Find(byte[] hay, byte[] needle, int start, int end)
        {
            end = Math.Min(end, hay.Length) - needle.Length;
            for (int i = Math.Max(0, start); i <= end; i++)
            {
                i = Array.IndexOf(hay, needle[0], i, end - i + 1);   // jump to the next possible start
                if (i < 0) return -1;
                int k = 0;
                while (k < needle.Length && hay[i + k] == needle[k]) k++;
                if (k == needle.Length) return i;
            }
            return -1;
        }

        /// <summary>maindata/file.db is the game's index. Each file record: 0x80, LEB128 byte length, UTF-16 name, then
        /// tagged fields 02 80 04 &lt;u32 archive&gt;, 03 80 08 &lt;u64 offset&gt;, 04 80 08 &lt;u64 csize&gt;,
        /// 05 80 08 &lt;u64 size&gt;. Rewrites offset and sizes of each entry (length unchanged); with
        /// <paramref name="archive"/>, the archive number too.</summary>
        public static void PatchFileDb(byte[] db, IEnumerable<RdaEntry> entries, int? archive = null)
        {
            foreach (var e in entries)
            {
                var name = Encoding.Unicode.GetBytes(e.Name);
                var key = new byte[] { 0x80 }.Concat(Leb128(name.Length)).Concat(name).ToArray();
                int i = Find(db, key, 0, db.Length);
                if (i < 0 || Find(db, key, i + 1, db.Length) >= 0)
                    throw new InvalidDataException("file.db: 이름이 정확히 한 번 있지 않음: " + e.Name);
                int p = i + key.Length;
                if (archive.HasValue)
                {
                    int j = Find(db, new byte[] { 2, 0x80, 4 }, p, p + 16);
                    if (j < 0) throw new InvalidDataException("file.db: archive field missing for " + e.Name);
                    Buffer.BlockCopy(BitConverter.GetBytes(archive.Value), 0, db, j + 3, 4);
                }
                foreach (var (tag, val) in new[] { ((byte)3, e.Offset), ((byte)4, e.CSize), ((byte)5, e.Size) })
                {
                    int j = Find(db, new byte[] { tag, 0x80, 8 }, p, p + 64);
                    if (j < 0) throw new InvalidDataException("file.db: field " + tag + " missing for " + e.Name);
                    Buffer.BlockCopy(BitConverter.GetBytes(val), 0, db, j + 3, 8);
                    p = j + 11;
                }
            }
        }

        /// <summary>Finds a file.db record (see <see cref="PatchFileDb"/>) and reads its archive number, offset, csize, size.</summary>
        public static (int archive, long offset, long csize, long size) ReadFileDb(byte[] db, string entryName)
        {
            var name = Encoding.Unicode.GetBytes(entryName);
            var key = new byte[] { 0x80 }.Concat(Leb128(name.Length)).Concat(name).ToArray();
            int i = Find(db, key, 0, db.Length);
            if (i < 0) throw new InvalidDataException("file.db: no record for " + entryName);
            int p = i + key.Length;
            int a = Find(db, new byte[] { 2, 0x80, 4 }, p, p + 16);
            int archive = a < 0 ? -1 : BitConverter.ToInt32(db, a + 3);
            var v = new long[3];
            for (int k = 0; k < 3; k++)
            {
                int j = Find(db, new byte[] { (byte)(3 + k), 0x80, 8 }, p, p + 64);
                if (j < 0) throw new InvalidDataException("file.db: field missing for " + entryName);
                v[k] = BitConverter.ToInt64(db, j + 3);
                p = j + 11;
            }
            return (archive, v[0], v[1], v[2]);
        }
    }
}
