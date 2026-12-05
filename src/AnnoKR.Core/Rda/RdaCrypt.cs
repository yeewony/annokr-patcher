namespace AnnoKR.Core
{
    public static class RdaFlags
    {
        public const int Compressed = 1, Encrypted = 2, MemoryResident = 4, Deleted = 8;
    }

    /// <summary>RDA cipher: XOR every little-endian 16-bit word with an MSVC rand() stream (seed 0xA2C2A for
    /// Anno 1404 and 2070, 0x71C71C71 for Anno 2205). Symmetric; a trailing odd byte is left as is.</summary>
    public static class RdaCrypt
    {
        public const uint DefaultSeed = 0xA2C2A, Anno2205Seed = 0x71C71C71;

        public static void Apply(byte[] buf, uint seed = DefaultSeed)
        {
            int n = buf.Length / 2;
            for (int i = 0; i < n; i++)
            {
                seed = unchecked(seed * 214013 + 2531011);
                int k = (int)((seed >> 16) & 0x7FFF);
                buf[2 * i] ^= (byte)k;
                buf[2 * i + 1] ^= (byte)(k >> 8);
            }
        }

        internal static byte[] Decode(byte[] data, int flags, uint seed = DefaultSeed)
        {
            if ((flags & RdaFlags.Encrypted) != 0) Apply(data, seed);
            if ((flags & RdaFlags.Compressed) != 0) data = Zlib.Decompress(data);
            return data;
        }

        internal static byte[] Encode(byte[] data, int flags, uint seed = DefaultSeed)
        {
            data = (flags & RdaFlags.Compressed) != 0 ? Zlib.Compress(data) : (byte[])data.Clone();
            if ((flags & RdaFlags.Encrypted) != 0) Apply(data, seed);
            return data;
        }
    }
}
