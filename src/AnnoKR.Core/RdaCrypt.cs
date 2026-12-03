namespace AnnoKR.Core
{
    public static class RdaFlags
    {
        public const int Compressed = 1, Encrypted = 2, MemoryResident = 4, Deleted = 8;
    }

    /// <summary>RDA cipher: XOR every little-endian 16-bit word with an MSVC rand() stream (seed 0xA2C2A).
    /// Symmetric; a trailing odd byte is left as is.</summary>
    public static class RdaCrypt
    {
        public static void Apply(byte[] buf)
        {
            uint seed = 0xA2C2A;
            int n = buf.Length / 2;
            for (int i = 0; i < n; i++)
            {
                seed = unchecked(seed * 214013 + 2531011);
                int k = (int)((seed >> 16) & 0x7FFF);
                buf[2 * i] ^= (byte)k;
                buf[2 * i + 1] ^= (byte)(k >> 8);
            }
        }

        internal static byte[] Decode(byte[] data, int flags)
        {
            if ((flags & RdaFlags.Encrypted) != 0) Apply(data);
            if ((flags & RdaFlags.Compressed) != 0) data = Zlib.Decompress(data);
            return data;
        }

        internal static byte[] Encode(byte[] data, int flags)
        {
            data = (flags & RdaFlags.Compressed) != 0 ? Zlib.Compress(data) : (byte[])data.Clone();
            if ((flags & RdaFlags.Encrypted) != 0) Apply(data);
            return data;
        }
    }
}
