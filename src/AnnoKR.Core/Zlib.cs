using System;
using System.IO;
using System.IO.Compression;

namespace AnnoKR.Core
{
    /// <summary>zlib (RFC 1950) on top of DeflateStream: 2-byte header + raw deflate + big-endian Adler-32.</summary>
    public static class Zlib
    {
        public static byte[] Compress(byte[] data)
        {
            using (var ms = new MemoryStream())
            {
                ms.WriteByte(0x78);
                ms.WriteByte(0xDA);
                using (var ds = new DeflateStream(ms, CompressionLevel.Optimal, true))
                    ds.Write(data, 0, data.Length);
                uint a = Adler32(data);
                ms.WriteByte((byte)(a >> 24));
                ms.WriteByte((byte)(a >> 16));
                ms.WriteByte((byte)(a >> 8));
                ms.WriteByte((byte)a);
                return ms.ToArray();
            }
        }

        public static byte[] Decompress(byte[] data)
        {
            if (data.Length < 6 || (data[0] & 0x0F) != 8 || ((data[0] << 8) | data[1]) % 31 != 0)
                throw new InvalidDataException("zlib: bad header");
            byte[] result;
            using (var input = new MemoryStream(data, 2, data.Length - 2))
            using (var ds = new DeflateStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                ds.CopyTo(output);
                result = output.ToArray();
            }
            int n = data.Length;
            uint want = (uint)(data[n - 4] << 24 | data[n - 3] << 16 | data[n - 2] << 8 | data[n - 1]);
            if (Adler32(result) != want)
                throw new InvalidDataException("zlib: checksum mismatch");
            return result;
        }

        public static uint Adler32(byte[] data)
        {
            uint a = 1, b = 0;
            int i = 0;
            while (i < data.Length)
            {
                int end = Math.Min(i + 5552, data.Length);
                for (; i < end; i++) { a += data[i]; b += a; }
                a %= 65521; b %= 65521;
            }
            return (b << 16) | a;
        }
    }
}
