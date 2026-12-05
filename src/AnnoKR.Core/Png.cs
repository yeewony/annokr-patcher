using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AnnoKR.Core
{
    /// <summary>Just enough PNG for the Anno 2205 font atlases: read 8-bit images (grey, grey+alpha, RGB, RGBA; no
    /// palette, no interlace) and write 8-bit RGBA. Pixels are compared, not file bytes, so the writer keeps it simple
    /// (filter 0 on every row, one IDAT).</summary>
    public static class Png
    {
        static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        public sealed class Image
        {
            public int Width, Height, Channels;
            /// <summary>Rows top to bottom, Channels bytes per pixel.</summary>
            public byte[] Pixels;
        }

        public static Image Read(byte[] png)
        {
            if (png.Length < 8 || !Equal(png, 0, Signature)) throw new InvalidDataException("not a PNG file");
            int p = 8, w = 0, h = 0, depth = 0, color = -1, interlace = 0;
            var idat = new MemoryStream();
            while (p + 8 <= png.Length)
            {
                int len = BigEndian(png, p);
                var type = Encoding.ASCII.GetString(png, p + 4, 4);
                int data = p + 8;
                if (len < 0 || data + len + 4 > png.Length) throw new InvalidDataException("PNG: truncated chunk");
                if (type == "IHDR")
                {
                    w = BigEndian(png, data); h = BigEndian(png, data + 4);
                    depth = png[data + 8]; color = png[data + 9]; interlace = png[data + 12];
                }
                else if (type == "IDAT") idat.Write(png, data, len);
                else if (type == "IEND") break;
                p = data + len + 4;
            }
            int ch;
            switch (color)
            {
                case 0: ch = 1; break;
                case 4: ch = 2; break;
                case 2: ch = 3; break;
                case 6: ch = 4; break;
                default: throw new NotSupportedException("PNG colour type " + color + " not supported");
            }
            if (depth != 8 || interlace != 0) throw new NotSupportedException("PNG: only 8-bit, non-interlaced images");
            var raw = Zlib.Decompress(idat.ToArray());
            int stride = w * ch;
            if (raw.Length < (long)h * (stride + 1)) throw new InvalidDataException("PNG: image data too short");
            var px = new byte[stride * h];
            for (int y = 0; y < h; y++)
            {
                int f = raw[y * (stride + 1)], src = y * (stride + 1) + 1, dst = y * stride;
                for (int x = 0; x < stride; x++)
                {
                    int a = x >= ch ? px[dst + x - ch] : 0;
                    int b = y > 0 ? px[dst - stride + x] : 0;
                    int c = x >= ch && y > 0 ? px[dst - stride + x - ch] : 0;
                    int v = raw[src + x];
                    switch (f)
                    {
                        case 0: break;
                        case 1: v += a; break;
                        case 2: v += b; break;
                        case 3: v += (a + b) >> 1; break;
                        case 4: v += Paeth(a, b, c); break;
                        default: throw new InvalidDataException("PNG: bad filter " + f);
                    }
                    px[dst + x] = (byte)v;
                }
            }
            return new Image { Width = w, Height = h, Channels = ch, Pixels = px };
        }

        static int Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }

        /// <summary>8-bit RGBA PNG of <paramref name="rgba"/> (width*height*4 bytes, rows top to bottom).</summary>
        public static byte[] WriteRgba(int width, int height, byte[] rgba)
        {
            int stride = width * 4;
            if (rgba.Length != stride * height) throw new ArgumentException("pixel buffer size");
            var raw = new byte[(stride + 1) * height];
            for (int y = 0; y < height; y++) Buffer.BlockCopy(rgba, y * stride, raw, y * (stride + 1) + 1, stride);
            var ms = new MemoryStream();
            ms.Write(Signature, 0, 8);
            var ihdr = new byte[13];
            PutBigEndian(ihdr, 0, width); PutBigEndian(ihdr, 4, height);
            ihdr[8] = 8; ihdr[9] = 6;
            Chunk(ms, "IHDR", ihdr);
            Chunk(ms, "IDAT", Zlib.Compress(raw));
            Chunk(ms, "IEND", new byte[0]);
            return ms.ToArray();
        }

        static void Chunk(Stream s, string type, byte[] data)
        {
            var head = new byte[8];
            PutBigEndian(head, 0, data.Length);
            Encoding.ASCII.GetBytes(type, 0, 4, head, 4);
            s.Write(head, 0, 8);
            s.Write(data, 0, data.Length);
            uint crc = Crc32(head, 4, 4, 0xFFFFFFFF);
            crc = Crc32(data, 0, data.Length, crc) ^ 0xFFFFFFFF;
            var c = new byte[4];
            PutBigEndian(c, 0, (int)crc);
            s.Write(c, 0, 4);
        }

        static uint[] crcTable;

        static uint Crc32(byte[] b, int start, int len, uint crc)
        {
            if (crcTable == null)
            {
                var t = new uint[256];
                for (uint n = 0; n < 256; n++)
                {
                    uint c = n;
                    for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                    t[n] = c;
                }
                crcTable = t;
            }
            for (int i = start; i < start + len; i++) crc = crcTable[(crc ^ b[i]) & 0xFF] ^ (crc >> 8);
            return crc;
        }

        static int BigEndian(byte[] b, int p) => b[p] << 24 | b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3];

        static void PutBigEndian(byte[] b, int p, int v)
        {
            b[p] = (byte)(v >> 24); b[p + 1] = (byte)(v >> 16); b[p + 2] = (byte)(v >> 8); b[p + 3] = (byte)v;
        }

        static bool Equal(byte[] b, int p, byte[] want)
        {
            for (int i = 0; i < want.Length; i++) if (b[p + i] != want[i]) return false;
            return true;
        }
    }
}
